import { api } from '../../../../lib/api'
import { wmsQueryRoot } from '../shared/wmsFormat'

// Preismodell eines Lagerkunden (Teil 1, Routen `api/v1/warehouse/wms/pricing/{clientId}`; Masken-Entwurf
// 2.5, 4.4). Ein Lagerkunde hat ein Preismodell; gespeichert wird es als Ganzes mit Versionsmarke:
// Stufen (Prozessschritte), Stufengruppen («Schritte je Auftragstyp»), Distanzen und Preise der Eingabe
// ersetzen die bisherigen; was fehlt, wird entfernt (Kern WR-70).

export interface WmsPriceStep {
  id: string
  /** Auftragsart der Stufe (Liste 1087). */
  lineTypeNumber: number
  description: string
  sortOrder: number
}

/** Die Auftragsart kostet die Stufe (`tblItemPriceModelStepsGroup`). */
export interface WmsPriceStepGroup {
  id: string
  lineTypeNumber: number
  stepId: string
  description: string
}

export interface WmsPriceDistance {
  id: string
  description: string
  kmFrom: number
  kmTo: number
  showInPortal: boolean
}

export interface WmsPriceEntry {
  categoryId: string
  distanceId: string
  stepId: string
  price: number
}

export interface WmsPriceCategory {
  id: string
  number: string
  name: string
}

/** Auftragsart (Liste 1087 des WMS). */
export interface WmsLineType {
  number: number
  letter: string
  name: string
}

export interface WmsPriceModel {
  clientId: string
  /** Leer, solange der Lagerkunde kein Preismodell hat. */
  modelId: string | null
  version: number | null
  description: string
  /** Vorgabe-Distanz des Lagerkunden (Kern WR-71). */
  defaultDistanceId: string | null
  steps: WmsPriceStep[]
  stepGroups: WmsPriceStepGroup[]
  distances: WmsPriceDistance[]
  prices: WmsPriceEntry[]
  categories: WmsPriceCategory[]
  lineTypes: WmsLineType[]
}

export interface WmsPriceStepInput {
  key: string
  id: string | null
  lineTypeNumber: number
  description: string
  sortOrder: number
}

export interface WmsPriceStepGroupInput {
  lineTypeNumber: number
  stepKey: string
  description: string | null
}

export interface WmsPriceDistanceInput {
  key: string
  id: string | null
  description: string
  kmFrom: number
  kmTo: number
  showInPortal: boolean
}

export interface WmsPriceEntryInput {
  categoryId: string
  distanceKey: string
  stepKey: string
  price: number
}

export interface WmsPriceModelInput {
  description: string
  steps: WmsPriceStepInput[]
  stepGroups: WmsPriceStepGroupInput[]
  distances: WmsPriceDistanceInput[]
  prices: WmsPriceEntryInput[]
}

/** Grenzen wie im Server (`WmsPricingLimits`, `WmsValues`). */
export const priceModelLimits = { parts: 500, prices: 20_000, key: 64, text: 200, maxMoney: 9_999_999_999_999.99, maxKm: 99_999_999.99 } as const

export const priceModelQueryKey = (clientId: string) => [...wmsQueryRoot, 'pricing', clientId] as const

const base = '/warehouse/wms/pricing'

export const priceModelApi = {
  /** Preismodell mit Kategorien und Auftragsarten; Recht `warehouse.wms.pricemodels.view`. */
  get: (clientId: string) => api<WmsPriceModel>(`${base}/${clientId}`),

  /** Speichert das Modell als Ganzes; ohne Modell legt der Server eines an (`version` leer). */
  save: (clientId: string, version: number | null, input: WmsPriceModelInput) =>
    api<WmsPriceModel>(`${base}/${clientId}`, { method: 'PUT', body: { version, data: input } }),
}

/** Distanz in der Auswahl: «Bezeichnung (von–bis km)». */
export function distanceLabel(distance: WmsPriceDistance): string {
  return `${distance.description || '(ohne Bezeichnung)'} (${distance.kmFrom}–${distance.kmTo} km)`
}
