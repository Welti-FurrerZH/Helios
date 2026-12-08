import { fetchPaperPdf, type PaperPdf } from '../../papers/pdfFetch'

// Auftragspapiere als PDF (Entwurf Auftrag 5.9, 8.3 Paket 7; `OrderPapersController`): Papiere je
// Etappe unter `…/tasks/{taskId}/papers/{kind}`, die Auftragsbestätigung unter `…/papers/confirmation`.
// `GET` ist die Vorschau ohne Wirkung; `POST` druckt und vermerkt den Druck (Status).
// Der Abruf selbst steht in `order/papers/pdfFetch.ts` (gemeinsam mit den Materialschein-Masken).

export type OrderPaperKind = 'order-slip' | 'picking-slip' | 'delivery-note' | 'confirmation'

/** Die Papiere in der Reihenfolge der Auswahl, mit der Wirkung des Vermerks «gedruckt». */
export const orderPapers: { kind: OrderPaperKind; title: string; perTask: boolean; marks: string | null }[] = [
  { kind: 'order-slip', title: 'Auftragsschein', perTask: true, marks: 'Eine disponierte Bestellung erhält den Status 26 «Auftragsschein gedruckt».' },
  { kind: 'picking-slip', title: 'Rüstschein (Materialschein)', perTask: true, marks: 'Die Materialpositionen (Verkauf und Miete ohne Lagermiete) erhalten den Status 20.' },
  { kind: 'delivery-note', title: 'Lieferschein (Materialschein)', perTask: true, marks: 'Die gedruckten Materialpositionen und die Bestellung erhalten den Status 22.' },
  { kind: 'confirmation', title: 'Auftragsbestätigung', perTask: false, marks: null },
]

/** Ein erzeugtes Papier mit dem, was beim Zusammenstellen auffiel. */
export type OrderPaperPdf = PaperPdf

/**
 * Erzeugt ein Papier. `markPrinted` druckt mit Vermerk (`POST`), sonst Vorschau (`GET`). Wirft bei
 * jeder Fehlerantwort einen `ApiError`, auch wenn der Server nicht erreichbar ist.
 */
export function fetchOrderPaper(orderId: string, taskId: string | null, kind: OrderPaperKind, markPrinted: boolean): Promise<OrderPaperPdf> {
  const order = `/order/orders/${encodeURIComponent(orderId)}`
  const path = taskId === null ? `${order}/papers/${kind}` : `${order}/tasks/${encodeURIComponent(taskId)}/papers/${kind}`
  return fetchPaperPdf(path, { method: markPrinted ? 'POST' : 'GET' }, 'Auftragspapier.pdf')
}
