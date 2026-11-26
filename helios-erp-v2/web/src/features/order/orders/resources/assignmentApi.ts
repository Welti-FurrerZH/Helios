import { api } from '../../../../lib/api'
import { boolOf, dateOf, idOf, isRaw, numberOf, ordersQueryKey, rawOf, textOf, timeOf } from '../orderApi'

// Zuteilungen von Ressourcen, «Disponieren» und «Serie» einer Etappe (Entwurf Auftrag 8.3, Paket 6).
// Routen unter `api/v1/order/orders/{orderId}/tasks/{taskId}` und `api/v1/order/assignments/busy`.
// Schreibende Aufrufe senden die Versionsmarke als `version`; die Maske liest danach neu.

/** Art einer Ressource (Server: `OrderResourceKinds`). */
export const resourceKinds = { employee: 1, vehicle: 2, agencyEmployee: 3, agencyVehicle: 4 } as const

/** Mitarbeiter oder Agenturmitarbeiter (Unterreiter «Mitarbeiter»); sonst Fahrzeug (Unterreiter «Fahrzeug»). */
export const isPersonKind = (kind: number): boolean => kind === resourceKinds.employee || kind === resourceKinds.agencyEmployee

/** Regelnamen, mit denen die API ablehnt (Server: `OrderAssignmentRules`, `OrderSchedulingRules`). */
export const assignmentRules = {
  duplicate: 'order.assignment.duplicate',
  resourceNotFound: 'order.assignment.resource_not_found',
  resourceInactive: 'order.assignment.resource_inactive',
  protected: 'order.assignment.protected',
  notShownInScheduling: 'order.scheduling.not_shown_in_scheduling',
  timeMissing: 'order.scheduling.time_missing',
  resourcesMissing: 'order.scheduling.resources_missing',
  alreadyScheduled: 'order.scheduling.already_scheduled',
  seriesWithoutDates: 'order.series.no_dates',
  seriesTooLarge: 'order.series.too_many',
} as const

/** Grenzen der Serie wie auf dem Server (`OrderSchedulingRules`, `SeriesDates.MaxOrdinal`). */
export const seriesLimits = { maxDays: 731, maxTasks: 366, maxWeeklyInterval: 52, maxMonthlyInterval: 5 } as const

/** Grösster Zeitraum der belegten Ressourcen in Tagen (Server: `OrderAssignmentRules.MaxBusyRangeDays`). */
export const busyRangeMaxDays = 400

// ---------------------------------------------------------------------------------------------
// Datensätze
// ---------------------------------------------------------------------------------------------

/** Eine Zuteilung (Server: `OrderTaskAssignmentDto`). Daten «JJJJ-MM-TT», Zeiten «HH:mm:ss». */
export interface TaskAssignment {
  id: string
  taskId: string
  /** `resourceKinds`. */
  resourceKind: number
  resourceId: string
  /** «Fähigkeit» (bei Fahrzeugen der Fahrzeugtyp). */
  functionId: string | null
  dateFrom: string
  dateTo: string
  depotTimeFrom: string | null
  depotTimeTo: string | null
  customerTimeFrom: string | null
  customerTimeTo: string | null
  isWish: boolean
  isLeader: boolean
  isScheduled: boolean
  /** 0 nein, 1 disponiert, ab 2 vor Löschen geschützt. */
  scheduleState: number
  isDeletable: boolean
  smsStatus: number
  agencyOrderId: string | null
  version: number
}

/** Angaben des Dialogs «Ressource auswählen» (Server: `NewTaskAssignment`). */
export interface NewTaskAssignment {
  resourceKind: number
  resourceId: string
  functionId: string | null
  dateFrom: string
  dateTo: string | null
  depotTimeFrom: string | null
  depotTimeTo: string | null
  customerTimeFrom: string | null
  customerTimeTo: string | null
}

/** Eine belegte Ressource (Server: `BusyResourceDto`). */
export interface BusyResource {
  assignmentId: string
  orderTaskId: string
  resourceKind: number
  resourceId: string
  dateFrom: string
  dateTo: string
  /** Zeitfenster am Tag; `null` = ganzer Tag. */
  timeFrom: string | null
  timeTo: string | null
  isWish: boolean
  isScheduled: boolean
}

/** Antwort auf «Neu» (Server: `TaskAssignmentAdded`): Überschneidungen warnen nur. */
export interface AssignmentAdded {
  id: string
  overlaps: BusyResource[]
}

/** Angaben des Dialogs «Bestellung kopieren» (Server: `CreateTaskSeriesRequest`). */
export interface SeriesInput {
  from: string
  to: string
  /** Wochentage wie in .NET: 0 Sonntag, 1 Montag … 6 Samstag. */
  weekdays: number[]
  interval: number
  /** 0 wöchentlich, 1 monatlich. */
  mode: 0 | 1
  scheduleImmediately: boolean
}

/** Ergebnis der Serie (Server: `TaskSeriesCreated`). */
export interface SeriesCreated {
  taskIds: string[]
  dates: string[]
  scheduled: boolean
}

// ---------------------------------------------------------------------------------------------
// Lesen der Antworten
// ---------------------------------------------------------------------------------------------

const listOf = (value: unknown): unknown[] => (Array.isArray(value) ? value : isRaw(value) && Array.isArray(value.items) ? value.items : [])

const textsOfList = (value: unknown): string[] => (Array.isArray(value) ? value.filter((entry): entry is string => typeof entry === 'string') : [])

export function assignmentOf(value: unknown): TaskAssignment {
  const a = rawOf(value)
  const dateFrom = dateOf(a.dateFrom) ?? ''
  return {
    id: textOf(a.id),
    taskId: textOf(a.taskId),
    resourceKind: numberOf(a.resourceKind, resourceKinds.employee),
    resourceId: textOf(a.resourceId),
    functionId: idOf(a.functionId),
    dateFrom,
    dateTo: dateOf(a.dateTo) ?? dateFrom,
    depotTimeFrom: timeOf(a.depotTimeFrom),
    depotTimeTo: timeOf(a.depotTimeTo),
    customerTimeFrom: timeOf(a.customerTimeFrom),
    customerTimeTo: timeOf(a.customerTimeTo),
    isWish: boolOf(a.isWish),
    isLeader: boolOf(a.isLeader),
    isScheduled: boolOf(a.isScheduled),
    scheduleState: numberOf(a.scheduleState),
    isDeletable: a.isDeletable === undefined ? numberOf(a.scheduleState) < 2 : boolOf(a.isDeletable),
    smsStatus: numberOf(a.smsStatus),
    agencyOrderId: idOf(a.agencyOrderId),
    version: numberOf(a.version),
  }
}

function busyOf(value: unknown): BusyResource {
  const b = rawOf(value)
  const dateFrom = dateOf(b.dateFrom) ?? ''
  return {
    assignmentId: textOf(b.assignmentId),
    orderTaskId: textOf(b.orderTaskId),
    resourceKind: numberOf(b.resourceKind),
    resourceId: textOf(b.resourceId),
    dateFrom,
    dateTo: dateOf(b.dateTo) ?? dateFrom,
    timeFrom: timeOf(b.timeFrom),
    timeTo: timeOf(b.timeTo),
    isWish: boolOf(b.isWish),
    isScheduled: boolOf(b.isScheduled),
  }
}

// ---------------------------------------------------------------------------------------------
// Schlüssel im Abfrage-Cache
// ---------------------------------------------------------------------------------------------

/** Unter den Etappen des Auftrags: `refreshParts` der Maske liest sie mit neu. */
export const taskAssignmentsQueryKey = (orderId: string, taskId: string) => [...ordersQueryKey, 'tasks', orderId, 'assignments', taskId] as const
export const busyResourcesQueryPrefix = [...ordersQueryKey, 'busy'] as const
export const busyResourcesQueryKey = (from: string, to: string, timeFrom: string | null, timeTo: string | null, kind: number) =>
  [...busyResourcesQueryPrefix, from, to, timeFrom ?? '', timeTo ?? '', kind] as const

// ---------------------------------------------------------------------------------------------
// Aufrufe
// ---------------------------------------------------------------------------------------------

const task = (orderId: string, taskId: string) => `/order/orders/${orderId}/tasks/${taskId}`

export const assignmentApi = {
  list: async (orderId: string, taskId: string): Promise<TaskAssignment[]> => listOf(await api<unknown>(`${task(orderId, taskId)}/assignments`)).map(assignmentOf),

  /** «Neu» im Dialog «Ressource auswählen»: eine Wunsch-Zuteilung. */
  add: async (orderId: string, taskId: string, input: NewTaskAssignment): Promise<AssignmentAdded> => {
    const r = rawOf(await api<unknown>(`${task(orderId, taskId)}/assignments`, { method: 'POST', body: input }))
    return { id: textOf(r.id), overlaps: listOf(r.overlaps).map(busyOf) }
  },

  /** Spalte «Fähigkeit»: die einzige änderbare Angabe einer Zuteilung. */
  updateFunction: (orderId: string, taskId: string, assignment: TaskAssignment, functionId: string | null) =>
    api<void>(`${task(orderId, taskId)}/assignments/${assignment.id}/function`, { method: 'PUT', body: { version: assignment.version, functionId } }),

  remove: (orderId: string, taskId: string, assignment: TaskAssignment) =>
    api<void>(`${task(orderId, taskId)}/assignments/${assignment.id}?version=${assignment.version}`, { method: 'DELETE' }),

  /** Belegte Ressourcen im Zeitraum (beide Tage eingeschlossen); ohne Zeiten der ganze Tag. */
  busy: async (from: string, to: string, timeFrom: string | null, timeTo: string | null, kind: number): Promise<BusyResource[]> => {
    const query = new URLSearchParams({ from, to, kind: String(kind) })
    if (timeFrom !== null && timeTo !== null) {
      query.set('timeFrom', timeFrom.slice(0, 5))
      query.set('timeTo', timeTo.slice(0, 5))
    }
    return listOf(await api<unknown>(`/order/assignments/busy?${query.toString()}`)).map(busyOf)
  },

  /** «Disponieren» mit der Versionsmarke der Etappe. */
  schedule: (orderId: string, taskId: string, version: number) => api<void>(`${task(orderId, taskId)}/schedule`, { method: 'POST', body: { version } }),

  /** «Bestellung kopieren» (Serie). */
  series: async (orderId: string, taskId: string, input: SeriesInput): Promise<SeriesCreated> => {
    const r = rawOf(await api<unknown>(`${task(orderId, taskId)}/series`, { method: 'POST', body: input }))
    return { taskIds: textsOfList(r.taskIds), dates: textsOfList(r.dates).map((date) => date.slice(0, 10)), scheduled: boolOf(r.scheduled) }
  },
}

// ---------------------------------------------------------------------------------------------
// Belegung (wie der Server, `AssignmentOccupancy`)
// ---------------------------------------------------------------------------------------------

/** Schneiden sich zwei Zeitfenster am Tag? Ein fehlendes Fenster ist der ganze Tag; Berühren zählt nicht. */
export function windowsOverlap(aFrom: string | null, aTo: string | null, bFrom: string | null, bTo: string | null): boolean {
  if (aFrom === null || aTo === null || bFrom === null || bTo === null) {
    return true
  }
  const start = (value: string) => value.slice(0, 5)
  return start(aFrom) < start(bTo) && start(bFrom) < start(aTo)
}

/** Liegt der Tag im Zeitraum (beide Tage eingeschlossen)? Daten «JJJJ-MM-TT» vergleichen sich als Text. */
export const isDayInRange = (day: string, from: string, to: string): boolean => day >= from && day <= to

/** Tage zwischen zwei Daten «JJJJ-MM-TT». */
export function daysBetween(from: string, to: string): number {
  const start = Date.parse(`${from}T00:00:00Z`)
  const end = Date.parse(`${to}T00:00:00Z`)
  return Number.isNaN(start) || Number.isNaN(end) ? 0 : Math.round((end - start) / 86_400_000)
}

/** Datum «JJJJ-MM-TT» um Tage verschoben. */
export function addDays(date: string, days: number): string {
  const value = Date.parse(`${date}T00:00:00Z`)
  return Number.isNaN(value) ? date : new Date(value + days * 86_400_000).toISOString().slice(0, 10)
}

/** Wochentag eines Datums «JJJJ-MM-TT» wie in .NET: 0 Sonntag … 6 Samstag. */
export function weekdayOf(date: string): number {
  const value = Date.parse(`${date}T00:00:00Z`)
  return Number.isNaN(value) ? 1 : new Date(value).getUTCDay()
}
