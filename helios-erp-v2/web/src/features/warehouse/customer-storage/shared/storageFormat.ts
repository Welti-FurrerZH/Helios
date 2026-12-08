import { ApiError } from '../../../../lib/api'

// Gemeinsames der drei Masken des Kundenlagers («Kundenlager», «Güter», «Kunden-Güter Buchungen
// korrigieren»; Entwurf Kundenlager 8.6): Rechte, Schreibweisen, Eingaben lesen. Rechte prüft der Server;
// die Masken blenden damit nur aus.

/** Rechte der drei Masken (Menükatalog, Entwurf 8.1). */
export const storagePermissions = {
  storageView: 'warehouse.customerstorage.view',
  storageEdit: 'warehouse.customerstorage.edit',
  goodsView: 'warehouse.goods.view',
  goodsEdit: 'warehouse.goods.edit',
  goodsDelete: 'warehouse.goods.delete',
  correctionsView: 'warehouse.goodscorrections.view',
  correctionsEdit: 'warehouse.goodscorrections.edit',
  /** Sieht alle Bereiche; sonst gilt auf dem Server stets der eigene Bereich (A-KL-12). */
  administrator: 'system.administrator',
} as const

/** Seite einer geblätterten Liste (`PagedResult`). */
export interface StoragePage<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

/** Verweis auf ein Gut mit der Versionsmarke, die die Maske gelesen hat (`GoodVersion`). */
export interface GoodVersion {
  goodId: string
  expectedVersion: number
}

/** Längen und Grenzen wie auf dem Server. */
export const storageLimits = {
  bookingText: 1000,
  searchText: 200,
  description: 1000,
  remarks: 4000,
  owner: 500,
  maxQuantity: 99_999_999.99,
  maxNewGoods: 1000,
  /** Güter je Aufruf «nach Id» und je Laden der Korrektur. */
  maxIds: 200,
} as const

export const messageOf = (failure: unknown): string => (failure instanceof ApiError ? failure.message : failure instanceof Error ? failure.message : 'Unerwarteter Fehler.')

export const isConflict = (failure: unknown): boolean => failure instanceof ApiError && failure.isConflict

/** Regel einer Fehlerantwort, falls der Server eine nennt. */
export function ruleOf(failure: unknown): string | undefined {
  return failure instanceof ApiError ? failure.details.find((detail) => detail.rule !== undefined)?.rule : undefined
}

// ---- Bewegungsarten -------------------------------------------------------------------------------

/** Typ einer Buchung auf die Lagermiete-Zeile (`RentMoveType`): im Kundenlager «Einlagerung» und «Auslagerung». */
export const lineMoveTypes = { storeIn: 1, remove: 2 } as const
export type LineMoveType = (typeof lineMoveTypes)[keyof typeof lineMoveTypes]

export const lineMoveTypeLabels: Record<LineMoveType, string> = { 1: 'Einlagerung', 2: 'Auslagerung' }

/** Bewegung eines Guts im Journal: 1 Einlagerung, 2 Auslagerung, 3 Umlagerung; übernommene Arten ohne Namen als Zahl. */
export function movementLabel(movement: number): string {
  switch (movement) {
    case 1:
      return 'Einlagerung'
    case 2:
      return 'Auslagerung'
    case 3:
      return 'Umlagerung'
    default:
      return `Typ ${movement}`
  }
}

// ---- Schreibweisen --------------------------------------------------------------------------------

const quantityFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Menge und Gewicht wie im Original mit zwei Nachkommastellen (`format:F`), Tausender mit Hochkomma. */
export function formatQuantity(value: number): string {
  return quantityFormat.format(value)
}

/** Zahl für ein Eingabefeld: ohne Tausenderzeichen, ohne überflüssige Nullen («1», «2.5»). */
export function quantityInputText(value: number): string {
  return String(Math.round(value * 100) / 100)
}

/** Zeitpunkt (ISO) als Datum «TT.MM.JJJJ» in Schweizer Zeit; leer ohne Angabe. */
export function formatInstantDate(instant: string | null | undefined): string {
  if (instant === null || instant === undefined || instant === '') {
    return ''
  }
  const date = new Date(instant)
  return Number.isNaN(date.getTime()) ? '' : date.toLocaleDateString('de-CH', { timeZone: 'Europe/Zurich', day: '2-digit', month: '2-digit', year: 'numeric' })
}

/** Zeitpunkt (ISO) als Zeit «HH:MM» in Schweizer Zeit. */
export function formatInstantTime(instant: string | null | undefined): string {
  if (instant === null || instant === undefined || instant === '') {
    return ''
  }
  const date = new Date(instant)
  return Number.isNaN(date.getTime()) ? '' : date.toLocaleTimeString('de-CH', { timeZone: 'Europe/Zurich', hour: '2-digit', minute: '2-digit' })
}

/** Etiketten-Nr. oder leer. */
export const labelText = (labelNumber: number | null): string => (labelNumber === null ? '' : String(labelNumber))

/** «Etiketten-Nr. – Beschreibung» für Meldungen und Rückfragen. */
export function goodCaption(good: { labelNumber: number | null; description: string }): string {
  const parts = [labelText(good.labelNumber), good.description.trim()].filter((part) => part !== '')
  return parts.length === 0 ? '(ohne Etiketten-Nr.)' : parts.join(' – ')
}

// ---- Eingaben lesen -------------------------------------------------------------------------------

const normaliseNumber = (text: string): string => text.trim().replace(/['’\s]/g, '').replace(',', '.')

/** Zahl ≥ 0 mit höchstens zwei Nachkommastellen; leer gilt als 0; unlesbar oder zu gross → `null`. */
export function parseDecimal(text: string): number | null {
  const normalised = normaliseNumber(text)
  if (normalised === '') {
    return 0
  }
  if (!/^\d+(\.\d{1,2})?$/.test(normalised)) {
    return null
  }
  const value = Number(normalised)
  return value <= storageLimits.maxQuantity ? value : null
}

/** Menge einer Buchung: grösser als 0, höchstens zwei Nachkommastellen; sonst `null`. */
export function parseBookingQuantity(text: string): number | null {
  const normalised = normaliseNumber(text)
  if (!/^\d+(\.\d{1,2})?$/.test(normalised)) {
    return null
  }
  const value = Number(normalised)
  return value > 0 && value <= storageLimits.maxQuantity ? value : null
}

/** Ganze Zahl grösser als 0 (Menge am Gut, Anzahl, Objekt-Nr.); leer → `undefined`; unlesbar → `null`. */
export function parsePositiveInteger(text: string): number | undefined | null {
  const normalised = normaliseNumber(text)
  if (normalised === '') {
    return undefined
  }
  if (!/^\d{1,9}$/.test(normalised)) {
    return null
  }
  const value = Number(normalised)
  return value > 0 ? value : null
}

/** Rechnungs-Nr.: Ziffern; leer → `undefined`; unlesbar → `null`. */
export function parseInvoiceNumber(text: string): number | undefined | null {
  const normalised = text.trim().replace(/[\s.'’]/g, '')
  if (normalised === '') {
    return undefined
  }
  return /^\d{1,15}$/.test(normalised) ? Number(normalised) : null
}

/** «300-00001» oder «30000001» → Zahl; leer → `undefined`; unlesbar → `null`. */
export function parseOrderNumber(text: string): number | undefined | null {
  const trimmed = text.trim()
  if (trimmed === '') {
    return undefined
  }
  const formatted = /^(\d{1,4})-(\d{1,5})$/.exec(trimmed)
  if (formatted) {
    return Number(formatted[1]) * 100_000 + Number(formatted[2])
  }
  return /^\d{1,9}$/.test(trimmed) ? Number(trimmed) : null
}

/** Enthält einer der Texte den Suchbegriff (ohne Gross-/Kleinschreibung)? Ein leerer Begriff passt immer. */
export function matchesTerm(term: string, texts: readonly (string | null | undefined)[]): boolean {
  const needle = term.trim().toLocaleLowerCase('de-CH')
  return needle === '' || texts.some((text) => (text ?? '').toLocaleLowerCase('de-CH').includes(needle))
}
