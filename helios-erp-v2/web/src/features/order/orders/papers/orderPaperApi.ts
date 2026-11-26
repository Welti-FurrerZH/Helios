import { ApiError, type ApiErrorDetail } from '../../../../lib/api'

// Auftragspapiere als PDF (Entwurf Auftrag 5.9, 8.3 Paket 7; `OrderPapersController`): Papiere je
// Etappe unter `…/tasks/{taskId}/papers/{kind}`, die Auftragsbestätigung unter `…/papers/confirmation`.
// `GET` ist die Vorschau ohne Wirkung; `POST` druckt und vermerkt den Druck (Status).

export type OrderPaperKind = 'order-slip' | 'picking-slip' | 'delivery-note' | 'confirmation'

/** Die Papiere in der Reihenfolge der Auswahl, mit der Wirkung des Vermerks «gedruckt». */
export const orderPapers: { kind: OrderPaperKind; title: string; perTask: boolean; marks: string | null }[] = [
  { kind: 'order-slip', title: 'Auftragsschein', perTask: true, marks: 'Eine disponierte Bestellung erhält den Status 26 «Auftragsschein gedruckt».' },
  { kind: 'picking-slip', title: 'Rüstschein (Materialschein)', perTask: true, marks: 'Die Positionen Verkauf und Miete erhalten den Status 20.' },
  { kind: 'delivery-note', title: 'Lieferschein (Materialschein)', perTask: true, marks: 'Die Positionen Verkauf und Miete und die Bestellung erhalten den Status 22.' },
  { kind: 'confirmation', title: 'Auftragsbestätigung', perTask: false, marks: null },
]

/** Ein erzeugtes Papier mit dem, was beim Zusammenstellen auffiel. */
export interface OrderPaperPdf {
  blob: Blob
  fileName: string
  pageCount: number
  /** Hinweise: was nicht angeschlossen war, was der Druck vermerkt hat, nicht ersetzte Platzhalter. */
  warnings: string[]
}

/** Ein PDF zu erzeugen dauert länger als ein gewöhnlicher Aufruf. */
const pdfTimeoutMs = 60_000

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value)

const textOf = (value: unknown): string | undefined => (typeof value === 'string' && value !== '' ? value : undefined)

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
 * Erzeugt ein Papier. `markPrinted` druckt mit Vermerk (`POST`), sonst Vorschau (`GET`). Wirft bei
 * jeder Fehlerantwort einen {@link ApiError}, auch wenn der Server nicht erreichbar ist.
 */
export async function fetchOrderPaper(orderId: string, taskId: string | null, kind: OrderPaperKind, markPrinted: boolean): Promise<OrderPaperPdf> {
  const order = `/api/v1/order/orders/${encodeURIComponent(orderId)}`
  const path = taskId === null ? `${order}/papers/${kind}` : `${order}/tasks/${encodeURIComponent(taskId)}/papers/${kind}`
  let response: Response
  try {
    response = await fetch(path, {
      method: markPrinted ? 'POST' : 'GET',
      // «X-Helios-Request» wie bei allen Aufrufen der Oberfläche (Schutz gegen untergeschobene Anfragen).
      headers: { Accept: 'application/pdf, application/problem+json', 'X-Helios-Request': '1' },
      credentials: 'same-origin',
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
    fileName: fileNameOf(response, 'Auftragspapier.pdf'),
    pageCount: Number.isFinite(pages) ? pages : 0,
    warnings: headerList(response, 'X-Helios-Warnings'),
  }
}
