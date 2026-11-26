import { materialKinds, type PositionReportTask } from '../feedbackApi'

// Reine Rechnungen des Reiters «Auftragsdetail» (ohne React): Betrag einer Zeile, Summen, Vorgaben.
// Der Server rechnet beim Speichern verbindlich (RF-10); die Oberfläche rechnet beim Tippen mit.

/**
 * Gesamt = Menge Amort. × Preis, kaufmännisch auf zwei Stellen gerundet (RF-10; Server:
 * `AmortizationRules.Amount`). Gerechnet wird in ganzen Hundertsteln, damit 1.5 × 2.35 = 3.53 ergibt.
 */
export function amountOf(amortizedQuantity: number, unitPrice: number): number {
  if (!Number.isFinite(amortizedQuantity) || !Number.isFinite(unitPrice)) {
    return 0
  }
  // Menge und Preis in Hundertsteln; das Produkt steht in Zehntausendsteln.
  const product = BigInt(Math.round(amortizedQuantity * 100)) * BigInt(Math.round(unitPrice * 100))
  const negative = product < 0n
  const cents = ((negative ? -product : product) + 50n) / 100n
  const value = Number(cents) / 100
  return negative ? -value : value
}

/** Summe von Beträgen, in Rappen gerechnet (keine Rundungsreste aus der Gleitkommazahl). */
export function sumAmounts(amounts: readonly number[]): number {
  let cents = 0
  for (const amount of amounts) {
    cents += Math.round(amount * 100)
  }
  return cents / 100
}

/** Zusatz hinter dem Artikel wie im Original: «(V)» Verkauf, «(M)» Miete (Server: `AmortizationRules.TypeSuffix`). */
export function materialSuffix(groupTypeNumber: number): string {
  return groupTypeNumber === materialKinds.sale ? '(V)' : groupTypeNumber === materialKinds.rent ? '(M)' : ''
}

/**
 * Etappe einer Zusatzposition (RF-08): die der markierten Zeile, sonst die Etappe aus dem Kopf, sonst
 * die mit der kleinsten Nummer. `null`, wenn der Auftrag keine Etappe hat.
 */
export function defaultTaskId(tasks: readonly PositionReportTask[], selectedTaskId: string | null, headerTaskNumber: number | null): string | null {
  if (selectedTaskId !== null && tasks.some((task) => task.taskId === selectedTaskId)) {
    return selectedTaskId
  }
  const fromHeader = headerTaskNumber === null ? undefined : tasks.find((task) => task.taskNumber === headerTaskNumber)
  if (fromHeader !== undefined) {
    return fromHeader.taskId
  }
  let lowest: PositionReportTask | null = null
  for (const task of tasks) {
    if (lowest === null || task.taskNumber < lowest.taskNumber) {
      lowest = task
    }
  }
  return lowest?.taskId ?? null
}
