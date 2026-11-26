import type { OpenScreen } from '../../../../app/screenProps'
import { api, ApiError } from '../../../../lib/api'
import { ordersQueryKey } from '../../../order/orders/orderApi'
import { type DossierState, dossierStates, dossiersQueryKey } from '../../../project/dossiers/dossierApi'
import type { OfferPartProps } from '../offerTypes'

// Verbund Offerte → Dossier, Auftrag in der Oberfläche der Offerte (Paket V3-O; Geschäftskern-Vertrag
// 2.8): ob das Dossier angeschlossen ist (`GET quotation/offers/capabilities`, Port P-8), welche
// Dossiers die Offerte führen (`GET project/dossiers/by-quotation/{id}`) und welche Aufträge aus ihr
// entstanden sind (`GET order/orders/by-quotation/{id}`). Die drei Abfragen verlangen nur eine
// Anmeldung (Vertrag M-9); gesprungen wird über den Rahmen (`openScreen`, Vertrag 2.8, V-04).

/** Was die Offerte vom Rahmen zusätzlich braucht: den Sprung in eine andere Maske (V-04). */
export type OfferHandoverPartProps = OfferPartProps & {
  /**
   * Ergänzung zu `OfferPartProps` (V3-O): `openScreen` aus `ScreenProps`, vom Rahmen der Maske
   * durchgereicht. Fehlt es, blendet sich der Eintrag aus.
   */
  openScreen?: OpenScreen
}

/** Fähigkeiten der Maske «Offerte» (Server: `OfferCapabilitiesDto`). */
export interface OfferCapabilities {
  /** Port P-8 hat einen Adapter: «Dossier anlegen» und die Verweise stehen zur Verfügung. */
  dossiers: boolean
}

/** Ein Dossier, das die Offerte führt (Server: `DossierSummaryDto`, Vertrag 2.6; hier die gebrauchten Felder). */
export interface OfferDossierSummary {
  id: string
  /** Dossiernummer; `null` bei Altdaten ohne Nummer. */
  number: number | null
  name1: string
  name2: string
  name3: string
  isActive: boolean
  /** Abschlussdatum leer oder nicht vor heute. */
  isOpen: boolean
  /** «JJJJ-MM-TT». */
  closingDate: string | null
  /** Nicht aktiv oder nicht offen (Vertrag 2.9). */
  isLocked: boolean
  isDeleted: boolean
}

/** Ein Auftrag, der aus der Offerte entstand (Server: `OrderSummaryDto`, Vertrag 2.6; hier die gebrauchten Felder). */
export interface OfferOrderSummary {
  id: string
  /** Auftragsnummer, z. B. 30000001 (Anzeige «300-00001» über `formatOrderNumber`). */
  number: number
  title: string
  /** Status, Typgruppe 1092. */
  status: number
  /** «JJJJ-MM-TT». */
  orderDate: string
  dossierId: string | null
  parentOrderId: string | null
  isDeleted: boolean
}

/** Eigener Schlüssel: Die Teile der Offerte verwerfen `offersQueryKey` oft (Summen), die Fähigkeiten ändern sich nicht. */
export const offerCapabilitiesQueryKey = ['quotation', 'offer-handover', 'capabilities'] as const

/**
 * Unter dem Schlüssel der Dossiers: Wer dort verwirft (alle Dossiers oder `by-quotation` dieser
 * Offerte, z. B. nach dem Anlegen), frischt auch diese Liste auf. Der Zusatz `'offer'` trennt den
 * Eintrag von dem der Maske «Dossier» (`dossiersByQuotationQueryKey`), die dieselbe Route liest.
 */
export const offerDossiersQueryKey = (offerId: string) => [...dossiersQueryKey, 'by-quotation', offerId, 'offer'] as const

/** Unter dem Schlüssel der Aufträge, aus demselben Grund. */
export const offerOrdersQueryKey = (offerId: string) => [...ordersQueryKey, 'by-quotation', offerId, 'offer'] as const

const noCapabilities: OfferCapabilities = { dossiers: false }

export const offerHandoverApi = {
  /** Fähigkeiten der Maske; antwortet der Server nicht mit der Abfrage (404), gilt «nichts angeschlossen». */
  capabilities: async (): Promise<OfferCapabilities> => {
    try {
      return { ...noCapabilities, ...(await api<Partial<OfferCapabilities>>('/quotation/offers/capabilities')) }
    } catch (failure) {
      if (failure instanceof ApiError && failure.status === 404) {
        return noCapabilities
      }
      throw failure
    }
  },

  /** Die nicht gelöschten Dossiers, die diese Offerte führen. */
  dossiers: async (offerId: string): Promise<OfferDossierSummary[]> =>
    (await api<OfferDossierSummary[]>(`/project/dossiers/by-quotation/${offerId}`)).filter((dossier) => !dossier.isDeleted),

  /** Die nicht gelöschten Aufträge mit dieser Offerte, samt Unteraufträgen. */
  orders: async (offerId: string): Promise<OfferOrderSummary[]> =>
    (await api<OfferOrderSummary[]>(`/order/orders/by-quotation/${offerId}`)).filter((order) => !order.isDeleted),
}

// ---- Reine Hilfen ---------------------------------------------------------------------------

/** Zustand aus «Aktiv» und Abschlussdatum, wie ihn der Server bildet (`Dossier.StateOf`, Entwurf Dossier 3.5). */
export function dossierStateOf(dossier: Pick<OfferDossierSummary, 'isActive' | 'isOpen' | 'closingDate'>): DossierState {
  if (!dossier.isActive) {
    return dossierStates.inactive
  }
  if (!dossier.isOpen) {
    return dossierStates.closed
  }
  return dossier.closingDate === null ? dossierStates.open : dossierStates.closingScheduled
}

/** Bezeichnung eines Dossiers in einer Zeile. */
export function dossierNameOf(dossier: Pick<OfferDossierSummary, 'name1' | 'name2' | 'name3'>): string {
  return [dossier.name1, dossier.name2, dossier.name3].map((part) => part.trim()).filter((part) => part !== '').join(' · ')
}

/** Was der Eintrag in der Werkzeugleiste tut (Vertrag 2.8). */
export type OfferDossierStep =
  /** Nichts führt die Offerte: neues Dossier mit dieser Offerte. */
  | { kind: 'create' }
  /** Genau ein Dossier und kein Auftrag: direkt zum Dossier. */
  | { kind: 'open'; dossier: OfferDossierSummary }
  /** Sonst: «Dossiers und Aufträge zu dieser Offerte» zeigen. */
  | { kind: 'references' }

/** Entscheidet, was der Eintrag tut. */
export function offerDossierStep(dossiers: readonly OfferDossierSummary[], orders: readonly OfferOrderSummary[]): OfferDossierStep {
  const [only] = dossiers
  if (dossiers.length === 0 && orders.length === 0) {
    return { kind: 'create' }
  }
  if (dossiers.length === 1 && orders.length === 0 && only !== undefined) {
    return { kind: 'open', dossier: only }
  }
  return { kind: 'references' }
}

/** Meldung, wenn `openScreen` die Maske nicht öffnete (wie im Dossier). */
export function openScreenNotice(result: 'unknown' | 'denied', maskName: string): string {
  return result === 'denied' ? `Sie haben keinen Zugriff auf die Maske «${maskName}».` : `Die Maske «${maskName}» folgt.`
}
