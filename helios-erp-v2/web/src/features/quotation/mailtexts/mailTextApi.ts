import { api } from '../../../lib/api'

/** Sprachen, in denen ein Textblock Titel und Text führt. */
export const mailTextLanguages = ['de', 'fr', 'it', 'en'] as const
export type MailTextLanguage = (typeof mailTextLanguages)[number]

/** Verwendung eines Mailtextes: allgemein (über eine Druckvorlage gewählt) oder Nachfass-Mail zur Offerte. */
export type MailTextUsage = 'general' | 'quotationFollowUp'

/** Titel und Text eines Textblocks in einer Sprache, beide mit Platzhaltern `[[Name]]`. */
export interface MailTextContent {
  language: MailTextLanguage
  /** Titel als reiner Text, einzeilig; bei der Nachfass-Mail der Anfang des Betreffs. */
  title: string
  /**
   * Text der Mail als formatierter Text (geprüftes HTML-Bruchstück, `docs/druck/formatierte-texte.md`).
   * Ausgegeben wird er nur über `RichTextEditor` und `RichTextView`, nie direkt als HTML; als
   * reiner Text über `richTextToPlain`.
   */
  body: string
}

export interface MailTextBlock {
  id: string
  sortOrder: number
  /** Die Texte aller vier Sprachen in fester Reihenfolge (de, fr, it, en), auch leere. */
  texts: MailTextContent[]
  legacyId: number | null
}

/** Mailtext (Gruppe) mit seinen Textblöcken. */
export interface MailText {
  id: string
  /** Bereich, für den der Mailtext gilt; `null` = kein Bereich. */
  departmentId: string | null
  sortOrder: number
  name: string
  usage: MailTextUsage
  /** Nachfass-Mail: Anzahl Tage nach dem Offertdatum. */
  daysBack: number
  /** Nachfass-Mail: neuer Rabatt in Prozent. */
  discountPercent: number
  blocks: MailTextBlock[]
  legacyId: number | null
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

export interface MailTextBlockInput {
  /** Bestehender Textblock; `null` für einen neuen. Ein nicht genannter Textblock wird gelöscht. */
  id: string | null
  sortOrder: number
  texts: MailTextContent[]
}

export interface MailTextInput {
  departmentId: string | null
  sortOrder: number
  name: string
  usage: MailTextUsage
  daysBack: number
  discountPercent: number
  blocks: MailTextBlockInput[]
}

/** Ein Platzhalter, den der Mailversand ersetzt. */
export interface MailTextPlaceholder {
  name: string
  /** Schreibweise im Text, z. B. `[[BriefAnrede]]`. */
  token: string
  description: string
  inQuotationMail: boolean
  inFollowUpMail: boolean
}

/** Eintrag der Auswahlliste für andere Masken: ein Textblock mit den Texten in der gewünschten Sprache. */
export interface MailTextOption {
  mailTextId: string
  blockId: string
  departmentId: string | null
  name: string
  usage: MailTextUsage
  daysBack: number
  discountPercent: number
  sortOrder: number
  blockSortOrder: number
  language: MailTextLanguage
  title: string
  /**
   * Formatierter Text mit nicht ersetzten Platzhaltern. Nie direkt als HTML ausgeben, nur über
   * `RichTextView`; für reinen Text gibt es `bodyPlain`.
   */
  body: string
  /** Titel und Text liegen in der gewünschten Sprache vor (kein Rückfall auf Deutsch). */
  isTranslated: boolean
  mailTextLegacyId: number | null
  blockLegacyId: number | null
  /** Derselbe Text wie `body` als reiner Text, ohne Formatierung (z. B. für eine Vorschau oder eine Suche). */
  bodyPlain: string
}

/**
 * Längen und Wertebereiche wie in der API (`MailText`, `MailTextBlock`). `body` gilt für die
 * gespeicherte Zeichenkette des formatierten Textes, also samt den Elementen der Formatierung.
 */
export const mailTextLimits = { name: 200, title: 200, body: 20000, daysBackMax: 3650, discountMax: 100 } as const

/** Schreibweise eines Platzhalters im Text; Gross- und Kleinschreibung zählen. */
export const placeholderPattern = /\[\[([A-Za-z0-9_]+)\]\]/g

const base = '/quotation/mail-texts'

export const mailTextApi = {
  /** Alle Mailtexte; verlangt das Leserecht der Maske «Mailtext». */
  list: () => api<MailText[]>(base),

  /** Auswahlliste für andere Masken; verlangt nur eine Anmeldung. */
  options: (params: { departmentId?: string; language?: MailTextLanguage } = {}) => {
    const query = new URLSearchParams()
    if (params.departmentId !== undefined) {
      query.set('departmentId', params.departmentId)
    }
    if (params.language !== undefined) {
      query.set('language', params.language)
    }
    const suffix = query.toString()
    return api<MailTextOption[]>(suffix === '' ? `${base}/options` : `${base}/options?${suffix}`)
  },

  /** Die Platzhalter, die der Mailversand ersetzt; verlangt nur eine Anmeldung. */
  placeholders: () => api<MailTextPlaceholder[]>(`${base}/placeholders`),

  create: (input: MailTextInput) => api<MailText>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: MailTextInput) =>
    api<MailText>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
