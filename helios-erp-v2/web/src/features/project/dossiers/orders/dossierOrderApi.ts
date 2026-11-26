import { useQuery } from '@tanstack/react-query'
import { api, ApiError } from '../../../../lib/api'
import { dossiersQueryKey } from '../dossierApi'
import { formatOrderNumber } from '../../../../lib/orderNumber'

// Aufträge im Dossier (docs/geschaeft/dossier-entwurf.md 8.3, Paket 3: `ListDossierOrders`,
// `AddOrderToDossier`, `CopyOrderInDossier`, `RemoveOrderFromDossier`, `TransferDossierOrders`,
// `EnsureDossierOrderLink`). Welche Aufträge in einem Dossier liegen, weiss allein der Auftrag; das
// Dossier legt seine Verknüpfung mit Checkliste und Schritten daneben (Vertrag 1.4). Anlegen,
// Kopieren, Löschen und Verschieben laufen immer über diese Routen des Dossiers (Vertrag 2.8).

/** Eine Zeile der Auftragsliste (`DossierOrderRowDto`), vom Server schon als Baum sortiert. */
export interface DossierOrderRow {
  /** Verknüpfung mit Checkliste und Schritten; `null` = Auftrag ohne Verknüpfung («ohne Checkliste»). */
  dossierOrderId: string | null
  /** `null` nur bei übernommenen Verknüpfungen, deren Auftrag nicht übernommen ist (`isOrderMissing`). */
  orderId: string | null
  /** «Auftr.-Nr.» */
  orderNumber: number | null
  title: string
  customerId: string | null
  customerName: string
  status: number
  /** Übergeordneter Auftrag eines Unterauftrags. */
  parentOrderId: string | null
  /** Tiefe im Baum: 0 = oberste Ebene. */
  level: number
  /** Auftrags-Checkliste; `null` = keine. */
  checklistId: string | null
  checklistName: string
  /** Versionsmarke des Auftrags: Pflicht beim Löschen (Vertrag 2.3). */
  orderVersion: number | null
  isOrderMissing: boolean
}

/** Gemeinsamer Anfang der Auftragslisten aller Dossiers (zum Verwerfen nach einem Transfer). */
export const dossierOrdersRootKey = [...dossiersQueryKey, 'orders'] as const
export const dossierOrdersQueryKey = (dossierId: string) => [...dossierOrdersRootKey, dossierId] as const

/** Schlüssel einer Zeile: der Auftrag, bei übernommenen Verknüpfungen ohne Auftrag die Verknüpfung. */
export const orderRowKey = (row: DossierOrderRow): string => row.orderId ?? `link:${row.dossierOrderId ?? ''}`

/**
 * Die Route fehlt (noch): Das Paket, das sie baut, ist nicht zusammengeführt. Eine fehlende Route
 * antwortet mit 404 ohne das Fehlerformat der API; ein unbekannter Datensatz trägt dagegen einen Code.
 */
export const isRouteMissing = (failure: unknown): boolean =>
  failure instanceof ApiError && (failure.status === 404 || failure.status === 405) && failure.code === 'helios.technical.unexpected' && failure.details.length === 0

/** Fehler eines Aufrufs als `ApiError`; eine fehlende Route mit verständlicher Meldung. */
export function orderFailure(failure: unknown): ApiError {
  if (isRouteMissing(failure)) {
    return new ApiError(404, 'helios.technical.not_available', 'Diese Aktion folgt: Der Server bietet sie noch nicht an.', [])
  }
  return failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), [])
}

const textOr = (value: unknown, fallback = ''): string => (typeof value === 'string' ? value : fallback)
const idOr = (value: unknown): string | null => (typeof value === 'string' && value !== '' ? value : null)
const numberOr = (value: unknown): number | null => (typeof value === 'number' && Number.isFinite(value) ? value : null)

/** Zeile aus der Antwort der API; fehlende Texte werden leer, damit die Liste nie «null» zeigt. */
function rowOf(raw: Partial<Record<keyof DossierOrderRow, unknown>>): DossierOrderRow {
  return {
    dossierOrderId: idOr(raw.dossierOrderId),
    orderId: idOr(raw.orderId),
    orderNumber: numberOr(raw.orderNumber),
    title: textOr(raw.title),
    customerId: idOr(raw.customerId),
    customerName: textOr(raw.customerName),
    status: numberOr(raw.status) ?? 0,
    parentOrderId: idOr(raw.parentOrderId),
    level: Math.max(0, numberOr(raw.level) ?? 0),
    checklistId: idOr(raw.checklistId),
    checklistName: textOr(raw.checklistName),
    orderVersion: numberOr(raw.orderVersion),
    isOrderMissing: raw.isOrderMissing === true,
  }
}

/**
 * Id aus der Antwort eines Befehls, der eine Id liefert: je nach Controller als blosser Text, als
 * `{ id }` bzw. `{ orderId }` oder in der zurückgegebenen Zeile.
 */
function idOfResponse(response: unknown, what: string): string {
  if (typeof response === 'string' && response !== '') {
    return response
  }
  if (typeof response === 'object' && response !== null) {
    for (const key of ['orderId', 'id', 'dossierOrderId'] as const) {
      const value = (response as Record<string, unknown>)[key]
      if (typeof value === 'string' && value !== '') {
        return value
      }
    }
  }
  throw new ApiError(0, 'helios.technical.invalid_response', `Der Server hat ${what}, aber keine Id gemeldet.`, [])
}

const base = '/project/dossiers'

export const dossierOrderApi = {
  /** Die Aufträge des Dossiers samt Unteraufträgen, als Baum sortiert (Auftragsnummer, Unteraufträge darunter). */
  list: async (dossierId: string): Promise<DossierOrderRow[]> => {
    const result = await api<Partial<Record<keyof DossierOrderRow, unknown>>[]>(`${base}/${dossierId}/orders`)
    return (result ?? []).map(rowOf)
  },

  /** «Hinzufügen» (R-20): neuer Auftrag mit der gewählten Auftrags-Checkliste. Liefert die Id des Auftrags. */
  add: async (dossierId: string, checklistId: string): Promise<string> =>
    idOfResponse(await api<unknown>(`${base}/${dossierId}/orders`, { method: 'POST', body: { checklistId } }), 'den Auftrag angelegt'),

  /** «Kopieren» (R-21): Kopie im selben Dossier, wahlweise als Unterauftrag. Liefert die Id der Kopie. */
  copy: async (dossierId: string, orderId: string, checklistId: string, asSubOrder: boolean): Promise<string> =>
    idOfResponse(
      await api<unknown>(`${base}/${dossierId}/orders/${orderId}/copy`, { method: 'POST', body: { checklistId, asSubOrder } }),
      'den Auftrag kopiert',
    ),

  /** «Löschen» (R-22) mit der Versionsmarke des Auftrags; der Auftrag entscheidet, ob er löschbar ist. */
  remove: (dossierId: string, orderId: string, orderVersion: number) =>
    api<void>(`${base}/${dossierId}/orders/${orderId}?orderVersion=${encodeURIComponent(String(orderVersion))}`, { method: 'DELETE' }),

  /** «Transfer» (R-23): die Aufträge und ihre Unteraufträge wechseln samt Schritten ins Zieldossier. */
  transfer: (dossierId: string, orderIds: readonly string[], targetDossierId: string) =>
    api<void>(`${base}/${dossierId}/orders/transfer`, { method: 'POST', body: { orderIds, targetDossierId } }),

  /** «Checkliste nachtragen» (Vertrag S-6): Verknüpfung anlegen und die Schritte der Checkliste anlegen. */
  assignChecklist: async (dossierId: string, orderId: string, checklistId: string): Promise<string> =>
    idOfResponse(
      await api<unknown>(`${base}/${dossierId}/orders/${orderId}/checklist`, { method: 'PUT', body: { checklistId } }),
      'die Checkliste nachgetragen',
    ),
}

/** Die Aufträge eines Dossiers; die Auftragsliste und die Auftrags-Checkliste teilen sich die Abfrage. */
export function useDossierOrders(dossierId: string | null, enabled = true) {
  return useQuery({
    queryKey: dossierOrdersQueryKey(dossierId ?? ''),
    queryFn: () => dossierOrderApi.list(dossierId ?? ''),
    enabled: enabled && dossierId !== null && dossierId !== '',
  })
}

// ---------------------------------------------------------------------------------------------
// Baum
// ---------------------------------------------------------------------------------------------

/** Wie viele Unteraufträge ein Auftrag in der Liste hat (nach `orderId`). */
export function childCounts(rows: readonly DossierOrderRow[]): Map<string, number> {
  const present = new Set(rows.flatMap((row) => (row.orderId === null ? [] : [row.orderId])))
  const counts = new Map<string, number>()
  for (const row of rows) {
    if (row.parentOrderId !== null && present.has(row.parentOrderId)) {
      counts.set(row.parentOrderId, (counts.get(row.parentOrderId) ?? 0) + 1)
    }
  }
  return counts
}

/** Die übergeordneten Aufträge einer Zeile, soweit sie in der Liste stehen (nächster zuerst). */
export function ancestorsOf(rows: readonly DossierOrderRow[], row: DossierOrderRow): string[] {
  const byId = new Map(rows.flatMap((entry) => (entry.orderId === null ? [] : [[entry.orderId, entry] as const])))
  const result: string[] = []
  let parentId = row.parentOrderId
  // Die Grenze schützt vor einem Kreis in fehlerhaften Daten.
  while (parentId !== null && byId.has(parentId) && !result.includes(parentId) && result.length < 50) {
    result.push(parentId)
    parentId = byId.get(parentId)?.parentOrderId ?? null
  }
  return result
}

/** Alle Unteraufträge eines Auftrags in der Liste, auf allen Ebenen. */
export function descendantsOf(rows: readonly DossierOrderRow[], orderId: string): Set<string> {
  const result = new Set<string>()
  let frontier = [orderId]
  while (frontier.length > 0) {
    const next: string[] = []
    for (const row of rows) {
      if (row.orderId !== null && row.parentOrderId !== null && frontier.includes(row.parentOrderId) && !result.has(row.orderId) && row.orderId !== orderId) {
        result.add(row.orderId)
        next.push(row.orderId)
      }
    }
    frontier = next
  }
  return result
}

/** «Auftr.-Nr.» einer Zeile. */
export const orderNumberText = (row: DossierOrderRow): string => formatOrderNumber(row.orderNumber)

/** Kurze Bezeichnung eines Auftrags für Rückfragen und Meldungen. */
export function orderLabel(row: DossierOrderRow): string {
  const number = orderNumberText(row)
  if (number === '') {
    return row.title === '' ? 'ohne Nummer' : `«${row.title}»`
  }
  return row.title === '' ? number : `${number} «${row.title}»`
}
