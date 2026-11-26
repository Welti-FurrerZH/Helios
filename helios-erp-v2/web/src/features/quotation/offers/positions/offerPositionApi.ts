import { api } from '../../../../lib/api'
import { offersQueryKey } from '../offerApi'

// Positionen, Preise und Summen der Offerte (Paket 2, Entwurf Offerte 8.2). Server:
// `OfferPositionsController` unter `api/v1/quotation/offers`.

/** Art einer Position (Server: `PriceLineKind`; Werte = Art der Artikelgruppe, 31 = Lagermiete). */
export const positionKinds = {
  other: 0,
  sales: 1,
  service: 2,
  rent: 3,
  fee: 4,
  flatNational: 6,
  flatInternational: 7,
  warehouseRent: 31,
} as const

export type PositionKind = (typeof positionKinds)[keyof typeof positionKinds]

/** Eine Position (Server: `OfferPositionDto`). */
export interface OfferPosition {
  id: string
  /** Versionsmarke der Zeile; beim Ändern und Löschen mitzusenden. */
  version: number
  offerId: string
  stageId: string
  kind: number
  sortOrder: number
  itemId: string
  itemNumber: string
  /** Bezeichnung in der Sprache der Offerte (Abschrift beim Einfügen). Nie als HTML ausgeben. */
  itemName: string
  unitNumber: number
  isDiscountAllowed: boolean
  isFlatPrice: boolean
  vatCodeId: string | null
  /** Stunden bzw. Periode gehen in die Zeile ein. */
  usesFactor: boolean
  period: number
  quantity: number
  unitPrice: number
  unitPriceForeign: number
  /** Wirksamer Rabatt der Zeile in Prozent. */
  discountPercent: number
  netAmount: number
  discountAmount: number
  totalAmount: number
  netAmountForeign: number
  discountAmountForeign: number
  totalAmountForeign: number
}

/** MwSt. eines Codes (Server: `VatLine` des Rechenkerns). */
export interface VatLine {
  vatCodeId: string
  ratePercent: number
  baseAmount: number
  vatAmount: number
}

/** Kasten «Währung und Beträge» (Server: `OfferAmountsDto`). */
export interface OfferAmounts {
  offerId: string
  /** Versionsmarke des Kopfs. */
  offerVersion: number
  departmentId: string
  offerDate: string
  isLocked: boolean
  priceListId: string | null
  currencyId: string | null
  exchangeRate: number
  isFlatRate: boolean
  flatTotal: number
  flatTotalForeign: number
  discountPercent: number
  subtotal: number
  discount: number
  totalExclVat: number
  vatAmount: number | null
  totalInclVat: number | null
  subtotalForeign: number
  discountForeign: number
  totalExclVatForeign: number
  optionTotal: number
  optionTotalForeign: number
  vatLines: VatLine[]
  vatCodesWithoutRate: string[]
  linesWithoutVatCode: number
  isLegacySnapshot: boolean
  calculatedAt: string | null
  /** Meldungen der Rechnung in Worten. */
  warnings: string[]
  /** Artikel und Preise sind angeschlossen. */
  itemsAvailable: boolean
  /** Kurse sind angeschlossen. */
  exchangeRatesAvailable: boolean
}

export interface AddOfferPositionsResult {
  positionIds: string[]
  /** Artikel, die in der Etappe mit dieser Art schon standen. */
  skippedItemIds: string[]
  /** Artikel ohne Preis in der Preisliste (Preis 0). */
  itemIdsWithoutPrice: string[]
  amounts: OfferAmounts
}

export interface OfferPositionInput {
  version: number
  quantity: number
  period: number
  unitPrice: number
  /** Nur, wenn der Preis in Fremdwährung eingegeben wurde; sonst `null`. */
  unitPriceForeign: number | null
  discountPercent: number
}

export interface OfferPricingInput {
  /** Versionsmarke des Kopfs. */
  version: number
  priceListId: string | null
  currencyId: string | null
  /** Kurs von Hand bei gleicher Währung; `null`: der Server liest den Kurs am Offertdatum. */
  exchangeRate: number | null
  isFlatRate: boolean
  flatTotal: number
  flatTotalForeign: number
  /** Der Pauschalbetrag wurde in Fremdwährung eingegeben. */
  flatTotalInForeignCurrency: boolean
  discountPercent: number
}

export interface OfferPricingResult {
  amounts: OfferAmounts
  /** Hinweise, z. B. «kein Kurs am Offertdatum». */
  notices: string[]
}

/** Grenzen wie im Server (`OfferPosition`, `Offer`). */
export const positionLimits = {
  quantityMax: 99_999_999.99,
  unitPriceMax: 99_999_999.99,
  maxItemsPerCall: 200,
  exchangeRateMin: 0.0001,
  exchangeRateMax: 999_999.9999,
} as const

/** Namen der Geschäftsregeln, mit denen der Server ablehnt. */
export const positionRules = {
  locked: 'quotation.offer.locked',
  itemKindMismatch: 'quotation.offer_position.item_kind_mismatch',
  noExchangeRate: 'quotation.offer_pricing.no_exchange_rate',
  flatTotalRequired: 'quotation.offer.flat_total_required',
} as const

/**
 * Ein Unterreiter «Details» wie im Original (`CTX:1757-1840`): Art der Auswahl, enthaltene Arten,
 * Spalte für Stunden bzw. Periode und ob es eine Rabattspalte gibt.
 */
export interface PositionTab {
  key: string
  label: string
  /** Art, mit der Artikel hinzugefügt werden; `null` für «Übrige» (nur lesen). */
  addKind: PositionKind | null
  /** Art der Artikelgruppe für die Auswahl (Typ 1078). */
  groupTypeNumber: number | null
  kinds: readonly number[]
  /** Spalte «Stunden» vor «Menge» (Dienstleistung) oder «Periode» nach «Menge» (Miete). */
  factor: 'hoursBefore' | 'periodAfter' | null
  hasDiscount: boolean
}

export const positionTabs: readonly PositionTab[] = [
  { key: 'service', label: 'Dienstleistung', addKind: positionKinds.service, groupTypeNumber: 2, kinds: [positionKinds.service], factor: 'hoursBefore', hasDiscount: true },
  { key: 'sales', label: 'Verkauf', addKind: positionKinds.sales, groupTypeNumber: 1, kinds: [positionKinds.sales], factor: null, hasDiscount: true },
  {
    key: 'rent',
    label: 'Miete',
    addKind: positionKinds.rent,
    groupTypeNumber: 3,
    kinds: [positionKinds.rent, positionKinds.warehouseRent],
    factor: 'periodAfter',
    hasDiscount: true,
  },
  { key: 'fees', label: 'Gebühren', addKind: positionKinds.fee, groupTypeNumber: 4, kinds: [positionKinds.fee], factor: null, hasDiscount: false },
  {
    key: 'flatNational',
    label: 'Pauschal (National)',
    addKind: positionKinds.flatNational,
    groupTypeNumber: 6,
    kinds: [positionKinds.flatNational],
    factor: null,
    hasDiscount: true,
  },
  {
    key: 'flatInternational',
    label: 'Pauschal (International)',
    addKind: positionKinds.flatInternational,
    groupTypeNumber: 7,
    kinds: [positionKinds.flatInternational],
    factor: null,
    hasDiscount: true,
  },
  { key: 'other', label: 'Übrige', addKind: null, groupTypeNumber: null, kinds: [positionKinds.other], factor: null, hasDiscount: true },
]

/** Schlüssel der Positionen einer Offerte im Abfrage-Cache (alle Etappen). */
export const offerPositionsQueryKey = (offerId: string) => [...offersQueryKey, 'positions', offerId] as const

/** Schlüssel des Kastens «Währung und Beträge» im Abfrage-Cache. */
export const offerAmountsQueryKey = (offerId: string) => [...offersQueryKey, 'amounts', offerId] as const

const base = '/quotation/offers'

export const offerPositionApi = {
  /** Alle Positionen der Offerte in der Reihenfolge der Anzeige. */
  list: (offerId: string) => api<OfferPosition[]>(`${base}/${offerId}/positions`),

  add: (offerId: string, stageId: string, kind: PositionKind, itemIds: string[]) =>
    api<AddOfferPositionsResult>(`${base}/${offerId}/stages/${stageId}/positions`, { method: 'POST', body: { kind, itemIds } }),

  update: (offerId: string, positionId: string, input: OfferPositionInput) =>
    api<OfferAmounts>(`${base}/${offerId}/positions/${positionId}`, { method: 'PUT', body: input }),

  remove: (offerId: string, positionId: string, version: number) =>
    api<OfferAmounts>(`${base}/${offerId}/positions/${positionId}?version=${version}`, { method: 'DELETE' }),

  /** Rabatt für alle Positionen eines Unterreiters der Etappe (Leiste «Rabatt (%)»). */
  setDiscount: (offerId: string, stageId: string, kind: PositionKind, percent: number) =>
    api<OfferAmounts>(`${base}/${offerId}/stages/${stageId}/positions/discount`, { method: 'PUT', body: { kind, percent } }),

  amounts: (offerId: string) => api<OfferAmounts>(`${base}/${offerId}/amounts`),

  changePricing: (offerId: string, input: OfferPricingInput) =>
    api<OfferPricingResult>(`${base}/${offerId}/pricing`, { method: 'PUT', body: input }),

  /** «Kurs aktualisieren»: Kurs am Offertdatum neu lesen. */
  refreshRate: (offerId: string, version: number) =>
    api<OfferPricingResult>(`${base}/${offerId}/pricing/refresh-rate`, { method: 'POST', body: { version } }),
}

// ---- Zahlen ---------------------------------------------------------------------------------

const amountFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Betrag mit zwei Nachkommastellen in Schweizer Schreibweise, z. B. «1’234.50». */
export function formatAmount(value: number | null | undefined): string {
  return value === null || value === undefined ? '' : amountFormat.format(value)
}

/** Zahl für ein Eingabefeld: ohne Tausendertrennung, mit Punkt, ohne unnötige Nullen («3.5»). */
export function inputNumber(value: number): string {
  return String(value)
}

/**
 * Liest eine Eingabe als Zahl: Tausendertrennung (’ und ') fällt weg, Komma gilt als Punkt.
 * `null`, wenn die Eingabe keine Zahl mit höchstens `decimals` Nachkommastellen ist.
 */
export function parseNumber(text: string, decimals = 2): number | null {
  const cleaned = text.trim().replace(/[’'\s]/g, '').replace(',', '.')
  if (cleaned === '') {
    return null
  }
  const pattern = decimals === 0 ? /^-?\d+$/ : new RegExp(`^-?\\d+(\\.\\d{0,${decimals}})?$|^-?\\.\\d{1,${decimals}}$`)
  if (!pattern.test(cleaned)) {
    return null
  }
  const value = Number(cleaned)
  return Number.isFinite(value) ? value : null
}
