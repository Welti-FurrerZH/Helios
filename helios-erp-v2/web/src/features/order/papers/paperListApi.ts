import { api } from '../../../lib/api'
import { fetchPaperPdf, type PaperPdf } from './pdfFetch'

// Listen und Druckaufträge der vier Materialschein-Masken (Entwurf «Materialschein» 8.3, 8.5; Server:
// `OrderPaperListsController`, `api/v1/order/paper-lists`). Die Namen folgen den Datensätzen des
// Servers; Datum als «JJJJ-MM-TT», Zeit als «hh:mm:ss».

/** Rechte der vier Masken (Entwurf 4.5; Server: `PaperListPermissions`). */
export const paperListPermissions = {
  materialSlipsView: 'order.materialslips.view',
  materialSlipsEdit: 'order.materialslips.edit',
  deliveryNotesView: 'order.deliverynotes.view',
  deliveryNotesEdit: 'order.deliverynotes.edit',
  emptyMaterialSlipsView: 'order.emptymaterialslips.view',
  orderSlipsView: 'order.orderslips.view',
  orderSlipsEdit: 'order.orderslips.edit',
} as const

/** Grenzen wie auf dem Server (`PaperListLimits`). */
export const paperListLimits = {
  /** «Materialschein bearbeiten»: höchstens so viele Tage zwischen «Datum (Von)» und «bis» (L-01). */
  maxRangeDays: 31,
  /** Zeilen je Seite der Liste «Materialschein bearbeiten» (L-06). */
  pageSize: 100,
  /** Tageslisten der Druckmasken liefern höchstens so viele Zeilen (L-13). */
  maxDayRows: 500,
  /** Höchstens so viele geänderte Zeilen je Speichern (L-05). */
  maxSaveRows: 500,
  /** Höchstens so viele Etappen je Druck (V-04). */
  maxPrintTasks: 100,
  /** Höchstens so viele Exemplare des leeren Materialscheins. */
  maxCopies: 50,
} as const

/** Ansicht der Maske «Materialschein bearbeiten» (Server: `MaterialSlipMode`): 1 Bereitstellen, 2 Standort. */
export type MaterialSlipMode = 1 | 2

export const materialSlipModes = { ready: 1, location: 2 } as const satisfies Record<string, MaterialSlipMode>

/** Was die Rechte allein nicht sagen (Server: `PaperListCapabilitiesDto`). */
export interface PaperListCapabilities {
  /** Der Benutzer darf Etappen als bereitgestellt melden (R-02). */
  canMarkReady: boolean
  /** Der Benutzer darf die Ansicht «Standort» benutzen (R-02). */
  canSetLocation: boolean
  /** Bereich des Benutzers; `null` ohne Bereich oder ohne angeschlossene Systemverwaltung. */
  ownDepartmentId: string | null
  /** «Auftragsscheine drucken»: Es gilt immer der eigene Bereich (L-12). */
  isDepartmentFixed: boolean
  /** Die Dossiers sind angeschlossen (Dossier-Nr., «Dossier aktiv»). */
  dossiers: boolean
  /** Der Artikelstamm ist angeschlossen (Artikel des leeren Materialscheins). */
  emptySlipItems: boolean
}

/** Zeile der Liste «Materialschein bearbeiten» (Server: `MaterialSlipTaskDto`). */
export interface MaterialSlipTask {
  taskId: string
  orderId: string
  orderNumber: number
  taskNumber: number
  taskName: string
  customerId: string | null
  dateFrom: string
  depotTimeFrom: string | null
  status: number
  /** Status der Etappe ≥ 20 (L-04). */
  isReady: boolean
  locationId: string | null
}

/** Filter der Liste «Materialschein bearbeiten» (L-01 bis L-03). */
export interface MaterialSlipSearch {
  mode: MaterialSlipMode
  /** Dispositionsbereich; `null` = alle (nur Ansicht Bereitstellen). */
  departmentId: string | null
  from: string
  /** `null` = derselbe Tag wie `from`. */
  to: string | null
  page: number
}

/** Eine Seite einer Liste (Server: `PagedResult`). */
export interface PaperListPage<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

/** Geänderte Zeile beim Speichern (Server: `MaterialSlipTaskChange`). */
export interface MaterialSlipTaskChange {
  taskId: string
  /** Ansicht Bereitstellen: Etappe auf 20 heben. */
  markReady: boolean
  /** Ansicht Standort: neuer Standort, `null` = keiner. */
  locationId: string | null
}

/** Ergebnis des Speicherns (Server: `MaterialSlipSaveResult`). */
export interface MaterialSlipSaveResult {
  changed: number
  unchanged: number
  warnings: string[]
}

/** Zeile der Tageslisten «Materialschein drucken» und «Auftragsscheine drucken» (Server: `PaperTaskRowDto`). */
export interface PaperTaskRow {
  taskId: string
  orderId: string
  orderNumber: number
  taskNumber: number
  dossierNumber: number | null
  dateFrom: string
  depotTimeFrom: string | null
  customerId: string | null
  customerAddressId: string | null
  status: number
  /** «Materialschein drucken»: mindestens eine Materialposition trägt 22 oder mehr (L-08). */
  isPrinted: boolean
}

/** Tagesliste einer Druckmaske (Server: `PaperTaskListDto`). */
export interface PaperTaskList {
  rows: PaperTaskRow[]
  /** Es gibt mehr als 500 Treffer; die Liste zeigt die ersten (L-13). */
  isTruncated: boolean
  warnings: string[]
}

/** Filter der Tagesliste «Materialschein drucken» (L-07). */
export interface DeliveryNoteSearch {
  date: string
  departmentId: string | null
  copy: boolean
}

/** Filter der Tagesliste «Auftragsscheine drucken» (L-09, L-10). */
export interface OrderSlipSearch extends DeliveryNoteSearch {
  notScheduled: boolean
}

/** Die beiden Druckmasken mit Tagesliste; zugleich das Stück der Route. */
export type PaperPrintKind = 'delivery-notes' | 'order-slips'

/** Präfix der Listen; nach einem Vermerk laden alle Abfragen darunter neu (`paperListRefresh.ts`). */
export const paperListsQueryKey = ['order', 'paper-lists'] as const
/**
 * Bewusst ausserhalb von `paperListsQueryKey`: Speichern und Drucken ändern die Fähigkeiten nicht, sie
 * sollen darum nicht bei jedem Vermerk neu geladen werden.
 */
export const paperListCapabilitiesQueryKey = ['order', 'paper-list-capabilities'] as const
export const materialSlipTasksQueryKey = (search: MaterialSlipSearch | null) => [...paperListsQueryKey, 'material-slips', search] as const
export const paperPrintListQueryKey = (kind: PaperPrintKind, search: DeliveryNoteSearch | OrderSlipSearch | null) => [...paperListsQueryKey, kind, search] as const

const base = '/order/paper-lists'

function queryOf(values: Record<string, string | number | boolean | null | undefined>): string {
  const query = new URLSearchParams()
  for (const [key, value] of Object.entries(values)) {
    if (value !== null && value !== undefined && value !== '') {
      query.set(key, String(value))
    }
  }
  return query.toString()
}

export const paperListApi = {
  /** Ansichten, eigener Bereich und Anschlüsse; verlangt das Leserecht einer der vier Masken. */
  capabilities: () => api<PaperListCapabilities>(`${base}/capabilities`),

  /** Liste «Materialschein bearbeiten», seitenweise (100 je Seite). */
  materialSlipTasks: (search: MaterialSlipSearch) =>
    api<PaperListPage<MaterialSlipTask>>(
      `${base}/material-slips?${queryOf({
        mode: search.mode,
        departmentId: search.departmentId,
        from: search.from,
        to: search.to,
        page: search.page,
        pageSize: paperListLimits.pageSize,
      })}`,
    ),

  /** Speichert die geänderten Zeilen der Ansicht `mode` (L-04, L-05). */
  saveMaterialSlipTasks: (mode: MaterialSlipMode, changes: MaterialSlipTaskChange[]) =>
    api<MaterialSlipSaveResult>(`${base}/material-slips`, { method: 'PUT', body: { mode, changes } }),

  /** Tagesliste «Materialschein drucken». */
  deliveryNoteTasks: (search: DeliveryNoteSearch) =>
    api<PaperTaskList>(`${base}/delivery-notes?${queryOf({ date: search.date, departmentId: search.departmentId, copy: search.copy })}`),

  /** Tagesliste «Auftragsscheine drucken». */
  orderSlipTasks: (search: OrderSlipSearch) =>
    api<PaperTaskList>(
      `${base}/order-slips?${queryOf({ date: search.date, departmentId: search.departmentId, copy: search.copy, notScheduled: search.notScheduled })}`,
    ),
}

/**
 * Ein PDF aller Etappen `taskIds` in dieser Reihenfolge: Lieferscheine bzw. Auftragsscheine.
 * `markPrinted` druckt und vermerkt (`…/print`), sonst Vorschau ohne Wirkung (`…/preview`; V-03).
 */
export function fetchPaperPrint(kind: PaperPrintKind, taskIds: readonly string[], markPrinted: boolean): Promise<PaperPdf> {
  const fallbackName = kind === 'delivery-notes' ? 'Lieferscheine.pdf' : 'Auftragsscheine.pdf'
  return fetchPaperPdf(`${base}/${kind}/${markPrinted ? 'print' : 'preview'}`, { method: 'POST', body: { taskIds } }, fallbackName)
}

/** Der leere Materialschein in `copies` Exemplaren (1 bis 50); ändert nichts. */
export function fetchEmptyMaterialSlip(copies: number): Promise<PaperPdf> {
  return fetchPaperPdf(`${base}/empty-material-slip?${queryOf({ copies })}`, { method: 'GET' }, 'Materialschein-leer.pdf')
}
