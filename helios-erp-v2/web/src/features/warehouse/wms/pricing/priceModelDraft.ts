import { parseWmsDecimal } from '../shared/wmsFormat'
import { priceModelLimits, type WmsPriceModel, type WmsPriceModelInput } from './priceModelApi'

// Arbeitsstand der Maske «Artikel-Preismodell»: Schritte, Distanzen, Zuordnungen und Preise mit
// Schlüsseln. Gespeicherte Teile tragen ihre Id als Schlüssel, neue einen erzeugten («neu-…»). Preise
// stehen als Text, wie eingegeben; eine leere Zelle ist kein Preis (WR-M28), ein gespeicherter Preis 0 bleibt
// «0» (er verschwindet nicht beim nächsten Speichern). Geprüft mit `pricing/tests/priceModelDraft.test.mjs`.

export interface StepDraft {
  key: string
  id: string | null
  lineTypeNumber: number
  description: string
}

export interface DistanceDraft {
  key: string
  id: string | null
  description: string
  kmFrom: number
  kmTo: number
  showInPortal: boolean
}

export interface PriceModelDraft {
  /** Es gibt ein Modell (gespeichert oder mit «Neues Preismodell» begonnen). */
  exists: boolean
  description: string
  steps: StepDraft[]
  distances: DistanceDraft[]
  /** Zuordnungen «Schritte je Auftragstyp»: Schlüssel `groupKey(lineType, stepKey)`, Wert Bezeichnung oder leer. */
  groups: Record<string, string | null>
  /** Preise: Schlüssel `priceKey(categoryId, distanceKey, stepKey)`, Wert Text der Zelle. */
  prices: Record<string, string>
}

export interface PriceCell {
  categoryId: string
  distanceKey: string
}

export const groupKey = (lineTypeNumber: number, stepKey: string) => `${lineTypeNumber}|${stepKey}`
export const priceKey = (categoryId: string, distanceKey: string, stepKey: string) => `${categoryId}|${distanceKey}|${stepKey}`

export const emptyPriceModelDraft = (): PriceModelDraft => ({ exists: false, description: '', steps: [], distances: [], groups: {}, prices: {} })

export function priceModelDraftOf(model: WmsPriceModel): PriceModelDraft {
  const groups: Record<string, string | null> = {}
  for (const group of model.stepGroups) {
    groups[groupKey(group.lineTypeNumber, group.stepId)] = group.description === '' ? null : group.description
  }
  const prices: Record<string, string> = {}
  for (const entry of model.prices) {
    prices[priceKey(entry.categoryId, entry.distanceId, entry.stepId)] = String(entry.price)
  }
  return {
    exists: model.modelId !== null,
    description: model.description,
    steps: [...model.steps]
      .sort((a, b) => a.sortOrder - b.sortOrder || a.description.localeCompare(b.description, 'de-CH'))
      .map((step) => ({ key: step.id, id: step.id, lineTypeNumber: step.lineTypeNumber, description: step.description })),
    distances: [...model.distances]
      .sort((a, b) => a.kmFrom - b.kmFrom || a.kmTo - b.kmTo || a.description.localeCompare(b.description, 'de-CH'))
      .map((distance) => ({ ...distance, key: distance.id, id: distance.id })),
    groups,
    prices,
  }
}

/** Preis einer Zelle als Zahl; `null` für leer, `undefined` für ungültig. */
export function cellPrice(text: string | undefined): number | null | undefined {
  if (text === undefined || text.trim() === '') {
    return null
  }
  const value = parseWmsDecimal(text, priceModelLimits.maxMoney)
  return value === null ? undefined : value
}

/** Baut die Eingabe für Teil 1; `invalid` nennt die Schlüssel der Zellen mit ungültigem Preis. */
export function buildPriceModelInput(draft: PriceModelDraft): { input: WmsPriceModelInput; invalid: string[] } {
  const stepKeys = new Set(draft.steps.map((step) => step.key))
  const distanceKeys = new Set(draft.distances.map((distance) => distance.key))
  const invalid: string[] = []
  const prices: WmsPriceModelInput['prices'] = []
  for (const [key, text] of Object.entries(draft.prices)) {
    const [categoryId = '', distanceKey = '', stepKey = ''] = key.split('|')
    if (!stepKeys.has(stepKey) || !distanceKeys.has(distanceKey)) {
      continue
    }
    const price = cellPrice(text)
    if (price === undefined) {
      invalid.push(key)
    } else if (price !== null) {
      prices.push({ categoryId, distanceKey, stepKey, price })
    }
  }
  const stepGroups: WmsPriceModelInput['stepGroups'] = []
  for (const [key, description] of Object.entries(draft.groups)) {
    const separator = key.indexOf('|')
    const stepKey = key.slice(separator + 1)
    if (stepKeys.has(stepKey)) {
      stepGroups.push({ lineTypeNumber: Number(key.slice(0, separator)), stepKey, description })
    }
  }
  return {
    invalid,
    input: {
      description: draft.description.trim(),
      steps: draft.steps.map((step, index) => ({ key: step.key, id: step.id, lineTypeNumber: step.lineTypeNumber, description: step.description, sortOrder: index + 1 })),
      stepGroups,
      distances: draft.distances.map((distance) => ({
        key: distance.key,
        id: distance.id,
        description: distance.description,
        kmFrom: distance.kmFrom,
        kmTo: distance.kmTo,
        showInPortal: distance.showInPortal,
      })),
      prices,
    },
  }
}

/** Entfernt einen Schritt mit seinen Zuordnungen und Preisen (WR-M26). */
export function withoutStep(draft: PriceModelDraft, stepKey: string): PriceModelDraft {
  return {
    ...draft,
    steps: draft.steps.filter((step) => step.key !== stepKey),
    groups: Object.fromEntries(Object.entries(draft.groups).filter(([key]) => key.slice(key.indexOf('|') + 1) !== stepKey)),
    prices: Object.fromEntries(Object.entries(draft.prices).filter(([key]) => key.split('|')[2] !== stepKey)),
  }
}

/** Entfernt eine Distanz mit ihren Preisen (WR-M27). */
export function withoutDistance(draft: PriceModelDraft, distanceKey: string): PriceModelDraft {
  return {
    ...draft,
    distances: draft.distances.filter((distance) => distance.key !== distanceKey),
    prices: Object.fromEntries(Object.entries(draft.prices).filter(([key]) => key.split('|')[1] !== distanceKey)),
  }
}

/** Ordnet einen Schritt einer Auftragsart zu oder hebt die Zuordnung auf (WR-M29); eine Bezeichnung bleibt. */
export function withGroup(draft: PriceModelDraft, lineTypeNumber: number, stepKey: string, on: boolean): PriceModelDraft {
  const groups = { ...draft.groups }
  const key = groupKey(lineTypeNumber, stepKey)
  if (on) {
    groups[key] = groups[key] ?? null
  } else {
    delete groups[key]
  }
  return { ...draft, groups }
}

let counter = 0

/** Schlüssel für einen neuen Schritt oder eine neue Distanz (eindeutig in der Sitzung, höchstens 64 Zeichen). */
export function newPartKey(): string {
  counter += 1
  return `neu-${Date.now().toString(36)}-${counter}`
}
