import { api } from '../../../lib/api'

/** Sprachen, für die eine Vorlage gelten kann. Ohne Sprache gilt sie für alle. */
export const textDocumentLanguages = ['de', 'fr', 'it', 'en'] as const

export type TextDocumentLanguage = (typeof textDocumentLanguages)[number]

/** Dokument (Verweis auf eine Word-Vorlage), wie die Maske «Dokumente» es zeigt. */
export interface TextDocument {
  id: string
  sortOrder: number
  /** Sprache der Vorlage; `null`, wenn sie für alle Sprachen gilt. */
  language: TextDocumentLanguage | null
  description: string
  /** Unterordner unter dem Vorlagenpfad des Bereichs (Trennzeichen `\`); leer für den Vorlagenpfad selbst. */
  pathPart: string
  /** Dateiname der Vorlage ohne Verzeichnis. */
  fileName: string
  /** Verzeichnis, in dem die Vorlage bei der Erfassung lag; nur zur Auskunft. */
  sourceDirectory: string
  /** Papierschacht der ersten Seite; leer für die Vorgabe des Bereichs. */
  firstPageTray: string
  /** Papierschacht der Folgeseiten; leer für die Vorgabe des Bereichs. */
  otherPagesTray: string
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

/** Gruppe mit ihren Dokumenten, sortiert nach Sortierung und Beschreibung. */
export interface TextDocumentGroup {
  id: string
  /** Bereich der Gruppe; `null`, wenn sie für alle Bereiche gilt. */
  departmentId: string | null
  sortOrder: number
  name: string
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
  documents: TextDocument[]
}

export interface TextDocumentGroupInput {
  departmentId: string | null
  sortOrder: number
  name: string
}

export interface TextDocumentInput {
  sortOrder: number
  language: TextDocumentLanguage | null
  description: string
  pathPart: string
  fileName: string
  sourceDirectory: string
  firstPageTray: string
  otherPagesTray: string
}

/** Dokument für die Auswahl in anderen Masken. */
export interface TextDocumentOption {
  id: string
  sortOrder: number
  language: TextDocumentLanguage | null
  description: string
  pathPart: string
  fileName: string
  /** Teilpfad und Dateiname als ein Pfad relativ zum Vorlagenpfad des Bereichs (Trennzeichen `\`). */
  relativePath: string
  firstPageTray: string
  otherPagesTray: string
}

/** Gruppe mit ihren Dokumenten für die Auswahl in anderen Masken. */
export interface TextDocumentGroupOption {
  id: string
  departmentId: string | null
  sortOrder: number
  name: string
  documents: TextDocumentOption[]
}

/** Papierschächte, die für den Druck einer Vorlage hinterlegt sind. */
export interface TextDocumentTrays {
  /** Ein Dokument mit diesem Dateinamen ist erfasst. */
  found: boolean
  firstPageTray: string
  otherPagesTray: string
}

/** Längen und Grenzen wie in der API (`TextDocumentGroup`, `TextDocument`). */
export const textDocumentLimits = {
  groupName: 200,
  description: 200,
  pathPart: 255,
  fileName: 255,
  sourceDirectory: 255,
  tray: 255,
  sortOrderMax: 999999,
} as const

/** Schlüssel der Gruppenliste im Abfrage-Cache. */
export const textDocumentGroupsQueryKey = ['document', 'text-documents', 'groups'] as const

/** Beginn der Schlüssel der Auswahllisten im Abfrage-Cache; die Maske erklärt sie nach jeder Änderung für veraltet. */
export const textDocumentOptionsQueryPrefix = ['document', 'text-documents', 'options'] as const

/** Schlüssel der Auswahlliste im Abfrage-Cache. */
export const textDocumentOptionsQueryKey = (params: { departmentId?: string | null; language?: TextDocumentLanguage } = {}) =>
  [...textDocumentOptionsQueryPrefix, params.departmentId ?? null, params.language ?? null] as const

const base = '/document/text-documents'

export const textDocumentsApi = {
  /** Alle Gruppen mit ihren Dokumenten; verlangt das Leserecht der Maske «Dokumente». */
  list: () => api<TextDocumentGroup[]>(base),

  /**
   * Gruppen und Dokumente für die Auswahl in anderen Masken (Offerte, Auftrag, Projekt usw.).
   * Verlangt nur eine Anmeldung. Mit einem Bereich erscheinen dessen Gruppen und die Gruppen ohne
   * Bereich, mit einer Sprache deren Dokumente und die Dokumente ohne Sprache; ohne Angabe alle.
   */
  options: (params: { departmentId?: string | null; language?: TextDocumentLanguage } = {}) => {
    const query = new URLSearchParams()
    if (params.departmentId) {
      query.set('departmentId', params.departmentId)
    }
    if (params.language) {
      query.set('language', params.language)
    }
    const suffix = query.toString()
    return api<TextDocumentGroupOption[]>(`${base}/options${suffix === '' ? '' : `?${suffix}`}`)
  },

  /** Papierschächte einer Vorlage für den Druck, gesucht über den Dateinamen. Verlangt nur eine Anmeldung. */
  trays: (params: { departmentId?: string | null; fileName: string }) => {
    const query = new URLSearchParams({ fileName: params.fileName })
    if (params.departmentId) {
      query.set('departmentId', params.departmentId)
    }
    return api<TextDocumentTrays>(`${base}/trays?${query.toString()}`)
  },

  createGroup: (input: TextDocumentGroupInput) => api<TextDocumentGroup>(base, { method: 'POST', body: input }),

  updateGroup: (id: string, version: number, input: TextDocumentGroupInput) =>
    api<TextDocumentGroup>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  removeGroup: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  addDocument: (groupId: string, input: TextDocumentInput) =>
    api<TextDocumentGroup>(`${base}/${groupId}/documents`, { method: 'POST', body: input }),

  updateDocument: (groupId: string, documentId: string, version: number, input: TextDocumentInput) =>
    api<TextDocumentGroup>(`${base}/${groupId}/documents/${documentId}`, { method: 'PUT', body: { version, ...input } }),

  removeDocument: (groupId: string, documentId: string, version: number) =>
    api<TextDocumentGroup>(`${base}/${groupId}/documents/${documentId}?version=${version}`, { method: 'DELETE' }),
}
