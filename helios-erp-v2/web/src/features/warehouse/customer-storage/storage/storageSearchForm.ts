import type { RentPickedOption } from '../../rentaccounts/RentOptionPicker'
import { parseInvoiceNumber, parseOrderNumber, parsePositiveInteger } from '../shared/storageFormat'
import { storagePageSizes, storageSearchPath, storageSearchQuery, type StorageCapabilities, type StorageOrderSearchParams } from './customerStorageApi'

// Kriterien des Suchdialogs der Maske «Kundenlager» (Entwurf Kundenlager 5.1): die Eingaben, wie die Maske
// sie zwischen zwei Aufrufen behält, und ihre Umsetzung in die Angaben für den Server. Die Suche ist ein GET;
// jeder gewählte Kunde steht als eigenes `customerIds=<Id>` in der Adresse. Der Server nimmt eine Anfragezeile
// von höchstens 8192 Byte an (Vorgabe von Kestrel) – darum begrenzt die Maske die Kunden und die Länge der
// Adresse selbst und meldet es beim Feld, statt die Suche mit einem technischen Fehler scheitern zu lassen.

/** Kriterien, wie die Maske sie zwischen zwei Aufrufen des Dialogs behält. */
export interface StorageSearchForm {
  /** Leer: alle Bereiche (nur Administratoren). */
  departmentId: string
  branchId: string
  orderNumberFrom: string
  orderNumberTo: string
  taskDateFrom: string
  taskDateTo: string
  title: string
  invoiceNumberFrom: string
  invoiceNumberTo: string
  dossier: RentPickedOption | null
  responsibleUserId: string
  externalUserId: string
  owner: string
  goodNumber: string
  customers: RentPickedOption[]
}

export function emptyStorageSearchForm(departmentId: string): StorageSearchForm {
  return {
    departmentId,
    branchId: '',
    orderNumberFrom: '',
    orderNumberTo: '',
    taskDateFrom: '',
    taskDateTo: '',
    title: '',
    invoiceNumberFrom: '',
    invoiceNumberTo: '',
    dossier: null,
    responsibleUserId: '',
    externalUserId: '',
    owner: '',
    goodNumber: '',
    customers: [],
  }
}

/** Grenzen der Suche. */
export const storageSearchLimits = {
  /** Höchstens so viele Kunden nimmt die Suche an (der Server nähme 200, die Adresse der Anfrage nicht). */
  customers: 100,
  /** Längste Anfragezeile des Servers in Byte, samt Methode, Pfad und Protokoll. */
  requestLine: 8192,
  /** Längste Adresse (Pfad und Abfrageteil), die die Maske schickt; lässt Platz für Methode und Protokoll. */
  requestTarget: 7600,
} as const

/** Meldung, sobald die Höchstzahl Kunden gewählt ist. */
export const customerLimitText = `Höchstens ${storageSearchLimits.customers} Kunden je Suche.`

/** Adresse der Suche, wie sie in der Anfragezeile steht (nur ASCII, also Zeichen = Byte). */
export const storageSearchTarget = (params: StorageOrderSearchParams): string => `/api/v1${storageSearchPath}?${storageSearchQuery(params)}`

/** Angaben für den Server, oder die Meldung zur ersten Eingabe, die nicht stimmt. */
export function storageSearchParamsOf(form: StorageSearchForm, capabilities: Pick<StorageCapabilities, 'invoiceSearch'>): StorageOrderSearchParams | string {
  const orderFrom = parseOrderNumber(form.orderNumberFrom)
  const orderTo = parseOrderNumber(form.orderNumberTo)
  if (orderFrom === null || orderTo === null) {
    return 'Die Auftr.-Nr. ist keine Nummer (z. B. 300-00001).'
  }
  const invoiceFrom = capabilities.invoiceSearch ? parseInvoiceNumber(form.invoiceNumberFrom) : undefined
  const invoiceTo = capabilities.invoiceSearch ? parseInvoiceNumber(form.invoiceNumberTo) : undefined
  if (invoiceFrom === null || invoiceTo === null) {
    return 'Die Re.-Nr. ist keine Nummer.'
  }
  const goodNumber = parsePositiveInteger(form.goodNumber)
  if (goodNumber === null) {
    return 'Die Objekt-Nr. ist keine Nummer.'
  }
  if (form.taskDateFrom !== '' && form.taskDateTo !== '' && form.taskDateTo < form.taskDateFrom) {
    return 'Das Etappendatum «bis» liegt vor dem Datum «von».'
  }
  if (form.customers.length > storageSearchLimits.customers) {
    return `${customerLimitText} Gewählt sind ${form.customers.length}; bitte Kunden entfernen.`
  }
  const params: StorageOrderSearchParams = {
    departmentId: form.departmentId || undefined,
    branchId: form.branchId || undefined,
    orderNumberFrom: orderFrom,
    orderNumberTo: orderTo,
    taskDateFrom: form.taskDateFrom || undefined,
    taskDateTo: form.taskDateTo || undefined,
    title: form.title.trim() || undefined,
    invoiceNumberFrom: invoiceFrom,
    invoiceNumberTo: invoiceTo,
    dossierId: form.dossier?.id,
    responsibleUserId: form.responsibleUserId || undefined,
    externalUserId: form.externalUserId || undefined,
    owner: form.owner.trim() || undefined,
    goodNumber,
    customerIds: form.customers.length === 0 ? undefined : form.customers.map((customer) => customer.id),
    page: 1,
    pageSize: storagePageSizes.search,
  }
  if (storageSearchTarget(params).length > storageSearchLimits.requestTarget) {
    return 'Die Suche enthält zu viele Angaben für eine Anfrage: bitte weniger Kunden wählen oder Auftragstitel und Eigentümer kürzen.'
  }
  return params
}
