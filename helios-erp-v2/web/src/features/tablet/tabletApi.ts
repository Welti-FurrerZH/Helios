import { api, ApiError } from '../../lib/api'

// Schnittstelle der Maske «Export Stammdaten für Tablet» (Original: Context «ExportMaster») zu den
// Routen unter `api/v1/tablet` (Entwurf docs/geschaeft/xor-schnittstelle-entwurf.md 5.6, 8.4). Die
// Antworten tragen nie Inhalte der Dateien, Unterschriften, Stunden oder Zugangsdaten. Zeitpunkte kommen
// in UTC und werden in Schweizer Zeit gezeigt.
//
// Die Antworten werden beim Lesen auf die Typen unten gebracht: Fehlende Angaben erhalten eine Vorgabe.
// Die Ergebnisse der Einführung (Schlüssel, Vergleich) stammen aus den Paketen X3 und X4 und werden als
// Bericht mit deutschen Feldnamen gezeigt (`ReportValue`, `reportLabels`).

// ---------------------------------------------------------------------------------------------
// Feste Werte
// ---------------------------------------------------------------------------------------------

/** Rechte der Schnittstelle (Server: `TabletPermissions`); die API prüft sie ebenfalls. */
export const tabletPermissions = {
  view: 'tablet.transfer.view',
  send: 'tablet.transfer.send',
  admin: 'tablet.transfer.admin',
} as const

/** Arten der Hindateien (Server: `TabletFileKinds`). */
export const tabletFileKinds = { order: 1, users: 2, vehicles: 3, items: 4 } as const

/** Arten der Läufe (Server: `TabletRunKinds`) mit der Bezeichnung des Filters. */
export const tabletRunKinds: readonly { value: number; label: string }[] = [
  { value: 1, label: 'Aufträge (Abend)' },
  { value: 2, label: 'Auftrag (einzeln)' },
  { value: 3, label: 'Stammdaten' },
  { value: 4, label: 'Einlesen' },
  { value: 5, label: 'Automatisch schliessen' },
  { value: 6, label: 'Vergleich' },
]

/** Zustände der Hindateien (Server: `TabletOutboundFileStates`). */
export const outboundFileStates: readonly { value: number; label: string }[] = [
  { value: 1, label: 'erzeugt' },
  { value: 2, label: 'geschrieben' },
  { value: 3, label: 'abgeholt' },
  { value: 4, label: 'hängt' },
  { value: 5, label: 'zurückgezogen' },
  { value: 6, label: 'gescheitert' },
]

/** Zustände der Rückdateien (Server: `TabletInboundStates`). */
export const returnMessageStates: readonly { value: number; label: string }[] = [
  { value: 1, label: 'gelesen' },
  { value: 2, label: 'verbucht' },
  { value: 3, label: 'verbucht mit Warnungen' },
  { value: 4, label: 'Fehler' },
  { value: 5, label: 'Duplikat' },
  { value: 6, label: 'ersetzt' },
]

/** Arten der Ereignisse, nach denen «Neu senden» angeboten wird (gesendet, nicht gesendet, hängt). */
export const resendableEventKinds: ReadonlySet<number> = new Set([1, 2, 4])

export const tabletPageSize = 50

/** Deutsche Namen der Felder in den Berichten der Einführung (`ExternalKeyCountersDto`, `CompareReportDto`, `InboundCompareReportDto`). */
export const reportLabels: Readonly<Record<string, string>> = {
  runId: 'Lauf (Id)',
  runNumber: 'Lauf',
  fileKind: 'Art',
  filesRead: 'Dateien gelesen',
  filesCompared: 'Dateien verglichen',
  filesEqual: 'Dateien gleich',
  filesUnreadable: 'nicht lesbar',
  filesWithoutTask: 'ohne Etappe',
  attributes: 'Attribute',
  form: 'Form',
  files: 'Dateien',
  samples: 'Beispiele mit Werten',
  element: 'Element',
  name: 'Attribut',
  equal: 'gleich',
  missing: 'fehlt',
  extra: 'zusätzlich',
  different: 'anderer Wert',
  isKnownDeviation: 'bekannt',
  check: 'Prüfung',
  original: 'Original',
  helios: 'Helios',
  fileName: 'Datei',
  elements: 'Elemente',
  differences: 'Abweichungen',
  differencesTruncated: 'Abweichungen gekürzt',
  bytesEqual: 'Bytes gleich',
  problem: 'Problem',
  path: 'Pfad',
  kind: 'Art',
  compared: 'verglichen',
  unreadable: 'nicht lesbar',
  foreignCompany: 'fremde Firma',
  unknownTask: 'Etappe unbekannt',
  failed: 'gescheitert',
  counts: 'Zählung',
  field: 'Feld',
  finding: 'Befund',
  count: 'Anzahl',
  expected: 'erwartet',
  actual: 'Bestand',
  externalOrderId: 'Auftrags-Nr.',
  rowValuesCompared: 'Werte der Zeilen verglichen',
  nextVehicle: 'nächstes Fahrzeug',
  nextAgencyVehicle: 'nächstes Agenturfahrzeug',
  nextItem: 'nächster Artikel',
  nextAssignment: 'nächste Zuteilung',
  maxima: 'höchste alte Schlüssel',
  maxVehicle: 'Fahrzeug',
  maxAgencyVehicle: 'Agenturfahrzeug',
  maxItem: 'Artikel',
  maxNumericItemNumber: 'numerische Artikelnummer',
  maxAssignment: 'Zuteilung',
}

// ---------------------------------------------------------------------------------------------
// Datensätze
// ---------------------------------------------------------------------------------------------

/** Eine Seite einer Liste, wie die API sie liefert. */
export interface TabletPage<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

/** Ein Lauf (Server: `TabletRunDto`). */
export interface TabletRun {
  id: string
  runNumber: number
  kind: number
  kindLabel: string
  trigger: number
  triggerLabel: string
  businessDate: string | null
  state: number
  stateLabel: string
  startedAt: string
  finishedAt: string | null
  remarks: string
}

/** Ein Ereignis eines Laufs (Server: `TabletEventDto`). */
export interface TabletEvent {
  id: string
  runId: string
  occurredAt: string
  kind: number
  kindLabel: string
  taskId: string | null
  externalOrderId: string
  text: string
  rule: string | null
  ruleText: string
}

/** Eine Hindatei ohne Inhalt (Server: `TabletOutboundFileDto`). */
export interface TabletOutboundFile {
  id: string
  runId: string
  runNumber: number | null
  fileKind: number
  fileKindLabel: string
  fileNumber: number
  fileName: string
  elementCount: number
  sizeBytes: number
  isDryRun: boolean
  state: number
  stateLabel: string
  createdAt: string
  writtenAt: string | null
  pickedUpAt: string | null
  lastSeenName: string | null
  errorText: string | null
  canWithdraw: boolean
}

/** Warnung oder Grund: Regelname und Text. */
export interface TabletRule {
  rule: string
  text: string
}

/** Eine Rückdatei ohne Positionen (Server: `TabletReturnMessageDto`). */
export interface TabletReturnMessage {
  id: string
  runId: string
  runNumber: number | null
  fileName: string
  externalOrderId: string
  taskId: string | null
  state: number
  stateLabel: string
  attempts: number
  receivedAt: string
  bookedAt: string | null
  warnings: TabletRule[]
  lastError: string | null
  canRetry: boolean
}

/** Ein Ordner und ob er erreichbar ist (Server: `TabletFolderStatusDto`). */
export interface TabletFolderStatus {
  folder: string
  label: string
  configured: boolean
  /** `null`: nicht geprüft (Schnittstelle aus oder nicht eingestellt). */
  reachable: boolean | null
  /** Nur für Benutzer mit `tablet.transfer.admin`. */
  path: string | null
}

/** Schalter, Zeiten und Ordner (Server: `TabletSettingsDto`). */
export interface TabletSettings {
  enabled: boolean
  outboundEnabled: boolean
  inboundEnabled: boolean
  dryRun: boolean
  outboundActive: boolean
  inboundActive: boolean
  nightlyTime: string
  masterDataLeadMinutes: number
  inboundIntervalSeconds: number
  stuckAfterMinutes: number
  autoCloseAfterMonths: number
  raiseStatusOnReturn: boolean
  maxInboundAttempts: number
  keepContentDays: number
  folders: TabletFolderStatus[]
  showsAdministration: boolean
  companyFileKey: string | null
  portalCompanyId: number | null
  hasShareAccount: boolean | null
  documentBaseUrl: string | null
}

/** Ergebnis von «Neu senden» (Server: `TaskTransferResultDto`). */
export interface TaskTransferResult {
  sent: boolean
  externalOrderId: string
  message: string
  rule: string | null
}

/** Ergebnis von «Erneut verbuchen» (Server: `ReturnBookingDto`, soweit die Maske es zeigt). */
export interface ReturnBooking {
  booked: boolean
  message: string
  rule: string | null
}

/** Höchste alte Schlüssel aus dem Altsystem (Server: `TabletLegacyKeysRequest`; 0 = keiner). */
export interface LegacyKeyMaxima {
  maxVehicle: number
  maxAgencyVehicle: number
  maxItem: number
  maxNumericItemNumber: number
  maxAssignment: number
}

/** Ein Ergebnis der Einführung (Schlüssel, Vergleich); die Maske zeigt es als Bericht. */
export type ReportValue = unknown

/** Filter der Läufe; Tage «JJJJ-MM-TT» in Schweizer Zeit, «bis» einschliesslich. */
export interface TabletRunFilter {
  from: string
  to: string
  kind: number | null
}

// ---------------------------------------------------------------------------------------------
// Antworten auf die Typen bringen
// ---------------------------------------------------------------------------------------------

type Raw = Record<string, unknown>

const isRaw = (value: unknown): value is Raw => typeof value === 'object' && value !== null && !Array.isArray(value)
const rawOf = (value: unknown): Raw => (isRaw(value) ? value : {})
const listOf = (value: unknown): unknown[] => (Array.isArray(value) ? value : [])
const textOf = (value: unknown): string => (typeof value === 'string' ? value : typeof value === 'number' ? String(value) : '')
const textOrNull = (value: unknown): string | null => (typeof value === 'string' && value !== '' ? value : null)
const boolOf = (value: unknown): boolean => value === true
const boolOrNull = (value: unknown): boolean | null => (typeof value === 'boolean' ? value : null)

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

function pageOf<T>(value: unknown, map: (entry: unknown) => T): TabletPage<T> {
  const p = rawOf(value)
  const pageSize = numberOf(p.pageSize, tabletPageSize)
  const totalCount = numberOf(p.totalCount)
  return {
    items: listOf(p.items).map(map),
    page: numberOf(p.page, 1),
    pageSize,
    totalCount,
    totalPages: numberOf(p.totalPages, pageSize > 0 ? Math.ceil(totalCount / pageSize) : 0),
  }
}

function runOf(value: unknown): TabletRun {
  const r = rawOf(value)
  return {
    id: textOf(r.id),
    runNumber: numberOf(r.runNumber),
    kind: numberOf(r.kind),
    kindLabel: textOf(r.kindLabel),
    trigger: numberOf(r.trigger),
    triggerLabel: textOf(r.triggerLabel),
    businessDate: textOrNull(r.businessDate),
    state: numberOf(r.state),
    stateLabel: textOf(r.stateLabel),
    startedAt: textOf(r.startedAt),
    finishedAt: textOrNull(r.finishedAt),
    remarks: textOf(r.remarks),
  }
}

function eventOf(value: unknown): TabletEvent {
  const e = rawOf(value)
  return {
    id: textOf(e.id),
    runId: textOf(e.runId),
    occurredAt: textOf(e.occurredAt),
    kind: numberOf(e.kind),
    kindLabel: textOf(e.kindLabel),
    taskId: textOrNull(e.taskId),
    externalOrderId: textOf(e.externalOrderId),
    text: textOf(e.text),
    rule: textOrNull(e.rule),
    ruleText: textOf(e.ruleText),
  }
}

function fileOf(value: unknown): TabletOutboundFile {
  const f = rawOf(value)
  return {
    id: textOf(f.id),
    runId: textOf(f.runId),
    runNumber: numberOrNull(f.runNumber),
    fileKind: numberOf(f.fileKind),
    fileKindLabel: textOf(f.fileKindLabel),
    fileNumber: numberOf(f.fileNumber),
    fileName: textOf(f.fileName),
    elementCount: numberOf(f.elementCount),
    sizeBytes: numberOf(f.sizeBytes),
    isDryRun: boolOf(f.isDryRun),
    state: numberOf(f.state),
    stateLabel: textOf(f.stateLabel),
    createdAt: textOf(f.createdAt),
    writtenAt: textOrNull(f.writtenAt),
    pickedUpAt: textOrNull(f.pickedUpAt),
    lastSeenName: textOrNull(f.lastSeenName),
    errorText: textOrNull(f.errorText),
    canWithdraw: boolOf(f.canWithdraw),
  }
}

function messageOf(value: unknown): TabletReturnMessage {
  const m = rawOf(value)
  return {
    id: textOf(m.id),
    runId: textOf(m.runId),
    runNumber: numberOrNull(m.runNumber),
    fileName: textOf(m.fileName),
    externalOrderId: textOf(m.externalOrderId),
    taskId: textOrNull(m.taskId),
    state: numberOf(m.state),
    stateLabel: textOf(m.stateLabel),
    attempts: numberOf(m.attempts),
    receivedAt: textOf(m.receivedAt),
    bookedAt: textOrNull(m.bookedAt),
    warnings: listOf(m.warnings).map((entry) => {
      const w = rawOf(entry)
      return { rule: textOf(w.rule), text: textOf(w.text) }
    }),
    lastError: textOrNull(m.lastError),
    canRetry: boolOf(m.canRetry),
  }
}

function settingsOf(value: unknown): TabletSettings {
  const s = rawOf(value)
  return {
    enabled: boolOf(s.enabled),
    outboundEnabled: boolOf(s.outboundEnabled),
    inboundEnabled: boolOf(s.inboundEnabled),
    dryRun: s.dryRun === undefined ? true : boolOf(s.dryRun),
    outboundActive: boolOf(s.outboundActive),
    inboundActive: boolOf(s.inboundActive),
    nightlyTime: textOf(s.nightlyTime),
    masterDataLeadMinutes: numberOf(s.masterDataLeadMinutes),
    inboundIntervalSeconds: numberOf(s.inboundIntervalSeconds),
    stuckAfterMinutes: numberOf(s.stuckAfterMinutes),
    autoCloseAfterMonths: numberOf(s.autoCloseAfterMonths),
    raiseStatusOnReturn: boolOf(s.raiseStatusOnReturn),
    maxInboundAttempts: numberOf(s.maxInboundAttempts),
    keepContentDays: numberOf(s.keepContentDays),
    folders: listOf(s.folders).map((entry) => {
      const f = rawOf(entry)
      return { folder: textOf(f.folder), label: textOf(f.label), configured: boolOf(f.configured), reachable: boolOrNull(f.reachable), path: textOrNull(f.path) }
    }),
    showsAdministration: boolOf(s.showsAdministration),
    companyFileKey: textOrNull(s.companyFileKey),
    portalCompanyId: numberOrNull(s.portalCompanyId),
    hasShareAccount: boolOrNull(s.hasShareAccount),
    documentBaseUrl: textOrNull(s.documentBaseUrl),
  }
}

function transferResultOf(value: unknown): TaskTransferResult {
  const t = rawOf(value)
  return { sent: boolOf(t.sent), externalOrderId: textOf(t.externalOrderId), message: textOf(t.message), rule: textOrNull(t.rule) }
}

export const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', failure instanceof Error ? failure.message : String(failure), []))

// ---------------------------------------------------------------------------------------------
// Schreibweisen
// ---------------------------------------------------------------------------------------------

const instantFormat = new Intl.DateTimeFormat('de-CH', { timeZone: 'Europe/Zurich', day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })
const timeFormat = new Intl.DateTimeFormat('de-CH', { timeZone: 'Europe/Zurich', hour: '2-digit', minute: '2-digit' })
const sizeFormat = new Intl.NumberFormat('de-CH', { maximumFractionDigits: 1 })

/** Zeitpunkt (ISO, UTC) als «26.11.2026 17:05» in Schweizer Zeit; leer ohne. */
export function formatInstant(iso: string | null): string {
  if (iso === null || iso === '') {
    return ''
  }
  const date = new Date(iso)
  return Number.isNaN(date.getTime()) ? iso : instantFormat.format(date).replace(',', '')
}

/** Uhrzeit eines Zeitpunkts (ISO, UTC) als «17:05» in Schweizer Zeit; leer ohne. */
export function formatClock(iso: string | null): string {
  if (iso === null || iso === '') {
    return ''
  }
  const date = new Date(iso)
  return Number.isNaN(date.getTime()) ? '' : timeFormat.format(date)
}

/** Grösse einer Datei: «19 B», «6.1 KB», «643.8 KB». */
export function formatBytes(bytes: number): string {
  if (bytes < 1024) {
    return `${bytes} B`
  }
  return bytes < 1024 * 1024 ? `${sizeFormat.format(bytes / 1024)} KB` : `${sizeFormat.format(bytes / (1024 * 1024))} MB`
}

// ---------------------------------------------------------------------------------------------
// Schlüssel im Abfrage-Cache
// ---------------------------------------------------------------------------------------------

export const tabletQueryPrefix = ['tablet'] as const
export const tabletSettingsQueryKey = [...tabletQueryPrefix, 'settings'] as const
export const tabletRunsQueryKey = (filter: TabletRunFilter, page: number) => [...tabletQueryPrefix, 'runs', filter, page] as const
export const tabletRunEventsQueryKey = (runId: string, page: number) => [...tabletQueryPrefix, 'run-events', runId, page] as const
export const tabletFilesQueryKey = (state: number | null, page: number) => [...tabletQueryPrefix, 'outbound-files', state, page] as const
export const tabletMessagesQueryKey = (state: number | null, page: number) => [...tabletQueryPrefix, 'return-messages', state, page] as const

// ---------------------------------------------------------------------------------------------
// Aufrufe
// ---------------------------------------------------------------------------------------------

const base = '/tablet'

const pageQuery = (page: number, extra: Record<string, string> = {}) =>
  new URLSearchParams({ ...extra, page: String(page), pageSize: String(tabletPageSize) }).toString()

export const tabletApi = {
  /** `GetTabletSettings`: Schalter, Zeiten und ob die Ordner erreichbar sind. */
  settings: async (): Promise<TabletSettings> => settingsOf(await api<unknown>(`${base}/settings`)),

  /** `ListTabletRuns`: Läufe, jüngste zuerst. */
  runs: async (filter: TabletRunFilter, page: number): Promise<TabletPage<TabletRun>> => {
    const extra: Record<string, string> = {}
    if (filter.from !== '') {
      extra.from = filter.from
    }
    if (filter.to !== '') {
      extra.to = filter.to
    }
    if (filter.kind !== null) {
      extra.kind = String(filter.kind)
    }
    return pageOf(await api<unknown>(`${base}/runs?${pageQuery(page, extra)}`), runOf)
  },

  /** `GetTabletRun`: ein Lauf mit seiner Zusammenfassung. */
  run: async (runId: string): Promise<TabletRun> => runOf(await api<unknown>(`${base}/runs/${runId}`)),

  /** `ListTabletRunEvents`: Ereignisse eines Laufs. */
  runEvents: async (runId: string, page: number): Promise<TabletPage<TabletEvent>> => pageOf(await api<unknown>(`${base}/runs/${runId}/events?${pageQuery(page)}`), eventOf),

  /** `ListTabletOutboundFiles`: Hindateien ohne Inhalt. */
  outboundFiles: async (state: number | null, page: number): Promise<TabletPage<TabletOutboundFile>> =>
    pageOf(await api<unknown>(`${base}/outbound-files?${pageQuery(page, state === null ? {} : { state: String(state) })}`), fileOf),

  /** `ListTabletReturnMessages`: Rückdateien ohne Positionen. */
  returnMessages: async (state: number | null, page: number): Promise<TabletPage<TabletReturnMessage>> =>
    pageOf(await api<unknown>(`${base}/return-messages?${pageQuery(page, state === null ? {} : { state: String(state) })}`), messageOf),

  /** `SendMasterData`: «Mitarbeiter» (2), «Fahrzeug» (3), «Artikel» (4). Liefert den Lauf. */
  sendMasterData: async (fileKind: number): Promise<string> => textOf(rawOf(await api<unknown>(`${base}/master-data/${fileKind}`, { method: 'POST' })).runId),

  /** `WithdrawOutboundFile`: zieht eine hängende Hindatei zurück. */
  withdrawFile: async (fileId: string): Promise<void> => {
    await api<unknown>(`${base}/outbound-files/${fileId}/withdraw`, { method: 'POST' })
  },

  /** `ResendTask`: sendet eine Etappe neu. */
  resendTask: async (taskId: string): Promise<TaskTransferResult> => transferResultOf(await api<unknown>(`${base}/tasks/${taskId}/resend`, { method: 'POST' })),

  /** `RetryReturnMessage`: verbucht eine Rückdatei erneut. */
  retryMessage: async (messageId: string): Promise<ReturnBooking> => {
    const r = rawOf(await api<unknown>(`${base}/return-messages/${messageId}/retry`, { method: 'POST' }))
    return { booked: boolOf(r.booked), message: textOf(r.message), rule: textOrNull(r.rule) }
  },

  /**
   * `InitializeExternalKeys`: Zähler der Schlüssel einrichten (Einführung, XR-16). Die höchsten alten
   * Schlüssel aus dem Altsystem gehören mindestens beim ersten Mal dazu; ohne sie nur Anheben nach den Listen.
   */
  initializeKeys: async (maxima: LegacyKeyMaxima | null): Promise<ReportValue> =>
    api<unknown>(`${base}/keys/initialize`, maxima === null ? { method: 'POST' } : { method: 'POST', body: maxima }),

  /** `CompareOutboundFiles`: Vergleich der Hindateien einer Art (Einführung); auf Wunsch mit Beispielwerten. */
  compareOutbound: async (fileKind: number, includeValues: boolean): Promise<ReportValue> =>
    api<unknown>(`${base}/compare/outbound/${fileKind}?includeValues=${includeValues ? 'true' : 'false'}`, { method: 'POST' }),

  /** `CompareInboundFiles`: Vergleich der Rückdateien (Einführung). */
  compareInbound: async (): Promise<ReportValue> => api<unknown>(`${base}/compare/inbound`, { method: 'POST' }),
}
