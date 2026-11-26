import { api } from '../../../lib/api'

/** Agenturfahrzeug (Fahrzeug, das eine Agentur zeitweise stellt), wie die Maske «Agenturfahrzeug» es zeigt. */
export interface AgencyVehicle {
  id: string
  /** Nummer des Fahrzeugs; die API vergibt sie beim Anlegen. */
  number: number
  /** Bezeichnung (Feld «Name»). */
  name: string
  /** Id der Agentur (Maske «Agentur Kontakt»); `null` ohne. */
  agencyId: string | null
  /** Freier Agenturname aus dem Altsystem; leer ohne. */
  agencyName: string
  /** Fahrzeugtyp: Id einer Funktion der Art «Fahrzeugtyp»; `null` ohne. */
  functionId: string | null
  /** Verlangter Führerschein: Nummer eines Werts des Typs 1031; `null` ohne. */
  licenseType: number | null
  /** Nur aktive Agenturfahrzeuge bietet die Einsatzplanung an. */
  isActive: boolean
  /** Kennzeichen «Agentur intern». */
  isInternal: boolean
  /** Id des Bereichs (Maske «Bereich»); `null` nur bei Altdaten ohne Bereich. */
  departmentId: string | null
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

export interface AgencyVehicleInput {
  name: string
  agencyId: string | null
  agencyName: string
  functionId: string | null
  licenseType: number | null
  isActive: boolean
  isInternal: boolean
  departmentId: string | null
}

/** Eintrag der Auswahlliste «Agenturfahrzeug» für andere Masken (Einsatzplanung, Auftrag, Agentur Bestellung). */
export interface AgencyVehicleOption {
  id: string
  number: number
  name: string
  /** Nummer und Name, wie die Ressourcenliste sie zeigt. */
  displayName: string
  agencyId: string | null
  /** Name der Agentur; ohne Agentur der freie Agenturname des Altsystems. */
  agencyName: string
  functionId: string | null
  licenseType: number | null
  isInternal: boolean
  /** Nicht aktive Fahrzeuge erscheinen nur mit `includeInactive`. */
  isActive: boolean
  departmentId: string | null
  legacyId: number | null
}

/** Zeitraum, in dem ein Agenturfahrzeug zur Verfügung steht; beide Tage eingeschlossen. */
export interface AgencyVehiclePeriod {
  id: string
  agencyVehicleId: string
  /** Erster Tag als «JJJJ-MM-TT». */
  dateFrom: string
  /** Letzter Tag als «JJJJ-MM-TT». */
  dateTo: string
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

export interface AgencyVehicleOptionsFilter {
  /** Nur Fahrzeuge dieses Bereichs. */
  departmentId?: string
  /** Nur Fahrzeuge dieser Agentur. */
  agencyId?: string
  /** Nur Fahrzeuge dieses Fahrzeugtyps. */
  functionId?: string
  /** Auch nicht aktive Fahrzeuge liefern, um einen bestehenden Einsatz zu beschriften. */
  includeInactive?: boolean
  /** Nur Fahrzeuge, für die ein Zeitraum diesen Tag («JJJJ-MM-TT») deckt. */
  availableOn?: string
}

/** Typ der Typenverwaltung, aus dem die Maske den Führerschein wählt. */
export const agencyVehicleTypeGroups = { driverLicense: 1031 } as const

/** Grenzen wie in der API (`AgencyVehicle.NameMaxLength` usw.). */
export const agencyVehicleLimits = { name: 200, agencyName: 200 } as const

/** Namen der Geschäftsregeln, mit denen die API eine Funktion oder eine Agentur ablehnt. */
export const agencyVehicleFunctionRules = [
  'employee.agency_vehicle.function_not_found',
  'employee.agency_vehicle.function_not_a_vehicle_type',
] as const
export const agencyVehicleAgencyRules = [
  'employee.agency_vehicle.agency_not_found',
  'employee.agency_vehicle.agency_other_department',
] as const

/** Schlüssel der Liste im Abfrage-Cache (alle Bereiche). */
export const agencyVehiclesQueryKey = ['employee', 'agency-vehicles'] as const

/** Schlüssel einer Auswahlliste im Abfrage-Cache; die Maske «Agenturfahrzeug» erklärt alle nach jeder Änderung für veraltet. */
export const agencyVehicleOptionsQueryPrefix = ['employee', 'agency-vehicles', 'options'] as const
export const agencyVehicleOptionsQueryKey = (filter: AgencyVehicleOptionsFilter = {}) =>
  [
    ...agencyVehicleOptionsQueryPrefix,
    filter.departmentId ?? '',
    filter.agencyId ?? '',
    filter.functionId ?? '',
    filter.includeInactive ?? false,
    filter.availableOn ?? '',
  ] as const

/** Schlüssel der Zeiträume im Abfrage-Cache: eines Fahrzeugs bzw. aller Fahrzeuge in einem Zeitraum. */
export const agencyVehiclePeriodsQueryPrefix = ['employee', 'agency-vehicles', 'periods'] as const
export const agencyVehiclePeriodsQueryKey = (vehicleId: string) => [...agencyVehiclePeriodsQueryPrefix, 'vehicle', vehicleId] as const
export const agencyVehiclePeriodsInRangeQueryKey = (from: string, to: string) =>
  [...agencyVehiclePeriodsQueryPrefix, 'range', from, to] as const

const base = '/employee/agency-vehicles'

function optionsPath(filter: AgencyVehicleOptionsFilter): string {
  const query = new URLSearchParams()
  if (filter.departmentId) {
    query.set('departmentId', filter.departmentId)
  }
  if (filter.agencyId) {
    query.set('agencyId', filter.agencyId)
  }
  if (filter.functionId) {
    query.set('functionId', filter.functionId)
  }
  if (filter.includeInactive) {
    query.set('includeInactive', 'true')
  }
  if (filter.availableOn) {
    query.set('availableOn', filter.availableOn)
  }
  const text = query.toString()
  return `${base}/options${text === '' ? '' : `?${text}`}`
}

export const agencyVehicleApi = {
  /** Alle Agenturfahrzeuge aller Bereiche; verlangt das Leserecht der Maske. */
  list: () => api<AgencyVehicle[]>(base),

  /**
   * Auswahlliste für andere Masken, z. B. `agencyVehicleApi.options({ departmentId, availableOn: '2026-11-12' })`
   * für die an einem Tag verfügbaren Fahrzeuge. Verlangt nur eine Anmeldung, kein Recht auf die
   * Maske «Agenturfahrzeug».
   */
  options: (filter: AgencyVehicleOptionsFilter = {}) => api<AgencyVehicleOption[]>(optionsPath(filter)),

  create: (input: AgencyVehicleInput) => api<AgencyVehicle>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: AgencyVehicleInput) =>
    api<AgencyVehicle>(`${base}/${id}`, { method: 'PUT', body: { version, data: input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  /** Die Zeiträume eines Fahrzeugs, der jüngste Beginn zuerst; verlangt das Leserecht der Maske. */
  periods: (vehicleId: string) => api<AgencyVehiclePeriod[]>(`${base}/${vehicleId}/periods`),

  /**
   * Zeiträume aller Agenturfahrzeuge, die den Zeitraum berühren (Tage als «JJJJ-MM-TT»), für die
   * Einsatzplanung. Verlangt nur eine Anmeldung.
   */
  periodsInRange: (from: string, to: string) =>
    api<AgencyVehiclePeriod[]>(`${base}/periods?from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}`),

  /** Erfasst einen Zeitraum; die Antwort enthält alle Zeiträume des Fahrzeugs. */
  createPeriod: (vehicleId: string, dateFrom: string, dateTo: string) =>
    api<AgencyVehiclePeriod[]>(`${base}/${vehicleId}/periods`, { method: 'POST', body: { dateFrom, dateTo } }),

  /** Ändert einen Zeitraum; die Antwort enthält alle Zeiträume des Fahrzeugs. */
  updatePeriod: (vehicleId: string, periodId: string, version: number, dateFrom: string, dateTo: string) =>
    api<AgencyVehiclePeriod[]>(`${base}/${vehicleId}/periods/${periodId}`, { method: 'PUT', body: { version, dateFrom, dateTo } }),

  removePeriod: (vehicleId: string, periodId: string, version: number) =>
    api<void>(`${base}/${vehicleId}/periods/${periodId}?version=${version}`, { method: 'DELETE' }),
}
