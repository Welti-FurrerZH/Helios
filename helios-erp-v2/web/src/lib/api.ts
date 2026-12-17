/** Einzelner Fehler aus einer Problem-Antwort der API. */
export interface ApiErrorDetail {
  code: string
  message: string
  /** Betroffenes Feld bei Eingabefehlern, z. B. «Name». */
  property?: string
  /** Name der verletzten Geschäftsregel. */
  rule?: string
}

/** Fehlerantwort der API (RFC 9457, application/problem+json). */
export class ApiError extends Error {
  readonly status: number
  readonly code: string
  readonly details: ApiErrorDetail[]

  constructor(status: number, code: string, message: string, details: ApiErrorDetail[]) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.code = code
    this.details = details
  }

  /** Zwei Benutzer haben denselben Datensatz geändert. */
  get isConflict(): boolean {
    return this.status === 409
  }

  /** Meldung zu einem Feld, falls die API eine geliefert hat. */
  messageFor(property: string): string | undefined {
    return this.details.find((detail) => detail.property?.toLowerCase() === property.toLowerCase())?.message
  }
}

// --- Fehlerantworten lesen ------------------------------------------------------
// Die API liefert `errors` als Liste von { code, message, property }. Antworten, die nicht aus
// dem eigenen Fehlerformat stammen (z. B. der Standard von ASP.NET bei einer unlesbaren Anfrage),
// tragen `errors` als Objekt { Feld: [Meldungen] } oder gar nicht. Alles wird hier auf dieselbe
// Liste gebracht, damit die Masken sich auf `details` als Liste verlassen können.

const validationFailedCode = 'helios.validation.failed'

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value)

const textOf = (value: unknown): string | undefined => (typeof value === 'string' && value !== '' ? value : undefined)

/** Feldname aus dem Schlüssel einer ASP.NET-Fehlerliste: «$.rate» → «rate», «$» und «» → kein Feld. */
function propertyOfKey(key: string): string | undefined {
  const name = key.startsWith('$.') ? key.slice(2) : key === '$' ? '' : key
  return name === '' ? undefined : name
}

function normaliseDetails(errors: unknown): ApiErrorDetail[] {
  if (Array.isArray(errors)) {
    return errors.flatMap((entry: unknown): ApiErrorDetail[] => {
      if (typeof entry === 'string') {
        return entry === '' ? [] : [{ code: validationFailedCode, message: entry }]
      }
      const message = isRecord(entry) ? textOf(entry.message) : undefined
      if (!isRecord(entry) || message === undefined) {
        return []
      }
      return [{ code: textOf(entry.code) ?? validationFailedCode, message, property: textOf(entry.property), rule: textOf(entry.rule) }]
    })
  }
  if (isRecord(errors)) {
    return Object.entries(errors).flatMap(([key, value]) => {
      const messages = Array.isArray(value) ? value : [value]
      return messages.flatMap((message: unknown): ApiErrorDetail[] =>
        typeof message === 'string' && message !== '' ? [{ code: validationFailedCode, message, property: propertyOfKey(key) }] : [],
      )
    })
  }
  return []
}

// --- Sitzungsverlust ---------------------------------------------------------
// Antwortet die API mit 401, ist die Sitzung abgelaufen oder wurde beendet. Wer sich
// hier anmeldet (die Anmeldung der Oberfläche), prüft dann die Sitzung neu.

type UnauthorizedListener = () => void

const unauthorizedListeners = new Set<UnauthorizedListener>()

/** Aufrufe, bei denen 401 zum normalen Ablauf gehört und keinen Sitzungsverlust bedeutet. */
const pathsWithExpectedUnauthorized = ['/auth/login', '/auth/session']

/**
 * Meldet einen Empfänger an, der benachrichtigt wird, sobald ein Aufruf (ausser
 * Anmeldung und Sitzungsabfrage) mit 401 beantwortet wird. Gibt die Funktion zum Abmelden zurück.
 */
export function onUnauthorized(listener: UnauthorizedListener): () => void {
  unauthorizedListeners.add(listener)
  return () => {
    unauthorizedListeners.delete(listener)
  }
}

function notifyUnauthorized(path: string) {
  const pathOnly = path.split('?')[0] ?? path
  if (pathsWithExpectedUnauthorized.includes(pathOnly)) {
    return
  }
  for (const listener of [...unauthorizedListeners]) {
    try {
      listener()
    } catch {
      // Ein fehlerhafter Empfänger darf die Fehlerbehandlung des Aufrufers nicht stören.
    }
  }
}

/** Vorgabe: Nach dieser Zeit ohne vollständige Antwort gilt der Aufruf als gescheitert. */
export const defaultApiTimeoutMs = 30_000

/**
 * Längste Frist eines Aufrufs (eine Stunde); sie reicht für jeden langen Export. Die Grenze schützt vor dem Überlauf
 * des Zeitgebers im Browser: Ab rund 24,8 Tagen bräche er sofort ab.
 */
export const maxApiTimeoutMs = 3_600_000

/**
 * Frist eines Aufrufs in Millisekunden: ohne Angabe oder bei einem unbrauchbaren Wert (keine Zahl, unendlich, 0 oder
 * negativ) die Vorgabe {@link defaultApiTimeoutMs}, sonst die verlangte, aufgerundet und höchstens
 * {@link maxApiTimeoutMs}.
 */
export function requestTimeoutMs(timeoutMs?: number): number {
  if (timeoutMs === undefined || !Number.isFinite(timeoutMs) || timeoutMs <= 0) {
    return defaultApiTimeoutMs
  }
  return Math.min(Math.ceil(timeoutMs), maxApiTimeoutMs)
}

/** Signal, das nach der Frist (siehe {@link requestTimeoutMs}) abbricht; auch für eigene Abrufe (Dateien). */
export function timeoutSignal(timeoutMs?: number): AbortSignal | undefined {
  // Ältere Browser kennen `AbortSignal.timeout` nicht; dort gilt die Wartezeit des Browsers.
  return typeof AbortSignal !== 'undefined' && typeof AbortSignal.timeout === 'function' ? AbortSignal.timeout(requestTimeoutMs(timeoutMs)) : undefined
}

const isTimeout = (failure: unknown): boolean => isRecord(failure) && failure.name === 'TimeoutError'

const timeoutError = () => new ApiError(0, 'helios.technical.timeout', 'Der Server antwortet nicht.', [])

/** Angaben eines Aufrufs. */
export interface ApiInit {
  method?: string
  body?: unknown
  /**
   * Frist dieses Aufrufs in Millisekunden; ohne Angabe 30 s ({@link defaultApiTimeoutMs}). Nur für Aufrufe, die
   * nachweislich lange rechnen (z. B. die «Lager-Auswertungen» bis zur Grenze der Exportzeilen).
   */
  timeoutMs?: number
}

/**
 * Ruft die API auf. Wirft bei jeder Fehlerantwort einen {@link ApiError} – auch wenn der Server
 * nicht erreichbar ist, nicht rechtzeitig antwortet oder eine unlesbare Antwort liefert;
 * bei «204 No Content» ist das Ergebnis `undefined`.
 */
export async function api<T>(path: string, init: ApiInit = {}): Promise<T> {
  // «X-Helios-Request» ist der CSRF-Schutz der API: Fremde Seiten können diesen Kopf nicht setzen.
  const headers: Record<string, string> = { Accept: 'application/json', 'X-Helios-Request': '1' }
  if (init.body !== undefined) {
    headers['Content-Type'] = 'application/json'
  }

  let response: Response
  try {
    response = await fetch(`/api/v1${path}`, {
      method: init.method ?? 'GET',
      headers,
      // Die Sitzung ist ein HttpOnly-Cookie desselben Ursprungs.
      credentials: 'same-origin',
      body: init.body === undefined ? undefined : JSON.stringify(init.body),
      // Gilt bis zum Ende der Antwort, also auch für das Lesen des Inhalts weiter unten.
      signal: timeoutSignal(init.timeoutMs),
    })
  } catch (failure) {
    throw isTimeout(failure) ? timeoutError() : new ApiError(0, 'helios.technical.unreachable', 'Der Server ist nicht erreichbar.', [])
  }

  if (response.ok) {
    if (response.status === 204 || response.status === 205) {
      return undefined as T
    }
    try {
      return (await response.json()) as T
    } catch (failure) {
      // Erfolg gemeldet, aber kein JSON (z. B. die HTML-Seite eines Proxys): nicht als Daten weiterreichen.
      throw isTimeout(failure)
        ? timeoutError()
        : new ApiError(response.status, 'helios.technical.invalid_response', 'Der Server hat eine unlesbare Antwort geliefert.', [])
    }
  }

  if (response.status === 401) {
    notifyUnauthorized(path)
  }

  let body: unknown
  try {
    body = await response.json()
  } catch (failure) {
    if (isTimeout(failure)) {
      throw timeoutError()
    }
    // Fehlerantwort ohne lesbaren Inhalt: Es bleibt beim HTTP-Status.
    body = undefined
  }
  const problem = isRecord(body) ? body : {}
  throw new ApiError(
    response.status,
    textOf(problem.code) ?? 'helios.technical.unexpected',
    textOf(problem.detail) ?? textOf(problem.title) ?? `Unerwarteter Fehler (HTTP ${response.status}).`,
    normaliseDetails(problem.errors),
  )
}
