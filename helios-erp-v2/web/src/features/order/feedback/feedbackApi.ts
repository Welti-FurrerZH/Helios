import { api, ApiError, type ApiErrorDetail } from '../../../lib/api'
import { dossierApi } from '../../project/dossiers/dossierApi'

// Schnittstelle der Maske «Auftragsdetail rückmelden» (Menüschlüssel `PostOrderDetail`) zu den Routen
// unter `api/v1/order/feedback` (Entwurf Rückmeldung 8.3): `…/positions` (Paket R2, Reiter
// «Auftragsdetail») und `…/tasks` (Paket R3, Reiter «Arbeitszeiten»).
//
// Die Antworten werden beim Lesen auf die Typen unten gebracht: Fehlende Angaben erhalten eine
// Vorgabe, Zeiten dürfen als «HH:mm» oder «HH:mm:ss» kommen. So bleibt die Maske lesbar, solange
// Server und Oberfläche aus gleichzeitig gebauten Paketen stammen.

// ---------------------------------------------------------------------------------------------
// Feste Werte
// ---------------------------------------------------------------------------------------------

/** Rechte der Rückmeldung (Server: `FeedbackPermissions`, RF-48); die API prüft sie ebenfalls. */
export const feedbackPermissions = {
  view: 'order.feedback.view',
  edit: 'order.feedback.edit',
  delete: 'order.feedback.delete',
} as const

/** Grenzen der Befehle (Entwurf 8.3) und der Beschreibung (3.3). */
export const feedbackLimits = { positionRowsPerSave: 500, resourceRowsPerTask: 200, description: 4000 } as const

/** Art einer Ressource (wie im Auftrag, `OrderResourceKinds`). */
export const feedbackResourceKinds = { employee: 1, vehicle: 2, agencyEmployee: 3, agencyVehicle: 4 } as const

/** Art der Artikelgruppe, soweit die Amortisation sie kennt (RF-02): 1 Verkauf, 3 Miete. */
export const materialKinds = { sale: 1, rent: 3 } as const

/** Status (Liste 1092), soweit die Maske ihn selbst setzt oder prüft. */
export const feedbackStatus = { reported: 30, invoiceCaptured: 35 } as const

/** Herkunft einer Ist-Zeile (Entwurf 3.4). */
export const feedbackOrigins = { imported: 0, screen: 1, interface: 2 } as const

// ---------------------------------------------------------------------------------------------
// Reiter der Maske
// ---------------------------------------------------------------------------------------------

/** Sprung aus einer anderen Maske (`ScreenProps.request`): Auftrag und, wenn bekannt, Etappe. */
export interface FeedbackJump {
  /** Laufnummer der Anfrage des Rahmens; dieselbe Zahl heisst dieselbe Anfrage. */
  nonce: number
  orderId: string | null
  taskId: string | null
  orderNumber: number | null
  taskNumber: number | null
}

/**
 * Was ein Reiter vom Rahmen der Maske erhält (Entwurf 8.3). Der Reiter meldet seine Aktionen an; der
 * Rahmen ruft sie aus der Werkzeugleiste und über die Tastatur (Ctrl+S, F3).
 */
export interface FeedbackTabProps {
  /** Der Reiter ist sichtbar und die Maske die gezeigte Registerkarte. */
  active: boolean
  /** Ohne `order.feedback.edit`: nur lesen. */
  readOnly: boolean
  onDirtyChange(dirty: boolean): void
  /** «Speichern»: liefert `true`, wenn nichts mehr ungespeichert ist. */
  registerSave(save: () => Promise<boolean>): void
  /** «Drucken»; ein Reiter ohne Druck meldet nichts an. */
  registerPrint?(print: () => void): void
  /** «Aktualisieren»: liest den gezeigten Stand neu; fragt bei ungespeicherten Eingaben selbst nach. */
  registerRefresh?(refresh: () => void): void
  /** «Suchen» (F3). */
  registerSearch?(search: () => void): void
  /** Verwirft ungespeicherte Eingaben ohne Nachfrage (der Rahmen hat schon gefragt). */
  registerDiscard?(discard: () => void): void
  /** Der Reiter lädt oder speichert gerade. */
  onBusyChange?(busy: boolean): void
  /** Letzter Sprung aus einer anderen Maske; der Reiter führt jede `nonce` einmal aus. */
  jump?: FeedbackJump | null
}

// ---------------------------------------------------------------------------------------------
// Datensätze (Daten «JJJJ-MM-TT», Zeiten «HH:mm»)
// ---------------------------------------------------------------------------------------------

/** Zeile des Reiters «Auftragsdetail» (Server: `PositionReportRowDto`). */
export interface PositionReportRow {
  /** `null` = Vorschlag oder noch nicht gespeicherte Zusatzposition. */
  id: string | null
  version: number
  orderId: string
  orderNumber: number
  taskId: string
  taskNumber: number
  taskDateFrom: string | null
  /** `null` = Zusatzposition aus «Hinzufügen». */
  positionId: string | null
  itemId: string
  itemNumber: string
  itemName: string
  groupTypeNumber: number
  quantity: number
  deliveredQuantity: number
  amortizedQuantity: number
  unitPrice: number
  amount: number
  /** Status der Position; Zusatzposition 30. */
  status: number
}

/** Etappe des gezeigten Auftrags für «Neue Position erstellen» (Server: `PositionReportTaskDto`). */
export interface PositionReportTask {
  taskId: string
  taskNumber: number
  dateFrom: string | null
}

/** Antwort auf «Anzeigen» (Server: `PositionReportSheetDto`). */
export interface PositionReportSheet {
  orderId: string | null
  orderNumber: number | null
  tasks: PositionReportTask[]
  rows: PositionReportRow[]
  /** Mehr als 2'000 Zeilen: der Rest fehlt (RF-14). */
  isTruncated: boolean
  /** Die interne Preisliste ist angeschlossen; sonst sind die vorgeschlagenen Preise 0. */
  priceSourceAvailable: boolean
}

/** Auswahl für «Anzeigen» (`ListPositionReports`, RF-01). */
export interface PositionReportCriteria {
  dossierId: string | null
  orderNumber: number | null
  taskNumber: number | null
}

/** Zeile von «Speichern» (Server: `PositionReportInput`). */
export interface PositionReportInput {
  id: string | null
  expectedVersion: number | null
  taskId: string
  positionId: string | null
  itemId: string
  amortizedQuantity: number
  unitPrice: number
}

/** Angaben des Dialogs «Amortisation Packmaterial drucken» (`BuildAmortizationReport`, RF-12). */
export interface AmortizationPrintInput {
  departmentId: string | null
  dateFrom: string
  dateTo: string
  dossierId: string | null
  orderNumber: number | null
  taskNumber: number | null
  percent: number
}

/** Erzeugte Liste «Amortisation Packmaterial» (Server: `FeedbackPdf`). */
export interface FeedbackPdf {
  blob: Blob
  fileName: string
  pageCount: number
}

/** Treffer der Suche im Reiter «Arbeitszeiten» (Server: `FeedbackTaskListItemDto`). */
export interface FeedbackTaskListItem {
  taskId: string
  orderId: string
  orderNumber: number
  taskNumber: number
  /** Nummer des Auftrags, aus dem dieser kopiert wurde («Referenz Auftrags-Nr.»). */
  sourceOrderNumber: number | null
  status: number
  customerId: string | null
  dossierId: string | null
  dossierNumber: number | null
  dateFrom: string | null
  dateTo: string | null
  timeFrom: string | null
  timeTo: string | null
  hasReport: boolean
}

/** Kriterien der Suche (`SearchFeedbackTasks`, RF-20 bis RF-23). */
export interface FeedbackTaskSearch {
  orderNumber: number | null
  dossierId: string | null
  dateFrom: string | null
  dateTo: string | null
  reported: boolean
  notScheduled: boolean
  page: number
  pageSize: number
}

/** Eine Seite einer Liste (Server: `PagedResult`). */
export interface FeedbackPage<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

/** Ist-Zeile oder Vorschlag aus der Zuteilung (Server: `TaskReportResourceDto`). */
export interface TaskReportResource {
  /** `null` = Vorschlag aus der Zuteilung, noch nicht gespeichert. */
  id: string | null
  assignmentId: string | null
  resourceKind: number
  resourceId: string
  functionId: string | null
  dateFrom: string | null
  dateTo: string | null
  timeFrom: string | null
  timeTo: string | null
  hoursWorked: number
  kilometres: number
  /** Pause in Stunden; kommt nur von der Schnittstelle (RF-34). */
  breakHours: number
  isInvoiced: boolean
  isPayrollTransferred: boolean
  origin: number
}

/** Etappe mit Rückmeldung und Vorschlägen (Server: `TaskFeedbackDto`). */
export interface TaskFeedback {
  taskId: string
  taskNumber: number
  taskName: string
  taskStatus: number
  /** Status 15 bis 34: die Etappe lässt sich rückmelden (RF-47). */
  isReportable: boolean
  reportId: string | null
  reportVersion: number
  reportStatus: number | null
  /** Von der Rechnung ohne Eingabe angelegt («automatisch rückgemeldet»). */
  isAutomatic: boolean
  /** Verrechnet (Status der Rückmeldung ab 35): als Ganzes nur lesbar (RF-45). */
  isLocked: boolean
  description: string
  dateFrom: string | null
  dateTo: string | null
  timeFrom: string | null
  timeTo: string | null
  /** Gespeicherte Zeilen zuerst, dann die Vorschläge. */
  resources: TaskReportResource[]
}

/** Auftrag mit allen Etappen der Rückmeldung (Server: `OrderFeedbackDto`). */
export interface OrderFeedback {
  orderId: string
  orderNumber: number
  sourceOrderNumber: number | null
  orderTitle: string
  orderStatus: number
  customerId: string | null
  dossierId: string | null
  dossierNumber: number | null
  departmentId: string | null
  selectedTaskId: string
  tasks: TaskFeedback[]
}

/** Zeile von «Speichern» einer Etappe (Server: `TaskReportResourceInput`). */
export interface TaskReportResourceInput {
  id: string | null
  assignmentId: string | null
  resourceKind: number
  resourceId: string
  functionId: string | null
  dateFrom: string
  dateTo: string | null
  timeFrom: string | null
  timeTo: string | null
  hoursWorked: number
  kilometres: number
}

/** «Speichern» einer Etappe (`SaveTaskReport`). */
export interface SaveTaskReportInput {
  /** `null`, solange die Etappe keine Rückmeldung hat. */
  expectedVersion: number | null
  description: string | null
  rows: TaskReportResourceInput[]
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

const positiveOrNull = (value: unknown): number | null => {
  const parsed = numberOrNull(value)
  return parsed !== null && parsed > 0 ? parsed : null
}

const round2 = (value: number): number => Math.round(value * 100) / 100

const boolOf = (value: unknown, fallback = false): boolean => (typeof value === 'boolean' ? value : fallback)

const emptyId = '00000000-0000-0000-0000-000000000000'
const idOf = (value: unknown): string | null => (typeof value === 'string' && value !== '' && value !== emptyId ? value : null)

const dateOf = (value: unknown): string | null => (typeof value === 'string' && value.length >= 10 ? value.slice(0, 10) : null)

/** Zeit als «HH:mm», auch aus «HH:mm:ss» oder einem Zeitstempel. */
const timeOf = (value: unknown): string | null => {
  if (typeof value !== 'string' || value === '') {
    return null
  }
  const time = value.includes('T') ? value.slice(value.indexOf('T') + 1) : value
  return /^\d{2}:\d{2}/.test(time) ? time.slice(0, 5) : null
}

function positionRowOf(value: unknown): PositionReportRow {
  const r = rawOf(value)
  // Auf zwei Stellen, wie die Eingabefelder sie zeigen: sonst gälte eine Zeile schon beim Laden als geändert.
  const amortizedQuantity = round2(numberOf(field(r, 'amortizedQuantity', 'quantityPost')))
  const unitPrice = round2(numberOf(field(r, 'unitPrice', 'price')))
  return {
    id: idOf(r.id),
    version: numberOf(field(r, 'version', 'rowVersion')),
    orderId: textOf(r.orderId),
    orderNumber: numberOf(r.orderNumber),
    taskId: textOf(r.taskId),
    taskNumber: numberOf(r.taskNumber),
    taskDateFrom: dateOf(field(r, 'taskDateFrom', 'dateFrom')),
    positionId: idOf(r.positionId),
    itemId: textOf(r.itemId),
    itemNumber: textOf(r.itemNumber),
    itemName: textOf(r.itemName),
    groupTypeNumber: numberOf(r.groupTypeNumber),
    quantity: numberOf(r.quantity),
    deliveredQuantity: numberOf(r.deliveredQuantity),
    amortizedQuantity,
    unitPrice,
    amount: numberOf(r.amount, round2(amortizedQuantity * unitPrice)),
    status: numberOf(r.status, feedbackStatus.reported),
  }
}

function positionSheetOf(value: unknown): PositionReportSheet {
  const s = rawOf(value)
  return {
    orderId: idOf(s.orderId),
    orderNumber: positiveOrNull(s.orderNumber),
    tasks: listOf(s.tasks).map((entry) => {
      const t = rawOf(entry)
      return { taskId: textOf(field(t, 'taskId', 'id')), taskNumber: numberOf(field(t, 'taskNumber', 'number')), dateFrom: dateOf(t.dateFrom) }
    }),
    rows: listOf(s.rows).map(positionRowOf),
    isTruncated: boolOf(s.isTruncated),
    priceSourceAvailable: boolOf(s.priceSourceAvailable, true),
  }
}

function taskListItemOf(value: unknown): FeedbackTaskListItem {
  const t = rawOf(value)
  return {
    taskId: textOf(field(t, 'taskId', 'id')),
    orderId: textOf(t.orderId),
    orderNumber: numberOf(t.orderNumber),
    taskNumber: numberOf(t.taskNumber),
    sourceOrderNumber: positiveOrNull(t.sourceOrderNumber),
    status: numberOf(field(t, 'status', 'taskStatus')),
    customerId: idOf(t.customerId),
    dossierId: idOf(t.dossierId),
    dossierNumber: positiveOrNull(t.dossierNumber),
    dateFrom: dateOf(t.dateFrom),
    dateTo: dateOf(t.dateTo),
    timeFrom: timeOf(t.timeFrom),
    timeTo: timeOf(t.timeTo),
    hasReport: boolOf(t.hasReport),
  }
}

function pageOf<T>(value: unknown, item: (entry: unknown) => T, requested: { page: number; pageSize: number }): FeedbackPage<T> {
  const p = rawOf(value)
  const items = listOf(Array.isArray(value) ? value : p.items).map(item)
  const pageSize = Math.max(1, numberOf(p.pageSize, requested.pageSize))
  const totalCount = numberOf(p.totalCount, items.length)
  return {
    items,
    page: Math.max(1, numberOf(p.page, requested.page)),
    pageSize,
    totalCount,
    totalPages: Math.max(1, numberOf(p.totalPages, Math.ceil(totalCount / pageSize))),
  }
}

function resourceOf(value: unknown): TaskReportResource {
  const r = rawOf(value)
  const dateFrom = dateOf(r.dateFrom)
  return {
    id: idOf(r.id),
    assignmentId: idOf(r.assignmentId),
    resourceKind: numberOf(r.resourceKind, feedbackResourceKinds.employee),
    resourceId: textOf(r.resourceId),
    functionId: idOf(r.functionId),
    dateFrom,
    dateTo: dateOf(r.dateTo) ?? dateFrom,
    timeFrom: timeOf(r.timeFrom),
    timeTo: timeOf(r.timeTo),
    hoursWorked: numberOf(r.hoursWorked),
    kilometres: numberOf(field(r, 'kilometres', 'kilometers', 'km')),
    breakHours: numberOf(r.breakHours),
    isInvoiced: boolOf(r.isInvoiced) || idOf(r.invoiceId) !== null,
    isPayrollTransferred: boolOf(r.isPayrollTransferred),
    origin: numberOf(r.origin, feedbackOrigins.screen),
  }
}

function taskFeedbackOf(value: unknown): TaskFeedback {
  const t = rawOf(value)
  const taskStatus = numberOf(field(t, 'taskStatus', 'status'))
  const reportStatus = numberOrNull(t.reportStatus)
  return {
    taskId: textOf(field(t, 'taskId', 'id')),
    taskNumber: numberOf(field(t, 'taskNumber', 'number')),
    taskName: textOf(field(t, 'taskName', 'name')),
    taskStatus,
    isReportable: boolOf(t.isReportable, taskStatus >= 15 && taskStatus <= 34),
    reportId: idOf(t.reportId),
    reportVersion: numberOf(field(t, 'reportVersion', 'version')),
    reportStatus,
    isAutomatic: boolOf(t.isAutomatic),
    isLocked: boolOf(t.isLocked, reportStatus !== null && reportStatus >= feedbackStatus.invoiceCaptured),
    description: textOf(t.description),
    dateFrom: dateOf(t.dateFrom),
    dateTo: dateOf(t.dateTo),
    timeFrom: timeOf(t.timeFrom),
    timeTo: timeOf(t.timeTo),
    resources: listOf(t.resources).map(resourceOf),
  }
}

function orderFeedbackOf(value: unknown, requestedTaskId: string): OrderFeedback {
  const o = rawOf(value)
  const tasks = listOf(o.tasks).map(taskFeedbackOf)
  const selected = idOf(o.selectedTaskId) ?? requestedTaskId
  return {
    orderId: textOf(field(o, 'orderId', 'id')),
    orderNumber: numberOf(o.orderNumber),
    sourceOrderNumber: positiveOrNull(o.sourceOrderNumber),
    orderTitle: textOf(field(o, 'orderTitle', 'title')),
    orderStatus: numberOf(field(o, 'orderStatus', 'status')),
    customerId: idOf(o.customerId),
    dossierId: idOf(o.dossierId),
    dossierNumber: positiveOrNull(o.dossierNumber),
    departmentId: idOf(o.departmentId),
    selectedTaskId: tasks.some((task) => task.taskId === selected) ? selected : (tasks[0]?.taskId ?? selected),
    tasks,
  }
}

// ---------------------------------------------------------------------------------------------
// Schlüssel der Abfragen
// ---------------------------------------------------------------------------------------------

export const feedbackQueryKey = ['order', 'feedback'] as const
export const positionReportsQueryKey = (criteria: PositionReportCriteria | null) => [...feedbackQueryKey, 'positions', criteria] as const
export const amortizationPriceQueryKey = (itemId: string) => [...feedbackQueryKey, 'price', itemId] as const
export const feedbackTaskSearchQueryKey = (search: FeedbackTaskSearch | null) => [...feedbackQueryKey, 'tasks', search] as const
export const orderFeedbackQueryKey = (taskId: string | null) => [...feedbackQueryKey, 'order', taskId] as const

// ---------------------------------------------------------------------------------------------
// Aufrufe
// ---------------------------------------------------------------------------------------------

const base = '/order/feedback'

function queryOf(values: Record<string, string | number | boolean | null | undefined>): string {
  const query = new URLSearchParams()
  for (const [key, value] of Object.entries(values)) {
    if (value !== null && value !== undefined && value !== '') {
      query.set(key, String(value))
    }
  }
  const text = query.toString()
  return text === '' ? '' : `?${text}`
}

/** «HH:mm» → «HH:mm:00» (`TimeOnly`); ohne Zeit `null`. */
const apiTime = (time: string | null): string | null => (time === null || time === '' ? null : time.length === 5 ? `${time}:00` : time)

/** Ein PDF zu erzeugen dauert länger als ein gewöhnlicher Aufruf. */
const pdfTimeoutMs = 60_000

const nonEmpty = (value: unknown): string | undefined => (typeof value === 'string' && value !== '' ? value : undefined)

function detailsOf(errors: unknown): ApiErrorDetail[] {
  return listOf(errors).flatMap((entry: unknown): ApiErrorDetail[] => {
    const message = isRaw(entry) ? nonEmpty(entry.message) : undefined
    return isRaw(entry) && message !== undefined
      ? [{ code: nonEmpty(entry.code) ?? 'helios.technical.unexpected', message, property: nonEmpty(entry.property), rule: nonEmpty(entry.rule) }]
      : []
  })
}

function fileNameOf(response: Response, fallback: string): string {
  const disposition = response.headers.get('Content-Disposition') ?? ''
  const encoded = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1]
  if (encoded !== undefined) {
    try {
      return decodeURIComponent(encoded.trim())
    } catch {
      // Unlesbar kodiert: weiter mit der einfachen Form.
    }
  }
  return /filename="?([^";]+)"?/i.exec(disposition)?.[1]?.trim() || fallback
}

function blobOfBase64(content: string): Blob {
  const binary = atob(content)
  const bytes = new Uint8Array(binary.length)
  for (let index = 0; index < binary.length; index++) {
    bytes[index] = binary.charCodeAt(index)
  }
  return new Blob([bytes], { type: 'application/pdf' })
}

const amortizationFileName = 'Amortisation Packmaterial.pdf'

export const feedbackApi = {
  // ---- Reiter «Auftragsdetail» (Paket R2) -----------------------------------------------------

  /** `GET positions?dossierId=&orderNumber=&taskNumber=`: gespeicherte Zeilen und Vorschläge (5.1). */
  listPositions: async (criteria: PositionReportCriteria): Promise<PositionReportSheet> =>
    positionSheetOf(await api<unknown>(`${base}/positions${queryOf({ dossierId: criteria.dossierId, orderNumber: criteria.orderNumber, taskNumber: criteria.taskNumber })}`)),

  /** `GET positions/price?itemId=`: interner Preis eines Artikels am heutigen Tag (RF-04); ohne Preis 0. */
  amortizationPrice: async (itemId: string): Promise<number> => {
    const result = await api<unknown>(`${base}/positions/price${queryOf({ itemId })}`)
    return isRaw(result) ? numberOf(field(result, 'price', 'unitPrice', 'value')) : numberOf(result)
  },

  /** `GET positions/settings`: Prozentsatz der Firma für den Druck «Amortisation Packmaterial» (C-063); ohne Angabe 75. */
  amortizationPercent: async (): Promise<number> => {
    const result = await api<unknown>(`${base}/positions/settings`)
    return isRaw(result) ? numberOf(field(result, 'defaultPercent', 'percent'), 75) : 75
  },

  /** `PUT positions` mit `{ rows }`: alles oder nichts (5.3). Liefert die Ids der Zeilen. */
  savePositions: async (rows: readonly PositionReportInput[]): Promise<string[]> => {
    const result = await api<unknown>(`${base}/positions`, {
      method: 'PUT',
      // `version` zusätzlich zu `expectedVersion`: so heisst die Versionsmarke in den übrigen Befehlen des Auftrags.
      body: { rows: rows.map((row) => (row.expectedVersion === null ? row : { ...row, version: row.expectedVersion })) },
    })
    return listOf(isRaw(result) ? field(result, 'ids', 'items') : result).flatMap((entry) => (typeof entry === 'string' ? [entry] : []))
  },

  /** `DELETE positions/{id}?expectedVersion=`: entfernt die Amortisationszeile (5.4). */
  deletePosition: (id: string, version: number) =>
    api<void>(`${base}/positions/${encodeURIComponent(id)}${queryOf({ expectedVersion: version, version })}`, { method: 'DELETE' }),

  /** `POST positions/print`: Liste «Amortisation Packmaterial» als PDF (5.5). */
  printAmortization: async (input: AmortizationPrintInput): Promise<FeedbackPdf> => {
    let response: Response
    try {
      response = await fetch(`/api/v1${base}/positions/print`, {
        method: 'POST',
        // «X-Helios-Request» wie bei allen Aufrufen der Oberfläche (Schutz gegen untergeschobene Anfragen).
        headers: { Accept: 'application/pdf, application/json, application/problem+json', 'Content-Type': 'application/json', 'X-Helios-Request': '1' },
        credentials: 'same-origin',
        body: JSON.stringify(input),
        signal: typeof AbortSignal !== 'undefined' && typeof AbortSignal.timeout === 'function' ? AbortSignal.timeout(pdfTimeoutMs) : undefined,
      })
    } catch (failure) {
      throw isRaw(failure) && failure.name === 'TimeoutError'
        ? new ApiError(0, 'helios.technical.timeout', 'Der Server antwortet nicht.', [])
        : new ApiError(0, 'helios.technical.unreachable', 'Der Server ist nicht erreichbar.', [])
    }

    const isJson = /json/i.test(response.headers.get('Content-Type') ?? '')
    if (!response.ok) {
      let body: unknown
      try {
        body = await response.json()
      } catch {
        body = undefined
      }
      const problem = rawOf(body)
      const fallback = response.status === 401 ? 'Die Sitzung ist abgelaufen. Bitte neu anmelden.' : `Unerwarteter Fehler (HTTP ${response.status}).`
      throw new ApiError(
        response.status,
        nonEmpty(problem.code) ?? 'helios.technical.unexpected',
        nonEmpty(problem.detail) ?? nonEmpty(problem.title) ?? fallback,
        detailsOf(problem.errors),
      )
    }

    if (isJson) {
      // Der Datensatz `FeedbackPdf` als JSON: Inhalt in Base64.
      let body: unknown
      try {
        body = await response.json()
      } catch {
        body = undefined
      }
      const pdf = rawOf(body)
      const content = nonEmpty(pdf.content)
      if (content === undefined) {
        throw new ApiError(response.status, 'helios.technical.invalid_response', 'Der Server hat eine unlesbare Antwort geliefert.', [])
      }
      return { blob: blobOfBase64(content), fileName: nonEmpty(pdf.fileName) ?? amortizationFileName, pageCount: numberOf(pdf.pageCount) }
    }

    const blob = await response.blob()
    const pages = Number.parseInt(response.headers.get('X-Helios-Page-Count') ?? '', 10)
    return {
      blob: blob.type === 'application/pdf' ? blob : new Blob([blob], { type: 'application/pdf' }),
      fileName: fileNameOf(response, amortizationFileName),
      pageCount: Number.isFinite(pages) ? pages : 0,
    }
  },

  // ---- Reiter «Arbeitszeiten» (Paket R3) ------------------------------------------------------

  /** `GET tasks?orderNumber=&dossierId=&dateFrom=&dateTo=&reported=&notScheduled=&page=&pageSize=` (5.6). */
  searchTasks: async (search: FeedbackTaskSearch): Promise<FeedbackPage<FeedbackTaskListItem>> =>
    pageOf(
      await api<unknown>(
        `${base}/tasks${queryOf({
          orderNumber: search.orderNumber,
          dossierId: search.dossierId,
          dateFrom: search.dateFrom,
          dateTo: search.dateTo,
          reported: search.reported,
          notScheduled: search.notScheduled,
          page: search.page,
          pageSize: search.pageSize,
        })}`,
      ),
      taskListItemOf,
      search,
    ),

  /** `GET tasks/{taskId}`: der Auftrag der Etappe mit Rückmeldungen und Vorschlägen (RF-24, RF-25). */
  orderFeedback: async (taskId: string): Promise<OrderFeedback> => orderFeedbackOf(await api<unknown>(`${base}/tasks/${encodeURIComponent(taskId)}`), taskId),

  /** `PUT tasks/{taskId}`: speichert die Ist-Zeilen einer Etappe und meldet sie damit zurück (5.7). */
  saveTaskReport: (taskId: string, input: SaveTaskReportInput) =>
    api<unknown>(`${base}/tasks/${encodeURIComponent(taskId)}`, {
      method: 'PUT',
      body: {
        expectedVersion: input.expectedVersion,
        // Wie oben: dieselbe Versionsmarke unter dem Namen der übrigen Befehle.
        ...(input.expectedVersion === null ? {} : { version: input.expectedVersion }),
        description: input.description,
        rows: input.rows.map((row) => ({ ...row, timeFrom: apiTime(row.timeFrom), timeTo: apiTime(row.timeTo) })),
      },
    }),
}

/**
 * Dossiernummer → Dossier über die Auswahl des Dossiers (Entwurf 6.2). `null`, wenn es kein Dossier
 * mit genau dieser Nummer gibt (RF-01: dann bleibt die Liste leer).
 */
export async function findDossierByNumber(number: number): Promise<{ id: string; number: number } | null> {
  const result = await dossierApi.options({ search: String(number), onlyOpen: false, page: 1, pageSize: 50 })
  const hit = result.items.find((entry) => entry.number === number && !entry.isDeleted)
  return hit === undefined ? null : { id: hit.id, number }
}
