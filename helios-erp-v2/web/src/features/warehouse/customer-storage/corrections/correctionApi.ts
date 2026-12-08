import { api } from '../../../../lib/api'
import type { CustomerGood } from '../goods/goodsApi'
import type { StoragePage } from '../shared/storageFormat'

// Aufrufe der Maske «Kunden-Güter Buchungen korrigieren» (Entwurf Kundenlager 5.9, 8.4 «K3»; Server:
// `GoodsCorrectionsController`, `api/v1/warehouse/goods-corrections`). Rechte und Bereich prüft der Server:
// ohne Administratorrecht gilt stets der eigene Bereich.

/** Kriterien der Suche (R-KL-40). Mindestens Kunde, Auftrags-Nr. oder Bereich ist nötig. */
export interface CorrectionSearchParams {
  /** Bereich der Lagermiete-Zeile; wirkt nur für Administratoren. */
  departmentId?: string
  /** Sparte der Lagermiete-Zeile. */
  branchId?: string
  customerId?: string
  /** Auftrags-Nr. als Zahl (30000001); sie bestimmt Auftrag und Kunde. */
  orderNumber?: number
  page: number
}

/** Treffer der Suche (`CorrectionGoodRowDto`, A-KL-19). */
export interface CorrectionGoodRow {
  id: string
  labelNumber: number | null
  description: string
  /** Bestand an Lager (ohne Lagerort 0). */
  balance: number
}

/** Summe der Lagermiete-Zeilen eines Auftrags und Artikels (`CorrectionRentGroupDto`). */
export interface CorrectionRentGroup {
  orderId: string
  dossierNumber: number | null
  orderNumber: number
  orderDate: string
  itemName: string
  quantity: number
  returnedQuantity: number
  balance: number
}

/** Journalzeile eines Guts (`CorrectionJournalRowDto`); korrigierbar sind `valueDate` und `text`. */
export interface CorrectionJournalRow {
  id: string
  goodId: string
  /** 1 Einlagerung, 2 Auslagerung, 3 Umlagerung; andere aus den Altdaten. */
  movement: number
  quantity: number
  valueDate: string
  text: string
  fromPath: string
  toPath: string
  movedAt: string
  version: number
}

/** Was die Korrektur geladen hat (`GoodsCorrectionDto`): je Gut sein Journal, neueste Zeile zuerst. */
export interface GoodsCorrection {
  rentGroups: CorrectionRentGroup[]
  goods: CustomerGood[]
  journal: CorrectionJournalRow[]
}

/** Geänderte Journalzeile für «Speichern» (`GoodsJournalCorrection`, R-KL-42). */
export interface JournalCorrection {
  id: string
  expectedVersion: number
  valueDate: string
  text: string
}

/** Grenzen wie auf dem Server (`GoodsCorrectionLimits`, `CustomerStorageValues.TextMaxLength`). */
export const correctionLimits = {
  /** Treffer je Seite der Suche. */
  pageSize: 100,
  /** Güter je Laden. */
  maxGoods: 200,
  /** Journalzeilen je Speichern. */
  maxCorrections: 5000,
  /** Länge eines geänderten Texts. */
  text: 1000,
} as const

export const goodsCorrectionsQueryKey = ['warehouse', 'goods-corrections'] as const
export const correctionSearchQueryKey = (params: CorrectionSearchParams) =>
  [...goodsCorrectionsQueryKey, 'search', params.departmentId ?? '', params.branchId ?? '', params.customerId ?? '', params.orderNumber ?? 0, params.page] as const
export const correctionLoadQueryKey = (goodIds: readonly string[]) => [...goodsCorrectionsQueryKey, 'load', ...goodIds] as const

const base = '/warehouse/goods-corrections'

export const correctionApi = {
  /** Suche (R-KL-40): Güter mit Lagermiete-Zeile, auf dem Server geblättert. */
  search: (params: CorrectionSearchParams) => {
    const query = new URLSearchParams()
    if (params.departmentId !== undefined && params.departmentId !== '') {
      query.set('departmentId', params.departmentId)
    }
    if (params.branchId !== undefined && params.branchId !== '') {
      query.set('branchId', params.branchId)
    }
    if (params.customerId !== undefined && params.customerId !== '') {
      query.set('customerId', params.customerId)
    }
    if (params.orderNumber !== undefined) {
      query.set('orderNumber', String(params.orderNumber))
    }
    query.set('page', String(params.page))
    query.set('pageSize', String(correctionLimits.pageSize))
    return api<StoragePage<CorrectionGoodRow>>(`${base}/goods?${query.toString()}`)
  },

  /** Laden (R-KL-41): Summen der Lagermiete-Zeilen, die Güter und ihre Journale; höchstens 200 Güter. */
  load: (goodIds: readonly string[]) => api<GoodsCorrection>(`${base}/load`, { method: 'POST', body: { goodIds } }),

  /** «Speichern» (R-KL-42): nur die geänderten Journalzeilen, nur Valuta und Text. */
  saveJournal: (rows: JournalCorrection[]) => api<void>(`${base}/journal`, { method: 'PUT', body: { rows } }),
}

// ---- Eingaben der Maske ---------------------------------------------------------------------------

/** Nicht gespeicherte Eingaben zu einer Journalzeile: nur die angefassten Felder. */
export interface JournalDraft {
  valueDate?: string
  text?: string
}

/** Journalzeile der Maske: die Zeile, ihre Feldwerte, was geändert und was fehlerhaft ist. */
export interface JournalView {
  row: CorrectionJournalRow
  valueDate: string
  text: string
  dateChanged: boolean
  textChanged: boolean
  dateError: string | undefined
  textError: string | undefined
  isChanged: boolean
  hasErrors: boolean
  /** Zeile für «Speichern»; `null`, solange nichts geändert oder etwas fehlerhaft ist. */
  correction: JournalCorrection | null
}

/** Stellt eine Journalzeile mit den Eingaben der Maske zusammen und prüft sie wie der Server. */
export function journalViewOf(row: CorrectionJournalRow, draft: JournalDraft | undefined): JournalView {
  const valueDate = draft?.valueDate ?? row.valueDate
  const text = draft?.text ?? row.text
  const dateChanged = valueDate !== row.valueDate
  // Der Server vergleicht den Text ohne Leerraum an den Enden.
  const textChanged = text.trim() !== row.text.trim()
  const dateError = valueDate === '' ? 'Das Datum (Valuta) ist ein Pflichtfeld.' : undefined
  // Ein übernommener längerer Text bleibt erlaubt, solange er nicht geändert wird.
  const textError = textChanged && text.trim().length > correctionLimits.text ? `Der Text darf höchstens ${correctionLimits.text} Zeichen lang sein.` : undefined
  const isChanged = dateChanged || textChanged
  const hasErrors = dateError !== undefined || textError !== undefined
  return {
    row,
    valueDate,
    text,
    dateChanged,
    textChanged,
    dateError,
    textError,
    isChanged,
    hasErrors,
    correction: isChanged && !hasErrors ? { id: row.id, expectedVersion: row.version, valueDate, text: text.trim() } : null,
  }
}
