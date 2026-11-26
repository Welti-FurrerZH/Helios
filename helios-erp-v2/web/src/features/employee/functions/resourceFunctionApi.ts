import { api } from '../../../lib/api'

/** Funktion einer Ressource (Mitarbeiter oder Fahrzeug), wie die Maske «Funktion» sie zeigt. */
export interface ResourceFunction {
  id: string
  name: string
  /** Beschreibung; darf leer sein. */
  description: string
  /** Art (Feld «Auswahl»): Nummer eines Werts des Typs 1051. */
  kind: number
  /** Spezifikation: Nummer eines Werts des Typs 1056; `null` ohne. */
  specification: number | null
  /** Reihenfolge innerhalb der Art. */
  sortOrder: number
  /** Nur aktive Funktionen werden für neue Zuordnungen angeboten. */
  isActive: boolean
  /** Ersatzfunktion für die Abrechnung; `null` ohne. */
  substituteFunctionId: string | null
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

export interface ResourceFunctionInput {
  name: string
  description: string
  kind: number
  specification: number | null
  sortOrder: number
  isActive: boolean
  substituteFunctionId: string | null
}

/** Eintrag der Auswahlliste «Funktion» für andere Masken. */
export interface ResourceFunctionOption {
  id: string
  name: string
  kind: number
  specification: number | null
  sortOrder: number
  /** Die Funktion gehört zu Fahrzeugen (Fahrzeugtyp), sonst zu Mitarbeitern. */
  isForVehicles: boolean
  /** Nicht aktive Funktionen erscheinen nur mit `includeInactive`. */
  isActive: boolean
  /** Funktion, als die diese Fähigkeit abgerechnet wird; `null` ohne. */
  substituteFunctionId: string | null
}

export interface ResourceFunctionOptionsFilter {
  /** Nur diese Art, siehe `resourceFunctionKinds`. */
  kind?: number
  /** Nur Funktionen für Mitarbeiter (Arten 1 bis 3) oder für Fahrzeuge (Art 4). */
  target?: 'Employee' | 'Vehicle'
  /** Auch nicht aktive Funktionen liefern, um eine bestehende Zuordnung zu beschriften. */
  includeInactive?: boolean
}

/** Feste Nummern der Art (Typ 1051), wie in der API (`ResourceFunctionKinds`). */
export const resourceFunctionKinds = { function: 1, skill: 2, assessment: 3, vehicleType: 4 } as const

/** Typen der Typenverwaltung, aus denen die Maske Art und Spezifikation wählt. */
export const resourceFunctionTypeGroups = { kind: 1051, specification: 1056 } as const

/** Grenzen wie in der API (`ResourceFunction.NameMaxLength` usw.). */
export const resourceFunctionLimits = { name: 100, description: 100, sortOrderMax: 99999 } as const

/** Namen der Geschäftsregeln, mit denen die API eine Ersatzfunktion ablehnt. */
export const resourceFunctionSubstituteRules = [
  'employee.function.substitute_not_found',
  'employee.function.substitute_not_a_function',
  'employee.function.substitute_is_self',
] as const

/** Schlüssel der Liste im Abfrage-Cache. */
export const resourceFunctionsQueryKey = ['employee', 'functions'] as const

/** Schlüssel einer Auswahlliste im Abfrage-Cache; die Maske «Funktion» erklärt alle nach jeder Änderung für veraltet. */
export const resourceFunctionOptionsQueryPrefix = ['employee', 'functions', 'options'] as const
export const resourceFunctionOptionsQueryKey = (filter: ResourceFunctionOptionsFilter = {}) =>
  [...resourceFunctionOptionsQueryPrefix, filter.kind ?? 0, filter.target ?? '', filter.includeInactive ?? false] as const

const base = '/employee/functions'

function optionsPath(filter: ResourceFunctionOptionsFilter): string {
  const query = new URLSearchParams()
  if (filter.kind !== undefined) {
    query.set('kind', String(filter.kind))
  }
  if (filter.target) {
    query.set('target', filter.target)
  }
  if (filter.includeInactive) {
    query.set('includeInactive', 'true')
  }
  const text = query.toString()
  return `${base}/options${text === '' ? '' : `?${text}`}`
}

export const resourceFunctionApi = {
  list: () => api<ResourceFunction[]>(base),

  /**
   * Auswahlliste für andere Masken, z. B. `resourceFunctionApi.options({ target: 'Employee' })`.
   * Verlangt nur eine Anmeldung, kein Recht auf die Maske «Funktion».
   */
  options: (filter: ResourceFunctionOptionsFilter = {}) => api<ResourceFunctionOption[]>(optionsPath(filter)),

  create: (input: ResourceFunctionInput) => api<ResourceFunction>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: ResourceFunctionInput) =>
    api<ResourceFunction>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
