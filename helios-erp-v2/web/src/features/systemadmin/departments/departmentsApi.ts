import { api } from '../../../lib/api'

/** Sprachen, in denen ein Bereich Texte für Dokumente führt. */
export const departmentLanguages = ['de', 'fr', 'it', 'en'] as const
export type DepartmentLanguage = (typeof departmentLanguages)[number]

/** Die Texte eines Bereichs in einer Sprache (ohne Rückfall auf Deutsch). */
export interface DepartmentTexts {
  language: string
  /** Adresse im Dokumentenkopf. */
  documentHeader: string
  /** AGB bzw. langer Hinweis auf Dokumenten. */
  terms: string
  documentFooter: string
  /** Bereichsname, wie er auf Dokumenten steht. */
  printName: string
  city: string
  /** Bemerkungen, gedruckt auf Rechnungen. */
  remarks: string
}

export interface DepartmentBranch {
  id: string
  legacyId: number | null
  /** Nummer der Sparte; Teil der Rechnungs- und der Projektnummer. */
  number: number
  name: string
  notes: string
}

export interface DepartmentLocation {
  id: string
  legacyId: number | null
  number: number
  abbreviation: string
  name: string
  notes: string
}

/** Bereich mit seinen Sparten und Standorten. */
export interface Department {
  id: string
  legacyId: number | null
  /** Nummer des Bereichs; Teil der Auftrags- und der Rechnungsnummer. */
  number: number
  /** Abkürzung; Beginn der Offertnummer. */
  abbreviation: string
  name: string
  isSchedulingDepartment: boolean
  email: string
  /** Feld «Preisliste»: Id einer Preisliste der Maske «Artikelpreise» oder `null`. */
  priceListId: string | null
  /**
   * Preisliste als Nummer des Altsystems. Solange `priceListId` fehlt, zeigt die Maske damit,
   * welche Preisliste das Altsystem führte; `null`, sobald die Preisliste geändert wurde.
   */
  priceListLegacyId: number | null
  documentPath: string
  templatePath: string
  savePath: string
  firstPageTray: string
  otherPagesTray: string
  highValueQuotationText: string
  /** Immer alle vier Sprachen in der Reihenfolge de, fr, it, en. */
  texts: DepartmentTexts[]
  branches: DepartmentBranch[]
  locations: DepartmentLocation[]
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. Sie wechselt auch bei Änderungen an Sparten und Standorten. */
  version: number
}

/** Sparte beim Speichern: ohne `id` wird sie angelegt, mit `id` geändert. */
export interface DepartmentBranchInput {
  id: string | null
  number: number
  name: string
  notes: string
}

export interface DepartmentLocationInput {
  id: string | null
  number: number
  abbreviation: string
  name: string
  notes: string
}

/**
 * Der ganze Inhalt der Maske. Sparten und Standorte, die fehlen, werden gelöscht; Sprachen,
 * die fehlen, verlieren ihre Texte.
 */
export interface DepartmentInput {
  number: number
  abbreviation: string
  name: string
  isSchedulingDepartment: boolean
  email: string
  /** Feld «Preisliste»: Id einer Preisliste der Maske «Artikelpreise» oder `null`. */
  priceListId: string | null
  /** Nummer des Altsystems, unverändert zurückgegeben; die API leert sie, wenn sich `priceListId` ändert. */
  priceListLegacyId: number | null
  documentPath: string
  templatePath: string
  savePath: string
  firstPageTray: string
  otherPagesTray: string
  highValueQuotationText: string
  texts: DepartmentTexts[]
  branches: DepartmentBranchInput[]
  locations: DepartmentLocationInput[]
}

/** Eintrag der Auswahlliste für andere Masken. */
export interface DepartmentOption {
  id: string
  legacyId: number | null
  number: number
  abbreviation: string
  name: string
  isSchedulingDepartment: boolean
  isDeleted: boolean
  /** Preisliste des Bereichs (Maske «Artikelpreise») oder `null`; Rückfall der Preisfindung in Offerte und Auftrag. */
  priceListId: string | null
  /** Dieselbe Preisliste als Nummer des Altsystems; gilt, solange `priceListId` fehlt. */
  priceListLegacyId: number | null
  branches: { id: string; legacyId: number | null; number: number; name: string; isDeleted: boolean }[]
  locations: { id: string; legacyId: number | null; number: number; abbreviation: string; name: string; isDeleted: boolean }[]
}

/** Längen wie in der API (`Department`, `DepartmentBranch`, `DepartmentLocation`). */
export const departmentLimits = {
  name: 255,
  abbreviation: 50,
  email: 255,
  path: 150,
  tray: 255,
  highValueQuotationText: 20000,
  documentHeader: 4000,
  terms: 50000,
  documentFooter: 4000,
  printName: 500,
  city: 500,
  remarks: 20000,
  childName: 255,
  childAbbreviation: 50,
  childNotes: 4000,
} as const

const base = '/system/departments'

export const departmentsApi = {
  /** Alle Bereiche; verlangt das Leserecht der Maske «Bereich». */
  list: () => api<Department[]>(base),

  /** Ein Bereich; verlangt nur eine Anmeldung. */
  get: (id: string) => api<Department>(`${base}/${id}`),

  /** Auswahlliste für andere Masken; verlangt nur eine Anmeldung. */
  options: (params: { includeDeleted?: boolean; schedulingOnly?: boolean } = {}) =>
    api<DepartmentOption[]>(
      `${base}/options?includeDeleted=${params.includeDeleted === true}&schedulingOnly=${params.schedulingOnly === true}`,
    ),

  create: (input: DepartmentInput) => api<Department>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: DepartmentInput) =>
    api<Department>(`${base}/${id}`, { method: 'PUT', body: { version, data: input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
