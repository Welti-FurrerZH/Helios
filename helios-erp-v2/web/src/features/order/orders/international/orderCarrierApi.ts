import { api } from '../../../../lib/api'
import { ordersQueryKey } from '../orderApi'

// Schnittstelle der Reiter «International» und «International Kalkulation» des Auftrags zu den
// Routen unter `api/v1/order/orders/{orderId}` (Entwurf Auftrag 8.3, Paket 7): Verkehrsträger,
// ihre aus der Offerte mitgenommenen Kalkulationszeilen (nur lesend) und die Agenten des Kopfs.
// Befehle liefern nur die Id bzw. nichts (Entwurf 5.3); die Reiter lesen danach neu.

/** Ein Verkehrsträger (`OrderCarrierDto`). */
export interface OrderCarrier {
  id: string
  orderId: string
  legacyId: number | null
  version: number
  sortOrder: number
  /** Typ 1240; 0 = keiner. */
  carrierTypeNumber: number
  shippingAddressId: string | null
  shippingContactId: string | null
  duration: string
  volumeM3: number
  volumeCuft: number
  weightKg: number
  weightLbs: number
  weightCuft: number
  pieceCount: number
  pickupDate: string | null
  deliveryDate: string | null
  packingDate: string | null
  airline: string
  shipName: string
  awb: string
  billOfLadingNo: string
  sealNo: string
  containerNo: string
  etsDate: string | null
  etsCity: string
  etaDate: string | null
  etaCity: string
  chargeableWeightText: string
  motorVehicleText: string
  liftvanCount: number
  skyboxCount: number
  // Aus der Offerte mitgenommen, in der Maske gesperrt.
  description: string
  currencyId: string | null
  amountForeign: number
  amount: number
  profitPercent: number
  profitAmount: number
  sellPrice: number
  sellAmount: number
  vatCodeId: string | null
  actualQuantity: number
  actualAmount: number
  isPrint: boolean
  isActive: boolean
  isApproved: boolean
  sourceCarrierId: string | null
  calculationLineCount: number
}

export interface OrderCarrierList {
  orderId: string
  orderDate: string
  /** Recht, Dossier und Kunde nicht gesperrt (R-33, R-34). */
  isEditable: boolean
  carriers: OrderCarrier[]
}

/** Die änderbaren Angaben (Server: `OrderCarrierData`). */
export interface OrderCarrierData {
  sortOrder: number
  carrierTypeNumber: number
  shippingAddressId: string | null
  shippingContactId: string | null
  duration: string
  volumeM3: number
  volumeCuft: number
  weightKg: number
  weightLbs: number
  weightCuft: number
  pieceCount: number
  pickupDate: string | null
  deliveryDate: string | null
  packingDate: string | null
  airline: string
  shipName: string
  awb: string
  billOfLadingNo: string
  sealNo: string
  containerNo: string
  etsDate: string | null
  etsCity: string
  etaDate: string | null
  etaCity: string
  chargeableWeightText: string
  motorVehicleText: string
  liftvanCount: number
  skyboxCount: number
}

/** Eine Kalkulationszeile, nur lesbar (`OrderCarrierCalculationLineDto`). */
export interface OrderCalculationLine {
  id: string
  legacyId: number | null
  /** 0 Kostenzeile, 1 «Profit», 2 «Total». */
  kind: number
  templateLineId: string | null
  sortOrder: number
  description: string
  agentCustomerId: string | null
  currencyId: string | null
  exchangeRate: number
  calcCode: string
  quantity: number
  priceForeign: number
  amountForeign: number
  price: number
  amount: number
  marginPercent: number
  marginAmount: number
  salesPrice: number
  salesAmount: number
  vatCodeId: string | null
  vatRatePercent: number
  vatAmount: number
  actualQuantity: number
  actualAmount: number
  isIncluded: boolean
  costSource: number
}

export interface OrderCarrierCalculation {
  carrierId: string
  lines: OrderCalculationLine[]
}

/** Die drei Agenten des Kopfs (Server: `OrderAgentsData`). */
export interface OrderAgents {
  bookingAgentAddressId: string | null
  bookingAgentContactId: string | null
  originAgentAddressId: string | null
  originAgentContactId: string | null
  destinationAgentAddressId: string | null
  destinationAgentContactId: string | null
}

/** Längen wie in der API (`OrderCarrier.TextMaxLength`). */
export const orderCarrierLimits = { text: 255 } as const

/** Typgruppe «Verkehrsträger». */
export const carrierTypeGroup = 1240

/** Art «Profit» einer Kalkulationszeile: bleibt wie im Original verborgen (Offerte). */
export const profitLineKind = 1

export const orderCarriersQueryKey = (orderId: string) => [...ordersQueryKey, 'carriers', orderId] as const
export const orderCarrierCalculationQueryKey = (orderId: string, carrierId: string) => [...ordersQueryKey, 'carriers', orderId, 'calculation', carrierId] as const

/** Die änderbaren Angaben eines gelesenen Verkehrsträgers. */
export function carrierDataOf(carrier: OrderCarrier): OrderCarrierData {
  return {
    sortOrder: carrier.sortOrder,
    carrierTypeNumber: carrier.carrierTypeNumber,
    shippingAddressId: carrier.shippingAddressId,
    shippingContactId: carrier.shippingContactId,
    duration: carrier.duration,
    volumeM3: carrier.volumeM3,
    volumeCuft: carrier.volumeCuft,
    weightKg: carrier.weightKg,
    weightLbs: carrier.weightLbs,
    weightCuft: carrier.weightCuft,
    pieceCount: carrier.pieceCount,
    pickupDate: carrier.pickupDate,
    deliveryDate: carrier.deliveryDate,
    packingDate: carrier.packingDate,
    airline: carrier.airline,
    shipName: carrier.shipName,
    awb: carrier.awb,
    billOfLadingNo: carrier.billOfLadingNo,
    sealNo: carrier.sealNo,
    containerNo: carrier.containerNo,
    etsDate: carrier.etsDate,
    etsCity: carrier.etsCity,
    etaDate: carrier.etaDate,
    etaCity: carrier.etaCity,
    chargeableWeightText: carrier.chargeableWeightText,
    motorVehicleText: carrier.motorVehicleText,
    liftvanCount: carrier.liftvanCount,
    skyboxCount: carrier.skyboxCount,
  }
}

const base = (orderId: string) => `/order/orders/${encodeURIComponent(orderId)}`

export const orderCarrierApi = {
  list: (orderId: string) => api<OrderCarrierList>(`${base(orderId)}/carriers`),
  /** Neuer, leerer Verkehrsträger am Ende der Liste; liefert die Id. */
  create: async (orderId: string): Promise<string> => (await api<{ id: string }>(`${base(orderId)}/carriers`, { method: 'POST', body: {} })).id,
  update: (orderId: string, carrierId: string, version: number, data: OrderCarrierData) =>
    api<void>(`${base(orderId)}/carriers/${encodeURIComponent(carrierId)}`, { method: 'PUT', body: { version, data } }),
  remove: (orderId: string, carrierId: string, version: number) =>
    api<void>(`${base(orderId)}/carriers/${encodeURIComponent(carrierId)}?version=${version}`, { method: 'DELETE' }),
  calculation: (orderId: string, carrierId: string) =>
    api<OrderCarrierCalculation>(`${base(orderId)}/carriers/${encodeURIComponent(carrierId)}/calculation`),
  /** Speichert die Agenten mit der Versionsmarke des Kopfs. */
  updateAgents: (orderId: string, version: number, data: OrderAgents) => api<void>(`${base(orderId)}/agents`, { method: 'PUT', body: { version, data } }),
}
