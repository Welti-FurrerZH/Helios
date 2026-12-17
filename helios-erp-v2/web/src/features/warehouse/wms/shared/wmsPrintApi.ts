import { api, ApiError, type ApiErrorDetail } from '../../../../lib/api'

// Druck der WMS-Masken als PDF (Entwurf Teil 2 6.4, 8.3; Server Paket OD:
// `W/Api/Wms/Printing/WmsPrintController.cs`, `[Route("api/v1/warehouse/wms")]`). Die PDF-Antwort trägt
// die Kopfzeilen «X-Helios-Warnings» (JSON-Liste), «X-Helios-Page-Count» und beim Lieferschein
// «X-Helios-Document-Id» (Muster `InvoicePrintController`). Ausgabe immer als PDF zum Öffnen oder
// Speichern, kein Direktdruck (WR-M64). Nur die Routen, die OD baut: Lieferschein, Seriennummer-Etiketten,
// Infoblatt, Lagerplatz-Etiketten; das Artikelnummer-Etikett entfällt (FW-02, C-097).

/** Ein erzeugtes PDF. */
export interface WmsPrintResult {
  blob: Blob
  fileName: string
  /** Hinweise des Servers (z. B. «Ersatz-Ablage», Fächer ohne vollständigen Platzcode). */
  warnings: string[]
  /** Abgelegtes Dokument (nur Lieferschein mit Ablage); sonst `null`. */
  documentId: string | null
}

/** Filter des Infoblatts (WR-M63): Lagerkunde Pflicht; «mit Seriennummer» alle (`null`), ja, nein. */
export interface WmsInfoSheetFilter {
  clientId: string
  groupId?: string | null
  itemId?: string | null
  withSerialNumbers?: boolean | null
}

/** Was der Server für den Druck kann (`WmsDeskCapabilitiesDto`). */
export interface WmsDeskCapabilities {
  paperSource: boolean
  documentArchive: boolean
  orderFacts: boolean
  /** Vorgabe «Lieferschein an der Etappe ablegen» (WR-M57; Einstellung `StoreDeliveryNoteByDefault`). */
  storeDeliveryNoteByDefault: boolean
}

/** Grenze der Etiketten je Druck (WR-M60, WR-M65; Vorgabe `MaxLabelsPerPrint` 2'000). */
export const wmsPrintLimits = { maxLabelsPerPrint: 2_000 } as const

const base = '/api/v1/warehouse/wms'

/** Ein PDF zu erzeugen dauert länger als ein gewöhnlicher Aufruf. */
const pdfTimeoutMs = 120_000

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value)

const textOf = (value: unknown): string | undefined => (typeof value === 'string' && value !== '' ? value : undefined)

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

async function postPdf(path: string, body: unknown, fallbackName: string): Promise<WmsPrintResult> {
  let response: Response
  try {
    response = await fetch(`${base}${path}`, {
      method: 'POST',
      // «X-Helios-Request» wie bei allen Aufrufen der Oberfläche (Schutz gegen untergeschobene Anfragen).
      headers: { Accept: 'application/pdf, application/problem+json', 'Content-Type': 'application/json', 'X-Helios-Request': '1' },
      credentials: 'same-origin',
      body: JSON.stringify(body),
      signal: typeof AbortSignal !== 'undefined' && typeof AbortSignal.timeout === 'function' ? AbortSignal.timeout(pdfTimeoutMs) : undefined,
    })
  } catch (failure) {
    const timedOut = isRecord(failure) && failure.name === 'TimeoutError'
    throw timedOut
      ? new ApiError(0, 'helios.technical.timeout', 'Der Server antwortet nicht.', [])
      : new ApiError(0, 'helios.technical.unreachable', 'Der Server ist nicht erreichbar.', [])
  }

  if (!response.ok) {
    let problem: unknown
    try {
      problem = await response.json()
    } catch {
      problem = undefined
    }
    const fields = isRecord(problem) ? problem : {}
    const fallback = response.status === 401 ? 'Die Sitzung ist abgelaufen. Bitte neu anmelden.' : `Unerwarteter Fehler (HTTP ${response.status}).`
    throw new ApiError(
      response.status,
      textOf(fields.code) ?? 'helios.technical.unexpected',
      textOf(fields.detail) ?? textOf(fields.title) ?? fallback,
      detailsOf(fields.errors),
    )
  }

  const blob = await response.blob()
  return {
    blob: blob.type === 'application/pdf' ? blob : new Blob([blob], { type: 'application/pdf' }),
    fileName: fileNameOf(response, fallbackName),
    warnings: headerList(response, 'X-Helios-Warnings'),
    documentId: textOf(response.headers.get('X-Helios-Document-Id')) ?? null,
  }
}

/** Lieferschein WMS einer Etappe (WR-M50 bis WR-M59); `storeAtTask` legt das PDF an der Etappe ab (WR-M57). */
export function printDeliveryNote(orderId: string, taskId: string, storeAtTask: boolean): Promise<WmsPrintResult> {
  return postPdf('/print/delivery-notes', { orderId, taskId, storeAtTask }, 'Lieferschein.pdf')
}

/** Seriennummer-Etiketten (WR-M60); `markPrinted` setzt danach das Druckkennzeichen (Recht `warehouse.wms.items.edit`). */
export function printSerialLabels(ids: readonly string[], markPrinted: boolean): Promise<WmsPrintResult> {
  return postPdf('/print/serial-labels', { serialNumberIds: ids, markPrinted }, 'Seriennummer-Etiketten.pdf')
}

/** Artikelinfoblätter (WR-M63). */
export function printInfoSheets(filter: WmsInfoSheetFilter): Promise<WmsPrintResult> {
  return postPdf(
    '/print/item-info-sheets',
    { clientId: filter.clientId, groupId: filter.groupId ?? null, itemId: filter.itemId ?? null, withSerialNumbers: filter.withSerialNumbers ?? null },
    'Artikelinfoblatt.pdf',
  )
}

/** Lagerplatz-Etiketten des Orts und aller Fächer darunter (WR-M62). */
export function printBinLabels(locationId: string): Promise<WmsPrintResult> {
  return postPdf('/print/bin-labels', { locationId }, 'Lagerplatz-Etiketten.pdf')
}

/** Was der Druck kann (Ablage, Etappenangaben); verlangt nur eine Anmeldung. */
export function getDeskCapabilities(): Promise<WmsDeskCapabilities> {
  return api<WmsDeskCapabilities>('/warehouse/wms/desk/capabilities')
}

/** Abfrageschlüssel der Fähigkeiten. */
export const wmsDeskCapabilitiesQueryKey = ['warehouse', 'wms', 'desk', 'capabilities'] as const
