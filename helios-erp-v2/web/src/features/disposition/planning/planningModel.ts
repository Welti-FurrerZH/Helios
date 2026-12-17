import { formatDate } from '../../../lib/format'
import { formatOrderNumber } from '../../../lib/orderNumber'
import { formatDossierNumber } from '../../project/dossiers/dossierApi'
import { type PlanningRun, type PlanningTask, planningScheduledStatus } from '../api/planningApi'
import { type MinuteWindow, type TimeScale, datesFrom, diffDays, formatDayShort, minutesPerDay, parseTime, shortTime, weekdayOf } from '../timeline'

// Reine Hilfen der Maske «Planung»: Tage, Zeiten, Masse der Zeitachse, Farbstufen, Texte.
// Nichts hier rechnet Mengen – die Restmenge kommt fertig vom Server (Entwurf Disposition 5.8).

// ---- Tage, Zeiten, Zeitachse ----------------------------------------------------------------------
// Umrechnung Zeit ↔ Pixel und das Rechnen mit Tagen stammen aus der gemeinsamen Zeitachse von Tafel
// und Planung (`timeline/timeMath.ts`).

const weekdayLong = ['Sonntag', 'Montag', 'Dienstag', 'Mittwoch', 'Donnerstag', 'Freitag', 'Samstag'] as const
const monthLong = ['Januar', 'Februar', 'März', 'April', 'Mai', 'Juni', 'Juli', 'August', 'September', 'Oktober', 'November', 'Dezember'] as const

/** Alle Tage von `from` bis `to`, beide eingeschlossen. */
export function daysOfRange(from: string, to: string): string[] {
  return datesFrom(from, diffDays(from, to) + 1)
}

/** Kopf einer Tagesspalte: «Do 26.11.2026», in schmalen Spalten «Do 26.11.». */
export function formatDayHeader(isoDate: string, narrow: boolean): string {
  return narrow ? formatDayShort(isoDate) : `${formatDayShort(isoDate).slice(0, 2)} ${formatDate(isoDate)}`
}

/** Langes Datum wie im Original (Zeilenkopf der Ressourcen-Übersicht), z. B. «Donnerstag, 26. November 2026». */
export function formatDayLong(isoDate: string): string {
  const [year, month, day] = isoDate.split('-').map(Number)
  return `${weekdayLong[weekdayOf(isoDate)] ?? ''}, ${day ?? ''}. ${monthLong[(month ?? 1) - 1] ?? ''} ${year ?? ''}`
}

/** Samstag oder Sonntag. */
export function isWeekend(isoDate: string): boolean {
  const weekday = weekdayOf(isoDate)
  return weekday === 0 || weekday === 6
}

/** Menge ohne unnötige Nachkommastellen, z. B. «3» oder «2.5». */
export function formatQuantity(value: number): string {
  return Number.isInteger(value) ? String(value) : String(Math.round(value * 100) / 100)
}

/** Raster der Zeitachse in Minuten (Menü «Ansicht» des Originals: 15 Minuten, 30 Minuten, 1 Stunde, 3 Stunden). */
export type PlanningUnit = 15 | 30 | 60 | 180

export const planningUnits: readonly { value: PlanningUnit; label: string }[] = [
  { value: 15, label: '15 Minuten' },
  { value: 30, label: '30 Minuten' },
  { value: 60, label: '1 Stunde' },
  { value: 180, label: '3 Stunden' },
]

export function toPlanningUnit(minutes: number): PlanningUnit {
  return minutes === 15 || minutes === 30 || minutes === 60 || minutes === 180 ? minutes : 180
}

/**
 * Massstab der Planung: ein Rasterschritt ist immer 12 px breit, ein Tag damit 1152, 576, 288 oder
 * 96 px (wie im Original) – so bleiben bei drei Stunden je Schritt auch viele Tage überblickbar.
 */
export function planningScale(unit: PlanningUnit): TimeScale {
  return { unitMinutes: unit, pxPerUnit: 12 }
}

// ---- Etappen ------------------------------------------------------------------------------------

/**
 * Balken einer Etappe: die Depot-Zeit, ohne Depot-Zeit die Kundenzeit (R-02). Ohne Ende oder mit
 * einem Ende vor dem Beginn reicht der Balken bis zum Tagesende.
 */
export function taskWindow(task: PlanningTask): MinuteWindow | null {
  const depot = parseTime(task.depotTimeFrom)
  const start = depot ?? parseTime(task.customerTimeFrom)
  if (start === null) {
    return null
  }
  const end = depot !== null ? parseTime(task.depotTimeTo) : parseTime(task.customerTimeTo)
  return { start, end: end === null || end <= start ? minutesPerDay : end }
}

/** Letzter Tag der Etappe. */
export const taskLastDay = (task: PlanningTask): string => (task.dateTo !== null && task.dateTo > task.dateFrom ? task.dateTo : task.dateFrom)

/** Disponiert (gesperrt oder Status ab 25): Farbe «Disponiert»; sonst «Tagesauftrag» (Original: Status bis 24). */
export const isTaskScheduled = (task: PlanningTask): boolean => task.isLocked || task.status >= planningScheduledStatus

/** Zeilenkopf wie im Original: «Nr.-A1, Kunde (Priorität), Empfänger». */
export function taskRowHeader(task: PlanningTask): string {
  const customer = task.customerName === '' ? '' : `${task.customerName}${task.customerPriority > 0 ? ` (${task.customerPriority})` : ''}`
  const recipient = task.recipientName !== '' && task.recipientName !== task.customerName ? task.recipientName : ''
  return [`${formatOrderNumber(task.orderNumber)}-A${task.taskNumber}`, customer, recipient].filter((part) => part !== '').join(', ')
}

/** Bedarf in einer Zeile: «2 Zügelmann, 1 Lastwagen» oder «keine Ressourcen» (im Original «keine Resourcen»). */
export function taskDemandText(task: PlanningTask, functionName: (id: string | null) => string): string {
  const parts = task.demand
    .filter((entry) => entry.quantity !== 0)
    .map((entry) => `${formatQuantity(entry.quantity)} ${entry.functionName || functionName(entry.functionId) || (entry.kind === 2 ? 'Fahrzeug' : 'Funktion')}`)
  return parts.length === 0 ? 'keine Ressourcen' : parts.join(', ')
}

const addressLine = (address: PlanningTask['addresses'][number]): string => {
  const who = [address.company, address.name].filter((part) => part !== '').join(' ')
  const where = [address.street, [address.zip, address.city].filter((part) => part !== '').join(' ')].filter((part) => part !== '').join(', ')
  return `${address.kind === 1 ? 'Ladeadresse' : 'Abladeadresse'}: ${[who, where].filter((part) => part !== '').join(', ')}`
}

/**
 * Hinweis zu einer Etappe (Zeilenkopf und Balken), Aufbau wie im Original: Datum und Zeiten, Dossier,
 * Adressen, Bedarf, Texte der Etappe, Zuteilungen.
 */
export function taskTooltip(task: PlanningTask, functionName: (id: string | null) => string): string {
  const lines: string[] = []
  const dates = task.dateTo !== null && task.dateTo !== task.dateFrom ? `${formatDate(task.dateFrom)} - ${formatDate(task.dateTo)}` : formatDate(task.dateFrom)
  const depot = task.depotTimeFrom !== null ? `, Depot: ${shortTime(task.depotTimeFrom)} - ${shortTime(task.depotTimeTo)}` : ''
  const customer = task.customerTimeFrom !== null ? `, Kunde: ${shortTime(task.customerTimeFrom)} - ${shortTime(task.customerTimeTo)}` : ''
  lines.push(taskRowHeader(task), `${dates}${depot}${customer}`)
  const title = [task.name, task.orderTitle].filter((part) => part !== '').join(' – ')
  if (title !== '') {
    lines.push(title)
  }
  if (task.dossierNumber !== null) {
    lines.push(`Dossier-Nr.: ${formatDossierNumber(task.dossierNumber)}`)
  }
  if (task.customerReference !== '') {
    lines.push(`Referenz-Nr.: ${task.customerReference}`)
  }
  if (task.copiedFromLabel !== '') {
    lines.push(task.copiedFromLabel)
  }
  lines.push(...task.addresses.map(addressLine))
  lines.push('', taskDemandText(task, functionName))
  const texts: [string, string][] = [
    ['Dispo Bemerkungen', task.dispoRemarks],
    ['Volumen', task.volume],
    ['Schwercolis', task.heavyItems],
    ['Hilfsmaterial', task.auxiliaryMaterial],
    ['De/Montagen', task.assembly],
    ['Verpackung', task.packing],
    ['Instruktionen', task.instructions],
  ]
  const filled = texts.filter(([, text]) => text.trim() !== '')
  if (filled.length > 0) {
    lines.push('', ...filled.map(([label, text]) => `${label}: ${text.trim()}`))
  }
  const assigned = task.assignments.filter((assignment) => !assignment.isWish)
  if (assigned.length > 0) {
    lines.push(
      '',
      ...assigned.map((assignment) => {
        const role = functionName(assignment.functionId)
        return role === '' ? assignment.resourceName : `${role}: ${assignment.resourceName}`
      }),
    )
  }
  return lines.join('\n')
}

// ---- Farben (nur benannte Werte der Gestaltungsgrundlage) -----------------------------------------

/** Balken einer Etappe: «Tagesauftrag» grün, «Disponiert» in der Markenfarbe (Legende des Originals: grün, blau). */
export const taskBarClass = (scheduled: boolean): string => (scheduled ? 'border-brand-600 bg-brand-400/60' : 'border-success bg-success/35')

/** Farbstufen der Restmenge, 1 (≥ 11) bis 7 (unter −10): von grün über gelb nach rot (R-32). */
const bandClasses: Record<number, string> = {
  1: 'bg-success',
  2: 'bg-success/60',
  3: 'bg-success/30',
  4: 'bg-warning/35',
  5: 'bg-warning/80',
  6: 'bg-danger/55',
  7: 'bg-danger',
}

export const bandClass = (band: number): string => bandClasses[band] ?? 'bg-surface-muted'

/** Schrift auf dem Farbband: hell auf den beiden kräftigen Stufen, sonst die Textfarbe. */
export const bandTextClass = (band: number): string => (band === 1 || band === 7 ? 'text-ink-on-color' : 'text-ink')

/** Legende «Ressource»: Texte des Originals mit der Stufe, die sie bedeuten. */
export const bandLegend: readonly { band: number; label: string; title: string }[] = [
  { band: 1, label: '> 10', title: 'Rest 11 und mehr' },
  { band: 2, label: '> 5', title: 'Rest 6 bis unter 11' },
  { band: 3, label: '> 0', title: 'Rest 1 bis unter 6' },
  { band: 4, label: '= 0', title: 'Rest 0 bis unter 1' },
  { band: 5, label: '< 0', title: 'Rest −5 bis unter 0' },
  { band: 6, label: '< 5', title: 'Rest −10 bis unter −5' },
  { band: 7, label: '< 10', title: 'Rest unter −10' },
]

/** Lage eines Abschnitts gleicher Restmenge in seiner Tagesspalte; ein Ende ab 23:59 ist das Tagesende. */
export function runWindow(run: PlanningRun): MinuteWindow {
  const start = parseTime(run.from) ?? 0
  const end = parseTime(run.to) ?? minutesPerDay
  return { start, end: end <= start || end >= minutesPerDay - 1 ? minutesPerDay : end }
}

// ---- Ressourcen-Übersicht -----------------------------------------------------------------------

/** Tagesabschnitte in der Reihenfolge des Originals (Nacht 00–06, Morgen 06–12, Nachmittag 12–18, Abend 18–24). */
export const dayParts = [
  { key: 'night', caption: 'Nacht', abbreviation: 'na' },
  { key: 'morning', caption: 'Morgen', abbreviation: 'vm' },
  { key: 'afternoon', caption: 'Nachmittag', abbreviation: 'nm' },
  { key: 'evening', caption: 'Abend', abbreviation: 'ab' },
] as const

/** Tönung der Spaltenköpfe der Übersicht (Legende «Übersicht»): Personen, Fahrzeuge, dazwischen die Funktionen. */
export const overviewColumnClass = (kind: 'persons' | 'function' | 'vehicles'): string =>
  kind === 'persons' ? 'bg-brand-50' : kind === 'vehicles' ? 'bg-info-soft' : 'bg-surface-muted'

// ---- Ansichtseinstellungen im Browser (Entwurf 3.1) -------------------------------------------------

/** Schalter des Menüs «Ansicht»; Vorgaben wie im Original (Legende aus, Überlappender Auftrag ein, Ausfälle aus). */
export interface PlanningSettings {
  legend: boolean
  untimed: boolean
  deductions: boolean
  resourceTimeStrip: boolean
}

export const defaultPlanningSettings: PlanningSettings = { legend: false, untimed: true, deductions: false, resourceTimeStrip: true }

const settingsKey = (userName: string) => `helios.disposition.planning.${userName}`

export function loadPlanningSettings(userName: string): PlanningSettings {
  try {
    const stored: unknown = JSON.parse(window.localStorage.getItem(settingsKey(userName)) ?? 'null')
    if (typeof stored !== 'object' || stored === null) {
      return defaultPlanningSettings
    }
    const record = stored as Record<string, unknown>
    const flag = (key: keyof PlanningSettings) => (typeof record[key] === 'boolean' ? record[key] : defaultPlanningSettings[key])
    return { legend: flag('legend'), untimed: flag('untimed'), deductions: flag('deductions'), resourceTimeStrip: flag('resourceTimeStrip') }
  } catch {
    return defaultPlanningSettings
  }
}

export function storePlanningSettings(userName: string, settings: PlanningSettings): void {
  try {
    window.localStorage.setItem(settingsKey(userName), JSON.stringify(settings))
  } catch {
    // Ohne Speicher im Browser gelten die Schalter bis zum Schliessen der Maske.
  }
}
