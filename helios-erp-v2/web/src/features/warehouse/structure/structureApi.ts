import { api } from '../../../lib/api'
import type { LocationKind } from './warehouseTypes'

// Schnittstelle der Lagerstruktur (Entwurf «Lager» 8.4 «L2», 6.5; Routen unter /api/v1/warehouse).
// Rechte und Sichtbereich (R-L05) prüft der Server; die Maske sperrt nur, was er ohnehin ablehnt.

/** Ort im Baum (nur Orte im Sichtbereich, in der Reihenfolge des Baums). */
export interface LocationNode {
  id: string
  parentId: string | null
  kind: LocationKind
  /** Bezeichnung nach R-L09: Fach mit « (OZL)»/« (ZFL)», Container und Liftvan mit Nummer. */
  label: string
  isCheckedIn: boolean
  /** Am Ort liegt Bestand oder eine Belegung. */
  hasContent: boolean
  version: number
}

export type ContentRowKind = 'location' | 'stock' | 'occupancy'

/** Zeile der Inhaltsliste (R-L11). */
export interface ContentRow {
  rowKind: ContentRowKind
  /** Ort, Bestand oder Belegung. */
  id: string
  /** Bei einem Ort er selbst, sonst der Ort des Bestands bzw. der Belegung. */
  locationId: string | null
  itemId: string | null
  name: string
  quantity: number | null
  /** Aufträge (Belegung; bei einem Ort die Aufträge seiner Güter). */
  orderNumbers: number[]
  customerName: string
  /** «LD Cre.-Datum» (nur Bestand), ISO-Zeitpunkt. */
  storedSince: string | null
}

export interface LocationShare {
  departmentId: string
  departmentName: string
}

/** Felder des Eigenschaften-Dialogs (wie `StorageLocationData` auf dem Server). */
export interface LocationData {
  name: string
  number: string
  volumeM3: number
  departmentId: string | null
  customerId: string | null
  street1: string
  street2: string
  postalCode: string
  city: string
  countryId: string | null
  phone: string
  fax: string
  isRepair: boolean
  isBonded: boolean
  isFreeZone: boolean
  isReserved: boolean
  lengthM: number
  breadthM: number
  heightM: number
}

/** Eigenschaften eines Orts mit Freigaben, Summen (R-L08) und Änderungsrechten (R-L05). */
export interface LocationDetail extends LocationData {
  id: string
  kind: LocationKind
  parentId: string | null
  isCheckedIn: boolean
  departmentName: string
  customerName: string
  isRented: boolean
  shares: LocationShare[]
  totals: { racks: number; bins: number; volumeM3: number } | null
  /** Pfad nach R-L10, ohne Zusätze. */
  path: string
  label: string
  canEdit: boolean
  canChangeDepartment: boolean
  canEditFlags: boolean
  canEditShares: boolean
  canDelete: boolean
  version: number
}

/** Zeile der Reiter «Container» und «Palettenplatz/Liftvan». */
export interface ContainerRow {
  id: string
  kind: LocationKind
  number: string
  name: string
  isCheckedIn: boolean
  isRented: boolean
  lengthM: number
  breadthM: number
  heightM: number
  /** Leer, wenn der Ort ausserhalb des Sichtbereichs liegt. */
  path: string
  /** Im Sichtbereich (R-L05): nur dann wählbar und zu öffnen. */
  isVisible: boolean
  canEdit: boolean
  version: number
}

/** Seite einer geblätterten Liste. */
export interface PageOf<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

/** Eintrag der Ortsauswahl (Quelle, Ziel). */
export interface LocationOption {
  id: string
  kind: LocationKind
  /** Pfad nach R-L10 mit «; (OZL)»/«; (ZFL)», bei Quellen mit « (Menge)». */
  path: string
  isBonded: boolean
  isFreeZone: boolean
  quantity: number | null
}

export interface LocationOptionSearch {
  kinds?: LocationKind[]
  search?: string
  stockOnly?: boolean
  itemId?: string
  page?: number
  pageSize?: number
}

/** Bestand eines Artikels (R-L51). */
export interface ItemStock {
  itemId: string
  total: number
  availableInDepartment: number
}

/** Welche Teile des Hosts angeschlossen sind. */
export interface WarehouseCapabilities {
  orders: boolean
  names: boolean
}

/** Seitengrösse der Container-/Liftvan-Listen. */
export const containerPageSize = 50

/** Gemeinsamer Anfang aller Schlüssel der Lagerstruktur im Abfrage-Cache (zum Verwerfen nach jeder Änderung). */
export const structureQueryKey = ['warehouse', 'structure'] as const

export const locationTreeQueryKey = [...structureQueryKey, 'tree'] as const

export const locationContentQueryKey = (id: string) => [...structureQueryKey, 'content', id] as const

export const locationDetailQueryKey = (id: string) => [...structureQueryKey, 'location', id] as const

export const containerListQueryKey = (kind: LocationKind, search: string, page: number) =>
  [...structureQueryKey, 'containers', kind, search, page] as const

export const locationOptionsQueryKey = (search: LocationOptionSearch) => [...structureQueryKey, 'options', search] as const

export const warehouseCapabilitiesQueryKey = ['warehouse', 'capabilities'] as const

/**
 * Bereiche für «Bereich» des Lagerhauses und «Bereiche zuordnen», auch gelöschte: Ein gelöschter Bereich,
 * der noch zugeordnet ist, erscheint so mit «(gelöscht)» statt als leere Auswahl. Zur Wahl stehen nur
 * die übrigen.
 */
export const departmentOptionsParams = { includeDeleted: true } as const

export const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', departmentOptionsParams] as const

/** Name eines Bereichs in der Auswahl; gelöschte mit Vermerk. */
export const departmentOptionLabel = (department: { name: string; isDeleted: boolean }) =>
  `${department.name}${department.isDeleted ? ' (gelöscht)' : ''}`

const base = '/warehouse/locations'

function optionQuery(search: LocationOptionSearch): string {
  const parameters = new URLSearchParams()
  for (const kind of search.kinds ?? []) {
    parameters.append('kinds', String(kind))
  }
  if (search.search) {
    parameters.set('search', search.search)
  }
  if (search.stockOnly) {
    parameters.set('stockOnly', 'true')
  }
  if (search.itemId) {
    parameters.set('itemId', search.itemId)
  }
  parameters.set('page', String(search.page ?? 1))
  parameters.set('pageSize', String(search.pageSize ?? 50))
  return parameters.toString()
}

export const structureApi = {
  /** Orte im Sichtbereich (Recht `warehouse.stock.view`). */
  tree: () => api<LocationNode[]>(`${base}/tree`),

  /** Inhaltsliste des Orts. */
  content: (id: string) => api<ContentRow[]>(`${base}/${id}/content`),

  /** Eigenschaften des Orts. */
  get: (id: string) => api<LocationDetail>(`${base}/${id}`),

  /** Legt einen Ort an; Antwort: der neu gelesene Ort. */
  create: (kind: LocationKind, parentId: string | null, data: LocationData) =>
    api<LocationDetail>(base, { method: 'POST', body: { kind, parentId, data } }),

  /** Ändert die Eigenschaften; Antwort: der neu gelesene Ort. */
  update: (id: string, version: number, data: LocationData) =>
    api<LocationDetail>(`${base}/${id}`, { method: 'PUT', body: { version, data } }),

  /** Benennt um (Container/Liftvan: Nummer). */
  rename: (id: string, version: number, name: string) =>
    api<LocationDetail>(`${base}/${id}/name`, { method: 'PUT', body: { version, name } }),

  /** Hängt um, checkt ein oder – mit `null` – aus. */
  move: (id: string, version: number, targetParentId: string | null) =>
    api<LocationDetail>(`${base}/${id}/move`, { method: 'POST', body: { version, targetParentId } }),

  /** Ersetzt die Freigaben (Administrator). */
  setShares: (id: string, version: number, departmentIds: string[]) =>
    api<LocationDetail>(`${base}/${id}/shares`, { method: 'PUT', body: { version, departmentIds } }),

  /** Löscht weich (R-L04). */
  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  /** Container (5) bzw. Liftvans (6), geblättert. */
  containers: (kind: LocationKind, search: string, page: number, pageSize = containerPageSize) =>
    api<PageOf<ContainerRow>>(
      `${base}/containers?kind=${kind}&page=${page}&pageSize=${pageSize}${search ? `&search=${encodeURIComponent(search)}` : ''}`,
    ),

  /** Ortsauswahl (Quelle, Ziel; Sichtbereich R-L05). */
  options: (search: LocationOptionSearch) => api<PageOf<LocationOption>>(`${base}/options?${optionQuery(search)}`),

  /** Bestand und Verfügbarkeit im Bereich je Artikel (höchstens 500). */
  itemStock: (itemIds: string[], departmentId: string | null = null) =>
    api<ItemStock[]>('/warehouse/stock/by-items', { method: 'POST', body: { itemIds, departmentId } }),

  /** Welche Teile des Hosts angeschlossen sind. */
  capabilities: () => api<WarehouseCapabilities>('/warehouse/capabilities'),
}

/** Leere Felder eines neuen Orts. */
export const emptyLocationData: LocationData = {
  name: '',
  number: '',
  volumeM3: 0,
  departmentId: null,
  customerId: null,
  street1: '',
  street2: '',
  postalCode: '',
  city: '',
  countryId: null,
  phone: '',
  fax: '',
  isRepair: false,
  isBonded: false,
  isFreeZone: false,
  isReserved: false,
  lengthM: 0,
  breadthM: 0,
  heightM: 0,
}

/** Grenzen wie auf dem Server (`WarehouseValues`). */
export const locationLimits = {
  name: 200,
  number: 50,
  street: 200,
  postalCode: 20,
  city: 100,
  phone: 100,
  maxMeasure: 99_999_999.99,
} as const
