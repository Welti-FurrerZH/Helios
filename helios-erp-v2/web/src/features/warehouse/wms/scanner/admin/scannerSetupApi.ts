import { api } from '../../../../../lib/api'

// Maske «Handscanner» (Teil 3 «WMS-Scanner», Paket S5): Barcode-Regeln, Standorte der Scanner-Benutzer, offene
// Scanlisten und gesperrte Etappen ohne Scanliste (F-S9). Rechte warehouse.wms.scannersetup.view/.edit/.delete; der
// Server prüft sie.

/** Art der Regel: 1 «enthält» (ohne Gross-/Kleinschreibung), 2 «letzter Teil beginnt mit». */
export type BarcodeMatchKind = 1 | 2

/** Umformung: 0 keine, 1 «zweiter Teil + '-' + erste zwei Zeichen des letzten Teils». */
export type BarcodeTransform = 0 | 1

/** Funktion einer Scanliste am Gerät (1–5 frei, 6 und 7 Aufträge). */
export type ScanFunction = 1 | 2 | 3 | 4 | 5 | 6 | 7

export const matchKindLabels: Record<BarcodeMatchKind, string> = {
  1: 'enthält',
  2: 'letzter Teil beginnt mit',
}

export const transformLabels: Record<BarcodeTransform, string> = {
  0: 'keine',
  1: 'zweiter Teil + «-» + zwei Zeichen des letzten Teils',
}

/** Richtung einer Etappe: 1 Auslagern, 2 Einlagern. */
export type WmsDirection = 1 | 2

export const directionLabels: Record<WmsDirection, string> = {
  1: 'Auslagern',
  2: 'Einlagern',
}

export const scanFunctionLabels: Record<ScanFunction, string> = {
  1: 'Hinzufügen',
  2: 'Einlagern',
  3: 'Entsorgen',
  4: 'Umlagern (Ausgang)',
  5: 'Umlagern (Eingang)',
  6: 'Auftrag Auslagern',
  7: 'Auftrag Einlagern',
}

/** Barcode-Regel; ohne Lagerkunde gilt sie für alle (F-S5). */
export interface BarcodeRule {
  id: string
  clientId: string | null
  /** Kürzel und Name des Lagerkunden; leer, wenn die Regel für alle gilt. */
  clientName: string
  sortOrder: number
  matchKind: BarcodeMatchKind
  pattern: string
  transform: BarcodeTransform
  isActive: boolean
  note: string
  /** Versionsmarke des gelesenen Stands; Ändern und Löschen senden sie mit (sonst gewänne der letzte Schreiber). */
  version: number
}

/**
 * Meldung, wenn eine Barcode-Regel inzwischen geändert wurde (409; Text wie die Regel `wms.scanner.barcode_rule_changed`
 * des Servers, auch für einen Konflikt erst beim Speichern).
 */
export const barcodeRuleChangedMessage = 'Die Regel wurde inzwischen geändert. Bitte neu laden.'

export interface BarcodeRuleInput {
  clientId: string | null
  sortOrder: number
  matchKind: BarcodeMatchKind
  pattern: string
  transform: BarcodeTransform
  isActive: boolean
  note: string
}

/** Ergebnis der Probe: die Artikelnummer, die «Hinzufügen» suchen würde; `null` = keine Regel greift (der Code gilt als Seriennummer). */
export interface BarcodeRuleTestResult {
  itemNumber: string | null
}

/** Lagerkunde zur Auswahl (aktiv, mit Kürzel). */
export interface ScannerClientOption {
  id: string
  abbreviation: string
  name: string
}

/** Offene Scanliste eines Benutzers am Gerät. */
export interface OpenScanDraft {
  id: string
  function: ScanFunction
  userName: string
  /** Auftrag und Etappe («1234-M2») bei Aufträgen, sonst `null`. */
  orderNumber: string | null
  lineCount: number
  /** Letzte Änderung (ISO 8601). */
  updatedAt: string
  /** Länger als die eingestellte Frist unverändert (Server-Einstellung `OpenDraftNoticeDays`). */
  isStale: boolean
}

export interface OpenScanDraftPage {
  items: OpenScanDraft[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

/** Gesperrte Etappe ohne Scanliste der gesperrten Richtung (z. B. aus der Übernahme laufender Etappen). */
export interface LockedScanTask {
  taskId: string
  direction: WmsDirection
  /** Auftrag und Etappe («1234-M2»); leer, wenn die Etappe nicht gefunden wird. */
  orderNumber: string
  /** Wer die Etappe angenommen hat; leer, wenn unbekannt. */
  userName: string
  /** Seit wann gesperrt (ISO 8601). */
  lockedAt: string | null
  /** Länger als die eingestellte Frist gesperrt. */
  isStale: boolean
}

export interface LockedScanTaskPage {
  items: LockedScanTask[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

/** Standort eines Scanner-Benutzers (Teil 1, `WmsUserSetting`). */
export interface ScannerUserSetting {
  userId: string
  displayName: string
  initials: string
  orderGroup: string
}

export const scannerSetupQueryKey = ['warehouse', 'wms', 'scanner', 'setup'] as const
export const barcodeRulesQueryKey = [...scannerSetupQueryKey, 'rules'] as const
export const scannerClientsQueryKey = [...scannerSetupQueryKey, 'clients'] as const
export const scannerUsersQueryKey = [...scannerSetupQueryKey, 'users'] as const
export const openScanDraftsQueryKey = (fn: ScanFunction | null, page: number) => [...scannerSetupQueryKey, 'drafts', fn, page] as const
export const lockedScanTasksQueryKey = (page: number) => [...scannerSetupQueryKey, 'locks', page] as const

/** Seitengrösse der offenen Scanlisten. */
export const openScanDraftsPageSize = 50

const base = '/warehouse/wms/scanner/setup'

export const scannerSetupApi = {
  rules: () => api<BarcodeRule[]>(`${base}/rules`),

  createRule: (input: BarcodeRuleInput) => api<{ id: string }>(`${base}/rules`, { method: 'POST', body: input }),

  /** Ändert eine Regel; `version` ist die Marke des gelesenen Stands (409, wenn sie abweicht). */
  updateRule: (id: string, input: BarcodeRuleInput, version: number) =>
    api<void>(`${base}/rules/${id}`, { method: 'PUT', body: { ...input, version } }),

  /** Löscht eine Regel; `version` ist die Marke des gelesenen Stands (409, wenn sie abweicht). */
  deleteRule: (id: string, version: number) =>
    api<void>(`${base}/rules/${id}?${new URLSearchParams({ version: String(version) }).toString()}`, { method: 'DELETE' }),

  /** Wendet die aktiven Regeln auf einen Code an, wie das Gerät es täte (WR-S12). */
  testRules: (code: string, clientId: string | null) =>
    api<BarcodeRuleTestResult>(`${base}/rules/test`, { method: 'POST', body: { code, clientId } }),

  clients: () => api<ScannerClientOption[]>(`${base}/clients`),

  drafts: (fn: ScanFunction | null, page: number) => {
    const query = new URLSearchParams({ page: String(page), pageSize: String(openScanDraftsPageSize) })
    if (fn !== null) {
      query.set('function', String(fn))
    }
    return api<OpenScanDraftPage>(`${base}/drafts?${query.toString()}`)
  },

  /** Löscht eine offene Scanliste; bei Aufträgen wird zugleich die Etappe freigegeben (F-S9). */
  discardDraft: (id: string) => api<void>(`${base}/drafts/${id}`, { method: 'DELETE' }),

  /** Gesperrte Etappen ohne Scanliste, älteste Sperre zuerst. */
  locks: (page: number) => {
    const query = new URLSearchParams({ page: String(page), pageSize: String(openScanDraftsPageSize) })
    return api<LockedScanTaskPage>(`${base}/locks?${query.toString()}`)
  },

  /** Gibt die Etappe in der Richtung als Lagerleitung frei (F-S9). */
  releaseLock: (taskId: string, direction: WmsDirection) => api<void>(`${base}/locks/${taskId}/${direction}`, { method: 'DELETE' }),

  /** Standorte der Scanner-Benutzer (Teil 1, Route der Benutzer-Einstellungen). */
  users: () => api<ScannerUserSetting[]>('/warehouse/wms/users/order-groups'),

  /** Setzt den Standort eines Benutzers; leer entfernt ihn. */
  setOrderGroup: (userId: string, orderGroup: string) =>
    api<void>(`/warehouse/wms/users/${userId}/order-group`, { method: 'PUT', body: { orderGroup } }),
}
