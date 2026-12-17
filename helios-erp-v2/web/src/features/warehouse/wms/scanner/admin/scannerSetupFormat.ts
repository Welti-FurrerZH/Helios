import { ApiError } from '../../../../../lib/api'

const dateTimeFormat = new Intl.DateTimeFormat('de-CH', { dateStyle: 'short', timeStyle: 'short' })

/** Zeitpunkt (ISO 8601) kurz in Schweizer Schreibweise; unlesbare Werte bleiben stehen. */
export const formatDateTime = (iso: string | null): string => {
  if (!iso) {
    return ''
  }
  const date = new Date(iso)
  return Number.isNaN(date.getTime()) ? iso : dateTimeFormat.format(date)
}

export const toApiError = (failure: unknown): ApiError =>
  failure instanceof ApiError ? failure : new ApiError(0, 'unknown', failure instanceof Error ? failure.message : String(failure), [])

/** Kürzel und Name eines Lagerkunden für Listen und Auswahl. */
export const clientLabel = (client: { abbreviation: string; name: string }): string =>
  client.abbreviation && client.name ? `${client.abbreviation} – ${client.name}` : client.abbreviation || client.name
