import { type JSX, useEffect, useRef } from 'react'
import type { OpenScreen } from '../../../app/screenProps'

// Typen der Maske «Offerte» (Paket 1, Entwurf Offerte 8.1). Die Pakete 2 bis 5 programmieren gegen
// `OfferPartProps` und `OfferTabDefinition`; ihre Teile hängen über `offerTabRegistry.ts` im Rahmen.

// ---- Daten der API (`api/v1/quotation/offers`) ----------------------------------------------

/** Kopf und Texte, wie «Speichern» sie schreibt (Server: `OfferData`). Daten «JJJJ-MM-TT», Zeiten «HH:mm:ss». */
export interface OfferData {
  editionNumber: number
  title: string
  /** Status, Typgruppe 1092. */
  statusNumber: number
  /** Ablehnungsgrund, Typgruppe 1214; nur bei Status 11. */
  declineReasonNumber: number | null
  declineText: string
  offerDate: string
  firstContactDate: string | null
  isSurveyRequired: boolean
  surveyDate: string | null
  departmentId: string
  branchId: string | null
  /** Sachbearbeiter. */
  clerkUserId: string | null
  /** Berater/Vermittler. */
  consultantUserId: string | null
  /** Verkäufer. */
  salesUserId: string | null
  customerId: string | null
  /** Kundenadresse. */
  addressId: string | null
  contactId: string | null
  /** Rechnungsadresse («Firma/Account»). */
  invoiceAddressId: string | null
  invoiceContactId: string | null
  contactPerson1: string
  contactPerson2: string
  contactPhone1: string
  contactPhone2: string
  contactMobile: string
  contactFax: string
  contactEmail: string
  reachableFrom: string | null
  reachableTo: string | null
  /** Kontaktart, Typgruppe 1226; 0 = leer. */
  contactTypeNumber: number
  /** Versand, Typgruppe 1217; 0 = leer. */
  deliveryTypeNumber: number
  /** Zahlungskondition, Typgruppe 1273; 0 = leer. */
  paymentTermNumber: number
  reference: string
  volumeText: string
  objectText: string
  /** de, fr, it oder en. */
  language: string
  cleaningCompanyAddressId: string | null
  /** Status der Reinigungsofferte, Typgruppe 1244; 0 = leer. */
  cleaningStatusNumber: number
  /** Formatierte Texte (`docs/druck/formatierte-texte.md`). */
  introText: string
  ourServicesText: string
  yourServicesText: string
  specialText: string
  remarksText: string
  closingText: string
  freightText: string
  /** Reiner Text. */
  internalNotes: string
}

/** Preisrechnung im Kopf (Kasten «Währung und Beträge», Paket 2; Server: `OfferPricingData`). */
export interface OfferPricing {
  priceListId: string | null
  currencyId: string | null
  /** Ohne Fremdwährung 1. */
  exchangeRate: number
  isFlatRate: boolean
  flatTotal: number
  flatTotalForeign: number
  discountPercent: number
}

/** Die drei Agenten des Reiters «International» (Server: `OfferAgentsData`). */
export interface OfferAgents {
  bookingAgentAddressId: string | null
  bookingAgentContactId: string | null
  originAgentAddressId: string | null
  originAgentContactId: string | null
  destinationAgentAddressId: string | null
  destinationAgentContactId: string | null
}

/** Angaben einer Etappe (Server: `OfferStageData`). */
export interface OfferStageData {
  name: string
  /** «weitere Angaben», formatierter Text. */
  descriptionText: string
  dateFrom: string | null
  dateTo: string | null
  timeFrom: string | null
  timeTo: string | null
  dateTimeText: string
  isOption: boolean
}

/** Angaben einer Lade- oder Abladeadresse (Server: `OfferStageAddressData`). */
export interface OfferStageAddressData {
  /** Typgruppe 1106: 1 Ladeadresse, 2 Abladeadresse; 0 = leer. */
  typeNumber: number
  companyName: string
  name: string
  firstName: string
  street1: string
  street2: string
  zip: string
  city: string
  countryId: string | null
  phone1: string
  phone2: string
  mobile: string
  floor: string
  distance: string
  elevator: string
  remarks: string
}

export interface OfferStageAddress {
  id: string
  stageId: string
  sortOrder: number
  data: OfferStageAddressData
  legacyId: number | null
  /** Versionsmarke der Zeile. */
  version: number
}

export interface OfferStage {
  id: string
  number: number
  data: OfferStageData
  legacyId: number | null
  /** Versionsmarke der Zeile. */
  version: number
  addresses: OfferStageAddress[]
}

/** Eine Offerte (Einzelabruf `GET api/v1/quotation/offers/{id}`). */
export interface Offer {
  id: string
  legacyId: number | null
  number: string
  data: OfferData
  pricing: OfferPricing
  agents: OfferAgents
  followUpOfOfferId: string | null
  followUpSequence: number | null
  followedUpAt: string | null
  orderedAt: string | null
  /** Umgewandelt: schreibgeschützt; möglich bleiben Kopie, Druck und Statuswechsel. */
  isLocked: boolean
  createdAt: string
  createdBy: string
  modifiedAt: string | null
  modifiedBy: string | null
  /** Versionsmarke des Kopfs; Änderungen an Etappen und Adressen ändern sie nicht. */
  version: number
  stages: OfferStage[]
}

/** Zeile der Trefferliste. */
export interface OfferListItem {
  id: string
  number: string
  editionNumber: number
  title: string
  offerDate: string
  statusNumber: number
  departmentId: string
  branchId: string | null
  customerId: string | null
  addressId: string | null
  clerkUserId: string | null
  consultantUserId: string | null
  reference: string
  currencyId: string | null
  /** «Betrag» (Paket 2); `null`, solange keine Summen vorliegen. */
  totalExclVat: number | null
  isOrdered: boolean
}

export interface OfferPage {
  items: OfferListItem[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

/** Kriterien der Suche (Suchdialog «suche Offerte»). Leere Angaben schränken nicht ein. */
export interface OfferSearch {
  search?: string
  departmentId?: string
  branchId?: string
  numberFrom?: string
  numberTo?: string
  dateFrom?: string
  dateTo?: string
  statusNumbers?: number[]
  statusTo?: number
  clerkUserIds?: string[]
  consultantUserId?: string
  addressIds?: string[]
  customerId?: string
  reference?: string
  loadingCity?: string
  unloadingCity?: string
  /** «Volumen»: ein Verkehrsträger mit genau diesem Volumen in m³ (Server: `volumeM3`). */
  volumeM3?: number
  /** «Verkehrsträger»: Art, Typgruppe 1240. */
  carrierTypeNumber?: number
  /** «ETS Ort» eines Verkehrsträgers. */
  etsCity?: string
  /** «ETA Ort» eines Verkehrsträgers. */
  etaCity?: string
  page: number
  pageSize: number
}

export interface OfferEvent {
  id: string
  /** Created, Copied, StatusChanged, Printed, Mailed, FollowedUp, Ordered. */
  kind: string
  occurredAt: string
  userId: string | null
  userName: string
  details: string
}

/** Vorgaben der Maske für den angemeldeten Benutzer. */
export interface OfferSettings {
  isAdministrator: boolean
  /** Eigener Bereich; ohne Bereich `null`. */
  departmentId: string | null
  /** Von Hand wählbare Status: 1, 3, 11, 14, 15. */
  manualStatusNumbers: number[]
}

/** Angaben beim Anlegen («Neu › Offerte»; Aufruf aus der Adresse mit `addressId`). */
export interface CreateOfferInput {
  /** Nur ein Administrator wählt den Bereich; sonst gilt der eigene. */
  departmentId?: string | null
  customerId?: string | null
  addressId?: string | null
  contactId?: string | null
  /** Sprache der Kundenadresse; ohne Angabe Deutsch. */
  language?: string | null
}

// ---- Vertrag für die Teile der anderen Pakete (Entwurf 8.1) -----------------------------------

/** Was jeder Teil (Reiter, Etappenteil, Kasten, Aktion) vom Rahmen der Maske erhält. */
export interface OfferPartProps {
  offerId: string
  /** Öffnet eine andere Maske mit einem Datensatz (Rahmen, V-04); fehlt ausserhalb des Rahmens. */
  openScreen?: OpenScreen
  /** Stichtag (Offertdatum, «JJJJ-MM-TT»). */
  offerDate: string
  language: string
  currencyId: string | null
  /** Kein Recht, gesperrt (umgewandelt) oder gelöscht. */
  readOnly: boolean
  /** Die Maske ist die sichtbare Registerkarte und der Teil wird gezeigt. */
  active: boolean
  /** Gewählte Etappe. */
  stageId: string | null
  /** Erhöht sich, wenn der Kopf gespeichert oder neu geladen wurde. */
  reloadKey: number
  /** Summen neu laden. */
  onAmountsChanged(): void
  /**
   * Ergänzung zu 8.1: Versionsmarke des Kopfs, auf der die Eingaben des Rahmens beruhen. Ein Teil,
   * der Felder des Kopfs ändert (Preisrechnung `PUT /{id}/pricing`, Agenten `PUT /{id}/agents`),
   * sendet sie mit.
   */
  headerVersion: number
  /**
   * Ergänzung zu 8.1: Ein Teil hat Felder des Kopfs gespeichert und meldet die neue Versionsmarke
   * aus der Antwort. Der Rahmen übernimmt sie, ohne seine Eingaben neu zu laden.
   */
  onHeaderVersionChanged(version: number): void
  /** Ergänzung zu 8.1: die gelesene Preisrechnung des Kopfs. */
  pricing: OfferPricing
  /**
   * Ergänzung (Paket 7): Ein Teil meldet, ob er ungespeicherte Eingaben trägt. Der Rahmen fragt
   * dann vor dem Schliessen der Maske, vor dem Wechsel der Offerte, des Reiters und (bei Teilen
   * unter der Etappe) der Etappe nach. Statt direkt aufzurufen: `useOfferPartUnsaved` (unten), das
   * beim Verschwinden des Teils von selbst «gespeichert» meldet.
   * @param partKey Schlüssel des Eintrags im Register (`OfferTabDefinition.key`, z. B. `'pricing'`).
   * @param unsaved Der Teil trägt Eingaben, die noch nicht gespeichert sind.
   * @param save Wahlweise: speichert diese Eingaben; `true`, wenn danach nichts Ungespeichertes bleibt.
   */
  onUnsavedChange?(partKey: string, unsaved: boolean, save?: () => Promise<boolean>): void
  /** Ergänzung (Paket 7): Der Rahmen oder ein Teil trägt ungespeicherte Eingaben. */
  hasUnsavedChanges?: boolean
  /**
   * Ergänzung (Paket 7): Speichert vor einer Aktion (z. B. Drucken) die Eingaben des Rahmens (Kopf,
   * Etappe, Adresse) und die der Teile, die eine Speicherfunktion gemeldet haben. `true`, wenn danach
   * nichts Ungespeichertes bleibt; `false` bei einem Fehler (die Meldung zeigt der Rahmen bzw. der
   * Teil) oder wenn ein Teil ohne Speicherfunktion ungespeicherte Eingaben trägt.
   */
  saveUnsaved?(): Promise<boolean>
}

/**
 * Meldet dem Rahmen den «ungespeichert»-Zustand eines Teils (Paket 7). Eine Zeile im Teil, vor dem
 * ersten `return`, z. B. `useOfferPartUnsaved(props, 'pricing', isDirty)`. Verschwindet der Teil
 * (anderer Reiter), meldet der Haken von selbst «nichts ungespeichert».
 * @param props Die `OfferPartProps` des Teils (ohne `onUnsavedChange` geschieht nichts).
 * @param partKey Schlüssel des Eintrags im Register.
 * @param unsaved Der Teil trägt ungespeicherte Eingaben.
 * @param save Wahlweise: speichert die Eingaben; `true`, wenn gespeichert.
 */
export function useOfferPartUnsaved(
  props: Pick<OfferPartProps, 'onUnsavedChange'>,
  partKey: string,
  unsaved: boolean,
  save?: () => Promise<boolean>,
): void {
  const report = props.onUnsavedChange
  const saveRef = useRef(save)
  useEffect(() => {
    saveRef.current = save
  })
  const canSave = save !== undefined
  useEffect(() => {
    report?.(partKey, unsaved, canSave ? () => saveRef.current?.() ?? Promise.resolve(false) : undefined)
  }, [report, partKey, unsaved, canSave])
  useEffect(() => () => report?.(partKey, false), [report, partKey])
}

export interface OfferTabDefinition {
  key: string
  label: string
  /** Reihenfolge; Reiter des Originals siehe `offerTabOrder`. */
  order: number
  render(props: OfferPartProps): JSX.Element
}

export interface OfferToolbarAction {
  key: string
  label: string
  order: number
  render(props: OfferPartProps): JSX.Element
}

/**
 * Plätze der Reiter wie im Original (Quotation.resolved.xml: tbcMain): Allgemein, Textinhalte,
 * Anhänge / Dokumente (folgt mit der Dokumentablage, V-12), International, International
 * Kalkulation; danach Reiter, die das Original nicht hat (Nachfassen, Paket 5).
 */
export const offerTabOrder = {
  general: 10,
  texts: 20,
  documents: 30,
  international: 40,
  internationalCalculation: 50,
  followUp: 60,
} as const
