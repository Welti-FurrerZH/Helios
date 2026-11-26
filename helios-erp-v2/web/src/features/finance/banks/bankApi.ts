import { api } from '../../../lib/api'

/** Bankverbindung der Firma, wie sie die API liefert. */
export interface Bank {
  id: string
  name: string
  accountHolder: string
  street: string
  addressLine2: string
  postalCode: string
  city: string
  canton: string
  phone: string
  /** Währung des Kontos; `null`: das Konto gilt für jede Währung. */
  currencyId: string | null
  /** ISO-Code der Währung; leer ohne Währung oder wenn sie inzwischen gelöscht wurde. */
  currencyIsoCode: string
  currencyName: string
  accountNumber: string
  /** IBAN ohne Leerzeichen (Speicherform). */
  iban: string
  /** IBAN in Vierergruppen für die Anzeige. */
  ibanFormatted: string
  bic: string
  clearingNumber: number | null
  qrIban: string
  qrIbanFormatted: string
  /** Kundenkennung am Anfang der Zahlungsreferenz (Original: «Creditor Referenz ID»). */
  referenceCustomerId: string
  /** `true`: QR-Referenz; `false`: Creditor Reference (SCOR). */
  useQrReference: boolean
  postalAccountNumber: string
  esrCustomerId: number | null
  esrRecordType: number | null
  referenceGroupSize: number | null
  /** «Vorgabe für Rechnungen»: Die Rechnung schlägt diese Bank vor (je Währung höchstens eine). */
  isInvoiceDefault: boolean
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

/** Angaben beim Anlegen und Ändern. IBAN und QR-IBAN dürfen Leerzeichen enthalten. */
export interface BankInput {
  name: string
  accountHolder: string
  street: string
  addressLine2: string
  postalCode: string
  city: string
  canton: string
  phone: string
  currencyId: string | null
  accountNumber: string
  iban: string
  bic: string
  clearingNumber: number | null
  qrIban: string
  referenceCustomerId: string
  useQrReference: boolean
  postalAccountNumber: string
  esrCustomerId: number | null
  esrRecordType: number | null
  referenceGroupSize: number | null
  /** «Vorgabe für Rechnungen»; beim Speichern verlieren andere Banken derselben Währung das Kennzeichen. */
  isInvoiceDefault: boolean
}

/** Eintrag der Auswahlliste, wie andere Masken (Kunde) ihn lesen. Enthält keine Kontoangaben. */
export interface BankOption {
  id: string
  /** Anzeige-Bezeichnung: Name und Kurzangabe, z. B. «Zürcher Kantonalbank · Zürich · CHF». */
  label: string
  name: string
  /** Kurzangabe: Ort und ISO-Code der Währung des Kontos; leer, wenn beides fehlt. */
  hint: string
}

/** Schlüssel der Bankenliste im Abfrage-Cache (derselbe wie in der Maske «Bank»). */
export const banksQueryKey = ['finance', 'banks'] as const

/** Schlüssel der Auswahlliste im Abfrage-Cache; beginnt mit `banksQueryKey`. */
export const bankOptionsQueryKey = [...banksQueryKey, 'options'] as const

const base = '/finance/banks'

export const bankApi = {
  list: () => api<Bank[]>(base),

  /**
   * Banken für die Auswahlliste einer anderen Maske, sortiert nach Name und Ort. Verlangt nur
   * eine Anmeldung, kein Recht auf die Maske «Bank».
   */
  options: () => api<BankOption[]>(`${base}/options`),

  create: (input: BankInput) => api<Bank>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: BankInput) =>
    api<Bank>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
