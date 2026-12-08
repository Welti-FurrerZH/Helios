import { api, ApiError, type ApiErrorDetail } from '../../../lib/api'
import type {
  RentAccountPdf,
  RentAccountView,
  RentalCapabilities,
  RentBookingInput,
  RentJournalEntry,
  RentSearchParams,
  RentSearchResult,
  RentSelectionKey,
} from './rentAccountTypes'

// Aufrufe der Maske «Mietkonto» (Entwurf Mietkonto 8.5 «M2»; Server: `RentAccountsController`,
// `api/v1/warehouse/rent-accounts`). Rechte prüft der Server; die Maske blendet nur aus.

/** Rechte der Maske (Menüschlüssel `RentAccount`). */
export const rentAccountPermissions = {
  view: 'warehouse.rentaccounts.view',
  edit: 'warehouse.rentaccounts.edit',
  manage: 'warehouse.rentaccounts.manage',
} as const

/** Geschäftsregeln, die die Maske gesondert behandelt (ein Versionskonflikt kommt als HTTP 409). */
export const rentAccountRules = {
  nothingToPrint: 'warehouse.rent.nothing_to_print',
  selectionTooLarge: 'warehouse.rent.selection_too_large',
} as const

export const rentAccountsQueryKey = ['warehouse', 'rent-accounts'] as const

export const rentCapabilitiesQueryKey = [...rentAccountsQueryKey, 'capabilities'] as const

export const rentSearchQueryKey = (params: RentSearchParams) => [...rentAccountsQueryKey, 'search', params] as const

/** Geladene Konten; `loadId` zählt die Aufrufe von «Ok» im Suchdialog, «Aktualisieren» liest dieselbe Auswahl neu. */
export const rentLoadQueryKey = (loadId: number) => [...rentAccountsQueryKey, 'load', loadId] as const

export const rentJournalQueryKey = (lineId: string) => [...rentAccountsQueryKey, 'journal', lineId] as const

/** Hat der Auftrag offene Güter im Mietkonto (Sperre des Debitors, VM-5)? */
export const rentOpenGoodsQueryKey = (orderId: string) => [...rentAccountsQueryKey, 'open-goods', orderId] as const

const base = '/warehouse/rent-accounts'

function searchQuery(params: RentSearchParams): string {
  const query = new URLSearchParams()
  const set = (name: string, value: string | number | undefined) => {
    if (value !== undefined && value !== '') {
      query.set(name, String(value))
    }
  }
  set('departmentId', params.departmentId)
  set('branchId', params.branchId)
  set('customerId', params.customerId)
  set('dossierNumber', params.dossierNumber)
  set('orderNumber', params.orderNumber)
  set('itemId', params.itemId)
  set('balance', params.balance)
  set('page', params.page)
  set('pageSize', params.pageSize)
  return query.toString()
}

export const rentAccountApi = {
  capabilities: () => api<RentalCapabilities>(`${base}/capabilities`),

  search: (params: RentSearchParams) => api<RentSearchResult>(`${base}/search?${searchQuery(params)}`),

  load: (selection: readonly RentSelectionKey[]) => api<RentAccountView[]>(`${base}/load`, { method: 'POST', body: { selection } }),

  journal: (lineId: string) => api<RentJournalEntry[]>(`${base}/lines/${lineId}/journal`),

  book: (lineId: string, input: RentBookingInput) =>
    api<void>(`${base}/lines/${lineId}/bookings`, {
      method: 'POST',
      body: { version: input.version, moveType: input.moveType, quantity: input.quantity, valueDate: input.valueDate, text: input.text ?? null },
    }),

  close: (lineId: string, version: number) => api<void>(`${base}/lines/${lineId}/close`, { method: 'POST', body: { version } }),

  open: (lineId: string, version: number) => api<void>(`${base}/lines/${lineId}/open`, { method: 'POST', body: { version } }),

  sell: (lineId: string, version: number) => api<{ positionId: string }>(`${base}/lines/${lineId}/sale`, { method: 'POST', body: { version } }),

  /** «Festpreis je Periode» setzen; `null` entfernt ihn (Reg. C-091). */
  setFixedPrice: (lineId: string, version: number, fixedPricePerPeriod: number | null) =>
    api<void>(`${base}/lines/${lineId}/fixed-price`, { method: 'PUT', body: { version, fixedPricePerPeriod } }),

  /** `true`, solange der Auftrag offene Güter im Mietkonto hat (VM-5). */
  openGoods: (orderId: string) => api<boolean>(`${base}/orders/${orderId}/open-goods`),
}

// ---- Druck (PDF) ----------------------------------------------------------------------------------

/** Ein PDF zu erzeugen dauert länger als ein gewöhnlicher Aufruf. */
const pdfTimeoutMs = 60_000

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value)

const textOf = (value: unknown): string | undefined => (typeof value === 'string' && value !== '' ? value : undefined)

function fileNameOf(response: Response, fallback: string): string {
  const disposition = response.headers.get('Content-Disposition') ?? ''
  const encoded = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1]
  if (encoded !== undefined) {
    try {
      return decodeURIComponent(encoded.trim())
    } catch {
      // Unlesbar kodiert: weiter mit der einfachen Form.
    }
  }
  const plain = /filename="?([^";]+)"?/i.exec(disposition)?.[1]
  return plain?.trim() || fallback
}

function detailsOf(errors: unknown): ApiErrorDetail[] {
  if (!Array.isArray(errors)) {
    return []
  }
  return errors.flatMap((entry: unknown): ApiErrorDetail[] => {
    const message = isRecord(entry) ? textOf(entry.message) : undefined
    return isRecord(entry) && message !== undefined
      ? [{ code: textOf(entry.code) ?? 'helios.technical.unexpected', message, property: textOf(entry.property), rule: textOf(entry.rule) }]
      : []
  })
}

/**
 * Druckt die geladene Auswahl als PDF («Drucken», R-70 bis R-73). Wirft bei jeder Fehlerantwort einen
 * {@link ApiError}, auch wenn der Server nicht erreichbar ist.
 */
export async function fetchRentAccountPdf(selection: readonly RentSelectionKey[], showSerialNumbers: boolean): Promise<RentAccountPdf> {
  let response: Response
  try {
    response = await fetch(`/api/v1${base}/print`, {
      method: 'POST',
      // «X-Helios-Request» wie bei allen Aufrufen der Oberfläche (Schutz gegen untergeschobene Anfragen).
      headers: { Accept: 'application/pdf, application/problem+json', 'Content-Type': 'application/json', 'X-Helios-Request': '1' },
      credentials: 'same-origin',
      body: JSON.stringify({ selection, showSerialNumbers }),
      signal: typeof AbortSignal !== 'undefined' && typeof AbortSignal.timeout === 'function' ? AbortSignal.timeout(pdfTimeoutMs) : undefined,
    })
  } catch (failure) {
    const timedOut = isRecord(failure) && failure.name === 'TimeoutError'
    throw timedOut
      ? new ApiError(0, 'helios.technical.timeout', 'Der Server antwortet nicht.', [])
      : new ApiError(0, 'helios.technical.unreachable', 'Der Server ist nicht erreichbar.', [])
  }

  if (!response.ok) {
    let body: unknown
    try {
      body = await response.json()
    } catch {
      body = undefined
    }
    const problem = isRecord(body) ? body : {}
    const fallback = response.status === 401 ? 'Die Sitzung ist abgelaufen. Bitte neu anmelden.' : `Unerwarteter Fehler (HTTP ${response.status}).`
    throw new ApiError(
      response.status,
      textOf(problem.code) ?? 'helios.technical.unexpected',
      textOf(problem.detail) ?? textOf(problem.title) ?? fallback,
      detailsOf(problem.errors),
    )
  }

  const blob = await response.blob()
  const pages = Number.parseInt(response.headers.get('X-Helios-Page-Count') ?? '', 10)
  return {
    blob: blob.type === 'application/pdf' ? blob : new Blob([blob], { type: 'application/pdf' }),
    fileName: fileNameOf(response, 'Mietkonto.pdf'),
    pageCount: Number.isFinite(pages) ? pages : 0,
  }
}

// ---- Hilfen der Maske -----------------------------------------------------------------------------

const quantityFormat = new Intl.NumberFormat('de-CH', { maximumFractionDigits: 2 })

/** Menge wie im Druck: Tausender mit Hochkomma, höchstens zwei Nachkommastellen. */
export function formatRentQuantity(value: number): string {
  return quantityFormat.format(value)
}

const moneyFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Betrag in CHF wie im Druck: Tausender mit Hochkomma, zwei Nachkommastellen. */
export function formatRentMoney(value: number): string {
  return moneyFormat.format(value)
}

/** Zeitpunkt (ISO) als Datum «TT.MM.JJJJ» in Schweizer Zeit. */
export function formatRentDate(instant: string): string {
  const date = new Date(instant)
  return Number.isNaN(date.getTime()) ? '' : date.toLocaleDateString('de-CH', { timeZone: 'Europe/Zurich', day: '2-digit', month: '2-digit', year: 'numeric' })
}

/** Zeitpunkt (ISO) als Zeit «HH:MM» in Schweizer Zeit. */
export function formatRentTime(instant: string): string {
  const date = new Date(instant)
  return Number.isNaN(date.getTime()) ? '' : date.toLocaleTimeString('de-CH', { timeZone: 'Europe/Zurich', hour: '2-digit', minute: '2-digit' })
}

/** Regel einer Fehlerantwort, falls der Server eine nennt. */
export function ruleOf(failure: unknown): string | undefined {
  return failure instanceof ApiError ? failure.details.find((detail) => detail.rule !== undefined)?.rule : undefined
}
