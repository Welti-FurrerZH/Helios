import { api } from '../../../lib/api'

/** Artikelgruppe. */
export interface ItemGroup {
  id: string
  /** Nummer des Werts im Typ «Artikelgruppentyp» (Gruppenschlüssel 1078); 0 = kein Typ. */
  typeNumber: number
  /** Nummer (Feld «Nr.»); darf leer sein. */
  number: string
  /** Beschreibung; unter den Gruppen desselben Typs eindeutig. */
  name: string
  /** Reihenfolge in Listen (Feld «Sortierung»). */
  sortOrder: number
  isOrderable: boolean
  isAccessories: boolean
  /** Artikel der Gruppe werden als Lagermiete abgerechnet. */
  isWarehouseRent: boolean
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

export interface ItemGroupInput {
  typeNumber: number
  number: string
  name: string
  sortOrder: number
  isOrderable: boolean
  isAccessories: boolean
  isWarehouseRent: boolean
}

/** Eintrag der Auswahlliste, wie andere Masken (Artikel, Preise, Lager) ihn lesen. */
export type ItemGroupOption = Omit<ItemGroup, 'version'>

/** Gruppenschlüssel des Typs «Artikelgruppentyp» in der Maske «Typen» (`TypeGroupKeys.ItemGroupType`). */
export const itemGroupTypeKey = 1078

/** Längen wie in der API (`ItemGroup.NumberMaxLength`, `ItemGroup.NameMaxLength`). */
export const itemGroupLimits = { number: 50, name: 200 } as const

/** Schlüssel der Gruppenliste im Abfrage-Cache. */
export const itemGroupsQueryKey = ['item', 'groups'] as const

/** Schlüssel der Auswahlliste im Abfrage-Cache; beginnt mit `itemGroupsQueryKey`. */
export const itemGroupOptionsQueryKey = (typeNumber?: number) => [...itemGroupsQueryKey, 'options', typeNumber ?? null] as const

const base = '/item/groups'

export const itemGroupApi = {
  list: () => api<ItemGroup[]>(base),

  /**
   * Artikelgruppen für die Auswahlliste einer anderen Maske, sortiert nach Sortierung und
   * Beschreibung; mit `typeNumber` nur die Gruppen dieses Typs. Verlangt nur eine Anmeldung,
   * kein Recht auf die Maske «Artikelgruppe».
   */
  options: (typeNumber?: number) => api<ItemGroupOption[]>(typeNumber === undefined ? `${base}/options` : `${base}/options?typeNumber=${typeNumber}`),

  create: (input: ItemGroupInput) => api<ItemGroup>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: ItemGroupInput) =>
    api<ItemGroup>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
