import { api } from '../../../../lib/api'
import { wmsQueryRoot } from '../shared/wmsFormat'

// Lagerkunden des WMS (Teil 1, Routen `api/v1/warehouse/wms/clients`; Masken-Entwurf 3.3). Felder
// wie `WmsClientDto`, `WmsClientRowDto`, `WmsClientInput` des Servers.

export const wmsClientLanguages = ['de', 'fr', 'it', 'en'] as const
export type WmsClientLanguage = (typeof wmsClientLanguages)[number]

/** Texte des Lagerkunden je Sprache (WR-05). Kopf, AGB und Fuss sind formatierter Text. */
export interface WmsClientText {
  language: WmsClientLanguage
  /** «Lagerkundenname» (alt «Mandantenname», `strText4`). */
  displayName: string
  /** «Dokumentenkopf Adresse» (`strText1`). */
  documentHeader: string
  /** «Dokument AGB» (`strText2`). */
  terms: string
  /** «Dokument Fusszeile» (`strText3`). */
  documentFooter: string
}

/** Sparte des Lagerkunden (`tblCompanyDepartmentBranch`). */
export interface WmsClientBranch {
  id: string
  number: number
  abbreviation: string
  name: string
  notes: string
  legacyId: number | null
}

/** Zeile der Lagerkundenliste. */
export interface WmsClientRow {
  id: string
  version: number
  number: number
  abbreviation: string
  name: string
  customerId: string
  customerName: string
  departmentId: string
  branchId: string
  orderGroup: string
  email: string
  isActive: boolean
  isDeleted: boolean
}

/** Ein Lagerkunde mit Texten und Sparten. */
export interface WmsClient {
  id: string
  version: number
  number: number
  abbreviation: string
  name: string
  customerId: string
  customerName: string
  customerNumber: number | null
  departmentId: string
  branchId: string
  responsibleUserId: string | null
  consultantUserId: string | null
  salesUserId: string | null
  orderChecklistId: string | null
  email: string
  texts: WmsClientText[]
  /** «Standort (Ort)» (alt «Auftragsgruppe», `strText5`): wirkt auf die Auftragsliste der Scanner (WR-M04). */
  orderGroup: string
  defaultDistanceId: string | null
  notes: string
  isActive: boolean
  isDeleted: boolean
  legacyId: number | null
  /** Hinweis nach WR-02, wenn die Nummer nicht die Kundennummer ist; sonst `null`. */
  numberHint: string | null
  branches: WmsClientBranch[]
}

export interface WmsClientInput {
  number: number
  abbreviation: string
  name: string
  customerId: string
  departmentId: string
  branchId: string
  responsibleUserId: string | null
  consultantUserId: string | null
  salesUserId: string | null
  orderChecklistId: string | null
  email: string | null
  texts: WmsClientText[] | null
  orderGroup: string | null
  defaultDistanceId: string | null
  notes: string | null
  isActive: boolean
}

export interface WmsClientBranchInput {
  number: number
  abbreviation: string
  name: string
  notes: string
}

export interface PagedResult<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

/** Längen und Grenzen wie im Server (`WmsValues`, `WmsClientLimits`). */
export const wmsClientLimits = {
  name: 255,
  abbreviation: 50,
  email: 255,
  orderGroup: 100,
  text: 200_000,
  notes: 20_000,
  search: 200,
  pageSize: 200,
} as const

export interface WmsClientSearch {
  search?: string
  includeDeleted?: boolean
  page?: number
  pageSize?: number
}

const base = '/warehouse/wms/clients'

export const wmsClientsQueryKey = [...wmsQueryRoot, 'clients'] as const
export const wmsClientListQueryKey = (search: WmsClientSearch) => [...wmsClientsQueryKey, 'list', search] as const
export const wmsClientQueryKey = (id: string) => [...wmsClientsQueryKey, 'detail', id] as const

function searchQuery(search: WmsClientSearch): string {
  const query = new URLSearchParams()
  if (search.search !== undefined && search.search.trim() !== '') {
    query.set('search', search.search.trim())
  }
  if (search.includeDeleted === true) {
    query.set('includeDeleted', 'true')
  }
  query.set('page', String(search.page ?? 1))
  query.set('pageSize', String(search.pageSize ?? 50))
  return `?${query.toString()}`
}

export const wmsClientApi = {
  /** Lagerkunden im Sichtbereich, geblättert (höchstens 200 je Seite). Recht `warehouse.wms.clients.view`. */
  list: (search: WmsClientSearch = {}) => api<PagedResult<WmsClientRow>>(`${base}${searchQuery(search)}`),

  get: (id: string) => api<WmsClient>(`${base}/${id}`),

  create: (input: WmsClientInput) => api<WmsClient>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: WmsClientInput) => api<WmsClient>(`${base}/${id}`, { method: 'PUT', body: { version, data: input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  addBranch: (clientId: string, input: WmsClientBranchInput) => api<WmsClient>(`${base}/${clientId}/branches`, { method: 'POST', body: input }),

  updateBranch: (clientId: string, branchId: string, input: WmsClientBranchInput) =>
    api<WmsClient>(`${base}/${clientId}/branches/${branchId}`, { method: 'PUT', body: input }),

  removeBranch: (clientId: string, branchId: string) => api<void>(`${base}/${clientId}/branches/${branchId}`, { method: 'DELETE' }),
}

/** Text des Lagerkunden in einer Sprache; leer, wenn keiner gepflegt ist. */
export function clientText(texts: readonly WmsClientText[], language: WmsClientLanguage): WmsClientText {
  return texts.find((text) => text.language === language) ?? { language, displayName: '', documentHeader: '', terms: '', documentFooter: '' }
}
