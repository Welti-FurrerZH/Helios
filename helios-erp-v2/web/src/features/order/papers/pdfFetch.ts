import { ApiError, type ApiErrorDetail } from '../../../lib/api'

// PDF-Abruf der Auftragspapiere (Entwurf «Materialschein» 8.5): gemeinsamer Teil der Papiere aus der
// Maske «Auftrag» (`orders/papers/orderPaperApi.ts`) und der vier Materialschein-Masken
// (`paperListApi.ts`). Der Server antwortet mit dem PDF und den Kopfzeilen `X-Helios-Warnings`
// (JSON-Liste der Hinweise) und `X-Helios-Page-Count`; Fehler kommen als `application/problem+json`.

/** Ein erzeugtes Papier mit dem, was beim Zusammenstellen auffiel. */
export interface PaperPdf {
  blob: Blob
  fileName: string
  pageCount: number
  /** Hinweise: was nicht angeschlossen war, was der Druck vermerkt hat, nicht ersetzte Platzhalter. */
  warnings: string[]
}

/** Aufruf: `GET` ohne Rumpf oder `POST` mit oder ohne Rumpf (JSON). */
export interface PaperPdfRequest {
  method: 'GET' | 'POST'
  body?: unknown
}

/** Ein PDF zu erzeugen dauert länger als ein gewöhnlicher Aufruf. */
const pdfTimeoutMs = 60_000

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value)

const textOf = (value: unknown): string | undefined => (typeof value === 'string' && value !== '' ? value : undefined)

function headerList(response: Response, name: string): string[] {
  const raw = response.headers.get(name)
  if (raw === null || raw === '') {
    return []
  }
  try {
    const parsed: unknown = JSON.parse(raw)
    return Array.isArray(parsed) ? parsed.filter((entry): entry is string => typeof entry === 'string') : []
  } catch {
    return []
  }
}

function fileNameOf(response: Response, fallback: string): string {
  const disposition = response.headers.get('Content-Disposition') ?? ''
  const encoded = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1]
  if (encoded !== undefined) {
    try {
      return decodeURIComponent(encoded.trim())
    } catch {
      // Unlesbar kodiert: weiter mit der einfachen Form.
    }
  }
  const plain = /filename="?([^";]+)"?/i.exec(disposition)?.[1]
  return plain?.trim() || fallback
}

function detailsOf(errors: unknown): ApiErrorDetail[] {
  if (!Array.isArray(errors)) {
    return []
  }
  return errors.flatMap((entry: unknown): ApiErrorDetail[] => {
    const message = isRecord(entry) ? textOf(entry.message) : undefined
    return isRecord(entry) && message !== undefined
      ? [{ code: textOf(entry.code) ?? 'helios.technical.unexpected', message, property: textOf(entry.property), rule: textOf(entry.rule) }]
      : []
  })
}

/**
 * Holt ein PDF von `path` (unterhalb von `/api/v1`). Wirft bei jeder Fehlerantwort einen
 * {@link ApiError}, auch wenn der Server nicht erreichbar ist oder nicht rechtzeitig antwortet.
 * `fallbackName` gilt, wenn die Antwort keinen Dateinamen nennt.
 */
export async function fetchPaperPdf(path: string, request: PaperPdfRequest, fallbackName: string): Promise<PaperPdf> {
  // «X-Helios-Request» wie bei allen Aufrufen der Oberfläche (Schutz gegen untergeschobene Anfragen).
  const headers: Record<string, string> = { Accept: 'application/pdf, application/problem+json', 'X-Helios-Request': '1' }
  if (request.body !== undefined) {
    headers['Content-Type'] = 'application/json'
  }

  let response: Response
  try {
    response = await fetch(`/api/v1${path}`, {
      method: request.method,
      headers,
      credentials: 'same-origin',
      body: request.body === undefined ? undefined : JSON.stringify(request.body),
      signal: typeof AbortSignal !== 'undefined' && typeof AbortSignal.timeout === 'function' ? AbortSignal.timeout(pdfTimeoutMs) : undefined,
    })
  } catch (failure) {
    const timedOut = isRecord(failure) && failure.name === 'TimeoutError'
    throw timedOut
      ? new ApiError(0, 'helios.technical.timeout', 'Der Server antwortet nicht.', [])
      : new ApiError(0, 'helios.technical.unreachable', 'Der Server ist nicht erreichbar.', [])
  }

  if (!response.ok) {
    let body: unknown
    try {
      body = await response.json()
    } catch {
      body = undefined
    }
    const problem = isRecord(body) ? body : {}
    const fallback = response.status === 401 ? 'Die Sitzung ist abgelaufen. Bitte neu anmelden.' : `Unerwarteter Fehler (HTTP ${response.status}).`
    throw new ApiError(
      response.status,
      textOf(problem.code) ?? 'helios.technical.unexpected',
      textOf(problem.detail) ?? textOf(problem.title) ?? fallback,
      detailsOf(problem.errors),
    )
  }

  const blob = await response.blob()
  const pages = Number.parseInt(response.headers.get('X-Helios-Page-Count') ?? '', 10)
  return {
    blob: blob.type === 'application/pdf' ? blob : new Blob([blob], { type: 'application/pdf' }),
    fileName: fileNameOf(response, fallbackName),
    pageCount: Number.isFinite(pages) ? pages : 0,
    warnings: headerList(response, 'X-Helios-Warnings'),
  }
}
