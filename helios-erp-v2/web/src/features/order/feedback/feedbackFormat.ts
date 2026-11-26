import { formatDate } from '../../../lib/format'
import { formatOrderNumber } from '../../../lib/orderNumber'

// Reine Hilfen der Maske «Auftragsdetail rückmelden» (ohne React, ohne Aufrufe): Nummern, Daten und
// Zahlen lesen und schreiben. Eingaben werden grosszügig gelesen («300-1», «25.11», «251126»), damit
// sich Mengen, Daten und Zeiten ohne Maus erfassen lassen.

/** Ergebnis einer gelesenen Eingabe: leer ist gültig (`value` = `null`). */
export interface Parsed<T> {
  valid: boolean
  value: T | null
}

const invalid = { valid: false, value: null } as const
const empty = { valid: true, value: null } as const

const intMax = 2_147_483_647
const orderBlock = 100_000

/** Grösste Menge, Stundenzahl, Kilometerzahl und grösster Preis (Entwurf 5.3, RF-31). */
export const feedbackNumberMax = 99_999_999.99

/** Auftragsnummer: «300-00001», «300-1» oder «30000001». */
export function parseOrderNumber(text: string): Parsed<number> {
  const trimmed = text.trim()
  if (trimmed === '') {
    return empty
  }
  const split = /^(\d{1,4})\s*-\s*(\d{1,5})$/.exec(trimmed)
  const value = split !== null ? Number(split[1]) * orderBlock + Number(split[2]) : /^\d{1,10}$/.test(trimmed) ? Number(trimmed) : Number.NaN
  return Number.isInteger(value) && value > 0 && value <= intMax ? { valid: true, value } : invalid
}

/** Etappennummer («-M»): ganze Zahl ab 1. */
export function parseTaskNumber(text: string): Parsed<number> {
  const trimmed = text.trim().replace(/^-?\s*M\s*/i, '')
  if (trimmed === '') {
    return empty
  }
  const value = /^\d{1,5}$/.test(trimmed) ? Number(trimmed) : Number.NaN
  return Number.isInteger(value) && value > 0 ? { valid: true, value } : invalid
}

/** Dossiernummer mit oder ohne Punkte: «226.11.04.003» oder «2261104003». */
export function parseDossierNumber(text: string): Parsed<number> {
  const trimmed = text.trim().replace(/[.\s]/g, '')
  if (trimmed === '') {
    return empty
  }
  const value = /^\d{1,15}$/.test(trimmed) ? Number(trimmed) : Number.NaN
  return Number.isSafeInteger(value) && value > 0 ? { valid: true, value } : invalid
}

/** Zerlegt die Schreibweise einer Etappe «300-00001-M2» in Auftrag und Etappe; sonst `null`. */
export function splitTaskLabel(text: string): { order: string; task: string } | null {
  const match = /^(\d{1,4}\s*-\s*\d{1,5}|\d{1,10})\s*-?\s*M\s*(\d{1,5})$/i.exec(text.trim())
  return match !== null && match[1] !== undefined && match[2] !== undefined ? { order: match[1], task: match[2] } : null
}

/** Schreibweise einer Etappe wie im Original: «300-00001-M2». */
export function taskLabel(orderNumber: number | null | undefined, taskNumber: number | null | undefined): string {
  const order = formatOrderNumber(orderNumber)
  return taskNumber === null || taskNumber === undefined || taskNumber <= 0 ? order : `${order}-M${taskNumber}`
}

const pad = (value: number): string => String(value).padStart(2, '0')

function isoOf(year: number, month: number, day: number): string | null {
  if (year < 1900 || year > 2999 || month < 1 || month > 12 || day < 1 || day > 31) {
    return null
  }
  const date = new Date(Date.UTC(year, month - 1, day))
  return date.getUTCFullYear() === year && date.getUTCMonth() === month - 1 && date.getUTCDate() === day ? `${year}-${pad(month)}-${pad(day)}` : null
}

const fullYear = (text: string | undefined, fallback: number): number => (text === undefined || text === '' ? fallback : text.length <= 2 ? 2000 + Number(text) : Number(text))

/**
 * Datum aus einer Eingabe: «25.11.2026», «25.11.26», «25.11», «25», «251126», «25112026», «2511» oder
 * «2026-11-25». Fehlen Jahr oder Monat, gelten die des Bezugstags. Ergebnis «JJJJ-MM-TT».
 */
export function parseDateText(text: string, reference: Date = new Date()): Parsed<string> {
  const trimmed = text.trim()
  if (trimmed === '') {
    return empty
  }
  const year = reference.getFullYear()
  const month = reference.getMonth() + 1
  let iso: string | null = null
  const isoMatch = /^(\d{4})-(\d{1,2})-(\d{1,2})$/.exec(trimmed)
  const dotted = /^(\d{1,2})[./](\d{1,2})(?:[./](\d{2}|\d{4})?)?$/.exec(trimmed)
  if (isoMatch !== null) {
    iso = isoOf(Number(isoMatch[1]), Number(isoMatch[2]), Number(isoMatch[3]))
  } else if (dotted !== null) {
    iso = isoOf(fullYear(dotted[3], year), Number(dotted[2]), Number(dotted[1]))
  } else if (/^\d{1,2}$/.test(trimmed)) {
    iso = isoOf(year, month, Number(trimmed))
  } else if (/^\d{4}$/.test(trimmed)) {
    iso = isoOf(year, Number(trimmed.slice(2)), Number(trimmed.slice(0, 2)))
  } else if (/^\d{6}$/.test(trimmed) || /^\d{8}$/.test(trimmed)) {
    iso = isoOf(fullYear(trimmed.slice(4), year), Number(trimmed.slice(2, 4)), Number(trimmed.slice(0, 2)))
  }
  return iso === null ? invalid : { valid: true, value: iso }
}

/** ISO-Datum als «TT.MM.JJJJ»; ohne Datum leer. */
export const dateText = (iso: string | null | undefined): string => (iso === null || iso === undefined || iso === '' ? '' : formatDate(iso))

const quantityFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 0, maximumFractionDigits: 2 })
const amountFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Menge, Stunden oder Kilometer zur Anzeige: Hochkomma, höchstens zwei Stellen («1'250.5»). */
export const formatQuantity = (value: number): string => quantityFormat.format(value)

/** Betrag zur Anzeige: Hochkomma und zwei Stellen («1'234.50»). */
export const formatMoney = (value: number): string => amountFormat.format(value)

/** Zahl für ein Eingabefeld: ohne Tausendertrennung, höchstens zwei Stellen, ohne unnötige Nullen. */
export const numberText = (value: number): string => String(Math.round(value * 100) / 100)

/** Betrag für ein Eingabefeld: immer zwei Stellen. */
export const moneyText = (value: number): string => (Math.round(value * 100) / 100).toFixed(2)

/**
 * Liest Menge, Stunden, Kilometer oder Preis: Hochkomma und Leerzeichen fallen weg, Komma gilt als
 * Punkt; höchstens zwei Stellen, von 0 bis `feedbackNumberMax`. Leer gilt als 0.
 */
export function parseAmount(text: string): Parsed<number> {
  const cleaned = text.trim().replace(/[’'\s]/g, '').replace(',', '.')
  if (cleaned === '') {
    return { valid: true, value: 0 }
  }
  if (!/^\d+(\.\d{0,2})?$|^\.\d{1,2}$/.test(cleaned)) {
    return invalid
  }
  const value = Number(cleaned)
  return Number.isFinite(value) && value >= 0 && value <= feedbackNumberMax ? { valid: true, value } : invalid
}
