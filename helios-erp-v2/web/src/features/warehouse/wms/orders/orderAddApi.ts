import { api } from '../../../../lib/api'
import { todayIso } from '../../../../lib/format'
import { type DossierPageOf, stateOf } from '../../../project/dossiers/dossierApi'
import type { DossierChoice } from './wmsOrderRules'

// «Auftrag Schnellerfassung» (Entwurf Teil 2 2.6, 4.5 WR-M30 bis WR-M35, 5.5; Original `WCTX/OrderAdd`,
// `CTW/xsOrderAddManager.cs:75-98`). Ein Befehl legt Auftrag, Etappe und WMS-Teil in einer Speicherung
// an (`POST warehouse/wms/orders`, Paket WA); dieselbe `requestId` liefert denselben Auftrag (WR-M33).

/**
 * Rechte der Maske (`MenuCatalog` «OrderAdd» → `warehouse.wms.quickorders`, Menübereich «WMS» von OW). Den
 * Menüeintrag zeigen die Maskenrechte der Rolle («Sichtbar»/«Berechtigt», `MenuBuilder`); ein Anzeigerecht prüft
 * niemand. Anlegen verlangt `.edit` (`WmsPermissions.QuickOrdersEdit`, `WmsOrderCommands.cs:169`); die Auswahl
 * der Lagerkunden liest über deren Route (`WmsPermissions.ClientsView`).
 */
export const orderAddPermissions = {
  edit: 'warehouse.wms.quickorders.edit',
  clientsView: 'warehouse.wms.clients.view',
} as const

/** Herkunft «Schnellerfassung» (`WmsOrderSource.QuickEntry`). */
const quickEntrySource = 1

/** Ergebnis der Anlage (`WmsOrderCreatedDto`). */
export interface WmsOrderCreated {
  wmsOrderId: string
  orderId: string
  taskId: string
  orderNumber: number
  taskNumber: number
  dossierId: string
  /** `false`, wenn dieselbe Anfrage schon angelegt hatte (Wiederholung). */
  wasCreated: boolean
}

/** Eingabe der Maske. */
export interface OrderAddInput {
  requestId: string
  clientId: string
  clientBranchId: string | null
  /** `null` = Monatsdossier des Lagerkunden (WR-M32). */
  dossierId: string | null
  /** `null` = Checkliste des Lagerkunden, sonst die erste der Sparte. */
  checklistId: string | null
}

export const orderAddApi = {
  /**
   * Legt den Lagerauftrag an. Kopf und Etappe entstehen wie in XS:Lager leer (Titel leer, Etappe mit dem
   * heutigen Datum, nicht in der Disposition); die Einzelheiten erfasst der Benutzer danach im Auftrag.
   */
  create: (input: OrderAddInput) =>
    api<WmsOrderCreated>('/warehouse/wms/orders', {
      method: 'POST',
      body: {
        requestId: input.requestId,
        clientId: input.clientId,
        clientBranchId: input.clientBranchId,
        dossierId: input.dossierId,
        checklistId: input.checklistId,
        order: {
          title: '',
          orderDate: todayIso(),
          customerReference: '',
          customerAddressId: null,
          customerContactId: null,
          notes: '',
          task: {
            name: '',
            dateFrom: todayIso(),
            dateTo: null,
            customerTimeFrom: null,
            customerTimeTo: null,
            dateTimeText: '',
            volume: '',
            instructions: '',
            auxiliaryMaterial: '',
            packing: '',
            showInScheduling: false,
          },
          addresses: [],
          servicePositions: [],
        },
        lines: [],
        source: quickEntrySource,
      },
    }),
}

/** Suchtext eines Dossiers: Nummer auch mit Punkten («226.11.04.003» → «2261104003»). */
export function dossierSearchText(text: string): string {
  const trimmed = text.trim()
  return /^[\d.]+$/.test(trimmed) ? trimmed.replace(/\./g, '') : trimmed
}

/**
 * Suche der Dossierauswahl: offene Dossiers des Kunden des Lagerkunden (WR-M31), wahlweise in Bereich und Sparte der
 * Maske (wie `WCTX/OrderAdd:84-96`: `@intCompDepID`, `@intCompDepBraID`, `@intCustomerID`, `@IsActiveByDate`).
 */
export interface OrderAddDossierSearch {
  /** Schon mit {@link dossierSearchText} aufbereitet; leer = alle offenen Dossiers des Kunden. */
  search: string
  /** Kunde des Lagerkunden; die Route liefert nur seine Dossiers. */
  customerId: string
  departmentId?: string
  /** Sparte der Maske; die Route liefert die Dossiers dieser Sparte und die ohne Sparte. */
  branchId?: string
  pageSize: number
}

/** Treffer je Seite der Dossierauswahl (die Route begrenzt ohnehin auf ihre grösste Seite). */
export const orderAddDossierPageSize = 50

/**
 * Suche der Dossierauswahl, sobald der Lagerkunde mit seinem Kunden feststeht; `null` = noch keine Suche. Wie im
 * Original (`WCTX/OrderAdd:84-96`) lädt schon die Wahl des Lagerkunden die offenen Dossiers seines Kunden; der
 * Suchtext grenzt nur weiter ein.
 */
export function orderAddDossierSearch(input: { term: string; customerId: string; departmentId: string; branchId: string }): OrderAddDossierSearch | null {
  if (input.customerId === '') {
    return null
  }
  return {
    search: dossierSearchText(input.term),
    customerId: input.customerId,
    departmentId: input.departmentId || undefined,
    branchId: input.branchId || undefined,
    pageSize: orderAddDossierPageSize,
  }
}

/** Pfad der Auswahlroute des Dossiers (`GET project/dossiers/options`, verlangt nur eine Anmeldung) mit dem Kunden. */
export function dossierOptionsPath(search: OrderAddDossierSearch): string {
  const query = new URLSearchParams()
  if (search.search !== '') {
    query.set('search', search.search)
  }
  if (search.departmentId) {
    query.set('departmentId', search.departmentId)
  }
  if (search.branchId) {
    query.set('branchId', search.branchId)
  }
  query.set('customerId', search.customerId)
  query.set('onlyOpen', 'true')
  query.set('pageSize', String(search.pageSize))
  return `/project/dossiers/options?${query.toString()}`
}

/** Dossiers der Auswahl; `customerId` fehlt nur bei Dossiers ohne Kunde und wird dann `null`. */
export async function searchOrderAddDossiers(search: OrderAddDossierSearch): Promise<DossierPageOf<DossierChoice>> {
  const result = await api<DossierPageOf<DossierChoice>>(dossierOptionsPath(search))
  return {
    ...result,
    items: result.items.map((item) => ({ ...item, state: stateOf(item.state), customerId: typeof item.customerId === 'string' ? item.customerId : null })),
  }
}
