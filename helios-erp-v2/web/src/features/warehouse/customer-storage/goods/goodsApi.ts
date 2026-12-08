import { api } from '../../../../lib/api'
import { parseDecimal, quantityInputText, storageLimits, type GoodVersion, type StoragePage } from '../shared/storageFormat'

// Aufrufe der Maske «Güter» (Entwurf Kundenlager 8.4 «K2»; Server: `CustomerGoodsController`,
// `api/v1/warehouse/goods`). Rechte und Bereich prüft der Server; die Maske blendet nur aus.

/** Gut eines Kunden (`CustomerGoodDto`). */
export interface CustomerGood {
  id: string
  customerId: string
  uniqueNumber: number
  labelNumber: number | null
  /** «Ist Kiste»: Etiketten-Nr. aus dem Bereich der Kisten. */
  isCrate: boolean
  quantity: number
  returnedQuantity: number
  balance: number
  owner: string
  netWeight: number
  description: string
  remarks: string
  storedSince: string | null
  /** An Lager (mit Lagerort). */
  isStored: boolean
  locationPath: string
  /** Die Menge lässt sich nur ändern, solange das Gut nicht an Lager ist (A-KL-08). */
  canChangeQuantity: boolean
  version: number
}

/** Geänderte Zeile für «Speichern» (`CustomerGoodUpdate`). */
export interface CustomerGoodUpdate {
  id: string
  expectedVersion: number
  description: string
  remarks: string
  owner: string
  labelNumber: number | null
  quantity: number
  netWeight: number
  storedSince: string | null
}

/** Ergebnis von «Löschen» und «Transfer» (`GoodsBatchResult`): erledigte Güter und die gesperrten, die übergangen wurden. */
export interface GoodsBatchResult {
  done: number
  skipped: { id: string; labelNumber: number | null; description: string }[]
}

/** Zeilen je Seite der Liste (der Server nimmt höchstens 200). */
export const goodsPageSize = 50

export const customerGoodsQueryKey = ['warehouse', 'goods'] as const
export const goodsListQueryKey = (customerId: string, search: string, page: number) => [...customerGoodsQueryKey, 'list', customerId, search, page] as const
export const goodsByIdsQueryKey = (ids: readonly string[]) => [...customerGoodsQueryKey, 'by-ids', ...ids] as const

const base = '/warehouse/goods'

/** Jede Id einmal, in Teilen zu höchstens 200 (Grenze des Servers je Aufruf). */
function idChunks(ids: readonly string[]): string[][] {
  const unique = [...new Set(ids)]
  const chunks: string[][] = []
  for (let start = 0; start < unique.length; start += storageLimits.maxIds) {
    chunks.push(unique.slice(start, start + storageLimits.maxIds))
  }
  return chunks
}

export const goodsApi = {
  /** Güter eines Kunden, auf dem Server gesucht (Etiketten-Nr., Nr., Beschreibung, Eigentümer) und geblättert; sortiert nach Etiketten-Nr., dann Nr. */
  list: (customerId: string, search: string, page: number) => {
    const query = new URLSearchParams({ customerId })
    if (search !== '') {
      query.set('search', search)
    }
    query.set('page', String(page))
    query.set('pageSize', String(goodsPageSize))
    return api<StoragePage<CustomerGood>>(`${base}?${query.toString()}`)
  },

  /** Güter nach Id in der Reihenfolge von `ids` (z. B. die soeben angelegten); unbekannte fehlen. */
  byIds: async (ids: readonly string[]): Promise<CustomerGood[]> => {
    const parts = await Promise.all(idChunks(ids).map((chunk) => api<CustomerGood[]>(`${base}/by-ids`, { method: 'POST', body: chunk })))
    return parts.flat()
  },

  /** «Neu» (R-KL-30): legt `count` Güter an (sofort gespeichert) und liefert ihre Ids. */
  create: (customerId: string, count: number, isCrate: boolean) => api<string[]>(base, { method: 'POST', body: { customerId, count, isCrate } }),

  /** «Speichern» (R-KL-31): alle geänderten Zeilen in einem Aufruf. */
  update: (rows: CustomerGoodUpdate[]) => api<void>(base, { method: 'PUT', body: { rows } }),

  /** «Löschen» (R-KL-32); Güter mit Bestand an Lager bleiben und stehen in `skipped`. */
  remove: (goods: GoodVersion[]) => api<GoodsBatchResult>(`${base}/delete`, { method: 'POST', body: { goods } }),

  /** «Güter zu neuem Kunden transferieren» (R-KL-33); Güter mit Bestand bleiben und stehen in `skipped`. */
  transfer: (goods: GoodVersion[], targetCustomerId: string) => api<GoodsBatchResult>(`${base}/transfer`, { method: 'POST', body: { goods, targetCustomerId } }),
}

/** Pfad der Güterliste des Kunden (PDF). */
export const goodsListPrintPath = (customerId: string) => `${base}/print?customerId=${encodeURIComponent(customerId)}`

// ---- Eingaben der Maske ---------------------------------------------------------------------------

/** Felder eines Guts, wie sie in der Maske stehen (Text). */
export interface GoodValues {
  labelNumber: string
  quantity: string
  owner: string
  netWeight: string
  description: string
  remarks: string
  storedSince: string
}

export type GoodField = keyof GoodValues

/** Nicht gespeicherte Eingaben zu einem Gut: nur die angefassten Felder. */
export type GoodDraft = Partial<GoodValues>

/** Zeile der Maske: das Gut, seine Feldwerte, was geändert und was fehlerhaft ist. */
export interface GoodView {
  good: CustomerGood
  values: GoodValues
  changed: Partial<Record<GoodField, boolean>>
  errors: Partial<Record<GoodField, string>>
  isChanged: boolean
  hasErrors: boolean
  /** Zeile für «Speichern»; `null`, solange nichts geändert oder etwas fehlerhaft ist. */
  update: CustomerGoodUpdate | null
}

/** Ein geänderter Text über der Höchstlänge; der gespeicherte Text selbst gilt nie als zu lang. */
function isTooLong(text: string, saved: string, maxLength: number): boolean {
  const trimmed = text.trim()
  return trimmed !== saved.trim() && trimmed.length > maxLength
}

/**
 * Warum «Neu» für diesen Kunden gesperrt ist, oder `null`. Die Maske zeigt auch die Güter inaktiver Kunden
 * (das Original bietet nur aktive an, `CustomerGoods.resolved.xml:161-167`); neue Güter legt der Server für
 * sie nicht an (Regel `warehouse.goods.customer_inactive`), und ein gelöschter Kunde gilt als unbekannt.
 * Solange der Kunde nicht geladen ist, entscheidet der Server.
 */
export function newGoodsLock(customer: { isActive: boolean; isDeleted: boolean } | undefined): string | null {
  if (customer === undefined) {
    return null
  }
  if (customer.isDeleted) {
    return 'Der Kunde ist gelöscht; für ihn lassen sich keine Güter anlegen.'
  }
  return customer.isActive ? null : 'Der Kunde ist nicht aktiv; für ihn lassen sich keine Güter anlegen.'
}

/** Stellt ein Gut mit den Eingaben der Maske zusammen und prüft sie wie der Server. */
export function viewOf(good: CustomerGood, draft: GoodDraft | undefined): GoodView {
  const values: GoodValues = {
    labelNumber: draft?.labelNumber ?? (good.labelNumber === null ? '' : String(good.labelNumber)),
    quantity: draft?.quantity ?? quantityInputText(good.quantity),
    owner: draft?.owner ?? good.owner,
    netWeight: draft?.netWeight ?? quantityInputText(good.netWeight),
    description: draft?.description ?? good.description,
    remarks: draft?.remarks ?? good.remarks,
    storedSince: draft?.storedSince ?? good.storedSince ?? '',
  }
  const errors: Partial<Record<GoodField, string>> = {}

  const labelText = values.labelNumber.trim()
  let labelNumber = good.labelNumber
  if (draft?.labelNumber !== undefined) {
    if (labelText === '') {
      labelNumber = null
    } else if (/^\d{1,9}$/.test(labelText) && Number(labelText) > 0) {
      labelNumber = Number(labelText)
    } else {
      errors.labelNumber = 'Die Etiketten-Nr. ist eine ganze Zahl grösser als 0.'
    }
  }

  let quantity = good.quantity
  if (draft?.quantity !== undefined) {
    const parsed = parseDecimal(values.quantity)
    if (parsed === null) {
      errors.quantity = 'Die Menge ist eine Zahl ab 0 mit höchstens zwei Nachkommastellen.'
    } else {
      quantity = parsed
    }
  }

  let netWeight = good.netWeight
  if (draft?.netWeight !== undefined) {
    const parsed = parseDecimal(values.netWeight)
    if (parsed === null) {
      errors.netWeight = 'Das Nettogewicht ist eine Zahl ab 0 mit höchstens zwei Nachkommastellen.'
    } else {
      netWeight = parsed
    }
  }

  // Wie der Server (`CustomerGood.ChangedText`): Ein übernommener längerer Text bleibt erlaubt, solange er
  // nicht geändert wird; verglichen und gemessen wird ohne Leerraum an den Enden.
  if (isTooLong(values.description, good.description, storageLimits.description)) {
    errors.description = `Die Beschreibung darf höchstens ${storageLimits.description} Zeichen lang sein.`
  }
  if (isTooLong(values.remarks, good.remarks, storageLimits.remarks)) {
    errors.remarks = `Die Bemerkungen dürfen höchstens ${storageLimits.remarks} Zeichen lang sein.`
  }
  if (isTooLong(values.owner, good.owner, storageLimits.owner)) {
    errors.owner = `Der Eigentümer darf höchstens ${storageLimits.owner} Zeichen lang sein.`
  }
  const storedSince = values.storedSince === '' ? null : values.storedSince

  const changed: Partial<Record<GoodField, boolean>> = {
    labelNumber: errors.labelNumber !== undefined || labelNumber !== good.labelNumber,
    quantity: errors.quantity !== undefined || quantity !== good.quantity,
    owner: values.owner !== good.owner,
    netWeight: errors.netWeight !== undefined || netWeight !== good.netWeight,
    description: values.description !== good.description,
    remarks: values.remarks !== good.remarks,
    storedSince: storedSince !== good.storedSince,
  }
  const isChanged = Object.values(changed).some((flag) => flag === true)
  const hasErrors = Object.keys(errors).length > 0
  return {
    good,
    values,
    changed,
    errors,
    isChanged,
    hasErrors,
    update:
      isChanged && !hasErrors
        ? { id: good.id, expectedVersion: good.version, description: values.description, remarks: values.remarks, owner: values.owner, labelNumber, quantity, netWeight, storedSince }
        : null,
  }
}
