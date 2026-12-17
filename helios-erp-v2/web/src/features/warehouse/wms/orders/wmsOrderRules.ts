import { formatOrderNumber } from '../../../../lib/orderNumber'
import type { DossierOption } from '../../../project/dossiers/dossierApi'
import { formatWmsQuantity, parseWmsDecimal } from '../shared/wmsFormat'
import { type WmsLineInput, wmsOrderLimits, type WmsTaskLineView } from './wmsOrderApi'

// Reine Regeln des Reiters «Möbel» und der «Auftrag Schnellerfassung» (Entwurf Teil 2 4.5 WR-M30 bis WR-M35,
// 4.6 WR-M40 bis WR-M46), ohne React: Speichern einer Zeile, Spalte «Verfügbar», Dossierauswahl und der Bereich,
// in dem der Auftrag entsteht. Die Regeln selbst prüft der Server (Paket WA).

/** Eingaben einer Möbel-Zeile als Text der Felder. */
export interface FurnitureDraft {
  quantity: string
  unitPrice: string
  room: string
  lineTypeNumber: number
}

/** Höchste Menge bzw. höchster Preis im Feld (der Server prüft genauer). */
export const furnitureMaxValue = 999_999_999

export const furnitureDraftOf = (line: WmsTaskLineView): FurnitureDraft => ({
  quantity: String(line.quantity),
  unitPrice: line.unitPrice.toFixed(2),
  room: line.room,
  lineTypeNumber: line.lineTypeNumber,
})

/** Ergebnis beim Verlassen der Zeile bzw. mit der Eingabetaste. */
export type FurnitureCommit = { kind: 'unchanged' } | { kind: 'invalid'; message: string } | { kind: 'save'; input: WmsLineInput }

const sameInput = (left: WmsLineInput, right: WmsLineInput) =>
  left.itemId === right.itemId &&
  left.quantity === right.quantity &&
  left.lineTypeNumber === right.lineTypeNumber &&
  left.room === right.room &&
  left.unitPrice === right.unitPrice &&
  left.duration === right.duration

/**
 * Was mit den Eingaben einer Zeile geschieht: Ungültiges wird genannt; gespeichert wird nur, was sich gegenüber der
 * Zeile geändert hat und nicht schon unterwegs ist (`sent`: die letzte, noch nicht bestätigte Speicherung der Zeile;
 * Wechsel der Auswahl und danach Verlassen der Zeile speichern so nur einmal). Die Dauer, die das Portal gesetzt hat
 * (decHRPeriod), geht unverändert zurück, denn `WmsOrderLine.Apply` übernimmt die Dauer der Eingabe.
 */
export function furnitureCommit(line: WmsTaskLineView, draft: FurnitureDraft, sent?: WmsLineInput): FurnitureCommit {
  const quantity = parseWmsDecimal(draft.quantity, furnitureMaxValue, 2)
  const unitPrice = parseWmsDecimal(draft.unitPrice, furnitureMaxValue, 2)
  if (quantity === null || quantity <= 0) {
    return { kind: 'invalid', message: `${line.itemNumber}: Die Menge muss grösser als 0 sein, mit höchstens zwei Nachkommastellen.` }
  }
  if (unitPrice === null) {
    return { kind: 'invalid', message: `${line.itemNumber}: Der Preis ist eine Zahl ab 0 mit höchstens zwei Nachkommastellen.` }
  }
  const room = draft.room.trim().slice(0, wmsOrderLimits.roomMaxLength)
  if (quantity === line.quantity && unitPrice === line.unitPrice && room === line.room && draft.lineTypeNumber === line.lineTypeNumber) {
    return { kind: 'unchanged' }
  }
  const input: WmsLineInput = { itemId: line.itemId, quantity, lineTypeNumber: draft.lineTypeNumber, room, unitPrice, duration: line.duration ?? null }
  return sent !== undefined && sameInput(input, sent) ? { kind: 'unchanged' } : { kind: 'save', input }
}

/**
 * Zelle «Verfügbar» (WR-M42): der Wert des Servers (`GET tasks/{id}` liefert ihn seit dem Nachzug W6 für jede Zeile,
 * `WmsLineAvailability`); fehlt er trotzdem, ein Strich statt einer Zahl (nie die Summe der Fachhinweise).
 */
export function availableCell(line: Pick<WmsTaskLineView, 'available'>): { text: string; title: string } {
  return typeof line.available === 'number'
    ? { text: formatWmsQuantity(line.available), title: 'Bestand minus Reservierung der anderen Aufträge' }
    : { text: '–', title: 'Verfügbar (Bestand minus Reservierung der anderen Aufträge) fehlt in der Antwort des Servers.' }
}

/** Dossier der Auswahl mit dem Kunden des Dossiers (`DossierOptionDto.CustomerId`; `null` = Dossier ohne Kunde). */
export type DossierChoice = DossierOption & { customerId: string | null }

/**
 * Dossiers des Kunden des Lagerkunden in der Sparte (WR-M31). Die Auswahlroute grenzt schon nach Kunden-Id
 * (`customerId`) und Sparte (`branchId`, mit den Dossiers ohne Sparte) ein; hier zählen dieselbe Id (nie der Name:
 * ein umbenannter Kunde fehlte sonst, ein gleichnamiger fremder erschiene) und dieselbe Sparte noch einmal. Den
 * Kunden des Dossiers prüft der Server beim Anlegen noch einmal (Regel `wms.order.dossier_not_of_customer`,
 * `WmsOrderService.CheckDossierAsync`).
 */
export function offeredDossiers(
  options: readonly DossierChoice[],
  customer: { customerId: string },
  branchId: string,
): { offered: DossierChoice[]; hidden: number } {
  const offered = options.filter(
    (option) =>
      option.customerId !== null &&
      option.customerId === customer.customerId &&
      (branchId === '' || option.branchId === null || option.branchId === branchId),
  )
  return { offered, hidden: options.length - offered.length }
}

/**
 * Ob die Route mehr Dossiers kennt, als die Seite zeigt (`totalCount` über der Zahl der Treffer): dann der Hinweis
 * «Weitere Treffer – Suche eingrenzen», denn das Original listet alle, der Nachbau nur eine Seite.
 */
export function hasMoreDossiers(page: { items: readonly unknown[]; totalCount: number } | undefined): boolean {
  return page !== undefined && page.totalCount > page.items.length
}

/**
 * Bereich und Sparte, in denen der Auftrag entsteht: mit Dossier die des Dossiers, ohne Dossier die des Lagerkunden
 * (Monatsdossier nach Kern WR-55, `WmsOrderService.cs:146-150`). Bereich und Sparte der Maske grenzen nur die
 * Dossiersuche ein (Entwurf 6.1 `CreateWmsQuickOrder`); die Checklisten richten sich nach diesem Bereich.
 */
export function orderArea(
  dossier: Pick<DossierOption, 'departmentId' | 'branchId'> | null,
  client: { departmentId: string; branchId: string },
): { departmentId: string; branchId: string | null; isMonthDossier: boolean } {
  return dossier === null
    ? { departmentId: client.departmentId, branchId: client.branchId || null, isMonthDossier: true }
    : { departmentId: dossier.departmentId, branchId: dossier.branchId, isMonthDossier: false }
}

/**
 * Etappe als «300-00001-M1 Bezeichnung» (Auftragsnummer wie überall in Helios, Etappe wie die Buchungstexte R-L27 und
 * der Dialog «aus Auftrag übernehmen»); für den Dialog «Lieferschein WMS».
 */
export function wmsTaskLabel(task: { orderNumber: number; taskNumber: number; taskName: string }): string {
  const order = formatOrderNumber(task.orderNumber) || String(task.orderNumber)
  const name = task.taskName.trim()
  return `${order}-M${task.taskNumber}${name === '' ? '' : ` ${name}`}`
}
