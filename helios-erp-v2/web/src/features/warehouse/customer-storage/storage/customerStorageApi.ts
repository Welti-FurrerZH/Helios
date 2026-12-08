import { useQuery } from '@tanstack/react-query'
import { api } from '../../../../lib/api'
import type { GoodVersion, LineMoveType, StoragePage } from '../shared/storageFormat'

// Aufrufe der Maske «Kundenlager» (Entwurf Kundenlager 8.4 «K3»; Server: `CustomerStorageController`,
// `api/v1/warehouse/customer-storage`). Rechte und Bereich prüft der Server; die Maske blendet nur aus.

/** Angeschlossene Teile (`CustomerStorageCapabilitiesDto`). */
export interface StorageCapabilities {
  /** Aufträge angeschlossen; ohne sie ist die Maske nicht benutzbar. */
  orders: boolean
  names: boolean
  /** Suche über die Re.-Nr.; sonst ausgeblendet. */
  invoiceSearch: boolean
  /** Briefkopf im Druck; sonst druckt der Server ohne. */
  printLayout: boolean
}

/** Kriterien der Suche (`StorageOrderSearch`); leere Angaben schränken nicht ein. */
export interface StorageOrderSearchParams {
  departmentId?: string
  branchId?: string
  orderNumberFrom?: number
  orderNumberTo?: number
  taskDateFrom?: string
  taskDateTo?: string
  title?: string
  invoiceNumberFrom?: number
  invoiceNumberTo?: number
  dossierId?: string
  responsibleUserId?: string
  externalUserId?: string
  owner?: string
  goodNumber?: number
  customerIds?: string[]
  page: number
  pageSize: number
}

/** Trefferzeile der Suche (`StorageOrderRowDto`). */
export interface StorageOrderRow {
  orderId: string
  number: number
  orderDate: string
  customerId: string | null
  customerName: string
  dossierNumber: number | null
  /** Das Dossier ist inaktiv (oder gelöscht): der Auftrag bleibt erreichbar (A-KL-23). */
  isDossierInactive: boolean
}

export interface StorageOrderHeader {
  orderId: string
  number: number
  dossierId: string | null
  dossierNumber: number | null
  customerId: string | null
  customerName: string
  address: string
  departmentId: string
  createdBy: string
  createdAt: string
  modifiedBy: string | null
  modifiedAt: string | null
}

/** Lagermiete-Zeile des Auftrags (`StorageRentLineDto`), Reiter «Artikel». */
export interface StorageRentLine {
  id: string
  itemNumber: string
  itemName: string
  quantity: number
  returnedQuantity: number
  balance: number
  /** Datum (Valuta) der ersten Buchung. */
  enteredOn: string | null
  isClosed: boolean
  createdBy: string
  createdAt: string
  modifiedBy: string | null
  modifiedAt: string | null
  version: number
}

/** Gut einer Lagermiete-Zeile (`StoredGoodDto`), Reiter «Güter». */
export interface StoredGood {
  id: string
  uniqueNumber: number
  labelNumber: number | null
  quantity: number
  returnedQuantity: number
  balance: number
  locationId: string | null
  locationPath: string
  netWeight: number
  owner: string
  description: string
  remarks: string
  storedSince: string | null
  rentAccountLineId: string | null
  createdBy: string
  createdAt: string
  modifiedBy: string | null
  modifiedAt: string | null
  version: number
}

/** Geöffneter Auftrag (`StorageOrderDto`). */
export interface StorageOrder {
  header: StorageOrderHeader
  lines: StorageRentLine[]
  goods: StoredGood[]
  /** Lagermiete-Positionen des Auftrags, für die noch keine Zeile besteht (Konto noch nicht eröffnet). */
  missingLineCount: number
  canEdit: boolean
}

/** Zeile des oberen Journals (`RentJournalRowDto`). */
export interface RentJournalRow {
  id: string
  itemNumber: string
  itemName: string
  moveType: LineMoveType
  quantity: number
  text: string
  valueDate: string
  movedAt: string
}

/** Zeile des unteren Journals (`GoodsJournalRowDto`). */
export interface GoodsJournalRow {
  id: string
  goodId: string
  goodDescription: string
  uniqueNumber: number
  labelNumber: number | null
  /** 1 Einlagerung, 2 Auslagerung, 3 Umlagerung. */
  movement: number
  quantity: number
  text: string
  fromPath: string
  toPath: string
  valueDate: string
  movedAt: string
  orderNumber: number | null
}

/** Zeile der «Auswahl» (`SelectableGoodDto`): Gut des Kunden, nicht an Lager, mit Menge. */
export interface SelectableGood {
  id: string
  uniqueNumber: number
  labelNumber: number | null
  description: string
  owner: string
  quantity: number
  netWeight: number
  version: number
}

/** Buchung auf die Lagermiete-Zeile (`StorageLineBookingRequest`). */
export interface LineBookingInput {
  version: number
  moveType: LineMoveType
  quantity: number
  valueDate: string
  bookingText: string | null
}

/** Art der Buchung am Gut (`GoodsBookingKind`). */
export const goodBookingKinds = { storeIn: 1, remove: 2 } as const
export type GoodBookingKind = (typeof goodBookingKinds)[keyof typeof goodBookingKinds]

/** Buchung am Gut (`StorageGoodBookingRequest`). */
export interface GoodBookingInput {
  version: number
  kind: GoodBookingKind
  quantity: number
  valueDate: string
  bookingText: string | null
}

/** Zeile der Gütertabelle zum Speichern (`GoodPlacement`). */
export interface GoodPlacement {
  goodId: string
  expectedVersion: number
  locationId: string | null
  netWeight: number
}

export interface StoreGoodsResult {
  storedIn: number
  relocated: number
  unchanged: number
}

/** Listen der Maske (Entwurf 5.7); 12 braucht keinen Auftrag. */
export const storageLists = [
  { kind: 1, title: 'Inventarliste ohne Lagerort' },
  { kind: 2, title: 'Inventarliste mit Lagerort' },
  { kind: 3, title: 'Kundenlager Lagerjournal und Inventar' },
  { kind: 12, title: 'Kundenlager Lagerliste' },
] as const
export type StorageListKind = (typeof storageLists)[number]['kind']

/** Geschäftsregeln, die die Maske gesondert behandelt. */
export const storageRules = {
  noWarehouseRentPositions: 'warehouse.customerstorage.no_warehouse_rent_positions',
} as const

/** Zeilen je Seite: Suche und Auswahl 50, Journale 100; `refresh` liest die «Auswahl» in grossen Seiten nach (der Server nimmt höchstens 200). */
export const storagePageSizes = { search: 50, selection: 50, journal: 100, quickSearch: 20, refresh: 200 } as const

export const customerStorageQueryKey = ['warehouse', 'customer-storage'] as const
export const storageCapabilitiesQueryKey = [...customerStorageQueryKey, 'capabilities'] as const
export const storageSearchQueryKey = (params: StorageOrderSearchParams) => [...customerStorageQueryKey, 'search', params] as const
/** Alles zu einem Auftrag (Kopf, Zeilen, Güter, Journale, Auswahl) beginnt mit diesem Schlüssel. */
export const storageOrderScopeQueryKey = (orderId: string) => [...customerStorageQueryKey, 'order', orderId] as const
export const storageOrderQueryKey = (orderId: string) => [...storageOrderScopeQueryKey(orderId), 'detail'] as const
export const storageRentJournalQueryKey = (orderId: string, page: number) => [...storageOrderScopeQueryKey(orderId), 'rent-journal', page] as const
export const storageGoodsJournalQueryKey = (orderId: string, page: number) => [...storageOrderScopeQueryKey(orderId), 'goods-journal', page] as const
export const storageSelectableQueryKey = (orderId: string, search: string, page: number) =>
  [...storageOrderScopeQueryKey(orderId), 'selectable-goods', search, page] as const

const base = '/warehouse/customer-storage'

/** Pfad der Suche (ohne Abfrageteil). */
export const storageSearchPath = `${base}/orders`

/** Abfrageteil der Suche; jeder Kunde steht als eigenes `customerIds` darin. */
export function storageSearchQuery(params: StorageOrderSearchParams): string {
  const query = new URLSearchParams()
  const set = (name: string, value: string | number | undefined) => {
    if (value !== undefined && value !== '') {
      query.set(name, String(value))
    }
  }
  set('departmentId', params.departmentId)
  set('branchId', params.branchId)
  set('orderNumberFrom', params.orderNumberFrom)
  set('orderNumberTo', params.orderNumberTo)
  set('taskDateFrom', params.taskDateFrom)
  set('taskDateTo', params.taskDateTo)
  set('title', params.title)
  set('invoiceNumberFrom', params.invoiceNumberFrom)
  set('invoiceNumberTo', params.invoiceNumberTo)
  set('dossierId', params.dossierId)
  set('responsibleUserId', params.responsibleUserId)
  set('externalUserId', params.externalUserId)
  set('owner', params.owner)
  set('goodNumber', params.goodNumber)
  for (const customerId of params.customerIds ?? []) {
    query.append('customerIds', customerId)
  }
  set('page', params.page)
  set('pageSize', params.pageSize)
  return query.toString()
}

const paging = (page: number, pageSize: number) => `page=${page}&pageSize=${pageSize}`

export const customerStorageApi = {
  capabilities: () => api<StorageCapabilities>(`${base}/capabilities`),

  search: (params: StorageOrderSearchParams) => api<StoragePage<StorageOrderRow>>(`${storageSearchPath}?${storageSearchQuery(params)}`),

  order: (orderId: string) => api<StorageOrder>(`${base}/orders/${orderId}`),

  rentJournal: (orderId: string, page: number) =>
    api<StoragePage<RentJournalRow>>(`${base}/orders/${orderId}/rent-journal?${paging(page, storagePageSizes.journal)}`),

  goodsJournal: (orderId: string, page: number) =>
    api<StoragePage<GoodsJournalRow>>(`${base}/orders/${orderId}/goods-journal?${paging(page, storagePageSizes.journal)}`),

  selectableGoods: (orderId: string, search: string, page: number, pageSize: number = storagePageSizes.selection) => {
    const query = new URLSearchParams()
    if (search !== '') {
      query.set('search', search)
    }
    query.set('page', String(page))
    query.set('pageSize', String(pageSize))
    return api<StoragePage<SelectableGood>>(`${base}/orders/${orderId}/selectable-goods?${query.toString()}`)
  },

  /** Eröffnet das Lagermiete-Konto des Auftrags bzw. ergänzt fehlende Zeilen; wiederholbar. */
  openAccount: (orderId: string) => api<{ accountId: string; createdLines: number }>(`${base}/orders/${orderId}/account`, { method: 'POST' }),

  bookLine: (lineId: string, input: LineBookingInput) => api<void>(`${base}/lines/${lineId}/bookings`, { method: 'POST', body: input }),

  setLineClosed: (lineId: string, version: number, isClosed: boolean) =>
    api<void>(`${base}/lines/${lineId}/closed`, { method: 'PUT', body: { version, isClosed } }),

  /** «Speichern» der Gütertabelle: geänderte und neue Zeilen, Valuta einmal; alles oder nichts. */
  storeGoods: (orderId: string, rentAccountLineId: string, valueDate: string, goods: GoodPlacement[]) =>
    api<StoreGoodsResult>(`${base}/orders/${orderId}/goods/store`, { method: 'POST', body: { rentAccountLineId, valueDate, goods } }),

  bookGood: (goodId: string, input: GoodBookingInput) => api<void>(`${base}/goods/${goodId}/bookings`, { method: 'POST', body: input }),

  /** «Teilauslagerung»; liefert die Anzahl ausgelagerter Güter. */
  removeGoods: (orderId: string, goods: GoodVersion[]) => api<number>(`${base}/orders/${orderId}/goods/remove`, { method: 'POST', body: { goods } }),
}

/** Pfad der Listen 1 bis 3 eines Auftrags; der Stichtag gilt für 1 und 2. */
export function storageListPath(orderId: string, kind: 1 | 2 | 3, cutoff: string): string {
  const query = new URLSearchParams({ kind: String(kind) })
  if (kind !== 3 && cutoff !== '') {
    query.set('cutoff', cutoff)
  }
  return `${base}/orders/${orderId}/print?${query.toString()}`
}

/** Pfad der Liste 12 «Kundenlager Lagerliste»; ohne Bereich alle (Administrator), ohne Lager alle Lager. */
export function occupancyListPath(departmentId: string, warehouseId: string): string {
  const query = new URLSearchParams()
  if (departmentId !== '') {
    query.set('departmentId', departmentId)
  }
  if (warehouseId !== '') {
    query.set('warehouseId', warehouseId)
  }
  const text = query.toString()
  return `${base}/print/occupancy${text === '' ? '' : `?${text}`}`
}

// ---- Abfragen der Maske ---------------------------------------------------------------------------

export function useStorageCapabilities() {
  return useQuery({ queryKey: storageCapabilitiesQueryKey, queryFn: customerStorageApi.capabilities, staleTime: 60_000 })
}

export function useStorageOrder(orderId: string | null) {
  return useQuery({
    queryKey: storageOrderQueryKey(orderId ?? ''),
    queryFn: () => customerStorageApi.order(orderId ?? ''),
    enabled: orderId !== null,
  })
}

export function useRentJournal(orderId: string | null, page: number, enabled: boolean) {
  return useQuery({
    queryKey: storageRentJournalQueryKey(orderId ?? '', page),
    queryFn: () => customerStorageApi.rentJournal(orderId ?? '', page),
    enabled: enabled && orderId !== null,
    // Beim Blättern bleibt die vorige Seite stehen, beim Wechsel des Auftrags nicht.
    placeholderData: (previous, previousQuery) => (previousQuery?.queryKey[3] === orderId ? previous : undefined),
  })
}

export function useGoodsJournal(orderId: string | null, page: number, enabled: boolean) {
  return useQuery({
    queryKey: storageGoodsJournalQueryKey(orderId ?? '', page),
    queryFn: () => customerStorageApi.goodsJournal(orderId ?? '', page),
    enabled: enabled && orderId !== null,
    placeholderData: (previous, previousQuery) => (previousQuery?.queryKey[3] === orderId ? previous : undefined),
  })
}
