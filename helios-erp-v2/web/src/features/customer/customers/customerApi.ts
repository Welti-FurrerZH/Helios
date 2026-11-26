import { api } from '../../../lib/api'

/** Kunde, wie die Maske «Kunde» ihn zeigt. */
export interface Customer {
  id: string
  /** «Kunden-Nr.»: vom Server vergeben, danach fest. */
  number: number
  /** Id der Kundenadresse (Maske «Adresse»); `null` nur bei Altdaten ohne Adresse. */
  addressId: string | null
  /** Kopie von Name und Vorname der Kundenadresse. */
  name: string
  /** Kopie der Adressnummer; 0 = ohne Nummer. */
  addressNumber: number
  invoiceAddressId: string | null
  /** Abweichende Lieferadresse (Maske «Adresse»); `null` = keine. */
  deliveryAddressId: string | null
  /** Abweichende Abholadresse (Maske «Adresse»); `null` = keine. */
  pickupAddressId: string | null
  groupId: string | null
  priority: number
  /** Kundentyp: Nummer eines Werts des Typs 1003; 0 = keiner. */
  typeNumber: number
  currencyId: string | null
  secondCurrencyId: string | null
  bankId: string | null
  /** «Preisliste»: Id einer Preisliste der Maske «Artikelpreise» oder `null`. */
  priceListId: string | null
  /**
   * Preisliste als Schlüssel des Altsystems. Solange `priceListId` fehlt, zeigt die Maske damit,
   * welche Preisliste das Altsystem führte; `null`, sobald die Preisliste geändert wurde.
   */
  priceListLegacyId: number | null
  /** Kontierungsvorschlag: Nummer eines Werts des Typs 1206. */
  accountProposalNumber: number
  departmentId: string | null
  /** Zahlungskondition: Nummer eines Werts des Typs 1273; 0 = keine. */
  paymentTermNumber: number
  discountPercent: number
  warehouseInvoicingPeriod: number
  rentalInvoicingPeriod: number
  isActive: boolean
  /** «Inaktiv ab» als ISO-Datum (JJJJ-MM-TT). */
  inactiveFrom: string | null
  /** «Kunde gesperrt». */
  isBlocked: boolean
  remarks: string
  /** Kostenstelle; hat in der Maske kein Feld und wird unverändert zurückgegeben. */
  costCenter: string
  /** Bewilligungen: Nummern von Werten des Typs 1047. */
  licenseTypeNumbers: number[]
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
  createdAt: string
  createdBy: string
  modifiedAt: string | null
  modifiedBy: string | null
}

/** Zeile der Kundenliste. */
export interface CustomerListItem {
  id: string
  number: number
  name: string
  addressNumber: number
  groupId: string | null
  typeNumber: number
  priority: number
  currencyId: string | null
  isActive: boolean
  isBlocked: boolean
}

/** Eine Seite einer Suche. */
export interface CustomerPageOf<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

export type CustomerPage = CustomerPageOf<CustomerListItem>

/** Einschränkungen der Kundenliste; leere Angaben schränken nicht ein. */
export interface CustomerListParams {
  /** Freie Suche über Name, Kundennummer und Adressnummer. */
  search?: string
  groupId?: string
  /** Kundentyp als Nummer; 0 oder leer = alle. */
  typeNumber?: number
  activeOnly?: boolean
  blockedOnly?: boolean
  page: number
  pageSize: number
}

/** Alle Angaben eines Kunden beim Anlegen und Ändern. */
export interface CustomerInput {
  /** Kundenadresse; beim Anlegen Pflicht, danach fest. */
  addressId: string | null
  /** Name und Vorname der Kundenadresse (`AddressOption.displayName`); `null` lässt die Kopie stehen. */
  addressName: string | null
  /** Adressnummer der Kundenadresse (`AddressOption.number`). */
  addressNumber: number
  invoiceAddressId: string | null
  deliveryAddressId: string | null
  pickupAddressId: string | null
  groupId: string | null
  priority: number
  typeNumber: number
  currencyId: string | null
  secondCurrencyId: string | null
  bankId: string | null
  /** «Preisliste»: Id einer Preisliste der Maske «Artikelpreise» oder `null`. */
  priceListId: string | null
  /** Schlüssel des Altsystems, unverändert zurückgegeben; die API leert ihn, wenn sich `priceListId` ändert. */
  priceListLegacyId: number | null
  accountProposalNumber: number
  departmentId: string | null
  paymentTermNumber: number
  discountPercent: number
  warehouseInvoicingPeriod: number
  rentalInvoicingPeriod: number
  /** «Aktiv»: ändert nur ein Administrator; für alle anderen gilt beim Anlegen die Vorgabe. */
  isActive: boolean
  inactiveFrom: string | null
  isBlocked: boolean
  remarks: string
  costCenter: string
  licenseTypeNumbers: number[]
}

/** Kunde für die Auswahl und Anzeige in anderen Masken (Offerte, Auftrag, Rechnung, Lager, Projekt). */
export interface CustomerOption {
  id: string
  /** Schlüssel im Altsystem (`intCustomerID`); `null` bei neu angelegten Kunden. */
  legacyId: number | null
  number: number
  name: string
  addressId: string | null
  addressNumber: number
  /** Abweichende Rechnungsadresse; `null` = Kundenadresse. */
  invoiceAddressId: string | null
  /** Abweichende Lieferadresse; `null` = keine. */
  deliveryAddressId: string | null
  /** Abweichende Abholadresse; `null` = keine. */
  pickupAddressId: string | null
  groupId: string | null
  priority: number
  typeNumber: number
  currencyId: string | null
  secondCurrencyId: string | null
  bankId: string | null
  /** Preisliste des Kunden (Maske «Artikelpreise») oder `null`; Vorschlag für Offerte und Auftrag. */
  priceListId: string | null
  /** Dieselbe Preisliste als Schlüssel des Altsystems; gilt, solange `priceListId` fehlt. */
  priceListLegacyId: number | null
  accountProposalNumber: number
  departmentId: string | null
  paymentTermNumber: number
  discountPercent: number
  warehouseInvoicingPeriod: number
  rentalInvoicingPeriod: number
  costCenter: string
  isActive: boolean
  isBlocked: boolean
  /** Gelöscht: steht nicht mehr zur Auswahl, bestehende Verweise bleiben lesbar. */
  isDeleted: boolean
}

export interface CustomerOptionSearch {
  /** Wörter, die im Namen vorkommen, oder die Kunden- bzw. Adressnummer. */
  search?: string
  /** Nur Kunden mit dieser Kundenadresse. */
  addressId?: string
  includeInactive?: boolean
  includeBlocked?: boolean
  /** Seite ab 1 (Vorgabe 1). */
  page?: number
  /** Zeilen je Seite (Vorgabe 25, höchstens 100). */
  pageSize?: number
}

/** Gruppenschlüssel der Maske «Typen», aus denen der Kunde wählt (`Customer.resolved.xml:74-98`). */
export const customerTypeKeys = {
  /** «Kundentyp». */
  customerType: 1003,
  /** «Bewilligung». */
  license: 1047,
  /** «Kontierungsvorschlag». */
  accountProposal: 1206,
  /** «Zahlungskondition». */
  paymentTerm: 1273,
} as const

/** Kontierungsvorschlag, bei dem der Bereich des Kunden gilt; nur dann ist «Bereich» änderbar. */
export const accountProposalByDepartment = 20

/** Vorgaben eines neuen Kunden wie im Original (`usp_CUST_NewCustomer`). */
export const customerDefaults = { accountProposalNumber: 1, invoicingPeriod: 30 } as const

/** Längen wie in der API (`CustomerEntry`). */
export const customerLimits = { remarks: 20000 } as const

/** Gemeinsamer Anfang aller Abfragen zu Kunden im Abfrage-Cache (zum Verwerfen). */
export const customersQueryKey = ['customer', 'customers'] as const

/** Schlüssel aller Seiten der Kundenliste. */
export const customerListQueryKey = [...customersQueryKey, 'list'] as const

/** Schlüssel eines Kunden. */
export const customerDetailQueryKey = (id: string) => [...customersQueryKey, 'detail', id] as const

/** Schlüssel der Auswahl für andere Masken. */
export const customerOptionsQueryKey = (search: CustomerOptionSearch = {}) =>
  [
    ...customersQueryKey,
    'options',
    search.search ?? '',
    search.addressId ?? '',
    search.includeInactive === true,
    search.includeBlocked === true,
    search.page ?? 1,
    search.pageSize ?? 0,
  ] as const

/** Schlüssel eines Kunden, wie andere Masken ihn anzeigen. */
export const customerOptionQueryKey = (id: string) => [...customersQueryKey, 'option', id] as const

/** Höchstens so viele Ids nimmt der Server je Anfrage an (Vertrag K-6); `optionsByIds` teilt grössere Mengen auf. */
export const customerOptionsByIdsLimit = 200

/** Schlüssel einer gebündelten Abfrage nach Ids (`optionsByIds`), in der Reihenfolge der Ids. */
export const customerOptionsByIdsQueryKey = (ids: readonly string[]) => [...customersQueryKey, 'options-by-ids', ...ids] as const

const base = '/customer/customers'

/** Jede Id einmal, in Teilen zu höchstens `customerOptionsByIdsLimit`. */
function idChunks(ids: readonly string[]): string[][] {
  const unique = [...new Set(ids)]
  const chunks: string[][] = []
  for (let start = 0; start < unique.length; start += customerOptionsByIdsLimit) {
    chunks.push(unique.slice(start, start + customerOptionsByIdsLimit))
  }
  return chunks
}

function listQuery(params: CustomerListParams): string {
  const query = new URLSearchParams()
  const search = params.search?.trim() ?? ''
  if (search !== '') {
    query.set('search', search)
  }
  if (params.groupId) {
    query.set('groupId', params.groupId)
  }
  if (params.typeNumber !== undefined && params.typeNumber > 0) {
    query.set('typeNumber', String(params.typeNumber))
  }
  if (params.activeOnly === true) {
    query.set('isActive', 'true')
  }
  if (params.blockedOnly === true) {
    query.set('isBlocked', 'true')
  }
  query.set('page', String(params.page))
  query.set('pageSize', String(params.pageSize))
  return `?${query.toString()}`
}

function optionQuery(search: CustomerOptionSearch): string {
  const query = new URLSearchParams()
  const text = search.search?.trim() ?? ''
  if (text !== '') {
    query.set('search', text)
  }
  if (search.addressId) {
    query.set('addressId', search.addressId)
  }
  if (search.includeInactive === true) {
    query.set('includeInactive', 'true')
  }
  if (search.includeBlocked === true) {
    query.set('includeBlocked', 'true')
  }
  if (search.page !== undefined) {
    query.set('page', String(search.page))
  }
  if (search.pageSize !== undefined) {
    query.set('pageSize', String(search.pageSize))
  }
  const result = query.toString()
  return result ? `?${result}` : ''
}

export const customerApi = {
  /** Eine Seite der Kunden, auf dem Server gesucht und sortiert; verlangt das Leserecht der Maske. */
  list: (params: CustomerListParams) => api<CustomerPage>(`${base}${listQuery(params)}`),

  get: (id: string) => api<Customer>(`${base}/${id}`),

  /**
   * Eine Seite einer Suche für die Auswahl in anderen Masken; verlangt nur eine Anmeldung.
   * Gelöschte Kunden erscheinen nie, inaktive und gesperrte nur auf Wunsch.
   */
  options: (search: CustomerOptionSearch = {}) => api<CustomerPageOf<CustomerOption>>(`${base}/options${optionQuery(search)}`),

  /** Ein Kunde für die Anzeige in anderen Masken, auch ein inaktiver, gesperrter oder gelöschter. */
  option: (id: string) => api<CustomerOption>(`${base}/options/${id}`),

  /**
   * Mehrere Kunden für die Listen anderer Masken, auch inaktive, gesperrte und gelöschte
   * (`isDeleted`); unbekannte Ids fehlen. Jeder Kunde einmal, in der Reihenfolge von `ids`.
   * Ohne Ids keine Anfrage; mehr als 200 Ids gehen in mehreren Anfragen. Verlangt nur eine Anmeldung.
   */
  optionsByIds: async (ids: readonly string[]): Promise<CustomerOption[]> => {
    const parts = await Promise.all(
      idChunks(ids).map((chunk) => api<CustomerOption[]>(`${base}/options/by-ids`, { method: 'POST', body: chunk })),
    )
    return parts.flat()
  },

  create: (input: CustomerInput) => api<Customer>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: CustomerInput) =>
    api<Customer>(`${base}/${id}`, { method: 'PUT', body: { version, data: input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
