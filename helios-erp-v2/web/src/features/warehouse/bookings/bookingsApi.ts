import { api } from '../../../lib/api'
import { type LocationOption, type PageOf, structureApi } from '../structure/structureApi'

// Aufrufe des Reiters «Artikel-Lagerung» (Entwurf «Lager» 8.4 «L3», 8.5; Server:
// `WarehouseBookingsController`, `api/v1/warehouse/bookings`). Rechte und Sichtbereich prüft der Server.

/** Unterreiter: 1 einlagern, 2 auslagern, 3 umlagern (wie `BookingMode`). */
export type BookingMode = 1 | 2 | 3

/** Recht zum Buchen. */
export const bookingPermissions = { edit: 'warehouse.stock.edit' } as const

/** Titel der Unterreiter und der Knöpfe «Aktion» (wie das Original). */
export const bookingModeTitles: Record<BookingMode, string> = {
  1: 'Artikel einlagern',
  2: 'Artikel auslagern',
  3: 'Artikel umlagern',
}

/** Höchstens so viele Zeilen je Buchung (wie `BookingLimits.MaxLines`). */
export const maxBookingLines = 200

/** Valuta höchstens so viele Tage zurück (wie `BookingLimits.MaxValueDateDaysBack`). */
export const valueDateDaysBack = 366

/** Valuta höchstens so viele Tage voraus (wie `BookingLimits.MaxValueDateDaysAhead`). */
export const valueDateDaysAhead = 31

/** Datum heute ± Tage als `JJJJ-MM-TT` (Ortszeit), für die Grenzen des Felds «Valuta». */
export function isoDateFromToday(days: number): string {
  const date = new Date()
  date.setDate(date.getDate() + days)
  const month = String(date.getMonth() + 1).padStart(2, '0')
  const day = String(date.getDate()).padStart(2, '0')
  return `${date.getFullYear()}-${month}-${day}`
}

/** Längste Beschreibung (wie `WarehouseValues.MovementTextMaxLength`). */
export const descriptionMaxLength = 1000

/** Eine Zeile der Buchung, wie der Server sie erwartet. */
export interface BookingLineInput {
  lineNumber: number
  itemId: string
  quantity: number
  sourceLocationId: string | null
  targetLocationId: string | null
  description: string
  orderId: string | null
  taskId: string | null
  positionId: string | null
}

export interface BookStockInput {
  bookingId: string
  mode: BookingMode
  /** ISO-Datum; leer = heute. Beim Umlagern gilt der Buchungstag. */
  valueDate: string | null
  /** «Mietartikel Rücknahme» (nur Einlagern). */
  isReturn: boolean
  lines: BookingLineInput[]
}

/** Fehler einer Zeile; nicht leer = nichts gebucht. */
export interface BookingIssue {
  lineNumber: number
  rule: string
  message: string
}

export interface StockBookingResult {
  bookingId: string
  movementCount: number
  issues: BookingIssue[]
  warnings: string[]
  orderSynced: boolean
  movementIds: string[]
}

/** Etappe im Dialog «aus Auftrag übernehmen». */
export interface IssueTask {
  taskId: string
  dossierNumber: number | null
  orderNumber: number
  taskNumber: number
  dateFrom: string
  customerName: string
}

/** Vorgeschlagene Zeile («aus Auftrag übernehmen», «Artikel einlagern»). */
export interface BookingLineProposal {
  itemId: string
  quantity: number
  sourceLocationId: string | null
  targetLocationId: string | null
  /** Spalte «Bestellung»: «Auftragsnummer-M‹Etappe›». */
  orderTaskText: string
  orderId: string | null
  taskId: string | null
  positionId: string | null
  itemNumber: string
  itemName: string
  sourcePath: string
  targetPath: string
}

export interface ReturnProposal {
  taskId: string
  isReturnTask: boolean
  lines: BookingLineProposal[]
  notes: string[]
}

/** Eintrag der Artikelauswahl (Ausschnitt von `ItemOptionDto`). */
export interface BookingItemOption {
  id: string
  number: string
  name: string
  groupId: string | null
  categoryId: string | null
}

export interface BookingItemSearch {
  search?: string
  groupId?: string
  categoryId?: string
}

/** Seitengrösse der Etappen im Dialog «aus Auftrag übernehmen». */
export const issueTaskPageSize = 50

/** Höchstens so viele Einträge in den Auswahllisten Artikel und Ziel. */
export const optionPageSize = 100

export const bookingsQueryKey = ['warehouse', 'bookings'] as const

export const itemSourcesQueryKey = (itemId: string) => [...bookingsQueryKey, 'item-sources', itemId] as const

export const issueTasksQueryKey = (search: string, page: number) => [...bookingsQueryKey, 'issue-tasks', search, page] as const

export const bookingItemsQueryKey = (search: BookingItemSearch) =>
  [...bookingsQueryKey, 'items', search.search ?? '', search.groupId ?? null, search.categoryId ?? null] as const

export const bookingTargetsQueryKey = (search: string) => [...bookingsQueryKey, 'targets', search] as const

const base = '/warehouse/bookings'

function query(values: Record<string, string | number | undefined>): string {
  const parameters = new URLSearchParams()
  for (const [name, value] of Object.entries(values)) {
    if (value !== undefined && value !== '') {
      parameters.set(name, String(value))
    }
  }
  return parameters.toString()
}

export const bookingsApi = {
  /** Bucht alle Zeilen oder keine; dieselbe `bookingId` noch einmal liefert das erste Ergebnis (R-L35). */
  book: (input: BookStockInput) => api<StockBookingResult>(base, { method: 'POST', body: input }),

  /** Orte mit Bestand des Artikels im Sichtbereich, Pfad mit Menge (R-L10, R-L21). */
  itemSources: (itemId: string) => api<LocationOption[]>(`${base}/item-sources?${query({ itemId })}`),

  /** Etappen zum Auslagern im Bereich des Benutzers (R-L27). */
  issueTasks: (search: string, page: number) =>
    api<PageOf<IssueTask>>(`${base}/issue-tasks?${query({ search: search.trim(), page, pageSize: issueTaskPageSize })}`),

  /** Zeilen der gewählten Etappe mit Quelle nach R-L32. */
  issueLines: (taskId: string) => api<BookingLineProposal[]>(`${base}/issue-tasks/${taskId}/lines`),

  /** Vorschlag der Rücknahme (R-L31) mit Ziel nach R-L32. */
  returnLines: (orderNumber: number, taskNumber: number) =>
    api<ReturnProposal>(`${base}/return-lines?${query({ orderNumber, taskNumber })}`),

  /** Artikel der Auswahl, eingeschränkt nach Gruppe und Kategorie (nur Anmeldung nötig). */
  items: (search: BookingItemSearch) =>
    api<PageOf<BookingItemOption>>(
      `/item/items/options?${query({
        search: search.search?.trim(),
        groupId: search.groupId,
        categoryId: search.categoryId,
        pageSize: optionPageSize,
      })}`,
    ),

  /** Fächer, Container und Liftvans im Sichtbereich als Ziel (R-L21). */
  targets: (search: string) => structureApi.options({ kinds: [4, 5, 6], search: search.trim(), pageSize: optionPageSize }),
}

/** Auftragsnummer aus der Eingabe: «150-00123» oder «15000123»; sonst `null`. */
export function parseOrderNumber(text: string): number | null {
  const digits = text.replace(/[\s-]/g, '')
  if (!/^\d{1,9}$/.test(digits)) {
    return null
  }
  const value = Number(digits)
  return value > 0 ? value : null
}

/** Menge aus der Eingabe (Komma oder Punkt); sonst `null`. */
export function parseQuantity(text: string): number | null {
  const normalised = text.trim().replace(/'/g, '').replace(',', '.')
  if (normalised === '' || !/^-?\d+(\.\d+)?$/.test(normalised)) {
    return null
  }
  return Number(normalised)
}

/** Vorbelegte Beschreibung nach R-L25: «‹Reiter›: ‹Datum Zeit›, ‹Benutzer›». */
export function defaultDescription(mode: BookingMode, at: Date, userName: string): string {
  const two = (value: number) => String(value).padStart(2, '0')
  const stamp = `${two(at.getDate())}.${two(at.getMonth() + 1)}.${at.getFullYear()} ${two(at.getHours())}:${two(at.getMinutes())}:${two(at.getSeconds())}`
  return `${bookingModeTitles[mode]}: ${stamp}, ${userName.trim()}`.replace(/[ ,]+$/, '').slice(0, descriptionMaxLength)
}
