import { api, ApiError, type ApiErrorDetail } from '../../../lib/api'

// Maske «Agentur Bestellung» (Entwurf Disposition 2.5, 5.5, 8.5, Paket D5; Server:
// `DispositionAgencyOrdersController`, `api/v1/disposition/agency-orders`). Eine Bestellung gehört zu
// Agentur, Tag und Dispositionsbereich; gespeichert ist sie erst nach «Speichern» oder «E-Mail senden».

export const agencyOrderPermissions = {
  view: 'disposition.agencyorders.view',
  edit: 'disposition.agencyorders.edit',
} as const

/** Status einer Bestellung (Nummern des Originals). */
export const agencyOrderStatus = { ready: 1, failed: 9, sent: 54 } as const

/** Art einer Ressource in der Liste «Ressourcen». */
export const agencyResourceKinds = { employee: 3, vehicle: 4 } as const

/** Schlüssel einer Bestellung: Agentur, Tag («JJJJ-MM-TT») und Dispositionsbereich. */
export interface AgencyOrderKey {
  agencyId: string
  date: string
  departmentId: string
}

/** Zeile der Liste links. */
export interface AgencyOrderRow {
  /** Die gespeicherte Bestellung; `null`, solange keine gespeichert ist. */
  id: string | null
  agencyId: string
  agencyName: string
  /** Versandzeit der Agentur als «HH:mm»; nur Anzeige. */
  sendTime: string | null
  /** 1 bereit, 54 gesendet, 9 Fehler. */
  status: number
  /** Versandvermerk; ohne gespeicherten Vermerk «noch nicht gesendet». */
  sendNote: string
  /** Die Agentur hat einen Empfänger für Bestellungen. */
  canReceiveOrders: boolean
  version: number | null
  /** Anzahl der Agentur-Ressourcen auf disponierten Etappen des Tages. */
  resourceCount: number
}

/** Eine bestellte Ressource. */
export interface AgencyOrderResource {
  number: number
  name: string
  /** Beginn ab Depot als «HH:mm:ss»; `null` ohne Zeit. */
  timeFrom: string | null
  /** Dauer als «HH:mm»; leer ohne Zeiten. */
  duration: string
  dossierNumber: string
  /** «Nr.-A-Etappe». */
  orderLabel: string
  remarks: string
  /** 3 Agenturmitarbeiter, 4 Agenturfahrzeug. */
  resourceKind: number
  assignmentId: string
  orderId: string
  taskId: string
}

/** Ein Arbeitspapier: je Etappe der Bestellung eine Zeile. */
export interface AgencyOrderPaper {
  taskId: string
  orderId: string
  label: string
  /** «mitsenden»: Auftragsschein und Lieferschein der Etappe liegen der Mail bei. */
  isIncluded: boolean
}

/** Die rechte Seite zur gewählten Agentur. */
export interface AgencyOrderDetail {
  id: string | null
  agencyId: string
  agencyName: string
  date: string
  departmentId: string
  status: number
  sendNote: string
  canReceiveOrders: boolean
  version: number | null
  /** «Bemerkungen» (formatierter Text). */
  remarks: string
  resources: AgencyOrderResource[]
  papers: AgencyOrderPaper[]
}

/** Ergebnis von «E-Mail senden». Auch ein gescheiterter Versand kommt hier an (Status 9). */
export interface AgencyOrderSent {
  id: string
  status: number
  sendNote: string
  warnings: string[]
  isSent: boolean
}

/** Das Bestell-PDF mit den Hinweisen des Servers. */
export interface AgencyOrderPdf {
  blob: Blob
  fileName: string
  pageCount: number
  warnings: string[]
}

export const agencyOrderListQueryKey = (date: string, departmentId: string) => ['disposition', 'agency-orders', 'list', date, departmentId] as const

export const agencyOrderDetailQueryKey = (key: AgencyOrderKey) =>
  ['disposition', 'agency-orders', 'detail', key.date, key.departmentId, key.agencyId] as const

const base = '/disposition/agency-orders'

/** PDF erzeugen und Mail mit Anhängen senden dauern länger als ein gewöhnlicher Aufruf. */
const pdfTimeoutMs = 60_000
const sendTimeoutMs = 120_000

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value)

const textOf = (value: unknown): string | undefined => (typeof value === 'string' && value !== '' ? value : undefined)

function keyQuery(key: AgencyOrderKey): string {
  return `agencyId=${encodeURIComponent(key.agencyId)}&date=${encodeURIComponent(key.date)}&departmentId=${encodeURIComponent(key.departmentId)}`
}

function headerList(response: Response, name: string): string[] {
  const raw = response.headers.get(name)
  if (raw === null || raw === '') {
    return []
  }
  try {
    const parsed: unknown = JSON.parse(raw)
    return Array.isArray(parsed) ? parsed.filter((entry): entry is string => typeof entry === 'string') : []
  } catch {
    return []
  }
}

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
 * Aufruf mit eigener Wartezeit. Wirft bei jeder Fehlerantwort einen {@link ApiError}, auch wenn der
 * Server nicht erreichbar ist oder nicht rechtzeitig antwortet.
 */
async function request(path: string, init: { method: string; accept: string; body?: unknown; timeoutMs: number }): Promise<Response> {
  // «X-Helios-Request» wie bei allen Aufrufen der Oberfläche (Schutz gegen untergeschobene Anfragen).
  const headers: Record<string, string> = { Accept: init.accept, 'X-Helios-Request': '1' }
  if (init.body !== undefined) {
    headers['Content-Type'] = 'application/json'
  }
  let response: Response
  try {
    response = await fetch(`/api/v1${path}`, {
      method: init.method,
      headers,
      credentials: 'same-origin',
      body: init.body === undefined ? undefined : JSON.stringify(init.body),
      signal: typeof AbortSignal !== 'undefined' && typeof AbortSignal.timeout === 'function' ? AbortSignal.timeout(init.timeoutMs) : undefined,
    })
  } catch (failure) {
    const timedOut = isRecord(failure) && failure.name === 'TimeoutError'
    throw timedOut
      ? new ApiError(0, 'helios.technical.timeout', 'Der Server antwortet nicht.', [])
      : new ApiError(0, 'helios.technical.unreachable', 'Der Server ist nicht erreichbar.', [])
  }
  if (response.ok) {
    return response
  }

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

export const agencyOrderApi = {
  /** Liste links: Agenturen des Tages und Bereichs. */
  list: (date: string, departmentId: string) =>
    api<AgencyOrderRow[]>(`${base}?date=${encodeURIComponent(date)}&departmentId=${encodeURIComponent(departmentId)}`),

  /** Rechte Seite zur gewählten Agentur. */
  detail: (key: AgencyOrderKey) => api<AgencyOrderDetail>(`${base}/detail?${keyQuery(key)}`),

  /** «Speichern»: Bemerkungen und Kästchen; legt die Bestellung an, falls sie noch nicht besteht. */
  save: (key: AgencyOrderKey, version: number | null, remarks: string, includedTaskIds: string[]) =>
    api<{ id: string }>(base, { method: 'PUT', body: { ...key, version, remarks, includedTaskIds } }),

  /** «E-Mail senden». Ein gescheiterter Versand ist kein Fehler des Aufrufs: Die Antwort nennt Status 9. */
  send: async (key: AgencyOrderKey, version: number | null): Promise<AgencyOrderSent> => {
    const response = await request(`${base}/send`, { method: 'POST', accept: 'application/json', body: { ...key, version }, timeoutMs: sendTimeoutMs })
    try {
      return (await response.json()) as AgencyOrderSent
    } catch {
      throw new ApiError(response.status, 'helios.technical.invalid_response', 'Der Server hat eine unlesbare Antwort geliefert.', [])
    }
  },

  /** «PDF anzeigen»: das Bestell-PDF aus dem gespeicherten Stand, ohne Statuswechsel. */
  pdf: async (key: AgencyOrderKey): Promise<AgencyOrderPdf> => {
    const response = await request(`${base}/pdf?${keyQuery(key)}`, { method: 'GET', accept: 'application/pdf, application/problem+json', timeoutMs: pdfTimeoutMs })
    const blob = await response.blob()
    const pages = Number.parseInt(response.headers.get('X-Helios-Page-Count') ?? '', 10)
    return {
      blob: blob.type === 'application/pdf' ? blob : new Blob([blob], { type: 'application/pdf' }),
      fileName: fileNameOf(response, 'Agenturbestellung.pdf'),
      pageCount: Number.isFinite(pages) ? pages : 0,
      warnings: headerList(response, 'X-Helios-Warnings'),
    }
  },
}
