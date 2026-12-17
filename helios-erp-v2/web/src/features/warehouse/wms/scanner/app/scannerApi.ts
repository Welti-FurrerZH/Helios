import { api, ApiError } from '../../../../../lib/api'
import {
  type Direction,
  directionParam,
  noConnectionText,
  type OrderLineState,
  type ScanConfirmation,
  type ScanFunction,
  type ScanVerdict,
  type SourceOption,
} from './scannerLogic'
import { sharedWhileRunning } from './sharedRequest'

// Aufrufe der Scanner-App (Entwurf «Scanner-App» 6.6): Anmeldung am Gerät (S2, `DeviceAuthController`), Scanlisten
// (S1, `ScannerDraftsController`), Aufträge (S3, `ScannerOrdersController`), freie Funktionen und Lagerinformation
// (S4, `ScannerFunctionsController`, `ScannerInfoController`). Felder wie die Datensätze des Servers (camelCase).

// ---------------------------------------------------------------------------------------------
// Anmeldung
// ---------------------------------------------------------------------------------------------

/** `SessionInfoDto` mit den Angaben der Gerätesitzung (S2). */
export interface ScannerSession {
  userName: string
  displayName: string
  companyName: string
  environmentLabel: string
  permissions: string[]
  mustChangePassword: boolean
  isDeviceSession: boolean
  /** Die Start-PIN muss ersetzt werden; bis dahin hat die Sitzung keine Rechte. */
  mustChangeDevicePin: boolean
  deviceName: string
}

/** `DeviceEnrollmentResponse`. */
export interface DeviceEnrollment {
  deviceName: string
  companyName: string
  environmentLabel: string
}

// ---------------------------------------------------------------------------------------------
// Scanlisten
// ---------------------------------------------------------------------------------------------

export interface ScanDraftLine {
  id: string
  code: string
  quantity: number
  targetCode: string
  isCommitted: boolean
  /** Gewähltes bzw. einziges Quellfach eines Mengenartikels (Fachwahl am Gerät, W6b); leer ohne. */
  sourceCode: string
}

export interface ScanDraftItem {
  itemId: string
  itemNumber: string
  itemName: string
  isSerial: boolean
  ordered: number | null
  scanned: number
  state: OrderLineState
  locationHints: string[]
  dimensions: string
  color: string
  material: string
  lines: ScanDraftLine[]
}

export interface ScanDraft {
  id: string
  function: ScanFunction
  taskId: string | null
  title: string
  clientId: string | null
  clientName: string
  itemId: string | null
  itemName: string
  targetCode: string
  items: ScanDraftItem[]
  canComplete: boolean
  uncommittedCount: number
  updatedAt: string
  version: number
}

export interface ScanResult {
  verdict: ScanVerdict
  rule: string | null
  message: string
  confirmation: ScanConfirmation
  suggestedQuantity: number | null
  draft: ScanDraft
  /** Fächer der Rückfrage «Aus welchem Fach?» (Regel `wms.scanner.source_choice`); sonst leer. */
  sources: SourceOption[]
}

export interface ScanIssue {
  lineNumber: number
  code: string
  itemNumber: string
  rule: string
  message: string
}

export interface ScanCompletion {
  bookingId: string
  booked: boolean
  alreadyBooked: boolean
  movementCount: number
  created: number
  issues: ScanIssue[]
}

export interface ScanDraftSummary {
  id: string
  function: ScanFunction
  taskId: string | null
  lineCount: number
  updatedAt: string
}

export interface ScannerContext {
  displayName: string
  personnelNumber: number | null
  orderGroup: string
  permissions: string[]
  environmentLabel: string
  openDrafts: ScanDraftSummary[]
}

export interface ScanRequest {
  scanId: string
  text: string
  symbology: string | null
  quantity: number | null
  confirm: ScanConfirmation
  /** Gewähltes Quellfach nach «Aus welchem Fach?»; sonst `null`. */
  sourceLocationId: string | null
}

// ---------------------------------------------------------------------------------------------
// Aufträge, freie Funktionen, Lagerinformation
// ---------------------------------------------------------------------------------------------

export interface ScannerOrder {
  taskId: string
  orderId: string
  /** «‹Nr›-M‹Etappe›», vom Server gebildet. */
  orderNumber: string
  clientName: string
  /** Ausführungsdatum (JJJJ-MM-TT). */
  date: string
  remarks: string
  inProgress: boolean
  isMine: boolean
  lockedByName: string | null
}

export interface ScannerOrderLines {
  taskId: string
  title: string
  isMine: boolean
  items: ScanDraftItem[]
}

export interface ScannerOption {
  id: string
  label: string
}

export interface ScannerItemCard {
  itemId: string
  number: string
  name: string
  clientName: string
  dimensions: string
  color: string
  material: string
  hasPicture: boolean
}

export interface ScannerBinItem {
  item: ScannerItemCard
  quantity: number
  serialNumbers: string[]
}

export interface ScannerInfo {
  /** `code`, `bin` oder `unknown`. */
  kind: string
  message: string
  item: ScannerItemCard | null
  serialNumber: string | null
  locationCode: string | null
  binItems: ScannerBinItem[]
}

// ---------------------------------------------------------------------------------------------
// Laufende Anfragen (WR-S52: neu laden erst nach der laufenden Anfrage)
// ---------------------------------------------------------------------------------------------

let inFlight = 0

/** Keine Anfrage der App läuft. */
export const isIdle = (): boolean => inFlight === 0

async function call<T>(path: string, init?: { method?: string; body?: unknown }): Promise<T> {
  inFlight += 1
  try {
    return await api<T>(path, init)
  } finally {
    inFlight -= 1
  }
}

/** Echter Netzfehler (Server nicht erreichbar oder Zeitüberschreitung), nicht eine Antwort des Servers. */
export const isNetworkFailure = (failure: unknown): boolean => failure instanceof ApiError && failure.status === 0

/**
 * WR-S50: Bei einem Netzfehler genau einmal wiederholen – mit derselben Kennung (`scanId`, `bookingId`), damit der
 * Server eine schon angekommene Anfrage erkennt (WR-S23, WR-S27).
 */
export async function withOneRetry<T>(run: () => Promise<T>): Promise<T> {
  try {
    return await run()
  } catch (failure) {
    if (!isNetworkFailure(failure)) {
      throw failure
    }
    return await run()
  }
}

/** Text einer gescheiterten Anfrage (WR-S50: Text des Servers; «Keine Verbindung» nur bei echtem Netzfehler). */
export function failureText(failure: unknown, networkText: string = noConnectionText): string {
  if (!(failure instanceof ApiError)) {
    return failure instanceof Error && failure.message ? failure.message : 'Unerwarteter Fehler.'
  }
  if (failure.status === 0) {
    return networkText
  }
  const withoutServerText = failure.message === `Unerwarteter Fehler (HTTP ${failure.status}).`
  if (withoutServerText && failure.status === 401) {
    return 'Die Sitzung ist abgelaufen.'
  }
  if (withoutServerText && failure.status === 403) {
    return 'Für diese Funktion fehlt die Berechtigung.'
  }
  const more = failure.details.map((detail) => detail.message).filter((text) => text && text !== failure.message)
  return [failure.message, ...more].join(' ')
}

/** Regel einer Problem-Antwort (z. B. `systemadmin.device.not_registered`). */
export function ruleOf(failure: unknown): string | undefined {
  return failure instanceof ApiError ? failure.details.find((detail) => detail.rule)?.rule : undefined
}

// ---------------------------------------------------------------------------------------------
// Routen
// ---------------------------------------------------------------------------------------------

const base = '/warehouse/wms/scanner'

/** Liste öffnen oder fortsetzen; gleichzeitige Aufrufe derselben Funktion teilen sich eine Anfrage (`sharedRequest.ts`). */
const openDraft = sharedWhileRunning((scanFunction: ScanFunction) =>
  call<ScanDraft>(`${base}/drafts`, { method: 'POST', body: { function: scanFunction } }),
)

export const scannerApi = {
  // Anmeldung (S2)
  session: () => call<ScannerSession>('/auth/session'),
  enroll: (code: string) => call<DeviceEnrollment>('/auth/device/enroll', { method: 'POST', body: { code } }),
  login: (personnelNumber: number, pin: string) =>
    call<ScannerSession>('/auth/device/login', { method: 'POST', body: { personnelNumber, pin } }),
  changePin: (currentPin: string, newPin: string) => call<void>('/auth/device/pin', { method: 'POST', body: { currentPin, newPin } }),
  logout: () => call<void>('/auth/logout', { method: 'POST' }),

  // Scanlisten (S1)
  context: () => call<ScannerContext>(`${base}/context`),
  openDraft,
  draft: (draftId: string) => call<ScanDraft>(`${base}/drafts/${draftId}`),
  scan: (draftId: string, request: ScanRequest) => call<ScanResult>(`${base}/drafts/${draftId}/scans`, { method: 'POST', body: request }),
  removeLine: (draftId: string, lineId: string) => call<ScanDraft>(`${base}/drafts/${draftId}/lines/${lineId}`, { method: 'DELETE' }),
  removeItem: (draftId: string, itemId: string) => call<ScanDraft>(`${base}/drafts/${draftId}/items/${itemId}`, { method: 'DELETE' }),
  complete: (draftId: string, bookingId: string) =>
    call<ScanCompletion>(`${base}/drafts/${draftId}/complete`, { method: 'POST', body: { bookingId } }),
  discard: (draftId: string) => call<void>(`${base}/drafts/${draftId}`, { method: 'DELETE' }),

  // Aufträge (S3)
  orders: (direction: Direction) => call<ScannerOrder[]>(`${base}/orders?direction=${directionParam(direction)}`),
  orderLines: (taskId: string, direction: Direction) =>
    call<ScannerOrderLines>(`${base}/orders/${taskId}/lines?direction=${directionParam(direction)}`),
  accept: (taskId: string, direction: Direction) => call<ScanDraft>(`${base}/orders/${taskId}/accept`, { method: 'POST', body: { direction } }),
  release: (taskId: string, direction: Direction) => call<void>(`${base}/orders/${taskId}/release`, { method: 'POST', body: { direction } }),
  commitBatch: (draftId: string) => call<ScanDraft>(`${base}/drafts/${draftId}/batches`, { method: 'POST' }),

  // Freie Funktionen (S4)
  clients: () => call<ScannerOption[]>(`${base}/clients`),
  groups: (clientId: string) => call<ScannerOption[]>(`${base}/clients/${clientId}/groups`),
  items: (groupId: string, search: string) =>
    call<ScannerOption[]>(`${base}/groups/${groupId}/items${search.trim() ? `?search=${encodeURIComponent(search.trim().slice(0, 100))}` : ''}`),
  /** Lagerkunde und Artikel wählen; ohne Artikel (`null`) nur den Lagerkunden (Artikel und Seriennummern fallen weg). */
  selectItem: (draftId: string, clientId: string, itemId: string | null) =>
    call<ScanDraft>(`${base}/drafts/${draftId}/item`, { method: 'PUT', body: { clientId, itemId } }),

  // Lagerinformation (S4)
  info: (code: string, symbology: string | null) =>
    call<ScannerInfo>(`${base}/info?code=${encodeURIComponent(code)}${symbology ? `&symbology=${encodeURIComponent(symbology)}` : ''}`),
  item: (itemId: string) => call<ScannerItemCard>(`${base}/items/${itemId}`),
}

/** Adresse des ersten Bildes eines Kundenartikels (404 ohne Bild → Platzhalter, WR-S45). */
export const pictureUrl = (itemId: string): string => `/api/v1${base}/items/${itemId}/picture`

/** Schlüssel der Abfragen (TanStack Query). */
export const scannerKeys = {
  all: ['wms', 'scanner'] as const,
  orders: (direction: Direction) => ['wms', 'scanner', 'orders', direction] as const,
  orderLines: (taskId: string, direction: Direction) => ['wms', 'scanner', 'order-lines', taskId, direction] as const,
  clients: ['wms', 'scanner', 'clients'] as const,
  groups: (clientId: string) => ['wms', 'scanner', 'groups', clientId] as const,
  items: (groupId: string, search: string) => ['wms', 'scanner', 'items', groupId, search] as const,
  item: (itemId: string) => ['wms', 'scanner', 'item', itemId] as const,
}
