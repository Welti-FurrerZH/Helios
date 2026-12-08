import { api } from '../../../lib/api'
import type { StockBookingResult } from '../bookings/bookingsApi'
import type { PageOf } from '../structure/structureApi'

// Schnittstelle der Maske «Lager Inventur» (Entwurf «Lager» 8.4 «L5»; Server:
// `WarehouseInventoriesController`, `api/v1/warehouse/inventories`). Rechte (`warehouse.inventory.view`,
// `warehouse.inventory.edit`) und Bereich (R-L46) prüft der Server; die Maske sperrt nur, was er ohnehin
// ablehnt, und folgt dafür den Angaben `can…` des Laufs.

/** Status eines Laufs (Liste 1376): 1 erfasst, 2 komprimiert, 3 verbucht, 4 abgeschlossen ohne Verbuchung. */
export type InventoryStatus = 1 | 2 | 3 | 4

/** Status in der Reihenfolge der Auswahl im Suchdialog, mit dem Wortlaut des Originals. */
export const inventoryStatusOptions: ReadonlyArray<{ status: InventoryStatus; name: string }> = [
  { status: 1, name: 'erfasst' },
  { status: 2, name: 'komprimiert, vorbereitet für Verbuchung' },
  { status: 3, name: 'verbucht' },
  { status: 4, name: 'Abgeschlossen ohne Verbuchung' },
]

/** Treffer im Dialog «Inventur suchen». */
export interface InventoryRunRow {
  id: string
  /** «Inventar ID». */
  number: number
  name: string
  /** ISO-Datum der Inventur. */
  date: string
  status: number
  statusText: string
  departmentId: string | null
  departmentName: string
}

/** Zeile des Reiters «Vergleich und Korrektur» (R-L43). */
export interface InventoryComparisonRow {
  locationId: string
  itemId: string
  /** Leer bei «nicht gezählt». */
  lineId: string | null
  itemName: string
  /** «Menge Inventar». */
  countedQuantity: number
  /** «Menge an Lager»: heute, bei einer verbuchten Zeile beim Verbuchen; leer, wenn nichts festgehalten wurde. */
  systemQuantity: number | null
  /** Die verbuchte Korrektur; leer vor dem Verbuchen. */
  correctedQuantity: number | null
  locationPath: string
  /** Bestand an einem gezählten Ort ohne Zählung. */
  isUncounted: boolean
  isBooked: boolean
  /** Für diese Zeile lässt sich eine Korrektur eintragen. */
  canCorrect: boolean
}

/** Zeile des Reiters «Inventardetail (komprimiert)». */
export interface InventoryLine {
  id: string
  locationId: string
  itemId: string
  itemName: string
  quantity: number
  /** 1 Einlagerung, 2 Auslagerung; leer ohne Korrekturbewegung. */
  moveKind: number | null
  moveKindText: string
  status: number
  statusText: string
  locationPath: string
}

/** Zeile des Reiters «Inventar Journal». */
export interface InventoryCount {
  id: string
  /** Fehlt bei übernommenen Zählungen, deren Ort es nicht mehr gibt. */
  locationId: string | null
  itemId: string | null
  itemName: string
  quantity: number
  serialNumber: string
  status: number
  statusText: string
  locationPath: string
  canRemove: boolean
}

/** Ein Inventurlauf mit Vergleich und Inventurzeilen. */
export interface InventoryRun {
  id: string
  number: number
  name: string
  date: string
  status: number
  statusText: string
  departmentId: string | null
  departmentName: string
  countTotal: number
  /** Zählungen, die noch nicht komprimiert sind. */
  openCountTotal: number
  canRename: boolean
  canAddCount: boolean
  canCompress: boolean
  canBook: boolean
  comparison: InventoryComparisonRow[]
  lines: InventoryLine[]
  /** Versionsmarke für «Bezeichnung ändern», «komprimieren» und «verbuchen». */
  version: number
  /** Aus dem Altsystem übernommen (Reg. C-088): nur ansehen, nur die Bezeichnung lässt sich ändern. */
  isHistory: boolean
}

/** Vorgaben der Maske. */
export interface InventoryOptions {
  canEdit: boolean
  /** Nur ein Administrator (oder ein Benutzer ohne Bereich) wählt den Bereich. */
  canChooseDepartment: boolean
  departmentId: string | null
  departments: Array<{ id: string; name: string }>
}

export interface InventorySearchParams {
  departmentId?: string
  name?: string
  /** ISO-Datum; nur mit gesetztem Häkchen (F-L30). */
  date?: string
  status?: number
  page: number
  pageSize: number
}

export interface InventoryCountInput {
  locationId: string
  itemId: string
  quantity: number
  serialNumber: string | null
}

/** Korrektur einer Zeile des Vergleichs. */
export interface InventoryCorrectionInput {
  locationId: string
  itemId: string
  correctedQuantity: number
  /** «Menge an Lager», wie die Maske sie zeigte: Hat sich der Bestand seither geändert, lehnt der Server ab (409). */
  expectedSystemQuantity: number | null
  /**
   * «Menge Inventar», wie die Maske sie zeigte: Wurde seither nachgezählt und erneut komprimiert, lehnt der
   * Server ab (409). Die Versionsmarke des Laufs allein deckt Änderungen nur an Zählungen und Zeilen nicht ab.
   */
  expectedCountedQuantity: number | null
}

/** Grenzen wie auf dem Server (`WarehouseValues`, `InventoryLimits`). */
export const inventoryLimits = {
  name: 200,
  serialNumber: 100,
  maxQuantity: 9_999_999_999.99,
  maxCorrections: 2000,
} as const

/** Seitengrösse im Dialog «Inventur suchen». */
export const inventorySearchPageSize = 50

/** Seitengrösse des Reiters «Inventar Journal». */
export const inventoryCountPageSize = 100

export const inventoryQueryKey = ['warehouse', 'inventory'] as const

export const inventoryOptionsQueryKey = [...inventoryQueryKey, 'options'] as const

export const inventoryRunQueryKey = (id: string) => [...inventoryQueryKey, 'run', id] as const

/** Gemeinsamer Anfang der Seiten des Journals eines Laufs (zum Verwerfen nach jeder Änderung). */
export const inventoryCountsQueryKey = (id: string) => [...inventoryQueryKey, 'counts', id] as const

export const inventoryCountPageQueryKey = (id: string, page: number) => [...inventoryCountsQueryKey(id), page] as const

export const inventorySearchQueryKey = (params: InventorySearchParams) => [...inventoryQueryKey, 'search', params] as const

const base = '/warehouse/inventories'

function searchQuery(params: InventorySearchParams): string {
  const parameters = new URLSearchParams()
  if (params.departmentId) {
    parameters.set('departmentId', params.departmentId)
  }
  if (params.name) {
    parameters.set('name', params.name)
  }
  if (params.date) {
    parameters.set('date', params.date)
  }
  if (params.status !== undefined) {
    parameters.set('status', String(params.status))
  }
  parameters.set('page', String(params.page))
  parameters.set('pageSize', String(params.pageSize))
  return parameters.toString()
}

export const inventoryApi = {
  /** Recht «ändern», eigener Bereich, Bereiche des Suchdialogs. */
  options: () => api<InventoryOptions>(`${base}/options`),

  /** Läufe nach Bezeichnung sortiert, geblättert (R-L46). */
  search: (params: InventorySearchParams) => api<PageOf<InventoryRunRow>>(`${base}?${searchQuery(params)}`),

  /** Der Lauf mit Vergleich und Inventurzeilen; auch «Aktualisieren». */
  get: (id: string) => api<InventoryRun>(`${base}/${id}`),

  /** Die Zählungen in der Reihenfolge der Erfassung, geblättert. */
  counts: (id: string, page: number, pageSize = inventoryCountPageSize) =>
    api<PageOf<InventoryCount>>(`${base}/${id}/counts?page=${page}&pageSize=${pageSize}`),

  /** Legt einen Lauf an (R-L40); Antwort: der neue Lauf. */
  create: (name: string) => api<InventoryRun>(base, { method: 'POST', body: { name } }),

  /** «Bezeichnung ändern» (R-L45); Antwort: der neu gelesene Lauf. */
  rename: (id: string, version: number, name: string) => api<InventoryRun>(`${base}/${id}/name`, { method: 'PUT', body: { version, name } }),

  /** «Zählung erfassen» (R-L41); Antwort: der neu gelesene Lauf. */
  addCount: (id: string, input: InventoryCountInput) => api<InventoryRun>(`${base}/${id}/counts`, { method: 'POST', body: input }),

  /** Löscht eine erfasste, noch nicht komprimierte Zählung; Antwort: der neu gelesene Lauf. */
  removeCount: (id: string, countId: string) => api<InventoryRun>(`${base}/${id}/counts/${countId}`, { method: 'DELETE' }),

  /** «Inventardaten komprimieren» (R-L42); Antwort: der neu gelesene Lauf. */
  compress: (id: string, version: number) => api<InventoryRun>(`${base}/${id}/compress`, { method: 'POST', body: { version } }),

  /**
   * «Speichern»: verbucht die Korrekturen in einem Schritt (R-L44). Fehler je Zeile stehen in `issues`
   * (`lineNumber` = Stelle in `corrections`, ab 1); dann ist nichts verbucht. Eine abgelehnte Korrektur (Regel
   * oder 409) nennt in der Meldung Stelle, Artikel und Lagerort.
   */
  book: (id: string, version: number, corrections: InventoryCorrectionInput[]) =>
    api<StockBookingResult>(`${base}/${id}/book`, { method: 'POST', body: { version, corrections } }),
}

/**
 * Liest eine Menge ab 0 mit höchstens zwei Nachkommastellen (Punkt oder Komma, Hochkomma als
 * Tausendertrennzeichen). `undefined` für ein leeres Feld, `null`, wenn der Text keine solche Menge ist.
 */
export function parseInventoryQuantity(text: string): number | null | undefined {
  const clean = text.trim().replace(/['’\s]/g, '').replace(',', '.')
  if (clean === '') {
    return undefined
  }
  if (!/^\d+(\.\d{1,2})?$/.test(clean)) {
    return null
  }
  const value = Number(clean)
  return Number.isFinite(value) && value <= inventoryLimits.maxQuantity ? value : null
}

/** Schlüssel einer Zeile des Vergleichs: Ort und Artikel. */
export const comparisonKey = (row: { locationId: string; itemId: string }) => `${row.locationId}:${row.itemId}`

/** Meldung eines gescheiterten Aufrufs. */
export const inventoryMessageOf = (failure: unknown): string => (failure instanceof Error ? failure.message : 'Der Aufruf ist gescheitert.')
