import { api } from '../../../lib/api'

/** Angaben der Maske «Firma», die der Benutzer ändert. Texte sind nie `null`; leer bedeutet «nicht erfasst». */
export interface CompanyInput {
  name: string
  /** Ohne diese Markierung kann sich in der Firma niemand anmelden. Ändern darf sie nur ein Administrator. */
  isLoginAllowed: boolean
  /** Feld «Geschäft». */
  business: string
  /** Hauswährung: Id einer Währung der Finanz-Stammdaten oder `null`. */
  currencyId: string | null
  /** Standardpreisliste: Id einer Preisliste der Maske «Artikelpreise» oder `null`. */
  priceListId: string | null
  vatNumber: string
  /** Das Valutadatum einer Rechnung darf geändert werden. */
  isInvoiceValueDateEditable: boolean
  /** Buchungsabschluss als ISO-Datum (JJJJ-MM-TT) oder `null`. */
  periodClosingDate: string | null
  /** QR-IBAN; die API speichert sie ohne Leerzeichen und in Grossbuchstaben. */
  qrIban: string
  /** Postkonto als Zahl ohne Trennzeichen oder `null`. */
  postAccountNumber: number | null
  /** Postkonto, wie es gedruckt wird. */
  postAccountDisplay: string
  /** Belegart der Codierzeile (0 bis 99) oder `null`. */
  esrRecordType: number | null
  /** Ziffern vor der Kundennummer in der Zahlungsreferenz. */
  paymentReferencePrefix: string
  /** Die Zahlungsreferenz enthält keine Kundennummer. */
  omitCustomerInPaymentReference: boolean
  /** Reiner Text mit Zeilenumbrüchen (`\n`). Nie als HTML ausgeben. */
  advertisementText: string
  redPaperPrinter: string
  bluePaperPrinter: string
  invoicePrinter: string
  documentPath: string
  templatePath: string
  savePath: string
  contactPerson: string
  street: string
  houseNumber: string
  postalCode: string
  city: string
  state: string
  phone: string
  phone2: string
  mobile: string
  fax: string
  email: string
  website: string
}

/** Die Firma des angemeldeten Benutzers. */
export interface Company extends CompanyInput {
  id: string
  /** Versionsmarke: muss beim Ändern mitgegeben werden. */
  version: number
  /**
   * Preisliste als Nummer des Altsystems; nur zum Lesen. Solange `priceListId` fehlt, zeigt die
   * Maske damit, welche Preisliste das Altsystem führte. `null`, sobald die Preisliste geändert wurde.
   */
  priceListLegacyId: number | null
}

/**
 * Die Preislisten von Firma und Bereich, auf die die Preisfindung zurückfällt, wenn weder Beleg
 * noch Kunde eine nennen. Jede kommt als Id und als Nummer des Altsystems; die Nummer gilt, solange
 * die Id fehlt (`itemPriceApi.lookup` nimmt beide Formen an).
 */
export interface CompanyPricingDefaults {
  companyPriceListId: string | null
  companyPriceListLegacyId: number | null
  /** Der verlangte Bereich; `null`, wenn keiner verlangt wurde oder es ihn nicht (mehr) gibt. */
  departmentId: string | null
  departmentPriceListId: string | null
  departmentPriceListLegacyId: number | null
  /** Standardpreisliste: die des Bereichs, wenn er eine führt, sonst die der Firma. */
  fallbackPriceListId: string | null
  fallbackPriceListLegacyId: number | null
}

/** Schlüssel der eigenen Firma im Abfrage-Cache. */
export const companyQueryKey = ['systemadmin', 'company'] as const

/** Schlüssel der Standardpreislisten im Abfrage-Cache; beginnt mit `companyQueryKey`. */
export const companyPricingDefaultsQueryKey = (departmentId?: string) => [...companyQueryKey, 'pricing-defaults', departmentId ?? null] as const

// Die Firma ist der Mandant: Die Adresse trägt keine Id, gemeint ist stets die eigene Firma.
const base = '/system/company'

export const companyApi = {
  get: () => api<Company>(base),

  /**
   * Standardpreislisten der eigenen Firma und, mit `departmentId`, des Bereichs. Verlangt nur eine
   * Anmeldung, kein Recht auf die Masken «Firma» und «Bereich».
   */
  pricingDefaults: (departmentId?: string) =>
    api<CompanyPricingDefaults>(
      departmentId === undefined ? `${base}/pricing-defaults` : `${base}/pricing-defaults?departmentId=${encodeURIComponent(departmentId)}`,
    ),

  update: (version: number, input: CompanyInput) => api<Company>(base, { method: 'PUT', body: { version, ...input } }),
}
