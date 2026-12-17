import type { BookingMode } from '../../bookings/bookingsApi'
import type { WmsDeskGroup, WmsDeskItem, WmsDeskLineInput, WmsDeskLineProposal } from './wmsDeskApi'
import { deskLimits } from './wmsDeskApi'

// Reine Regeln der Handbuchung der Kundenartikel (Entwurf Teil 2 4.8 WR-M76 bis WR-M79, 8.6), ohne
// React: Eingabe der Seriennummern zerlegen, doppelte Nummern finden, Zeilen zusammenführen, Mengen je
// Artikel zählen, Zeilen vor dem Senden prüfen und in die Eingabe des Servers umsetzen. Die Regeln der
// Buchung selbst prüft der Server (Kern WR-90 bis WR-99); hier steht nur, was die Maske vorab zeigt.

/** Ort einer Zeile (Quelle oder Ziel) mit Anzeige (Platzcode, sonst Pfad). */
export interface DeskPlace {
  id: string
  label: string
}

/** Eine Zeile der Liste. */
export interface DeskLine {
  key: string
  item: WmsDeskItem
  /** Menge als Text; bei Artikeln mit Seriennummern die Anzahl der Nummern. */
  quantity: string
  serialNumbers: string[]
  source: DeskPlace | null
  target: DeskPlace | null
  description: string
  /** Zeile der Etappe, aus der die Zeile vorgeschlagen wurde; sonst `null`. */
  taskLineId: string | null
  /** Warnungen der Vorprüfung (z. B. «war entsorgt»); bleiben an der Zeile sichtbar. */
  warnings?: string[]
  /** Nummern, die das System nicht kennt und die mit «neue Seriennummern erfassen» neu erfasst werden. */
  unknownSerials?: string[]
}

/** Trennt die Eingabe an Zeilenende, Tabulator, Strichpunkt und Komma; Leerzeichen am Rand und leere Einträge fallen weg. */
export function splitSerialText(text: string): string[] {
  return text
    .split(/[\r\n\t;,]+/)
    .map((entry) => entry.trim())
    .filter((entry) => entry !== '')
}

/** Vergleich der Seriennummern wie die Auflösung auf dem Server: ohne Gross/Klein. */
export const serialKey = (number: string) => number.trim().toLocaleUpperCase('de-CH')

/**
 * Nummern, die mehr als einmal vorkommen (in einer Zeile oder über mehrere Zeilen): Schlüssel ist die
 * Nummer (Grossschreibung), Wert die Plätze der Zeilen ab 0 (eine Zeile mehrfach, wenn sie die Nummer mehrfach trägt).
 */
export function duplicateSerials(lines: readonly DeskLine[]): Map<string, number[]> {
  const seen = new Map<string, number[]>()
  lines.forEach((line, index) => {
    for (const number of line.serialNumbers) {
      const key = serialKey(number)
      seen.set(key, [...(seen.get(key) ?? []), index])
    }
  })
  return new Map([...seen].filter(([, places]) => places.length > 1))
}

/** Doppelte Nummern innerhalb einer Liste (Grossschreibung). */
export function duplicatesIn(numbers: readonly string[]): Set<string> {
  const seen = new Set<string>()
  const twice = new Set<string>()
  for (const number of numbers) {
    const key = serialKey(number)
    if (seen.has(key)) {
      twice.add(key)
    }
    seen.add(key)
  }
  return twice
}

/** Nummern je einmal, in der Reihenfolge der Eingabe (erste Schreibweise gilt; P-07). */
export function uniqueSerials(numbers: readonly string[]): string[] {
  return unionSerials(numbers, [])
}

/** Vereinigt Nummern ohne Doppel (erste Schreibweise gilt). */
export function unionSerials(first: readonly string[], second: readonly string[]): string[] {
  const keys = new Set<string>()
  const result: string[] = []
  for (const number of [...first, ...second]) {
    const key = serialKey(number)
    if (!keys.has(key)) {
      keys.add(key)
      result.push(number)
    }
  }
  return result
}

/** Menge aus der Eingabe: grösser als 0, höchstens zwei Nachkommastellen (Hochkomma als Tausendertrennzeichen); sonst `null`. */
export function parseDeskQuantity(text: string): number | null {
  const clean = text.trim().replace(/['’\s]/g, '').replace(',', '.')
  if (!/^\d+(\.\d{1,2})?$/.test(clean)) {
    return null
  }
  const value = Number(clean)
  return Number.isFinite(value) && value > 0 ? value : null
}

/** Menge einer Zeile: Anzahl der Seriennummern bzw. die getippte Menge (0, wenn ungültig). */
export function lineQuantity(line: DeskLine): number {
  return line.item.hasSerialNumbers ? line.serialNumbers.length : (parseDeskQuantity(line.quantity) ?? 0)
}

/** Dieselbe Zeile im Sinne von WR-M76: gleicher Artikel und gleiches Fach (umlagern: gleiches Fachpaar). */
function samePlace(left: DeskLine, right: DeskLine): boolean {
  return left.item.itemId === right.item.itemId && (left.source?.id ?? null) === (right.source?.id ?? null) && (left.target?.id ?? null) === (right.target?.id ?? null)
}

/** Summe zweier Mengen als Text mit höchstens zwei Nachkommastellen. */
function addQuantities(left: string, right: string): string {
  const sum = (parseDeskQuantity(left) ?? 0) + (parseDeskQuantity(right) ?? 0)
  return String(Math.round(sum * 100) / 100)
}

/**
 * Legt eine Zeile in die Liste (WR-M76): Gibt es schon eine Zeile desselben Artikels am selben Fach
 * (umlagern: Fachpaar), ergänzt die neue sie – Seriennummern vereinigt, Mengen addiert; sonst kommt sie hinten an.
 */
export function mergeLine(lines: readonly DeskLine[], line: DeskLine): DeskLine[] {
  const index = lines.findIndex((existing) => samePlace(existing, line))
  if (index < 0) {
    return [...lines, line]
  }
  return lines.map((existing, position) => {
    if (position !== index) {
      return existing
    }
    const serialNumbers = unionSerials(existing.serialNumbers, line.serialNumbers)
    return {
      ...existing,
      serialNumbers,
      quantity: existing.item.hasSerialNumbers ? String(serialNumbers.length) : addQuantities(existing.quantity, line.quantity),
      taskLineId: existing.taskLineId ?? line.taskLineId,
      warnings: [...new Set([...(existing.warnings ?? []), ...(line.warnings ?? [])])],
      unknownSerials: unionSerials(existing.unknownSerials ?? [], line.unknownSerials ?? []),
    }
  })
}

/** Gewählte Menge je Artikel über alle Zeilen (WR-M78: «‹gewählt› von ‹offen›»). */
export function chosenByItem(lines: readonly DeskLine[]): Map<string, number> {
  const result = new Map<string, number>()
  for (const line of lines) {
    result.set(line.item.itemId, Math.round(((result.get(line.item.itemId) ?? 0) + lineQuantity(line)) * 100) / 100)
  }
  return result
}

/** Offene Menge je Artikel einer Etappe. */
export function openByItem(proposals: readonly WmsDeskLineProposal[]): Map<string, number> {
  const result = new Map<string, number>()
  for (const proposal of proposals) {
    result.set(proposal.itemId, Math.round(((result.get(proposal.itemId) ?? 0) + proposal.openQuantity) * 100) / 100)
  }
  return result
}

/**
 * Zeilen der Etappe, die ohne oder mit kleinerer Lieferung bleiben (Rückfrage vor dem Buchen, 4.8): die
 * gewählte Menge eines Artikels füllt seine Zeilen der Reihe nach.
 */
export function shortTaskLines(proposals: readonly WmsDeskLineProposal[], chosen: ReadonlyMap<string, number>): number {
  const remaining = new Map(chosen)
  let short = 0
  for (const proposal of proposals) {
    const available = remaining.get(proposal.itemId) ?? 0
    const taken = Math.min(available, proposal.openQuantity)
    remaining.set(proposal.itemId, available - taken)
    if (taken < proposal.openQuantity) {
      short++
    }
  }
  return short
}

const needsSource = (mode: BookingMode) => mode !== 1
const needsTarget = (mode: BookingMode) => mode !== 2

/** Fehler einer Zeile, wie die Maske ihn vor dem Senden sieht; `null` = vollständig. */
export function lineProblem(line: DeskLine, mode: BookingMode, hasTask: boolean): string | null {
  if (line.item.hasSerialNumbers) {
    if (line.serialNumbers.length === 0) {
      return hasTask ? 'Wählen Sie die Seriennummern (Spalte «Seriennr.»).' : 'Die Seriennummern fehlen.'
    }
  } else if (parseDeskQuantity(line.quantity) === null) {
    return 'Die Menge muss grösser als 0 sein, mit höchstens zwei Nachkommastellen.'
  }
  if (needsSource(mode) && line.source === null) {
    return 'Die Quelle fehlt.'
  }
  if (needsTarget(mode) && line.target === null) {
    return 'Das Ziel fehlt.'
  }
  if (mode === 3 && line.source !== null && line.source.id === line.target?.id) {
    return 'Quelle und Ziel müssen verschieden sein.'
  }
  const description = line.description.trim()
  if (description === '') {
    return 'Die Beschreibung fehlt.'
  }
  if (description.length > deskLimits.maxDescriptionLength) {
    return "Die Beschreibung hat höchstens 1'000 Zeichen."
  }
  return null
}

/** Anzahl aller Seriennummern der Liste. */
export function serialTotal(lines: readonly DeskLine[]): number {
  return lines.reduce((sum, line) => sum + line.serialNumbers.length, 0)
}

/**
 * Fehler der ganzen Liste (WR-M76, P-21): höchstens 200 Zeilen und 2'000 Seriennummern je Buchung, keine Nummer in
 * zwei Zeilen; `null` = in Ordnung. Gilt beim Hinzufügen, beim Übernehmen der Nummern einer Zeile und vor dem Buchen.
 */
export function listProblem(lines: readonly DeskLine[]): string | null {
  if (lines.length > deskLimits.maxLines) {
    return 'Eine Buchung hat höchstens 200 Zeilen.'
  }
  if (serialTotal(lines) > deskLimits.maxSerials) {
    return "Eine Buchung hat höchstens 2'000 Seriennummern."
  }
  const [first] = duplicateSerials(lines)
  if (first !== undefined) {
    const [number, places] = first
    const rows = [...new Set(places)].map((place) => place + 1)
    return rows.length === 1 ? `Seriennummer ${number} steht in Zeile ${rows[0]} doppelt.` : `Seriennummer ${number} steht in mehreren Zeilen (${rows.join(', ')}).`
  }
  return null
}

/** Eingabe des Servers; Zeilennummer = Platz in der Liste ab 1 (Meldungen kommen mit dieser Nummer zurück). */
export function toInput(lines: readonly DeskLine[]): WmsDeskLineInput[] {
  return lines.map((line, index) => ({
    lineNumber: index + 1,
    itemId: line.item.itemId,
    quantity: lineQuantity(line),
    serialNumbers: line.item.hasSerialNumbers ? [...line.serialNumbers] : null,
    sourceLocationId: line.source?.id ?? null,
    targetLocationId: line.target?.id ?? null,
    description: line.description.trim(),
  }))
}

/** Menge in Schweizer Schreibweise ohne unnötige Nachkommastellen. */
export function formatDeskQuantity(value: number): string {
  return new Intl.NumberFormat('de-CH', { maximumFractionDigits: 2 }).format(value)
}

/** Meldung nach dem Buchen (4.8): «‹n› Seriennummern, Menge ‹m› gebucht.» */
export function bookedText(serialCount: number, quantity: number): string {
  return `${formatDeskQuantity(serialCount)} Seriennummern, Menge ${formatDeskQuantity(quantity)} gebucht.`
}

/** Meldung, wenn mehr als offen gewählt ist (4.8): «‹Artikel›: ‹gewählt› gewählt, offen sind ‹offen›.» */
export function overOpenText(itemLabel: string, chosen: number, open: number): string {
  return `${itemLabel}: ${formatDeskQuantity(chosen)} gewählt, offen sind ${formatDeskQuantity(open)}.`
}

/**
 * Einträge der Auswahl «Artikelgruppe» in der Reihenfolge des Servers (Reihenfolge, Name); ohne Namen die Nummer, ohne
 * beides «(ohne Namen)».
 */
export function deskGroupOptions(groups: readonly WmsDeskGroup[]): { id: string; name: string }[] {
  return groups.map((group) => ({ id: group.groupId, name: group.name.trim() || group.number.trim() || '(ohne Namen)' }))
}

/** Anzeige eines Kundenartikels: «Nummer Bezeichnung». */
export function itemLabel(item: Pick<WmsDeskItem, 'number' | 'name'>): string {
  return `${item.number} ${item.name}`.trim()
}

/** Kundenartikel aus einer vorgeschlagenen Zeile (die Auswahl liefert dort nur Nummer, Name und das Kennzeichen «SN»). */
export function itemOfProposal(proposal: WmsDeskLineProposal, clientId: string): WmsDeskItem {
  return {
    itemId: proposal.itemId,
    clientId,
    number: proposal.itemNumber,
    name: proposal.itemName,
    groupId: null,
    groupName: '',
    hasSerialNumbers: proposal.hasSerialNumbers,
    hasAssetNumber: false,
    stock: 0,
    reserved: 0,
  }
}
