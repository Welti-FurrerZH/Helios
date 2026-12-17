import { api } from '../../../../lib/api'
import type { WmsTexts } from '../catalog/catalogApi'
import type { PagedResult } from '../clients/wmsClientApi'
import { wmsQueryRoot } from '../shared/wmsFormat'

// Kundenartikel und ihre Seriennummern (Teil 1, Routen `api/v1/warehouse/wms/items` und
// `api/v1/warehouse/wms/serials`; Masken-Entwurf 2.3, 3.3, 4.2). Felder wie `WmsItemDto`,
// `WmsItemRowDto`, `WmsItemInput`, `WmsSerialRowDto` des Servers.

/** Bild eines Kundenartikels; das erste der Reihenfolge ist das Vorschaubild (WR-M14). */
export interface WmsPictureInfo {
  id: string
  fileName: string
  description: string
  contentType: string
  hasPreview: boolean
}

/** Zeile der Artikelliste. */
export interface WmsItemRow {
  id: string
  version: number
  number: string
  name: string
  groupId: string | null
  groupName: string
  categoryId: string | null
  categoryName: string
  hasSerialNumbers: boolean
  isActive: boolean
  inStock: number
  reserved: number
  available: number
}

/** Ein Kundenartikel mit Bildern. */
export interface WmsItem {
  id: string
  version: number
  clientId: string
  number: string
  number1: string
  number2: string
  number3: string
  number4: string
  name: WmsTexts
  description: WmsTexts
  groupId: string | null
  categoryId: string | null
  manufacturerId: string | null
  unitNumber: number
  price: number
  volume: number
  weight: number
  length: number
  width: number
  height: number
  minQuantity: number
  maxQuantity: number
  quantityInBox: number
  quantityOnPallet: number
  color: string
  material: string
  owner: string
  isFifo: boolean
  isLot: boolean
  hasAssetNumber: boolean
  hasSerialNumbers: boolean
  isWarehouseBox: boolean
  isActive: boolean
  legacyId: number | null
  /** Lagermenge (berechnet, WR-M12). */
  inStock: number
  /** Reservierte Menge (berechnet). */
  reserved: number
  /** Verfügbare Menge (berechnet). */
  available: number
  /** «mit Serien-Nr.» ist gesperrt: der Artikel hat Seriennummern oder Bestand (Kern WR-13). */
  serialFlagLocked: boolean
  pictures: WmsPictureInfo[]
}

/** Eingabe eines Kundenartikels; `null` in den hinteren Feldern = unverändert. */
export interface WmsItemInput {
  number: string
  number1: string
  name: WmsTexts
  description: WmsTexts
  groupId: string | null
  categoryId: string | null
  manufacturerId: string | null
  volume: number
  width: number
  length: number
  height: number
  weight: number
  color: string
  material: string
  owner: string
  unitNumber: number
  isFifo: boolean
  isLot: boolean
  hasSerialNumbers: boolean
  quantityPerBox: number
  minQuantity: number
  maxQuantity: number
  number2: string | null
  number3: string | null
  number4: string | null
  price: number | null
  quantityOnPallet: number | null
  hasAssetNumber: boolean | null
  isWarehouseBox: boolean | null
  isActive: boolean | null
}

/** Seriennummer in Listen (`WmsSerialRowDto`). */
export interface WmsSerialRow {
  id: string
  origin: number
  /** 1 Seriennummer, 2 Artikelcode. */
  kind: number
  number: string
  itemId: string
  itemNumber: string
  itemName: string
  clientId: string | null
  state: number
  stateText: string
  locationId: string | null
  /** Platzcode, sonst Pfad des Lagerorts. */
  locationCode: string
  orderLineId: string | null
  orderPositionId: string | null
  isPrinted: boolean
}

export interface WmsItemSearch {
  clientId: string
  search?: string
  groupId?: string
  categoryId?: string
  /** Genau diese Seriennummer. */
  serialNumber?: string
  /** «nur aktive Artikel» (WR-M18). */
  onlyActive?: boolean
  page?: number
  pageSize?: number
}

export interface WmsSerialSearch {
  clientId?: string
  itemId?: string
  /** Anfang der Nummer. */
  number?: string
  state?: number
  isPrinted?: boolean
  page?: number
  pageSize?: number
}

/**
 * Seriennummern eines Artikels im Reiter «Artikel Seriennummern». Mit einem Treffer aus «Seriennummer suchen»
 * (`hit`) nur die Nummern, die so beginnen: der Treffer steht dann auf der ersten Seite, statt irgendwo in den
 * Seiten des Artikels.
 */
export function itemSerialSearch(itemId: string, page: number, pageSize: number, hit: string | null): WmsSerialSearch {
  return hit === null || hit.trim() === '' ? { itemId, page, pageSize } : { itemId, number: hit.trim(), page, pageSize }
}

/** Grenzen wie im Server (`WmsValues`, `WmsItemLimits`, `WmsPictureFormat`). */
export const wmsItemLimits = {
  number: 50,
  name: 500,
  shortText: 200,
  longText: 20_000,
  pictureDescription: 2_000,
  pictures: 100,
  pictureBytes: 10 * 1024 * 1024,
  pageSize: 200,
  maxQuantity: 9_999_999_999.99,
  maxMeasure: 99_999_999.99,
  /** Volumen 0–10'000 (WR-M13, Prüfer `Number.Min0.Max10000` des Originals). */
  maxVolume: 10_000,
  maxMoney: 9_999_999_999_999.99,
} as const

/** Bildarten, die Teil 1 annimmt (Kern WR-16). */
export const wmsPictureTypes = ['image/jpeg', 'image/png', 'image/gif', 'image/bmp'] as const

/** Schlüssel des Typs «Mengeneinheit» in der Maske «Typen» (Liste 1072). */
export const unitTypeKey = 1072

const itemsBase = '/warehouse/wms/items'
const serialsBase = '/warehouse/wms/serials'

export const wmsItemsQueryKey = [...wmsQueryRoot, 'items'] as const
export const wmsItemListQueryKey = (search: WmsItemSearch) => [...wmsItemsQueryKey, 'list', search] as const
export const wmsItemQueryKey = (id: string) => [...wmsItemsQueryKey, 'detail', id] as const
export const wmsSerialsQueryKey = [...wmsQueryRoot, 'serials'] as const
export const wmsSerialListQueryKey = (search: WmsSerialSearch) => [...wmsSerialsQueryKey, 'list', search] as const

function itemQuery(search: WmsItemSearch): string {
  const query = new URLSearchParams({ clientId: search.clientId })
  if (search.search !== undefined && search.search.trim() !== '') {
    query.set('search', search.search.trim())
  }
  if (search.groupId !== undefined) {
    query.set('groupId', search.groupId)
  }
  if (search.categoryId !== undefined) {
    query.set('categoryId', search.categoryId)
  }
  if (search.serialNumber !== undefined && search.serialNumber.trim() !== '') {
    query.set('serialNumber', search.serialNumber.trim())
  }
  if (search.onlyActive === true) {
    query.set('onlyActive', 'true')
  }
  query.set('page', String(search.page ?? 1))
  query.set('pageSize', String(search.pageSize ?? 50))
  return `?${query.toString()}`
}

function serialQuery(search: WmsSerialSearch): string {
  const query = new URLSearchParams()
  if (search.clientId !== undefined) {
    query.set('clientId', search.clientId)
  }
  if (search.itemId !== undefined) {
    query.set('itemId', search.itemId)
  }
  if (search.number !== undefined && search.number.trim() !== '') {
    query.set('number', search.number.trim())
  }
  if (search.state !== undefined) {
    query.set('state', String(search.state))
  }
  if (search.isPrinted !== undefined) {
    query.set('isPrinted', String(search.isPrinted))
  }
  query.set('page', String(search.page ?? 1))
  query.set('pageSize', String(search.pageSize ?? 50))
  return `?${query.toString()}`
}

export const wmsItemApi = {
  /** Kundenartikel eines Lagerkunden, geblättert (höchstens 200 je Seite). */
  list: (search: WmsItemSearch) => api<PagedResult<WmsItemRow>>(`${itemsBase}${itemQuery(search)}`),

  get: (id: string) => api<WmsItem>(`${itemsBase}/${id}`),

  create: (clientId: string, input: WmsItemInput) => api<WmsItem>(itemsBase, { method: 'POST', body: { clientId, data: input } }),

  /** Der Lagerkunde ist der des Artikels; ein anderer wird abgelehnt (`wms.item.client_change_not_allowed`, WR-M10). */
  update: (id: string, clientId: string, version: number, input: WmsItemInput) =>
    api<WmsItem>(`${itemsBase}/${id}`, { method: 'PUT', body: { clientId, version, data: input } }),

  remove: (id: string, version: number) => api<void>(`${itemsBase}/${id}?version=${version}`, { method: 'DELETE' }),

  /** Bild hinzufügen; `content` als Base64 (ohne «data:»-Vorsatz). */
  addPicture: (id: string, picture: { fileName: string; contentType: string; description: string; content: string }) =>
    api<WmsItem>(`${itemsBase}/${id}/pictures`, { method: 'POST', body: picture }),

  removePicture: (id: string, pictureId: string) => api<void>(`${itemsBase}/${id}/pictures/${pictureId}`, { method: 'DELETE' }),

  /** Adresse des Bilds für `<img src>` (ein GET braucht keinen Schutzkopf). Bilder ändern sich nicht; ein neues hat eine neue Id. */
  pictureUrl: (id: string, pictureId: string) => `/api/v1${itemsBase}/${id}/pictures/${pictureId}/content`,

  /** Seriennummern geblättert (höchstens 200 je Seite); mindestens ein Kriterium. */
  serials: (search: WmsSerialSearch) => api<PagedResult<WmsSerialRow>>(`${serialsBase}${serialQuery(search)}`),
}
