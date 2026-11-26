import { api, ApiError, type ApiErrorDetail } from '../../../../lib/api'

// Druck der Offerte (Entwurf Offerte 5.7 und 8.4): Vorlagen zur Auswahl, PDF-Vorschau mit dem
// Briefkopf aus dem Drucklayout, Vertrag der Vorlage als zweites PDF (Stufe 2) und der Katalog der
// Marken. Routen unter `api/v1/quotation/offers` (`OfferPrintController`).

/** Druckvorlage zur Auswahl beim Druck einer Offerte. */
export interface OfferPrintTemplate {
  id: string
  name: string
  /** `quotation` (Offerte) oder `general` (alle Dokumente). */
  usage: string
  /** Die Vorlage gehört zum Bereich der Offerte (sonst gilt sie für alle Bereiche). */
  isDepartmentTemplate: boolean
  /** Die Vorlage nennt einen Vertrag; er wird als zweites PDF gedruckt (Stufe 2). */
  hasContract: boolean
}

export interface OfferPrintTemplates {
  /** Das Modul Dokumente ist angeschlossen; sonst ist die Liste leer und der Druck nicht möglich. */
  isAvailable: boolean
  templates: OfferPrintTemplate[]
}

/** Eine Marke `[[Name]]` des Offertdrucks (für die Maske «Druckvorlage»). */
export interface OfferPlaceholder {
  name: string
  description: string
  kind: 'value' | 'text' | 'block'
  group: string
}

/** Das PDF einer Offerte mit dem, was beim Zusammenstellen auffiel. */
export interface OfferPdf {
  blob: Blob
  /** Vorgeschlagener Dateiname, z. B. «Muster Hans 3002026-1878.pdf». */
  fileName: string
  pageCount: number
  /** Marken der Vorlage, die nicht ersetzt werden konnten; sie fehlen im PDF. */
  unresolved: string[]
  /** Hinweise: was beim Lesen fehlte und was an der Vorlage auffiel. */
  warnings: string[]
}

export const offerPrintKeys = {
  templates: (offerId: string) => ['quotation', 'offers', offerId, 'print-templates'] as const,
  placeholders: ['quotation', 'offers', 'placeholders'] as const,
}

export function fetchOfferPrintTemplates(offerId: string): Promise<OfferPrintTemplates> {
  return api<OfferPrintTemplates>(`/quotation/offers/${encodeURIComponent(offerId)}/print-templates`)
}

export function fetchOfferPlaceholders(): Promise<OfferPlaceholder[]> {
  return api<OfferPlaceholder[]>('/quotation/offers/placeholders')
}

/** Ein PDF zu erzeugen dauert länger als ein gewöhnlicher Aufruf. */
const pdfTimeoutMs = 60_000

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value)

const textOf = (value: unknown): string | undefined => (typeof value === 'string' && value !== '' ? value : undefined)

/** Liest eine JSON-Liste von Texten aus einer Kopfzeile; alles andere ergibt eine leere Liste. */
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

/** Dateiname aus `Content-Disposition` (`filename*=UTF-8''…` vor `filename=…`). */
function fileNameOf(response: Response, fallbackName: string): string {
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
  return plain?.trim() || fallbackName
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
 * Das PDF der Offerte mit der gewählten Vorlage. Wirft bei jeder Fehlerantwort einen
 * {@link ApiError}, auch wenn der Server nicht erreichbar ist oder nicht rechtzeitig antwortet.
 */
export function fetchOfferPdf(offerId: string, templateId: string): Promise<OfferPdf> {
  return fetchPdf(`/api/v1/quotation/offers/${encodeURIComponent(offerId)}/pdf?templateId=${encodeURIComponent(templateId)}`, 'Offerte.pdf')
}

/**
 * Der Vertrag der gewählten Vorlage als zweites PDF zur Offerte (Original: zweiter Druckauftrag
 * «Offerte-Vertrag»). Nennt die Vorlage keinen Vertrag, wirft der Aufruf einen {@link ApiError}.
 */
export function fetchOfferContractPdf(offerId: string, templateId: string): Promise<OfferPdf> {
  return fetchPdf(`/api/v1/quotation/offers/${encodeURIComponent(offerId)}/contract-pdf?templateId=${encodeURIComponent(templateId)}`, 'Vertrag.pdf')
}

async function fetchPdf(path: string, fallbackName: string): Promise<OfferPdf> {
  let response: Response
  try {
    response = await fetch(path, {
      method: 'GET',
      // «X-Helios-Request» wie bei allen Aufrufen der Oberfläche (Schutz gegen untergeschobene Anfragen).
      headers: { Accept: 'application/pdf, application/problem+json', 'X-Helios-Request': '1' },
      credentials: 'same-origin',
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
    unresolved: headerList(response, 'X-Helios-Unresolved'),
    warnings: headerList(response, 'X-Helios-Warnings'),
  }
}
