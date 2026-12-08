import { api, ApiError } from '../../../lib/api'
import { type UserOption, userOptionName } from '../../systemadmin/users/usersApi'

// Schnittstelle der Maske «Dossier» (Original: Context «Project») zu den Routen unter
// `api/v1/project/dossiers` (docs/geschaeft/dossier-entwurf.md 8.3, Pakete 1 und 4).
// Schreibende Aufrufe senden die Versionsmarke als `version` im Inhalt, wie die übrigen Masken.

// ---------------------------------------------------------------------------------------------
// Zustand
// ---------------------------------------------------------------------------------------------

/** Berechneter Zustand eines Dossiers (Entwurf 3.5); die API liefert die Nummer der Aufzählung `DossierState`. */
export const dossierStates = { open: 10, closingScheduled: 40, closed: 50, inactive: 90 } as const
export type DossierState = (typeof dossierStates)[keyof typeof dossierStates]

const stateNames: Partial<Record<string, DossierState>> = {
  open: dossierStates.open,
  closingscheduled: dossierStates.closingScheduled,
  closed: dossierStates.closed,
  inactive: dossierStates.inactive,
}

const knownStates: readonly number[] = Object.values(dossierStates)

/** Zustand aus der Antwort der API, als Zahl oder – falls der Server Namen sendet – als Name. */
export function stateOf(value: unknown): DossierState {
  if (typeof value === 'number' && knownStates.includes(value)) {
    return value as DossierState
  }
  if (typeof value === 'string') {
    return stateNames[value.toLowerCase()] ?? dossierStates.open
  }
  return dossierStates.open
}

// ---------------------------------------------------------------------------------------------
// Datensätze
// ---------------------------------------------------------------------------------------------

/** Dossier, wie die Maske es zeigt (`DossierDto`). Daten als ISO-Datum (JJJJ-MM-TT). */
export interface Dossier {
  id: string
  /** «Dossier-Nr.»: vom Server beim Aktivieren vergeben; `null` bei Altdaten ohne Nummer. */
  number: number | null
  /** Nummer mit Punkten (`226.11.04.003`) für Listen und Druck. */
  numberFormatted: string
  state: DossierState
  isActive: boolean
  /** Inaktiv oder Abschlussdatum vor heute: Auftrags- und Rechnungsleiste gesperrt (R-24). */
  isLocked: boolean
  departmentId: string
  branchId: string | null
  customerId: string | null
  /** Kopie des Kundennamens für Liste und Suche. */
  customerName: string
  customerNumber: number | null
  name1: string
  name2: string
  name3: string
  /** «Erstellungsdatum». */
  createdOn: string
  /** «Bestelldatum». */
  orderDate: string | null
  /** «Abschlussdatum». */
  closingDate: string | null
  /** «Sachbearbeiter». */
  responsibleUserId: string | null
  /** «Berater/Vermittler». */
  consultantUserId: string | null
  /** «Verkäufer». */
  salesUserId: string | null
  quotationId: string | null
  quotationNumber: string
  /** Dossier-Checkliste; `null` = keine. */
  checklistId: string | null
  isWarehouseDossier: boolean
  legacyId: number | null
  /** Versionsmarke: muss bei jedem Befehl zum Dossier mitgegeben werden. */
  version: number
}

/** Zeile der Trefferliste (`DossierListItemDto`). */
export interface DossierListItem {
  id: string
  number: number | null
  name1: string
  name2: string
  customerName: string
  customerNumber: number | null
  responsibleUserId: string | null
  departmentId: string
  branchId: string | null
  orderDate: string | null
  closingDate: string | null
  state: DossierState
  isActive: boolean
}

/** Eine Seite einer Suche (`PagedResult`). */
export interface DossierPageOf<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

/** Auswahlzeile für andere Masken und das Zieldossier (`DossierOptionDto`). */
export interface DossierOption {
  id: string
  number: number | null
  name1: string
  customerName: string
  departmentId: string
  branchId: string | null
  state: DossierState
  closingDate: string | null
  isActive: boolean
  isDeleted: boolean
  legacyId: number | null
}

/** Angaben zu Auftrag und Rechnung in der Suche (`DossierRelatedCriteria`); nur mit `capabilities.relatedSearch`. */
export interface DossierRelatedCriteria {
  orderNumberFrom?: number
  orderNumberTo?: number
  invoiceNumberFrom?: number
  invoiceNumberTo?: number
  orderTitle?: string
  taskDateFrom?: string
  taskDateTo?: string
  customerReference?: string
  volumeM3?: number
  carrierType?: number
  etsCity?: string
  etaCity?: string
  loadingCity?: string
  unloadingCity?: string
}

/** Kriterien der Suche (`SearchDossiers`); leere Angaben schränken nicht ein. Sortierung: Nummer absteigend. */
export interface DossierSearchParams {
  departmentId?: string
  branchId?: string
  numberFrom?: number
  numberTo?: number
  /** Bezeichnung als Teiltext, ohne Rücksicht auf Gross- und Kleinschreibung. */
  name?: string
  /** Freie Suche der Suchzeile: Dossier-Nr. (mit oder ohne Punkte, auch der Anfang), Bezeichnung, Kunde. */
  search?: string
  customerIds?: readonly string[]
  responsibleUserId?: string
  consultantUserId?: string
  /** «Aktiv» (Vorgabe ja). */
  isActive: boolean
  /** «nur offene Dossiers anzeigen» (Vorgabe ja): Abschlussdatum leer oder nicht vor heute. */
  onlyOpen: boolean
  related?: DossierRelatedCriteria
  page: number
  pageSize: number
}

/** Angaben beim Aktivieren (`CreateDossier`). */
export interface DossierCreateInput {
  departmentId: string
  branchId: string
  customerId: string
  name1: string
  name2: string | null
  name3: string | null
  orderDate: string
  responsibleUserId: string
  consultantUserId: string
  salesUserId: string
  quotationId: string | null
}

export interface DossierResponsibilityInput {
  responsibleUserId: string
  consultantUserId: string
  salesUserId: string
}

/** Was die angeschlossenen Module schon können (`GetDossierCapabilities`); was fehlt, blendet die Maske aus. */
export interface DossierCapabilities {
  quotations: boolean
  orders: boolean
  relatedSearch: boolean
  invoices: boolean
  rentAccount: boolean
  documents: boolean
}

/** Stand der Abschlussprüfung (`DossierClosingDto`). */
export interface DossierClosing {
  closingDate: string | null
  /** Frühestes zulässiges Abschlussdatum; `null` ohne Einschränkung. */
  earliestClosingDate: string | null
  /** «Offenes Mietartikelkonto»: kein Abschluss möglich (R-27). */
  hasOpenRentItems: boolean
  /** Auftrag, Rechnung und Mietkonto haben geantwortet; sonst nur für Dossiers ohne Aufträge. */
  factsComplete: boolean
  /** Darf ein erstes Abschlussdatum setzen. */
  canSet: boolean
  /** Darf ein bestehendes Abschlussdatum ändern oder entfernen. */
  canChange: boolean
  version: number
}

/** Längen wie in der API (`Dossier.NameMaxLength`). */
export const dossierLimits = { name: 40 } as const

/** Seitengrösse der Trefferliste. */
export const dossierPageSize = 50

/** Rechte der Maske (`DossierPermissions`, Entwurf 8.3); die API prüft sie ebenfalls. */
export const dossierPermissions = {
  view: 'project.dossiers.view',
  edit: 'project.dossiers.edit',
  delete: 'project.dossiers.delete',
  close: 'project.dossiers.close',
  changeClosing: 'project.dossiers.changeclosing',
  administrator: 'system.administrator',
} as const

// ---------------------------------------------------------------------------------------------
// Schlüssel im Abfrage-Cache
// ---------------------------------------------------------------------------------------------

/** Gemeinsamer Anfang aller Abfragen zu Dossiers (zum Verwerfen). */
export const dossiersQueryKey = ['project', 'dossiers'] as const
export const dossierListQueryKey = [...dossiersQueryKey, 'list'] as const
export const dossierDetailQueryKey = (id: string) => [...dossiersQueryKey, 'detail', id] as const
export const dossierCapabilitiesQueryKey = [...dossiersQueryKey, 'capabilities'] as const
export const dossierClosingQueryKey = (id: string) => [...dossiersQueryKey, 'closing', id] as const

// ---------------------------------------------------------------------------------------------
// Aufrufe
// ---------------------------------------------------------------------------------------------

const base = '/project/dossiers'

/** Ohne Antwort des Moduls (Paket 4 noch nicht gebaut): nichts verfügbar. */
export const noCapabilities: DossierCapabilities = {
  quotations: false,
  orders: false,
  relatedSearch: false,
  invoices: false,
  rentAccount: false,
  documents: false,
}

const setText = (query: URLSearchParams, key: string, value: string | undefined) => {
  const trimmed = value?.trim() ?? ''
  if (trimmed !== '') {
    query.set(key, trimmed)
  }
}

const setNumber = (query: URLSearchParams, key: string, value: number | undefined) => {
  if (value !== undefined && Number.isFinite(value)) {
    query.set(key, String(value))
  }
}

function searchQuery(params: DossierSearchParams): string {
  const query = new URLSearchParams()
  setText(query, 'departmentId', params.departmentId)
  setText(query, 'branchId', params.branchId)
  setNumber(query, 'numberFrom', params.numberFrom)
  setNumber(query, 'numberTo', params.numberTo)
  setText(query, 'name', params.name)
  setText(query, 'search', params.search)
  for (const id of params.customerIds ?? []) {
    query.append('customerIds', id)
  }
  setText(query, 'responsibleUserId', params.responsibleUserId)
  setText(query, 'consultantUserId', params.consultantUserId)
  query.set('isActive', String(params.isActive))
  query.set('onlyOpen', String(params.onlyOpen))
  const related = params.related
  if (related !== undefined) {
    setNumber(query, 'related.orderNumberFrom', related.orderNumberFrom)
    setNumber(query, 'related.orderNumberTo', related.orderNumberTo)
    setNumber(query, 'related.invoiceNumberFrom', related.invoiceNumberFrom)
    setNumber(query, 'related.invoiceNumberTo', related.invoiceNumberTo)
    setText(query, 'related.orderTitle', related.orderTitle)
    setText(query, 'related.taskDateFrom', related.taskDateFrom)
    setText(query, 'related.taskDateTo', related.taskDateTo)
    setText(query, 'related.customerReference', related.customerReference)
    setNumber(query, 'related.volumeM3', related.volumeM3)
    setNumber(query, 'related.carrierType', related.carrierType)
    setText(query, 'related.etsCity', related.etsCity)
    setText(query, 'related.etaCity', related.etaCity)
    setText(query, 'related.loadingCity', related.loadingCity)
    setText(query, 'related.unloadingCity', related.unloadingCity)
  }
  query.set('page', String(params.page))
  query.set('pageSize', String(params.pageSize))
  return `?${query.toString()}`
}

const withState = <T extends { state: unknown }>(row: T): T & { state: DossierState } => ({ ...row, state: stateOf(row.state) })

/**
 * Id aus der Antwort auf `POST`: Der Befehl liefert die Id; je nach Controller steht sie als
 * blosser Text, als `{ id }` oder im zurückgegebenen Dossier.
 */
function idOfCreated(response: unknown): string {
  if (typeof response === 'string' && response !== '') {
    return response
  }
  if (typeof response === 'object' && response !== null && 'id' in response && typeof response.id === 'string') {
    return response.id
  }
  throw new ApiError(0, 'helios.technical.invalid_response', 'Der Server hat das Dossier angelegt, aber keine Id gemeldet.', [])
}

/** Die Route fehlt (noch): Das Paket, das sie baut, ist nicht zusammengeführt. */
export const isNotFound = (failure: unknown): boolean => failure instanceof ApiError && failure.status === 404

export const dossierApi = {
  /** Eine Seite der Suche; der Server schränkt Nicht-Administratoren auf ihren Bereich ein. */
  search: async (params: DossierSearchParams): Promise<DossierPageOf<DossierListItem>> => {
    const result = await api<DossierPageOf<DossierListItem>>(`${base}${searchQuery(params)}`)
    return { ...result, items: result.items.map(withState) }
  },

  /** Ein Dossier, auch ein inaktives (F-08). */
  get: async (id: string): Promise<Dossier> => withState(await api<Dossier>(`${base}/${id}`)),

  /** «Dossier aktivieren»: legt das Dossier an und vergibt die Nummer. Liefert die Id. */
  create: async (input: DossierCreateInput): Promise<string> => idOfCreated(await api<unknown>(base, { method: 'POST', body: input })),

  /** «Zuständigkeit ändern» (nur Administrator). */
  changeResponsibility: (id: string, version: number, input: DossierResponsibilityInput) =>
    api<void>(`${base}/${id}/responsibility`, { method: 'PUT', body: { version, ...input } }),

  /** «Aktiv» (nur Administrator). */
  setActive: (id: string, version: number, isActive: boolean) => api<void>(`${base}/${id}/active`, { method: 'PUT', body: { version, isActive } }),

  /** Abschlussprüfung des Dossiers (Paket 4). */
  closing: (id: string) => api<DossierClosing>(`${base}/${id}/closing`),

  /** Abschlussdatum setzen, ändern oder mit `null` entfernen (wieder öffnen). */
  setClosingDate: (id: string, version: number, closingDate: string | null) =>
    api<void>(`${base}/${id}/closing`, { method: 'PUT', body: { version, closingDate } }),

  /**
   * Was die angeschlossenen Module schon können. Solange die Abfrage fehlt (Paket 4 noch nicht
   * gebaut), gilt «nichts verfügbar».
   */
  capabilities: async (): Promise<DossierCapabilities> => {
    try {
      return { ...noCapabilities, ...(await api<Partial<DossierCapabilities>>(`${base}/capabilities`)) }
    } catch (failure) {
      if (isNotFound(failure)) {
        return noCapabilities
      }
      throw failure
    }
  },

  /** Auswahl für andere Masken (Zieldossier, «Neu» im Auftrag); verlangt nur eine Anmeldung. */
  options: async (search: { search?: string; departmentId?: string; onlyOpen?: boolean; page?: number; pageSize?: number } = {}) => {
    const query = new URLSearchParams()
    setText(query, 'search', search.search)
    setText(query, 'departmentId', search.departmentId)
    if (search.onlyOpen !== undefined) {
      query.set('onlyOpen', String(search.onlyOpen))
    }
    setNumber(query, 'page', search.page)
    setNumber(query, 'pageSize', search.pageSize)
    const text = query.toString()
    const result = await api<DossierPageOf<DossierOption>>(`${base}/options${text === '' ? '' : `?${text}`}`)
    return { ...result, items: result.items.map(withState) }
  },
}

// ---------------------------------------------------------------------------------------------
// Offerte wählen (Vertrag 2.8, 2.9; Paket V3-D): Auswahl und Vorschlag kommen über die API der
// Offerte, die Dossiers, die eine Offerte schon führen, über die API des Dossiers (Vertrag M-8).
// ---------------------------------------------------------------------------------------------

/** Auswahlzeile des Dialogs «Offerte wählen» (`OfferOptionDto`), ohne Betrag. */
export interface QuotationOption {
  id: string
  /** «Offertennr.» */
  number: string
  editionNumber: number
  title: string
  /** «Offertendatum» als ISO-Datum. */
  offerDate: string
  statusNumber: number
  departmentId: string
  branchId: string | null
  customerId: string | null
  addressId: string | null
  /** «Kunde»: Name und Vorname der Kundenadresse der Offerte. */
  addresseeName: string
}

/** Die drei Zuständigen zwischen den Modulen (`BusinessResponsibles`, Vertrag K-5). */
export interface BusinessResponsibles {
  responsibleUserId: string | null
  consultantUserId: string | null
  salesUserId: string | null
}

/** Vorschlag der Offerte für ein neues Dossier (`OfferDossierProposalDto`, R-05). */
export interface QuotationDossierProposal {
  offerId: string
  number: string
  title: string
  departmentId: string
  branchId: string | null
  /** Kunde der Offerte; leer, wenn sie keinen trägt. */
  customerId: string | null
  /** Rechnungsadresse («Firma/Account») der Offerte. */
  invoiceAddressId: string | null
  /** Kundenadresse der Offerte. */
  addressId: string | null
  responsibles: BusinessResponsibles | null
  /** «Datum von» der Etappe mit der kleinsten Nummer. */
  firstStageDate: string | null
}

/** Kurzangabe eines Dossiers (`DossierSummaryDto`), hier für den Hinweis nach Vertrag 2.9. */
export interface DossierSummary {
  id: string
  number: number | null
  name1: string
  isActive: boolean
  isOpen: boolean
  isLocked: boolean
  isDeleted: boolean
}

/**
 * Status, die der Dialog zur Wahl stellt (`Project.resolved.xml:829`, Vertrag 2.2). Ohne Wahl gilt
 * im Original 1 «Offerte erfasst»; der Dialog beginnt deshalb mit 1.
 */
export const selectableQuotationStatuses = [1, 2, 10, 15, 30, 35, 40, 45] as const

/** Vorgabe des Status im Dialog: «Offerte erfasst». */
export const defaultQuotationStatus = 1

/** Zeilen je Seite im Dialog «Offerte wählen». */
export const quotationOptionsPageSize = 25

/** Schlüssel der Typ-Gruppe «Auftragsstatus» (Status der Offerte, Typ 1092). */
export const quotationStatusTypeKey = 1092

/** Kriterien des Dialogs «Offerte wählen» (`SearchOfferOptions`). */
export interface QuotationOptionSearch {
  search?: string
  statusNumber: number
  departmentId?: string
  branchId?: string
  page: number
  pageSize: number
}

export const quotationOptionsQueryKey = (search: QuotationOptionSearch) => [...dossiersQueryKey, 'quotation-options', search] as const
export const dossiersByQuotationQueryKey = (quotationId: string) => [...dossiersQueryKey, 'by-quotation', quotationId] as const

export const dossierQuotationApi = {
  /** Offerten zur Wahl, nach Datum absteigend; verlangt nur eine Anmeldung. */
  options: (search: QuotationOptionSearch): Promise<DossierPageOf<QuotationOption>> => {
    const query = new URLSearchParams()
    setText(query, 'search', search.search)
    query.append('statusNumbers', String(search.statusNumber))
    setText(query, 'departmentId', search.departmentId)
    setText(query, 'branchId', search.branchId)
    query.set('page', String(search.page))
    query.set('pageSize', String(search.pageSize))
    return api<DossierPageOf<QuotationOption>>(`/quotation/offers/options?${query.toString()}`)
  },

  /** Vorschlag der Offerte für das neue Dossier (R-05). */
  proposal: (quotationId: string) => api<QuotationDossierProposal>(`/quotation/offers/${quotationId}/dossier-proposal`),

  /** Die nicht gelöschten Dossiers, die die Offerte schon führen (Vertrag 2.9). */
  dossiersOf: (quotationId: string) => api<DossierSummary[]>(`${base}/by-quotation/${quotationId}`),
}

/**
 * Hinweis «Offerte steht bereits in Dossier …» (Vertrag 2.9): Dieselbe Offerte darf in mehreren
 * Dossiers stehen (wie im Original, bis zur Antwort auf Reg. C-040); die Maske nennt die Nummern.
 * `null`, wenn kein anderes Dossier sie führt.
 */
export function quotationInDossiersHint(dossiers: readonly DossierSummary[], exceptId?: string): string | null {
  const others = dossiers.filter((entry) => !entry.isDeleted && entry.id !== exceptId)
  if (others.length === 0) {
    return null
  }
  const labels = others.map((entry) => formatDossierNumber(entry.number) || entry.name1 || '(ohne Nummer)')
  return others.length === 1
    ? `Die Offerte steht bereits in Dossier ${labels[0]}.`
    : `Die Offerte steht bereits in den Dossiers ${labels.join(', ')}.`
}

// ---------------------------------------------------------------------------------------------
// Reine Hilfen der Maske
// ---------------------------------------------------------------------------------------------

/** Nummer mit Punkten wie `udf_PROJ_FormatProjectNo`: `2261104003` → `226.11.04.003`. */
export function formatDossierNumber(number: number | null): string {
  if (number === null || number <= 0) {
    return ''
  }
  const text = String(number)
  if (text.length <= 5) {
    return text
  }
  // Kürzere Nummern (z. B. siebenstellige interne Dossiers) ohne Punkt am Ende: «202.63.03».
  return [text.slice(0, 3), text.slice(3, 5), text.slice(5, 7), text.slice(7)].filter((part) => part !== '').join('.')
}

/** ISO-Datum als «TT.MM.JJJJ». */
export function formatIsoDate(iso: string | null): string {
  if (iso === null || iso === '') {
    return ''
  }
  const [year, month, day] = iso.slice(0, 10).split('-')
  return year && month && day ? `${day}.${month}.${year}` : iso
}

/** Anzeige des Zustands im Kopf (Entwurf 3.5). */
export function stateText(state: DossierState, closingDate: string | null): string {
  switch (state) {
    case dossierStates.inactive:
      return 'Inaktiv'
    case dossierStates.closed:
      return `Abgeschlossen am ${formatIsoDate(closingDate)}`
    case dossierStates.closingScheduled:
      return `Dossier eröffnet, Abschluss am ${formatIsoDate(closingDate)}`
    default:
      return 'Dossier eröffnet'
  }
}

/** Kurze Anzeige des Zustands in der Trefferliste. */
export function stateShortText(state: DossierState, closingDate: string | null): string {
  switch (state) {
    case dossierStates.inactive:
      return 'inaktiv'
    case dossierStates.closed:
      return 'abgeschlossen'
    case dossierStates.closingScheduled:
      return `Abschluss ${formatIsoDate(closingDate)}`
    default:
      return 'eröffnet'
  }
}

/** Die drei Zuständigen eines Dossiers. */
export type ResponsibleRole = 'responsible' | 'consultant' | 'sales'

export const responsibleRoleLabels: Record<ResponsibleRole, string> = {
  responsible: 'Sachbearbeiter',
  consultant: 'Berater/Vermittler',
  sales: 'Verkäufer',
}

/**
 * Wer für welche Rolle zur Wahl steht (R-03): Sachbearbeiter = ohne «Vermittler»;
 * Berater/Vermittler = «Aussendienst» oder «Vermittler»; Verkäufer = «Aussendienst» und nicht «Vermittler».
 * Der Server prüft dieselbe Regel.
 */
export function fitsRole(user: UserOption, role: ResponsibleRole): boolean {
  switch (role) {
    case 'responsible':
      return !user.isMiddleman
    case 'consultant':
      return user.isFieldStaff || user.isMiddleman
    default:
      return user.isFieldStaff && !user.isMiddleman
  }
}

/** Steht der Benutzer für neue Eingaben zur Wahl (nicht gesperrt, nicht gelöscht, in der Firma)? */
export const isSelectableUser = (user: UserOption): boolean => !user.isLocked && !user.isDeleted && user.isCompanyMember

/** Name eines Benutzers mit Hinweis, wenn er nicht mehr zur Wahl steht. */
export function userLabel(user: UserOption | undefined, fallback = ''): string {
  if (user === undefined) {
    return fallback
  }
  const name = userOptionName(user)
  if (user.isDeleted) {
    return `${name} (gelöscht)`
  }
  if (!user.isCompanyMember) {
    return `${name} (nicht mehr in der Firma)`
  }
  return user.isLocked ? `${name} (gesperrt)` : name
}
