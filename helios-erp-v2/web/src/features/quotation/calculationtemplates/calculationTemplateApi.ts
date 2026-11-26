import { api } from '../../../lib/api'

/** Zeile eines Kalkulationsschemas. */
export interface CalculationTemplateLine {
  id: string
  legacyId: number | null
  /** Reihenfolge innerhalb des Schemas, 0 bis 997. */
  sortOrder: number
  description: string
  /** «Dienstleistung»: Die Offerte holt den Betrag aus ihren Positionen Dienstleistung. */
  isServiceItem: boolean
  /** «Verkauf»: Die Offerte holt den Betrag aus ihren Positionen Verkauf. */
  isSalesItem: boolean
  /** Die Zeile zählt zum Total der Kalkulation (im Original «Optionen»). */
  isIncluded: boolean
  /** Kostenpreis in Firmenwährung, höchstens vier Nachkommastellen. */
  price: number
  /** Verkaufspreis in Firmenwährung, höchstens vier Nachkommastellen. */
  salesPrice: number
  /** Kennzeichen «Calc»: ist es gesetzt, sind die Preise der Zeile in der Offerte gesperrt. */
  calcCode: string
}

/** Kalkulationsschema mit seinen Zeilen. */
export interface CalculationTemplate {
  id: string
  legacyId: number | null
  name: string
  /** Nummer des Verkehrsträgers (Typ 1240) oder 0 für alle. */
  carrierTypeNumber: number
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. Sie wechselt auch bei Änderungen an Zeilen. */
  version: number
  lines: CalculationTemplateLine[]
}

/** Zeile beim Speichern: ohne `id` wird sie angelegt, mit `id` geändert. */
export interface CalculationTemplateLineInput {
  id: string | null
  sortOrder: number
  description: string
  isServiceItem: boolean
  isSalesItem: boolean
  isIncluded: boolean
  price: number
  salesPrice: number
  calcCode: string
}

/** Der ganze Inhalt der Maske. Zeilen, die fehlen, werden gelöscht. */
export interface CalculationTemplateInput {
  name: string
  carrierTypeNumber: number
  lines: CalculationTemplateLineInput[]
}

/** Eintrag der Auswahlliste für die Offerte, ohne die Zeilen. */
export interface CalculationTemplateOption {
  id: string
  legacyId: number | null
  name: string
  carrierTypeNumber: number
  lineCount: number
}

/** Gruppenschlüssel des Typs «Verkehrsträger» in der Maske «Typen». */
export const carrierTypeGroupKey = 1240

/** Grenzen wie in der API (`CalculationTemplate`, `CalculationTemplateLine`). */
export const calculationTemplateLimits = { name: 200, description: 255, calcCode: 50, sortOrder: 997, priceDecimals: 4 } as const

const base = '/quotation/calculation-templates'

export const calculationTemplateApi = {
  /** Alle Schemas mit Zeilen; verlangt das Leserecht der Maske «Kalkulationsschema». */
  list: () => api<CalculationTemplate[]>(base),

  /**
   * Auswahlliste für die Offerte; verlangt nur eine Anmeldung. Mit `carrierTypeNumber` die Schemas
   * dieses Verkehrsträgers und jene für alle Verkehrsträger, sonst alle.
   */
  options: (carrierTypeNumber?: number) =>
    api<CalculationTemplateOption[]>(carrierTypeNumber === undefined ? `${base}/options` : `${base}/options?carrierTypeNumber=${carrierTypeNumber}`),

  create: (input: CalculationTemplateInput) => api<CalculationTemplate>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: CalculationTemplateInput) =>
    api<CalculationTemplate>(`${base}/${id}`, { method: 'PUT', body: { version, data: input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
