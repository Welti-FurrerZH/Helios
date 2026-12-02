import { formatOrderNumber } from '../../../lib/orderNumber'

// Schreibweisen der Lagerstruktur: Mengen und Masse mit höchstens zwei Nachkommastellen, Datum
// «TT.MM.JJJJ» in Ortszeit, Aufträge in der Schreibweise des Auftrags.

const quantityFormat = new Intl.NumberFormat('de-CH', { maximumFractionDigits: 2 })
const measureFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
const dateFormat = new Intl.DateTimeFormat('de-CH', { day: '2-digit', month: '2-digit', year: 'numeric' })

/** Menge, z. B. «1’250.5». */
export function formatQuantity(value: number): string {
  return quantityFormat.format(value)
}

/** Mass oder Volumen mit zwei Nachkommastellen, z. B. «6.06». */
export function formatMeasure(value: number): string {
  return measureFormat.format(value)
}

/** ISO-Zeitpunkt als Datum «TT.MM.JJJJ»; leer ohne Wert. */
export function formatStoredSince(value: string | null): string {
  if (!value) {
    return ''
  }
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? '' : dateFormat.format(date)
}

/** Aufträge, mit Komma verbunden. */
export function formatOrders(values: readonly number[]): string {
  return values
    .map((value) => formatOrderNumber(value))
    .filter((text) => text !== '')
    .join(', ')
}

/**
 * Liest eine Zahl aus einem Eingabefeld (Punkt oder Komma, Hochkomma als Tausendertrennzeichen);
 * leer = 0. `null`, wenn der Text keine Zahl ab 0 mit höchstens zwei Nachkommastellen ist oder das
 * Höchstmass überschreitet.
 */
export function parseMeasure(text: string, max: number): number | null {
  const clean = text.trim().replace(/['’\s]/g, '').replace(',', '.')
  if (clean === '') {
    return 0
  }
  if (!/^\d+(\.\d{1,2})?$/.test(clean)) {
    return null
  }
  const value = Number(clean)
  return Number.isFinite(value) && value <= max ? value : null
}

/** Mass für ein Eingabefeld: leer bei 0. */
export function measureText(value: number): string {
  return value === 0 ? '' : String(value)
}
