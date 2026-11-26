import { api } from '../../../lib/api'

/** Artikelkategorie. */
export interface ItemCategory {
  id: string
  /** Nummer (Feld «Nr.»); darf leer sein. */
  number: string
  /** Bezeichnung; unter den Kategorien einer Firma eindeutig. */
  name: string
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

export interface ItemCategoryInput {
  number: string
  name: string
}

/** Längen wie in der API (`ItemCategory.NumberMaxLength`, `ItemCategory.NameMaxLength`). */
export const itemCategoryLimits = { number: 50, name: 200 } as const

const base = '/item/categories'

export const itemCategoryApi = {
  list: () => api<ItemCategory[]>(base),

  create: (input: ItemCategoryInput) => api<ItemCategory>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: ItemCategoryInput) =>
    api<ItemCategory>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
