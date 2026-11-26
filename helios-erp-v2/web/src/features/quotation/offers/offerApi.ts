import { api } from '../../../lib/api'
import type {
  CreateOfferInput,
  Offer,
  OfferAgents,
  OfferData,
  OfferEvent,
  OfferPage,
  OfferSearch,
  OfferSettings,
  OfferStageAddressData,
  OfferStageData,
} from './offerTypes'

// Zugriff auf die API der Maske «Offerte» (Paket 1; `OffersController`, Präfix
// `api/v1/quotation/offers`). Schreibende Aufrufe liefern die ganze Offerte im Stand nach dem
// Speichern; die Maske übernimmt sie in den Abfrage-Cache.

/** Berechtigungen der Maske (Server: `OfferPermissions`). */
export const offerPermissions = {
  view: 'quotation.offers.view',
  edit: 'quotation.offers.edit',
  delete: 'quotation.offers.delete',
} as const

/** Gruppenschlüssel der Typen, aus denen die Maske wählt. */
export const offerTypeGroups = {
  /** «Auftragsstatus» (Status der Offerte). */
  status: 1092,
  /** «Ablehnungsgrund». */
  declineReason: 1214,
  /** «Kontaktart». */
  contactType: 1226,
  /** «Versand». */
  deliveryType: 1217,
  /** «Zahlungskondition». */
  paymentTerm: 1273,
  /** Status der Reinigungsofferte. */
  cleaningStatus: 1244,
  /** Typ der Etappenadresse (1 Ladeadresse, 2 Abladeadresse). */
  stageAddressType: 1106,
} as const

/** Status, die die Maske kennt (Server: `OfferStatus`). */
export const offerStatus = {
  captured: 1,
  followedUp: 2,
  negotiating: 3,
  dossierOpened: 10,
  declined: 11,
  reserved: 14,
  ordered: 15,
} as const

/** Längen wie in der API (`Offer`, `OfferStage`, `OfferStageAddress`). */
export const offerLimits = {
  title: 500,
  declineText: 255,
  contactPerson: 255,
  contactPhone: 50,
  contactEmail: 254,
  reference: 100,
  longText: 4000,
  richText: 200_000,
  internalNotes: 20_000,
  stageName: 255,
  stageDateTimeText: 500,
  addressText: 200,
  addressPhone: 50,
  addressRemarks: 4000,
} as const

/** Sprachen einer Offerte. */
export const offerLanguages = [
  { value: 'de', label: 'Deutsch' },
  { value: 'fr', label: 'Französisch' },
  { value: 'it', label: 'Italienisch' },
  { value: 'en', label: 'Englisch' },
] as const

/** Regelnamen, mit denen die API ablehnt und die die Maske einem Feld oder einer Aktion zuordnet. */
export const offerRules = {
  locked: 'quotation.offer.locked',
  deleted: 'quotation.offer.deleted',
  lastStage: 'quotation.offer.last_stage',
  statusNotSelectable: 'quotation.offer.status_not_selectable',
  stageDateOrder: 'quotation.offer.stage_date_order',
  hasFollowUpCopies: 'quotation.offer.has_follow_up_copies',
  ordered: 'quotation.offer.ordered',
  departmentRequired: 'quotation.offer.department_required',
  noDepartment: 'quotation.offer.no_department',
} as const

/** Gemeinsamer Anfang aller Abfragen zu Offerten im Abfrage-Cache (zum Verwerfen). */
export const offersQueryKey = ['quotation', 'offers'] as const

/** Schlüssel einer Offerte samt Etappen. Die Pakete 2 bis 5 lesen den Kopf über denselben Schlüssel. */
export const offerQueryKey = (id: string) => [...offersQueryKey, 'detail', id] as const

/** Schlüssel einer Seite der Suche. */
export const offerSearchQueryKey = (search: OfferSearch) => [...offersQueryKey, 'search', search] as const

/** Schlüssel des Journals einer Offerte. */
export const offerEventsQueryKey = (id: string) => [...offersQueryKey, 'events', id] as const

/** Schlüssel der Vorgaben für den angemeldeten Benutzer. */
export const offerSettingsQueryKey = [...offersQueryKey, 'settings'] as const

const base = '/quotation/offers'

function searchQuery(search: OfferSearch): string {
  const query = new URLSearchParams()
  const text = (name: string, value: string | undefined) => {
    const trimmed = value?.trim() ?? ''
    if (trimmed !== '') {
      query.set(name, trimmed)
    }
  }
  text('search', search.search)
  text('departmentId', search.departmentId)
  text('branchId', search.branchId)
  text('numberFrom', search.numberFrom)
  text('numberTo', search.numberTo)
  text('dateFrom', search.dateFrom)
  text('dateTo', search.dateTo)
  text('consultantUserId', search.consultantUserId)
  text('customerId', search.customerId)
  text('reference', search.reference)
  text('loadingCity', search.loadingCity)
  text('unloadingCity', search.unloadingCity)
  text('etsCity', search.etsCity)
  text('etaCity', search.etaCity)
  const number = (name: string, value: number | undefined) => {
    if (value !== undefined && Number.isFinite(value)) {
      query.set(name, String(value))
    }
  }
  number('volumeM3', search.volumeM3)
  number('carrierTypeNumber', search.carrierTypeNumber)
  for (const status of search.statusNumbers ?? []) {
    query.append('statusNumbers', String(status))
  }
  if (search.statusTo !== undefined) {
    query.set('statusTo', String(search.statusTo))
  }
  for (const id of search.clerkUserIds ?? []) {
    query.append('clerkUserIds', id)
  }
  for (const id of search.addressIds ?? []) {
    query.append('addressIds', id)
  }
  query.set('page', String(search.page))
  query.set('pageSize', String(search.pageSize))
  return `?${query.toString()}`
}

export const offerApi = {
  /** Eine Seite der Suche, auf dem Server gefiltert und geblättert; ohne Administratorrecht nur im eigenen Bereich. */
  search: (search: OfferSearch) => api<OfferPage>(`${base}${searchQuery(search)}`),

  /** Vorgaben der Maske: Administrator, eigener Bereich, von Hand wählbare Status. */
  settings: () => api<OfferSettings>(`${base}/settings`),

  /** Eine Offerte samt Etappen und Adressen; verlangt das Leserecht. */
  get: (id: string) => api<Offer>(`${base}/${id}`),

  /** «Neu › Offerte»: legt die Offerte mit Nummer und Etappe 1 an. */
  create: (input: CreateOfferInput) => api<Offer>(base, { method: 'POST', body: input }),

  /** «Speichern»: Kopf und Texte mit der Versionsmarke, auf der die Eingaben beruhen. */
  update: (id: string, version: number, data: OfferData) => api<Offer>(`${base}/${id}`, { method: 'PUT', body: { version, data } }),

  /** Agenten des Reiters «International» (eigener Befehl, damit das Kopfformular sie nie überschreibt). */
  updateAgents: (id: string, version: number, data: OfferAgents) =>
    api<Offer>(`${base}/${id}/agents`, { method: 'PUT', body: { version, data } }),

  /** Statuswechsel, auch bei einer umgewandelten Offerte. */
  changeStatus: (id: string, version: number, statusNumber: number, declineReasonNumber: number | null, declineText: string) =>
    api<Offer>(`${base}/${id}/status`, { method: 'PUT', body: { version, statusNumber, declineReasonNumber, declineText } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  /** «Neu › Neue Kopie anlegen»: liefert die Kopie. */
  copy: (id: string) => api<Offer>(`${base}/${id}/copy`, { method: 'POST' }),

  addStage: (id: string, data: OfferStageData) => api<Offer>(`${base}/${id}/stages`, { method: 'POST', body: data }),

  updateStage: (id: string, stageId: string, version: number, data: OfferStageData) =>
    api<Offer>(`${base}/${id}/stages/${stageId}`, { method: 'PUT', body: { version, data } }),

  removeStage: (id: string, stageId: string, version: number) =>
    api<Offer>(`${base}/${id}/stages/${stageId}?version=${version}`, { method: 'DELETE' }),

  /** «Kopiert die ausgewählten Bestellungen mit allen Untereinträgen». */
  copyStage: (id: string, stageId: string) => api<Offer>(`${base}/${id}/stages/${stageId}/copy`, { method: 'POST' }),

  addStageAddress: (id: string, stageId: string, data: OfferStageAddressData) =>
    api<Offer>(`${base}/${id}/stages/${stageId}/addresses`, { method: 'POST', body: data }),

  updateStageAddress: (id: string, stageId: string, addressId: string, version: number, data: OfferStageAddressData) =>
    api<Offer>(`${base}/${id}/stages/${stageId}/addresses/${addressId}`, { method: 'PUT', body: { version, data } }),

  removeStageAddress: (id: string, stageId: string, addressId: string, version: number) =>
    api<Offer>(`${base}/${id}/stages/${stageId}/addresses/${addressId}?version=${version}`, { method: 'DELETE' }),

  events: (id: string) => api<OfferEvent[]>(`${base}/${id}/events`),
}
