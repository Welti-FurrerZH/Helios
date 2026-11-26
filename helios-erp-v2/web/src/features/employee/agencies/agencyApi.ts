import { api } from '../../../lib/api'

/** Agentur (Personal- oder Fahrzeugverleiher), wie die Maske «Agentur Kontakt» sie zeigt. */
export interface Agency {
  id: string
  /** Name der Agentur (Feld «Agentur»). */
  name: string
  /** Ansprechperson oder Namenszusatz (Feld «Name»). */
  contactName: string
  street: string
  postalCode: string
  city: string
  /** Id eines Landes (Modul Adresse); `null` ohne Land. */
  countryId: string | null
  /** Feld «Telefon G». */
  phone: string
  /** Feld «Telefax». */
  fax: string
  /** Empfänger der Bestellungen; mehrere Adressen mit «; » getrennt, leer ohne. */
  email: string
  /** Text der Bestell-Mail: reiner Text, Zeilenumbrüche als `\n`. */
  mailText: string
  /** Versandzeit als «HH:mm»; `null` ohne. */
  sendTime: string | null
  /** Nur aktive Agenturen werden für neue Zuordnungen angeboten. */
  isActive: boolean
  /** Id des Bereichs (Maske «Bereich»); `null` nur bei Altdaten ohne Bereich. */
  departmentId: string | null
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

export interface AgencyInput {
  name: string
  contactName: string
  street: string
  postalCode: string
  city: string
  countryId: string | null
  phone: string
  fax: string
  email: string
  mailText: string
  /** «HH:mm» oder `null`. */
  sendTime: string | null
  isActive: boolean
  departmentId: string | null
}

/** Eintrag der Auswahlliste «Agentur» für andere Masken (Agenturmitarbeiter, Agenturfahrzeug, Agentur Bestellung). */
export interface AgencyOption {
  id: string
  name: string
  departmentId: string | null
  /** Nicht aktive Agenturen erscheinen nur mit `includeInactive`. */
  isActive: boolean
  /** Versandzeit als «HH:mm»; `null` ohne. */
  sendTime: string | null
  /** Die Agentur hat einen Empfänger für Bestellungen. */
  canReceiveOrders: boolean
  legacyId: number | null
}

/** Kontakt einer Agentur für Bestellpapier und Bestell-Mail (Maske «Agentur Bestellung»). */
export interface AgencyContact {
  id: string
  name: string
  contactName: string
  /** Anschrift ohne leere Zeilen: Agentur, Name, Strasse, «PLZ Ort». */
  addressLines: string[]
  countryId: string | null
  phone: string
  fax: string
  /** Empfänger der Bestellung, eine Adresse je Eintrag. */
  recipients: string[]
  mailText: string
  sendTime: string | null
  isActive: boolean
  departmentId: string | null
}

export interface AgencyOptionsFilter {
  /** Nur Agenturen dieses Bereichs. */
  departmentId?: string
  /** Auch nicht aktive Agenturen liefern, um eine bestehende Zuordnung zu beschriften. */
  includeInactive?: boolean
}

/** Grenzen wie in der API (`Agency.NameMaxLength` usw.). */
export const agencyLimits = {
  name: 200,
  contactName: 200,
  street: 200,
  postalCode: 20,
  city: 100,
  phone: 50,
  fax: 50,
  email: 500,
  mailText: 20000,
} as const

/** Schlüssel der Liste im Abfrage-Cache (alle Bereiche). */
export const agenciesQueryKey = ['employee', 'agencies'] as const

/** Schlüssel einer Auswahlliste im Abfrage-Cache; die Maske «Agentur Kontakt» erklärt alle nach jeder Änderung für veraltet. */
export const agencyOptionsQueryPrefix = ['employee', 'agencies', 'options'] as const
export const agencyOptionsQueryKey = (filter: AgencyOptionsFilter = {}) =>
  [...agencyOptionsQueryPrefix, filter.departmentId ?? '', filter.includeInactive ?? false] as const

/** Schlüssel des Kontakts einer Agentur im Abfrage-Cache. */
export const agencyContactQueryPrefix = ['employee', 'agencies', 'contact'] as const
export const agencyContactQueryKey = (id: string) => [...agencyContactQueryPrefix, id] as const

const base = '/employee/agencies'

function optionsPath(filter: AgencyOptionsFilter): string {
  const query = new URLSearchParams()
  if (filter.departmentId) {
    query.set('departmentId', filter.departmentId)
  }
  if (filter.includeInactive) {
    query.set('includeInactive', 'true')
  }
  const text = query.toString()
  return `${base}/options${text === '' ? '' : `?${text}`}`
}

export const agencyApi = {
  /** Alle Agenturen aller Bereiche; verlangt das Leserecht der Maske. */
  list: () => api<Agency[]>(base),

  /**
   * Auswahlliste für andere Masken, z. B. `agencyApi.options({ departmentId })`.
   * Verlangt nur eine Anmeldung, kein Recht auf die Maske «Agentur Kontakt».
   */
  options: (filter: AgencyOptionsFilter = {}) => api<AgencyOption[]>(optionsPath(filter)),

  /** Kontakt einer Agentur für Bestellpapier und Bestell-Mail; verlangt nur eine Anmeldung. */
  contact: (id: string) => api<AgencyContact>(`${base}/${id}/contact`),

  create: (input: AgencyInput) => api<Agency>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: AgencyInput) =>
    api<Agency>(`${base}/${id}`, { method: 'PUT', body: { version, data: input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
