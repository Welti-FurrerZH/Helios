import { api } from '../../../lib/api'
import type { Paged } from '../items/itemApi'

/** Gültigkeitsperiode einer Preisliste. Datumsangaben sind ISO-Daten (JJJJ-MM-TT), beide Tage inklusive. */
export interface PriceListPeriod {
  id: string
  priceListId: string
  /** Bezeichnung; darf leer sein (dann zeigt die Maske den Zeitraum). */
  name: string
  validFrom: string
  validTo: string
  /** Nummer im Altsystem (intPriceID der Kindzeile); nur bei übernommenen Perioden. */
  legacyId: number | null
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

/** Preisliste mit ihren Perioden. */
export interface PriceList {
  id: string
  name: string
  /** Bereich (Maske «Bereich»); `null` = gilt für alle Bereiche. */
  departmentId: string | null
  /** Nummer im Altsystem (intPriceID); Bereich und Firma tragen ihre Preisliste noch unter dieser Nummer. */
  legacyId: number | null
  version: number
  /** Sortiert nach Von-Datum. */
  periods: PriceListPeriod[]
}

export interface PriceListInput {
  name: string
  departmentId: string | null
}

export interface PriceListPeriodInput {
  name: string
  validFrom: string
  validTo: string
}

/** Preisliste für die Auswahl in anderen Masken. */
export interface PriceListOption {
  id: string
  name: string
  departmentId: string | null
  legacyId: number | null
}

/** Preis eines Artikels in einer Periode, mit den Angaben des Artikels. */
export interface ItemPriceRow {
  id: string
  periodId: string
  itemId: string
  itemNumber: string
  itemName: string
  groupId: string | null
  groupName: string
  itemIsActive: boolean
  /** Preis je Einheit in Hauswährung. */
  price: number
  legacyId: number | null
  version: number
}

export interface ItemPriceListFilter {
  periodId: string
  /** Teil der Bezeichnung oder der Nummer des Artikels. */
  search?: string
  page?: number
  pageSize?: number
}

/** Angaben der Preisabfrage. Die Preisliste des Belegs ist jene der Offerte bzw. des Auftrags, sonst jene des Kunden. */
export interface PriceLookupInput {
  itemId: string
  /** Stichtag (JJJJ-MM-TT). */
  date: string
  /** Menge; bestimmt nur den Zeilenbetrag (es gibt keine Mengenstaffel). */
  quantity?: number
  priceListId?: string
  /** Preisliste als Nummer des Altsystems (z. B. `priceListLegacyId` eines Bereichs); gilt, wenn `priceListId` fehlt. */
  priceListLegacyId?: number
  /** Standardpreisliste der Firma: dort wird gesucht, wenn die Preisliste keinen Preis liefert. */
  fallbackPriceListId?: string
  fallbackPriceListLegacyId?: number
  /** Stichtag für die Standardpreisliste; ohne Angabe `date`. */
  fallbackDate?: string
  /** Kurs der Währung des Belegs am Stichtag (Wert einer Einheit in Hauswährung); ohne Angabe 1. */
  exchangeRate?: number
}

/** Ergebnis der Preisabfrage. */
export interface PriceQuote {
  itemId: string
  date: string
  /** Es wurde ein Preis gefunden; sonst sind alle Beträge 0. */
  hasPrice: boolean
  source: 'none' | 'priceList' | 'fallbackPriceList'
  priceListId: string | null
  priceListName: string
  periodId: string | null
  validFrom: string | null
  validTo: string | null
  /** Preis je Einheit in Hauswährung. */
  unitPrice: number
  /** Preis je Einheit in der Währung des Belegs (Preis geteilt durch Kurs, kaufmännisch gerundet). */
  unitPriceForeign: number
  exchangeRate: number
  quantity: number
  amount: number
  amountForeign: number
  /** Schalter des Artikels: Pauschalpreis, überschreibbar, rabattberechtigt. */
  isFlatPrice: boolean
  isOverwritable: boolean
  isDiscountAllowed: boolean
}

/** Längen und Grenzen wie in der API (`PriceList`, `PriceListPeriod`, `ItemPrice`). */
export const itemPriceLimits = { listName: 200, periodName: 200, priceMax: 99999999.99, itemsPerCall: 2000 } as const

/** Namen der Geschäftsregeln, mit denen die API eine Eingabe ablehnt. */
export const itemPriceRules = {
  periodOverlap: 'item.price_period.overlap',
  periodValidity: 'item.price_period.validity_invalid',
  duplicate: 'item.price.duplicate',
} as const

/** Beginn aller Schlüssel der Artikelpreise im Abfrage-Cache. */
export const itemPricesQueryKey = ['item', 'prices'] as const

/** Schlüssel der Preislisten mit Perioden (Maske «Artikelpreise»). */
export const priceListsQueryKey = [...itemPricesQueryKey, 'lists'] as const

/** Schlüssel der Auswahlliste der Preislisten für andere Masken. */
export const priceListOptionsQueryKey = (departmentId?: string) => [...itemPricesQueryKey, 'list-options', departmentId ?? null] as const

/** Beginn der Schlüssel aller Seiten mit Preisen; nach jeder Änderung für veraltet erklären. */
export const itemPriceRowsQueryPrefix = [...itemPricesQueryKey, 'rows'] as const
export const itemPriceRowsQueryKey = (filter: ItemPriceListFilter) =>
  [...itemPriceRowsQueryPrefix, filter.periodId, filter.search ?? '', filter.page ?? 1, filter.pageSize ?? null] as const

const base = '/item/prices'

function withQuery(path: string, values: Record<string, string | number | boolean | undefined>): string {
  const query = new URLSearchParams()
  for (const [key, value] of Object.entries(values)) {
    if (value !== undefined && value !== '') {
      query.set(key, String(value))
    }
  }
  const text = query.toString()
  return text === '' ? path : `${path}?${text}`
}

export const itemPriceApi = {
  // ----- Preislisten und Perioden (Maske «Artikelpreise») ------------------------------

  /** Alle Preislisten mit ihren Perioden; verlangt das Leserecht der Maske. */
  lists: () => api<PriceList[]>(`${base}/lists`),

  createList: (input: PriceListInput) => api<PriceList>(`${base}/lists`, { method: 'POST', body: input }),

  updateList: (id: string, version: number, input: PriceListInput) =>
    api<PriceList>(`${base}/lists/${id}`, { method: 'PUT', body: { version, data: input } }),

  /** Löscht die Preisliste mit ihren Perioden. */
  removeList: (id: string, version: number) => api<void>(`${base}/lists/${id}?version=${version}`, { method: 'DELETE' }),

  /** Legt eine Periode an; liefert die Preisliste mit allen Perioden. */
  createPeriod: (listId: string, input: PriceListPeriodInput) =>
    api<PriceList>(`${base}/lists/${listId}/periods`, { method: 'POST', body: input }),

  updatePeriod: (listId: string, id: string, version: number, input: PriceListPeriodInput) =>
    api<PriceList>(`${base}/lists/${listId}/periods/${id}`, { method: 'PUT', body: { version, data: input } }),

  removePeriod: (listId: string, id: string, version: number) =>
    api<PriceList>(`${base}/lists/${listId}/periods/${id}?version=${version}`, { method: 'DELETE' }),

  /** Kopiert die Preise der aktiven Artikel einer anderen Periode in diese; vorhandene Artikel werden übergangen. */
  copyPrices: (targetPeriodId: string, sourcePeriodId: string) =>
    api<{ added: number }>(`${base}/periods/${targetPeriodId}/copy-from/${sourcePeriodId}`, { method: 'POST' }),

  // ----- Preise ------------------------------------------------------------------------

  /** Die Preise einer Periode, seitenweise, sortiert nach Bezeichnung und Nummer des Artikels. */
  rows: (filter: ItemPriceListFilter) =>
    api<Paged<ItemPriceRow>>(
      withQuery(base, { periodId: filter.periodId, search: filter.search?.trim(), page: filter.page, pageSize: filter.pageSize }),
    ),

  get: (id: string) => api<ItemPriceRow>(`${base}/${id}`),

  create: (periodId: string, itemId: string, price: number) => api<ItemPriceRow>(base, { method: 'POST', body: { periodId, itemId, price } }),

  /** Nimmt mehrere Artikel mit demselben Anfangspreis auf; Artikel mit Preis in der Periode werden übergangen. */
  addMany: (periodId: string, itemIds: string[], price: number) =>
    api<{ added: number }>(`${base}/bulk`, { method: 'POST', body: { periodId, itemIds, price } }),

  update: (id: string, version: number, price: number) => api<ItemPriceRow>(`${base}/${id}`, { method: 'PUT', body: { version, price } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  // ----- Für andere Masken (verlangen nur eine Anmeldung) --------------------------------

  /**
   * Preislisten für die Auswahl in einer anderen Maske, sortiert nach Bezeichnung. Mit `departmentId`
   * nur die Listen ohne Bereich und jene dieses Bereichs (wie in Offerte und Auftrag des Originals).
   */
  listOptions: (departmentId?: string) => api<PriceListOption[]>(withQuery(`${base}/lists/options`, { departmentId })),

  /**
   * Preisabfrage, z. B. `itemPriceApi.lookup({ itemId, date: '2026-11-12', quantity: 3, priceListId, exchangeRate: 0.95 })`.
   * Liefert Preis je Einheit und Zeilenbetrag in Hauswährung und in der Währung des Belegs.
   */
  lookup: (input: PriceLookupInput) =>
    api<PriceQuote>(
      withQuery(`${base}/lookup`, {
        itemId: input.itemId,
        date: input.date,
        quantity: input.quantity,
        priceListId: input.priceListId,
        priceListLegacyId: input.priceListLegacyId,
        fallbackPriceListId: input.fallbackPriceListId,
        fallbackPriceListLegacyId: input.fallbackPriceListLegacyId,
        fallbackDate: input.fallbackDate,
        exchangeRate: input.exchangeRate,
      }),
    ),
}
