import { ApiError, type ApiErrorDetail, api } from '../../../lib/api'

/** Lage des Logos im Briefkopf. */
export const logoPositions = ['left', 'center', 'right'] as const
export type LogoPosition = (typeof logoPositions)[number]

/** Seite des Adressfensters im Fenstercouvert C5/C6. */
export const addressWindows = ['left', 'right'] as const
export type AddressWindow = (typeof addressWindows)[number]

/** Drucklayout, wie die Maske «Drucklayout» es zeigt (ohne die Bytes des Logos). */
export interface PrintLayout {
  id: string
  /** Bereich (Maske «Bereich») oder `null` für alle Bereiche. */
  departmentId: string | null
  name: string
  /** Vorgabe des Bereichs, ohne Bereich die Vorgabe der Firma. */
  isDefault: boolean
  hasLogo: boolean
  /** `image/png` oder `image/jpeg`; leer ohne Logo. */
  logoContentType: string
  logoPixelWidth: number
  logoPixelHeight: number
  logoByteCount: number
  logoPosition: LogoPosition
  /** Masse in Millimetern, Schrift in Punkt. */
  logoWidthMm: number
  /** Reiner Text, eine Zeile. */
  senderLine: string
  /**
   * Kopf- und Fusstext: formatierter Text (docs/druck/formatierte-texte.md). Anzeigen nur über
   * `RichTextEditor`, `RichTextView` oder als reiner Text; nie unmittelbar als HTML ausgeben.
   */
  headerText: string
  footerText: string
  marginTopMm: number
  marginRightMm: number
  marginBottomMm: number
  marginLeftMm: number
  addressWindow: AddressWindow
  fontName: string
  fontSizePt: number
  showPageNumbers: boolean
  /** Versionsmarke: muss beim Ändern, Löschen und beim Logo mitgegeben werden. */
  version: number
}

/** Der Inhalt des Formulars, wie ihn die API beim Anlegen und Ändern erwartet. */
export interface PrintLayoutInput {
  departmentId: string | null
  name: string
  isDefault: boolean
  logoPosition: LogoPosition
  logoWidthMm: number
  senderLine: string
  headerText: string
  footerText: string
  marginTopMm: number
  marginRightMm: number
  marginBottomMm: number
  marginLeftMm: number
  addressWindow: AddressWindow
  fontName: string
  fontSizePt: number
  showPageNumbers: boolean
}

/** Eintrag der Auswahlliste für die Druckvorlage. */
export interface PrintLayoutOption {
  id: string
  departmentId: string | null
  name: string
  isDefault: boolean
  hasLogo: boolean
}

/** Grenzen wie in der API (`PrintLayout`, `PrintLayoutLogoImage`). */
export const printLayoutLimits = {
  name: 200,
  senderLine: 120,
  fontName: 64,
  headerText: { length: 4000, characters: 500, lines: 10 },
  footerText: { length: 3000, characters: 400, lines: 6 },
  margin: { min: 5, max: 60 },
  logoWidth: { min: 10, max: 150 },
  fontSize: { min: 7, max: 16 },
  logoBytes: 1024 * 1024,
  logoPixelSide: 5000,
} as const

/** Schriftgrössen zur Wahl: 7 bis 16 Punkt in halben Punkten. */
export const fontSizes: readonly number[] = Array.from({ length: 19 }, (_, index) => 7 + index / 2)

/**
 * Schriften zur Wahl: unter Windows vorhanden. Eine Schrift, die der Server nicht kennt, ersetzt der
 * Druck durch Arial; eine gespeicherte andere Schrift bleibt in der Auswahl erhalten.
 */
export const fontNames = ['Arial', 'Calibri', 'Cambria', 'Candara', 'Century Gothic', 'Georgia', 'Segoe UI', 'Tahoma', 'Times New Roman', 'Trebuchet MS', 'Verdana'] as const

/** Schlüssel der Liste der Maske. */
export const printLayoutsQueryKey = ['document', 'print-layouts', 'list'] as const

/** Beginn aller Schlüssel der Auswahllisten; damit lassen sie sich nach einer Änderung gemeinsam verwerfen. */
export const printLayoutOptionsQueryPrefix = ['document', 'print-layouts', 'options'] as const

export const printLayoutOptionsQueryKey = (departmentId: string | null = null) => [...printLayoutOptionsQueryPrefix, departmentId] as const

const base = '/document/print-layouts'

/** Sprache der Vorschau (Mustertexte und Seitenzahl). */
export type PreviewLanguage = 'de' | 'fr' | 'it' | 'en'

export const printLayoutApi = {
  /** Alle Drucklayouts; verlangt das Leserecht der Maske «Drucklayout». */
  list: () => api<PrintLayout[]>(base),

  /** Auswahlliste für die Druckvorlage; verlangt nur eine Anmeldung. Mit Bereich: seine Layouts und jene ohne Bereich. */
  options: (departmentId: string | null = null) =>
    api<PrintLayoutOption[]>(departmentId === null ? `${base}/options` : `${base}/options?departmentId=${encodeURIComponent(departmentId)}`),

  create: (input: PrintLayoutInput) => api<PrintLayout>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: PrintLayoutInput) => api<PrintLayout>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  /** Ersetzt das Logo. `content` ist der Inhalt der Datei als Base64 (ohne «data:…,»). */
  setLogo: (id: string, version: number, content: string) => api<PrintLayout>(`${base}/${id}/logo`, { method: 'PUT', body: { version, content } }),

  removeLogo: (id: string, version: number) => api<PrintLayout>(`${base}/${id}/logo?version=${version}`, { method: 'DELETE' }),

  /**
   * Adresse des Logos für `<img src>`. Das Bild kommt vom eigenen Server (gleicher Ursprung, Sitzung
   * im Cookie); die Versionsmarke im Pfad sorgt dafür, dass nach einem Wechsel das neue Bild erscheint.
   */
  logoUrl: (id: string, version: number) => `/api/v1${base}/${id}/logo?v=${version}`,

  /** PDF-Vorschau des Entwurfs im Formular; `id` gibt das gespeicherte Logo dazu. */
  previewDraft: (id: string | null, input: PrintLayoutInput, language: PreviewLanguage = 'de') =>
    fetchPdf(`${base}/preview?language=${language}`, { method: 'POST', body: { id, ...input } }),
}

// --- PDF der API -----------------------------------------------------------------
// `api` liest nur JSON. Die Vorschau liefert ein PDF (application/pdf), im Fehlerfall wie jede andere
// Antwort eine Problem-Antwort (application/problem+json). Kopfzeilen, Cookie und Wartezeit wie in `api`.

const pdfTimeoutMs = 60_000

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value)

const textOf = (value: unknown): string | undefined => (typeof value === 'string' && value !== '' ? value : undefined)

function detailsOf(errors: unknown): ApiErrorDetail[] {
  if (!Array.isArray(errors)) {
    return []
  }
  return errors.flatMap((entry: unknown): ApiErrorDetail[] => {
    const message = isRecord(entry) ? textOf(entry.message) : undefined
    return isRecord(entry) && message !== undefined
      ? [{ code: textOf(entry.code) ?? 'helios.validation.failed', message, property: textOf(entry.property), rule: textOf(entry.rule) }]
      : []
  })
}

/**
 * Ruft einen Endpunkt auf, der ein PDF liefert. Wirft bei jeder Fehlerantwort einen {@link ApiError}
 * wie `api`. Bei 401 meldet diese Funktion den Sitzungsverlust nicht selbst; der Aufrufer prüft die
 * Sitzung dann neu (`useAuth().refreshSession`).
 */
export async function fetchPdf(path: string, init: { method?: 'GET' | 'POST'; body?: unknown } = {}): Promise<Blob> {
  const headers: Record<string, string> = { Accept: 'application/pdf, application/problem+json', 'X-Helios-Request': '1' }
  if (init.body !== undefined) {
    headers['Content-Type'] = 'application/json'
  }

  let response: Response
  try {
    response = await fetch(`/api/v1${path}`, {
      method: init.method ?? 'GET',
      headers,
      credentials: 'same-origin',
      body: init.body === undefined ? undefined : JSON.stringify(init.body),
      signal: typeof AbortSignal.timeout === 'function' ? AbortSignal.timeout(pdfTimeoutMs) : undefined,
    })
  } catch (failure) {
    throw isRecord(failure) && failure.name === 'TimeoutError'
      ? new ApiError(0, 'helios.technical.timeout', 'Der Server antwortet nicht.', [])
      : new ApiError(0, 'helios.technical.unreachable', 'Der Server ist nicht erreichbar.', [])
  }

  if (response.ok) {
    const type = response.headers.get('Content-Type') ?? ''
    if (!type.toLowerCase().startsWith('application/pdf')) {
      throw new ApiError(response.status, 'helios.technical.invalid_response', 'Der Server hat kein PDF geliefert.', [])
    }
    try {
      return await response.blob()
    } catch {
      throw new ApiError(0, 'helios.technical.timeout', 'Der Server antwortet nicht.', [])
    }
  }

  let body: unknown
  try {
    body = await response.json()
  } catch {
    body = undefined
  }
  const problem = isRecord(body) ? body : {}
  throw new ApiError(
    response.status,
    textOf(problem.code) ?? 'helios.technical.unexpected',
    textOf(problem.detail) ?? textOf(problem.title) ?? `Unerwarteter Fehler (HTTP ${response.status}).`,
    detailsOf(problem.errors),
  )
}

/** Liest eine Datei als Base64 (ohne den Vorsatz «data:…;base64,»). */
export function readFileAsBase64(file: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader()
    reader.onerror = () => reject(new ApiError(0, 'helios.client.file_unreadable', 'Die Datei lässt sich nicht lesen.', []))
    reader.onload = () => {
      const result = typeof reader.result === 'string' ? reader.result : ''
      const comma = result.indexOf(',')
      resolve(comma < 0 ? '' : result.slice(comma + 1))
    }
    reader.readAsDataURL(file)
  })
}
