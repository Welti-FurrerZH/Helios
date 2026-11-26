import { api, ApiError } from '../../../lib/api'

// Schnittstelle der Maske «Disposition» (Original: Context «Scheduling») zu den Routen unter
// `api/v1/disposition/board` (Entwurf Disposition 8.3, Paket D2). Die Tafel hat keine eigenen
// Tabellen: Gelesen wird ein Lesemodell (3.3), geschrieben wird je Etappe mit ihrer Versionsmarke.
//
// Die Antworten werden beim Lesen auf die Typen unten gebracht: Fehlende Angaben erhalten eine
// Vorgabe, Aufzählungen dürfen als Zahl oder als Name kommen. So bleibt die Maske lesbar, solange
// Server und Oberfläche aus gleichzeitig gebauten Paketen stammen.

// ---------------------------------------------------------------------------------------------
// Feste Werte
// ---------------------------------------------------------------------------------------------

/** Rechte der Tafel (Server: `DispositionPermissions`); die API prüft sie ebenfalls. */
export const boardPermissions = {
  view: 'disposition.board.view',
  edit: 'disposition.board.edit',
} as const

/** Art einer Ressource (wie im Auftrag, `OrderResourceKinds`). */
export const resourceKinds = { employee: 1, vehicle: 2, agencyEmployee: 3, agencyVehicle: 4 } as const

/** Mitarbeiter oder Agenturmitarbeiter; sonst Fahrzeug. */
export const isPersonKind = (kind: number): boolean => kind === resourceKinds.employee || kind === resourceKinds.agencyEmployee

/** Gruppen der Ressourcen wie in der Legende des Originals (Entwurf 2.3). */
export const resourceGroups = { employeeFix: 101, vehicleFix: 102, employeeTemp: 103, partner: 104, agencyEmployee: 105, agencyVehicle: 106 } as const

/** Modus, in dem eine Etappe gespeichert wird (Server: `BoardTaskMode`). */
export const boardTaskModes = { reset: 0, temporary: 1, locked: 2 } as const
export type BoardTaskMode = (typeof boardTaskModes)[keyof typeof boardTaskModes]

/** Zustand der Etappe in der Tafel (Entwurf 3.4). */
export type BoardTaskState = 'open' | 'temporary' | 'scheduled' | 'beyond'

/** Vollständigkeit nach Bedarf (Regel R-07). */
export type BoardCompleteness = 'complete' | 'incomplete' | 'notRated'

/** Status der Etappe (Liste 1092), soweit die Tafel sie kennt. */
export const taskStatus = { captured: 15, temporary: 24, scheduled: 25, reported: 30 } as const

/** Übertragungsstatus des mobilen Arbeitspapiers (Legende 5001 bis 5054, Entwurf 2.3). */
export const transferStatus = { none: 0, marked: 1, inPortal: 5, autoClosed: 9, rejected: 10, running: 50, finished: 54 } as const

/** Typgruppen, deren Texte die Tafel anzeigt. */
export const boardTypeGroups = { employeeLeave: 1024, vehicleLeave: 1155, addressKind: 1106, license: 1047 } as const

/** Namen der Geschäftsregeln, mit denen die API ablehnt (Entwurf 8.3). */
export const boardRules = {
  locked: 'disposition.board.locked',
  beyond: 'disposition.board.beyond',
  functionRequired: 'disposition.board.function_required',
  leaderSingle: 'disposition.board.leader_single',
  timeWindow: 'disposition.board.time_window',
  lockIncomplete: 'disposition.board.lock_incomplete',
  duplicateResource: 'disposition.board.duplicate_resource',
  conflicts: 'disposition.board.conflicts',
  departmentNotAllowed: 'disposition.board.department_not_allowed',
} as const

/** Lehnt die API wegen Konflikten ab, die sich mit einer Bestätigung übergehen lassen (R-24)? */
export const isConflictsRejection = (error: ApiError): boolean =>
  error.code === boardRules.conflicts || error.details.some((detail) => detail.rule === boardRules.conflicts || detail.code === boardRules.conflicts)

// ---------------------------------------------------------------------------------------------
// Datensätze (Daten «JJJJ-MM-TT», Zeiten «HH:mm:ss»)
// ---------------------------------------------------------------------------------------------

/** Bedarfszeile einer Etappe (Server: `BoardDemandDto`). */
export interface BoardDemand {
  functionId: string | null
  /** Bezeichnung der Funktion, falls der Server sie mitliefert; sonst aus `Board.functions`. */
  functionName: string
  /** 1 Person, 2 Fahrzeug. */
  kind: number
  /** Verlangte Bewilligung als Text; leer ohne. */
  license: string
  /** Nummer der verlangten Bewilligung (Typ 1047); 0 ohne. Die Maske beschriftet sie aus der Typenliste. */
  licenseTypeNumber: number
  quantity: number
  assigned: number
  missing: number
}

/** Zuteilung einer Etappe (Server: `BoardAssignmentDto`). */
export interface BoardAssignment {
  /** `null` bei einem Vorschlag, der noch nicht gespeichert ist. */
  assignmentId: string | null
  resourceKind: number
  resourceId: string
  resourceName: string
  functionId: string | null
  timeFrom: string | null
  timeTo: string | null
  isLeader: boolean
  isWish: boolean
  isScheduled: boolean
  isNotified: boolean
  smsStatus: number
  smsRemarks: string
  mobile: string
  locationId: string | null
  agencyOrderId: string | null
  /** Vor dem Entfernen geschützt (Stand ≥ 2). */
  isProtected: boolean
}

/** Lade- oder Abladeadresse einer Etappe (Server: `BoardAddressDto`). */
export interface BoardAddress {
  /** Art der Adresse (Typ 1106). */
  kind: number
  company: string
  name: string
  zip: string
  city: string
  street: string
  floor: string
}

/** Etappe der Tafel (Server: `BoardTaskDto`). */
export interface BoardTask {
  taskId: string
  version: number
  orderId: string
  orderNumber: number
  taskNumber: number
  name: string
  orderTitle: string
  customerId: string | null
  customerName: string
  customerPriority: number
  customerCity: string
  recipientName: string
  dossierId: string | null
  dossierNumber: number | null
  customerReference: string
  copiedFromLabel: string
  dateFrom: string
  dateTo: string | null
  depotTimeFrom: string | null
  depotTimeTo: string | null
  customerTimeFrom: string | null
  customerTimeTo: string | null
  status: number
  orderStatus: number
  isLocked: boolean
  isTemporarilyScheduled: boolean
  isOption: boolean
  isOpportunitySlip: boolean
  transferStatus: number
  dispoLocationId: string | null
  completeness: BoardCompleteness
  demand: BoardDemand[]
  assignments: BoardAssignment[]
  addresses: BoardAddress[]
  dispoRemarks: string
  volume: string
  heavyItems: string
  auxiliaryMaterial: string
  assembly: string
  packing: string
  instructions: string
  dateTimeText: string
  /** Nicht gesperrt durch Status ≥ 30 (R-12). */
  canEdit: boolean
}

/** Ressource der Tafel (Server: `BoardResourceDto`). */
export interface BoardResource {
  resourceKind: number
  resourceId: string
  name: string
  /** 101 bis 106 (`resourceGroups`). */
  group: number
  departmentId: string | null
  isPartnerDepartment: boolean
  mainFunctionId: string | null
  points: number
  sortOrder: number
  mobile: string
  isNotified: boolean
}

/** Ausfall einer Ressource an einem Tag (Server: `BoardAbsenceDto`). */
export interface BoardAbsence {
  resourceKind: number
  resourceId: string
  date: string
  timeFrom: string | null
  timeTo: string | null
  /** Art des Ausfalls: Nummer des Typs 1024 (Mitarbeiter) bzw. 1155 (Fahrzeug); `null` ohne Angabe. */
  leaveType: number | null
  /** Kürzel der Art, falls der Server es mitliefert. */
  leaveAbbreviation: string
  /** Bezeichnung der Art, falls der Server sie mitliefert. */
  leaveName: string
}

/** «Einsatz in Auftrag»: Zuteilung auf einer Etappe, die nicht in der Tafel steht (Server: `BoardOutsideJobDto`). */
export interface BoardOutsideJob {
  resourceKind: number
  resourceId: string
  taskId: string
  dateFrom: string
  dateTo: string
  timeFrom: string | null
  timeTo: string | null
  isWish: boolean
  label: string
}

/** Funktion zur Wahl je Zuteilung (Server: `BoardFunctionDto`). */
export interface BoardFunction {
  id: string
  name: string
  kind: number
  isForVehicles: boolean
  isActive: boolean
}

/** Lesemodell der Tafel (Server: `BoardDto`). */
export interface Board {
  from: string
  days: number
  departmentId: string
  partnerDepartmentIds: string[]
  tasks: BoardTask[]
  untimedTasks: BoardTask[]
  untimedTruncated: boolean
  resources: BoardResource[]
  absences: BoardAbsence[]
  outsideJobs: BoardOutsideJob[]
  functions: BoardFunction[]
}

/** Was die Tafel gerade kann (Server: `BoardCapabilitiesDto`). */
export interface BoardCapabilities {
  orders: boolean
  resources: boolean
  names: boolean
  proposal: boolean
  sms: boolean
  mobileTransfer: boolean
  leaveTypesVisible: boolean
}

/** Vorgabe, solange die Fähigkeiten nicht gelesen werden konnten: Tafel im manuellen Modus, ohne Zusatzdienste. */
export const defaultCapabilities: BoardCapabilities = {
  orders: true,
  resources: true,
  names: true,
  proposal: false,
  sms: false,
  mobileTransfer: false,
  leaveTypesVisible: true,
}

/** Zuteilung, wie sie gespeichert wird (Server: `BoardResourceChange`). */
export interface BoardResourceChange {
  resourceKind: number
  resourceId: string
  functionId: string | null
  timeFrom: string | null
  timeTo: string | null
  isLeader: boolean
  isNotified: boolean
  smsStatus: number
  smsRemarks: string | null
  mobile: string | null
  locationId: string | null
}

/** Stand einer Etappe, wie er gespeichert wird (Server: `BoardTaskChange`). */
export interface BoardTaskChange {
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
  resources: BoardResourceChange[]
}

/** Konflikt einer geplanten Zuteilung (Server: `BoardConflictDto`, Regel R-22). */
export interface BoardConflict {
  resourceKind: number
  resourceId: string
  /** `absence_full_day`, `absence`, `assignment`, `agency_period`, `inactive`. */
  kind: string
  date: string
  timeFrom: string | null
  timeTo: string | null
  otherTaskId: string | null
  text: string
}

/** Ergebnis je Etappe eines Sammelbefehls (Server: `TaskStateResult`). */
export interface TaskStateResult {
  taskId: string
  succeeded: boolean
  message: string | null
}

/** Rechte der Schnittstelle zum Tablet (Server: `TabletPermissions`); «Transfer manuell» verlangt dazu das Ändern der Tafel. */
export const tabletTransferPermissions = {
  view: 'tablet.transfer.view',
  send: 'tablet.transfer.send',
} as const

/**
 * Zeile des Dialogs «Transferstatus» in der Reihenfolge der Spalten des Originals (Server:
 * `MobileTransferLogRow`). `occurredAt` ist ein Zeitpunkt in UTC (ISO).
 */
export interface TabletLogRow {
  /** Spalte «ID»: Nummer des Laufs; 0 ohne. */
  runNumber: number
  /** Spalte «Auftrags-Nr.»: Kennung auf dem Tablet («300-00001-A1»). */
  orderNumber: string
  occurredAt: string
  remarks: string
  /** Spalte «Typ». */
  kind: string
  /** Spalte «Fehler»; leer ohne. */
  error: string
}

// ---------------------------------------------------------------------------------------------
// Antworten auf die Typen bringen
// ---------------------------------------------------------------------------------------------

type Raw = Record<string, unknown>

const isRaw = (value: unknown): value is Raw => typeof value === 'object' && value !== null && !Array.isArray(value)
const rawOf = (value: unknown): Raw => (isRaw(value) ? value : {})
const listOf = (value: unknown): unknown[] => (Array.isArray(value) ? value : [])

/** Erster vorhandener Wert unter einem der Namen. */
const field = (source: Raw, ...names: string[]): unknown => {
  for (const name of names) {
    if (source[name] !== undefined && source[name] !== null) {
      return source[name]
    }
  }
  return undefined
}

const textOf = (value: unknown): string => (typeof value === 'string' ? value : typeof value === 'number' ? String(value) : '')

const numberOf = (value: unknown, fallback = 0): number => {
  if (typeof value === 'number' && Number.isFinite(value)) {
    return value
  }
  if (typeof value === 'string' && value.trim() !== '' && Number.isFinite(Number(value))) {
    return Number(value)
  }
  return fallback
}

const numberOrNull = (value: unknown): number | null => {
  const parsed = numberOf(value, Number.NaN)
  return Number.isNaN(parsed) ? null : parsed
}

const boolOf = (value: unknown): boolean => value === true

const emptyId = '00000000-0000-0000-0000-000000000000'
const idOf = (value: unknown): string | null => (typeof value === 'string' && value !== '' && value !== emptyId ? value : null)

const dateOf = (value: unknown): string | null => (typeof value === 'string' && value.length >= 10 ? value.slice(0, 10) : null)

const timeOf = (value: unknown): string | null => {
  if (typeof value !== 'string' || value === '') {
    return null
  }
  const time = value.includes('T') ? value.slice(value.indexOf('T') + 1) : value
  return time.length === 5 ? `${time}:00` : time.slice(0, 8)
}

/** Vollständigkeit als Name oder als Zahl in der Reihenfolge der Aufzählung (Complete, Incomplete, NotRated). */
function completenessOf(value: unknown, demand: readonly BoardDemand[]): BoardCompleteness {
  const names: BoardCompleteness[] = ['complete', 'incomplete', 'notRated']
  if (typeof value === 'number') {
    return names[value] ?? 'notRated'
  }
  if (typeof value === 'string') {
    const lower = value.toLowerCase()
    return lower === 'complete' ? 'complete' : lower === 'incomplete' ? 'incomplete' : 'notRated'
  }
  // Ohne Angabe aus dem Bedarf (Regel R-07).
  return demand.length === 0 ? 'notRated' : demand.some((row) => row.missing > 0) ? 'incomplete' : 'complete'
}

function demandOf(value: unknown): BoardDemand {
  const d = rawOf(value)
  const quantity = numberOf(field(d, 'quantity', 'required'))
  const assigned = numberOf(field(d, 'assigned', 'assignedCount'))
  return {
    functionId: idOf(d.functionId),
    functionName: textOf(field(d, 'functionName', 'name')),
    kind: numberOf(field(d, 'kind', 'resourceKind'), 1),
    license: textOf(field(d, 'licenseName', 'license', 'licenseTypeName')),
    licenseTypeNumber: numberOf(d.licenseTypeNumber),
    quantity,
    assigned,
    missing: numberOf(field(d, 'missing', 'missingCount'), Math.max(0, quantity - assigned)),
  }
}

function assignmentOf(value: unknown): BoardAssignment {
  const a = rawOf(value)
  return {
    assignmentId: idOf(field(a, 'assignmentId', 'id')),
    resourceKind: numberOf(a.resourceKind, resourceKinds.employee),
    resourceId: textOf(a.resourceId),
    resourceName: textOf(a.resourceName),
    functionId: idOf(a.functionId),
    timeFrom: timeOf(a.timeFrom),
    timeTo: timeOf(a.timeTo),
    isLeader: boolOf(a.isLeader),
    isWish: boolOf(a.isWish),
    isScheduled: boolOf(a.isScheduled),
    isNotified: boolOf(a.isNotified),
    smsStatus: numberOf(a.smsStatus),
    smsRemarks: textOf(a.smsRemarks),
    mobile: textOf(a.mobile),
    locationId: idOf(a.locationId),
    agencyOrderId: idOf(a.agencyOrderId),
    isProtected: boolOf(a.isProtected),
  }
}

function addressOf(value: unknown): BoardAddress {
  const a = rawOf(value)
  return {
    kind: numberOf(field(a, 'kind', 'kindNumber')),
    company: textOf(a.company),
    name: [textOf(a.firstName), textOf(a.name)].filter((part) => part !== '').join(' '),
    zip: textOf(a.zip),
    city: textOf(a.city),
    street: textOf(a.street),
    floor: textOf(a.floor),
  }
}

function taskOf(value: unknown): BoardTask {
  const t = rawOf(value)
  const status = numberOf(t.status, taskStatus.captured)
  const demand = listOf(t.demand).map(demandOf)
  return {
    taskId: textOf(field(t, 'taskId', 'id')),
    version: numberOf(t.version),
    orderId: textOf(t.orderId),
    orderNumber: numberOf(t.orderNumber),
    taskNumber: numberOf(t.taskNumber),
    name: textOf(field(t, 'name', 'taskName')),
    orderTitle: textOf(t.orderTitle),
    customerId: idOf(t.customerId),
    customerName: textOf(t.customerName),
    customerPriority: numberOf(t.customerPriority),
    customerCity: textOf(t.customerCity),
    recipientName: textOf(t.recipientName),
    dossierId: idOf(t.dossierId),
    dossierNumber: numberOrNull(t.dossierNumber),
    customerReference: textOf(t.customerReference),
    copiedFromLabel: textOf(t.copiedFromLabel),
    dateFrom: dateOf(t.dateFrom) ?? '',
    dateTo: dateOf(t.dateTo),
    depotTimeFrom: timeOf(t.depotTimeFrom),
    depotTimeTo: timeOf(t.depotTimeTo),
    customerTimeFrom: timeOf(t.customerTimeFrom),
    customerTimeTo: timeOf(t.customerTimeTo),
    status,
    orderStatus: numberOf(t.orderStatus, status),
    isLocked: boolOf(t.isLocked),
    isTemporarilyScheduled: boolOf(t.isTemporarilyScheduled),
    isOption: boolOf(t.isOption),
    isOpportunitySlip: boolOf(t.isOpportunitySlip),
    transferStatus: numberOf(t.transferStatus),
    dispoLocationId: idOf(t.dispoLocationId),
    completeness: completenessOf(t.completeness, demand),
    demand,
    assignments: listOf(t.assignments).map(assignmentOf),
    addresses: listOf(t.addresses).map(addressOf),
    dispoRemarks: textOf(t.dispoRemarks),
    volume: textOf(t.volume),
    heavyItems: textOf(t.heavyItems),
    auxiliaryMaterial: textOf(t.auxiliaryMaterial),
    assembly: textOf(t.assembly),
    packing: textOf(t.packing),
    instructions: textOf(t.instructions),
    dateTimeText: textOf(t.dateTimeText),
    canEdit: t.canEdit === undefined ? status < taskStatus.reported : boolOf(t.canEdit),
  }
}

function resourceOf(value: unknown): BoardResource {
  const r = rawOf(value)
  const kind = numberOf(r.resourceKind, resourceKinds.employee)
  const fallbackGroup =
    kind === resourceKinds.vehicle ? resourceGroups.vehicleFix
    : kind === resourceKinds.agencyEmployee ? resourceGroups.agencyEmployee
    : kind === resourceKinds.agencyVehicle ? resourceGroups.agencyVehicle
    : resourceGroups.employeeFix
  return {
    resourceKind: kind,
    resourceId: textOf(r.resourceId),
    name: textOf(r.name),
    group: numberOf(r.group, fallbackGroup),
    departmentId: idOf(r.departmentId),
    isPartnerDepartment: boolOf(r.isPartnerDepartment),
    mainFunctionId: idOf(r.mainFunctionId),
    points: numberOf(r.points),
    sortOrder: numberOf(r.sortOrder),
    mobile: textOf(r.mobile),
    isNotified: boolOf(r.isNotified),
  }
}

function absenceOf(value: unknown): BoardAbsence {
  const a = rawOf(value)
  return {
    resourceKind: numberOf(a.resourceKind, resourceKinds.employee),
    resourceId: textOf(a.resourceId),
    date: dateOf(a.date) ?? '',
    timeFrom: timeOf(a.timeFrom),
    timeTo: timeOf(a.timeTo),
    leaveType: numberOrNull(field(a, 'leaveType', 'leaveTypeNumber')),
    leaveAbbreviation: textOf(field(a, 'leaveAbbreviation', 'leaveTypeAbbreviation', 'abbreviation', 'leaveCode')),
    leaveName: textOf(field(a, 'leaveName', 'leaveTypeName', 'leaveText', 'name')),
  }
}

function outsideJobOf(value: unknown): BoardOutsideJob {
  const j = rawOf(value)
  const dateFrom = dateOf(j.dateFrom) ?? ''
  return {
    resourceKind: numberOf(j.resourceKind, resourceKinds.employee),
    resourceId: textOf(j.resourceId),
    taskId: textOf(j.taskId),
    dateFrom,
    dateTo: dateOf(j.dateTo) ?? dateFrom,
    timeFrom: timeOf(j.timeFrom),
    timeTo: timeOf(j.timeTo),
    isWish: boolOf(j.isWish),
    label: textOf(j.label),
  }
}

function functionOf(value: unknown): BoardFunction {
  const f = rawOf(value)
  return { id: textOf(f.id), name: textOf(f.name), kind: numberOf(f.kind), isForVehicles: boolOf(f.isForVehicles), isActive: f.isActive === undefined ? true : boolOf(f.isActive) }
}

function boardOf(value: unknown, request: { date: string; departmentId: string; days: number }): Board {
  const b = rawOf(value)
  return {
    from: dateOf(b.from) ?? request.date,
    days: numberOf(b.days, request.days),
    departmentId: idOf(b.departmentId) ?? request.departmentId,
    partnerDepartmentIds: listOf(b.partnerDepartmentIds).flatMap((entry) => (typeof entry === 'string' ? [entry] : [])),
    tasks: listOf(b.tasks).map(taskOf).filter((task) => task.taskId !== ''),
    untimedTasks: listOf(b.untimedTasks).map(taskOf).filter((task) => task.taskId !== ''),
    untimedTruncated: boolOf(b.untimedTruncated),
    resources: listOf(b.resources).map(resourceOf).filter((resource) => resource.resourceId !== ''),
    absences: listOf(b.absences).map(absenceOf),
    outsideJobs: listOf(b.outsideJobs).map(outsideJobOf),
    functions: listOf(b.functions).map(functionOf),
  }
}

function conflictOf(value: unknown): BoardConflict {
  const c = rawOf(value)
  return {
    resourceKind: numberOf(c.resourceKind, resourceKinds.employee),
    resourceId: textOf(c.resourceId),
    kind: textOf(c.kind),
    date: dateOf(c.date) ?? '',
    timeFrom: timeOf(c.timeFrom),
    timeTo: timeOf(c.timeTo),
    otherTaskId: idOf(c.otherTaskId),
    text: textOf(c.text),
  }
}

function capabilitiesOf(value: unknown): BoardCapabilities {
  const c = rawOf(value)
  const flag = (name: keyof BoardCapabilities) => (c[name] === undefined ? defaultCapabilities[name] : boolOf(c[name]))
  return {
    orders: flag('orders'),
    resources: flag('resources'),
    names: flag('names'),
    proposal: flag('proposal'),
    sms: flag('sms'),
    mobileTransfer: flag('mobileTransfer'),
    leaveTypesVisible: flag('leaveTypesVisible'),
  }
}

export const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', failure instanceof Error ? failure.message : String(failure), []))

// ---------------------------------------------------------------------------------------------
// Schlüssel im Abfrage-Cache
// ---------------------------------------------------------------------------------------------

export const boardQueryPrefix = ['disposition', 'board'] as const
export const boardQueryKey = (date: string, departmentId: string, days: number) => [...boardQueryPrefix, 'data', date, departmentId, days] as const
export const boardCapabilitiesQueryKey = [...boardQueryPrefix, 'capabilities'] as const
/** Alle gelesenen Tafeln (jeder Tag, Bereich, Ansicht). */
export const boardDataQueryPrefix = [...boardQueryPrefix, 'data'] as const
export const boardTabletLogQueryKey = (taskId: string) => [...boardQueryPrefix, 'tablet-log', taskId] as const
export const boardDepartmentsQueryKey = ['systemadmin', 'departments', 'options', { schedulingOnly: true }] as const

// ---------------------------------------------------------------------------------------------
// Aufrufe
// ---------------------------------------------------------------------------------------------

const base = '/disposition/board'

export const boardApi = {
  /** `GetBoard`: Tag (`days` = 1) oder Woche (`days` = 7) eines Dispositionsbereichs. */
  get: async (date: string, departmentId: string, days: number): Promise<Board> => {
    const query = new URLSearchParams({ date, departmentId, days: String(days) })
    return boardOf(await api<unknown>(`${base}?${query.toString()}`), { date, departmentId, days })
  },

  /** `GetBoardCapabilities`. */
  capabilities: async (): Promise<BoardCapabilities> => capabilitiesOf(await api<unknown>(`${base}/capabilities`)),

  /**
   * `SaveTaskScheduling`: speichert eine Etappe mit der Versionsmarke, auf der die Eingaben beruhen.
   * Liefert die bestätigten Konflikte zur Anzeige. Konflikte ohne `acceptConflicts` lehnt die API mit
   * der Regel `disposition.board.conflicts` ab.
   */
  saveTask: async (taskId: string, version: number, change: BoardTaskChange, acceptConflicts: boolean): Promise<BoardConflict[]> => {
    const response = rawOf(await api<unknown>(`${base}/tasks/${taskId}/scheduling`, { method: 'POST', body: { version, change, acceptConflicts } }))
    return listOf(response.conflicts).map(conflictOf)
  },

  /** `SetTasksState`: «Auftrag disponieren» (`locked`) und «Auftragsstatus zurücksetzen» (`reset`) für mehrere Etappen. */
  setTasksState: async (tasks: { taskId: string; version: number }[], mode: BoardTaskMode): Promise<TaskStateResult[]> => {
    const response = await api<unknown>(`${base}/tasks/state`, { method: 'POST', body: { tasks, mode } })
    return listOf(response).map((entry) => {
      const r = rawOf(entry)
      const message = textOf(r.message)
      return { taskId: textOf(r.taskId), succeeded: boolOf(r.succeeded), message: message === '' ? null : message }
    })
  },

  /** `CheckBoardConflicts`: Konflikte der geplanten Zuteilungen einer Etappe (Regel R-22). */
  checkConflicts: async (taskId: string, dateFrom: string, dateTo: string | null, resources: BoardResourceChange[]): Promise<BoardConflict[]> =>
    listOf(await api<unknown>(`${base}/conflicts`, { method: 'POST', body: { taskId, dateFrom, dateTo, resources } })).map(conflictOf),

  /**
   * `TransferTaskToTablet` («Transfer manuell»): sendet die gespeicherte Etappe an das Tablet. Liefert den
   * Text unter dem Knopf («300-00001-A1 erfolgreich übermittelt!»); eine Ablehnung kommt als `ApiError`
   * mit dem Grund.
   */
  transferToTablet: async (taskId: string): Promise<string> =>
    textOf(rawOf(await api<unknown>(`${base}/tasks/${taskId}/tablet-transfer`, { method: 'POST' })).message),

  /** `GetTaskTransferLog` («Transferstatus»): das Protokoll der Übertragung, jüngste Zeile zuerst. */
  tabletLog: async (taskId: string): Promise<TabletLogRow[]> =>
    listOf(await api<unknown>(`${base}/tasks/${taskId}/tablet-log`)).map((entry) => {
      const r = rawOf(entry)
      return {
        runNumber: numberOf(r.runNumber),
        orderNumber: textOf(r.orderNumber),
        occurredAt: textOf(r.occurredAt),
        remarks: textOf(r.remarks),
        kind: textOf(r.kind),
        error: textOf(r.error),
      }
    }),
}
