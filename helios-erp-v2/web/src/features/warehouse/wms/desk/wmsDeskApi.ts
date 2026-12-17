import { api } from '../../../../lib/api'
import type { BookingMode } from '../../bookings/bookingsApi'

// Aufrufe der Handbuchung der Kundenartikel im Reiter «Artikel-Lagerung» der Maske «Lager» (Entwurf
// Teil 2 4.8 WR-M75 bis WR-M79, 5.8, 8.6; Server Paket WH: `WmsDeskBookingsController`,
// `api/v1/warehouse/wms/desk-bookings`, Kern 8.9). Rechte und Sichtbereich prüft der Server:
// Zeile «Lagerkunde», Auswahllisten und Vorprüfung mit `warehouse.stock.view` und
// `warehouse.wms.deskbookings.view`, Buchen mit `warehouse.stock.edit` und `warehouse.wms.deskbookings.edit`.

/** Rechte der Handbuchung (Entwurf 3.5, Maske `WmsDeskBooking` ohne Menüeintrag). */
export const deskPermissions = {
  stockView: 'warehouse.stock.view',
  stockEdit: 'warehouse.stock.edit',
  view: 'warehouse.wms.deskbookings.view',
  edit: 'warehouse.wms.deskbookings.edit',
} as const

/** Grenzen wie `WmsDeskLimits` auf dem Server. */
export const deskLimits = {
  maxLines: 200,
  maxSerials: 2_000,
  maxDescriptionLength: 1_000,
  maxSearchLength: 100,
  itemPageSize: 100,
  maxItemPageSize: 200,
  sourceTake: 200,
  targetTake: 100,
  taskPageSize: 50,
} as const

/** Richtung einer Kundenartikel-Zeile (Kern `WmsDirection`): 1 Auslagern (Lieferung), 2 Einlagern (Rücknahme). */
export type WmsDirection = 1 | 2

/** Lagerkunde der Auswahl «Lagerkunde» (`WmsDeskClientDto`). */
export interface WmsDeskClient {
  clientId: string
  number: number
  abbreviation: string
  name: string
}

/**
 * Gruppe der Auswahl «Artikelgruppe» (`WmsDeskGroupDto`): Gruppen der Kundenartikel des Lagerkunden, vom Server nach
 * Reihenfolge und Name sortiert wie das Original (`usp_ITEM_GetItemGroup.sql:157`).
 */
export interface WmsDeskGroup {
  groupId: string
  number: string
  name: string
}

/** Ein Kundenartikel der Auswahl (`WmsDeskItemDto`). */
export interface WmsDeskItem {
  itemId: string
  clientId: string
  number: string
  name: string
  groupId: string | null
  groupName: string
  hasSerialNumbers: boolean
  hasAssetNumber: boolean
  stock: number
  reserved: number
}

/** Ein Quellfach mit Bestand und Zahl der Seriennummern an Lager (`WmsDeskSourceDto`). */
export interface WmsDeskSource {
  locationId: string
  code: string
  path: string
  quantity: number
  serialCount: number
}

/** Ein Zielfach unter einem WMS-Lagerhaus (`WmsDeskTargetDto`). */
export interface WmsDeskTarget {
  locationId: string
  code: string
  path: string
}

/** Seriennummer an Lager im Fach (`WmsDeskSerialDto`). */
export interface WmsDeskSerial {
  serialId: string
  number: string
  state: number
  stateText: string
}

/** Ergebnis der Vorprüfung je Nummer (`WmsDeskSerialCheckDto`); `rule` leer = buchbar. */
export interface WmsDeskSerialCheck {
  number: string
  isKnown: boolean
  state: number | null
  locationCode: string | null
  rule: string | null
  message: string | null
  isWarning: boolean
}

/** Etappe im Dialog «aus Auftrag übernehmen» (`WmsDeskTaskDto`); eine fremde Sperre in `lockedByName`. */
export interface WmsDeskTask {
  taskId: string
  dossierNumber: number | null
  orderNumber: number
  taskNumber: number
  dateFrom: string
  customerName: string
  openLineCount: number
  lockedByName: string | null
}

/** Vorgeschlagene Zeile einer Etappe (`WmsDeskLineProposalDto`); Quelle nur, wenn genau ein Fach Bestand hat. */
export interface WmsDeskLineProposal {
  lineId: string
  itemId: string
  itemNumber: string
  itemName: string
  hasSerialNumbers: boolean
  openQuantity: number
  sourceLocationId: string | null
  sourceCode: string | null
}

/** Eine Zeile der Buchung (`WmsDeskLineInput`); `lineNumber` = Platz in der Liste ab 1. */
export interface WmsDeskLineInput {
  lineNumber: number
  itemId: string
  quantity: number
  serialNumbers: string[] | null
  sourceLocationId: string | null
  targetLocationId: string | null
  description: string
}

/** Buchung (`BookWmsDeskRequest`). */
export interface BookWmsDeskInput {
  bookingId: string
  clientId: string
  mode: BookingMode
  taskId: string | null
  registerNewSerials: boolean
  lines: WmsDeskLineInput[]
}

/** Meldung zu einer Zeile (`WmsBookingIssue`); `lineNumber` 0 = die ganze Buchung. */
export interface WmsBookingIssue {
  lineNumber: number
  rule: string
  message: string
  isWarning: boolean
}

/** Ergebnis einer Buchung (`WmsBookingResult`); `applied` false = nichts gebucht, Fehler in `issues`. */
export interface WmsBookingResult {
  bookingId: string
  applied: boolean
  wasRepeated: boolean
  serialCount: number
  quantity: number
  issues: WmsBookingIssue[]
  movementIds: string[]
}

/** Vorprüfung der Seriennummern (`CheckWmsDeskSerialsRequest`). */
export interface CheckWmsDeskSerialsInput {
  clientId: string
  itemId: string
  mode: BookingMode
  sourceLocationId: string | null
  forTask: boolean
  registerNewSerials: boolean
  numbers: string[]
}

/** Seite einer geblätterten Liste (`PagedResult`). */
export interface DeskPage<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

export interface DeskItemSearch {
  clientId: string
  search?: string
  groupId?: string
  page?: number
  pageSize?: number
}

const base = '/warehouse/wms/desk-bookings'

function query(values: Record<string, string | number | undefined>): string {
  const parameters = new URLSearchParams()
  for (const [name, value] of Object.entries(values)) {
    if (value !== undefined && value !== '') {
      parameters.set(name, String(value))
    }
  }
  const text = parameters.toString()
  return text === '' ? '' : `?${text}`
}

const trimmed = (text: string | undefined) => text?.trim().slice(0, deskLimits.maxSearchLength)

/** Abfrageschlüssel der Handbuchung. */
export const wmsDeskQueryKey = ['warehouse', 'wms', 'desk'] as const

export const wmsDeskClientsQueryKey = [...wmsDeskQueryKey, 'clients'] as const

export const wmsDeskGroupsQueryKey = (clientId: string) => [...wmsDeskQueryKey, 'groups', clientId] as const

export const wmsDeskItemsQueryKey = (search: DeskItemSearch) =>
  [...wmsDeskQueryKey, 'items', search.clientId, search.search ?? '', search.groupId ?? null, search.page ?? 1, search.pageSize ?? deskLimits.itemPageSize] as const

export const wmsDeskSourcesQueryKey = (itemId: string) => [...wmsDeskQueryKey, 'sources', itemId] as const

export const wmsDeskTargetsQueryKey = (search: string) => [...wmsDeskQueryKey, 'targets', search] as const

export const wmsDeskSerialsQueryKey = (itemId: string, locationId: string) => [...wmsDeskQueryKey, 'serials', itemId, locationId] as const

export const wmsDeskTasksQueryKey = (clientId: string, direction: WmsDirection, search: string, page: number) =>
  [...wmsDeskQueryKey, 'tasks', clientId, direction, search, page] as const

export const wmsDeskApi = {
  /** Bucht alle Zeilen oder keine; dieselbe `bookingId` noch einmal liefert das erste Ergebnis (WR-40). */
  book: (input: BookWmsDeskInput) => api<WmsBookingResult>(base, { method: 'POST', body: input }),

  /** Aktive Lagerkunden im Sichtbereich (`ListWmsDeskClients`). */
  clients: () => api<WmsDeskClient[]>(`${base}/clients`),

  /** Gruppen der Kundenartikel des Lagerkunden (`ListWmsDeskGroups`, unter den Rechten der Handbuchung). */
  groups: (clientId: string) => api<WmsDeskGroup[]>(`${base}/groups${query({ clientId })}`),

  /** Aktive Kundenartikel des Lagerkunden, nach Gruppe und Suche. */
  items: (search: DeskItemSearch) =>
    api<DeskPage<WmsDeskItem>>(
      `${base}/items${query({
        clientId: search.clientId,
        search: trimmed(search.search),
        groupId: search.groupId,
        page: search.page ?? 1,
        pageSize: Math.min(search.pageSize ?? deskLimits.itemPageSize, deskLimits.maxItemPageSize),
      })}`,
    ),

  /** Ein Kundenartikel; `null`, wenn der Artikel kein Kundenartikel ist (Antwort 204). */
  item: async (itemId: string): Promise<WmsDeskItem | null> => (await api<WmsDeskItem | undefined>(`${base}/items/${itemId}`)) ?? null,

  /** Fächer mit Bestand des Kundenartikels im Sichtbereich, nach Platzcode. */
  sources: (itemId: string, search?: string, take: number = deskLimits.sourceTake) =>
    api<WmsDeskSource[]>(`${base}/sources${query({ itemId, search: trimmed(search), take })}`),

  /** Zielfächer unter den WMS-Lagerhäusern im Sichtbereich (keine Container, keine Liftvans). */
  targets: (search: string, take: number = deskLimits.targetTake) => api<WmsDeskTarget[]>(`${base}/targets${query({ search: trimmed(search), take })}`),

  /** Seriennummern des Kundenartikels an Lager (Zustand 1, 2) im Fach. */
  serials: (itemId: string, locationId: string) => api<WmsDeskSerial[]>(`${base}/serials${query({ itemId, locationId })}`),

  /** Vorprüfung der Seriennummern: je Nummer Zustand, Fach und Meldung (WR-M77). */
  checkSerials: (input: CheckWmsDeskSerialsInput) => api<WmsDeskSerialCheck[]>(`${base}/serials/check`, { method: 'POST', body: input }),

  /** Etappen des Lagerkunden mit offenen Kundenartikel-Zeilen der Richtung (WR-M78). */
  tasks: (clientId: string, direction: WmsDirection, search: string, page: number) =>
    api<DeskPage<WmsDeskTask>>(`${base}/tasks${query({ clientId, direction, search: trimmed(search), page, pageSize: deskLimits.taskPageSize })}`),

  /** Offene Zeilen der Etappe in der Richtung; mehr als 200 lehnt der Server ab (`wms.desk.task_too_large`). */
  taskLines: (taskId: string, direction: WmsDirection) => api<WmsDeskLineProposal[]>(`${base}/tasks/${taskId}/lines${query({ direction })}`),
}

/** Richtung der Etappen zum Unterreiter: auslagern → 1 (Lieferung), einlagern → 2 (Rücknahme); umlagern hat keine. */
export function directionOf(mode: BookingMode): WmsDirection | null {
  return mode === 2 ? 1 : mode === 1 ? 2 : null
}
