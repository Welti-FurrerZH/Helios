// Typen der Maske «Mietkonto» (Entwurf Mietkonto 8.5 «M2»; Server: `RentAccountsController`,
// `api/v1/warehouse/rent-accounts`). Aufzählungen kommen als Zahlen.

/** Saldo-Status je Position (Liste 1355): 1 offene, 2 ausgeglichene, 3 alle Konti. */
export type RentBalanceFilter = 1 | 2 | 3

/** Bewegungsart (Liste 1009): 1 Lieferung, 2 Rücknahme. */
export type RentMoveType = 1 | 2

/** Eintragsart einer Journalzeile: 1 Lieferung, 2 Rücknahme, 3 Verkauf, 4 automatische Rücknahme, 5 Korrektur. */
export type RentEntryKind = 1 | 2 | 3 | 4 | 5

/** Grund des Schliessens: 0 Altdaten, 1 von Hand, 2 Verkauf, 3 automatische Rücknahme, 4 Abschlussrechnung. */
export type RentCloseReason = 0 | 1 | 2 | 3 | 4

export const rentBalanceFilters = { open: 1, settled: 2, all: 3 } as const satisfies Record<string, RentBalanceFilter>

export const rentMoveTypes = { delivery: 1, return: 2 } as const satisfies Record<string, RentMoveType>

/** Typgruppen der Auswahllisten (Maske «Typen»). */
export const rentTypeGroups = { balanceFilter: 1355, moveType: 1009 } as const

/** Beschriftungen, solange die Typen nicht gelesen sind (Wortlaut der Listen im Original). */
export const rentBalanceFilterLabels: Record<RentBalanceFilter, string> = { 1: 'Offene Konti', 2: 'Geschlossene Konti', 3: 'Alle Konti' }

export const rentMoveTypeLabels: Record<RentMoveType, string> = { 1: 'Lieferung / Eingang (Lagerhaus)', 2: 'Rücknahme / Ausgang (Lagerhaus)' }

/** Kurztext der Bewegungsart im Journal (2.7: «Lieferung» bzw. «Rücknahme»). */
export const rentMoveTypeShort: Record<RentMoveType, string> = { 1: 'Lieferung', 2: 'Rücknahme' }

export const rentCloseReasonLabels: Record<RentCloseReason, string> = {
  0: 'Altdaten',
  1: 'von Hand',
  2: 'Verkauf',
  3: 'automatische Rücknahme',
  4: 'Abschlussrechnung',
}

/** Treffer je Seite im Suchdialog (R-24). */
export const rentSearchPageSize = 50

/** Was die Maske anbieten kann (`GET capabilities`). */
export interface RentalCapabilities {
  orders: boolean
  items: boolean
  customers: boolean
  dossiers: boolean
  invoices: boolean
  serialNumbers: boolean
  canEdit: boolean
  canManage: boolean
  isAdministrator: boolean
  defaultDepartmentId: string | null
  /** Höchstens so viele angehakte Zeilen laden «Ok» und der Druck (Einstellung `MaxSelection` des Servers, R-25). */
  maxSelection: number
}

/** Kriterien der Suche, wie die API sie nimmt. */
export interface RentSearchParams {
  departmentId?: string
  branchId?: string
  customerId?: string
  dossierNumber?: number
  orderNumber?: number
  itemId?: string
  balance: RentBalanceFilter
  page: number
  pageSize: number
}

export interface RentSearchRow {
  accountId: string
  orderId: string
  orderNumber: number
  /** «JJJJ-MM-TT». */
  orderDate: string
  dossierNumber: number | null
  customerId: string
  customerNumber: number
  customerName: string
  itemId: string
  itemNumber: string
  itemName: string
  quantity: number
  returnedQuantity: number
  balance: number
}

export interface RentSearchResult {
  rows: { items: RentSearchRow[]; page: number; pageSize: number; totalCount: number; totalPages: number }
  totalBalance: number
}

/** Eine angehakte Trefferzeile. */
export interface RentSelectionKey {
  accountId: string
  orderId: string
  itemId: string
}

export interface RentOverviewRow {
  orderId: string
  dossierNumber: number | null
  orderNumber: number
  orderDate: string
  itemId: string
  itemName: string
  quantity: number
  returnedQuantity: number
  balance: number
}

export interface RentLine {
  id: string
  version: number
  orderId: string
  orderNumber: number
  taskNumber: number
  itemId: string
  itemNumber: string
  itemName: string
  quantity: number
  returnedQuantity: number
  balance: number
  /** Zeitpunkt (ISO). */
  enteredAt: string
  isClosed: boolean
  closedReason: RentCloseReason | null
  invoicedThrough: string | null
  createdBy: string
  modifiedBy: string | null
  canClose: boolean
  canOpen: boolean
  canSell: boolean
  canBook: boolean
  /** Lagermiete: eine Periode ist ein Monat; sonst zählt ein Halbmonat 0.5 Perioden (C-078). */
  isWarehouseRent: boolean
  /** «Festpreis je Periode» in CHF (Reg. C-091): verrechnet wird Festpreis × Perioden; `null` = Menge × Preis. */
  fixedPricePerPeriod: number | null
  /** Recht «Mietkonto verwalten» und offene Position: Festpreis setzen oder entfernen. */
  canSetFixedPrice: boolean
}

export interface RentAccountView {
  accountId: string
  customerId: string
  customerNumber: number
  customerName: string
  overview: RentOverviewRow[]
  lines: RentLine[]
}

export interface RentJournalEntry {
  id: string
  itemId: string
  itemNumber: string
  itemName: string
  moveType: RentMoveType
  kind: RentEntryKind
  quantity: number
  text: string
  valueDate: string
  /** Zeitpunkt (ISO). */
  movedAt: string
  createdBy: string
}

/** Längster Text einer Journalzeile (Server: `RentalValues.TextMaxLength`). */
export const rentJournalTextMaxLength = 1000

/**
 * Längster Buchungstext im Dialog: Der Server schreibt «Lieferung: » bzw. «Rücknahme: » davor (R-09, beide 11 Zeichen)
 * und prüft die Länge des ganzen Texts.
 */
export const rentBookingTextMaxLength = rentJournalTextMaxLength - 'Rücknahme: '.length

/** Höchster «Festpreis je Periode» (Server: `RentalValues.FixedPriceMax`). */
export const rentFixedPriceMax = 99_999_999.99

/** Dialog «Güter» (Buchung). */
export interface RentBookingInput {
  version: number
  moveType: RentMoveType
  quantity: number
  valueDate: string
  text?: string
}

/** Ein erzeugtes PDF. */
export interface RentAccountPdf {
  blob: Blob
  fileName: string
  pageCount: number
}
