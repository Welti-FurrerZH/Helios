import { api, ApiError, type ApiErrorDetail, timeoutSignal } from '../../../../lib/api'
import { wmsQueryRoot } from '../shared/wmsFormat'

// Maske «Lager-Auswertungen» (Paket OW; Entwurf «WMS-Masken» 2.10, 2.12, 4.9, 5.9, 8.4, 8.7). Die 16 Auswertungen
// ersetzen die Excel-Mappen im Ordner XS_Lager (XLS:146-241). Server: Paket OL, `api/v1/warehouse/wms/reports`
// (`GET` Definitionen · `POST {kind}/page` eine Seite · `POST {kind}/excel` die ganze Liste als Datei).

export const wmsReportPermissions = { view: 'warehouse.wms.reports.view' } as const

/** L01 bis L16 (`WmsReportKind`). */
export type WmsReportKind = number

/** L04 «Anzahl Paletten – Lagerort Total Datum»: liest den Lauf der Bestandshistorie (Nachtlauf) des Stichtags. */
export const wmsStockHistoryReportKind: WmsReportKind = 4

/** Felder der Filterzeile (`WmsReportFilterField`). */
export const wmsReportFilterFields = {
  client: 1,
  allClients: 2,
  date: 3,
  period: 4,
  orderNumber: 5,
  serialOrderFilter: 6,
  distance: 7,
} as const

/** Anzeige der Seriennummern in L13 (`WmsSerialOrderFilter`). */
export const wmsSerialOrderFilters = { all: 1, withOrder: 2, withoutOrder: 3 } as const

/** Art der Werte einer Spalte (`WmsReportValueKind`). */
export const wmsReportValueKinds = { text: 1, integer: 2, decimal: 3, percent: 4, date: 5, dateTime: 6 } as const

/** Zeilen je Seite der Anzeige (Entwurf 2.12). */
export const wmsReportPageSize = 100

export interface WmsReportColumn {
  key: string
  header: string
  kind: number
  widthChars: number
}

export interface WmsReportDefinition {
  kind: WmsReportKind
  /** «L01» bis «L16». */
  code: string
  title: string
  /** Mappe des Originals (Ordner XS_Lager). */
  legacyWorkbook: string
  filters: number[]
  columns: WmsReportColumn[]
  hasDynamicColumns: boolean
  description: string
}

/** Filter einer Auswertung; welche Felder gelten, sagt die Definition. Daten als «JJJJ-MM-TT». */
export interface WmsReportFilter {
  clientId: string | null
  allClients: boolean
  date: string | null
  from: string | null
  to: string | null
  orderNumber: number | null
  serialOrder: number | null
  distanceId: string | null
}

export type WmsReportCell = string | number | boolean | null

export interface WmsReportPage {
  kind: WmsReportKind
  columns: WmsReportColumn[]
  rows: WmsReportCell[][]
  totalCount: number
  /** Summenzeile über alle Zeilen; `null` = keine. */
  totals: WmsReportCell[] | null
  notes: string[]
}

export interface WmsReportFile {
  blob: Blob
  fileName: string
}

/** Lagerkunde der Filterzeile (`WmsReportClientOptionDto`; Recht der Listen allein, im Sichtbereich, ohne gelöschte). */
export interface WmsReportClientOption {
  id: string
  number: number
  abbreviation: string
  name: string
  isActive: boolean
}

export const wmsReportsQueryKey = [...wmsQueryRoot, 'reports'] as const
export const wmsReportDefinitionsQueryKey = [...wmsReportsQueryKey, 'definitions'] as const
export const wmsReportClientsQueryKey = [...wmsReportsQueryKey, 'clients'] as const
export const wmsReportPageQueryKey = (kind: WmsReportKind, filter: WmsReportFilter | null, page: number) =>
  [...wmsReportsQueryKey, 'page', kind, filter, page] as const

const base = '/warehouse/wms/reports'

/**
 * Frist der Seiten und des Excel-Exports (zehn Minuten; Abgleich T2, OW 11). Der Server rechnet für jede Seite die
 * ganze Tabelle bis `Helios:Warehouse:Wms:Reports:MaxExportRows` (100'000 Zeilen), weil die Summen über alle Zeilen
 * gehen; das dauert länger als die 30 s der übrigen Aufrufe. Definitionen und Lagerkunden behalten die Vorgabe.
 */
export const wmsReportTimeoutMs = 600_000

export const wmsReportsApi = {
  /** Definitionen der 16 Auswertungen. */
  definitions: () => api<WmsReportDefinition[]>(base),

  /**
   * Lagerkunden der Filterzeile mit dem Recht der Listen allein (die Mappen rufen ihre Prozedur mit dem Lagerkunden als
   * erstem Parameter); ohne diese Route bräuchte die Maske das Leserecht der Maske «Lagerkunde».
   */
  clients: () => api<WmsReportClientOption[]>(`${base}/clients`),

  /** Eine Seite (ab 1) einer Auswertung; mit der langen Frist {@link wmsReportTimeoutMs}. */
  page: (kind: WmsReportKind, filter: WmsReportFilter, page: number, pageSize = wmsReportPageSize) =>
    api<WmsReportPage>(`${base}/${kind}/page`, { method: 'POST', body: { filter, page, pageSize }, timeoutMs: wmsReportTimeoutMs }),

  /** Die ganze Auswertung als Excel-Datei (Rumpf: der Filter selbst); mit der langen Frist {@link wmsReportTimeoutMs}. */
  excel: (kind: WmsReportKind, filter: WmsReportFilter) => fetchExcel(`/api/v1${base}/${kind}/excel`, filter, 'Auswertung.xlsx'),
}

// ---- Excel ---------------------------------------------------------------------------------
// Eigener Abruf, weil `api` nur JSON liest; dieselbe lange Frist wie die Seiten.

const excelType = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value)

const textOf = (value: unknown): string | undefined => (typeof value === 'string' && value !== '' ? value : undefined)

const isTimeout = (failure: unknown): boolean => isRecord(failure) && failure.name === 'TimeoutError'

const timeoutError = () => new ApiError(0, 'helios.technical.timeout', 'Der Server antwortet nicht.', [])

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

async function fetchExcel(path: string, body: unknown, fallbackName: string): Promise<WmsReportFile> {
  let response: Response
  try {
    response = await fetch(path, {
      method: 'POST',
      // «X-Helios-Request» wie bei allen Aufrufen der Oberfläche (Schutz gegen untergeschobene Anfragen).
      headers: { Accept: `${excelType}, application/problem+json`, 'Content-Type': 'application/json', 'X-Helios-Request': '1' },
      credentials: 'same-origin',
      body: JSON.stringify(body),
      // Gilt bis zum Ende der Antwort, also auch für das Lesen der Datei weiter unten.
      signal: timeoutSignal(wmsReportTimeoutMs),
    })
  } catch (failure) {
    throw isTimeout(failure) ? timeoutError() : new ApiError(0, 'helios.technical.unreachable', 'Der Server ist nicht erreichbar.', [])
  }

  if (!response.ok) {
    let problemBody: unknown
    try {
      problemBody = await response.json()
    } catch {
      problemBody = undefined
    }
    const problem = isRecord(problemBody) ? problemBody : {}
    const fallback = response.status === 401 ? 'Die Sitzung ist abgelaufen. Bitte neu anmelden.' : `Unerwarteter Fehler (HTTP ${response.status}).`
    throw new ApiError(
      response.status,
      textOf(problem.code) ?? 'helios.technical.unexpected',
      textOf(problem.detail) ?? textOf(problem.title) ?? fallback,
      detailsOf(problem.errors),
    )
  }

  let blob: Blob
  try {
    blob = await response.blob()
  } catch (failure) {
    // Frist abgelaufen oder Verbindung abgerissen, während die Datei kam: als Fehler der API melden.
    throw isTimeout(failure) ? timeoutError() : new ApiError(0, 'helios.technical.unreachable', 'Der Server ist nicht erreichbar.', [])
  }
  return { blob: blob.type === excelType ? blob : new Blob([blob], { type: excelType }), fileName: fileNameOf(response, fallbackName) }
}

/** Bietet die Datei im Browser zum Speichern an. */
export function saveFile(file: WmsReportFile): void {
  const url = URL.createObjectURL(file.blob)
  const link = document.createElement('a')
  link.href = url
  link.download = file.fileName
  document.body.appendChild(link)
  link.click()
  link.remove()
  // Erst nach dem Klick freigeben, sonst bricht der Download in manchen Browsern ab.
  window.setTimeout(() => URL.revokeObjectURL(url), 1_000)
}

/** Meldung eines Fehlers für die Maske. */
export function reportErrorText(failure: unknown): string {
  if (failure instanceof ApiError) {
    const detail = failure.details.find((entry) => entry.message !== failure.message)?.message
    return detail ? `${failure.message} ${detail}` : failure.message
  }
  return failure instanceof Error ? failure.message : String(failure)
}
