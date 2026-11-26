import { api } from '../../../lib/api'

/** Sprachen der Korrespondenz. */
export const addressLanguages = [
  { code: 'de', name: 'Deutsch' },
  { code: 'fr', name: 'Französisch' },
  { code: 'it', name: 'Italienisch' },
  { code: 'en', name: 'Englisch' },
] as const

/** Kontaktperson einer Adresse. */
export interface AddressContact {
  id: string
  /** «Kontaktnr.»: laufende Nummer innerhalb der Adresse. */
  number: number
  salutationId: string | null
  title: string
  name: string
  firstName: string
  phone: string
  mobile: string
  fax: string
  email: string
  department: string
  function: string
  /** Ids der Filterbegriffe der Gruppe «Kategorie». */
  categoryTermIds: string[]
  isActive: boolean
  isMainContact: boolean
}

/** Adresse mit ihren Kontaktpersonen, wie die Maske «Adresse» sie zeigt. */
export interface Address {
  id: string
  /** «Adress-Nr.»; 0 = ohne Nummer. */
  number: number
  salutationId: string | null
  title: string
  name: string
  firstName: string
  /** Kurzname; hat in der Maske kein Feld und wird unverändert zurückgegeben. */
  shortName: string
  addressLine1: string
  addressLine2: string
  street: string
  houseNumber: string
  /** Frühere Schreibweise der Strasse in einem Feld, nur lesbar. */
  legacyStreetLine: string
  /** Die frühere Schreibweise weicht ab und die Adresse ist nicht «Korrigiert». */
  hasStreetDifference: boolean
  postBox: string
  /** Fünfte Adresszeile; hat in der Maske kein Feld und wird unverändert zurückgegeben. */
  addressLine5: string
  zip: string
  city: string
  countryId: string | null
  /** «de», «fr», «it» oder «en». */
  language: string
  phone1: string
  phone2: string
  fax: string
  mobile: string
  email: string
  web: string
  remarks: string
  isActive: boolean
  isBusiness: boolean
  isCreditor: boolean
  isAgent: boolean
  isCleaningCompany: boolean
  isShippingCompany: boolean
  isAirline: boolean
  isExcludedFromTransfer: boolean
  isAddressCorrected: boolean
  categoryTermIds: string[]
  lineOfBusinessTermIds: string[]
  /** «Verantwortlich»: Id eines Benutzers der Firma (Auswahl über `usersApi.options`) oder `null`. */
  responsibleUserId: string | null
  departmentId: string | null
  contacts: AddressContact[]
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
  createdAt: string
  createdBy: string
  modifiedAt: string | null
  modifiedBy: string | null
}

/** Zeile der Adressliste. */
export interface AddressListItem {
  id: string
  number: number
  salutationId: string | null
  name: string
  firstName: string
  addressLine1: string
  street: string
  zip: string
  city: string
  countryId: string | null
  language: string
  phone: string
  email: string
  isActive: boolean
}

/** Eine Seite der Adressliste. */
export interface AddressPage {
  items: AddressListItem[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

/** Einschränkungen der Adressliste; leere Angaben schränken nicht ein. */
export interface AddressListParams {
  /** Freie Suche über Name, Vorname, Kurzname, Ort, Postleitzahl und Adressnummer. */
  search?: string
  street?: string
  phone?: string
  email?: string
  departmentId?: string
  categoryTermId?: string
  lineOfBusinessTermId?: string
  activeOnly?: boolean
  businessOnly?: boolean
  page: number
  pageSize: number
}

export interface AddressContactInput {
  /** Id einer bestehenden Kontaktperson; `null` für eine neue. */
  id: string | null
  salutationId: string | null
  title: string
  name: string
  firstName: string
  phone: string
  mobile: string
  fax: string
  email: string
  department: string
  function: string
  categoryTermIds: string[]
  isActive: boolean
  isMainContact: boolean
}

/** Alle Angaben einer Adresse; Kontaktpersonen, die fehlen, werden gelöscht. */
export interface AddressInput {
  salutationId: string | null
  title: string
  name: string
  firstName: string
  shortName: string
  addressLine1: string
  addressLine2: string
  street: string
  houseNumber: string
  postBox: string
  addressLine5: string
  zip: string
  city: string
  countryId: string | null
  language: string
  phone1: string
  phone2: string
  fax: string
  mobile: string
  email: string
  web: string
  remarks: string
  isActive: boolean
  isBusiness: boolean
  isCreditor: boolean
  isAgent: boolean
  isCleaningCompany: boolean
  isShippingCompany: boolean
  isAirline: boolean
  isExcludedFromTransfer: boolean
  isAddressCorrected: boolean
  categoryTermIds: string[]
  lineOfBusinessTermIds: string[]
  responsibleUserId: string | null
  departmentId: string | null
  contacts: AddressContactInput[]
}

/** Kontaktperson für die Auswahl in anderen Masken. */
export interface AddressContactOption {
  id: string
  legacyId: number | null
  number: number
  salutationId: string | null
  title: string
  name: string
  firstName: string
  displayName: string
  phone: string
  mobile: string
  email: string
  department: string
  function: string
  isMainContact: boolean
  isActive: boolean
  isDeleted: boolean
}

/** Adresse für die Auswahl und Anzeige in anderen Masken (Kunde, Mitarbeiter, Offerte, Auftrag, Rechnung). */
export interface AddressOption {
  id: string
  legacyId: number | null
  number: number
  salutationId: string | null
  title: string
  name: string
  firstName: string
  /** Name und Vorname in einer Zeile. */
  displayName: string
  addressLine1: string
  addressLine2: string
  /** Strasse und Hausnummer, wie Dokumente sie schreiben. */
  streetAndNumber: string
  postBox: string
  zip: string
  city: string
  countryId: string | null
  language: string
  phone: string
  mobile: string
  email: string
  isBusiness: boolean
  isActive: boolean
  /** Gelöscht: steht nicht mehr zur Auswahl, bestehende Verweise bleiben lesbar. */
  isDeleted: boolean
  /** Nur beim Einzelabruf gefüllt (dort auch gelöschte Kontaktpersonen); in der Suche und in `optionsByIds` leer. */
  contacts: AddressContactOption[]
}

/** Rolle, auf die andere Masken die Auswahl einschränken. */
export type AddressRole = 'Agent' | 'ShippingCompany' | 'CleaningCompany' | 'Airline' | 'Creditor'

export interface AddressOptionSearch {
  search?: string
  role?: AddressRole
  includeInactive?: boolean
  /** Anzahl Treffer (Vorgabe 25, höchstens 100). */
  take?: number
}

/** Längen wie in der API (`AddressEntry`, `AddressContact`). */
export const addressLimits = {
  name: 400,
  firstName: 200,
  title: 100,
  line: 200,
  houseNumber: 30,
  zip: 15,
  city: 200,
  phone: 50,
  email: 255,
  web: 255,
  remarks: 20000,
  contactName: 100,
  contactFirstName: 100,
  contactTitle: 50,
  contactPhone: 50,
  contactEmail: 255,
  contactDepartment: 100,
  contactFunction: 500,
} as const

/** Gemeinsamer Anfang aller Abfragen zu Adressen im Abfrage-Cache (zum Verwerfen). */
export const addressesQueryKey = ['address', 'addresses'] as const

/** Schlüssel aller Seiten der Adressliste. */
export const addressListQueryKey = [...addressesQueryKey, 'list'] as const

/** Schlüssel einer Adresse mit ihren Kontaktpersonen. */
export const addressDetailQueryKey = (id: string) => [...addressesQueryKey, 'detail', id] as const

/** Schlüssel der Auswahl für andere Masken. */
export const addressOptionsQueryKey = (search: AddressOptionSearch = {}) =>
  [...addressesQueryKey, 'options', search.search ?? '', search.role ?? '', search.includeInactive === true, search.take ?? 0] as const

/** Höchstens so viele Ids nimmt der Server je Anfrage an (Vertrag K-6); `optionsByIds` teilt grössere Mengen auf. */
export const addressOptionsByIdsLimit = 200

/** Schlüssel einer gebündelten Abfrage nach Ids (`optionsByIds`), in der Reihenfolge der Ids. */
export const addressOptionsByIdsQueryKey = (ids: readonly string[]) => [...addressesQueryKey, 'options-by-ids', ...ids] as const

const base = '/address/addresses'

/** Jede Id einmal, in Teilen zu höchstens `addressOptionsByIdsLimit`. */
function idChunks(ids: readonly string[]): string[][] {
  const unique = [...new Set(ids)]
  const chunks: string[][] = []
  for (let start = 0; start < unique.length; start += addressOptionsByIdsLimit) {
    chunks.push(unique.slice(start, start + addressOptionsByIdsLimit))
  }
  return chunks
}

function listQuery(params: AddressListParams): string {
  const query = new URLSearchParams()
  const text = (name: string, value: string | undefined) => {
    const trimmed = value?.trim() ?? ''
    if (trimmed !== '') {
      query.set(name, trimmed)
    }
  }
  text('search', params.search)
  text('street', params.street)
  text('phone', params.phone)
  text('email', params.email)
  text('departmentId', params.departmentId)
  text('categoryTermIds', params.categoryTermId)
  text('lineOfBusinessTermIds', params.lineOfBusinessTermId)
  if (params.activeOnly === true) {
    query.set('isActive', 'true')
  }
  if (params.businessOnly === true) {
    query.set('isBusiness', 'true')
  }
  query.set('page', String(params.page))
  query.set('pageSize', String(params.pageSize))
  return `?${query.toString()}`
}

function optionQuery(search: AddressOptionSearch): string {
  const query = new URLSearchParams()
  const text = search.search?.trim() ?? ''
  if (text !== '') {
    query.set('search', text)
  }
  if (search.role) {
    query.set('role', search.role)
  }
  if (search.includeInactive === true) {
    query.set('includeInactive', 'true')
  }
  if (search.take !== undefined) {
    query.set('take', String(search.take))
  }
  const result = query.toString()
  return result ? `?${result}` : ''
}

export const addressApi = {
  /** Eine Seite der Adressen, auf dem Server gesucht und sortiert; verlangt das Leserecht der Maske. */
  list: (params: AddressListParams) => api<AddressPage>(`${base}${listQuery(params)}`),

  get: (id: string) => api<Address>(`${base}/${id}`),

  /**
   * Die ersten Treffer einer Suche für die Auswahl in anderen Masken; verlangt nur eine
   * Anmeldung. Gelöschte Adressen erscheinen nie, inaktive nur auf Wunsch.
   */
  options: (search: AddressOptionSearch = {}) => api<AddressOption[]>(`${base}/options${optionQuery(search)}`),

  /** Eine Adresse mit ihren Kontaktpersonen für die Anzeige in anderen Masken, auch eine gelöschte. */
  option: (id: string) => api<AddressOption>(`${base}/options/${id}`),

  /**
   * Mehrere Adressen für die Listen anderer Masken, auch inaktive und gelöschte (`isDeleted`),
   * ohne Kontaktpersonen; unbekannte Ids fehlen. Jede Adresse einmal, in der Reihenfolge von
   * `ids`. Ohne Ids keine Anfrage; mehr als 200 Ids gehen in mehreren Anfragen. Verlangt nur eine Anmeldung.
   */
  optionsByIds: async (ids: readonly string[]): Promise<AddressOption[]> => {
    const parts = await Promise.all(
      idChunks(ids).map((chunk) => api<AddressOption[]>(`${base}/options/by-ids`, { method: 'POST', body: chunk })),
    )
    return parts.flat()
  },

  create: (input: AddressInput) => api<Address>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: AddressInput) =>
    api<Address>(`${base}/${id}`, { method: 'PUT', body: { version, data: input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
