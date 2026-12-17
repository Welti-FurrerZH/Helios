// Schreibweisen der WMS-Masken (Teil 2): Zustandstexte der Seriennummern (WR-M17), Buchstaben der
// Auftragsarten (Liste 1087), Mengen, Beträge und Masse in Schweizer Schreibweise.

/**
 * Zustandstexte der Seriennummern, einheitlich mit Teil 1 (`SerialRules`, Sprache «de»): 0 «erfasst»,
 * 1 und 2 «eingelagert», 3 «bei Kunde», 4 «entsorgt», 5 «wieder eingelagert», 6 «verkauft», 7 «Umlagerung».
 */
export const serialStateTexts: readonly string[] = ['erfasst', 'eingelagert', 'eingelagert', 'bei Kunde', 'entsorgt', 'wieder eingelagert', 'verkauft', 'Umlagerung']

/** Zustand einer Seriennummer als Text; ein unbekannter Zustand als «Zustand ‹n›». */
export function serialStateText(state: number): string {
  return serialStateTexts[state] ?? `Zustand ${state}`
}

/** Zustand «bei Kunde» (ausgelagert auf Auftrag). */
export const serialStateIssued = 3

/** Feste Auftragsarten der Kundenartikel-Zeilen (Liste 1087 des WMS): 1 Auslagern/Lieferung, 2 Einlagern/Rücknahme. */
export const wmsLineTypes = { issue: 1, receipt: 2, deliveryNoteOnly: 6 } as const

/** Buchstabe einer Auftragsart im Lieferschein (WR-M52): erster Buchstabe des Texts gross, Art 6 = «LN». */
export function lineTypeLetter(number: number, name: string): string {
  if (number === wmsLineTypes.deliveryNoteOnly) {
    return 'LN'
  }
  const first = name.trim().charAt(0)
  return first === '' ? String(number) : first.toLocaleUpperCase('de-CH')
}

const quantityFormat = new Intl.NumberFormat('de-CH', { maximumFractionDigits: 2 })
const moneyFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Menge oder Mass, z. B. «1’250.5»; höchstens zwei Nachkommastellen. */
export function formatWmsQuantity(value: number): string {
  return quantityFormat.format(value)
}

/** Betrag mit zwei Nachkommastellen, z. B. «1’250.50». */
export function formatWmsMoney(value: number): string {
  return moneyFormat.format(value)
}

/** Zahl für ein Eingabefeld: leer bei 0, sonst ohne Tausendertrennzeichen. */
export function decimalInputText(value: number | null | undefined): string {
  return value === null || value === undefined || value === 0 ? '' : String(value)
}

/**
 * Liest eine Zahl ab 0 aus einem Eingabefeld (Punkt oder Komma, Hochkomma als Tausendertrennzeichen),
 * höchstens `scale` Nachkommastellen und höchstens `max`. Leer = 0. `null`, wenn der Text keine
 * solche Zahl ist.
 */
export function parseWmsDecimal(text: string, max: number, scale = 2): number | null {
  const clean = text.trim().replace(/['’\s]/g, '').replace(',', '.')
  if (clean === '') {
    return 0
  }
  const pattern = scale > 0 ? new RegExp(`^\\d+(\\.\\d{1,${scale}})?$`) : /^\d+$/
  if (!pattern.test(clean)) {
    return null
  }
  const value = Number(clean)
  return Number.isFinite(value) && value <= max ? value : null
}

/** Ganze Zahl aus einem Eingabefeld; leer = `null`, keine ganze Zahl = `undefined`. */
export function parseWmsInteger(text: string): number | null | undefined {
  const clean = text.trim().replace(/['’\s]/g, '')
  if (clean === '') {
    return null
  }
  if (!/^-?\d{1,9}$/.test(clean)) {
    return undefined
  }
  return Number(clean)
}

/** Lagerkunde in Auswahllisten: «Kürzel – Name (Nr.)», fehlende Teile weggelassen. */
export function wmsClientLabel(client: { number: number; abbreviation: string; name: string }): string {
  const head = [client.abbreviation.trim(), client.name.trim()].filter((part) => part !== '').join(' – ')
  return client.number > 0 ? `${head || '(ohne Namen)'} (${client.number})` : head || '(ohne Namen)'
}

/** Gemeinsamer Anfang der Abfrageschlüssel aller WMS-Masken. */
export const wmsQueryRoot = ['warehouse', 'wms'] as const
