// Datensätze der Maske «Rechnung» (Original: Context «Invoice», Invoice.resolved.xml; Entwurf
// docs/geschaeft/rechnung-entwurf.md 3, 8.4). Sie folgen den Datensätzen des Servers
// (`…Invoice.Application/Invoices/InvoiceDtos.cs`, Paket R2) in camelCase; Daten als ISO-Datum
// «JJJJ-MM-TT», Ids als Text, `null` für «keine». Beträge rechnet nur der Server (Entwurf 4).

// ---------------------------------------------------------------------------------------------
// Feste Werte
// ---------------------------------------------------------------------------------------------

/** Rechte der Maske (Entwurf 3.8); die API prüft sie ebenfalls. */
export const invoicePermissions = {
  view: 'invoice.invoices.view',
  edit: 'invoice.invoices.edit',
  delete: 'invoice.invoices.delete',
  administrator: 'system.administrator',
} as const

/** Status der Rechnung (Typgruppe 1092; Server `InvoiceStatus`). */
export const invoiceStatus = { draft: 35, legacyClosed: 40, final: 45 } as const

/** Rechnungsart (Typgruppe 1189; Server `InvoiceKind`). */
export const invoiceKinds = { invoice: 1, creditNote: 2 } as const
export type InvoiceKind = (typeof invoiceKinds)[keyof typeof invoiceKinds]

/** Zahlteil «QR oder Bank (leer)» (Typgruppe 1630; Server `PaymentSlipKind`). */
export const paymentSlipKinds = { none: 0, legacyEsr: 1, qr: 2 } as const
export type PaymentSlipKind = (typeof paymentSlipKinds)[keyof typeof paymentSlipKinds]

/** Stand der Übergabe an die Buchhaltung (Server `LedgerExportState`, Entwurf 3.7). */
export const ledgerExportStates = { notRequired: 0, pending: 1, exported: 2, failed: 3, legacyAssumed: 9 } as const
export type LedgerExportState = (typeof ledgerExportStates)[keyof typeof ledgerExportStates]

/** Art der Zahlungsreferenz (Server `PaymentReferenceType`). */
export const paymentReferenceTypes = { none: 0, qrr: 1, scor: 2 } as const

/** Herkunft einer Position (Server `InvoiceLineOrigin`, Entwurf 3.2). */
export const lineOrigins = { manual: 0, orderPosition: 1, feedback: 2, rentAccount: 3, copy: 4 } as const
export type LineOrigin = (typeof lineOrigins)[keyof typeof lineOrigins]

/** Art einer Position (Server `PriceLineKind`; Werte = Art der Artikelgruppe, Typgruppe 1078; 31 = Lagermiete). */
export const priceLineKinds = { other: 0, sales: 1, service: 2, rent: 3, fee: 4, flatNational: 6, flatInternational: 7, warehouseRent: 31 } as const

/** Typgruppen, deren Bezeichnungen die Maske zeigt. */
export const invoiceTypeGroups = { status: 1092, kind: 1189, paymentTerm: 1273, paymentSlip: 1630, itemGroupType: 1078, carrierType: 1240 } as const

/** Längen wie auf dem Server (`InvoiceValues`). */
export const invoiceLimits = { addressText: 500, itemName: 500 } as const

/** Seitengrösse der Suche. */
export const invoicePageSize = 50

// ---------------------------------------------------------------------------------------------
// Fähigkeiten
// ---------------------------------------------------------------------------------------------

/** Was die angeschlossenen Teile können (`InvoiceCapabilitiesDto`). `server` = der Server der Rechnung hat geantwortet. */
export interface InvoiceCapabilities {
  server: boolean
  orders: boolean
  dossiers: boolean
  feedback: boolean
  rentAccount: boolean
  templates: boolean
  archive: boolean
  mail: boolean
  ledgerExport: boolean
  /** R-77: Der angemeldete Benutzer darf das Valutadatum wählen, schon im Dialog «Neu» ohne Auftrag. */
  canEditValueDate: boolean
}

// ---------------------------------------------------------------------------------------------
// Rechnung
// ---------------------------------------------------------------------------------------------

/** Die änderbaren Felder des Kopfs (`InvoiceHeaderInput`). */
export interface InvoiceHeader {
  kind: InvoiceKind
  /** «Gutschrifts-Dossier/-Kostenstelle»; Pflicht beim Speichern. */
  dossierId: string | null
  /** «Belastungs-Dossier/-Kostenstelle»; Pflicht bei internem Kunden (R-72). */
  targetDossierId: string | null
  departmentId: string | null
  branchId: string | null
  responsibleUserId: string | null
  customerId: string | null
  invoiceAddressId: string | null
  invoiceContactId: string | null
  /** «Adresse (alternativ)»: reiner Text, mehrzeilig. */
  addressText: string
  valueDate: string | null
  periodEndDate: string | null
  /** Zahlungskondition (Typgruppe 1273); 0 = keine. */
  paymentTermNumber: number
  currencyId: string | null
  /** MwSt.-Code des Kopfs: Vorgabe für neue Positionen (R-40). */
  vatCodeId: string | null
  bankId: string | null
  paymentSlipKind: PaymentSlipKind
  discountPercent: number
  discount2Percent: number
  discount3Percent: number
  discount4Percent: number
  headerText: string
  footerText: string
  advanceAmount: number
  advanceAmountForeign: number
  isAdvanceInForeignCurrency: boolean
  /** Rechnung, aus der diese Gutschrift entstand (R-76). */
  sourceInvoiceId: string | null
}

/** Mietperiode einer Position (`InvoiceLinePeriodInput`). */
export interface InvoiceLinePeriod {
  id: string | null
  orderId: string | null
  itemId: string
  rentAccountLineId: string | null
  period: number
  quantity: number
  dateFrom: string
  dateTo: string
  isFinalInvoice: boolean
}

/** Die Felder einer Position, die mit «Rechnen» und «Speichern» gesendet werden (`InvoiceLineInput`). */
export interface InvoiceLineInput {
  id: string | null
  origin: LineOrigin
  orderId: string | null
  orderNumber: number
  orderReference: string
  orderTaskId: string | null
  /** «Dokumentnr.» = Etappennummer. */
  documentNumber: number
  orderPositionId: string | null
  itemId: string
  itemNumber: string
  itemName: string
  unitNumber: number
  isOverwritable: boolean
  isDiscountAllowed: boolean
  isFlatPrice: boolean
  /** «Typ»; `null` = Art des Artikels. */
  kind: number | null
  textBlock: string
  ledgerAccountId: string | null
  ledgerAccountNumber: string
  quantity: number
  /** «Stunden/Periode». */
  factor: number
  unitPrice: number
  unitPriceForeign: number
  isForeignPriceLeading: boolean
  discountPercent: number
  vatCodeId: string | null
  serviceDate: string | null
  dateFrom: string | null
  dateTo: string | null
  isFinalInvoice: boolean
  hasReturns: boolean
  periods: InvoiceLinePeriod[]
}

/** Vier Beträge einer Währung. */
export interface AmountSet {
  net: number
  discount: number
  vat: number
  gross: number
}

/** Was der Server zu einer Position rechnet (`InvoiceLineDto` ohne die Eingaben). */
export interface InvoiceLineResult {
  sequence: number
  ledgerAccountName: string
  /** Am Stichtag gültiger Satz; `null`, wenn keiner gilt (R-43). */
  vatRatePercent: number | null
  vatKey: string
  isAdvance: boolean
  effectiveDiscountPercent: number
  home: AmountSet
  foreign: AmountSet
}

/** Eine Position, wie der Server sie liefert (`InvoiceLineDto`). */
export interface InvoiceLine extends InvoiceLineInput {
  result: InvoiceLineResult
}

/** MwSt.-Summe je Code und Satz (`InvoiceVatGroupDto`). */
export interface InvoiceVatGroup {
  vatCodeId: string | null
  vatName: string
  vatKey: string
  ratePercent: number | null
  baseAmount: number
  vatAmount: number
  baseAmountForeign: number
  vatAmountForeign: number
}

/** Gruppe «Betrag» (`InvoiceTotalsDto`). */
export interface InvoiceTotals {
  netAmount: number
  discountAmount: number
  vatAmount: number
  grossAmount: number
  /** «Rundung» (R-36). */
  roundingDifference: number
  advanceAmount: number
  /** «Ausstehend» (R-37). */
  payableAmount: number
  netAmountForeign: number
  discountAmountForeign: number
  vatAmountForeign: number
  grossAmountForeign: number
  advanceAmountForeign: number
  payableAmountForeign: number
}

/** Eine Etappe der Liste «Auftrag» (`InvoiceTaskDto`). */
export interface InvoiceTask {
  taskId: string
  orderId: string
  orderNumber: number
  taskNumber: number
  /** «Dokumentennr.»: Kennbuchstabe und Etappennummer je Art (R-13). */
  documentLabel: string
  /** «Datum (Von)». */
  dateFrom: string
  /** Die Etappe hat Positionen auf dieser Rechnung. */
  isSelected: boolean
}

/** Grund, weshalb die Rechnung nicht änderbar ist (`InvoiceLockDto`). */
export interface InvoiceLock {
  /** `status`, `dossier_locked`, `dossier_deleted`, `customer_blocked` oder `legacy`. */
  code: string
  message: string
}

/** Gespeicherter Akonto-Abzug (`InvoiceAdvanceDto`). */
export interface InvoiceAdvance {
  advanceInvoiceId: string
  advanceInvoiceNumber: number | null
  amount: number
  amountForeign: number
}

/** Ein gewählter Akonto-Abzug für «Rechnen» und «Speichern» (`InvoiceAdvanceInput`). */
export interface InvoiceAdvanceInput {
  advanceInvoiceId: string
  amount: number
}

/** Anzeigenamen zu den Ids des Kopfs (`InvoiceNamesDto`). */
export interface InvoiceNames {
  customerNumber: number | null
  customerName: string
  isInternalCustomer: boolean
  dossierNumber: number | null
  dossierName: string
  targetDossierNumber: number | null
  departmentName: string
  branchName: string
  responsibleUserName: string
  currencyIsoCode: string
  baseCurrencyIsoCode: string
  sourceInvoiceNumber: number | null
}

/** Die Rechnung der Maske: gespeicherter Beleg oder Vorschlag (`InvoiceDto`). */
export interface Invoice {
  /** `null` bei einem Vorschlag. */
  id: string | null
  version: number
  /** Vorschlag: nichts ist gespeichert (4.1). */
  isProposal: boolean
  number: number | null
  status: number
  header: InvoiceHeader
  invoiceDate: string
  language: string
  exchangeRate: number
  /** Die Währung ist nicht die Hauswährung: Ansicht «Fremdwährung» wählbar (R-47). */
  isForeignCurrency: boolean
  paymentReferenceType: number
  paymentReference: string
  isSeries: boolean
  seriesRunId: string | null
  finalizedAt: string | null
  ledgerExportState: LedgerExportState
  ledgerExportedAt: string | null
  isLegacy: boolean
  /** Valutadatum änderbar (R-77). */
  canEditValueDate: boolean
  /** Entwurf oder Vorschlag ohne Sperrgrund. */
  isEditable: boolean
  lines: InvoiceLine[]
  vatGroups: InvoiceVatGroup[]
  totals: InvoiceTotals
  /** Standardpositionen als nicht angekreuzte Vorschläge (R-09). */
  suggestedLines: InvoiceLine[]
  tasks: InvoiceTask[]
  advances: InvoiceAdvance[]
  locks: InvoiceLock[]
  names: InvoiceNames
  warnings: string[]
  hints: string[]
}

// ---------------------------------------------------------------------------------------------
// Suche, Listen, Ergebnisse
// ---------------------------------------------------------------------------------------------

/** Zeile der Trefferliste (`InvoiceListItemDto`). */
export interface InvoiceListItem {
  id: string
  number: number | null
  invoiceDate: string
  kind: InvoiceKind
  status: number
  customerId: string | null
  customerNumber: number | null
  customerName: string
  dossierId: string | null
  dossierNumber: number | null
  /** Gesamtbetrag in der Währung der Rechnung. */
  amount: number
  currencyIsoCode: string
  responsibleUserName: string
  isSeries: boolean
  isLegacy: boolean
  ledgerExportState: LedgerExportState
}

/** Kurzangabe einer Rechnung (`InvoiceSummaryDto`), z. B. für das Dossier. */
export interface InvoiceSummary {
  id: string
  number: number | null
  kind: InvoiceKind
  status: number
  invoiceDate: string
  periodEndDate: string | null
  dossierId: string | null
  customerId: string | null
  currencyId: string | null
  grossAmount: number
  grossAmountForeign: number
  advanceAmount: number
  isSeries: boolean
  isLegacy: boolean
  ledgerExportState: LedgerExportState
  version: number
}

/** Frühere Akontorechnung im Dialog «Akonto» (`AdvanceInvoiceDto`). */
export interface AdvanceInvoice {
  invoiceId: string
  number: number
  invoiceDate: string
  currencyId: string | null
  grossAmount: number
  grossAmountForeign: number
  /** Bereits auf anderen Rechnungen angerechnet. */
  deductedAmount: number
  deductedAmountForeign: number
  remainingAmount: number
  remainingAmountForeign: number
  /** Übernommene Akontorechnung: «angerechnet» ist geschätzt (uebernahme/B3). */
  isLegacy: boolean
}

/** Seite einer Suche (`PagedResult`). */
export interface InvoicePage<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

/** Kriterien der Suche (`InvoiceSearchCriteria`), dazu Seite und Seitengrösse. */
export interface InvoiceSearchParams {
  departmentId?: string
  branchId?: string
  numberFrom?: number
  numberTo?: number
  invoiceDateFrom?: string
  invoiceDateTo?: string
  status?: number
  kind?: number
  responsibleUserId?: string
  amountFrom?: number
  amountTo?: number
  customerIds?: string[]
  dossierId?: string
  /** Schnellsuche: Rechnungsnummer, auch ihr Anfang. */
  text?: string
  customerReference?: string
  volumeM3?: number
  carrierType?: number
  etsCity?: string
  etaCity?: string
  loadingCity?: string
  unloadingCity?: string
  page: number
  pageSize: number
}

/** Die Rabattstufen eines Auftrags (`InvoiceOrderDiscountsDto`, R-07). */
export interface InvoiceOrderDiscounts {
  orderId: string
  orderNumber: number
  discountPercent: number
  discount2Percent: number
  discount3Percent: number
  discount4Percent: number
}

/** Vorschlag der Positionen angekreuzter Etappen (`BillableLinesDto`). */
export interface BillableLines {
  lines: InvoiceLine[]
  orderDiscounts: InvoiceOrderDiscounts | null
  warnings: string[]
  hints: string[]
}

/** Anfrage «Etappe ankreuzen» (`BillableLinesRequest`). */
export interface BillableLinesRequest {
  dossierId: string
  invoiceId: string | null
  tasks: { taskId: string; dateFrom: string | null }[]
  departmentId: string | null
  customerId: string | null
  currencyId: string | null
  vatCodeId: string | null
  language: string | null
  valueDate: string | null
  periodEndDate: string | null
}

/** Eingabe von «Rechnen» (`InvoiceCalculationInput`). */
export interface InvoiceCalculationInput {
  invoiceId: string | null
  header: InvoiceHeader
  lines: InvoiceLineInput[]
  advances: InvoiceAdvanceInput[]
  previousDiscountPercent: number | null
  applyCustomerDefaults: boolean
}

/** Ergebnis von «Rechnen» (`InvoiceCalculationDto`). */
export interface InvoiceCalculation {
  lines: InvoiceLine[]
  vatGroups: InvoiceVatGroup[]
  totals: InvoiceTotals
  exchangeRate: number
  isForeignCurrency: boolean
  currencyIsoCode: string
  language: string
  vatCodeId: string | null
  isInternalCustomer: boolean
  warnings: string[]
}

/** Inhalt von «Speichern» (`SaveInvoiceDraft` ohne Id). */
export interface SaveInvoiceInput {
  header: InvoiceHeader
  lines: InvoiceLineInput[]
  advances: InvoiceAdvanceInput[]
}

/** Ergebnis von «Speichern» (`InvoiceSavedDto`). */
export interface InvoiceSaved {
  id: string
  version: number
}

/** Ergebnis des Abschliessens (`InvoiceFinalizedDto`). */
export interface InvoiceFinalized {
  id: string
  number: number
  version: number
  warnings: string[]
}

/** Angaben des Dialogs «Neue Rechnung erstellen (ohne Auftrag)» (`GetInvoiceProposalWithoutOrder`). */
export interface InvoiceWithoutOrderInput {
  departmentId: string
  branchId: string
  customerId: string
  kind: InvoiceKind
  valueDate: string | null
}
