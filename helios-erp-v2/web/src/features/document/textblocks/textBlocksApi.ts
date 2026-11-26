import { api } from '../../../lib/api'

/** Sprachen, in denen Name, Titel und Text geführt werden. Deutsch ist die Hauptsprache und Pflicht. */
export const textBlockLanguages = ['de', 'fr', 'it', 'en'] as const

export type TextBlockLanguage = (typeof textBlockLanguages)[number]

/** Ein Text in den vier Sprachen; eine Sprache ohne eigenen Text ist leer. */
export type TextBlockTexts = Record<TextBlockLanguage, string>

/** Textblock, wie die Maske «Textblock» ihn zeigt. */
export interface TextBlock {
  id: string
  sortOrder: number
  /** Reiner Text. */
  title: TextBlockTexts
  /**
   * Formatierter Text (docs/druck/formatierte-texte.md). Anzeigen nur über `RichTextEditor`,
   * `RichTextView` oder als reiner Text (`richTextToPlain`); nie unmittelbar als HTML ausgeben.
   */
  text: TextBlockTexts
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

/** Gruppe mit ihren Textblöcken, sortiert nach Sortierung und Titel. */
export interface TextBlockGroup {
  id: string
  /** Bereich der Gruppe; `null`, wenn sie für alle Bereiche gilt. */
  departmentId: string | null
  sortOrder: number
  name: TextBlockTexts
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
  blocks: TextBlock[]
}

export interface TextBlockGroupInput {
  departmentId: string | null
  sortOrder: number
  name: TextBlockTexts
}

export interface TextBlockInput {
  sortOrder: number
  title: TextBlockTexts
  /** Formatierter Text; der Server prüft ihn beim Speichern noch einmal. */
  text: TextBlockTexts
}

/** Textblock für die Auswahl in anderen Masken, in einer Sprache. */
export interface TextBlockOption {
  id: string
  sortOrder: number
  title: string
  /**
   * Formatierter Text für Zielfelder, die selbst formatierten Text führen. Anzeigen nur über
   * `RichTextView`; nie unmittelbar als HTML ausgeben.
   */
  text: string
  /** Derselbe Text als reiner Text mit Zeilenumbrüchen, für Zielfelder mit reinem Text. */
  textPlain: string
}

/** Gruppe mit ihren Textblöcken für die Auswahl in anderen Masken, in einer Sprache. */
export interface TextBlockGroupOption {
  id: string
  departmentId: string | null
  sortOrder: number
  name: string
  blocks: TextBlockOption[]
}

/**
 * Längen und Grenzen wie in der API (`TextBlockGroup`, `TextBlock`). `text` gilt für den
 * formatierten Text, wie er gespeichert wird, also samt seinen Elementen.
 */
export const textBlockLimits = {
  groupName: 200,
  title: 200,
  text: 20000,
  sortOrderMax: 999999,
} as const

/** Schlüssel der Gruppenliste im Abfrage-Cache. */
export const textBlockGroupsQueryKey = ['document', 'text-blocks', 'groups'] as const

/** Beginn der Schlüssel der Auswahllisten im Abfrage-Cache; die Maske erklärt sie nach jeder Änderung für veraltet. */
export const textBlockOptionsQueryPrefix = ['document', 'text-blocks', 'options'] as const

/** Schlüssel der Auswahlliste im Abfrage-Cache. */
export const textBlockOptionsQueryKey = (params: { departmentId?: string | null; language?: TextBlockLanguage } = {}) =>
  [...textBlockOptionsQueryPrefix, params.departmentId ?? null, params.language ?? 'de'] as const

const base = '/document/text-blocks'

export const textBlocksApi = {
  /** Alle Gruppen mit ihren Textblöcken; verlangt das Leserecht der Maske «Textblock». */
  list: () => api<TextBlockGroup[]>(base),

  /**
   * Gruppen und Textblöcke für die Auswahl in anderen Masken (Offerte, Auftrag usw.), in einer
   * Sprache. Verlangt nur eine Anmeldung. Mit einem Bereich erscheinen dessen Gruppen und die
   * Gruppen ohne Bereich, ohne Bereich alle. Ist ein Text in der Sprache nicht erfasst, kommt der deutsche.
   * Je Textblock kommt der Text formatiert (`text`) und als reiner Text (`textPlain`).
   */
  options: (params: { departmentId?: string | null; language?: TextBlockLanguage } = {}) => {
    const query = new URLSearchParams()
    if (params.departmentId) {
      query.set('departmentId', params.departmentId)
    }
    if (params.language) {
      query.set('language', params.language)
    }
    const suffix = query.toString()
    return api<TextBlockGroupOption[]>(`${base}/options${suffix === '' ? '' : `?${suffix}`}`)
  },

  createGroup: (input: TextBlockGroupInput) => api<TextBlockGroup>(base, { method: 'POST', body: input }),

  updateGroup: (id: string, version: number, input: TextBlockGroupInput) =>
    api<TextBlockGroup>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  removeGroup: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  addBlock: (groupId: string, input: TextBlockInput) => api<TextBlockGroup>(`${base}/${groupId}/blocks`, { method: 'POST', body: input }),

  updateBlock: (groupId: string, blockId: string, version: number, input: TextBlockInput) =>
    api<TextBlockGroup>(`${base}/${groupId}/blocks/${blockId}`, { method: 'PUT', body: { version, ...input } }),

  removeBlock: (groupId: string, blockId: string, version: number) =>
    api<TextBlockGroup>(`${base}/${groupId}/blocks/${blockId}?version=${version}`, { method: 'DELETE' }),
}
