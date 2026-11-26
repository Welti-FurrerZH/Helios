import { api } from '../../../lib/api'

/** Wert eines Typs, wie die Maske «Typen» ihn zeigt. */
export interface TypeValue {
  id: string
  /** Nummer des Werts im Typ (Feld «Wert»). Steht nach dem Anlegen fest. */
  number: number
  /** Beschreibung in Deutsch. */
  name: string
  abbreviation: string
  /** Beschreibung in weiteren Sprachen je Sprachcode (für Dokumente); nur zur Anzeige. */
  translations: Record<string, string>
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

/** Typ mit seinen Werten, sortiert nach Beschreibung. */
export interface TypeGroup {
  id: string
  /** Fester Schlüssel, über den andere Masken die Werte des Typs lesen. */
  key: number
  name: string
  /** Vorschlag für die Nummer eines neuen Werts. */
  nextNumber: number
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
  values: TypeValue[]
}

export interface TypeGroupInput {
  name: string
}

export interface NewTypeValueInput {
  /** Ohne Angabe vergibt die API die nächste freie Nummer. */
  number?: number
  name: string
  abbreviation: string
}

export interface TypeValueInput {
  name: string
  abbreviation: string
}

/** Eintrag einer Auswahlliste, wie andere Masken ihn aus einem Typ lesen. */
export interface TypeValueItem {
  id: string
  /** Diese Nummer speichert der Datensatz, der den Wert verwendet. */
  number: number
  name: string
  abbreviation: string
  /** Gelöschter Wert; erscheint nur, wenn `includeDeleted` verlangt ist. */
  isDeleted: boolean
}

export interface TypeLookupOptions {
  /** Sprachcode der Beschreibung, z. B. «en»; ohne Angabe Deutsch. */
  language?: string
  /** Reihenfolge: nach Beschreibung (Vorgabe) oder nach Nummer. */
  order?: 'Name' | 'Number'
  /** Auch gelöschte Werte liefern, um die Nummer in einem alten Datensatz zu beschriften. */
  includeDeleted?: boolean
}

/** Schlüssel der Typenliste im Abfrage-Cache. */
export const typeGroupsQueryKey = ['systemadmin', 'types', 'groups'] as const

/** Beginn der Schlüssel aller Auswahllisten im Abfrage-Cache; die Maske «Typen» erklärt sie nach jeder Änderung für veraltet. */
export const typeLookupQueryPrefix = ['systemadmin', 'types', 'lookup'] as const

/** Schlüssel einer Auswahlliste im Abfrage-Cache. */
export const typeLookupQueryKey = (groupKey: number, options: TypeLookupOptions = {}) =>
  [...typeLookupQueryPrefix, groupKey, options.language ?? '', options.order ?? 'Name', options.includeDeleted ?? false] as const

/** Name der Geschäftsregel, mit der die API eine bereits vergebene Nummer ablehnt. */
export const typeValueNumberTakenRule = 'systemadmin.type.value_number_taken'

const base = '/system/types'

function lookupPath(groupKey: number, options: TypeLookupOptions): string {
  const query = new URLSearchParams()
  if (options.language) {
    query.set('language', options.language)
  }
  if (options.order) {
    query.set('order', options.order)
  }
  if (options.includeDeleted) {
    query.set('includeDeleted', 'true')
  }
  const text = query.toString()
  return `${base}/lookup/${groupKey}${text === '' ? '' : `?${text}`}`
}

export const typesApi = {
  list: () => api<TypeGroup[]>(base),

  /**
   * Werte eines Typs für die Auswahlliste einer anderen Maske, z. B. `typesApi.lookup(1078)` für
   * «Artikelgruppentyp». Verlangt nur eine Anmeldung, kein Recht auf die Maske «Typen».
   */
  lookup: (groupKey: number, options: TypeLookupOptions = {}) => api<TypeValueItem[]>(lookupPath(groupKey, options)),

  create: (input: TypeGroupInput) => api<TypeGroup>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: TypeGroupInput) =>
    api<TypeGroup>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  addValue: (groupId: string, input: NewTypeValueInput) =>
    api<TypeGroup>(`${base}/${groupId}/values`, { method: 'POST', body: input }),

  updateValue: (groupId: string, valueId: string, version: number, input: TypeValueInput) =>
    api<TypeGroup>(`${base}/${groupId}/values/${valueId}`, { method: 'PUT', body: { version, ...input } }),

  removeValue: (groupId: string, valueId: string, version: number) =>
    api<TypeGroup>(`${base}/${groupId}/values/${valueId}?version=${version}`, { method: 'DELETE' }),
}
