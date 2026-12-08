import { api, ApiError } from '../../../lib/api'
import {
  type AdvanceInvoice,
  type AmountSet,
  type BillableLines,
  type BillableLinesRequest,
  type Invoice,
  type InvoiceAdvance,
  type InvoiceCalculation,
  type InvoiceCalculationInput,
  type InvoiceCapabilities,
  type InvoiceFinalized,
  type InvoiceHeader,
  type InvoiceKind,
  invoiceKinds,
  type InvoiceLine,
  type InvoiceLinePeriod,
  type InvoiceListItem,
  type InvoiceLock,
  type InvoiceNames,
  type InvoiceOrderDiscounts,
  type InvoicePage,
  type InvoiceSaved,
  type InvoiceSearchParams,
  invoiceStatus,
  type InvoiceSummary,
  type InvoiceTask,
  type InvoiceTotals,
  type InvoiceVatGroup,
  type InvoiceWithoutOrderInput,
  type LedgerExportState,
  ledgerExportStates,
  type LineOrigin,
  lineOrigins,
  type PaymentSlipKind,
  paymentSlipKinds,
  priceLineKinds,
  type SaveInvoiceInput,
} from './invoiceTypes'

// Schnittstelle der Maske «Rechnung» zu den Routen unter `api/v1/invoice/invoices` (Entwurf
// Rechnung 8.4, Paket R2). Die Antworten werden beim Lesen auf die Typen von `invoiceTypes.ts`
// gebracht: Fehlende Angaben erhalten eine Vorgabe, Aufzählungen dürfen als Zahl oder als Name
// kommen (Vorbild `disposition/api/boardApi.ts`). So bleibt die Maske lesbar, solange Server und
// Oberfläche aus gleichzeitig gebauten Paketen stammen. Schreibende Aufrufe senden die
// Versionsmarke als `expectedVersion` und – wie die übrigen Masken – zusätzlich als `version`.

// ---------------------------------------------------------------------------------------------
// Schlüssel im Abfrage-Cache
// ---------------------------------------------------------------------------------------------

export const invoicesQueryKey = ['invoice', 'invoices'] as const
export const invoiceCapabilitiesQueryKey = [...invoicesQueryKey, 'capabilities'] as const
export const invoiceDetailQueryKey = (id: string) => [...invoicesQueryKey, 'detail', id] as const
export const invoiceSearchQueryKey = (params: InvoiceSearchParams) => [...invoicesQueryKey, 'search', params] as const
export const invoicesOfDossierQueryKey = (dossierId: string) => [...invoicesQueryKey, 'by-dossier', dossierId] as const
export const invoiceAdvancesQueryKey = (dossierId: string, customerId: string, exceptInvoiceId: string | null) =>
  [...invoicesQueryKey, 'advances', dossierId, customerId, exceptInvoiceId ?? ''] as const
export const billableTasksQueryKey = (dossierId: string, orderId: string | null, invoiceId: string | null) =>
  [...invoicesQueryKey, 'billable-tasks', dossierId, orderId ?? '', invoiceId ?? ''] as const

// ---------------------------------------------------------------------------------------------
// Antworten auf die Typen bringen
// ---------------------------------------------------------------------------------------------

type Raw = Record<string, unknown>

const isRaw = (value: unknown): value is Raw => typeof value === 'object' && value !== null && !Array.isArray(value)
const rawOf = (value: unknown): Raw => (isRaw(value) ? value : {})
const listOf = (value: unknown): unknown[] => (Array.isArray(value) ? value : [])

/** Erster vorhandener Wert unter einem der Namen. */
const field = (source: Raw, ...names: string[]): unknown => {
  for (const name of names) {
    if (source[name] !== undefined && source[name] !== null) {
      return source[name]
    }
  }
  return undefined
}

const textOf = (value: unknown): string => (typeof value === 'string' ? value : typeof value === 'number' ? String(value) : '')

const numberOf = (value: unknown, fallback = 0): number => {
  if (typeof value === 'number' && Number.isFinite(value)) {
    return value
  }
  if (typeof value === 'string' && value.trim() !== '' && Number.isFinite(Number(value))) {
    return Number(value)
  }
  return fallback
}

const numberOrNull = (value: unknown): number | null => {
  const parsed = numberOf(value, Number.NaN)
  return Number.isNaN(parsed) ? null : parsed
}

/** Nummer > 0, sonst `null` (0 = keine Nummer, wie im Altsystem). */
const positiveOrNull = (value: unknown): number | null => {
  const parsed = numberOrNull(value)
  return parsed !== null && parsed > 0 ? parsed : null
}

const boolOf = (value: unknown, fallback = false): boolean => (typeof value === 'boolean' ? value : fallback)

const emptyId = '00000000-0000-0000-0000-000000000000'
const idOf = (value: unknown): string | null => (typeof value === 'string' && value !== '' && value !== emptyId ? value : null)

/**
 * Id, die der Server als Pflicht führt (`Guid ItemId` in Position und Periode): Eine leere Id bleibt
 * der leere Guid. Ein leerer Text liesse sich auf dem Server nicht lesen (400 für die ganze Anfrage);
 * mit dem leeren Guid meldet der Server dagegen seine Regel («Artikel nicht vorhanden»).
 */
const requiredIdOf = (value: unknown): string => idOf(value) ?? emptyId

const dateOf = (value: unknown): string | null => (typeof value === 'string' && value.length >= 10 ? value.slice(0, 10) : null)

const stringList = (value: unknown): string[] => listOf(value).flatMap((entry) => (typeof entry === 'string' && entry !== '' ? [entry] : []))

/** Aufzählung als Zahl oder als Name (ohne Rücksicht auf Gross- und Kleinschreibung). */
function enumOf<T extends number>(value: unknown, names: Readonly<Record<string, T>>, fallback: T): T {
  const known = Object.values(names)
  if (typeof value === 'number' && (known as number[]).includes(value)) {
    return value as T
  }
  if (typeof value === 'string') {
    const byName = Object.entries(names).find(([name]) => name.toLowerCase() === value.toLowerCase())
    if (byName !== undefined) {
      return byName[1]
    }
    const asNumber = Number(value)
    if (Number.isFinite(asNumber) && (known as number[]).includes(asNumber)) {
      return asNumber as T
    }
  }
  return fallback
}

const kindOf = (value: unknown): InvoiceKind => enumOf<InvoiceKind>(value, invoiceKinds, invoiceKinds.invoice)
const slipOf = (value: unknown): PaymentSlipKind => enumOf<PaymentSlipKind>(value, paymentSlipKinds, paymentSlipKinds.qr)
const ledgerStateOf = (value: unknown): LedgerExportState => enumOf<LedgerExportState>(value, ledgerExportStates, ledgerExportStates.notRequired)
const originOf = (value: unknown): LineOrigin => enumOf<LineOrigin>(value, lineOrigins, lineOrigins.manual)
const referenceTypeOf = (value: unknown): number => enumOf<number>(value, { none: 0, qrr: 1, scor: 2 }, 0)

/** Art der Position als Zahl; ein Name wird übersetzt, unbekannt bleibt `null`. */
function lineKindOf(value: unknown): number | null {
  if (value === undefined || value === null) {
    return null
  }
  const kinds: Record<string, number> = { ...priceLineKinds }
  return enumOf<number>(value, kinds, priceLineKinds.other)
}

function headerOf(value: unknown): InvoiceHeader {
  const h = rawOf(value)
  return {
    kind: kindOf(h.kind),
    dossierId: idOf(h.dossierId),
    targetDossierId: idOf(h.targetDossierId),
    departmentId: idOf(h.departmentId),
    branchId: idOf(h.branchId),
    responsibleUserId: idOf(h.responsibleUserId),
    customerId: idOf(h.customerId),
    invoiceAddressId: idOf(h.invoiceAddressId),
    invoiceContactId: idOf(h.invoiceContactId),
    addressText: textOf(h.addressText),
    valueDate: dateOf(h.valueDate),
    periodEndDate: dateOf(h.periodEndDate),
    paymentTermNumber: numberOf(h.paymentTermNumber),
    currencyId: idOf(h.currencyId),
    vatCodeId: idOf(h.vatCodeId),
    bankId: idOf(h.bankId),
    paymentSlipKind: slipOf(h.paymentSlipKind),
    discountPercent: numberOf(h.discountPercent),
    discount2Percent: numberOf(h.discount2Percent),
    discount3Percent: numberOf(h.discount3Percent),
    discount4Percent: numberOf(h.discount4Percent),
    headerText: textOf(h.headerText),
    footerText: textOf(h.footerText),
    advanceAmount: numberOf(h.advanceAmount),
    advanceAmountForeign: numberOf(h.advanceAmountForeign),
    isAdvanceInForeignCurrency: boolOf(h.isAdvanceInForeignCurrency),
    sourceInvoiceId: idOf(h.sourceInvoiceId),
  }
}

function periodOf(value: unknown): InvoiceLinePeriod {
  const p = rawOf(value)
  return {
    id: idOf(p.id),
    orderId: idOf(p.orderId),
    itemId: requiredIdOf(p.itemId),
    rentAccountLineId: idOf(p.rentAccountLineId),
    period: numberOf(p.period),
    quantity: numberOf(p.quantity),
    dateFrom: dateOf(p.dateFrom) ?? '',
    dateTo: dateOf(p.dateTo) ?? '',
    isFinalInvoice: boolOf(p.isFinalInvoice),
  }
}

const amountsOf = (l: Raw, suffix: '' | 'Foreign'): AmountSet => ({
  net: numberOf(l[`netAmount${suffix}`]),
  discount: numberOf(l[`discountAmount${suffix}`]),
  vat: numberOf(l[`vatAmount${suffix}`]),
  gross: numberOf(l[`grossAmount${suffix}`]),
})

/** Eine Position (`InvoiceLineDto`; auch eine Position ohne Beträge aus `billable-lines`). */
export function lineOf(value: unknown): InvoiceLine {
  const l = rawOf(value)
  return {
    id: idOf(l.id),
    origin: originOf(l.origin),
    orderId: idOf(l.orderId),
    orderNumber: numberOf(l.orderNumber),
    orderReference: textOf(l.orderReference),
    orderTaskId: idOf(l.orderTaskId),
    documentNumber: numberOf(l.documentNumber),
    orderPositionId: idOf(l.orderPositionId),
    itemId: requiredIdOf(l.itemId),
    itemNumber: textOf(l.itemNumber),
    itemName: textOf(l.itemName),
    unitNumber: numberOf(l.unitNumber),
    isOverwritable: boolOf(l.isOverwritable),
    isDiscountAllowed: boolOf(l.isDiscountAllowed, true),
    isFlatPrice: boolOf(l.isFlatPrice),
    kind: lineKindOf(l.kind),
    textBlock: textOf(l.textBlock),
    ledgerAccountId: idOf(l.ledgerAccountId),
    ledgerAccountNumber: textOf(l.ledgerAccountNumber),
    quantity: numberOf(l.quantity),
    factor: numberOf(l.factor),
    unitPrice: numberOf(l.unitPrice),
    unitPriceForeign: numberOf(l.unitPriceForeign),
    isForeignPriceLeading: boolOf(l.isForeignPriceLeading),
    discountPercent: numberOf(l.discountPercent),
    vatCodeId: idOf(l.vatCodeId),
    serviceDate: dateOf(l.serviceDate),
    dateFrom: dateOf(l.dateFrom),
    dateTo: dateOf(l.dateTo),
    isFinalInvoice: boolOf(l.isFinalInvoice),
    hasReturns: boolOf(l.hasReturns),
    periods: listOf(l.periods).map(periodOf),
    result: {
      sequence: numberOf(l.sequence),
      ledgerAccountName: textOf(l.ledgerAccountName),
      vatRatePercent: numberOrNull(l.vatRatePercent),
      vatKey: textOf(l.vatKey),
      isAdvance: boolOf(l.isAdvance),
      effectiveDiscountPercent: numberOf(field(l, 'effectiveDiscountPercent', 'discountPercent')),
      home: amountsOf(l, ''),
      foreign: amountsOf(l, 'Foreign'),
    },
  }
}

function vatGroupOf(value: unknown): InvoiceVatGroup {
  const g = rawOf(value)
  return {
    vatCodeId: idOf(g.vatCodeId),
    vatName: textOf(g.vatName),
    vatKey: textOf(g.vatKey),
    ratePercent: numberOrNull(g.ratePercent),
    baseAmount: numberOf(g.baseAmount),
    vatAmount: numberOf(g.vatAmount),
    baseAmountForeign: numberOf(g.baseAmountForeign),
    vatAmountForeign: numberOf(g.vatAmountForeign),
  }
}

export function totalsOf(value: unknown): InvoiceTotals {
  const t = rawOf(value)
  return {
    netAmount: numberOf(t.netAmount),
    discountAmount: numberOf(t.discountAmount),
    vatAmount: numberOf(t.vatAmount),
    grossAmount: numberOf(t.grossAmount),
    roundingDifference: numberOf(t.roundingDifference),
    advanceAmount: numberOf(t.advanceAmount),
    payableAmount: numberOf(t.payableAmount),
    netAmountForeign: numberOf(t.netAmountForeign),
    discountAmountForeign: numberOf(t.discountAmountForeign),
    vatAmountForeign: numberOf(t.vatAmountForeign),
    grossAmountForeign: numberOf(t.grossAmountForeign),
    advanceAmountForeign: numberOf(t.advanceAmountForeign),
    payableAmountForeign: numberOf(t.payableAmountForeign),
  }
}

function taskOf(value: unknown): InvoiceTask {
  const t = rawOf(value)
  return {
    taskId: idOf(t.taskId) ?? '',
    orderId: idOf(t.orderId) ?? '',
    orderNumber: numberOf(t.orderNumber),
    taskNumber: numberOf(t.taskNumber),
    documentLabel: textOf(t.documentLabel),
    dateFrom: dateOf(t.dateFrom) ?? '',
    isSelected: boolOf(t.isSelected),
  }
}

function lockOf(value: unknown): InvoiceLock {
  const l = rawOf(value)
  return { code: textOf(l.code), message: textOf(l.message) }
}

function advanceOf(value: unknown): InvoiceAdvance {
  const a = rawOf(value)
  return {
    advanceInvoiceId: idOf(a.advanceInvoiceId) ?? '',
    advanceInvoiceNumber: positiveOrNull(a.advanceInvoiceNumber),
    amount: numberOf(a.amount),
    amountForeign: numberOf(a.amountForeign),
  }
}

function namesOf(value: unknown): InvoiceNames {
  const n = rawOf(value)
  return {
    customerNumber: positiveOrNull(n.customerNumber),
    customerName: textOf(n.customerName),
    isInternalCustomer: boolOf(n.isInternalCustomer),
    dossierNumber: positiveOrNull(n.dossierNumber),
    dossierName: textOf(n.dossierName),
    targetDossierNumber: positiveOrNull(n.targetDossierNumber),
    departmentName: textOf(n.departmentName),
    branchName: textOf(n.branchName),
    responsibleUserName: textOf(n.responsibleUserName),
    currencyIsoCode: textOf(n.currencyIsoCode),
    baseCurrencyIsoCode: textOf(n.baseCurrencyIsoCode),
    sourceInvoiceNumber: positiveOrNull(n.sourceInvoiceNumber),
  }
}

export function invoiceOf(value: unknown): Invoice {
  const r = rawOf(value)
  const status = numberOf(r.status, invoiceStatus.draft)
  const locks = listOf(r.locks)
    .map(lockOf)
    .filter((lock) => lock.message !== '' || lock.code !== '')
  return {
    id: idOf(r.id),
    version: numberOf(r.version),
    isProposal: boolOf(r.isProposal, idOf(r.id) === null),
    number: positiveOrNull(r.number),
    status,
    header: headerOf(r.header),
    invoiceDate: dateOf(r.invoiceDate) ?? '',
    language: textOf(r.language) || 'de',
    exchangeRate: numberOf(r.exchangeRate, 1) || 1,
    isForeignCurrency: boolOf(r.isForeignCurrency),
    paymentReferenceType: referenceTypeOf(r.paymentReferenceType),
    paymentReference: textOf(r.paymentReference),
    isSeries: boolOf(r.isSeries),
    seriesRunId: idOf(r.seriesRunId),
    finalizedAt: typeof r.finalizedAt === 'string' ? r.finalizedAt : null,
    ledgerExportState: ledgerStateOf(r.ledgerExportState),
    ledgerExportedAt: typeof r.ledgerExportedAt === 'string' ? r.ledgerExportedAt : null,
    isLegacy: boolOf(r.isLegacy),
    canEditValueDate: boolOf(r.canEditValueDate),
    // Fehlt die Angabe, gilt: Entwurf oder Vorschlag ohne Sperrgrund (R-70) – auch ein übernommener
    // Entwurf (Status 35, `isLegacy`), der beim ersten Speichern neu gerechnet wird (Entwurf 7.2).
    isEditable: boolOf(r.isEditable, status < invoiceStatus.legacyClosed && locks.length === 0),
    lines: listOf(r.lines).map(lineOf),
    vatGroups: listOf(r.vatGroups).map(vatGroupOf),
    totals: totalsOf(r.totals),
    suggestedLines: listOf(r.suggestedLines).map(lineOf),
    tasks: listOf(r.tasks).map(taskOf).filter((task) => task.taskId !== ''),
    advances: listOf(r.advances).map(advanceOf).filter((entry) => entry.advanceInvoiceId !== ''),
    locks,
    names: namesOf(r.names),
    warnings: stringList(r.warnings),
    hints: stringList(r.hints),
  }
}

function listItemOf(value: unknown): InvoiceListItem {
  const i = rawOf(value)
  return {
    id: idOf(i.id) ?? '',
    number: positiveOrNull(i.number),
    invoiceDate: dateOf(i.invoiceDate) ?? '',
    kind: kindOf(i.kind),
    status: numberOf(i.status),
    customerId: idOf(i.customerId),
    customerNumber: positiveOrNull(i.customerNumber),
    customerName: textOf(i.customerName),
    dossierId: idOf(i.dossierId),
    dossierNumber: positiveOrNull(i.dossierNumber),
    amount: numberOf(field(i, 'amount', 'grossAmount')),
    currencyIsoCode: textOf(i.currencyIsoCode),
    responsibleUserName: textOf(i.responsibleUserName),
    isSeries: boolOf(i.isSeries),
    isLegacy: boolOf(i.isLegacy),
    ledgerExportState: ledgerStateOf(i.ledgerExportState),
  }
}

function summaryOf(value: unknown): InvoiceSummary {
  const s = rawOf(value)
  return {
    id: idOf(s.id) ?? '',
    number: positiveOrNull(s.number),
    kind: kindOf(s.kind),
    status: numberOf(s.status),
    invoiceDate: dateOf(s.invoiceDate) ?? '',
    periodEndDate: dateOf(s.periodEndDate),
    dossierId: idOf(s.dossierId),
    customerId: idOf(s.customerId),
    currencyId: idOf(s.currencyId),
    grossAmount: numberOf(s.grossAmount),
    grossAmountForeign: numberOf(s.grossAmountForeign),
    advanceAmount: numberOf(s.advanceAmount),
    isSeries: boolOf(s.isSeries),
    isLegacy: boolOf(s.isLegacy),
    ledgerExportState: ledgerStateOf(s.ledgerExportState),
    version: numberOf(s.version),
  }
}

function advanceInvoiceOf(value: unknown): AdvanceInvoice {
  const a = rawOf(value)
  return {
    invoiceId: idOf(a.invoiceId) ?? '',
    number: numberOf(a.number),
    invoiceDate: dateOf(a.invoiceDate) ?? '',
    currencyId: idOf(a.currencyId),
    grossAmount: numberOf(a.grossAmount),
    grossAmountForeign: numberOf(a.grossAmountForeign),
    deductedAmount: numberOf(a.deductedAmount),
    deductedAmountForeign: numberOf(a.deductedAmountForeign),
    remainingAmount: numberOf(a.remainingAmount),
    remainingAmountForeign: numberOf(a.remainingAmountForeign),
    isLegacy: boolOf(a.isLegacy),
  }
}

function pageOf<T>(value: unknown, item: (entry: unknown) => T): InvoicePage<T> {
  const p = rawOf(value)
  const items = listOf(p.items).map(item)
  const pageSize = numberOf(p.pageSize, items.length)
  const totalCount = numberOf(p.totalCount, items.length)
  return {
    items,
    page: numberOf(p.page, 1),
    pageSize,
    totalCount,
    totalPages: numberOf(p.totalPages, pageSize > 0 ? Math.ceil(totalCount / pageSize) : 0),
  }
}

function orderDiscountsOf(value: unknown): InvoiceOrderDiscounts | null {
  if (!isRaw(value)) {
    return null
  }
  return {
    orderId: idOf(value.orderId) ?? '',
    orderNumber: numberOf(value.orderNumber),
    discountPercent: numberOf(value.discountPercent),
    discount2Percent: numberOf(value.discount2Percent),
    discount3Percent: numberOf(value.discount3Percent),
    discount4Percent: numberOf(value.discount4Percent),
  }
}

function calculationOf(value: unknown): InvoiceCalculation {
  const c = rawOf(value)
  return {
    lines: listOf(c.lines).map(lineOf),
    vatGroups: listOf(c.vatGroups).map(vatGroupOf),
    totals: totalsOf(c.totals),
    exchangeRate: numberOf(c.exchangeRate, 1) || 1,
    isForeignCurrency: boolOf(c.isForeignCurrency),
    currencyIsoCode: textOf(c.currencyIsoCode),
    language: textOf(c.language) || 'de',
    vatCodeId: idOf(c.vatCodeId),
    isInternalCustomer: boolOf(c.isInternalCustomer),
    warnings: stringList(c.warnings),
  }
}

/** Id und Versionsmarke aus der Antwort auf «Speichern» (`InvoiceSavedDto`); auch als blosser Text. */
function savedOf(value: unknown): InvoiceSaved {
  if (typeof value === 'string' && idOf(value) !== null) {
    return { id: value, version: 0 }
  }
  const s = rawOf(value)
  const id = idOf(s.id)
  if (id === null) {
    throw new ApiError(0, 'helios.technical.invalid_response', 'Der Server hat die Rechnung gespeichert, aber keine Id gemeldet.', [])
  }
  return { id, version: numberOf(s.version) }
}

function finalizedOf(value: unknown, id: string): InvoiceFinalized {
  const f = rawOf(value)
  return { id: idOf(f.id) ?? id, number: numberOf(f.number), version: numberOf(f.version), warnings: stringList(f.warnings) }
}

// ---------------------------------------------------------------------------------------------
// Fehlende Routen
// ---------------------------------------------------------------------------------------------

/**
 * Die Route fehlt (noch): Das Paket, das sie baut, ist nicht zusammengeführt. Eine fehlende Route
 * antwortet mit 404 ohne das Fehlerformat der API; ein unbekannter Datensatz trägt dagegen einen Code.
 */
export const isRouteMissing = (failure: unknown): boolean =>
  failure instanceof ApiError && (failure.status === 404 || failure.status === 405) && failure.code === 'helios.technical.unexpected' && failure.details.length === 0

/** Der Datensatz ist nicht (mehr) vorhanden. */
export const isNotFound = (failure: unknown): boolean => failure instanceof ApiError && failure.status === 404 && !isRouteMissing(failure)

/** Fehler eines Aufrufs als `ApiError`; eine fehlende Route mit verständlicher Meldung. */
export function invoiceFailure(failure: unknown): ApiError {
  if (isRouteMissing(failure)) {
    return new ApiError(404, 'helios.technical.not_available', 'Der Server der Rechnung bietet diese Aktion noch nicht an.', [])
  }
  return failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), [])
}

/** Ohne Antwort des Servers der Rechnung: nichts verfügbar. */
export const noInvoiceCapabilities: InvoiceCapabilities = {
  server: false,
  orders: false,
  dossiers: false,
  feedback: false,
  rentAccount: false,
  templates: false,
  archive: false,
  mail: false,
  ledgerExport: false,
  canEditValueDate: false,
}

// ---------------------------------------------------------------------------------------------
// Aufrufe
// ---------------------------------------------------------------------------------------------

const base = '/invoice/invoices'

const setText = (query: URLSearchParams, key: string, value: string | null | undefined) => {
  const trimmed = value?.trim() ?? ''
  if (trimmed !== '') {
    query.set(key, trimmed)
  }
}

const setNumber = (query: URLSearchParams, key: string, value: number | null | undefined) => {
  if (value !== undefined && value !== null && Number.isFinite(value)) {
    query.set(key, String(value))
  }
}

function searchQuery(params: InvoiceSearchParams): string {
  const query = new URLSearchParams()
  setText(query, 'departmentId', params.departmentId)
  setText(query, 'branchId', params.branchId)
  setNumber(query, 'numberFrom', params.numberFrom)
  setNumber(query, 'numberTo', params.numberTo)
  setText(query, 'invoiceDateFrom', params.invoiceDateFrom)
  setText(query, 'invoiceDateTo', params.invoiceDateTo)
  setNumber(query, 'status', params.status)
  setNumber(query, 'kind', params.kind)
  setText(query, 'responsibleUserId', params.responsibleUserId)
  setNumber(query, 'amountFrom', params.amountFrom)
  setNumber(query, 'amountTo', params.amountTo)
  for (const id of params.customerIds ?? []) {
    query.append('customerIds', id)
  }
  setText(query, 'dossierId', params.dossierId)
  setText(query, 'text', params.text)
  setText(query, 'customerReference', params.customerReference)
  setNumber(query, 'volumeM3', params.volumeM3)
  setNumber(query, 'carrierType', params.carrierType)
  setText(query, 'etsCity', params.etsCity)
  setText(query, 'etaCity', params.etaCity)
  setText(query, 'loadingCity', params.loadingCity)
  setText(query, 'unloadingCity', params.unloadingCity)
  query.set('page', String(params.page))
  query.set('pageSize', String(params.pageSize))
  return `?${query.toString()}`
}

export const invoiceApi = {
  /** Was die Maske kann (`GET invoices/capabilities`). Fehlt die Route, ist der Server der Rechnung nicht da. */
  capabilities: async (): Promise<InvoiceCapabilities> => {
    try {
      const c = rawOf(await api<unknown>(`${base}/capabilities`))
      return {
        server: true,
        orders: boolOf(c.orders),
        dossiers: boolOf(c.dossiers),
        feedback: boolOf(c.feedback),
        rentAccount: boolOf(c.rentAccount),
        templates: boolOf(c.templates),
        archive: boolOf(c.archive),
        mail: boolOf(c.mail),
        ledgerExport: boolOf(c.ledgerExport),
        canEditValueDate: boolOf(c.canEditValueDate),
      }
    } catch (failure) {
      if (failure instanceof ApiError && (failure.status === 404 || failure.status === 405)) {
        return noInvoiceCapabilities
      }
      throw failure
    }
  },

  /** «Suchen» (`GET invoices`): auf dem Server gesucht und geblättert; Nicht-Administratoren nur im eigenen Bereich. */
  search: async (params: InvoiceSearchParams): Promise<InvoicePage<InvoiceListItem>> =>
    pageOf(await api<unknown>(`${base}${searchQuery(params)}`), listItemOf),

  /** Eine Rechnung (`GET invoices/{id}`). */
  get: async (id: string): Promise<Invoice> => invoiceOf(await api<unknown>(`${base}/${id}`)),

  /** «Neue Rechnung» aus dem Dossier (`GET invoices/proposal`): Vorschlag ohne Nebenwirkung (W-1, W-2). */
  proposal: async (dossierId: string, orderId: string | null): Promise<Invoice> => {
    const query = new URLSearchParams({ dossierId })
    setText(query, 'orderId', orderId)
    return invoiceOf(await api<unknown>(`${base}/proposal?${query.toString()}`))
  },

  /** «Neu → Rechnung» ohne Auftrag (`POST invoices/proposal-without-order`, W-6). */
  proposalWithoutOrder: async (input: InvoiceWithoutOrderInput): Promise<Invoice> =>
    invoiceOf(await api<unknown>(`${base}/proposal-without-order`, { method: 'POST', body: input })),

  /** «Neue Kopie anlegen»: Vorschlag einer Gutschrift (`GET invoices/{id}/credit-note-proposal`, W-7). */
  creditNoteProposal: async (sourceInvoiceId: string): Promise<Invoice> => invoiceOf(await api<unknown>(`${base}/${sourceInvoiceId}/credit-note-proposal`)),

  /** Liste «Auftrag» bzw. Etappen für «Aufträge schliessen» (`GET invoices/billable-tasks`). */
  billableTasks: async (dossierId: string, orderId: string | null, invoiceId: string | null): Promise<InvoiceTask[]> => {
    const query = new URLSearchParams({ dossierId })
    setText(query, 'orderId', orderId)
    setText(query, 'invoiceId', invoiceId)
    return listOf(await api<unknown>(`${base}/billable-tasks?${query.toString()}`))
      .map(taskOf)
      .filter((task) => task.taskId !== '')
  },

  /**
   * Etappe angekreuzt: Positionen als Vorschlag (`POST invoices/billable-lines`, R-15). Mit Mietperioden
   * und einem Periodenende mehr als 12 Monate voraus nur mit `confirmAdvanceBilling` (Reg. C-093, je Aufruf).
   */
  billableLines: async (request: BillableLinesRequest, confirmAdvanceBilling = false): Promise<BillableLines> => {
    const path = confirmAdvanceBilling ? `${base}/billable-lines?confirmAdvanceBilling=true` : `${base}/billable-lines`
    const b = rawOf(await api<unknown>(path, { method: 'POST', body: request }))
    return { lines: listOf(b.lines).map(lineOf), orderDiscounts: orderDiscountsOf(b.orderDiscounts), warnings: stringList(b.warnings), hints: stringList(b.hints) }
  },

  /** «Rechnen» ohne Speichern (`POST invoices/calculate`, 5.3). */
  calculate: async (input: InvoiceCalculationInput): Promise<InvoiceCalculation> =>
    calculationOf(await api<unknown>(`${base}/calculate`, { method: 'POST', body: input })),

  /** «Speichern» einer neuen Rechnung (`POST invoices`); `confirmAdvanceBilling` wie bei `billableLines` (Reg. C-093). */
  create: async (input: SaveInvoiceInput, confirmAdvanceBilling = false): Promise<InvoiceSaved> =>
    savedOf(await api<unknown>(base, { method: 'POST', body: { ...input, expectedVersion: null, confirmAdvanceBilling } })),

  /** «Speichern» eines Entwurfs (`PUT invoices/{id}`) mit der Versionsmarke; `confirmAdvanceBilling` wie bei `create`. */
  update: async (id: string, version: number, input: SaveInvoiceInput, confirmAdvanceBilling = false): Promise<InvoiceSaved> => {
    const saved = savedOf(await api<unknown>(`${base}/${id}`, { method: 'PUT', body: { ...input, expectedVersion: version, version, confirmAdvanceBilling } }))
    return { id: saved.id || id, version: saved.version }
  },

  /** «Rechnung wurde definitiv erstellt» (`POST invoices/{id}/finalize`, 5.5). */
  finalize: async (id: string, version: number): Promise<InvoiceFinalized> =>
    finalizedOf(await api<unknown>(`${base}/${id}/finalize`, { method: 'POST', body: { expectedVersion: version, version } }), id),

  /** «Löschen» eines Entwurfs (`DELETE invoices/{id}?version=`). */
  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${encodeURIComponent(String(version))}`, { method: 'DELETE' }),

  /** «Aufträge schliessen» (`POST invoices/{id}/close-tasks`, W-9). */
  closeTasks: (invoiceId: string, taskIds: readonly string[]) => api<void>(`${base}/${invoiceId}/close-tasks`, { method: 'POST', body: { taskIds } }),

  /** Dialog «Akonto»: frühere Akontorechnungen desselben Dossiers und Kunden (`GET invoices/advances`, R-52). */
  advances: async (dossierId: string, customerId: string, exceptInvoiceId: string | null): Promise<AdvanceInvoice[]> => {
    const query = new URLSearchParams({ dossierId, customerId })
    setText(query, 'exceptInvoiceId', exceptInvoiceId)
    return listOf(await api<unknown>(`${base}/advances?${query.toString()}`))
      .map(advanceInvoiceOf)
      .filter((entry) => entry.invoiceId !== '')
  },

  /** Rechnungen eines Dossiers (`GET invoices/by-dossier/{id}`). */
  byDossier: async (dossierId: string): Promise<InvoiceSummary[]> =>
    listOf(await api<unknown>(`${base}/by-dossier/${dossierId}`))
      .map(summaryOf)
      .filter((entry) => entry.id !== ''),
}
