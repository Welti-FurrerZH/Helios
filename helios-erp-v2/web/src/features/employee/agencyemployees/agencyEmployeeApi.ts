import { api } from '../../../lib/api'

/**
 * Zeitraum, in dem ein Agenturmitarbeiter zur Verfügung steht (Liste «Detail»); beide Tage
 * eingeschlossen. Gleich aufgebaut wie der Zeitraum eines Agenturfahrzeugs.
 */
export interface AgencyEmployeePeriod {
  id: string
  agencyEmployeeId: string
  /** Erster Tag als «yyyy-MM-dd». */
  dateFrom: string
  /** Letzter Tag als «yyyy-MM-dd». */
  dateTo: string
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

/** Agenturmitarbeiter, wie die Maske «Agenturmitarbeiter» ihn im Formular zeigt. */
export interface AgencyEmployee {
  id: string
  /** Feld «Mitarbeiter Nr.»; vom System vergeben, 0 nur bei Altdaten ohne Nummer. */
  employeeNumber: number
  /** Id der Agentur (Maske «Agentur Kontakt»); `null` ohne. */
  agencyId: string | null
  /** Freier Text zur Agentur. */
  agencyName: string
  /** Name der gewählten Agentur, sonst der freie Text. */
  agencyDisplayName: string
  name: string
  street: string
  postalCode: string
  city: string
  /** Id eines Landes (Modul Adresse); `null` ohne Land. */
  countryId: string | null
  /** Feld «Telefon P». */
  phonePrivate: string
  /** Feld «Telefon G». */
  phoneBusiness: string
  /** Bemerkung: reiner Text, Zeilenumbrüche als `\n`. */
  remarks: string
  /** Fähigkeit: Id einer Funktion der Maske «Funktion»; `null` ohne. */
  functionId: string | null
  /** Führerschein: Nummer eines Werts des Typs 1031; `null` ohne. */
  licenseType: number | null
  /** Nur aktive Agenturmitarbeiter bietet die Einsatzplanung an. */
  isActive: boolean
  /** Feld «Agentur Intern». */
  isInternal: boolean
  /** Id des Bereichs (Maske «Bereich»); `null` nur bei Altdaten ohne Bereich. */
  departmentId: string | null
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. Die Zeiträume tragen eine eigene. */
  version: number
}

/** Zeile der Liste der Maske (ohne Zeiträume). */
export interface AgencyEmployeeListItem {
  id: string
  employeeNumber: number
  agencyId: string | null
  /** Name der gewählten Agentur, sonst der freie Text. */
  agencyDisplayName: string
  name: string
  functionId: string | null
  isActive: boolean
  isInternal: boolean
  departmentId: string | null
}

export interface AgencyEmployeeInput {
  name: string
  agencyId: string | null
  agencyName: string
  street: string
  postalCode: string
  city: string
  countryId: string | null
  phonePrivate: string
  phoneBusiness: string
  remarks: string
  functionId: string | null
  licenseType: number | null
  /** «Aktiv» schaltet nur ein Administrator; von anderen lehnt die API einen geänderten Wert ab. */
  isActive: boolean
  isInternal: boolean
  departmentId: string | null
}

/** Eintrag der Auswahlliste «Agenturmitarbeiter» für andere Masken (Einsatzplanung, Agentur Bestellung). */
export interface AgencyEmployeeOption {
  id: string
  employeeNumber: number
  name: string
  agencyId: string | null
  /** Name der gewählten Agentur, sonst der freie Text. */
  agencyName: string
  functionId: string | null
  licenseType: number | null
  isInternal: boolean
  /** Nicht aktive Agenturmitarbeiter erscheinen nur mit `includeInactive`. */
  isActive: boolean
  departmentId: string | null
  legacyId: number | null
}

export interface AgencyEmployeeOptionsFilter {
  /** Nur Agenturmitarbeiter dieses Bereichs. */
  departmentId?: string
  /** Nur die Mitarbeiter dieser Agentur. */
  agencyId?: string
  /** Nur Mitarbeiter, die an diesem Tag («yyyy-MM-dd») zur Verfügung stehen. */
  availableOn?: string
  /** Auch nicht aktive liefern, um einen bestehenden Einsatz zu beschriften. */
  includeInactive?: boolean
}

/** Grenzen wie in der API (`AgencyEmployee.NameMaxLength` usw.). */
export const agencyEmployeeLimits = {
  name: 200,
  agencyName: 200,
  street: 200,
  postalCode: 20,
  city: 100,
  phone: 50,
  remarks: 20000,
} as const

/** Typ der Typenverwaltung, aus dem die Maske den Führerschein wählt. */
export const agencyEmployeeDriverLicenseTypeGroup = 1031

/** Schlüssel der Liste im Abfrage-Cache (alle Bereiche). */
export const agencyEmployeesQueryKey = ['employee', 'agency-employees', 'list'] as const

/** Schlüssel eines einzelnen Agenturmitarbeiters im Abfrage-Cache. */
export const agencyEmployeeQueryPrefix = ['employee', 'agency-employees', 'detail'] as const
export const agencyEmployeeQueryKey = (id: string) => [...agencyEmployeeQueryPrefix, id] as const

/** Schlüssel einer Auswahlliste im Abfrage-Cache; die Maske erklärt alle nach jeder Änderung für veraltet. */
export const agencyEmployeeOptionsQueryPrefix = ['employee', 'agency-employees', 'options'] as const
export const agencyEmployeeOptionsQueryKey = (filter: AgencyEmployeeOptionsFilter = {}) =>
  [
    ...agencyEmployeeOptionsQueryPrefix,
    filter.departmentId ?? '',
    filter.agencyId ?? '',
    filter.availableOn ?? '',
    filter.includeInactive ?? false,
  ] as const

/** Schlüssel der Zeiträume im Abfrage-Cache: eines Mitarbeiters bzw. aller Mitarbeiter in einem Zeitraum. */
export const agencyEmployeePeriodsQueryPrefix = ['employee', 'agency-employees', 'periods'] as const
export const agencyEmployeePeriodsQueryKey = (employeeId: string) => [...agencyEmployeePeriodsQueryPrefix, 'employee', employeeId] as const
export const agencyEmployeePeriodsInRangeQueryKey = (from: string, to: string) =>
  [...agencyEmployeePeriodsQueryPrefix, 'range', from, to] as const

const base = '/employee/agency-employees'

function optionsPath(filter: AgencyEmployeeOptionsFilter): string {
  const query = new URLSearchParams()
  if (filter.departmentId) {
    query.set('departmentId', filter.departmentId)
  }
  if (filter.agencyId) {
    query.set('agencyId', filter.agencyId)
  }
  if (filter.availableOn) {
    query.set('availableOn', filter.availableOn)
  }
  if (filter.includeInactive) {
    query.set('includeInactive', 'true')
  }
  const text = query.toString()
  return `${base}/options${text === '' ? '' : `?${text}`}`
}

export const agencyEmployeeApi = {
  /** Alle Agenturmitarbeiter aller Bereiche, ohne Zeiträume; verlangt das Leserecht der Maske. */
  list: () => api<AgencyEmployeeListItem[]>(base),

  /** Ein Agenturmitarbeiter, ohne seine Zeiträume (`periods`); verlangt das Leserecht der Maske. */
  get: (id: string) => api<AgencyEmployee>(`${base}/${id}`),

  /**
   * Auswahlliste für andere Masken, z. B. `agencyEmployeeApi.options({ departmentId, availableOn })`.
   * Verlangt nur eine Anmeldung, kein Recht auf die Maske «Agenturmitarbeiter».
   */
  options: (filter: AgencyEmployeeOptionsFilter = {}) => api<AgencyEmployeeOption[]>(optionsPath(filter)),

  create: (input: AgencyEmployeeInput) => api<AgencyEmployee>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: AgencyEmployeeInput) =>
    api<AgencyEmployee>(`${base}/${id}`, { method: 'PUT', body: { version, data: input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  /** Die Zeiträume eines Mitarbeiters, der jüngste Beginn zuerst; verlangt das Leserecht der Maske. */
  periods: (employeeId: string) => api<AgencyEmployeePeriod[]>(`${base}/${employeeId}/periods`),

  /**
   * Zeiträume aller Agenturmitarbeiter, die den Zeitraum berühren (Tage als «yyyy-MM-dd»), für die
   * Einsatzplanung. Verlangt nur eine Anmeldung.
   */
  periodsInRange: (from: string, to: string) =>
    api<AgencyEmployeePeriod[]>(`${base}/periods?from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}`),

  /** Erfasst einen Zeitraum; die Antwort enthält alle Zeiträume des Mitarbeiters. */
  createPeriod: (employeeId: string, dateFrom: string, dateTo: string) =>
    api<AgencyEmployeePeriod[]>(`${base}/${employeeId}/periods`, { method: 'POST', body: { dateFrom, dateTo } }),

  /** Ändert einen Zeitraum; die Antwort enthält alle Zeiträume des Mitarbeiters. */
  updatePeriod: (employeeId: string, periodId: string, version: number, dateFrom: string, dateTo: string) =>
    api<AgencyEmployeePeriod[]>(`${base}/${employeeId}/periods/${periodId}`, { method: 'PUT', body: { version, dateFrom, dateTo } }),

  removePeriod: (employeeId: string, periodId: string, version: number) =>
    api<void>(`${base}/${employeeId}/periods/${periodId}?version=${version}`, { method: 'DELETE' }),
}
