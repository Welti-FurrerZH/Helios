import { api, ApiError, type ApiErrorDetail } from '../../../../lib/api'

// Druck der Rechnung (Entwurf Rechnung 5.7 und 5.8): Vorlagen zur Auswahl und das PDF. Routen unter
// `api/v1/invoice/invoices` (`InvoicePrintController`).

/** Status der Rechnung (Typgruppe 1092): 35 erfasst, 40 abgeschlossen (nur Altdaten), 45 definitiv. */
export const invoiceStatusDraft = 35

/** Ab diesem Status ist die Rechnung ein Beleg (nicht mehr änderbar). */
export const invoiceStatusClosed = 40

/** Mailen und Ablage gibt es nur für definitive Rechnungen. */
export const invoiceStatusFinal = 45

/** Druckvorlage zur Auswahl beim Druck einer Rechnung. */
export interface InvoicePrintTemplate {
  id: string
  name: string
  /** `invoice` (Rechnung) oder `general` (alle Dokumente). */
  usage: string
  /** Die Vorlage gehört zum Bereich der Rechnung (sonst gilt sie für alle Bereiche). */
  isDepartmentTemplate: boolean
}

export interface InvoicePrintTemplates {
  /** Das Modul Dokumente ist angeschlossen; sonst ist die Liste leer und gedruckt wird ohne Vorlage. */
  isAvailable: boolean
  /** Der Druckbaustein des QR-Zahlteils steht zur Verfügung. */
  hasPaymentSlip: boolean
  /** Die Dokumentablage ist angeschlossen: Das PDF der definitiven Rechnung liegt dort als Beleg. */
  hasArchive: boolean
  templates: InvoicePrintTemplate[]
}

/** Das PDF einer Rechnung mit dem, was beim Zusammenstellen auffiel. */
export interface InvoicePdfFile {
  blob: Blob
  /** Dateiname, z. B. «Rechnung-1256965.pdf». */
  fileName: string
  /** 0, wenn die Seitenzahl nicht bekannt ist (PDF aus der Ablage). */
  pageCount: number
  warnings: string[]
}

export const invoicePrintKeys = {
  templates: (invoiceId: string) => ['invoice', 'invoices', invoiceId, 'print-templates'] as const,
}

export function fetchInvoicePrintTemplates(invoiceId: string): Promise<InvoicePrintTemplates> {
  return api<InvoicePrintTemplates>(`/invoice/invoices/${encodeURIComponent(invoiceId)}/print-templates`)
}

/** Vorgabe der Auswahl: die erste Vorlage «Rechnung» des Bereichs, sonst die erste «Rechnung», sonst keine (Drucklayout des Bereichs). */
export function preferredInvoiceTemplate(templates: InvoicePrintTemplate[]): string {
  const own = templates.filter((template) => template.usage === 'invoice')
  return (own.find((template) => template.isDepartmentTemplate) ?? own[0])?.id ?? ''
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
 * Das PDF der Rechnung. Ohne `templateId` gilt das Drucklayout des Bereichs. Eine definitive Rechnung
 * kommt ohne `asCopy` als abgelegter Beleg; mit `asCopy` entsteht ein neues PDF mit dem Zusatz
 * «Kopie». Wirft bei jeder Fehlerantwort einen {@link ApiError}, auch wenn der Server nicht
 * erreichbar ist oder nicht rechtzeitig antwortet.
 */
export async function fetchInvoicePdf(invoiceId: string, templateId: string, asCopy: boolean): Promise<InvoicePdfFile> {
  const query = new URLSearchParams()
  if (templateId !== '') {
    query.set('templateId', templateId)
  }
  if (asCopy) {
    query.set('asCopy', 'true')
  }
  const queryText = query.toString()
  const suffix = queryText !== '' ? `?${queryText}` : ''

  let response: Response
  try {
    response = await fetch(`/api/v1/invoice/invoices/${encodeURIComponent(invoiceId)}/pdf${suffix}`, {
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
    fileName: fileNameOf(response, 'Rechnung.pdf'),
    pageCount: Number.isFinite(pages) ? pages : 0,
    warnings: headerList(response, 'X-Helios-Warnings'),
  }
}
