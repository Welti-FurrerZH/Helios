import { api, ApiError } from '../../../../lib/api'
import { wmsLineTypes } from '../shared/wmsFormat'

// WMS-Teil einer Etappe der Maske «Auftrag» (Entwurf Teil 2 2.7, 4.6 WR-M40 bis WR-M47, 5.6; Server
// Paket WA: `WmsOrdersController`, `api/v1/warehouse/wms/tasks/…`). Lesen mit `order.orders.view`,
// Zeilen ändern mit `order.orders.edit`; Sichtbereich des Lagerkunden prüft der Server.

/** Bearbeitungsstand einer Kundenartikel-Zeile (Kern E-3): 15 offen, 21 in Bearbeitung, 25 abgeschlossen. */
export const wmsProcessingStates = { open: 15, inProgress: 21, completed: 25 } as const

/** Etappe eines Lagerauftrags (`WmsTaskView`). */
export interface WmsTaskView {
  taskId: string
  orderId: string
  orderNumber: number
  taskNumber: number
  taskName: string
  dateFrom: string
  showInScheduling: boolean
  /** Status der Etappe (Liste 1092); bearbeitbar bei 15 bis 24. */
  status: number
  orderTitle: string
  volume: string
  instructions: string
  customerId: string | null
  dossierId: string | null
  dossierNumber: number | null
  firstDeliveryAddressName: string
  isDeleted: boolean
  clientId: string
  clientName: string
  clientBranchId: string | null
  lockedByUserId: string | null
  lockedByName: string | null
  /** Richtung der Sperre am Scanner: 1 Auslagern, 2 Einlagern. */
  lockedDirection: 1 | 2 | null
}

/** Fachhinweis einer Zeile: Platzcode und Menge dort. */
export interface WmsLocationHint {
  locationCode: string
  quantity: number
}

/** Kundenartikel-Zeile einer Etappe (`WmsTaskLineView`). */
export interface WmsTaskLineView {
  lineId: string
  taskId: string
  itemId: string
  itemNumber: string
  itemName: string
  hasSerialNumbers: boolean
  hasAssetNumber: boolean
  lineTypeNumber: number
  quantity: number
  deliveredQuantity: number
  unitPrice: number
  room: string
  state: number
  isAdditional: boolean
  /** Fachhinweise (nur am Gerät gefüllt; GET `tasks/{id}` liefert sie leer). */
  hints: WmsLocationHint[]
  /**
   * Dauer der Zeile (decHRPeriod; vom Portal gesetzt). Muss beim Ändern unverändert zurück, sonst löscht
   * `WmsOrderLine.Apply` sie. Kommt mit GET `tasks/{id}` (Nachzug W6).
   */
  duration?: number | null
  /**
   * «Verfügbar» (WR-M42): Bestand minus Reservierung der anderen Zeilen (`usp_ORDE_GetOrderDetail.sql:81`).
   * Kommt mit GET `tasks/{id}` (Nachzug W6); fehlt er, zeigt die Maske einen Strich.
   */
  available?: number | null
}

/** Etappe mit Zeilen (`WmsTaskDto`); die Seriennummern je Zeile zeigt die Maske nicht (C-097). */
export interface WmsTaskDto {
  task: WmsTaskView
  lines: { line: WmsTaskLineView; serialNumbers: string[] }[]
}

/** Eingabe einer Kundenartikel-Zeile (`WmsLineInputDto`). */
export interface WmsLineInput {
  itemId: string
  quantity: number
  lineTypeNumber: number
  room: string
  unitPrice: number
  duration: number | null
}

/** Änderung einer Zeile (`WmsLineChangeDto`): ohne `lineId` neu, mit `lineId` ändern bzw. mit `remove` entfernen. */
export interface WmsLineChange {
  lineId: string | null
  line: WmsLineInput | null
  remove: boolean
}

/** Grenzen wie `WmsValues.RoomMaxLength` und `WmsOrderLimits.MaxLineChanges`. */
export const wmsOrderLimits = { roomMaxLength: 200, maxLineChanges: 500 } as const

/**
 * Auftragsarten der Kundenartikel-Zeilen (Liste 1087 des WMS). Der Server bietet die Liste nicht als Route an;
 * die drei Arten von XS:Lager stehen hier fest (`APP/Enums/OrderType.cs:5-6`, Entwurf 2.7).
 */
export const wmsLineTypeOptions: readonly { number: number; name: string }[] = [
  { number: wmsLineTypes.issue, name: 'Lieferung/Auslagern' },
  { number: wmsLineTypes.receipt, name: 'Rücknahme/Einlagern' },
  { number: wmsLineTypes.deliveryNoteOnly, name: 'LN' },
]

/** Text einer Auftragsart; unbekannte als «Art ‹n›». */
export function lineTypeName(number: number): string {
  return wmsLineTypeOptions.find((entry) => entry.number === number)?.name ?? `Art ${number}`
}

/** Text des Bearbeitungsstands am Scanner für die Kopfzeile des Reiters «Möbel». */
export function scannerStateText(task: WmsTaskView, lines: readonly WmsTaskLineView[]): string {
  if (task.lockedByName !== null) {
    const direction = task.lockedDirection === 1 ? 'Auslagern' : task.lockedDirection === 2 ? 'Einlagern' : ''
    return `in Bearbeitung${direction === '' ? '' : ` (${direction})`} von ${task.lockedByName}`
  }
  if (lines.length > 0 && lines.every((line) => line.state >= wmsProcessingStates.completed)) {
    return 'abgeschlossen'
  }
  return lines.some((line) => line.state === wmsProcessingStates.inProgress) ? 'in Bearbeitung' : 'offen'
}

export const wmsOrderQueryKey = ['warehouse', 'wms', 'orders'] as const

export const wmsTaskQueryKey = (taskId: string) => [...wmsOrderQueryKey, 'task', taskId] as const

/** Zwischenspeicher je Etappe: Gehört sie zu einem Lagerauftrag? (Der Rahmen fragt beim Wechsel der Etappe.) */
const wmsTaskCache = new Map<string, Promise<boolean>>()

export const wmsOrderApi = {
  /** Etappe mit Kundenartikel-Zeilen; `null`, wenn die Etappe zu keinem Lagerauftrag gehört (404). */
  task: async (taskId: string): Promise<WmsTaskDto | null> => {
    try {
      return await api<WmsTaskDto>(`/warehouse/wms/tasks/${taskId}`)
    } catch (failure) {
      if (failure instanceof ApiError && failure.status === 404) {
        return null
      }
      throw failure
    }
  },

  /** Zeilen ändern, anlegen oder entfernen (WR-50); der Server prüft Stand, Sperre und Lieferung. */
  saveLines: (taskId: string, changes: WmsLineChange[]) => api<void>(`/warehouse/wms/tasks/${taskId}/lines`, { method: 'PUT', body: { changes } }),

  /**
   * Gehört die Etappe zu einem Lagerauftrag (WR-M40, WR-M47)? Einmal je Etappe gefragt und gemerkt; ohne
   * Leserecht oder bei einem Fehler gilt «nein» (der Reiter bleibt weg, die Maske arbeitet weiter).
   */
  isWmsTask: (taskId: string): Promise<boolean> => {
    const known = wmsTaskCache.get(taskId)
    if (known !== undefined) {
      return known
    }
    const pending = wmsOrderApi.task(taskId).then(
      (task) => task !== null,
      () => {
        // Nicht merken: Beim nächsten Wechsel der Etappe wird wieder gefragt.
        wmsTaskCache.delete(taskId)
        return false
      },
    )
    wmsTaskCache.set(taskId, pending)
    return pending
  },
}
