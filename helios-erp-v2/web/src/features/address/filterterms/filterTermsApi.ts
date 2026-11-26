import { api } from '../../../lib/api'

/** Filterbegriff, wie die Maske «Adressen Filterbegriffe» ihn zeigt. */
export interface FilterTerm {
  /** Diese Id speichert die Adresse, die den Begriff trägt. Sie ändert sich nie. */
  id: string
  name: string
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

/** Gruppe mit ihren Begriffen, sortiert nach dem Text. */
export interface FilterTermGroup {
  id: string
  /** Feste Nummer der Gruppe: 1 = «Kategorie», 2 = «Branche» der Adresse. */
  number: number
  name: string
  /** Versionsmarke: muss beim Ändern mitgegeben werden. */
  version: number
  terms: FilterTerm[]
}

/** Filterbegriff für die Auswahl in anderen Masken. */
export interface FilterTermOption {
  id: string
  /** Schlüssel im Altsystem, nur für übernommene Begriffe. */
  legacyId: number | null
  name: string
  /** Gelöscht: steht nicht mehr zur Auswahl, bestehende Verweise bleiben lesbar. */
  isDeleted: boolean
}

/** Gruppe mit ihren Begriffen für die Auswahl in anderen Masken. */
export interface FilterTermGroupOption {
  id: string
  number: number
  name: string
  isDeleted: boolean
  terms: FilterTermOption[]
}

/** Nummer der Gruppe, deren Begriffe das Feld «Kategorie» der Adresse füllen. */
export const categoryGroupNumber = 1

/** Nummer der Gruppe, deren Begriffe das Feld «Branche» der Adresse füllen. */
export const lineOfBusinessGroupNumber = 2

/** Die Gruppen, auf die sich die Maske «Adresse» fest bezieht. */
export const standardGroupNumbers: readonly number[] = [categoryGroupNumber, lineOfBusinessGroupNumber]

/** Schlüssel der Gruppenliste im Abfrage-Cache. */
export const filterTermGroupsQueryKey = ['address', 'filter-terms', 'groups'] as const

/** Beginn der Schlüssel der Auswahllisten im Abfrage-Cache; die Maske erklärt sie nach jeder Änderung für veraltet. */
export const filterTermOptionsQueryPrefix = ['address', 'filter-terms', 'options'] as const

/** Schlüssel der Auswahlliste im Abfrage-Cache. */
export const filterTermOptionsQueryKey = (includeDeleted = false) => [...filterTermOptionsQueryPrefix, includeDeleted] as const

/** Name der Geschäftsregel, mit der die API einen bereits vorhandenen Begriff ablehnt. */
export const filterTermNameTakenRule = 'address.filterterm.term_name_taken'

const base = '/address/filter-terms'

export const filterTermsApi = {
  list: () => api<FilterTermGroup[]>(base),

  /**
   * Gruppen und Begriffe für die Auswahl in anderen Masken (Adresse, Adresssuche). Verlangt nur
   * eine Anmeldung, kein Recht auf die Maske «Adressen Filterbegriffe».
   */
  options: (includeDeleted = false) => api<FilterTermGroupOption[]>(`${base}/options${includeDeleted ? '?includeDeleted=true' : ''}`),

  /** Legt die Gruppen 1 («Kategorie») und 2 («Branche») an, soweit sie fehlen; liefert alle Gruppen. */
  createStandardGroups: () => api<FilterTermGroup[]>(`${base}/standard-groups`, { method: 'POST' }),

  updateGroup: (id: string, version: number, name: string) =>
    api<FilterTermGroup>(`${base}/${id}`, { method: 'PUT', body: { version, name } }),

  addTerm: (groupId: string, name: string) => api<FilterTermGroup>(`${base}/${groupId}/terms`, { method: 'POST', body: { name } }),

  updateTerm: (groupId: string, termId: string, version: number, name: string) =>
    api<FilterTermGroup>(`${base}/${groupId}/terms/${termId}`, { method: 'PUT', body: { version, name } }),

  removeTerm: (groupId: string, termId: string, version: number) =>
    api<FilterTermGroup>(`${base}/${groupId}/terms/${termId}?version=${version}`, { method: 'DELETE' }),
}
