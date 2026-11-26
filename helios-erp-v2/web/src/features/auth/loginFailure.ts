import { ApiError } from '../../lib/api'

/** Gescheiterte Anmeldung, so wie sie dem Benutzer gezeigt wird. */
export interface LoginFailure {
  message: string
  details: string[]
}

export function describeLoginFailure(failure: unknown): LoginFailure {
  if (!(failure instanceof ApiError)) {
    return { message: 'Die Anmeldung ist fehlgeschlagen.', details: [] }
  }
  // Hat die API keinen eigenen Text mitgegeben, steht in der Meldung nur der HTTP-Status.
  const withoutServerText = failure.message === `Unerwarteter Fehler (HTTP ${failure.status}).`
  const message =
    failure.status === 429 && withoutServerText ? 'Zu viele Anmeldeversuche. Bitte später erneut versuchen.'
    : failure.status === 401 && withoutServerText ? 'Benutzer oder Passwort ist falsch, oder das Konto ist gesperrt.'
    : failure.message
  const details = failure.details.map((detail) => detail.message).filter((text) => text !== message)
  return { message, details }
}
