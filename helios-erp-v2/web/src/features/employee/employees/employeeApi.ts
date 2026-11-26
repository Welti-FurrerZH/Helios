import { api } from '../../../lib/api'

/** Qualifikation eines Mitarbeiters: eine Funktion, Fähigkeit oder Beurteilung mit Punkten von 0 bis 10. */
export interface EmployeeQualification {
  /** Id einer Funktion für Mitarbeiter (Maske «Funktion»). */
  functionId: string
  points: number
}

/**
 * Heikle Angaben eines Mitarbeiters (`StaffSensitiveData`). Die API liefert sie nur an
 * Administratoren und übernimmt sie nur von ihnen.
 */
export interface EmployeeSensitive {
  /** Ein Führungszeugnis liegt vor. */
  hasGoodConductCertificate: boolean
  /** Lohnart: 1 = Monatslohn, 2 = Stundenlohn; `null` ohne. */
  salaryType: number | null
  /** Feriensaldo in Tagen; `null` ohne. */
  holidayBalance: number | null
}

/**
 * Alle Angaben eines Mitarbeiters, wie die API sie liest und schreibt (`StaffMemberData`). Daten
 * stehen als «JJJJ-MM-TT» oder `null`.
 */
export interface EmployeeData {
  /** Id eines Bereichs der Systemverwaltung; `null` ohne. */
  departmentId: string | null
  /** Art des Mitarbeiters: Nummer eines Werts des Typs 1012; `null` ohne. */
  employeeType: number | null
  /** Nur ein Administrator ändert dieses Kennzeichen; sonst gilt beim Anlegen der Vorgabewert. */
  isActive: boolean
  /**
   * Personalnummer (Feld «AbacusID»). Abacus vergibt sie; 0 heisst «noch keine». Nur beim Typ 3
   * vergibt die API beim Anlegen mit 0 die nächste freie. Ändern kann sie nur ein Administrator.
   */
  personnelNumber: number
  batchId: string
  /** Id einer Anrede (Modul Adressen); `null` ohne. */
  salutationId: string | null
  title: string
  lastName: string
  firstName: string
  shortName: string
  /** «de», «fr», «it», «en» oder leer. */
  language: string
  addressSupplement: string
  street1: string
  street2: string
  street3: string
  street4: string
  zipCode: string
  city: string
  /** Id eines Landes (Modul Adressen); `null` ohne. */
  countryId: string | null
  phonePrivate: string
  phoneBusiness: string
  fax: string
  mobile: string
  email: string
  designation: string
  dateOfBirth: string | null
  dateOfJoining: string | null
  dateOfLeaving: string | null
  remarks: string
  /**
   * Heikle Angaben. Beim Lesen `null`, wenn der Benutzer kein Administrator ist; beim Schreiben
   * heisst `null` «unverändert lassen».
   */
  sensitive: EmployeeSensitive | null
  /** Führerschein-Kategorien: Nummern von Werten des Typs 1031. */
  licenseTypes: number[]
  /** Bewilligungen: Nummern von Werten des Typs 1047. */
  allowanceTypes: number[]
  qualifications: EmployeeQualification[]
}

/** Mitarbeiter, wie die Maske «Mitarbeiter» ihn zeigt. */
export interface Employee {
  id: string
  data: EmployeeData
  /** Name und Vorname, wie Auswahllisten den Mitarbeiter nennen. */
  displayName: string
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

/** Eintrag der Auswahlliste «Mitarbeiter» für andere Masken. Ohne Anschrift, Telefon und Geburtsdatum. */
export interface EmployeeOption {
  id: string
  displayName: string
  lastName: string
  firstName: string
  personnelNumber: number
  departmentId: string | null
  employeeType: number | null
  licenseTypes: number[]
  allowanceTypes: number[]
  /** Funktionen, Fähigkeiten und Beurteilungen des Mitarbeiters (Ids von Funktionen). */
  functionIds: string[]
  /** Nicht aktive Mitarbeiter erscheinen nur mit `includeInactive`. */
  isActive: boolean
}

export interface EmployeeOptionsFilter {
  /** Auch nicht aktive Mitarbeiter liefern, um eine bestehende Zuordnung zu beschriften. */
  includeInactive?: boolean
  /** Nur Mitarbeiter dieses Bereichs. */
  departmentId?: string
  /** Nur Mitarbeiter mit dieser Funktion, Fähigkeit oder Beurteilung (Id einer Funktion). */
  functionId?: string
  /** Nur Mitarbeiter dieser Art (Nummer des Typs 1012). */
  employeeType?: number
}

/** Absenz eines Mitarbeiters an einem Tag. */
export interface EmployeeLeave {
  id: string
  staffMemberId: string
  /** Tag als «JJJJ-MM-TT». */
  date: string
  /** Beginn als «HH:mm:ss»; `null`, wenn die Absenz den ganzen Tag gilt. */
  timeFrom: string | null
  timeTo: string | null
  version: number
  /**
   * Grund der Absenz (Nummer des Typs 1024). Heikle Angabe: Die API liefert ihn nur an
   * Administratoren; für alle anderen und ohne Grund ist er `null`.
   */
  leaveReason: number | null
}

export interface NewEmployeeLeavesInput {
  dateFrom: string
  /** Letzter Tag des Zeitraums; `null` für einen einzelnen Tag. Je Tag entsteht eine Zeile. */
  dateTo: string | null
  timeFrom: string | null
  timeTo: string | null
  /** Grund der Absenz; die API übernimmt ihn nur von einem Administrator. */
  leaveReason?: number | null
}

export interface EmployeeLeaveInput {
  date: string
  timeFrom: string | null
  timeTo: string | null
  /** Grund der Absenz: ohne Angabe unverändert, 0 entfernt ihn; die API übernimmt ihn nur von einem Administrator. */
  leaveReason?: number | null
}

/** Typen der Typenverwaltung, aus denen die Maske wählt (wie `StaffTypeGroups` in der API). */
export const employeeTypeGroups = { employeeType: 1012, driverLicense: 1031, allowance: 1047, leaveReason: 1024 } as const

/** Kennzeichen «Administrator» des angemeldeten Benutzers (wie `StaffMemberPermissions.Administrator`). */
export const employeeAdministratorPermission = 'system.administrator'

/**
 * Typ des Mitarbeiters, dessen Personalien in der Maske gepflegt werden; bei allen anderen führt sie
 * Abacus (wie `StaffPersonRules.LocallyManagedEmployeeType`).
 */
export const employeeLocallyManagedType = 3

/** Lohnarten (wie `StaffSalaryTypes`). */
export const employeeSalaryTypes = [
  { value: 1, label: 'Monatslohn' },
  { value: 2, label: 'Stundenlohn' },
] as const

/** Sprachen, in denen ein Mitarbeiter angeschrieben wird (wie `StaffMember.Languages`). */
export const employeeLanguages = [
  { code: 'de', label: 'Deutsch' },
  { code: 'fr', label: 'Französisch' },
  { code: 'it', label: 'Italienisch' },
  { code: 'en', label: 'Englisch' },
] as const

/** Grenzen wie in der API (`StaffMember.TextMaxLength` usw.). */
export const employeeLimits = {
  text: 255,
  zipCode: 20,
  phone: 50,
  designation: 500,
  remarks: 20000,
  pointsMax: 10,
  /** Grösste Anzahl Tage, für die eine Absenz in einem Zug erfasst wird. */
  leaveRangeMaxDays: 92,
} as const

/** Namen der Geschäftsregeln, mit denen die API eine Qualifikation ablehnt. */
export const employeeQualificationRules = [
  'employee.staff_member.function_not_found',
  'employee.staff_member.function_not_for_employees',
  'employee.staff_member.qualification_duplicate',
  'employee.staff_member.qualification_function_missing',
  'employee.staff_member.qualification_points_out_of_range',
] as const

/** Schlüssel der Liste im Abfrage-Cache. */
export const employeesQueryKey = ['employee', 'employees'] as const

/** Beginn der Schlüssel aller Auswahllisten im Abfrage-Cache; die Maske «Mitarbeiter» erklärt sie nach jeder Änderung für veraltet. */
export const employeeOptionsQueryPrefix = ['employee', 'employees', 'options'] as const
export const employeeOptionsQueryKey = (filter: EmployeeOptionsFilter = {}) =>
  [
    ...employeeOptionsQueryPrefix,
    filter.includeInactive ?? false,
    filter.departmentId ?? '',
    filter.functionId ?? '',
    filter.employeeType ?? 0,
  ] as const

/** Beginn der Schlüssel aller Absenz-Listen im Abfrage-Cache. */
export const employeeLeavesQueryPrefix = ['employee', 'employees', 'leaves'] as const
export const employeeLeavesQueryKey = (employeeId: string, from: string, to: string) =>
  [...employeeLeavesQueryPrefix, employeeId, from, to] as const

const base = '/employee/employees'

function optionsPath(filter: EmployeeOptionsFilter): string {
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
  if (filter.employeeType !== undefined) {
    query.set('employeeType', String(filter.employeeType))
  }
  const text = query.toString()
  return `${base}/options${text === '' ? '' : `?${text}`}`
}

const range = (from: string, to: string): string => `from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}`

export const employeeApi = {
  list: () => api<Employee[]>(base),

  /**
   * Auswahlliste für andere Masken, z. B. `employeeApi.options({ includeInactive: true })`. Verlangt
   * nur eine Anmeldung, kein Recht auf die Maske «Mitarbeiter».
   */
  options: (filter: EmployeeOptionsFilter = {}) => api<EmployeeOption[]>(optionsPath(filter)),

  create: (data: EmployeeData) => api<Employee>(base, { method: 'POST', body: data }),

  update: (id: string, version: number, data: EmployeeData) => api<Employee>(`${base}/${id}`, { method: 'PUT', body: { version, data } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  /** Absenzen eines Mitarbeiters im Zeitraum (beide Tage eingeschlossen, «JJJJ-MM-TT»). */
  leaves: (id: string, from: string, to: string) => api<EmployeeLeave[]>(`${base}/${id}/leaves?${range(from, to)}`),

  /**
   * Absenzen aller Mitarbeiter im Zeitraum, für Einsatzplanung und Dashboard. Verlangt nur eine
   * Anmeldung; der Zeitraum umfasst höchstens 400 Tage. Der Grund (`leaveReason`) ist nur für
   * Administratoren gefüllt.
   */
  leavesInRange: (from: string, to: string) => api<EmployeeLeave[]>(`${base}/leaves?${range(from, to)}`),

  /** Erfasst eine Absenz für einen Tag oder einen Zeitraum; liefert die Absenzen dieses Zeitraums. */
  createLeaves: (id: string, input: NewEmployeeLeavesInput) => api<EmployeeLeave[]>(`${base}/${id}/leaves`, { method: 'POST', body: input }),

  /** Ändert eine Absenz; liefert die Absenzen des Mitarbeiters am neuen Tag. */
  updateLeave: (id: string, leaveId: string, version: number, input: EmployeeLeaveInput) =>
    api<EmployeeLeave[]>(`${base}/${id}/leaves/${leaveId}`, { method: 'PUT', body: { version, ...input } }),

  removeLeave: (id: string, leaveId: string, version: number) =>
    api<void>(`${base}/${id}/leaves/${leaveId}?version=${version}`, { method: 'DELETE' }),
}
