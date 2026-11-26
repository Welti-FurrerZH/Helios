import { api } from '../../../../lib/api'
import { ordersQueryKey } from '../orderApi'

// Schnittstelle des Reiters «Schadenfall» des Auftrags zu den Routen unter
// `api/v1/order/orders/{orderId}/claims` (Entwurf Auftrag 8.3, Paket 7). Das Journal führt der
// Server nach R-40; die Maske zeigt es nur. Befehle liefern nur die Id bzw. nichts (Entwurf 5.3).

/** Ein Eintrag des Journals. */
export interface OrderClaimJournalEntry {
  id: string
  sequence: number
  statusDate: string | null
  statusNumber: number
  paymentDate: string | null
  claimPayment: number
}

/** Ein Schadenfall (`OrderClaimDto`). */
export interface OrderClaim {
  id: string
  orderId: string
  /** «Nr.»: laufende Nummer im Auftrag. */
  number: number
  legacyId: number | null
  version: number
  insuranceReferenceNo: string
  claimTypeNumber: number
  originatorNumber: number
  insuranceTypeNumber: number
  franchiseTypeNumber: number
  coverageTypeNumber: number
  claimDate: string | null
  insuranceSum: number
  claimAmount: number
  compensation: number
  paymentDate: string | null
  claimPayment: number
  statusDate: string | null
  statusNumber: number
  description: string
  journal: OrderClaimJournalEntry[]
}

export interface OrderClaimList {
  orderId: string
  /** Recht, Dossier und Kunde nicht gesperrt (R-33, R-34). */
  isEditable: boolean
  claims: OrderClaim[]
}

/** Die Angaben eines Schadenfalls (Server: `OrderClaimData`). */
export interface OrderClaimData {
  insuranceReferenceNo: string
  claimTypeNumber: number
  originatorNumber: number
  insuranceTypeNumber: number
  franchiseTypeNumber: number
  coverageTypeNumber: number
  claimDate: string | null
  insuranceSum: number
  claimAmount: number
  compensation: number
  paymentDate: string | null
  claimPayment: number
  statusDate: string | null
  statusNumber: number
  description: string
}

/** Typgruppen der Auswahlfelder (Server: `OrderTypeGroups`). */
export const claimTypeGroups = {
  claimType: 1335,
  originator: 1338,
  claimStatus: 1342,
  insuranceType: 1428,
  franchiseType: 1431,
  coverageType: 1435,
} as const

/** Längen wie in der API (`OrderClaim`). */
export const orderClaimLimits = { reference: 255, description: 20_000 } as const

export const orderClaimsQueryKey = (orderId: string) => [...ordersQueryKey, 'claims', orderId] as const

export function claimDataOf(claim: OrderClaim): OrderClaimData {
  return {
    insuranceReferenceNo: claim.insuranceReferenceNo,
    claimTypeNumber: claim.claimTypeNumber,
    originatorNumber: claim.originatorNumber,
    insuranceTypeNumber: claim.insuranceTypeNumber,
    franchiseTypeNumber: claim.franchiseTypeNumber,
    coverageTypeNumber: claim.coverageTypeNumber,
    claimDate: claim.claimDate,
    insuranceSum: claim.insuranceSum,
    claimAmount: claim.claimAmount,
    compensation: claim.compensation,
    paymentDate: claim.paymentDate,
    claimPayment: claim.claimPayment,
    statusDate: claim.statusDate,
    statusNumber: claim.statusNumber,
    description: claim.description,
  }
}

const base = (orderId: string) => `/order/orders/${encodeURIComponent(orderId)}/claims`

export const orderClaimApi = {
  list: (orderId: string) => api<OrderClaimList>(base(orderId)),
  /** Neuer, leerer Schadenfall; liefert die Id. */
  create: async (orderId: string): Promise<string> => (await api<{ id: string }>(base(orderId), { method: 'POST', body: {} })).id,
  update: (orderId: string, claimId: string, version: number, data: OrderClaimData) =>
    api<void>(`${base(orderId)}/${encodeURIComponent(claimId)}`, { method: 'PUT', body: { version, data } }),
  remove: (orderId: string, claimId: string, version: number) =>
    api<void>(`${base(orderId)}/${encodeURIComponent(claimId)}?version=${version}`, { method: 'DELETE' }),
}
