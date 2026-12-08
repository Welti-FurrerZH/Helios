import { ApiError } from '../../../lib/api'

// Vorausfakturierung der Miete (Reg. C-093, Entscheid 08.12.2026): Der Server rechnet Mietperioden bis
// zu einem Periodenende höchstens 12 Monate nach heute ohne Weiteres. Liegt es später, lehnt er den
// Aufruf mit dem festen Code ab; die Maske fragt nach und wiederholt den Aufruf bei «Ja» mit
// `confirmAdvanceBilling`. Die Bestätigung gilt auf dem Server je Aufruf. Die Grenze kennt nur der Server.

/** Code der Rückfrage (Server: `InvoiceErrors.AdvanceBeyondLimitCode`). */
export const advanceBeyondLimitCode = 'invoice.rent.advance_beyond_limit'

/** Wortlaut der Rückfrage (Serienfakturierung und Rechnung). */
export const advanceBillingQuestion = 'Das Periodenende liegt mehr als 12 Monate in der Zukunft. Trotzdem verrechnen?'

/** Der Server verlangt die Bestätigung der Vorausfakturierung. */
export function isAdvanceBeyondLimit(failure: unknown): boolean {
  return failure instanceof ApiError && (failure.code === advanceBeyondLimitCode || failure.details.some((detail) => detail.code === advanceBeyondLimitCode))
}

/** Stand der Bestätigung einer Maske; ohne Angabe gilt sie nur für den einen Aufruf. */
export interface AdvanceConfirmation {
  /** Der Benutzer hat für den geladenen Stand schon bestätigt. */
  isConfirmed: () => boolean
  /** Hält das «Ja» für den geladenen Stand fest. */
  confirm: () => void
}

/**
 * Führt den Aufruf aus. Lehnt der Server wegen des Periodenendes ab, fragt die Maske nach
 * ({@link advanceBillingQuestion}) und wiederholt den Aufruf bei «Ja» mit der Bestätigung; bei «Nein»
 * bleibt die Meldung des Servers. Hat der Benutzer inzwischen für denselben Stand bestätigt (etwa für
 * eine gleichzeitige Rechnung derselben Serie), wird ohne zweite Frage wiederholt.
 */
export async function withAdvanceConfirmation<T>(
  call: (confirmAdvanceBilling: boolean) => Promise<T>,
  confirmation?: AdvanceConfirmation,
  ask: (question: string) => boolean = (question) => window.confirm(question),
): Promise<T> {
  const confirmedBefore = confirmation?.isConfirmed() ?? false
  try {
    return await call(confirmedBefore)
  } catch (failure) {
    if (confirmedBefore || !isAdvanceBeyondLimit(failure)) {
      throw failure
    }
    if (confirmation?.isConfirmed() !== true && !ask(advanceBillingQuestion)) {
      throw failure
    }
    confirmation?.confirm()
    return call(true)
  }
}
