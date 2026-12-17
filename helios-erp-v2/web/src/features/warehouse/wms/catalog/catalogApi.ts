import { api } from '../../../../lib/api'
import { wmsQueryRoot } from '../shared/wmsFormat'

// Gruppen, Kategorien und Hersteller der Kundenartikel je Lagerkunde (Teil 1, Routen
// `api/v1/warehouse/wms/clients/{clientId}/groups|categories|manufacturers`; Masken-Entwurf 2.4, 4.3).
// Anlegen und Ändern liefern die ganze Liste des Lagerkunden zurück. Hersteller haben keine Maske
// (F-WM-9, C-097): sie werden nur gelesen, für die Auswahl im Kundenartikel.

/** Text in den Sprachen des WMS (`WmsTexts`); Italienisch darf fehlen. */
export interface WmsTexts {
  de: string
  en: string
  fr: string
  it: string | null
}

export const emptyWmsTexts = (): WmsTexts => ({ de: '', en: '', fr: '', it: null })

/** Gruppe der Kundenartikel. */
export interface WmsItemGroup {
  id: string
  number: string
  name: WmsTexts
  /** Typ (Liste 1078; Kundenartikel-Gruppen tragen 1). */
  typeNumber: number
  isAccessories: boolean
  isOrderable: boolean
  sortOrder: number
}

/** Kategorie der Kundenartikel (Achse des Preismodells). */
export interface WmsItemCategory {
  id: string
  number: string
  name: WmsTexts
}

/** Hersteller des Lagerkunden (gepflegt vom Portal und vom Import). */
export interface WmsManufacturer {
  id: string
  company: string
  name: string
  street: string
  street2: string
  zip: string
  city: string
  countryId: string | null
  phone: string
  fax: string
  email: string
  web: string
}

/** Eingabe einer Gruppe oder Kategorie (`WmsNamedEntryInput`). */
export interface WmsNamedEntryInput {
  number: string
  sortOrder: number
  name: WmsTexts
  typeNumber?: number | null
  isAccessories?: boolean | null
  isOrderable?: boolean | null
}

/** Längen wie im Server (`WmsValues.GroupNumberMaxLength`, `GroupNameMaxLength`). */
export const catalogLimits = { number: 50, name: 200 } as const

/** Schlüssel des Typs «Artikelgruppentyp» in der Maske «Typen» (Liste 1078). */
export const itemGroupTypeKey = 1078

/** Typ der Kundenartikel-Gruppen (Gruppenart 1, `GL` 3.1). */
export const clientItemGroupType = 1

const base = (clientId: string) => `/warehouse/wms/clients/${clientId}`

export const wmsCatalogQueryKey = [...wmsQueryRoot, 'catalog'] as const
export const wmsGroupsQueryKey = (clientId: string) => [...wmsCatalogQueryKey, 'groups', clientId] as const
export const wmsCategoriesQueryKey = (clientId: string) => [...wmsCatalogQueryKey, 'categories', clientId] as const
export const wmsManufacturersQueryKey = (clientId: string) => [...wmsCatalogQueryKey, 'manufacturers', clientId] as const

export const catalogApi = {
  groups: (clientId: string) => api<WmsItemGroup[]>(`${base(clientId)}/groups`),
  createGroup: (clientId: string, input: WmsNamedEntryInput) => api<WmsItemGroup[]>(`${base(clientId)}/groups`, { method: 'POST', body: input }),
  updateGroup: (clientId: string, id: string, input: WmsNamedEntryInput) =>
    api<WmsItemGroup[]>(`${base(clientId)}/groups/${id}`, { method: 'PUT', body: input }),
  removeGroup: (clientId: string, id: string) => api<void>(`${base(clientId)}/groups/${id}`, { method: 'DELETE' }),

  categories: (clientId: string) => api<WmsItemCategory[]>(`${base(clientId)}/categories`),
  createCategory: (clientId: string, input: WmsNamedEntryInput) =>
    api<WmsItemCategory[]>(`${base(clientId)}/categories`, { method: 'POST', body: input }),
  updateCategory: (clientId: string, id: string, input: WmsNamedEntryInput) =>
    api<WmsItemCategory[]>(`${base(clientId)}/categories/${id}`, { method: 'PUT', body: input }),
  removeCategory: (clientId: string, id: string) => api<void>(`${base(clientId)}/categories/${id}`, { method: 'DELETE' }),

  /** Nur lesen (keine Maske für Hersteller, F-WM-9). */
  manufacturers: (clientId: string) => api<WmsManufacturer[]>(`${base(clientId)}/manufacturers`),
}

/** Anzeige eines Herstellers in der Auswahl: Firma, sonst Name; mit Ort. */
export function manufacturerLabel(manufacturer: WmsManufacturer): string {
  const head = manufacturer.company.trim() || manufacturer.name.trim() || '(ohne Namen)'
  return manufacturer.city.trim() === '' ? head : `${head}, ${manufacturer.city.trim()}`
}
