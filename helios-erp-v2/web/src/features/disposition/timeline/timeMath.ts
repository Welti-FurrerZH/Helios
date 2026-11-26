// Reine Funktionen der Zeitachse (Entwurf Disposition 8.4): Umrechnung Zeit ↔ Pixel, Einrasten,
// Zeitfenster eines Balkens, Verschieben und Dehnen, Rechnen mit Tagen. Ohne React und ohne Zugriff
// auf den Browser, damit sie sich ohne Oberfläche prüfen lassen. Gemeinsam für Tafel und Planung.

/** Zoomstufen der Zeitachse in Minuten je Schritt (Original: 15 und 30 Minuten, 1, 3, 6 und 12 Stunden). */
export type TimeUnit = 15 | 30 | 60 | 180 | 360 | 720

/** Massstab der Zeitachse: Minuten je Schritt und Breite eines Schritts in Pixeln. */
export interface TimeScale {
  unitMinutes: TimeUnit
  pxPerUnit: number
}

export const timeUnits: readonly TimeUnit[] = [15, 30, 60, 180, 360, 720]

export const minutesPerDay = 1440

/** Grundraster der Tafel (Scheduling.resolved.xml:16): Zeiten rasten auf 15 Minuten ein. */
export const gridStepMinutes = 15

/** Vorgabebreite eines Schritts je Zoomstufe; breiter wird er nur, um die Spalte zu füllen. */
const basePxPerUnit: Record<TimeUnit, number> = { 15: 12, 30: 12, 60: 16, 180: 30, 360: 48, 720: 72 }

export const isTimeUnit = (value: number): value is TimeUnit => (timeUnits as readonly number[]).includes(value)

/** Nächste gültige Zoomstufe zu einer beliebigen Zahl (z. B. aus gespeicherten Einstellungen). */
export function nearestTimeUnit(value: number): TimeUnit {
  let best: TimeUnit = 30
  for (const unit of timeUnits) {
    if (Math.abs(unit - value) < Math.abs(best - value)) {
      best = unit
    }
  }
  return best
}

/**
 * Massstab zu einer Zoomstufe. `minDayWidth` ist die Breite, die ein Tag mindestens einnehmen soll
 * (die sichtbare Zeitspalte): Grobe Stufen füllen damit die Spalte, feine rollen waagrecht.
 */
export function scaleFor(unitMinutes: TimeUnit, minDayWidth = 0): TimeScale {
  const unitsPerDay = minutesPerDay / unitMinutes
  const fitted = minDayWidth > 0 ? minDayWidth / unitsPerDay : 0
  return { unitMinutes, pxPerUnit: Math.max(basePxPerUnit[unitMinutes], Math.floor(fitted * 100) / 100) }
}

/** Feinere bzw. gröbere Zoomstufe; an den Enden bleibt die Stufe. */
export function zoomedUnit(unit: TimeUnit, direction: 'in' | 'out'): TimeUnit {
  const index = timeUnits.indexOf(unit)
  const next = timeUnits[direction === 'in' ? index - 1 : index + 1]
  return next ?? unit
}

/** Abstand vom Tagesbeginn in Pixeln. */
export function minutesToX(minutes: number, scale: TimeScale): number {
  return (minutes / scale.unitMinutes) * scale.pxPerUnit
}

/** Minuten zu einem Abstand in Pixeln (nicht eingerastet). */
export function xToMinutes(x: number, scale: TimeScale): number {
  return scale.pxPerUnit <= 0 ? 0 : (x / scale.pxPerUnit) * scale.unitMinutes
}

/** Breite eines ganzen Tages in Pixeln. */
export function dayWidthOf(scale: TimeScale): number {
  return minutesToX(minutesPerDay, scale)
}

/** Rastet Minuten auf das Raster ein (Vorgabe 15 Minuten). */
export function snapMinutes(minutes: number, step: number = gridStepMinutes): number {
  return step <= 0 ? Math.round(minutes) : Math.round(minutes / step) * step
}

export const clamp = (value: number, min: number, max: number): number => Math.min(max, Math.max(min, value))

/** «HH:mm» oder «HH:mm:ss» als Minuten seit Mitternacht; `null` ohne oder mit unlesbarer Zeit. */
export function parseTime(value: string | null | undefined): number | null {
  if (value === null || value === undefined) {
    return null
  }
  const match = /^(\d{1,2}):(\d{2})/.exec(value)
  if (match === null) {
    return null
  }
  const hours = Number(match[1])
  const minutes = Number(match[2])
  return hours > 24 || minutes > 59 ? null : Math.min(hours * 60 + minutes, minutesPerDay)
}

const two = (value: number): string => String(value).padStart(2, '0')

/** Minuten seit Mitternacht als «HH:mm» (24:00 bleibt «24:00», nur für die Anzeige). */
export function formatMinutes(minutes: number): string {
  const whole = clamp(Math.round(minutes), 0, minutesPerDay)
  return `${two(Math.floor(whole / 60))}:${two(whole % 60)}`
}

/** Minuten seit Mitternacht als Zeit der API «HH:mm:ss»; höchstens 23:59. */
export function minutesToApiTime(minutes: number): string {
  const whole = clamp(Math.round(minutes), 0, minutesPerDay - 1)
  return `${two(Math.floor(whole / 60))}:${two(whole % 60)}:00`
}

/** Zeit der API als «HH:mm» für Anzeige und Eingabefeld; leer ohne Zeit. */
export const shortTime = (value: string | null | undefined): string => (value === null || value === undefined ? '' : value.slice(0, 5))

/** Eingabe «HH:mm» als Zeit der API; `null` bei leerem Feld. */
export const inputToApiTime = (value: string): string | null => (value === '' ? null : `${value.slice(0, 5)}:00`)

/** Zeitfenster in Minuten seit Mitternacht; `end` liegt nach `start`. */
export interface MinuteWindow {
  start: number
  end: number
}

export const wholeDay: MinuteWindow = { start: 0, end: minutesPerDay }

/**
 * Zeitfenster aus «von» und «bis». Ohne beide Zeiten gilt der ganze Tag (`wholeDayIfEmpty`, Regel R-21)
 * oder es gibt kein Fenster. Fehlt nur «bis» oder liegt es nicht nach «von» (über Mitternacht), reicht
 * das Fenster bis zum Tagesende; fehlt nur «von», beginnt es um Mitternacht.
 */
export function windowOf(from: string | null | undefined, to: string | null | undefined, wholeDayIfEmpty = false): MinuteWindow | null {
  const start = parseTime(from)
  const end = parseTime(to)
  if (start === null && end === null) {
    return wholeDayIfEmpty ? wholeDay : null
  }
  const first = Math.min(start ?? 0, minutesPerDay - 1)
  const last = end === null || end <= first ? minutesPerDay : end
  return { start: first, end: last }
}

/** Verschiebt ein Fenster um `delta` Minuten (eingerastet); die Dauer bleibt, das Fenster bleibt im Tag. */
export function moveWindow(window: MinuteWindow, delta: number, step: number = gridStepMinutes): MinuteWindow {
  const duration = window.end - window.start
  const start = clamp(snapMinutes(window.start + delta, step), 0, Math.max(0, minutesPerDay - duration))
  return { start, end: start + duration }
}

/** Dehnt ein Fenster an einem Ende um `delta` Minuten (eingerastet); es bleibt mindestens einen Schritt lang. */
export function resizeWindow(window: MinuteWindow, edge: 'start' | 'end', delta: number, step: number = gridStepMinutes): MinuteWindow {
  const least = Math.max(step, 1)
  if (edge === 'start') {
    return { start: clamp(snapMinutes(window.start + delta, step), 0, Math.max(0, window.end - least)), end: window.end }
  }
  return { start: window.start, end: clamp(snapMinutes(window.end + delta, step), Math.min(minutesPerDay, window.start + least), minutesPerDay) }
}

/** Verschiebt eine Zeit der API um `delta` Minuten; `null` bleibt `null`. Das Ergebnis bleibt im Tag. */
export function shiftApiTime(value: string | null, delta: number): string | null {
  const minutes = parseTime(value)
  return minutes === null ? null : minutesToApiTime(clamp(minutes + delta, 0, minutesPerDay - 1))
}

/** «07:00–12:30» zu einem Fenster; ein offenes Ende (24:00) steht als «…». */
export function formatWindow(window: MinuteWindow): string {
  return `${formatMinutes(window.start)}–${window.end >= minutesPerDay ? '…' : formatMinutes(window.end)}`
}

// ---------------------------------------------------------------------------------------------
// Tage (ISO-Datum «JJJJ-MM-TT»; gerechnet in UTC, damit die Sommerzeit keinen Tag verschiebt)
// ---------------------------------------------------------------------------------------------

const dayMs = 86_400_000

function utcOf(isoDate: string): number {
  const [year, month, day] = isoDate.split('-').map(Number)
  return Date.UTC(year ?? 1970, (month ?? 1) - 1, day ?? 1)
}

function isoOf(utc: number): string {
  const date = new Date(utc)
  return `${date.getUTCFullYear()}-${two(date.getUTCMonth() + 1)}-${two(date.getUTCDate())}`
}

export const isIsoDate = (value: unknown): value is string => typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value)

export function addDays(isoDate: string, days: number): string {
  return isoOf(utcOf(isoDate) + days * dayMs)
}

/** Ganze Tage von `from` bis `to` (negativ, wenn `to` früher liegt). */
export function diffDays(from: string, to: string): number {
  return Math.round((utcOf(to) - utcOf(from)) / dayMs)
}

/** Wochentag: 0 Sonntag … 6 Samstag. */
export function weekdayOf(isoDate: string): number {
  return new Date(utcOf(isoDate)).getUTCDay()
}

/** Montag der Woche, in der der Tag liegt. */
export function startOfWeek(isoDate: string): string {
  return addDays(isoDate, -((weekdayOf(isoDate) + 6) % 7))
}

/** Die `count` Tage ab `from`. */
export function datesFrom(from: string, count: number): string[] {
  return Array.from({ length: Math.max(0, count) }, (_, index) => addDays(from, index))
}

const weekdayNames = ['So', 'Mo', 'Di', 'Mi', 'Do', 'Fr', 'Sa'] as const

/** «Mo 23.11.» */
export function formatDayShort(isoDate: string): string {
  const [, month, day] = isoDate.split('-')
  return `${weekdayNames[weekdayOf(isoDate)] ?? ''} ${day ?? ''}.${month ?? ''}.`
}

/** Schneiden sich zwei Zeiträume aus ganzen Tagen (Grenzen eingeschlossen)? */
export function dateRangesOverlap(aFrom: string, aTo: string, bFrom: string, bTo: string): boolean {
  return aFrom <= bTo && bFrom <= aTo
}

/** Abstand der beschrifteten Striche der Achse in Minuten, so dass Beschriftungen mindestens `minGap` Pixel auseinander stehen. */
export function tickMinutesFor(scale: TimeScale, minGap = 44): number {
  for (const candidate of [15, 30, 60, 120, 180, 360, 720]) {
    if (minutesToX(candidate, scale) >= minGap) {
      return candidate
    }
  }
  return minutesPerDay
}
