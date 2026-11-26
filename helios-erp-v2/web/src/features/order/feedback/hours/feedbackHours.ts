import { feedbackResourceKinds } from '../feedbackApi'
import type { Parsed } from '../feedbackFormat'

// Reine Rechnungen des Reiters «Arbeitszeiten» (ohne React): Zeiten lesen, Dauer aus von/bis und
// Pause, Summen, Regeln der Ist-Zeilen. Die verbindlichen Regeln liegen auf dem Server
// (`FeedbackHours`, `TaskReportRules`); hier stehen dieselben für Vorschlag und Vorprüfung.

const invalid = { valid: false, value: null } as const

const pad = (value: number): string => String(value).padStart(2, '0')

/**
 * Zeit aus einer Eingabe: «7», «07», «730», «0730», «7:30», «7.30», «7,30», «07:30:00». Ergebnis
 * «HH:mm»; leer ist gültig.
 */
export function parseTime(text: string): Parsed<string> {
  const trimmed = text.trim()
  if (trimmed === '') {
    return { valid: true, value: null }
  }
  let hours = Number.NaN
  let minutes = 0
  const separated = /^(\d{1,2})[:.,hH](\d{1,2})?(?::\d{1,2})?$/.exec(trimmed)
  if (separated !== null) {
    hours = Number(separated[1])
    minutes = separated[2] === undefined ? 0 : Number(separated[2])
  } else if (/^\d{1,2}$/.test(trimmed)) {
    hours = Number(trimmed)
  } else if (/^\d{3,4}$/.test(trimmed)) {
    hours = Number(trimmed.slice(0, -2))
    minutes = Number(trimmed.slice(-2))
  }
  return Number.isInteger(hours) && hours >= 0 && hours <= 23 && minutes >= 0 && minutes <= 59 ? { valid: true, value: `${pad(hours)}:${pad(minutes)}` } : invalid
}

/** Minuten seit Mitternacht einer Zeit «HH:mm»; `null` ohne lesbare Zeit. */
export function minutesOf(time: string | null): number | null {
  const match = time === null ? null : /^(\d{2}):(\d{2})/.exec(time)
  return match === null ? null : Number(match[1]) * 60 + Number(match[2])
}

/** Auf zwei Stellen, kaufmännisch. */
export const round2 = (value: number): number => Math.round((value + Number.EPSILON) * 100) / 100

/**
 * Dauer von «Zeit von» bis «Zeit bis» in Stunden auf zwei Stellen (RF-32; Server:
 * `FeedbackHours.Between`): liegt «bis» vor «von», geht die Arbeit über Mitternacht (+ 24).
 * 07:00–16:30 = 9.5; 22:00–02:00 = 4; 08:00–08:00 = 0.
 */
export function hoursBetween(from: string | null, to: string | null): number {
  const start = minutesOf(from)
  const end = minutesOf(to)
  if (start === null || end === null) {
    return 0
  }
  const minutes = end >= start ? end - start : end - start + 24 * 60
  return round2(minutes / 60)
}

/**
 * Stundenvorschlag, sobald «Zeit bis» feststeht und noch keine Stunden erfasst sind (RF-32): Dauer
 * von/bis abzüglich der Pause, nie unter 0. Stunden gelten als netto (RF-34); von Hand erfasste Zeilen
 * haben keine Pause, dort ist der Vorschlag die Dauer.
 */
export function suggestedHours(from: string | null, to: string | null, breakHours: number): number {
  return round2(Math.max(0, hoursBetween(from, to) - Math.max(0, breakHours)))
}

/** Eine Zeile zählt als Rückmeldung mit Stunden oder mit Kilometern (RF-33; Server: `TaskReportRules.CountsAsReported`). */
export const countsAsReported = (hoursWorked: number, kilometres: number): boolean => hoursWorked > 0 || kilometres > 0

/** Mitarbeiter oder Agenturmitarbeiter; sonst Fahrzeug. */
export const isPersonKind = (resourceKind: number): boolean => resourceKind === feedbackResourceKinds.employee || resourceKind === feedbackResourceKinds.agencyEmployee

/** Kilometer gibt es nur bei Fahrzeugen und Agenturfahrzeugen (RF-31; Server: `TaskReportRules.AllowsKilometres`). */
export const allowsKilometres = (resourceKind: number): boolean => !isPersonKind(resourceKind)

/** Summe von Stunden oder Kilometern, in Hundertsteln gerechnet. */
export function sumOf(values: readonly number[]): number {
  let hundredths = 0
  for (const value of values) {
    hundredths += Math.round(value * 100)
  }
  return hundredths / 100
}
