import { formatDate } from '../../../lib/format'
import { formatOrderNumber } from '../../../lib/orderNumber'
import { formatDossierNumber } from '../../project/dossiers/dossierApi'
import {
  type Board,
  type BoardAbsence,
  type BoardAssignment,
  type BoardCompleteness,
  type BoardDemand,
  type BoardResource,
  type BoardTask,
  type BoardTaskChange,
  type BoardTaskMode,
  type BoardTaskState,
  boardTaskModes,
  isPersonKind,
  taskStatus,
  transferStatus,
} from '../api/boardApi'
import { assignLanes, type Laned, windowsOverlap } from '../timeline/overlap'
import {
  addDays,
  dateRangesOverlap,
  diffDays,
  formatWindow,
  type MinuteWindow,
  minutesPerDay,
  minutesToApiTime,
  parseTime,
  shiftApiTime,
  windowOf,
} from '../timeline/timeMath'
import type { TaskToneValue } from './boardColors'

// Reine Regeln der Tafel in der Oberfläche (Entwurf Disposition 3.4, 4.1 bis 4.3, 5.2, 5.3): Entwurf
// je Etappe, Zustand und Farbe, Zuteilen nach R-11 und R-13, Zeitänderung nach R-16 und R-17,
// Belegung und Konflikte nach R-21 bis R-23 zur sofortigen Anzeige. Massgebend bleibt der Server:
// Er prüft beim Speichern alles noch einmal. Ohne React.

export const resourceKeyOf = (kind: number, id: string): string => `${kind}:${id}`

/** Zuteilung im Entwurf: dieselben Felder wie im Lesemodell. */
export type DraftResource = BoardAssignment

/** Entwurf einer Etappe: was «Speichern» schreibt (Entwurf 5, `BoardTaskChange`). */
export interface TaskDraft {
  mode: BoardTaskMode
  dateFrom: string
  dateTo: string | null
  depotTimeFrom: string | null
  depotTimeTo: string | null
  customerTimeFrom: string | null
  customerTimeTo: string | null
  dispoLocationId: string | null
  transferStatus: number
  isOpportunitySlip: boolean
  resources: DraftResource[]
}

/** Entwurf mit der Versionsmarke, auf der er beruht. */
export interface DraftEntry {
  version: number
  draft: TaskDraft
}

export function draftOf(task: BoardTask): TaskDraft {
  return {
    mode: task.isLocked ? boardTaskModes.locked : task.isTemporarilyScheduled ? boardTaskModes.temporary : boardTaskModes.reset,
    dateFrom: task.dateFrom,
    dateTo: task.dateTo,
    depotTimeFrom: task.depotTimeFrom,
    depotTimeTo: task.depotTimeTo,
    customerTimeFrom: task.customerTimeFrom,
    customerTimeTo: task.customerTimeTo,
    dispoLocationId: task.dispoLocationId,
    transferStatus: task.transferStatus,
    isOpportunitySlip: task.isOpportunitySlip,
    resources: task.assignments,
  }
}

/** Beide Stände entstehen aus derselben Umwandlung und tragen ihre Felder in derselben Reihenfolge. */
export const sameDraft = (a: TaskDraft, b: TaskDraft): boolean => a === b || JSON.stringify(a) === JSON.stringify(b)

export function changeOf(draft: TaskDraft): BoardTaskChange {
  return {
    mode: draft.mode,
    dateFrom: draft.dateFrom,
    dateTo: draft.dateTo,
    depotTimeFrom: draft.depotTimeFrom,
    depotTimeTo: draft.depotTimeTo,
    customerTimeFrom: draft.customerTimeFrom,
    customerTimeTo: draft.customerTimeTo,
    dispoLocationId: draft.dispoLocationId,
    transferStatus: draft.transferStatus,
    isOpportunitySlip: draft.isOpportunitySlip,
    resources: draft.resources.map((resource) => ({
      resourceKind: resource.resourceKind,
      resourceId: resource.resourceId,
      functionId: resource.functionId,
      timeFrom: resource.timeFrom,
      timeTo: resource.timeTo,
      isLeader: resource.isLeader,
      isNotified: resource.isNotified,
      smsStatus: resource.smsStatus,
      smsRemarks: resource.smsRemarks === '' ? null : resource.smsRemarks,
      mobile: resource.mobile === '' ? null : resource.mobile,
      locationId: resource.locationId,
    })),
  }
}

/** Zustand in der Tafel (Entwurf 3.4), aus dem Status und dem Modus des Entwurfs. */
export function stateOf(task: BoardTask, draft: TaskDraft): BoardTaskState {
  if (!task.canEdit || task.status >= taskStatus.reported) {
    return 'beyond'
  }
  return draft.mode === boardTaskModes.locked ? 'scheduled' : draft.mode === boardTaskModes.temporary ? 'temporary' : 'open'
}

/** Bedarfszeile, wie die Detailspalte sie zeigt: «Funktion: zugeteilt / verlangt» mit Fehlmenge. */
export interface DemandView extends BoardDemand {
  label: string
}

/**
 * Bedarf mit den Zuteilungen des Entwurfs (Regel R-07): Je Funktion zählen die Zuteilungen mit dieser
 * Funktion; mehrere Zeilen derselben Funktion teilen sich die Zuteilungen der Reihe nach. Zeilen
 * ohne Funktion (nur Bewilligung) behalten die Zahlen des Servers.
 */
export function demandOf(task: BoardTask, draft: TaskDraft, functionName: (id: string) => string): DemandView[] {
  const counts = new Map<string, number>()
  for (const resource of draft.resources) {
    if (resource.functionId !== null) {
      counts.set(resource.functionId, (counts.get(resource.functionId) ?? 0) + 1)
    }
  }
  return task.demand.map((row) => {
    const name = row.functionName !== '' ? row.functionName : row.functionId !== null ? functionName(row.functionId) : ''
    const label = [name, row.license].filter((part) => part !== '').join(' · ') || (row.kind === 2 ? 'Fahrzeug' : 'Person')
    if (row.functionId === null) {
      return { ...row, label }
    }
    const available = counts.get(row.functionId) ?? 0
    const assigned = Math.min(available, Math.ceil(row.quantity))
    counts.set(row.functionId, available - assigned)
    return { ...row, label, assigned, missing: Math.max(0, row.quantity - assigned) }
  })
}

/**
 * Beschriftet die Bewilligungen des Bedarfs aus der Typenliste (Typ 1047): Der Server liefert nur die
 * Nummer. Zeilen, die schon einen Text tragen, bleiben unverändert.
 */
export function withLicenseNames<T extends { tasks: BoardTask[]; untimedTasks: BoardTask[] }>(board: T | undefined, licenseName: (number: number) => string): T | undefined {
  if (board === undefined) {
    return undefined
  }
  const named = (task: BoardTask): BoardTask =>
    task.demand.some((row) => row.license === '' && row.licenseTypeNumber > 0)
      ? { ...task, demand: task.demand.map((row) => (row.license === '' && row.licenseTypeNumber > 0 ? { ...row, license: licenseName(row.licenseTypeNumber) } : row)) }
      : task
  return { ...board, tasks: board.tasks.map(named), untimedTasks: board.untimedTasks.map(named) }
}

export function completenessOfDemand(demand: readonly BoardDemand[]): BoardCompleteness {
  return demand.length === 0 ? 'notRated' : demand.some((row) => row.missing > 0) ? 'incomplete' : 'complete'
}

/** Farbe der Etappe (Regel R-06): gesperrt 25; sonst nicht vollständig 5; sonst «Tmp» 24; sonst 1. */
export function toneValueOf(state: BoardTaskState, completeness: BoardCompleteness): TaskToneValue {
  if (state === 'scheduled' || state === 'beyond') {
    return 25
  }
  if (completeness !== 'complete') {
    return 5
  }
  return state === 'temporary' ? 24 : 1
}

/** «300-00012-1»: Auftragsnummer und Nummer der Etappe. */
export const taskNumberOf = (task: BoardTask): string => `${formatOrderNumber(task.orderNumber) || String(task.orderNumber)}-${task.taskNumber}`

/** Zeilenkopf der Etappe: «Nr.-Etappe, Kunde (Priorität), Ort» (Entwurf 8.4). */
export function taskLabelOf(task: BoardTask): string {
  const customer = task.customerName === '' ? '' : `${task.customerName}${task.customerPriority > 0 ? ` (${task.customerPriority})` : ''}`
  return [taskNumberOf(task), customer, task.customerCity].filter((part) => part !== '').join(', ')
}

/** Balken der Etappe (Regel R-02): Depot-Zeit, ohne Depot-Zeit die Kundenzeit; `null` ohne Zeit. */
export function barWindowOf(draft: TaskDraft): MinuteWindow | null {
  return draft.depotTimeFrom !== null ? windowOf(draft.depotTimeFrom, draft.depotTimeTo) : windowOf(draft.customerTimeFrom, draft.customerTimeTo)
}

export const lastDateOf = (draft: TaskDraft): string => (draft.dateTo !== null && draft.dateTo > draft.dateFrom ? draft.dateTo : draft.dateFrom)

/** Etappe, wie die Tafel sie zeigt: Stand des Servers, Entwurf darüber und was sich daraus ergibt. */
export interface ViewTask {
  task: BoardTask
  draft: TaskDraft
  /** Versionsmarke, auf der der Entwurf beruht (ohne Entwurf die der Etappe). */
  baseVersion: number
  dirty: boolean
  /** Die Etappe wurde neu geladen und hat sich geändert, während der Entwurf Änderungen enthält. */
  outdated: boolean
  state: BoardTaskState
  completeness: BoardCompleteness
  tone: TaskToneValue
  window: MinuteWindow | null
  number: string
  label: string
  hasLeader: boolean
  /** Summe der Fehlmengen des Bedarfs. */
  missing: number
}

export function viewOf(task: BoardTask, entry: DraftEntry | undefined, functionName: (id: string) => string): ViewTask {
  const draft = entry?.draft ?? draftOf(task)
  const dirty = entry !== undefined
  const state = stateOf(task, draft)
  const demand = dirty ? demandOf(task, draft, functionName) : task.demand
  // Eine disponierte oder vorläufig disponierte Etappe gilt als vollständig (wie im Original); nur
  // offene werden am Bedarf gemessen. Die Fehlmengen bleiben in der Detailspalte sichtbar.
  const completeness: BoardCompleteness = state !== 'open' ? 'complete' : dirty ? completenessOfDemand(demand) : task.completeness
  return {
    task,
    draft,
    baseVersion: entry?.version ?? task.version,
    dirty,
    outdated: entry !== undefined && entry.version !== task.version,
    state,
    completeness,
    tone: toneValueOf(state, completeness),
    window: barWindowOf(draft),
    number: taskNumberOf(task),
    label: taskLabelOf(task),
    hasLeader: draft.resources.some((resource) => resource.isLeader),
    missing: demand.reduce((sum, row) => sum + row.missing, 0),
  }
}

/** Hinweistext zu einer Etappe (Balken, Kärtchen): Zeit, Kunde, Ort, Empfänger, Zuteilungen. */
export function taskTipOf(view: ViewTask): string {
  const { task, draft } = view
  const dates = draft.dateTo !== null && draft.dateTo !== draft.dateFrom ? `${formatDate(draft.dateFrom)} – ${formatDate(draft.dateTo)}` : formatDate(draft.dateFrom)
  const depot = windowOf(draft.depotTimeFrom, draft.depotTimeTo)
  const customer = windowOf(draft.customerTimeFrom, draft.customerTimeTo)
  return [
    view.label,
    task.name,
    dates,
    depot !== null ? `Depot ${formatWindow(depot)}` : '',
    customer !== null ? `Kunde ${formatWindow(customer)}` : '',
    task.recipientName !== '' ? `Empfänger: ${task.recipientName}` : '',
    task.dossierNumber !== null ? `Dossier ${formatDossierNumber(task.dossierNumber)}` : '',
    task.customerReference !== '' ? `Referenz ${task.customerReference}` : '',
    task.copiedFromLabel !== '' ? `Kopie von ${task.copiedFromLabel}` : '',
    `${draft.resources.length} Zuteilung${draft.resources.length === 1 ? '' : 'en'}${view.missing > 0 ? `, ${view.missing} fehlt` : ''}`,
  ]
    .filter((part) => part !== '')
    .join('\n')
}

// ---------------------------------------------------------------------------------------------
// Was an einer Etappe geht
// ---------------------------------------------------------------------------------------------

/** Grund, warum auf die Etappe nichts fallen gelassen werden kann (Regel R-10, R-12); `null`, wenn es geht. */
export function assignBlockReason(view: ViewTask): string | null {
  if (view.state === 'beyond') {
    return `${view.number} – Eintrag ist rückgemeldet oder verrechnet!`
  }
  if (view.state === 'scheduled') {
    return `${view.number} – Eintrag ist gesperrt!`
  }
  if (view.task.status >= taskStatus.scheduled && !view.task.isLocked && !view.dirty) {
    return `${view.number} – Eintrag ist disponiert!`
  }
  return null
}

/** Zeiten, «GS», Standort und Zuteilungsfelder lassen sich ändern, solange die Etappe nicht rückgemeldet ist (5.2, 5.3). */
export const canChange = (view: ViewTask): boolean => view.state !== 'beyond'

/** Verschieben auf einen anderen Tag (5.2): offen, vorläufig oder disponiert mit Status genau 25. */
export const canMoveDay = (view: ViewTask): boolean => view.state !== 'beyond' && (view.state !== 'scheduled' || view.task.status === taskStatus.scheduled)

/** Übertragung markieren (Regel R-20): nur zwischen «nicht markiert» und «Transfer». */
export const canToggleTransfer = (view: ViewTask): boolean =>
  canChange(view) && (view.draft.transferStatus === transferStatus.none || view.draft.transferStatus === transferStatus.marked)

// ---------------------------------------------------------------------------------------------
// Änderungen am Entwurf (jede liefert einen neuen Entwurf oder denselben, wenn nichts zu tun ist)
// ---------------------------------------------------------------------------------------------

/**
 * Teilt Ressourcen zu (Regel R-11, R-13): Zeit = Depot-Zeit der Etappe, Funktion = Hauptfunktion der
 * Ressource, SMS-Status 1 bei Personen; schon zugeteilte werden übersprungen (R-25).
 */
export function withResources(draft: TaskDraft, resources: readonly BoardResource[], functionId?: (resource: BoardResource) => string | null): TaskDraft {
  const present = new Set(draft.resources.map((entry) => resourceKeyOf(entry.resourceKind, entry.resourceId)))
  const added: DraftResource[] = []
  for (const resource of resources) {
    const key = resourceKeyOf(resource.resourceKind, resource.resourceId)
    if (present.has(key)) {
      continue
    }
    present.add(key)
    added.push({
      assignmentId: null,
      resourceKind: resource.resourceKind,
      resourceId: resource.resourceId,
      resourceName: resource.name,
      functionId: functionId?.(resource) ?? resource.mainFunctionId,
      timeFrom: draft.depotTimeFrom,
      timeTo: draft.depotTimeTo,
      isLeader: false,
      isWish: false,
      isScheduled: false,
      isNotified: false,
      smsStatus: isPersonKind(resource.resourceKind) ? 1 : 0,
      smsRemarks: '',
      mobile: resource.mobile,
      locationId: null,
      agencyOrderId: null,
      isProtected: false,
    })
  }
  return added.length === 0 ? draft : { ...draft, resources: [...draft.resources, ...added] }
}

/** Entfernt eine Zuteilung; geschützte bleiben (5.3). */
export function withoutResource(draft: TaskDraft, key: string): TaskDraft {
  const resources = draft.resources.filter((entry) => entry.isProtected || resourceKeyOf(entry.resourceKind, entry.resourceId) !== key)
  return resources.length === draft.resources.length ? draft : { ...draft, resources }
}

/** Ändert Felder einer Zuteilung. Ein neuer Teamleiter löst den bisherigen ab (Regel R-14). */
export function withResourcePatch(draft: TaskDraft, key: string, patch: Partial<DraftResource>): TaskDraft {
  return {
    ...draft,
    resources: draft.resources.map((entry) => {
      if (resourceKeyOf(entry.resourceKind, entry.resourceId) === key) {
        return { ...entry, ...patch }
      }
      return patch.isLeader === true && entry.isLeader ? { ...entry, isLeader: false } : entry
    }),
  }
}

export interface TaskTimes {
  depotTimeFrom: string | null
  depotTimeTo: string | null
  customerTimeFrom: string | null
  customerTimeTo: string | null
}

/**
 * Setzt die Zeiten der Etappe. Zuteilungen, die bisher genau die Depot-Zeit der Etappe trugen, folgen
 * (Regel R-16); eine offene Etappe wird dabei vorläufig disponiert (Regel R-17).
 */
export function withTimes(draft: TaskDraft, times: TaskTimes): TaskDraft {
  if (
    times.depotTimeFrom === draft.depotTimeFrom &&
    times.depotTimeTo === draft.depotTimeTo &&
    times.customerTimeFrom === draft.customerTimeFrom &&
    times.customerTimeTo === draft.customerTimeTo
  ) {
    return draft
  }
  return {
    ...draft,
    ...times,
    mode: draft.mode === boardTaskModes.reset ? boardTaskModes.temporary : draft.mode,
    resources: draft.resources.map((entry) =>
      entry.timeFrom === draft.depotTimeFrom && entry.timeTo === draft.depotTimeTo ? { ...entry, timeFrom: times.depotTimeFrom, timeTo: times.depotTimeTo } : entry,
    ),
  }
}

/**
 * Übernimmt ein gezogenes oder gedehntes Balkenfenster: Die Zeit des Balkens (Depot-Zeit, sonst
 * Kundenzeit) wird gesetzt, die andere wandert um gleich viel mit (Entwurf 8.4, Bedienung 2).
 */
export function withBarWindow(draft: TaskDraft, next: MinuteWindow): TaskDraft {
  const old = barWindowOf(draft)
  if (old === null || (old.start === next.start && old.end === next.end)) {
    return draft
  }
  const usesDepot = draft.depotTimeFrom !== null
  const deltaStart = next.start - old.start
  const deltaEnd = next.end - old.end
  const oldTo = usesDepot ? draft.depotTimeTo : draft.customerTimeTo
  const from = minutesToApiTime(next.start)
  // Ein offenes Ende bleibt offen, solange nur verschoben oder der Beginn gedehnt wird.
  const to = oldTo === null && (deltaEnd === 0 || deltaEnd === deltaStart) ? null : minutesToApiTime(next.end)
  return withTimes(
    draft,
    usesDepot
      ? {
          depotTimeFrom: from,
          depotTimeTo: to,
          customerTimeFrom: shiftApiTime(draft.customerTimeFrom, deltaStart),
          customerTimeTo: shiftApiTime(draft.customerTimeTo, deltaEnd),
        }
      : { depotTimeFrom: null, depotTimeTo: null, customerTimeFrom: from, customerTimeTo: to },
  )
}

/** Verschiebt die Etappe um ganze Tage; die Dauer bleibt (5.2). Eine offene Etappe wird vorläufig disponiert (R-17). */
export function withDayShift(draft: TaskDraft, days: number): TaskDraft {
  if (days === 0) {
    return draft
  }
  return {
    ...draft,
    dateFrom: addDays(draft.dateFrom, days),
    dateTo: draft.dateTo === null ? null : addDays(draft.dateTo, days),
    mode: draft.mode === boardTaskModes.reset ? boardTaskModes.temporary : draft.mode,
  }
}

/** «Zeit festlegen und disponieren» (5.2): Etappe ohne Zeit erhält den Tag der Tafel, die Zeiten und «Tmp». */
export function withFirstTimes(draft: TaskDraft, date: string, times: TaskTimes): TaskDraft {
  const span = draft.dateTo === null ? 0 : Math.max(0, diffDays(draft.dateFrom, draft.dateTo))
  const timed = withTimes(draft, times)
  return { ...timed, dateFrom: date, dateTo: draft.dateTo === null ? null : addDays(date, span), mode: boardTaskModes.temporary }
}

// ---------------------------------------------------------------------------------------------
// Prüfungen vor dem Speichern (der Server prüft dieselben Regeln noch einmal)
// ---------------------------------------------------------------------------------------------

const inOrder = (from: string | null, to: string | null): boolean => {
  const start = parseTime(from)
  const end = parseTime(to)
  return start === null || end === null || start < end
}

/** Meldung, wenn der Entwurf so nicht gespeichert werden kann (R-13 bis R-15, R-19); sonst `null`. */
export function checkDraft(view: ViewTask): string | null {
  const { draft } = view
  if (!inOrder(draft.depotTimeFrom, draft.depotTimeTo) || !inOrder(draft.customerTimeFrom, draft.customerTimeTo)) {
    return 'Die Zeit «Start» muss vor der Zeit «Ende» liegen.'
  }
  const wrongTime = draft.resources.find((entry) => !inOrder(entry.timeFrom, entry.timeTo))
  if (wrongTime !== undefined) {
    return `${wrongTime.resourceName}: Die Zeit «Start» muss vor der Zeit «Ende» liegen.`
  }
  if (draft.resources.filter((entry) => entry.isLeader).length > 1) {
    return 'Je Bestellung ist höchstens ein Teamleiter möglich.'
  }
  if (draft.mode !== boardTaskModes.reset) {
    const withoutFunction = draft.resources.filter((entry) => entry.functionId === null)
    if (withoutFunction.length > 0) {
      return `Die Funktion fehlt bei: ${withoutFunction.map((entry) => entry.resourceName).join(', ')}.`
    }
  }
  if (draft.mode === boardTaskModes.locked) {
    if (draft.resources.length === 0) {
      return 'Sperren verlangt mindestens eine Zuteilung.'
    }
    if (draft.depotTimeFrom === null) {
      return 'Sperren verlangt eine Depot-Zeit.'
    }
  }
  return null
}

/**
 * Regel R-18: An einer offenen Etappe (weder Schloss noch «Tmp») speichert der Auftrag nur Wünsche.
 * Liefert `true`, wenn der Entwurf einer offenen Etappe Zuteilungen enthält, die so verloren gingen.
 */
export function losesAssignments(view: ViewTask): boolean {
  if (view.draft.mode !== boardTaskModes.reset) {
    return false
  }
  const before = JSON.stringify(view.task.assignments.filter((entry) => entry.isWish))
  const after = JSON.stringify(view.draft.resources.filter((entry) => entry.isWish))
  return view.draft.resources.some((entry) => !entry.isWish) || before !== after
}

// ---------------------------------------------------------------------------------------------
// Belegung der Ressourcen: Balken der Ressourcenzeilen und Konflikte (R-21 bis R-23)
// ---------------------------------------------------------------------------------------------

/** Beschriftung eines Ausfalls: Kürzel und Bezeichnung der Art; ohne Art «Ausfall». */
export interface LeaveLabel {
  code: string
  name: string
}

export type LeaveLabelOf = (absence: BoardAbsence) => LeaveLabel

/** Ein Balken in der Zeile einer Ressource. */
export interface ResourceBar extends MinuteWindow {
  id: string
  type: 'job' | 'outside' | 'absence'
  /** Tag in der Achse, ab 0. */
  dayIndex: number
  /** Etappe des Einsatzes; `null` bei Ausfällen. */
  taskId: string | null
  label: string
  title: string
  /** Farbe der Etappe bei Einsätzen der Tafel. */
  tone: TaskToneValue | null
  /** Wunsch, noch nicht disponiert: schraffiert (R-23). */
  hatched: boolean
  /** Der Einsatz lässt sich auf eine andere Etappe ziehen. */
  movable: boolean
}

/** Belegung einer Ressource in einem Zeitraum, für die Konfliktprüfung. */
interface Occupancy {
  taskId: string | null
  dateFrom: string
  dateTo: string
  window: MinuteWindow
  text: string
}

export interface ResourceLoad {
  /** Balken je Ressource (Schlüssel `resourceKeyOf`), mit Spuren je Tag. */
  bars: Map<string, Laned<ResourceBar>[]>
  /** Ressourcen, bei denen sich an einem Tag Balken schneiden («Überschneidung»). */
  overlapping: Set<string>
  /** Konflikte je Etappe und Ressource als Texte (zur sofortigen Anzeige). */
  conflicts: Map<string, Map<string, string[]>>
}

const pushTo = <T>(map: Map<string, T[]>, key: string, value: T) => {
  const list = map.get(key)
  if (list === undefined) {
    map.set(key, [value])
  } else {
    list.push(value)
  }
}

/**
 * Rechnet aus dem Lesemodell und den Entwürfen die Balken der Ressourcenzeilen für die Tage ab `from`
 * und die Konflikte der Zuteilungen: Ausfälle am Tag (ganztägig oder im Fenster), andere Einsätze
 * derselben Ressource auf Etappen der Tafel und «Einsatz in Auftrag» (Wünsche zählen mit, R-23).
 */
export function buildResourceLoad(board: Board, views: readonly ViewTask[], from: string, days: number, leaveLabelOf: LeaveLabelOf): ResourceLoad {
  const last = addDays(from, days - 1)
  const raw = new Map<string, ResourceBar[]>()
  const occupancy = new Map<string, Occupancy[]>()
  const dayIndexOf = (date: string) => diffDays(from, date)

  for (const view of views) {
    if (view.window === null) {
      continue
    }
    const { draft, task } = view
    const lastDate = lastDateOf(draft)
    for (const resource of draft.resources) {
      const key = resourceKeyOf(resource.resourceKind, resource.resourceId)
      const window = windowOf(resource.timeFrom, resource.timeTo, true) ?? { start: 0, end: minutesPerDay }
      pushTo(occupancy, key, { taskId: task.taskId, dateFrom: draft.dateFrom, dateTo: lastDate, window, text: `Einsatz ${view.number} ${formatWindow(window)}` })
      const firstDay = Math.max(0, dayIndexOf(draft.dateFrom))
      const lastDay = Math.min(days - 1, dayIndexOf(lastDate))
      for (let day = firstDay; day <= lastDay; day++) {
        pushTo(raw, key, {
          id: `job:${task.taskId}:${day}`,
          type: 'job',
          dayIndex: day,
          start: window.start,
          end: window.end,
          taskId: task.taskId,
          label: view.label,
          title: `${view.label}\n${formatWindow(window)}${resource.isWish ? '\nWunsch' : ''}`,
          tone: view.tone,
          hatched: resource.isWish && !resource.isScheduled && draft.mode === boardTaskModes.reset,
          movable: view.state !== 'beyond' && !resource.isProtected,
        })
      }
    }
  }

  for (const job of board.outsideJobs) {
    const key = resourceKeyOf(job.resourceKind, job.resourceId)
    const window = windowOf(job.timeFrom, job.timeTo, true) ?? { start: 0, end: minutesPerDay }
    const text = job.label !== '' ? `Einsatz in Auftrag: ${job.label}` : 'Einsatz in Auftrag'
    pushTo(occupancy, key, { taskId: job.taskId, dateFrom: job.dateFrom, dateTo: job.dateTo, window, text })
    if (!dateRangesOverlap(job.dateFrom, job.dateTo, from, last)) {
      continue
    }
    const firstDay = Math.max(0, dayIndexOf(job.dateFrom))
    const lastDay = Math.min(days - 1, dayIndexOf(job.dateTo))
    for (let day = firstDay; day <= lastDay; day++) {
      pushTo(raw, key, {
        id: `outside:${job.taskId}:${day}`,
        type: 'outside',
        dayIndex: day,
        start: window.start,
        end: window.end,
        taskId: null,
        label: job.label !== '' ? job.label : 'Einsatz in Auftrag',
        title: `${text}\n${formatWindow(window)}${job.isWish ? '\nWunsch' : ''}`,
        tone: null,
        hatched: job.isWish,
        movable: false,
      })
    }
  }

  board.absences.forEach((absence, index) => {
    const key = resourceKeyOf(absence.resourceKind, absence.resourceId)
    const window = windowOf(absence.timeFrom, absence.timeTo, true) ?? { start: 0, end: minutesPerDay }
    const leave = leaveLabelOf(absence)
    const fullDay = window.start === 0 && window.end >= minutesPerDay
    const text = `${leave.name} ${formatDate(absence.date)}${fullDay ? ' (ganzer Tag)' : ` ${formatWindow(window)}`}`
    pushTo(occupancy, key, { taskId: null, dateFrom: absence.date, dateTo: absence.date, window, text })
    const day = dayIndexOf(absence.date)
    if (day < 0 || day >= days) {
      return
    }
    pushTo(raw, key, {
      id: `absence:${index}`,
      type: 'absence',
      dayIndex: day,
      start: window.start,
      end: window.end,
      taskId: null,
      label: leave.code !== '' ? leave.code : leave.name,
      title: text,
      tone: null,
      hatched: false,
      movable: false,
    })
  })

  const bars = new Map<string, Laned<ResourceBar>[]>()
  const overlapping = new Set<string>()
  for (const [key, list] of raw) {
    const byDay = new Map<number, ResourceBar[]>()
    for (const bar of list) {
      const dayBars = byDay.get(bar.dayIndex)
      if (dayBars === undefined) {
        byDay.set(bar.dayIndex, [bar])
      } else {
        dayBars.push(bar)
      }
    }
    const laned: Laned<ResourceBar>[] = []
    for (const dayBars of byDay.values()) {
      const lanes = assignLanes(dayBars)
      if (lanes.some((entry) => entry.lanes > 1)) {
        overlapping.add(key)
      }
      laned.push(...lanes)
    }
    bars.set(key, laned)
  }

  const conflicts = new Map<string, Map<string, string[]>>()
  for (const view of views) {
    if (view.window === null) {
      continue
    }
    const { draft, task } = view
    const lastDate = lastDateOf(draft)
    for (const resource of draft.resources) {
      const key = resourceKeyOf(resource.resourceKind, resource.resourceId)
      const window = windowOf(resource.timeFrom, resource.timeTo, true) ?? { start: 0, end: minutesPerDay }
      const texts = (occupancy.get(key) ?? [])
        .filter((entry) => entry.taskId !== task.taskId && dateRangesOverlap(draft.dateFrom, lastDate, entry.dateFrom, entry.dateTo) && windowsOverlap(window, entry.window))
        .map((entry) => entry.text)
      if (texts.length > 0) {
        let perTask = conflicts.get(task.taskId)
        if (perTask === undefined) {
          perTask = new Map()
          conflicts.set(task.taskId, perTask)
        }
        perTask.set(key, texts)
      }
    }
  }

  return { bars, overlapping, conflicts }
}
