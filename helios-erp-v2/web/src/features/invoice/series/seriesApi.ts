import { api, ApiError, type ApiErrorDetail } from '../../../lib/api'
import { formatDossierNumber } from '../../project/dossiers/dossierApi'

// Serienfakturierung (Original: Context «InvoiceSeries», `xsInvoiceSeriesManager`; Entwurf
// docs/geschaeft/rechnung-entwurf.md 2.2, 4.15, 5.9). Die Oberfläche rechnet nichts selbst:
// Beträge kommen immer vom Server (`calculate`), der sie über den Rechenkern der Rechnung bildet.

// ---- Datensätze (wie `SeriesDtos.cs`) ------------------------------------------------

export interface SeriesCapabilities {
  /** Das Mietkonto ist angeschlossen: Vorschlag und Lauf sind möglich. */
  rentAccount: boolean
  orders: boolean
  dossiers: boolean
  /** Mindestens eine Versandart gilt als «Mail» (Sammelmail). */
  mail: boolean
}

export const noSeriesCapabilities: SeriesCapabilities = { rentAccount: false, orders: false, dossiers: false, mail: false }

export interface SeriesAmounts {
  netAmount: number
  discountAmount: number
  vatAmount: number
  grossAmount: number
  roundingDifference: number
  advanceAmount: number
  payableAmount: number
  netAmountForeign: number
  discountAmountForeign: number
  vatAmountForeign: number
  grossAmountForeign: number
  advanceAmountForeign: number
  payableAmountForeign: number
}

export interface SeriesContact {
  id: string
  name: string
}

export interface SeriesLine {
  /** Schlüssel der Zeile innerhalb der Rechnung. */
  key: string
  /** 0 von Hand, 1 Auftragsposition, 3 Mietkonto. */
  origin: number
  isSelected: boolean
  orderNumber: number
  orderReference: string
  documentNumber: number
  ledgerAccountNumber: string
  ledgerAccountName: string
  /** Art nach der Typgruppe 1078 (3 = Miete). */
  kind: number
  itemId: string
  itemNumber: string
  itemName: string
  isOverwritable: boolean
  isDiscountAllowed: boolean
  isFlatPrice: boolean
  /** «Stunden/Periode». */
  factor: number
  quantity: number
  unitPrice: number
  unitPriceForeign: number
  discountPercent: number
  vatCodeId: string | null
  vatRatePercent: number | null
  netAmount: number
  discountAmount: number
  vatAmount: number
  grossAmount: number
  netAmountForeign: number
  discountAmountForeign: number
  vatAmountForeign: number
  grossAmountForeign: number
  dateFrom: string | null
  dateTo: string | null
  isFinalInvoice: boolean
  hasReturns: boolean
  textBlock: string
}

export interface SeriesInvoice {
  orderId: string
  orderNumber: number
  orderReference: string
  invoiceId: string | null
  invoiceVersion: number | null
  invoiceNumber: number | null
  /** 0 = Vorschlag, 35 = Entwurf, 45 = definitiv. */
  status: number
  /** Zeile des Laufs: 0 vorgeschlagen, 1 gespeichert, 2 definitiv, 3 fehlgeschlagen. */
  itemState: number
  message: string
  isSelected: boolean
  isEditable: boolean
  deliveryTypeNumber: number
  deliveryTypeName: string
  targetDossierId: string | null
  targetDossierNumber: number | null
  invoiceDate: string
  valueDate: string | null
  customerId: string | null
  customerNumber: number
  customerName: string
  isInternalCustomer: boolean
  invoiceAddressId: string | null
  invoiceAddressName: string
  invoiceContactId: string | null
  invoiceContactName: string
  /** 0 = ohne Zahlteil (Bank), 2 = QR. */
  paymentSlipKind: number
  currencyId: string | null
  currencyIsoCode: string
  exchangeRate: number
  isForeignCurrency: boolean
  amounts: SeriesAmounts
  contacts: SeriesContact[]
  lines: SeriesLine[]
  problems: string[]
}

export interface SeriesProposal {
  runId: string | null
  runVersion: number | null
  /** 0 = offen, 1 = abgeschlossen. */
  runState: number
  dossierId: string
  dossierNumber: number | null
  dossierName: string
  isDossierLocked: boolean
  periodEndDate: string
  vatCodeId: string | null
  responsibleUserId: string | null
  baseCurrencyIsoCode: string
  canEditValueDate: boolean
  invoices: SeriesInvoice[]
  warnings: string[]
}

export interface SeriesLineInput {
  key: string
  isSelected: boolean
  itemId: string | null
  itemName: string | null
  factor: number
  quantity: number
  unitPrice: number
  isPriceForeign: boolean
  discountPercent: number
  vatCodeId: string | null
  dateFrom: string | null
  dateTo: string | null
  isFinalInvoice: boolean
  textBlock: string | null
}

export interface SeriesInvoiceInput {
  orderId: string
  invoiceId: string | null
  invoiceVersion: number | null
  isSelected: boolean
  customerId: string | null
  invoiceAddressId: string | null
  invoiceContactId: string | null
  targetDossierId: string | null
  valueDate: string | null
  paymentSlipKind: number
  advanceAmount: number
  lines: SeriesLineInput[]
}

export interface SeriesItemResult {
  orderId: string
  orderNumber: number
  invoiceId: string | null
  invoiceNumber: number | null
  state: number
  succeeded: boolean
  message: string
  warnings: string[]
}

export interface SeriesRunResult {
  runId: string
  version: number
  state: number
  items: SeriesItemResult[]
}

export interface SeriesInvoiceListItem {
  invoiceId: string
  number: number | null
  invoiceDate: string
  status: number
  dossierId: string
  dossierNumber: number | null
  customerNumber: number
  customerName: string
  grossAmount: number
  currencyIsoCode: string
  responsibleUserId: string | null
  responsibleUserName: string
  runId: string | null
  runState: number | null
  isLegacy: boolean
}

export interface SeriesPage<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

/** Ausgang der Sammelmail: 0 gesendet, 1 keine Adresse, 2 Versandart nicht «Mail», 3 bereits gemailt, 4 Fehler. */
export interface SeriesMailItem {
  invoiceId: string
  invoiceNumber: number | null
  customerName: string
  outcome: number
  message: string
  recipients: string[]
}

export interface SeriesMailResult {
  sent: number
  skipped: number
  failed: number
  items: SeriesMailItem[]
}

/** Kopf eines Vorschlags: die Angaben des Dialogs «Neue Serie erstellen». */
export interface SeriesProposalParams {
  dossierId: string
  periodEndDate: string
  vatCodeId: string
  responsibleUserId: string | null
  /** Reg. C-093: Periodenende mehr als 12 Monate voraus bestätigt; der Server prüft es bei jedem Aufruf. */
  confirmAdvanceBilling?: boolean
}

export interface SeriesSearchParams {
  dossierId?: string
  invoiceNumberFrom?: number
  invoiceNumberTo?: number
  dateFrom?: string
  dateTo?: string
  customerId?: string
  responsibleUserId?: string
  customerReference?: string
  loadingCity?: string
  unloadingCity?: string
  page: number
  pageSize: number
}

export const seriesPrintKinds = { invoices: 0, copies: 1, paperOnly: 2 } as const
export type SeriesPrintKind = (typeof seriesPrintKinds)[keyof typeof seriesPrintKinds]
export const seriesPrintSorts = { number: 0, customer: 1 } as const
export type SeriesPrintSort = (typeof seriesPrintSorts)[keyof typeof seriesPrintSorts]

export const seriesStatus = { proposal: 0, draft: 35, final: 45 } as const
export const seriesItemStates = { proposed: 0, saved: 1, finalized: 2, failed: 3 } as const
export const seriesRunStates = { open: 0, finalized: 1 } as const
export const paymentSlipKinds = { none: 0, qr: 2 } as const
/** Arten «Miete» und «Lagermiete» der Typgruppe 1078: nur sie tragen Datum (Von/Bis) und «Abschlussrechnung» (`XS:535-537`). */
export const rentKinds: readonly number[] = [3, 31]
/** Arten mit «Stunden/Periode» als Faktor (Dienstleistung, Miete, Lagermiete). */
export const factorKinds: readonly number[] = [2, 3, 31]

export const seriesPermissions = {
  view: 'invoice.series.view',
  edit: 'invoice.series.edit',
  /** Speichern, Abschliessen und Sammelmail gehen durch die Dienste der Rechnung und verlangen auch deren Recht (Server: `SeriesAccess.CanSaveInvoices`). */
  invoicesEdit: 'invoice.invoices.edit',
  /** Der Sammeldruck gibt Rechnungen aus und verlangt deren Leserecht (Server: `SeriesAccess.CanPrintInvoices`). */
  invoicesView: 'invoice.invoices.view',
} as const

export const seriesPageSize = 50

export const seriesQueryKey = ['invoice', 'series'] as const
export const seriesCapabilitiesQueryKey = [...seriesQueryKey, 'capabilities'] as const
export const seriesSearchQueryKey = (params: SeriesSearchParams) => [...seriesQueryKey, 'search', params] as const

const base = '/invoice/series'

function queryOf(values: Record<string, string | number | boolean | null | undefined>): string {
  const query = new URLSearchParams()
  for (const [name, value] of Object.entries(values)) {
    if (value !== undefined && value !== null && value !== '') {
      query.set(name, String(value))
    }
  }
  const text = query.toString()
  return text === '' ? '' : `?${text}`
}

const proposalQuery = (params: SeriesProposalParams): string =>
  queryOf({
    dossierId: params.dossierId,
    periodEndDate: params.periodEndDate,
    vatCodeId: params.vatCodeId,
    responsibleUserId: params.responsibleUserId,
    confirmAdvanceBilling: params.confirmAdvanceBilling === true ? true : undefined,
  })

export const seriesApi = {
  capabilities: () => api<SeriesCapabilities>(`${base}/capabilities`),

  /** Vorschlag aus dem Mietkonto samt den schon gespeicherten Rechnungen des Laufs; ohne Nebenwirkung. */
  proposal: (params: SeriesProposalParams) => api<SeriesProposal>(`${base}/proposal${proposalQuery(params)}`),

  /** Rechnet eine Rechnung des Vorschlags mit den Eingaben der Maske neu; speichert nichts. */
  calculate: (params: SeriesProposalParams, invoice: SeriesInvoiceInput) =>
    api<SeriesInvoice>(`${base}/calculate`, { method: 'POST', body: { ...params, confirmAdvanceBilling: params.confirmAdvanceBilling === true, invoice } }),

  /** Speichert die angekreuzten Rechnungen, jede für sich; das Ergebnis nennt je Rechnung Erfolg oder Grund. */
  save: (runId: string | null, version: number | null, params: SeriesProposalParams, invoices: SeriesInvoiceInput[]) =>
    api<SeriesRunResult>(runId === null ? base : `${base}/${runId}`, {
      method: runId === null ? 'POST' : 'PUT',
      body: { expectedVersion: version, ...params, confirmAdvanceBilling: params.confirmAdvanceBilling === true, invoices },
    }),

  /** Schliesst jede gespeicherte Rechnung des Laufs einzeln ab; wiederholbar. */
  finalize: (runId: string, version: number) => api<SeriesRunResult>(`${base}/${runId}/finalize`, { method: 'POST', body: { expectedVersion: version } }),

  /** Ein gespeicherter Lauf mit seinen Rechnungen und, solange er offen ist, dem restlichen Vorschlag. */
  get: (runId: string) => api<SeriesProposal>(`${base}/${runId}`),

  /** Serienrechnungen, auf dem Server gesucht und geblättert; auch übernommene ohne Lauf. */
  search: (params: SeriesSearchParams) => api<SeriesPage<SeriesInvoiceListItem>>(`${base}${queryOf({ ...params })}`),

  /** Sammelmail: jede definitive Rechnung mit Versandart «Mail» einzeln mit ihrem PDF. */
  mail: (runId: string, force: boolean) => api<SeriesMailResult>(`${base}/${runId}/mail${queryOf({ force })}`, { method: 'POST' }),

  /** Liste «Vorschlag Serienfakturierung» als PDF. */
  proposalPdf: (params: SeriesProposalParams) => fetchPdf(`/api/v1${base}/proposal/pdf${proposalQuery(params)}`, 'Vorschlag-Serienfakturierung.pdf'),

  /**
   * Sammeldruck: ein PDF mit den definitiven Rechnungen des Laufs. Ein PDF fasst höchstens 200
   * Rechnungen; ein grösserer Lauf kommt in Teilen (`part` ab 1, die Antwort nennt `partCount`).
   * Die weiteren Teile senden den `stamp` der ersten Antwort mit: Hat sich die Auswahl seither
   * geändert, lehnt der Server mit {@link seriesPrintChangedCode} ab, statt verschobene Teile zu liefern.
   */
  pdf: (runId: string, kind: SeriesPrintKind, sort: SeriesPrintSort, part = 1, stamp?: string) =>
    fetchPdf(`/api/v1${base}/${runId}/pdf${queryOf({ kind, sort, part, stamp })}`, part > 1 ? `Serienrechnungen-Teil-${part}.pdf` : 'Serienrechnungen.pdf'),
}

/** Code der Ablehnung, wenn sich die Auswahl des Sammeldrucks zwischen zwei Teilen geändert hat (Server: `SeriesErrors.PrintChangedCode`). */
export const seriesPrintChangedCode = 'invoice.series.print_changed'

// ---- Eingabe aus dem Stand der Maske ---------------------------------------------------

/** Die änderbaren Felder einer Rechnung, wie der Server sie zum Rechnen und Speichern erwartet. */
export function inputOf(invoice: SeriesInvoice, priceInForeign: boolean): SeriesInvoiceInput {
  const foreign = priceInForeign && invoice.isForeignCurrency
  return {
    orderId: invoice.orderId,
    invoiceId: invoice.invoiceId,
    invoiceVersion: invoice.invoiceVersion,
    isSelected: invoice.isSelected,
    customerId: invoice.customerId,
    invoiceAddressId: invoice.invoiceAddressId,
    invoiceContactId: invoice.invoiceContactId,
    targetDossierId: invoice.targetDossierId,
    valueDate: invoice.valueDate,
    paymentSlipKind: invoice.paymentSlipKind,
    advanceAmount: invoice.amounts.advanceAmount,
    lines: invoice.lines.map((line) => ({
      key: line.key,
      isSelected: line.isSelected,
      itemId: line.itemId,
      itemName: line.isOverwritable ? line.itemName : null,
      factor: line.factor,
      quantity: line.quantity,
      unitPrice: foreign ? line.unitPriceForeign : line.unitPrice,
      isPriceForeign: foreign,
      discountPercent: line.discountPercent,
      vatCodeId: line.vatCodeId,
      dateFrom: line.dateFrom,
      dateTo: line.dateTo,
      isFinalInvoice: line.isFinalInvoice,
      textBlock: line.textBlock,
    })),
  }
}

// ---- Anzeige ---------------------------------------------------------------------------

const amountFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Betrag mit zwei Stellen und Tausendertrennung («1’234.50»). */
export const formatAmount = (value: number): string => amountFormat.format(value)

/** Dossier-Nr. in der Schreibweise aller Masken («226.11.04.003», wie `udf_PROJ_FormatProjectNo`). */
export function formatDossierNo(value: number | null | undefined): string {
  return formatDossierNumber(value ?? null)
}

/** Zahl aus einer Eingabe («1'234.5», «12,5»); `null`, wenn sie keine Zahl ist. */
export function parseDecimal(text: string): number | null {
  const cleaned = text.trim().replace(/['’\s]/g, '').replace(',', '.')
  if (cleaned === '' || !/^-?\d*(\.\d*)?$/.test(cleaned) || cleaned === '-' || cleaned === '.') {
    return cleaned === '' ? 0 : null
  }
  const value = Number.parseFloat(cleaned)
  return Number.isFinite(value) ? value : null
}

export const statusText = (invoice: Pick<SeriesInvoice, 'status' | 'itemState'>): string =>
  invoice.status === seriesStatus.final
    ? 'definitiv'
    : invoice.status === seriesStatus.draft
      ? 'gespeichert'
      : invoice.itemState === seriesItemStates.failed
        ? 'fehlgeschlagen'
        : 'Vorschlag'

/** Letzter Tag des Quartals als ISO-Datum (wie `SeriesRules.QuarterEnd`). */
export function quarterEndIso(year: number, quarter: number): string {
  const month = quarter * 3
  const day = new Date(Date.UTC(year, month, 0)).getUTCDate()
  return `${year}-${String(month).padStart(2, '0')}-${String(day).padStart(2, '0')}`
}

// ---- PDF -------------------------------------------------------------------------------

export interface SeriesPdf {
  blob: Blob
  fileName: string
  pageCount: number
  warnings: string[]
  /** Teil des Sammeldrucks (ab 1); 1 bei jedem anderen PDF. */
  part: number
  /** Anzahl Teile des Sammeldrucks; 1 bei jedem anderen PDF. */
  partCount: number
  /** Anzahl Rechnungen aller Teile des Sammeldrucks; 0, wenn der Server sie nicht nennt. */
  invoiceCount: number
  /** Stand der Auswahl des Sammeldrucks; die weiteren Teile senden ihn mit. Leer bei jedem anderen PDF. */
  stamp: string
}

function headerNumber(response: Response, name: string, fallback: number): number {
  const value = Number.parseInt(response.headers.get(name) ?? '', 10)
  return Number.isFinite(value) && value > 0 ? value : fallback
}

const pdfTimeoutMs = 180_000

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value)

const textOf = (value: unknown): string | undefined => (typeof value === 'string' && value !== '' ? value : undefined)

function headerList(response: Response, name: string): string[] {
  const raw = response.headers.get(name)
  if (raw === null || raw === '') {
    return []
  }
  try {
    const parsed: unknown = JSON.parse(raw)
    return Array.isArray(parsed) ? parsed.filter((entry): entry is string => typeof entry === 'string') : []
  } catch {
    return []
  }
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

/** Lädt ein PDF; wirft bei jeder Fehlerantwort einen {@link ApiError}. Ein Sammeldruck darf dauern (drei Minuten). */
async function fetchPdf(path: string, fallbackName: string): Promise<SeriesPdf> {
  let response: Response
  try {
    response = await fetch(path, {
      method: 'GET',
      // «X-Helios-Request» wie bei allen Aufrufen der Oberfläche (Schutz gegen untergeschobene Anfragen).
      headers: { Accept: 'application/pdf, application/problem+json', 'X-Helios-Request': '1' },
      credentials: 'same-origin',
      signal: typeof AbortSignal !== 'undefined' && typeof AbortSignal.timeout === 'function' ? AbortSignal.timeout(pdfTimeoutMs) : undefined,
    })
  } catch (failure) {
    const timedOut = isRecord(failure) && failure.name === 'TimeoutError'
    throw timedOut
      ? new ApiError(0, 'helios.technical.timeout', 'Der Server antwortet nicht.', [])
      : new ApiError(0, 'helios.technical.unreachable', 'Der Server ist nicht erreichbar.', [])
  }

  if (!response.ok) {
    let body: unknown
    try {
      body = await response.json()
    } catch {
      body = undefined
    }
    const problem = isRecord(body) ? body : {}
    const fallback = response.status === 401 ? 'Die Sitzung ist abgelaufen. Bitte neu anmelden.' : `Unerwarteter Fehler (HTTP ${response.status}).`
    throw new ApiError(
      response.status,
      textOf(problem.code) ?? 'helios.technical.unexpected',
      textOf(problem.detail) ?? textOf(problem.title) ?? fallback,
      detailsOf(problem.errors),
    )
  }

  const blob = await response.blob()
  const pages = Number.parseInt(response.headers.get('X-Helios-Page-Count') ?? '', 10)
  return {
    blob: blob.type === 'application/pdf' ? blob : new Blob([blob], { type: 'application/pdf' }),
    fileName: fileNameOf(response, fallbackName),
    pageCount: Number.isFinite(pages) ? pages : 0,
    warnings: headerList(response, 'X-Helios-Warnings'),
    part: headerNumber(response, 'X-Helios-Part', 1),
    partCount: headerNumber(response, 'X-Helios-Part-Count', 1),
    invoiceCount: headerNumber(response, 'X-Helios-Invoice-Count', 0),
    stamp: response.headers.get('X-Helios-Print-Stamp') ?? '',
  }
}

export const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))
