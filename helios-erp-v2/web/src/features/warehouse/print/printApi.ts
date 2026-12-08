import { api, ApiError, type ApiErrorDetail } from '../../../lib/api'

// Listen und Buchungsbeleg der Maske «Lager» als PDF (Entwurf «Lager» 8.4 «L6», Paket LD; Server:
// `WarehouseListsController`). Die Nummern der Listen sind die des Originals; die Auswahl zeigt sie in
// dessen Reihenfolge. Drucken ändert nichts.

/** Nummer einer Liste (Server: `WarehouseListKind`). */
export type WarehouseListKind = 1 | 2 | 3 | 4 | 5 | 6

/** Welche Angaben der zweite Dialog einer Liste verlangt. */
export type WarehouseListForm = 'journal' | 'account' | 'stock' | 'demand' | 'labels'

export interface WarehouseListInfo {
  kind: WarehouseListKind
  /** Bezeichnung in der Auswahl, Wortlaut des Originals. */
  title: string
  /** Titel des zweiten Dialogs. */
  dialogTitle: string
  form: WarehouseListForm
}

/** Die Listen in der Reihenfolge des Originals: 1, 4, 5, 2, 3, 6 (`RP:60-101`). */
export const warehouseLists: WarehouseListInfo[] = [
  { kind: 1, title: 'Lagerjournal', dialogTitle: 'Lagerjournal drucken', form: 'journal' },
  { kind: 4, title: 'Artikel Kontoblatt', dialogTitle: 'Artikel Kontoblatt drucken', form: 'account' },
  { kind: 5, title: 'Artikel Lagerbestand', dialogTitle: 'Artikel Lagerbestand drucken', form: 'stock' },
  { kind: 2, title: 'Mietartikelbestellungen', dialogTitle: 'Bestellte Artikel drucken', form: 'demand' },
  { kind: 3, title: 'Verkaufsartikelbestellung', dialogTitle: 'Bestellte Artikel drucken', form: 'demand' },
  { kind: 6, title: 'Lagerfach Etiketten', dialogTitle: 'Lagerfach Etiketten drucken', form: 'labels' },
]

/** Angaben der Listen (Server: `WarehouseListFilter`); leere Angaben fehlen. */
export interface WarehouseListFilter {
  from?: string
  to?: string
  /** Stichtag des Lagerbestands; leer = heute mit Summe des Journals. */
  valueDate?: string
  itemGroupId?: string
  itemId?: string
  customerId?: string
  orderNumber?: number
  taskNumber?: number
  /** Leer: alle Bereiche (nur wer den Bereich wählt), sonst der eigene. */
  departmentId?: string
  locationId?: string
}

/** Vorgaben des Dialogs (Server: `WarehouseListOptionsDto`). */
export interface WarehouseListOptions {
  /** Administrator oder Benutzer ohne Bereich: wählt den Bereich. */
  canChooseDepartment: boolean
  /** Der eigene Bereich als Vorbelegung. */
  departmentId: string | null
  /** Die zwei Bestelllisten sind angeschlossen. */
  demandAvailable: boolean
  /** Längster Zeitraum in Tagen, beide eingeschlossen. */
  maxRangeDays: number
  maxLabels: number
}

export interface WarehouseListPdf {
  blob: Blob
  fileName: string
  pageCount: number
}

/** Recht, mit dem der Server die Listen erzeugt (`WarehousePermissions.StockView`). */
export const warehousePrintPermission = 'warehouse.stock.view'

export const warehousePrintQueryKey = ['warehouse', 'print'] as const

export const warehousePrintOptionsQueryKey = [...warehousePrintQueryKey, 'options'] as const

const base = '/warehouse/lists'

export const warehousePrintApi = {
  options: () => api<WarehouseListOptions>(`${base}/options`),
}

/** Ein PDF zu erzeugen dauert länger als ein gewöhnlicher Aufruf. */
const pdfTimeoutMs = 120_000

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value)

const textOf = (value: unknown): string | undefined => (typeof value === 'string' && value !== '' ? value : undefined)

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

async function fetchPdf(path: string, init: { method: 'GET' | 'POST'; body?: unknown }, fallbackName: string): Promise<WarehouseListPdf> {
  let response: Response
  try {
    response = await fetch(`/api/v1${path}`, {
      method: init.method,
      // «X-Helios-Request» wie bei allen Aufrufen der Oberfläche (Schutz gegen untergeschobene Anfragen).
      headers: {
        Accept: 'application/pdf, application/problem+json',
        'X-Helios-Request': '1',
        ...(init.body === undefined ? {} : { 'Content-Type': 'application/json' }),
      },
      credentials: 'same-origin',
      body: init.body === undefined ? undefined : JSON.stringify(init.body),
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
  }
}

/** Erzeugt eine Liste (`POST /warehouse/lists/{kind}`). Wirft bei jeder Fehlerantwort einen {@link ApiError}. */
export function fetchWarehouseList(kind: WarehouseListKind, filter: WarehouseListFilter): Promise<WarehouseListPdf> {
  return fetchPdf(`${base}/${kind}`, { method: 'POST', body: filter }, 'Lagerliste.pdf')
}

/** Buchungsbeleg eines Vorgangs (`GET /warehouse/lists/bookings/{id}`), z. B. nach dem Buchen (Paket LB). */
export function fetchBookingReceipt(bookingId: string): Promise<WarehouseListPdf> {
  return fetchPdf(`${base}/bookings/${encodeURIComponent(bookingId)}`, { method: 'GET' }, 'Buchungsbeleg.pdf')
}

/** «300-00001» oder «30000001» → Zahl; leer → undefined; unlesbar → null. */
export function parseOrderNumber(text: string): number | undefined | null {
  const trimmed = text.trim()
  if (trimmed === '') {
    return undefined
  }
  const formatted = /^(\d{1,4})-(\d{1,5})$/.exec(trimmed)
  if (formatted) {
    return Number(formatted[1]) * 100_000 + Number(formatted[2])
  }
  return /^\d{1,9}$/.test(trimmed) ? Number(trimmed) : null
}

/** «2», «M2» oder «m2» → 2; leer → undefined; unlesbar → null. */
export function parseTaskNumber(text: string): number | undefined | null {
  const trimmed = text.trim().replace(/^m/i, '')
  if (trimmed === '') {
    return text.trim() === '' ? undefined : null
  }
  return /^\d{1,4}$/.test(trimmed) && Number(trimmed) > 0 ? Number(trimmed) : null
}

const dayMs = 86_400_000

/** Meldung zum Zeitraum wie auf dem Server (`ListRange.IsValid`); `undefined`, wenn er gültig ist. */
export function listRangeError(from: string, to: string, maxDays: number): string | undefined {
  if (from === '' || to === '') {
    return 'Bitte «Datum von» und «bis» wählen.'
  }
  const days = Math.round((Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / dayMs) + 1
  if (!Number.isFinite(days)) {
    return 'Bitte «Datum von» und «bis» wählen.'
  }
  if (days < 1) {
    return '«Datum bis» darf nicht vor «Datum von» liegen.'
  }
  return days > maxDays ? `Der Zeitraum darf höchstens ${maxDays} Tage umfassen.` : undefined
}
