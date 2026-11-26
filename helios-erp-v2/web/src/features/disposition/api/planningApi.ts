import { api } from '../../../lib/api'

// API der Maske «Planung» (Server: `DispositionPlanningController`, `…Disposition.Application/Planning/`).
// Reine Leseansicht: Etappen als Balken über mehrere Tage, Restmenge je Funktion und die
// Ressourcen-Übersicht je Tagesabschnitt. Gerechnet wird auf dem Server (Entwurf Disposition 5.8, 8.5).

/** Rechte der Maske (Server: `DispositionPermissions`); die API prüft sie ebenfalls. */
export const planningPermissions = {
  view: 'disposition.planning.view',
} as const

/** Gruppenschlüssel des Typs «Auftragsstatus» (Liste 1092) für das Filterfeld. */
export const planningOrderStatusGroup = 1092

/** Grösster Abstand zwischen «von» und «bis» in Tagen (Server: `PlanningGrid.MaxRangeDays`). */
export const planningMaxRangeDays = 92

/** Status «disponiert» der Etappe (Liste 1092; Server: `BoardTaskStates.ScheduledStatus`). */
export const planningScheduledStatus = 25

/** Bedarf einer Etappe an einer Funktion (Server: `BoardDemandDto`). */
export interface PlanningDemand {
  functionId: string | null
  /** Bezeichnung der Funktion, falls der Server sie mitliefert; sonst aus `Planning.functions`. */
  functionName: string
  /** 1 Person, 2 Fahrzeug. */
  kind: number
  quantity: number
}

/** Zuteilung einer Etappe (Server: `BoardAssignmentDto`; nur die Felder, die die Planung zeigt). */
export interface PlanningAssignment {
  resourceKind: number
  resourceId: string
  resourceName: string
  functionId: string | null
  isWish: boolean
}

/** Lade- oder Abladeadresse einer Etappe (Server: `BoardAddressDto`). */
export interface PlanningAddress {
  /** Art der Adresse (Typ 1106): 1 Ladeadresse, sonst Abladeadresse. */
  kind: number
  company: string
  name: string
  street: string
  zip: string
  city: string
}

/** Eine Etappe der Planung (Server: `BoardTaskDto`; nur die Felder, die die Planung zeigt). */
export interface PlanningTask {
  taskId: string
  orderId: string
  orderNumber: number
  taskNumber: number
  name: string
  orderTitle: string
  customerName: string
  customerPriority: number
  recipientName: string
  dossierNumber: number | null
  customerReference: string
  copiedFromLabel: string
  /** ISO-Datum «JJJJ-MM-TT». */
  dateFrom: string
  dateTo: string | null
  /** «HH:mm:ss» oder `null`. */
  depotTimeFrom: string | null
  depotTimeTo: string | null
  customerTimeFrom: string | null
  customerTimeTo: string | null
  status: number
  isLocked: boolean
  demand: PlanningDemand[]
  assignments: PlanningAssignment[]
  addresses: PlanningAddress[]
  dispoRemarks: string
  volume: string
  heavyItems: string
  auxiliaryMaterial: string
  assembly: string
  packing: string
  instructions: string
}

/** Aufeinanderfolgende Schritte gleicher Restmenge; ein Ende ab «23:59:59» bedeutet das Tagesende. */
export interface PlanningRun {
  from: string
  to: string
  rest: number
  /** Farbstufe 1 (≥ 11) bis 7 (unter −10). */
  band: number
}

export interface PlanningDay {
  date: string
  runs: PlanningRun[]
}

/** Zeile «Ressource»: Funktion mit verfügbarer Menge und Restmenge je Tag. */
export interface PlanningFunctionRow {
  functionId: string
  name: string
  isForVehicles: boolean
  available: number
  days: PlanningDay[]
}

/** Zeile «Ausfälle/Temporär»: Abzug (positiv) oder Agentur-Ressource (negativ). */
export interface PlanningDeduction {
  functionId: string
  date: string
  timeFrom: string | null
  timeTo: string | null
  quantity: number
}

/** Spalte der Ressourcen-Übersicht: `persons`, `vehicles` oder die Id einer Funktion. */
export interface PlanningColumn {
  key: string
  night: number
  morning: number
  afternoon: number
  evening: number
}

export interface PlanningDayParts {
  date: string
  columns: PlanningColumn[]
}

export interface Planning {
  tasks: PlanningTask[]
  untimedTasks: PlanningTask[]
  functions: PlanningFunctionRow[]
  deductions: PlanningDeduction[]
  dayParts: PlanningDayParts[]
  /** Startraster nach Anzahl Tage: 15, 30, 60 oder 180 Minuten. */
  startUnitMinutes: number
}

export interface PlanningQuery {
  /** ISO-Datum. */
  from: string
  to: string
  departmentId: string
  /** Status des Auftragskopfs; ohne Angabe 15 bis 50. */
  orderStatus: number | null
}

/** Schlüssel der Planung im Abfrage-Cache. */
export const planningQueryKey = (query: PlanningQuery) =>
  ['disposition', 'planning', query.from, query.to, query.departmentId, query.orderStatus ?? 0] as const

// ---------------------------------------------------------------------------------------------
// Antwort lesen: Die Etappen kommen als `BoardTaskDto` der Tafel. Gelesen werden nur die Felder, die
// die Planung zeigt; fehlende Angaben erhalten eine Vorgabe.
// ---------------------------------------------------------------------------------------------

type Raw = Record<string, unknown>

const rawOf = (value: unknown): Raw => (typeof value === 'object' && value !== null && !Array.isArray(value) ? (value as Raw) : {})
const listOf = (value: unknown): unknown[] => (Array.isArray(value) ? value : [])
const textOf = (value: unknown): string => (typeof value === 'string' ? value : typeof value === 'number' ? String(value) : '')
const numberOf = (value: unknown): number => (typeof value === 'number' && Number.isFinite(value) ? value : 0)
const idOf = (value: unknown): string | null => (typeof value === 'string' && value !== '' ? value : null)
const dateOf = (value: unknown): string | null => (typeof value === 'string' && value.length >= 10 ? value.slice(0, 10) : null)
const timeOf = (value: unknown): string | null => (typeof value === 'string' && /^\d{1,2}:\d{2}/.test(value) ? value : null)

function demandOf(value: unknown): PlanningDemand {
  const demand = rawOf(value)
  return { functionId: idOf(demand.functionId), functionName: textOf(demand.functionName), kind: numberOf(demand.kind), quantity: numberOf(demand.quantity) }
}

function assignmentOf(value: unknown): PlanningAssignment {
  const assignment = rawOf(value)
  return {
    resourceKind: numberOf(assignment.resourceKind),
    resourceId: textOf(assignment.resourceId),
    resourceName: textOf(assignment.resourceName),
    functionId: idOf(assignment.functionId),
    isWish: assignment.isWish === true,
  }
}

function addressOf(value: unknown): PlanningAddress {
  const address = rawOf(value)
  return {
    kind: numberOf(address.kind),
    company: textOf(address.company),
    name: textOf(address.name),
    street: textOf(address.street),
    zip: textOf(address.zip),
    city: textOf(address.city),
  }
}

function taskOf(value: unknown): PlanningTask {
  const task = rawOf(value)
  return {
    taskId: textOf(task.taskId),
    orderId: textOf(task.orderId),
    orderNumber: numberOf(task.orderNumber),
    taskNumber: numberOf(task.taskNumber),
    name: textOf(task.name),
    orderTitle: textOf(task.orderTitle),
    customerName: textOf(task.customerName),
    customerPriority: numberOf(task.customerPriority),
    recipientName: textOf(task.recipientName),
    dossierNumber: typeof task.dossierNumber === 'number' ? task.dossierNumber : null,
    customerReference: textOf(task.customerReference),
    copiedFromLabel: textOf(task.copiedFromLabel),
    dateFrom: dateOf(task.dateFrom) ?? '',
    dateTo: dateOf(task.dateTo),
    depotTimeFrom: timeOf(task.depotTimeFrom),
    depotTimeTo: timeOf(task.depotTimeTo),
    customerTimeFrom: timeOf(task.customerTimeFrom),
    customerTimeTo: timeOf(task.customerTimeTo),
    status: numberOf(task.status),
    isLocked: task.isLocked === true,
    demand: listOf(task.demand).map(demandOf),
    assignments: listOf(task.assignments).map(assignmentOf),
    addresses: listOf(task.addresses).map(addressOf),
    dispoRemarks: textOf(task.dispoRemarks),
    volume: textOf(task.volume),
    heavyItems: textOf(task.heavyItems),
    auxiliaryMaterial: textOf(task.auxiliaryMaterial),
    assembly: textOf(task.assembly),
    packing: textOf(task.packing),
    instructions: textOf(task.instructions),
  }
}

/** Antwort der API, bevor die Etappen gelesen sind. */
interface PlanningResponse extends Omit<Planning, 'tasks' | 'untimedTasks'> {
  tasks: unknown
  untimedTasks: unknown
}

const planningOf = (response: PlanningResponse): Planning => ({
  tasks: listOf(response.tasks).map(taskOf),
  untimedTasks: listOf(response.untimedTasks).map(taskOf),
  functions: response.functions ?? [],
  deductions: response.deductions ?? [],
  dayParts: response.dayParts ?? [],
  startUnitMinutes: response.startUnitMinutes,
})

const base = '/disposition/planning'

function rangeQuery(from: string, to: string, departmentId: string): URLSearchParams {
  const query = new URLSearchParams()
  query.set('from', from)
  query.set('to', to)
  query.set('departmentId', departmentId)
  return query
}

export const planningApi = {
  /** Planung eines Zeitraums und Bereichs; verlangt `disposition.planning.view`. */
  get: async (params: PlanningQuery): Promise<Planning> => {
    const query = rangeQuery(params.from, params.to, params.departmentId)
    if (params.orderStatus !== null && params.orderStatus > 0) {
      query.set('orderStatus', String(params.orderStatus))
    }
    return planningOf(await api<PlanningResponse>(`${base}?${query.toString()}`))
  },

  /** Bedarf je Tag und Tagesabschnitt (Kachel «Dispoauslastung»); verlangt nur eine Anmeldung. */
  dayParts: (params: { from: string; to: string; departmentId: string }) =>
    api<PlanningDayParts[]>(`${base}/day-parts?${rangeQuery(params.from, params.to, params.departmentId).toString()}`),
}
