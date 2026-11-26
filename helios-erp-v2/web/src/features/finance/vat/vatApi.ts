import { api } from '../../../lib/api'

/** Datierter Satz eines MwSt.-Codes. Datumsangaben sind ISO-Daten (JJJJ-MM-TT), beide Tage inklusive. */
export interface VatRate {
  id: string
  label: string
  /** U-St.-Schlüssel des Satzes (für den Druck); darf leer sein. */
  vatKey: string
  /** Steuersatz in Prozent, z. B. 8.1. */
  percentage: number
  validFrom: string
  validTo: string
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

export interface VatCode {
  id: string
  name: string
  /** U-St.-Schlüssel des Codes für die Buchhaltung. */
  vatKey: string
  /** Heute gültiger Satz in Prozent; `null`, wenn heute kein Satz gilt. */
  currentPercentage: number | null
  version: number
  rates: VatRate[]
}

export interface VatCodeInput {
  name: string
  vatKey: string
}

export interface VatRateInput {
  label: string
  vatKey: string
  percentage: number
  validFrom: string
  validTo: string
}

/** Ein MwSt.-Code mit dem an einem Stichtag gültigen Satz – für die Auswahl in Belegen. */
export interface VatRateOnDate {
  vatCodeId: string
  name: string
  /** U-St.-Schlüssel des Codes. */
  vatKey: string
  date: string
  rateId: string | null
  /** `null`, wenn am Stichtag kein Satz gilt. */
  percentage: number | null
  /** U-St.-Schlüssel des gültigen Satzes; leer, wenn keiner erfasst ist. */
  rateVatKey: string
  validFrom: string | null
  validTo: string | null
  hasRate: boolean
}

const base = '/finance/vat'

export const vatApi = {
  list: () => api<VatCode[]>(base),

  /** Alle Codes mit dem am Stichtag (ISO-Datum; ohne Angabe heute) gültigen Satz. Braucht nur eine Anmeldung. */
  listValid: (date?: string, onlyWithRate = false) => {
    const query = new URLSearchParams()
    if (date !== undefined) {
      query.set('date', date)
    }
    if (onlyWithRate) {
      query.set('onlyWithRate', 'true')
    }
    const text = query.toString()
    return api<VatRateOnDate[]>(text === '' ? `${base}/valid` : `${base}/valid?${text}`)
  },

  create: (input: VatCodeInput) => api<VatCode>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: VatCodeInput) =>
    api<VatCode>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  addRate: (codeId: string, input: VatRateInput) => api<VatCode>(`${base}/${codeId}/rates`, { method: 'POST', body: input }),

  updateRate: (codeId: string, rateId: string, version: number, input: VatRateInput) =>
    api<VatCode>(`${base}/${codeId}/rates/${rateId}`, { method: 'PUT', body: { version, ...input } }),

  removeRate: (codeId: string, rateId: string, version: number) =>
    api<VatCode>(`${base}/${codeId}/rates/${rateId}?version=${version}`, { method: 'DELETE' }),
}
