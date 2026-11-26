import { api, ApiError } from '../../../lib/api'
import type { DossierOption } from '../../project/dossiers/dossierApi'

// Schnittstelle der Maske «Auftrag» (Original: Context «Order») zu den Routen unter
// `api/v1/order/orders` (Entwurf Auftrag 8.3, Paket 3: Kopf; Paket 4: Summen). Schreibende
// Aufrufe senden die Versionsmarke als `version` im Inhalt wie die übrigen Masken; Befehle liefern
// nur die Id (Entwurf 5.3), die Maske liest danach neu.
//
// Die Antworten werden beim Lesen auf die Typen unten gebracht (`orderOf`, `totalsOf` …): fehlende
// Angaben erhalten eine Vorgabe, der Kopf darf als `data` oder flach kommen. So bleibt die Maske
// lesbar, solange Server und Oberfläche aus gleichzeitig gebauten Paketen stammen.

// ---------------------------------------------------------------------------------------------
// Feste Werte
// ---------------------------------------------------------------------------------------------

/** Rechte der Maske (Server: `OrderPermissions`); die API prüft sie ebenfalls. */
export const orderPermissions = {
  view: 'order.orders.view',
  edit: 'order.orders.edit',
  delete: 'order.orders.delete',
  schedule: 'order.orders.schedule',
} as const

/** Gruppenschlüssel der Typen, aus denen die Maske wählt (Server: `OrderTypeGroups`). */
export const orderTypeGroups = {
  orderType: 1087,
  status: 1092,
  addressKind: 1106,
  licenseType: 1047,
  contactType: 1226,
  deliveryType: 1217,
  paymentTerm: 1273,
  cleaningStatus: 1244,
  taskInsurance: 1545,
} as const

/** Status, die die Maske kennt (Liste 1092; Server: `OrderStatusRules`). */
export const orderStatus = {
  captured: 15,
  ready: 20,
  lastEditableTask: 24,
  dispatched: 25,
  reported: 30,
} as const

/** R-36: Eine Etappe samt Unterlisten ist bearbeitbar bei 15 bis 24. */
export const isTaskStatusEditable = (status: number): boolean => status >= orderStatus.captured && status <= orderStatus.lastEditableTask

/** R-37: Eine Etappe ist ab Status 25 nicht mehr löschbar. */
export const isTaskStatusDeletable = (status: number): boolean => status < orderStatus.dispatched

/** Längen und Grenzen wie in der API (`OrderEntry`, `OrderTask`, `OrderTaskAddress`, `OrderValues`). */
export const orderLimits = {
  title: 500,
  customerReference: 100,
  contact: 255,
  phone: 50,
  email: 254,
  longText: 4000,
  internalNotes: 20_000,
  taskName: 255,
  taskDateTimeText: 500,
  taskText: 4000,
  addressText: 200,
  addressPhone: 50,
  addressRemarks: 4000,
  quantityMax: 99_999_999.99,
  moneyMax: 9_999_999_999_999.99,
  maxItemsPerCall: 200,
} as const

/** Sprachen eines Auftrags (fest seit der Anlage, Vertrag 2.7). */
export const orderLanguages = [
  { value: 'de', label: 'Deutsch' },
  { value: 'fr', label: 'Französisch' },
  { value: 'it', label: 'Italienisch' },
  { value: 'en', label: 'Englisch' },
] as const

/** Namen der Geschäftsregeln, mit denen die API ablehnt und die die Maske einem Feld zuordnet. */
export const orderRules = {
  orderDateRequired: 'order.order.order_date_required',
  taskNotEditable: 'order.task.not_editable',
  taskNotDeletable: 'order.task.not_deletable',
  taskTimesOutOfOrder: 'order.task.times_out_of_order',
  requirementFunctionOrLicense: 'order.requirement.function_or_license_required',
} as const

// ---------------------------------------------------------------------------------------------
// Datensätze
// ---------------------------------------------------------------------------------------------

/**
 * Kopf und Texte, wie «Speichern» sie schreibt (Server: `OrderHeaderData`). Daten «JJJJ-MM-TT»,
 * Zeiten «HH:mm:ss». Felder ohne Oberfläche (Rechnungsadresse, verantwortliche Person, Barrechnung,
 * Rabattstufen 2–4, Agenten) schickt die Maske unverändert zurück.
 */
export interface OrderHeaderData {
  /** «Auftragstyp», Typgruppe 1087; 0 = leer. */
  orderTypeNumber: number
  /** Debitor. */
  customerId: string | null
  /** Kundenadresse. */
  customerAddressId: string | null
  customerContactId: string | null
  accountAddressId: string | null
  accountContactId: string | null
  bookingAgentAddressId: string | null
  bookingAgentContactId: string | null
  originAgentAddressId: string | null
  originAgentContactId: string | null
  destinationAgentAddressId: string | null
  destinationAgentContactId: string | null
  title: string
  orderDate: string
  firstContactDate: string | null
  surveyDate: string | null
  isVisitRequired: boolean
  /** «Referenz» unter «weitere Angaben». */
  customerReference: string
  /** Sachbearbeiter. */
  responsibleUserId: string | null
  /** Berater/Vermittler. */
  externalUserId: string | null
  /** Verkäufer. */
  accountManagerUserId: string | null
  responsiblePerson: string
  contact1: string
  contact2: string
  phone1: string
  phone2: string
  mobile: string
  /** «Int. KST» (alt Fax). */
  internalCostCenter: string
  email: string
  reachableFrom: string | null
  reachableTo: string | null
  contactTypeNumber: number
  deliveryTypeNumber: number
  paymentTermNumber: number
  priceListId: string | null
  /** Fremdwährung; `null` = Hauswährung. */
  currencyId: string | null
  isFlatRate: boolean
  flatTotal: number
  flatTotalForeign: number
  /** «Gesamtrabatt (%)». */
  discountPercent: number
  discount2Percent: number
  discount3Percent: number
  discount4Percent: number
  isCashInvoice: boolean
  /** Formatierte Texte (`docs/druck/formatierte-texte.md`). */
  textIntroduction: string
  textOurServices: string
  textYourServices: string
  textSpecial: string
  textRemarks: string
  textClosing: string
  textFreight: string
  /** Reiner Text. */
  internalNotes: string
  /** «Objekt». */
  objectDescription: string
  /** «Volumen». */
  volume: string
  cleaningCompanyAddressId: string | null
  cleaningStatusNumber: number
}

/** Ein Auftrag (`GET api/v1/order/orders/{id}`). */
export interface Order {
  id: string
  legacyId: number | null
  /** Auftragsnummer, bei der Anlage vergeben. */
  number: number
  departmentId: string
  branchId: string | null
  dossierId: string | null
  /** Dossier-Nr., falls der Server sie mitliefert; sonst liest die Maske sie nach. */
  dossierNumber: number | null
  quotationId: string | null
  quotationVersion: number
  parentOrderId: string | null
  /** Auftrag des auftraggebenden Bereichs («Referenz Auftrags-Nr.»). */
  sourceOrderId: string | null
  sourceOrderNumber: number | null
  language: string
  /** Kurs der Auftragswährung; ohne Fremdwährung 1. */
  exchangeRate: number
  /** Status des Kopfs (Liste 1092), nie von Hand. */
  status: number
  data: OrderHeaderData
  /** Der Kopf darf geändert werden (Recht, R-33, R-34). */
  isEditable: boolean
  /** Der Auftrag darf gelöscht werden (Recht, R-38). */
  canDelete: boolean
  /** Warum der Auftrag gesperrt ist, in Worten. */
  lockReasons: string[]
  /** Versionsmarke des Kopfs. */
  version: number
}

/** Zeile der Trefferliste (`OrderListItemDto`). */
export interface OrderListItem {
  id: string
  number: number
  title: string
  orderDate: string | null
  status: number
  departmentId: string | null
  branchId: string | null
  dossierId: string | null
  customerId: string | null
  /** Name des Debitors, falls der Server ihn mitliefert; sonst liest die Liste ihn nach. */
  customerName: string | null
  responsibleUserId: string | null
  customerReference: string
}

export interface OrderPage {
  items: OrderListItem[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

/** Kriterien der Suche (Entwurf 8.3, `SearchOrders`). Leere Angaben schränken nicht ein. */
export interface OrderSearch {
  /** Nummer, Titel oder Referenz. */
  text?: string
  departmentId?: string
  branchId?: string
  statusNumbers?: number[]
  customerId?: string
  addressId?: string
  dossierId?: string
  responsibleUserId?: string
  externalUserId?: string
  orderDateFrom?: string
  orderDateTo?: string
  taskDateFrom?: string
  taskDateTo?: string
  page: number
  pageSize: number
}

/** Auswahlzeile eines Auftrags (`GET options/{id}`). */
export interface OrderOption {
  id: string
  number: number
  title: string
}

/** Summen des Auftrags (`GET {id}/totals`, Paket 4). */
export interface OrderTotals {
  orderId: string
  netAmount: number
  discountAmount: number
  totalAmount: number
  netAmountForeign: number
  discountAmountForeign: number
  totalAmountForeign: number
  /** Kurs, mit dem gerechnet ist. */
  exchangeRate: number
  /** Am Auftragsdatum gibt es keinen Kurs; es gilt 1 (R-15, Reg. A-047). */
  isExchangeRateMissing: boolean
  isFlatRate: boolean
  /** Wirksamer Gesamtbetrag: bei «Pauschal» der Pauschalbetrag. */
  effectiveTotal: number
  effectiveTotalForeign: number
  /** Davon Positionen optionaler Etappen. */
  optionTotalAmount: number
  calculatedAt: string | null
  /** Artikel und Preise sind angeschlossen («Auswahl» möglich). */
  isItemCatalogAvailable: boolean
  /** Kurse sind angeschlossen. */
  isCurrencyRatesAvailable: boolean
  /** Meldungen der Rechnung in Worten. */
  warnings: string[]
}

/** «Neu» ohne Dossier-Modul (Vertrag 2.8): Kunde und Bereich. */
export interface CreateOrderInput {
  dossierId: string | null
  quotationId: string | null
  customerId: string | null
  departmentId: string | null
  branchId: string | null
}

// ---------------------------------------------------------------------------------------------
// Lesen der Antworten
// ---------------------------------------------------------------------------------------------

export type Raw = Record<string, unknown>

export const isRaw = (value: unknown): value is Raw => typeof value === 'object' && value !== null && !Array.isArray(value)

export const rawOf = (value: unknown): Raw => (isRaw(value) ? value : {})

/** Erster vorhandener Wert unter einem der Namen. */
export const field = (source: Raw, ...names: string[]): unknown => {
  for (const name of names) {
    if (source[name] !== undefined) {
      return source[name]
    }
  }
  return undefined
}

export const textOf = (value: unknown): string => (typeof value === 'string' ? value : typeof value === 'number' ? String(value) : '')

export const numberOf = (value: unknown, fallback = 0): number => {
  if (typeof value === 'number' && Number.isFinite(value)) {
    return value
  }
  if (typeof value === 'string' && value.trim() !== '' && Number.isFinite(Number(value))) {
    return Number(value)
  }
  return fallback
}

export const numberOrNull = (value: unknown): number | null => {
  const parsed = numberOf(value, Number.NaN)
  return Number.isNaN(parsed) ? null : parsed
}

export const boolOf = (value: unknown): boolean => value === true

/** Id oder `null`; die leere Id gilt als «kein Verweis». */
export const idOf = (value: unknown): string | null =>
  typeof value === 'string' && value !== '' && value !== '00000000-0000-0000-0000-000000000000' ? value : null

/** Datum «JJJJ-MM-TT» oder `null`. */
export const dateOf = (value: unknown): string | null => (typeof value === 'string' && value.length >= 10 ? value.slice(0, 10) : null)

/** Zeit «HH:mm:ss» oder `null`. */
export const timeOf = (value: unknown): string | null => {
  if (typeof value !== 'string' || value === '') {
    return null
  }
  const time = value.includes('T') ? value.slice(value.indexOf('T') + 1) : value
  return time.length === 5 ? `${time}:00` : time.slice(0, 8)
}

/** Meldungen als Texte, auch wenn der Server Objekte mit `message` liefert. */
export const textsOf = (value: unknown): string[] =>
  Array.isArray(value)
    ? value.flatMap((entry: unknown) => (typeof entry === 'string' ? [entry] : isRaw(entry) && typeof entry.message === 'string' ? [entry.message] : []))
    : []

/** Inhalt eines Datensatzes: unter `data` oder flach. */
export const dataOf = (source: Raw): Raw => (isRaw(source.data) ? source.data : source)

/** Kopf aus der Antwort, als `data` oder flach. */
export function headerDataOf(value: unknown): OrderHeaderData {
  const d = dataOf(rawOf(value))
  return {
    orderTypeNumber: numberOf(d.orderTypeNumber),
    customerId: idOf(d.customerId),
    customerAddressId: idOf(d.customerAddressId),
    customerContactId: idOf(d.customerContactId),
    accountAddressId: idOf(d.accountAddressId),
    accountContactId: idOf(d.accountContactId),
    bookingAgentAddressId: idOf(d.bookingAgentAddressId),
    bookingAgentContactId: idOf(d.bookingAgentContactId),
    originAgentAddressId: idOf(d.originAgentAddressId),
    originAgentContactId: idOf(d.originAgentContactId),
    destinationAgentAddressId: idOf(d.destinationAgentAddressId),
    destinationAgentContactId: idOf(d.destinationAgentContactId),
    title: textOf(d.title),
    orderDate: dateOf(d.orderDate) ?? '',
    firstContactDate: dateOf(d.firstContactDate),
    surveyDate: dateOf(d.surveyDate),
    isVisitRequired: boolOf(d.isVisitRequired),
    customerReference: textOf(d.customerReference),
    responsibleUserId: idOf(d.responsibleUserId),
    externalUserId: idOf(d.externalUserId),
    accountManagerUserId: idOf(d.accountManagerUserId),
    responsiblePerson: textOf(d.responsiblePerson),
    contact1: textOf(d.contact1),
    contact2: textOf(d.contact2),
    phone1: textOf(d.phone1),
    phone2: textOf(d.phone2),
    mobile: textOf(d.mobile),
    internalCostCenter: textOf(d.internalCostCenter),
    email: textOf(d.email),
    reachableFrom: timeOf(d.reachableFrom),
    reachableTo: timeOf(d.reachableTo),
    contactTypeNumber: numberOf(d.contactTypeNumber),
    deliveryTypeNumber: numberOf(d.deliveryTypeNumber),
    paymentTermNumber: numberOf(d.paymentTermNumber),
    priceListId: idOf(d.priceListId),
    currencyId: idOf(d.currencyId),
    isFlatRate: boolOf(d.isFlatRate),
    flatTotal: numberOf(d.flatTotal),
    flatTotalForeign: numberOf(d.flatTotalForeign),
    discountPercent: numberOf(d.discountPercent),
    discount2Percent: numberOf(d.discount2Percent),
    discount3Percent: numberOf(d.discount3Percent),
    discount4Percent: numberOf(d.discount4Percent),
    isCashInvoice: boolOf(d.isCashInvoice),
    textIntroduction: textOf(d.textIntroduction),
    textOurServices: textOf(d.textOurServices),
    textYourServices: textOf(d.textYourServices),
    textSpecial: textOf(d.textSpecial),
    textRemarks: textOf(d.textRemarks),
    textClosing: textOf(d.textClosing),
    textFreight: textOf(d.textFreight),
    internalNotes: textOf(d.internalNotes),
    objectDescription: textOf(d.objectDescription),
    volume: textOf(d.volume),
    cleaningCompanyAddressId: idOf(d.cleaningCompanyAddressId),
    cleaningStatusNumber: numberOf(d.cleaningStatusNumber),
  }
}

export function orderOf(value: unknown): Order {
  const o = rawOf(value)
  const lockReasons = textsOf(field(o, 'lockReasons', 'lockedReasons', 'locks'))
  const editable = field(o, 'isEditable', 'canEdit')
  return {
    id: textOf(o.id),
    legacyId: numberOrNull(o.legacyId),
    number: numberOf(field(o, 'number', 'orderNumber')),
    departmentId: textOf(o.departmentId),
    branchId: idOf(o.branchId),
    dossierId: idOf(o.dossierId),
    dossierNumber: numberOrNull(field(o, 'dossierNumber', 'projectNumber')),
    quotationId: idOf(o.quotationId),
    quotationVersion: numberOf(o.quotationVersion, 1),
    parentOrderId: idOf(o.parentOrderId),
    sourceOrderId: idOf(o.sourceOrderId),
    sourceOrderNumber: numberOrNull(field(o, 'sourceOrderNumber', 'referenceOrderNumber')),
    language: textOf(o.language) || 'de',
    exchangeRate: numberOf(o.exchangeRate, 1),
    status: numberOf(field(o, 'status', 'statusNumber'), orderStatus.captured),
    data: headerDataOf(o),
    isEditable: editable === undefined ? lockReasons.length === 0 : editable === true,
    canDelete: o.canDelete === undefined ? true : o.canDelete === true,
    lockReasons,
    version: numberOf(o.version),
  }
}

function listItemOf(value: unknown): OrderListItem {
  const o = rawOf(value)
  const name = field(o, 'customerName')
  return {
    id: textOf(o.id),
    number: numberOf(field(o, 'number', 'orderNumber')),
    title: textOf(o.title),
    orderDate: dateOf(o.orderDate),
    status: numberOf(field(o, 'status', 'statusNumber')),
    departmentId: idOf(o.departmentId),
    branchId: idOf(o.branchId),
    dossierId: idOf(o.dossierId),
    customerId: idOf(o.customerId),
    customerName: typeof name === 'string' ? name : null,
    responsibleUserId: idOf(o.responsibleUserId),
    customerReference: textOf(o.customerReference),
  }
}

export function totalsOf(value: unknown, orderId: string): OrderTotals {
  const t = rawOf(value)
  const totalAmount = numberOf(t.totalAmount)
  const totalAmountForeign = numberOf(t.totalAmountForeign)
  return {
    orderId: textOf(t.orderId) || orderId,
    netAmount: numberOf(t.netAmount),
    discountAmount: numberOf(t.discountAmount),
    totalAmount,
    netAmountForeign: numberOf(t.netAmountForeign),
    discountAmountForeign: numberOf(t.discountAmountForeign),
    totalAmountForeign,
    exchangeRate: numberOf(t.exchangeRate, 1),
    isExchangeRateMissing: boolOf(field(t, 'isExchangeRateMissing', 'exchangeRateMissing', 'isRateMissing', 'rateMissing')),
    isFlatRate: boolOf(t.isFlatRate),
    effectiveTotal: numberOf(field(t, 'effectiveTotal', 'effectiveTotalAmount'), totalAmount),
    effectiveTotalForeign: numberOf(field(t, 'effectiveTotalForeign', 'effectiveTotalAmountForeign'), totalAmountForeign),
    optionTotalAmount: numberOf(t.optionTotalAmount),
    calculatedAt: typeof t.calculatedAt === 'string' ? t.calculatedAt : null,
    isItemCatalogAvailable: t.isItemCatalogAvailable === undefined ? true : boolOf(t.isItemCatalogAvailable),
    isCurrencyRatesAvailable: t.isCurrencyRatesAvailable === undefined ? true : boolOf(t.isCurrencyRatesAvailable),
    warnings: textsOf(t.warnings),
  }
}

/**
 * Id aus der Antwort auf `POST`: Der Befehl liefert die Id; je nach Controller steht sie als
 * blosser Text, als `{ id }` oder `{ orderId }`.
 */
export function idOfCreated(response: unknown, what: string): string {
  if (typeof response === 'string' && response !== '') {
    return response
  }
  const id = isRaw(response) ? (idOf(response.orderId) ?? idOf(response.id)) : null
  if (id !== null) {
    return id
  }
  throw new ApiError(0, 'helios.technical.invalid_response', `Der Server hat ${what} angelegt, aber keine Id gemeldet.`, [])
}

/** Die Route fehlt (noch): Das Paket, das sie baut, ist nicht zusammengeführt. */
export const isNotFound = (failure: unknown): boolean => failure instanceof ApiError && failure.status === 404

// ---------------------------------------------------------------------------------------------
// Schlüssel im Abfrage-Cache
// ---------------------------------------------------------------------------------------------

/** Gemeinsamer Anfang aller Abfragen zu Aufträgen (zum Verwerfen). */
export const ordersQueryKey = ['order', 'orders'] as const
export const orderQueryKey = (id: string) => [...ordersQueryKey, 'detail', id] as const
export const orderSearchQueryKey = (search: OrderSearch) => [...ordersQueryKey, 'search', search] as const
export const orderTotalsQueryKey = (id: string) => [...ordersQueryKey, 'totals', id] as const
export const orderOptionQueryKey = (id: string) => [...ordersQueryKey, 'option', id] as const
export const orderDossierNumberQueryKey = (dossierId: string) => [...ordersQueryKey, 'dossier-number', dossierId] as const

// ---------------------------------------------------------------------------------------------
// Aufrufe
// ---------------------------------------------------------------------------------------------

const base = '/order/orders'

/** Der Auftrag aus der Antwort eines Befehls; ohne ihn (nur Id oder leer) wird er gelesen. */
async function orderOrRead(id: string, response: unknown): Promise<Order> {
  if (isRaw(response) && response.id === id && response.version !== undefined) {
    return orderOf(response)
  }
  return orderOf(await api<unknown>(`${base}/${id}`))
}

function searchQuery(search: OrderSearch): string {
  const query = new URLSearchParams()
  const text = (name: string, value: string | undefined) => {
    const trimmed = value?.trim() ?? ''
    if (trimmed !== '') {
      query.set(name, trimmed)
    }
  }
  text('text', search.text)
  text('departmentId', search.departmentId)
  text('branchId', search.branchId)
  text('customerId', search.customerId)
  text('addressId', search.addressId)
  text('dossierId', search.dossierId)
  text('responsibleUserId', search.responsibleUserId)
  text('externalUserId', search.externalUserId)
  text('orderDateFrom', search.orderDateFrom)
  text('orderDateTo', search.orderDateTo)
  text('taskDateFrom', search.taskDateFrom)
  text('taskDateTo', search.taskDateTo)
  for (const status of search.statusNumbers ?? []) {
    query.append('statusNumbers', String(status))
  }
  query.set('page', String(search.page))
  query.set('pageSize', String(search.pageSize))
  return `?${query.toString()}`
}

export const orderApi = {
  /** Eine Seite der Suche, auf dem Server gefiltert und geblättert. */
  search: async (search: OrderSearch): Promise<OrderPage> => {
    const page = rawOf(await api<unknown>(`${base}${searchQuery(search)}`))
    const items = Array.isArray(page.items) ? page.items.map(listItemOf) : []
    return {
      items,
      page: numberOf(page.page, search.page),
      pageSize: numberOf(page.pageSize, search.pageSize),
      totalCount: numberOf(page.totalCount, items.length),
      totalPages: Math.max(1, numberOf(page.totalPages, 1)),
    }
  },

  /** Kopf eines Auftrags mit Versionsmarke und Sperrgründen. */
  get: async (id: string): Promise<Order> => orderOf(await api<unknown>(`${base}/${id}`)),

  /** Nummer und Titel eines Auftrags (für «Referenz Auftrags-Nr.»). */
  option: async (id: string): Promise<OrderOption> => {
    const o = rawOf(await api<unknown>(`${base}/options/${id}`))
    return { id: textOf(o.id) || id, number: numberOf(field(o, 'number', 'orderNumber')), title: textOf(o.title) }
  },

  /** «Neu» ohne Dossier-Modul: Auftrag mit Kunde und Bereich und einer ersten Etappe. Liefert die Id. */
  create: async (input: CreateOrderInput): Promise<string> => idOfCreated(await api<unknown>(base, { method: 'POST', body: input }), 'den Auftrag'),

  /**
   * «Neu» mit Dossier-Modul (Vertrag 2.8): Der Auftrag entsteht über den Befehl des Dossiers
   * `AddOrderToDossier(DossierId, ChecklistId)`, aus der Offerte des Dossiers oder leer. Liefert die Id.
   */
  createInDossier: async (dossierId: string, checklistId: string): Promise<string> =>
    idOfCreated(await api<unknown>(`/project/dossiers/${dossierId}/orders`, { method: 'POST', body: { checklistId } }), 'den Auftrag'),

  /**
   * «Speichern»: Kopf und Texte mit der Versionsmarke, auf der die Eingaben beruhen. Liefert den
   * Auftrag im Stand nach dem Speichern; antwortet der Server ohne ihn, wird er gelesen.
   * `flatTotalInForeignCurrency`: der Pauschalbetrag wurde in Fremdwährung eingegeben (R-23).
   */
  update: async (id: string, version: number, data: OrderHeaderData, flatTotalInForeignCurrency: boolean): Promise<Order> =>
    orderOrRead(id, await api<unknown>(`${base}/${id}`, { method: 'PUT', body: { version, data, flatTotalInForeignCurrency } })),

  /** «Kurs aktualisieren»: Kurs am Auftragsdatum neu lesen; der Server rechnet die Positionen neu. */
  refreshExchangeRate: async (id: string, version: number): Promise<Order> =>
    orderOrRead(id, await api<unknown>(`${base}/${id}/exchange-rate`, { method: 'POST', body: { version } })),

  /** Löschen eines Auftrags ohne Dossier (R-38); Aufträge eines Dossiers löscht das Dossier (Vertrag 2.8). */
  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  /** Summen des Auftrags. */
  totals: async (id: string): Promise<OrderTotals> => totalsOf(await api<unknown>(`${base}/${id}/totals`), id),

  /** Dossier-Nr. zum Dossier des Auftrags (Auswahlzeile des Dossiers, verlangt nur eine Anmeldung). */
  dossierNumber: async (dossierId: string): Promise<number | null> => numberOrNull(rawOf(await api<unknown>(`/project/dossiers/options/${dossierId}`)).number),

  /** Auswahlzeile eines Dossiers («Neu» aus dem Dossier). */
  dossierOption: (dossierId: string) => api<DossierOption>(`/project/dossiers/options/${dossierId}`),
}
