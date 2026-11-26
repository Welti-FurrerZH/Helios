import type { PositionReportRow } from '../feedbackApi'
import { moneyText, numberText, parseAmount, taskLabel } from '../feedbackFormat'
import { amountOf } from './positionReportMath'

// Zeilen des Reiters «Auftragsdetail» (ohne React): Stand des Servers und Eingaben zu einer Zeile der
// Tabelle zusammenführen. Daraus ergeben sich «Gesamt» (RF-10), «ungespeichert» und was «Speichern»
// schreibt (RF-07: nur angehakte Zeilen).

/** Eingaben einer Zeile, solange sie nicht gespeichert sind. */
export interface RowEdit {
  checked?: boolean
  quantity?: string
  price?: string
}

/**
 * `saved`: gespeicherte Amortisationszeile (bleibt angehakt, RF-07); `proposal`: Vorschlag aus einer
 * Position (RF-02); `added`: Zusatzposition aus «Hinzufügen», noch nicht gespeichert (RF-08).
 */
export type RowKind = 'saved' | 'proposal' | 'added'

/** Spalten mit Eingabe: «Menge Amort.» und «Preis». */
export type CellColumn = 'q' | 'p'

/** Zeile der Tabelle: Stand des Servers und Eingaben zusammen. */
export interface ViewRow {
  key: string
  kind: RowKind
  row: PositionReportRow
  checked: boolean
  quantityText: string
  priceText: string
  /** `null` = die Eingabe ist keine gültige Zahl. */
  quantity: number | null
  unitPrice: number | null
  amount: number | null
  /** Wird beim nächsten «Speichern» geschrieben. */
  changed: boolean
}

/** Schlüssel einer Zeile des Servers: gespeicherte nach Id, Vorschläge nach Position. */
export const keyOf = (row: PositionReportRow, index: number): string => (row.id !== null ? `s:${row.id}` : row.positionId !== null ? `p:${row.positionId}` : `x:${index}`)

export const kindOf = (row: PositionReportRow): RowKind => (row.id !== null ? 'saved' : 'proposal')

export function viewOf(key: string, kind: RowKind, row: PositionReportRow, edit: RowEdit | undefined): ViewRow {
  const quantityText = edit?.quantity ?? numberText(row.amortizedQuantity)
  const priceText = edit?.price ?? moneyText(row.unitPrice)
  const parsedQuantity = parseAmount(quantityText)
  const parsedPrice = parseAmount(priceText)
  const quantity = parsedQuantity.valid ? parsedQuantity.value : null
  const unitPrice = parsedPrice.valid ? parsedPrice.value : null
  const checked = kind === 'proposal' ? (edit?.checked ?? false) : true
  return {
    key,
    kind,
    row,
    checked,
    quantityText,
    priceText,
    quantity,
    unitPrice,
    amount: quantity !== null && unitPrice !== null ? amountOf(quantity, unitPrice) : null,
    changed: kind === 'added' ? true : kind === 'proposal' ? checked : quantity !== row.amortizedQuantity || unitPrice !== row.unitPrice,
  }
}

/** Eingabe eines Felds in einheitlicher Schreibweise; eine ungültige Eingabe bleibt, wie sie ist. */
export function tidyText(view: ViewRow, column: CellColumn): string {
  if (column === 'q') {
    return view.quantity === null ? view.quantityText : numberText(view.quantity)
  }
  return view.unitPrice === null ? view.priceText : moneyText(view.unitPrice)
}

/** Benennt eine Zeile in Meldungen und für Vorlesehilfen: «300-00001-M2 4711». */
export const rowLabel = (row: PositionReportRow): string => `${taskLabel(row.orderNumber, row.taskNumber)} ${row.itemNumber || row.itemName}`.trim()
