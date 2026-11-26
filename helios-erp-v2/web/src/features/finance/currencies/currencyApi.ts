import { api } from '../../../lib/api'

/** Kursperiode einer Währung. Datumsangaben sind ISO-Daten (JJJJ-MM-TT), beide Tage inklusive. */
export interface ExchangeRate {
  id: string
  label: string
  rate: number
  validFrom: string
  validTo: string
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

export interface Currency {
  id: string
  name: string
  isoCode: string
  symbol: string
  isBaseCurrency: boolean
  /** Eigener Kurs der Währung (Feld «Kurs» auf der Währung). */
  rate: number
  validFrom: string
  validTo: string
  /** Heute gültiger Kurs aus den Kursperioden; 0, wenn keine Periode gilt. */
  currentRate: number
  version: number
  rates: ExchangeRate[]
}

export interface CurrencyInput {
  name: string
  isoCode: string
  symbol: string
  isBaseCurrency: boolean
  rate: number
  validFrom: string
  validTo: string
}

export interface ExchangeRateInput {
  label: string
  rate: number
  validFrom: string
  validTo: string
}

/** Eintrag der Auswahlliste, wie andere Masken (Kunde) ihn lesen. */
export interface CurrencyOption {
  id: string
  /** Anzeige-Bezeichnung: ISO-Code und Bezeichnung, z. B. «CHF – Schweizer Franken». */
  label: string
  /** ISO-Code; darf leer sein. */
  isoCode: string
  /** Kennzeichnet die Hauswährung. */
  isBaseCurrency: boolean
}

/** Schlüssel der Währungsliste im Abfrage-Cache (derselbe wie in der Maske «Währung»). */
export const currenciesQueryKey = ['finance', 'currencies'] as const

/** Schlüssel der Auswahlliste im Abfrage-Cache; beginnt mit `currenciesQueryKey`. */
export const currencyOptionsQueryKey = [...currenciesQueryKey, 'options'] as const

/** Kurs einer Währung an einem Stichtag, wie andere Masken (Offerte, Auftrag, Rechnung) ihn lesen. */
export interface ExchangeRateOnDate {
  currencyId: string
  /** ISO-Code; darf leer sein. */
  isoCode: string
  /** Hauswährung: der Kurs ist immer 1. */
  isBaseCurrency: boolean
  /** Wert einer Einheit der Währung in Hauswährung, ungerundet (vier Nachkommastellen). */
  rate: number
  /** Erster Tag der Kursperiode, aus der der Kurs stammt (JJJJ-MM-TT); sonst `null`. */
  validFrom: string | null
  /** Letzter Tag der Kursperiode, aus der der Kurs stammt (JJJJ-MM-TT); sonst `null`. */
  validTo: string | null
  /**
   * `false`, wenn am Stichtag keine Kursperiode gilt: `rate` ist dann der Kurs, den die Währung
   * selbst führt, als Rückfall.
   */
  found: boolean
}

/** Schlüssel des Kurses am Stichtag im Abfrage-Cache; beginnt mit `currenciesQueryKey`. */
export const exchangeRateQueryKey = (currencyId: string, date: string) => [...currenciesQueryKey, 'rate', currencyId, date] as const

const base = '/finance/currencies'

export const currencyApi = {
  list: () => api<Currency[]>(base),

  /**
   * Währungen für die Auswahlliste einer anderen Maske, sortiert nach Bezeichnung. Verlangt nur
   * eine Anmeldung, kein Recht auf die Maske «Währung».
   */
  options: () => api<CurrencyOption[]>(`${base}/options`),

  /**
   * Kurs der Währung am Stichtag (ISO-Datum JJJJ-MM-TT): Hauswährung 1, sonst die Kursperiode,
   * die den Stichtag einschliesst. Verlangt nur eine Anmeldung, kein Recht auf die Maske «Währung».
   */
  rate: (id: string, date: string) => api<ExchangeRateOnDate>(`${base}/${id}/rate?date=${encodeURIComponent(date)}`),

  create: (input: CurrencyInput) => api<Currency>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: CurrencyInput) =>
    api<Currency>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  addRate: (currencyId: string, input: ExchangeRateInput) =>
    api<Currency>(`${base}/${currencyId}/rates`, { method: 'POST', body: input }),

  updateRate: (currencyId: string, rateId: string, version: number, input: ExchangeRateInput) =>
    api<Currency>(`${base}/${currencyId}/rates/${rateId}`, { method: 'PUT', body: { version, ...input } }),

  removeRate: (currencyId: string, rateId: string, version: number) =>
    api<Currency>(`${base}/${currencyId}/rates/${rateId}?version=${version}`, { method: 'DELETE' }),
}
