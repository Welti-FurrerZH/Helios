import { api } from '../../../lib/api'

/** Sprachen, in denen der Name eines Landes geführt wird. */
export type CountryLanguage = 'de' | 'fr' | 'it' | 'en'

/** Name eines Landes in einer Sprache. */
export interface CountryName {
  /** Sprachcode: «de», «fr», «it» oder «en». */
  language: string
  name: string
}

/**
 * Land für Auswahllisten (Firma, Adresse, Lager, Mitarbeiter, Zoll). Länder haben keine eigene
 * Maske; sie kommen über die Datenübernahme und sind hier nur lesbar.
 */
export interface CountryOption {
  id: string
  legacyId: number | null
  /** ISO 3166-1 Alpha-2, z. B. «CH»; leer, wenn keiner erfasst ist. Nicht zwingend eindeutig. */
  isoAlpha2: string
  /** ISO 3166-1 Alpha-3, z. B. «CHE»; leer, wenn keiner erfasst ist. */
  isoAlpha3: string
  /** Länderkennzeichen für die Anschrift; leer, wenn keines erfasst ist. */
  addressCode: string
  /** Numerischer Code nach ISO 3166-1, z. B. 756. */
  isoNumeric: number | null
  /** Telefonvorwahl; leer, wenn keine erfasst ist. */
  phonePrefix: string
  /** Name in der verlangten Sprache; fehlt er dort, der deutsche Name. */
  name: string
  /** Gelöscht: steht nicht mehr zur Auswahl, bestehende Verweise bleiben lesbar. */
  isDeleted: boolean
  /** Deutsch zuerst, danach die erfassten Übersetzungen. */
  names: CountryName[]
}

/**
 * Schlüssel der Länderliste im Abfrage-Cache. Ohne Argumente der gemeinsame Anfang aller
 * Länderlisten (zum Verwerfen), mit Argumenten der Schlüssel genau einer Liste.
 */
export const countriesQueryKey = (language?: CountryLanguage, includeDeleted = false) =>
  language === undefined && !includeDeleted
    ? (['address', 'countries'] as const)
    : (['address', 'countries', language ?? 'de', includeDeleted] as const)

const base = '/address/countries'

function query(language?: CountryLanguage, includeDeleted = false): string {
  const parameters = new URLSearchParams()
  if (language) {
    parameters.set('language', language)
  }
  if (includeDeleted) {
    parameters.set('includeDeleted', 'true')
  }
  const text = parameters.toString()
  return text ? `?${text}` : ''
}

export const countryApi = {
  /**
   * Die Länder, sortiert nach dem Namen in der verlangten Sprache (ohne Angabe Deutsch).
   * Verlangt nur eine Anmeldung. `includeDeleted` liefert auch gelöschte Länder, damit eine
   * Maske ein bereits gewähltes, inzwischen gelöschtes Land weiterhin anzeigen kann.
   */
  list: (language?: CountryLanguage, includeDeleted = false) =>
    api<CountryOption[]>(`${base}${query(language, includeDeleted)}`),

  /** Ein Land anhand seiner Id, auch ein gelöschtes. */
  get: (id: string, language?: CountryLanguage) => api<CountryOption>(`${base}/${id}${query(language)}`),
}
