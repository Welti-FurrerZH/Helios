import { api } from '../../../lib/api'

// Schnittstelle der Maske «Transfer Mietartikel» (Menüschlüssel `ProjectTransferRentItem`; Entwurf Mietkonto
// 2.4, 2.7, 4.11, 5) zu den Routen unter `api/v1/warehouse/rent-transfers` (Paket MT).
//
// Ablauf: Kunde → Quell-Dossier → Ziel-Dossier → `create` legt nur den Plan an → `resume` führt je Aufruf einen
// Quellauftrag aus, bis der Transfer «abgeschlossen» oder «unterbrochen» ist. Meldet `resume` einen Fehler, ist
// die Unterbrechung schon gespeichert: Die Maske liest dann den Stand (`get`) und bietet «Fortsetzen».

/** Rechte (Server: `RentalPermissions`); die API prüft sie ebenfalls. Ausführen verlangt alle drei Rechte. */
export const rentTransferPermissions = {
  view: 'warehouse.renttransfer.view',
  edit: 'warehouse.renttransfer.edit',
  orderEdit: 'order.orders.edit',
  dossierEdit: 'project.dossiers.edit',
} as const

/** Zustand des Transfers (Server: `RentTransferState`, als Zahl). */
export const rentTransferStates = { pending: 0, completed: 1, interrupted: 2 } as const

/** Zustand eines Schritts (Server: `RentTransferStepState`, als Zahl). */
export const rentTransferStepStates = { open: 0, orderCreated: 1, linked: 2, done: 3 } as const

export interface RentTransferPage<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

export interface RentTransferCustomer {
  customerId: string
  /** Kundennummer (im Original «Abacus ID»). */
  number: number
  name: string
  openLineCount: number
}

export interface RentTransferDossier {
  dossierId: string
  number: number | null
  name: string
  responsibleName: string
  customerId: string | null
  customerName: string
  /** Nicht offen, inaktiv oder gesperrt: als Ziel abgelehnt. */
  isLocked: boolean
  openLineCount: number
}

export interface RentTransferStep {
  sourceOrderId: string
  newOrderId: string
  newOrderNumber: number | null
  state: number
  error: string | null
}

export interface RentTransfer {
  id: string
  sourceDossierId: string
  targetDossierId: string
  state: number
  movedCount: number
  message: string
  steps: RentTransferStep[]
}

/** Zeilen je Seite der Kunden- und der Zielliste. */
export const rentTransferPageSize = 50

const base = '/warehouse/rent-transfers'

function queryOf(values: Record<string, string | number | undefined>): string {
  const query = new URLSearchParams()
  for (const [key, value] of Object.entries(values)) {
    if (value !== undefined && value !== '') {
      query.set(key, String(value))
    }
  }
  const text = query.toString()
  return text === '' ? '' : `?${text}`
}

const textOr = (value: unknown, fallback = ''): string => (typeof value === 'string' ? value : fallback)
const numberOr = (value: unknown, fallback = 0): number => (typeof value === 'number' && Number.isFinite(value) ? value : fallback)
const numberOrNull = (value: unknown): number | null => (typeof value === 'number' && Number.isFinite(value) ? value : null)

function readPage<T>(raw: RentTransferPage<unknown> | undefined, read: (row: unknown) => T): RentTransferPage<T> {
  const items = Array.isArray(raw?.items) ? raw.items.map(read) : []
  return {
    items,
    page: numberOr(raw?.page, 1),
    pageSize: numberOr(raw?.pageSize, rentTransferPageSize),
    totalCount: numberOr(raw?.totalCount, items.length),
    totalPages: numberOr(raw?.totalPages, 1),
  }
}

function readCustomer(raw: unknown): RentTransferCustomer {
  const row = (raw ?? {}) as Record<string, unknown>
  return { customerId: textOr(row.customerId), number: numberOr(row.number), name: textOr(row.name), openLineCount: numberOr(row.openLineCount) }
}

function readDossier(raw: unknown): RentTransferDossier {
  const row = (raw ?? {}) as Record<string, unknown>
  return {
    dossierId: textOr(row.dossierId),
    number: numberOrNull(row.number),
    name: textOr(row.name),
    responsibleName: textOr(row.responsibleName),
    customerId: typeof row.customerId === 'string' ? row.customerId : null,
    customerName: textOr(row.customerName),
    isLocked: row.isLocked === true,
    openLineCount: numberOr(row.openLineCount),
  }
}

function readTransfer(raw: unknown): RentTransfer {
  const row = (raw ?? {}) as Record<string, unknown>
  const steps = Array.isArray(row.steps) ? row.steps : []
  return {
    id: textOr(row.id),
    sourceDossierId: textOr(row.sourceDossierId),
    targetDossierId: textOr(row.targetDossierId),
    state: numberOr(row.state),
    movedCount: numberOr(row.movedCount),
    message: textOr(row.message),
    steps: steps.map((value: unknown) => {
      const step = (value ?? {}) as Record<string, unknown>
      return {
        sourceOrderId: textOr(step.sourceOrderId),
        newOrderId: textOr(step.newOrderId),
        newOrderNumber: numberOrNull(step.newOrderNumber),
        state: numberOr(step.state),
        error: typeof step.error === 'string' && step.error !== '' ? step.error : null,
      }
    }),
  }
}

export const rentTransferApi = {
  customers: async (search: string, page: number) =>
    readPage(await api<RentTransferPage<unknown>>(`${base}/customers${queryOf({ search: search.trim(), page, pageSize: rentTransferPageSize })}`), readCustomer),
  sources: async (customerId: string) => {
    const rows = await api<unknown[]>(`${base}/sources${queryOf({ customerId })}`)
    return Array.isArray(rows) ? rows.map(readDossier) : []
  },
  targets: async (sourceDossierId: string, search: string, page: number) =>
    readPage(
      await api<RentTransferPage<unknown>>(`${base}/targets${queryOf({ sourceDossierId, search: search.trim(), page, pageSize: rentTransferPageSize })}`),
      readDossier,
    ),
  create: async (sourceDossierId: string, targetDossierId: string) =>
    readTransfer(await api<unknown>(base, { method: 'POST', body: { sourceDossierId, targetDossierId } })),
  resume: async (id: string) => readTransfer(await api<unknown>(`${base}/${encodeURIComponent(id)}/resume`, { method: 'POST' })),
  get: async (id: string) => readTransfer(await api<unknown>(`${base}/${encodeURIComponent(id)}`)),
}

export const rentTransferQueryKey = ['warehouse', 'rent-transfers'] as const

/** Anzahl erledigter Schritte (für «Auftrag n von m»). */
export const doneSteps = (transfer: RentTransfer): number => transfer.steps.filter((step) => step.state === rentTransferStepStates.done).length
