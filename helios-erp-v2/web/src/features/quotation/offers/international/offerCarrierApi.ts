import { api } from '../../../../lib/api'

// Verkehrsträger und Kalkulation einer Offerte (Offerte-Entwurf 3.5, 4.7, 8.3).
// Routen unter `api/v1/quotation/offers/{id}/carriers`. Schreibende Aufrufe liefern den
// Verkehrsträger im Stand nach dem Speichern zurück, frisch gerechnet.

/** Art einer Kalkulationszeile (Altsystem `intProfitOrTotal`). */
export const calculationLineKind = { cost: 0, profit: 1, total: 2 } as const
export type CalculationLineKind = (typeof calculationLineKind)[keyof typeof calculationLineKind]

/** Woher der Betrag einer Kostenzeile kommt. */
export const calculationCostSource = { manual: 0, servicePositions: 1, salesPositions: 2 } as const
export type CalculationCostSource = (typeof calculationCostSource)[keyof typeof calculationCostSource]

/** Handwert am Total. */
export const marginOverrideKind = { none: 0, percent: 1, amount: 2, salesAmount: 3 } as const
export type MarginOverrideKind = (typeof marginOverrideKind)[keyof typeof marginOverrideKind]

export interface OfferCalculationLine {
  id: string
  /** Versionsmarke der Zeile: beim Ändern, Löschen und Zuordnen von Etappen mitgeben. */
  version: number
  legacyId: number | null
  kind: CalculationLineKind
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
  isMarginPercentManual: boolean
  isMarginAmountManual: boolean
  salesPrice: number
  salesAmount: number
  vatCodeId: string | null
  vatRatePercent: number | null
  vatAmount: number
  actualQuantity: number
  actualAmount: number
  isIncluded: boolean
  costSource: CalculationCostSource
  /** Preis FW, Preis CHF und Preis VK sind gesperrt («Calc» gesetzt). */
  isPriceLocked: boolean
  stageIds: string[]
}

export interface OfferCarrier {
  id: string
  offerId: string
  legacyId: number | null
  /** Versionsmarke der Angaben; ändert sich nicht mit der Kalkulation. */
  version: number
  sortOrder: number
  carrierTypeNumber: number
  description: string
  shippingAddressId: string | null
  shippingContactId: string | null
  duration: string
  volumeM3: number
  volumeCuft: number
  weightCuft: number
  weightKg: number
  weightLbs: number
  collisCount: number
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
  isPrint: boolean
  isActive: boolean
  isApproved: boolean
  approvedByUserId: string | null
  approvedAt: string | null
  /** Σ Betrag FW der inkludierten Zeilen; `null` bei verschiedenen Währungen. */
  costAmountForeign: number | null
  costAmount: number
  marginPercent: number
  marginAmount: number
  /** Verkauf ohne MwSt. */
  salesAmount: number
  /** Σ Gesamt der nicht inkludierten Zeilen. */
  extrasSalesAmount: number
  vatAmount: number
  marginOverrideKind: MarginOverrideKind
  marginOverrideValue: number
  /** Genehmigt oder nicht aktiv: Die Kalkulation lässt sich nicht ändern. */
  isCalculationLocked: boolean
  lines: OfferCalculationLine[]
}

export interface OfferCalculationStage {
  id: string
  number: number
  name: string
}

export interface OfferCarrierList {
  offerId: string
  offerDate: string
  isOfferEditable: boolean
  carriers: OfferCarrier[]
  stages: OfferCalculationStage[]
  approvalAvailable: boolean
  /** Freigabegrenze des angemeldeten Benutzers im Bereich der Offerte; `null` = keine. */
  approvalLimit: number | null
  positionsAvailable: boolean
  warnings: string[]
}

/** Angaben eines Verkehrsträgers beim Anlegen und Ändern. */
export interface OfferCarrierData {
  sortOrder: number
  carrierTypeNumber: number
  description: string
  shippingAddressId: string | null
  shippingContactId: string | null
  duration: string
  volumeM3: number
  volumeCuft: number
  weightCuft: number
  weightKg: number
  weightLbs: number
  collisCount: number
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
  isPrint: boolean
  isActive: boolean
}

/** Eingaben einer Kalkulationszeile. `exchangeRate` 0 heisst: Kurs am Offertdatum lesen. */
export interface OfferCalculationLineData {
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
  isMarginPercentManual: boolean
  salesPrice: number
  vatCodeId: string | null
  actualQuantity: number
  actualAmount: number
  isIncluded: boolean
}

/** Grenzen wie in der API (`OfferCalculationLimits`, `OfferCalculationLine`). */
export const offerCarrierLimits = { text: 255, description: 4000, lineDescription: 500, calcCode: 50 } as const

/** Gruppenschlüssel des Typs «Verkehrsträger». */
export const carrierTypeGroupKey = 1240

export const offerCarriersQueryKey = (offerId: string) => ['quotation', 'offers', offerId, 'carriers'] as const

export function carrierDataOf(carrier: OfferCarrier): OfferCarrierData {
  return {
    sortOrder: carrier.sortOrder,
    carrierTypeNumber: carrier.carrierTypeNumber,
    description: carrier.description,
    shippingAddressId: carrier.shippingAddressId,
    shippingContactId: carrier.shippingContactId,
    duration: carrier.duration,
    volumeM3: carrier.volumeM3,
    volumeCuft: carrier.volumeCuft,
    weightCuft: carrier.weightCuft,
    weightKg: carrier.weightKg,
    weightLbs: carrier.weightLbs,
    collisCount: carrier.collisCount,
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
    isPrint: carrier.isPrint,
    isActive: carrier.isActive,
  }
}

export function lineDataOf(line: OfferCalculationLine): OfferCalculationLineData {
  return {
    description: line.description,
    agentCustomerId: line.agentCustomerId,
    currencyId: line.currencyId,
    exchangeRate: line.exchangeRate,
    calcCode: line.calcCode,
    quantity: line.quantity,
    priceForeign: line.priceForeign,
    amountForeign: line.amountForeign,
    price: line.price,
    amount: line.amount,
    marginPercent: line.marginPercent,
    isMarginPercentManual: line.isMarginPercentManual,
    salesPrice: line.salesPrice,
    vatCodeId: line.vatCodeId,
    actualQuantity: line.actualQuantity,
    actualAmount: line.actualAmount,
    isIncluded: line.isIncluded,
  }
}

/** Vorgaben eines neuen Verkehrsträgers wie im Original: nicht aktiv, nicht gedruckt (`CTX:84-100`). */
export function newCarrierData(sortOrder: number): OfferCarrierData {
  return {
    sortOrder,
    carrierTypeNumber: 0,
    description: '',
    shippingAddressId: null,
    shippingContactId: null,
    duration: '',
    volumeM3: 0,
    volumeCuft: 0,
    weightCuft: 0,
    weightKg: 0,
    weightLbs: 0,
    collisCount: 0,
    pickupDate: null,
    deliveryDate: null,
    packingDate: null,
    airline: '',
    shipName: '',
    awb: '',
    billOfLadingNo: '',
    sealNo: '',
    containerNo: '',
    etsDate: null,
    etsCity: '',
    etaDate: null,
    etaCity: '',
    chargeableWeightText: '',
    motorVehicleText: '',
    liftvanCount: 0,
    skyboxCount: 0,
    isPrint: false,
    isActive: false,
  }
}

/** «neue Zeile»: leer, nicht inkludiert (`CTX:220-234`). */
const emptyLineData: OfferCalculationLineData = {
  description: '',
  agentCustomerId: null,
  currencyId: null,
  exchangeRate: 0,
  calcCode: '',
  quantity: 0,
  priceForeign: 0,
  amountForeign: 0,
  price: 0,
  amount: 0,
  marginPercent: 0,
  isMarginPercentManual: false,
  salesPrice: 0,
  vatCodeId: null,
  actualQuantity: 0,
  actualAmount: 0,
  isIncluded: false,
}

const base = (offerId: string) => `/quotation/offers/${offerId}/carriers`

export const offerCarrierApi = {
  /** Verkehrsträger mit Kalkulation, Etappen und eigener Freigabegrenze; verlangt das Leserecht der Offerte. */
  list: (offerId: string) => api<OfferCarrierList>(base(offerId)),

  create: (offerId: string, data: OfferCarrierData) => api<OfferCarrier>(base(offerId), { method: 'POST', body: data }),

  update: (offerId: string, carrierId: string, version: number, data: OfferCarrierData) =>
    api<OfferCarrier>(`${base(offerId)}/${carrierId}`, { method: 'PUT', body: { version, data } }),

  remove: (offerId: string, carrierId: string, version: number) =>
    api<void>(`${base(offerId)}/${carrierId}?version=${version}`, { method: 'DELETE' }),

  /** «Kopieren Verkehrsträger mit Kalkulation». */
  copy: (offerId: string, carrierId: string) => api<OfferCarrier>(`${base(offerId)}/${carrierId}/copy`, { method: 'POST' }),

  approve: (offerId: string, carrierId: string, isApproved: boolean) =>
    api<OfferCarrier>(`${base(offerId)}/${carrierId}/approval`, { method: 'PUT', body: { isApproved } }),

  /** «Hinzufügen»: Zeilen aus einem Kalkulationsschema. */
  createCalculation: (offerId: string, carrierId: string, templateId: string) =>
    api<OfferCarrier>(`${base(offerId)}/${carrierId}/calculation`, { method: 'POST', body: { templateId } }),

  setMargin: (offerId: string, carrierId: string, kind: MarginOverrideKind, value: number) =>
    api<OfferCarrier>(`${base(offerId)}/${carrierId}/margin`, { method: 'PUT', body: { kind, value } }),

  /** «neue Zeile». */
  addLine: (offerId: string, carrierId: string) =>
    api<OfferCarrier>(`${base(offerId)}/${carrierId}/lines`, { method: 'POST', body: emptyLineData }),

  updateLine: (offerId: string, carrierId: string, lineId: string, version: number, data: OfferCalculationLineData) =>
    api<OfferCarrier>(`${base(offerId)}/${carrierId}/lines/${lineId}`, { method: 'PUT', body: { version, data } }),

  removeLine: (offerId: string, carrierId: string, lineId: string, version: number) =>
    api<OfferCarrier>(`${base(offerId)}/${carrierId}/lines/${lineId}?version=${version}`, { method: 'DELETE' }),

  setLineStages: (offerId: string, carrierId: string, lineId: string, version: number, stageIds: string[]) =>
    api<OfferCarrier>(`${base(offerId)}/${carrierId}/lines/${lineId}/stages`, { method: 'PUT', body: { version, stageIds } }),
}

// --- Zahlen in Eingabefeldern ----------------------------------------------------------

/**
 * Zahl aus einem Eingabefeld: Tausendertrennzeichen (Apostroph, Leerzeichen) entfallen, ein Komma
 * gilt als Dezimalpunkt, ein leeres Feld als 0. Mehr Nachkommastellen als `decimals` oder kein
 * gültiger Wert ergeben `null`.
 */
export function parseDecimal(value: string, decimals: number, allowNegative = true): number | null {
  const text = value.replace(/['’\s]/g, '').replace(',', '.')
  if (text === '' || text === '-') {
    return 0
  }
  const sign = allowNegative ? '-?' : ''
  const pattern = new RegExp(`^${sign}\\d{1,14}(\\.\\d{0,${decimals}})?$`)
  return pattern.test(text) ? Number(text) : null
}

/** Zahl für ein Eingabefeld, ohne Tausendertrennzeichen; 0 bleibt leer, wenn `blankZero`. */
export function formatInput(value: number, decimals: number, blankZero = false): string {
  if (blankZero && value === 0) {
    return ''
  }
  const text = value.toFixed(decimals)
  return decimals > 2 ? text.replace(/0{1,2}$/, '') : text
}

const amountFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Betrag mit zwei Stellen und Tausendertrennzeichen, z. B. «1’234.50». */
export function formatAmount(value: number | null | undefined): string {
  return value === null || value === undefined ? '' : amountFormat.format(value)
}
