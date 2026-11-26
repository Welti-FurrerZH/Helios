import { api } from '../../../lib/api'

/**
 * Alle Angaben eines Fahrzeugs, wie die API sie liest und schreibt (`VehicleData`). Masse sind
 * Zahlen mit zwei Nachkommastellen oder `null` (nicht erfasst), Daten stehen als «JJJJ-MM-TT».
 */
export interface VehicleData {
  vehicleNumber: number
  identityNumber: string
  description: string
  vehicleSetup: string
  isActive: boolean
  /** Id eines Bereichs der Systemverwaltung; `null` ohne. */
  departmentId: string | null
  /** Fahrzeugtyp: Id einer Funktion der Art «Fahrzeugtyp»; `null` ohne. */
  functionId: string | null
  /**
   * Stammfahrer (Feld «Fahrer»): Id eines Mitarbeiters; `null` ohne. Die Maske wählt ihn aus den
   * Mitarbeitern. Wer ihn ändert oder leert, hat entschieden: Die API vergisst dann den Fahrer aus
   * dem Altsystem, und eine erneute Datenübernahme trägt ihn nicht wieder ein.
   */
  driverEmployeeId: string | null
  /** Stellvertretender Fahrer (Feld «Stlv. Fahrer»): Id eines Mitarbeiters; `null` ohne. Wie `driverEmployeeId`. */
  deputyDriverEmployeeId: string | null
  /** Standard-Anhänger: Id eines anderen Fahrzeugs; `null` ohne. */
  defaultTrailerId: string | null
  insurance: string
  licensePlate: string
  mileage: number | null
  purchaseDate: string | null
  inspectionDate: string | null
  remarks: string
  /** Verlangte Führerschein-Kategorien: Nummern von Werten des Typs 1031. */
  licenseTypes: number[]

  seats: string
  horsePower: number | null
  emissionStandard: string
  suspension: string
  tareWeight: number | null
  payload: string
  totalWeight: number | null
  trailerLoad: string
  trainWeight: number | null
  externalLength: number | null
  externalWidth: number | null
  externalHeight: number | null
  internalLength: number | null
  internalWidth: number | null
  internalHeight: number | null
  volume: number | null
  hatchbackHeight: number | null
  liftingPlatform: string
  liftingPlateLength: number | null
  /** Anhängerkupplung: Nummer eines Werts des Typs 1132; `null` ohne. */
  trailerCouplingType: number | null
  airCoupling: string
  hasTrailerPowerOutlet: boolean
  specialEquipment: string
  compatibleTrailer: string
  chassisHeight: string
  hasMotorwaySticker: boolean
  palletCount: number | null
  containerCount: number | null
  tyreFrontWinter: string
  tyreFrontSummer: string
  tyreRearWinter: string
  tyreRearSummer: string
}

/** Fahrzeug, wie die Maske «Fahrzeug» es zeigt. */
export interface Vehicle {
  id: string
  data: VehicleData
  /** Nummer und Bezeichnung, wie Auswahllisten das Fahrzeug nennen. */
  displayName: string
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

/** Eintrag der Auswahlliste «Fahrzeug» für andere Masken. */
export interface VehicleOption {
  id: string
  vehicleNumber: number
  description: string
  displayName: string
  licensePlate: string
  functionId: string | null
  departmentId: string | null
  driverEmployeeId: string | null
  defaultTrailerId: string | null
  licenseTypes: number[]
  volume: number | null
  /** Nicht aktive Fahrzeuge erscheinen nur mit `includeInactive`. */
  isActive: boolean
}

export interface VehicleOptionsFilter {
  /** Auch nicht aktive Fahrzeuge liefern, um eine bestehende Zuordnung zu beschriften. */
  includeInactive?: boolean
  /** Nur Fahrzeuge dieses Bereichs. */
  departmentId?: string
  /** Nur Fahrzeuge dieses Fahrzeugtyps (Id einer Funktion). */
  functionId?: string
}

/** Ausfall eines Fahrzeugs an einem Tag. */
export interface VehicleLeave {
  id: string
  vehicleId: string
  /** Grund: Nummer eines Werts des Typs 1155. */
  leaveType: number
  /** Tag als «JJJJ-MM-TT». */
  date: string
  /** Beginn als «HH:mm:ss»; `null`, wenn der Ausfall den ganzen Tag gilt. */
  timeFrom: string | null
  timeTo: string | null
  version: number
}

export interface NewVehicleLeavesInput {
  leaveType: number
  dateFrom: string
  /** Letzter Tag des Zeitraums; `null` für einen einzelnen Tag. Je Tag entsteht eine Zeile. */
  dateTo: string | null
  timeFrom: string | null
  timeTo: string | null
}

export interface VehicleLeaveInput {
  leaveType: number
  date: string
  timeFrom: string | null
  timeTo: string | null
}

/** Typen der Typenverwaltung, aus denen die Maske wählt (wie `VehicleTypeGroups` in der API). */
export const vehicleTypeGroups = { driverLicense: 1031, trailerCoupling: 1132, leave: 1155 } as const

/** Grenzen wie in der API (`Vehicle.DescriptionMaxLength` usw.). */
export const vehicleLimits = {
  description: 500,
  identityNumber: 50,
  licensePlate: 40,
  insurance: 40,
  text: 255,
  remarks: 20000,
  measureMax: 99_999_999.99,
  countMax: 99_999,
  /** Grösste Anzahl Tage, für die ein Ausfall in einem Zug erfasst wird. */
  leaveRangeMaxDays: 92,
} as const

/** Namen der Geschäftsregeln, mit denen die API den Fahrzeugtyp ablehnt. */
export const vehicleFunctionRules = ['employee.vehicle.function_not_found', 'employee.vehicle.function_not_a_vehicle_type'] as const

/** Namen der Geschäftsregeln, mit denen die API den Standard-Anhänger ablehnt. */
export const vehicleTrailerRules = ['employee.vehicle.trailer_not_found', 'employee.vehicle.trailer_is_self'] as const

/** Schlüssel der Liste im Abfrage-Cache. */
export const vehiclesQueryKey = ['employee', 'vehicles'] as const

/** Beginn der Schlüssel aller Auswahllisten im Abfrage-Cache; die Maske «Fahrzeug» erklärt sie nach jeder Änderung für veraltet. */
export const vehicleOptionsQueryPrefix = ['employee', 'vehicles', 'options'] as const
export const vehicleOptionsQueryKey = (filter: VehicleOptionsFilter = {}) =>
  [...vehicleOptionsQueryPrefix, filter.includeInactive ?? false, filter.departmentId ?? '', filter.functionId ?? ''] as const

/** Beginn der Schlüssel aller Ausfall-Listen im Abfrage-Cache. */
export const vehicleLeavesQueryPrefix = ['employee', 'vehicles', 'leaves'] as const
export const vehicleLeavesQueryKey = (vehicleId: string, from: string, to: string) => [...vehicleLeavesQueryPrefix, vehicleId, from, to] as const

const base = '/employee/vehicles'

function optionsPath(filter: VehicleOptionsFilter): string {
  const query = new URLSearchParams()
  if (filter.includeInactive) {
    query.set('includeInactive', 'true')
  }
  if (filter.departmentId) {
    query.set('departmentId', filter.departmentId)
  }
  if (filter.functionId) {
    query.set('functionId', filter.functionId)
  }
  const text = query.toString()
  return `${base}/options${text === '' ? '' : `?${text}`}`
}

const range = (from: string, to: string): string => `from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}`

export const vehicleApi = {
  list: () => api<Vehicle[]>(base),

  /**
   * Auswahlliste für andere Masken, z. B. `vehicleApi.options({ departmentId })`. Verlangt nur eine
   * Anmeldung, kein Recht auf die Maske «Fahrzeug».
   */
  options: (filter: VehicleOptionsFilter = {}) => api<VehicleOption[]>(optionsPath(filter)),

  create: (data: VehicleData) => api<Vehicle>(base, { method: 'POST', body: data }),

  update: (id: string, version: number, data: VehicleData) => api<Vehicle>(`${base}/${id}`, { method: 'PUT', body: { version, data } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  /** Ausfälle eines Fahrzeugs im Zeitraum (beide Tage eingeschlossen, «JJJJ-MM-TT»). */
  leaves: (id: string, from: string, to: string) => api<VehicleLeave[]>(`${base}/${id}/leaves?${range(from, to)}`),

  /**
   * Ausfälle aller Fahrzeuge im Zeitraum, für Einsatzplanung und Dashboard. Verlangt nur eine
   * Anmeldung; der Zeitraum umfasst höchstens 400 Tage.
   */
  leavesInRange: (from: string, to: string) => api<VehicleLeave[]>(`${base}/leaves?${range(from, to)}`),

  /** Erfasst einen Ausfall für einen Tag oder einen Zeitraum; liefert die Ausfälle dieses Zeitraums. */
  createLeaves: (id: string, input: NewVehicleLeavesInput) => api<VehicleLeave[]>(`${base}/${id}/leaves`, { method: 'POST', body: input }),

  /** Ändert einen Ausfall; liefert die Ausfälle des Fahrzeugs am neuen Tag. */
  updateLeave: (id: string, leaveId: string, version: number, input: VehicleLeaveInput) =>
    api<VehicleLeave[]>(`${base}/${id}/leaves/${leaveId}`, { method: 'PUT', body: { version, ...input } }),

  removeLeave: (id: string, leaveId: string, version: number) =>
    api<void>(`${base}/${id}/leaves/${leaveId}?version=${version}`, { method: 'DELETE' }),
}
