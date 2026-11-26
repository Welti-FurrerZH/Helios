import { parseNumber } from '../../quotation/offers/positions/offerPositionApi'
import type { Order, OrderHeaderData } from './orderApi'
import type { OrderTask, OrderTaskAddress, OrderTaskAddressData, OrderTaskData } from './tasks/orderTaskApi'

// Eingaben der Maske «Auftrag»: Kopf, gewählte Etappe und gewählte Etappenadresse werden je für
// sich geführt und mit ihrer eigenen Versionsmarke gespeichert (Entwurf Auftrag 3.1, 5.3). Den
// Stand eines Formulars führt `useEditing` der Maske «Offerte» (dieselbe Mechanik in beiden Masken).

/** Eingaben des Kopfs: wie `OrderHeaderData`, nur die Zahlen als Text, wie die Eingabefelder sie führen. */
export type HeadDraft = Omit<OrderHeaderData, 'discountPercent' | 'flatTotal' | 'flatTotalForeign'> & {
  discountPercent: string
  flatTotal: string
  flatTotalForeign: string
  /** Welcher der beiden Pauschalbeträge zuletzt eingegeben wurde (R-22, R-23). */
  flatInForeign: boolean
}

/** Eingaben einer Etappe: die Pause als Text. */
export type TaskDraft = Omit<OrderTaskData, 'breakHours'> & { breakHours: string }

export type AddressDraft = OrderTaskAddressData

const fixed2 = (value: number): string => value.toFixed(2)

export const headDraftOf = (order: Order): HeadDraft => ({
  ...order.data,
  discountPercent: String(order.data.discountPercent),
  flatTotal: fixed2(order.data.flatTotal),
  flatTotalForeign: fixed2(order.data.flatTotalForeign),
  flatInForeign: false,
})

export const emptyHeadDraft = (): HeadDraft => ({
  orderTypeNumber: 0,
  customerId: null,
  customerAddressId: null,
  customerContactId: null,
  accountAddressId: null,
  accountContactId: null,
  bookingAgentAddressId: null,
  bookingAgentContactId: null,
  originAgentAddressId: null,
  originAgentContactId: null,
  destinationAgentAddressId: null,
  destinationAgentContactId: null,
  title: '',
  orderDate: '',
  firstContactDate: null,
  surveyDate: null,
  isVisitRequired: false,
  customerReference: '',
  responsibleUserId: null,
  externalUserId: null,
  accountManagerUserId: null,
  responsiblePerson: '',
  contact1: '',
  contact2: '',
  phone1: '',
  phone2: '',
  mobile: '',
  internalCostCenter: '',
  email: '',
  reachableFrom: null,
  reachableTo: null,
  contactTypeNumber: 0,
  deliveryTypeNumber: 0,
  paymentTermNumber: 0,
  priceListId: null,
  currencyId: null,
  isFlatRate: false,
  flatTotal: '0.00',
  flatTotalForeign: '0.00',
  flatInForeign: false,
  discountPercent: '0',
  discount2Percent: 0,
  discount3Percent: 0,
  discount4Percent: 0,
  isCashInvoice: false,
  textIntroduction: '',
  textOurServices: '',
  textYourServices: '',
  textSpecial: '',
  textRemarks: '',
  textClosing: '',
  textFreight: '',
  internalNotes: '',
  objectDescription: '',
  volume: '',
  cleaningCompanyAddressId: null,
  cleaningStatusNumber: 0,
})

/** Meldungen zu einzelnen Feldern, nach dem Feld des Formulars (z. B. «title»). */
export type FieldErrors = Partial<Record<string, string>>

export const noFieldErrors: FieldErrors = {}

/** Prüft den Kopf vor dem Senden, soweit es ohne die API geht, und bringt ihn in die Form der API. */
export function checkHead(draft: HeadDraft): { data: OrderHeaderData | null; errors: FieldErrors } {
  const errors: FieldErrors = {}
  if (draft.orderDate === '') {
    errors.orderDate = 'Bitte das Auftragsdatum eingeben.'
  }
  if (draft.customerId === null) {
    errors.customerId = 'Bitte den Kunden (Debitor) wählen.'
  }
  if (draft.externalUserId === null) {
    // Pflichtfeld im Original (Order.resolved.xml, cbxAgentList mandatory).
    errors.externalUserId = 'Bitte den Berater/Vermittler wählen.'
  }
  const discount = parseNumber(draft.discountPercent)
  if (discount === null || discount < 0 || discount > 100) {
    errors.discountPercent = 'Der Gesamtrabatt muss zwischen 0 und 100 % liegen und darf höchstens zwei Nachkommastellen haben.'
  }
  const flatTotal = parseNumber(draft.flatTotal)
  const flatTotalForeign = parseNumber(draft.flatTotalForeign)
  if (flatTotal === null || flatTotal < 0 || flatTotalForeign === null || flatTotalForeign < 0) {
    errors.flatTotal = 'Der Gesamtbetrag darf nicht negativ sein und höchstens zwei Nachkommastellen haben.'
  } else if (draft.isFlatRate && (draft.flatInForeign && draft.currencyId !== null ? flatTotalForeign : flatTotal) <= 0) {
    errors.flatTotal = 'Bei «Pauschal» muss der Gesamtbetrag grösser als 0 sein.'
  }
  if (Object.keys(errors).length > 0 || discount === null || flatTotal === null || flatTotalForeign === null) {
    return { data: null, errors }
  }
  const { flatInForeign: _flatInForeign, ...rest } = draft
  void _flatInForeign
  return {
    data: {
      ...rest,
      title: draft.title.trim(),
      customerReference: draft.customerReference.trim(),
      surveyDate: draft.isVisitRequired ? draft.surveyDate : null,
      discountPercent: discount,
      flatTotal: draft.isFlatRate ? flatTotal : 0,
      flatTotalForeign: draft.isFlatRate && draft.currencyId !== null ? flatTotalForeign : draft.isFlatRate ? flatTotal : 0,
    },
    errors,
  }
}

export const taskDraftOf = (task: OrderTask): TaskDraft => ({ ...task.data, breakHours: String(task.data.breakHours) })

export const emptyTaskDraft = (): TaskDraft => ({
  name: '',
  isOption: false,
  dateFrom: '',
  dateTo: null,
  dateTimeText: '',
  depotTimeFrom: null,
  depotTimeTo: null,
  customerTimeFrom: null,
  customerTimeTo: null,
  breakHours: '0',
  insuranceNumber: 0,
  showInScheduling: true,
  schedulingDepartmentId: null,
  isReturn: false,
  locationId: null,
  dispoLocationId: null,
  plannedDate: null,
  description: '',
  freight: '',
  volume: '',
  dispoRemarks: '',
  heavyItems: '',
  auxiliaryMaterial: '',
  assembly: '',
  packing: '',
  instructions: '',
})

/** Vergleicht «HH:mm:ss»; leer gilt als nicht gesetzt. */
const minutes = (time: string | null): number | null => {
  if (time === null) {
    return null
  }
  const [hours, mins] = time.split(':')
  return Number(hours) * 60 + Number(mins)
}

/** Prüft die Etappe vor dem Senden (R-30, R-35 prüft der Server) und bringt sie in die Form der API. */
export function checkTask(draft: TaskDraft): { data: OrderTaskData | null; errors: FieldErrors } {
  const errors: FieldErrors = {}
  if (draft.dateFrom === '') {
    errors.dateFrom = 'Bitte das Datum von eingeben.'
  } else if (draft.dateTo !== null && draft.dateTo < draft.dateFrom) {
    errors.dateTo = 'Das Datum bis darf nicht vor dem Datum von liegen.'
  }
  const times = [draft.depotTimeFrom, draft.customerTimeFrom, draft.customerTimeTo, draft.depotTimeTo].map(minutes)
  const set = times.filter((value): value is number => value !== null)
  if (set.some((value, index) => index > 0 && value < (set[index - 1] ?? value))) {
    errors.depotTimeFrom = 'Die Zeiten müssen in der Reihenfolge Depot von, Kunde von, Kunde bis, Depot bis liegen.'
  }
  const breakHours = parseNumber(draft.breakHours, 5)
  if (breakHours === null || breakHours < 0) {
    errors.breakHours = 'Die Pause ist eine Zahl ab 0 (Stunden).'
  }
  if (Object.keys(errors).length > 0 || breakHours === null) {
    return { data: null, errors }
  }
  return { data: { ...draft, name: draft.name.trim(), dateTimeText: draft.dateTimeText.trim(), breakHours }, errors }
}

export const addressDraftOf = (address: OrderTaskAddress): AddressDraft => ({ ...address.data })

/** Vorgabe der Zeiten, wenn «Depot» eingeschaltet wird (R-31; einstellbar auf dem Server). */
export const defaultDepotTimes = { from: '06:30:00', to: '18:00:00' } as const
