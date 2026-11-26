import { feedbackLimits, type TaskFeedback, type TaskReportResource, type TaskReportResourceInput } from '../feedbackApi'
import { dateText, numberText, parseAmount, parseDateText } from '../feedbackFormat'
import { allowsKilometres, countsAsReported, isPersonKind, parseTime, suggestedHours } from './feedbackHours'

// Eingaben des Reiters «Arbeitszeiten» je Etappe (ohne React): Zeilen aus der Antwort des Servers
// aufbauen, Felder übernehmen (mit Stundenvorschlag, RF-32), «ungespeichert» feststellen, vor dem
// Speichern prüfen (RF-31, RF-33, RF-36) und in die Zeilen des Befehls `SaveTaskReport` bringen.

/** Woher eine Zeile stammt: gespeichert, Vorschlag aus der Zuteilung (RF-25) oder von Hand («Neu», RF-30). */
export type RowSource = 'saved' | 'proposal' | 'new'

/** Eine Zeile, wie sie in der Tabelle steht: Daten, Zeiten und Zahlen als Text der Eingabefelder. */
export interface ResourceRowDraft {
  key: string
  source: RowSource
  id: string | null
  assignmentId: string | null
  resourceKind: number
  /** Leer, solange keine Ressource gewählt ist. */
  resourceId: string
  /** Leer = ohne Funktion. */
  functionId: string
  /** «TT.MM.JJJJ». */
  dateFrom: string
  dateTo: string
  /** «HH:mm». */
  timeFrom: string
  timeTo: string
  hours: string
  kilometres: string
  /** Pause in Stunden; nur Anzeige (RF-34). */
  breakHours: number
  isInvoiced: boolean
  isPayrollTransferred: boolean
  origin: number
}

/** Eingaben einer Etappe. */
export interface TaskDraft {
  description: string
  rows: ResourceRowDraft[]
}

/** Felder, die beim Verlassen oder mit Enter übernommen werden. */
export type RowField = 'dateFrom' | 'dateTo' | 'timeFrom' | 'timeTo' | 'hours' | 'kilometres'

function rowOfResource(resource: TaskReportResource, index: number): ResourceRowDraft {
  return {
    key: resource.id !== null ? `s:${resource.id}` : resource.assignmentId !== null ? `a:${resource.assignmentId}` : `p:${index}`,
    source: resource.id !== null ? 'saved' : 'proposal',
    id: resource.id,
    assignmentId: resource.assignmentId,
    resourceKind: resource.resourceKind,
    resourceId: resource.resourceId,
    functionId: resource.functionId ?? '',
    dateFrom: dateText(resource.dateFrom),
    dateTo: dateText(resource.dateTo),
    timeFrom: resource.timeFrom ?? '',
    timeTo: resource.timeTo ?? '',
    hours: numberText(resource.hoursWorked),
    kilometres: numberText(resource.kilometres),
    breakHours: resource.breakHours,
    isInvoiced: resource.isInvoiced,
    isPayrollTransferred: resource.isPayrollTransferred,
    origin: resource.origin,
  }
}

/** Eingaben einer Etappe im Stand des Servers: gespeicherte Zeilen, dahinter die Vorschläge. */
export function draftOfTask(task: TaskFeedback): TaskDraft {
  return { description: task.description, rows: task.resources.map(rowOfResource) }
}

/**
 * Neue Zeile von Hand (RF-30): Ressource und Funktion leer, Datum und Zeit der Etappe, Stunden 0,
 * Kilometer 0; die Art folgt dem Unterreiter.
 */
export function newRow(key: string, resourceKind: number, task: TaskFeedback): ResourceRowDraft {
  return {
    key,
    source: 'new',
    id: null,
    assignmentId: null,
    resourceKind,
    resourceId: '',
    functionId: '',
    dateFrom: dateText(task.dateFrom),
    dateTo: dateText(task.dateTo ?? task.dateFrom),
    timeFrom: task.timeFrom ?? '',
    timeTo: task.timeTo ?? '',
    hours: '0',
    kilometres: '0',
    breakHours: 0,
    isInvoiced: false,
    isPayrollTransferred: false,
    origin: 1,
  }
}

/** Warum eine Zeile nicht änderbar und nicht löschbar ist (RF-45); `null`, wenn sie es ist. */
export function rowLock(row: ResourceRowDraft): string | null {
  if (row.isInvoiced) {
    return 'Verrechnet: Die Zeile steht in einer Rechnung und ist nicht mehr änderbar.'
  }
  return row.isPayrollTransferred ? 'An den Lohn übertragen: Die Zeile ist nicht mehr änderbar.' : null
}

/** Die gelesenen Eingaben einer Zeile. */
export function parseRow(row: ResourceRowDraft) {
  return {
    dateFrom: parseDateText(row.dateFrom),
    dateTo: parseDateText(row.dateTo),
    timeFrom: parseTime(row.timeFrom),
    timeTo: parseTime(row.timeTo),
    hours: parseAmount(row.hours),
    kilometres: allowsKilometres(row.resourceKind) ? parseAmount(row.kilometres) : ({ valid: true, value: 0 } as const),
  }
}

/** Die Zeile zählt als Rückmeldung (RF-33). Eine unlesbare Zahl zählt, damit sie geprüft wird. */
export function rowCounts(row: ResourceRowDraft): boolean {
  const parsed = parseRow(row)
  return !parsed.hours.valid || !parsed.kilometres.valid || countsAsReported(parsed.hours.value ?? 0, parsed.kilometres.value ?? 0)
}

/** Eine gespeicherte Zeile ohne Stunden und Kilometer entfällt beim Speichern (RF-33, RF-37). */
export const rowWillBeRemoved = (row: ResourceRowDraft): boolean => row.source === 'saved' && rowLock(row) === null && !rowCounts(row)

/**
 * Übernimmt die Eingabe eines Felds (Verlassen oder Enter): bringt Datum, Zeit und Zahl in die
 * einheitliche Schreibweise. «Datum bis» fehlt oder liegt vor «Datum von» → «Datum von» (RF-31).
 * Nach «Zeit bis»: Sind die Stunden 0, werden sie aus von/bis und Pause vorgeschlagen (RF-32).
 */
export function commitField(row: ResourceRowDraft, field: RowField): ResourceRowDraft {
  const parsed = parseRow(row)
  const next = { ...row }
  if (field === 'dateFrom' || field === 'dateTo') {
    const from = parsed.dateFrom
    const to = parsed.dateTo
    if (field === 'dateFrom' && from.valid) {
      next.dateFrom = dateText(from.value)
    }
    if (field === 'dateTo' && to.valid) {
      next.dateTo = dateText(to.value)
    }
    if (from.valid && from.value !== null && to.valid && (to.value === null || to.value < from.value)) {
      next.dateTo = dateText(from.value)
    }
  } else if (field === 'timeFrom' || field === 'timeTo') {
    const time = parsed[field]
    if (time.valid) {
      next[field] = time.value ?? ''
    }
    if (field === 'timeTo' && parsed.timeFrom.valid && parsed.timeTo.valid && parsed.timeFrom.value !== null && parsed.timeTo.value !== null && parsed.hours.valid && parsed.hours.value === 0) {
      const suggestion = suggestedHours(parsed.timeFrom.value, parsed.timeTo.value, row.breakHours)
      if (suggestion > 0) {
        next.hours = numberText(suggestion)
      }
    }
  } else {
    const amount = parsed[field]
    if (amount.valid) {
      next[field] = numberText(amount.value ?? 0)
    }
  }
  return next
}

/** Ob die Zeile etwas enthält, das gespeichert würde oder geprüft werden muss. */
const isEffective = (row: ResourceRowDraft): boolean => row.source === 'saved' || rowCounts(row) || (row.source === 'new' && row.resourceId !== '')

function rowSignature(row: ResourceRowDraft): string {
  const parsed = parseRow(row)
  const value = <T>(entry: { valid: boolean; value: T | null }, text: string): T | string | null => (entry.valid ? entry.value : text)
  return JSON.stringify([
    row.id,
    row.resourceKind,
    row.resourceId,
    row.functionId,
    value(parsed.dateFrom, row.dateFrom),
    value(parsed.dateTo, row.dateTo),
    value(parsed.timeFrom, row.timeFrom),
    value(parsed.timeTo, row.timeTo),
    value(parsed.hours, row.hours),
    value(parsed.kilometres, row.kilometres),
  ])
}

/** Ob sich die Eingaben einer Etappe vom Stand des Servers unterscheiden. */
export function isTaskDirty(draft: TaskDraft, initial: TaskDraft): boolean {
  if (draft === initial) {
    return false
  }
  if (draft.description !== initial.description) {
    return true
  }
  const signature = (source: TaskDraft) =>
    source.rows
      .filter(isEffective)
      .map((row) => `${row.key}=${rowSignature(row)}`)
      .join('|')
  return signature(draft) !== signature(initial)
}

/** Schlüssel der Zeilen mit ungespeicherter Eingabe (zum Kennzeichnen in der Tabelle). */
export function changedRowKeys(draft: TaskDraft, initial: TaskDraft): Set<string> {
  const changed = new Set<string>()
  if (draft === initial) {
    return changed
  }
  const before = new Map(initial.rows.map((row) => [row.key, row]))
  for (const row of draft.rows) {
    const original = before.get(row.key)
    if (original === undefined ? isEffective(row) : (isEffective(row) || isEffective(original)) && rowSignature(row) !== rowSignature(original)) {
      changed.add(row.key)
    }
  }
  return changed
}

/** Anzahl gespeicherter Zeilen, die beim Speichern entfallen: gelöscht oder ohne Stunden und Kilometer. */
export function removedRowCount(draft: TaskDraft, initial: TaskDraft): number {
  const kept = new Map(draft.rows.map((row) => [row.key, row]))
  return initial.rows.filter((row) => {
    if (row.source !== 'saved') {
      return false
    }
    const now = kept.get(row.key)
    return now === undefined || rowWillBeRemoved(now)
  }).length
}

/** Ergebnis der Vorprüfung einer Etappe. */
export interface TaskCheck {
  /** Meldungen; leer, wenn gespeichert werden kann. */
  messages: string[]
  invalidKeys: string[]
  /** Zeilen des Befehls: alle, die zählen (RF-33), und alle gesperrten (unverändert). */
  rows: TaskReportResourceInput[]
  /** Zeilen ohne Funktion («ohne Funktion nicht verrechenbar», RF-31). */
  withoutFunction: number
}

/**
 * Prüft die Eingaben einer Etappe vor dem Speichern (RF-31, RF-33, RF-36) und stellt die Zeilen des
 * Befehls zusammen. `labelOf` benennt eine Zeile in den Meldungen (Name der Ressource).
 */
export function checkTask(draft: TaskDraft, fallbackDate: string | null, labelOf: (row: ResourceRowDraft) => string): TaskCheck {
  const messages: string[] = []
  const invalidKeys: string[] = []
  const rows: TaskReportResourceInput[] = []
  const seen = new Set<string>()
  let withoutFunction = 0

  const fail = (row: ResourceRowDraft, text: string) => {
    messages.push(`${labelOf(row)}: ${text}`)
    if (!invalidKeys.includes(row.key)) {
      invalidKeys.push(row.key)
    }
  }

  for (const row of draft.rows) {
    const locked = rowLock(row) !== null
    const counts = rowCounts(row)
    if (!locked && !counts) {
      if (row.source === 'new' && row.resourceId !== '') {
        fail(row, 'Stunden oder Kilometer fehlen. Ohne beides wird die Zeile nicht gespeichert; bitte ergänzen oder die Zeile löschen.')
      }
      continue
    }
    const parsed = parseRow(row)
    const dateFrom = parsed.dateFrom.value ?? (locked ? fallbackDate : null)
    const before = messages.length
    if (!locked) {
      if (row.resourceId === '') {
        fail(row, isPersonKind(row.resourceKind) ? 'Der Mitarbeiter fehlt.' : 'Das Fahrzeug fehlt.')
      }
      if (!parsed.dateFrom.valid || parsed.dateFrom.value === null) {
        fail(row, '«Datum von» fehlt oder ist kein Datum (TT.MM.JJJJ).')
      }
      if (!parsed.dateTo.valid) {
        fail(row, '«Datum bis» ist kein Datum (TT.MM.JJJJ).')
      }
      if (!parsed.timeFrom.valid || !parsed.timeTo.valid) {
        fail(row, 'Die Zeit ist nicht lesbar (HH:MM).')
      }
      if (!parsed.hours.valid || !parsed.kilometres.valid) {
        fail(row, 'Stunden und Kilometer sind Zahlen von 0 bis 99\'999\'999.99 mit höchstens zwei Nachkommastellen.')
      }
    }
    if (messages.length > before || dateFrom === null) {
      continue
    }
    // RF-36: dieselbe Ressource am selben «Datum von» nur einmal je Etappe.
    const duplicateKey = `${row.resourceKind}:${row.resourceId}:${dateFrom}`
    if (seen.has(duplicateKey)) {
      fail(row, 'Dieselbe Ressource steht an diesem Tag schon in dieser Etappe.')
      continue
    }
    seen.add(duplicateKey)
    if (!locked && row.functionId === '') {
      withoutFunction += 1
    }
    const dateTo = parsed.dateTo.valid && parsed.dateTo.value !== null && parsed.dateTo.value >= dateFrom ? parsed.dateTo.value : dateFrom
    rows.push({
      id: row.id,
      assignmentId: row.assignmentId,
      resourceKind: row.resourceKind,
      resourceId: row.resourceId,
      functionId: row.functionId === '' ? null : row.functionId,
      dateFrom,
      dateTo,
      timeFrom: parsed.timeFrom.valid ? parsed.timeFrom.value : null,
      timeTo: parsed.timeTo.valid ? parsed.timeTo.value : null,
      hoursWorked: parsed.hours.value ?? 0,
      kilometres: parsed.kilometres.value ?? 0,
    })
  }

  if (rows.length > feedbackLimits.resourceRowsPerTask) {
    messages.push(`Je Etappe lassen sich höchstens ${feedbackLimits.resourceRowsPerTask} Zeilen speichern.`)
  }
  return { messages, invalidKeys, rows, withoutFunction }
}
