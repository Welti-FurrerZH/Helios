import { api } from '../../../lib/api'
import { fetchPdf } from '../printlayouts/printLayoutApi'

/** Sprachen, in denen eine Druckvorlage ihre Texte führt. */
export const templateLanguages = ['de', 'fr', 'it', 'en'] as const
export type TemplateLanguage = (typeof templateLanguages)[number]

/** Verwendung: das Dokument, für das die Vorlage zur Auswahl steht; `general` = alle Dokumente. */
export const templateUsages = ['general', 'quotation', 'order', 'invoice'] as const
export type TemplateUsage = (typeof templateUsages)[number]

/**
 * Ein Text der Vorlage in den vier Sprachen: formatierter Text (docs/druck/formatierte-texte.md).
 * Anzeigen nur über `RichTextEditor`, `RichTextView` oder als reiner Text (`richTextToPlain`); nie
 * unmittelbar als HTML ausgeben.
 */
export type TemplateTexts = Record<TemplateLanguage, string>

/** Die vier Texte einer Vorlage. */
export const templateTextKinds = ['body', 'advertisement', 'footer', 'closing'] as const
export type TemplateTextKind = (typeof templateTextKinds)[number]

/** Druckvorlage, wie die Maske «Druckvorlage» sie zeigt. */
export interface Template {
  id: string
  /** Bereich (Maske «Bereich») oder `null` für alle Bereiche. */
  departmentId: string | null
  name: string
  usage: TemplateUsage
  /** Dateiname der Berichtsdatei ohne Pfad; darf leer sein. */
  fileName: string
  /** Vertrag (Maske «Vertrag») und sein Textblock. */
  contractId: string | null
  contractBlockId: string | null
  /** Mailtext (Maske «Mailtext») und sein Textblock. */
  mailTextId: string | null
  mailTextBlockId: string | null
  /**
   * Dokument (Maske «Dokumente»). Kann auf ein inzwischen gelöschtes Dokument zeigen: Es fehlt dann
   * in der Auswahlliste der Dokumente. Ein neu gewähltes Dokument muss vorhanden sein.
   */
  textDocumentId: string | null
  /** Alte Nummer des Dokuments aus der Datenübernahme; bleibt neben `textDocumentId` erhalten. */
  legacyTextDocumentId: number | null
  body: TemplateTexts
  advertisement: TemplateTexts
  footer: TemplateTexts
  closing: TemplateTexts
  legacyId: number | null
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
  /**
   * Drucklayout (Maske «Drucklayout») oder `null` für die Vorgabe des Bereichs bzw. der Firma. Kann
   * auf ein inzwischen gelöschtes Layout zeigen; der Druck nimmt dann die Vorgabe.
   */
  printLayoutId: string | null
}

/** Der ganze Inhalt der Maske; eine Sprache, die fehlt, verliert ihren Text. */
export interface TemplateInput {
  departmentId: string | null
  name: string
  usage: TemplateUsage
  fileName: string
  contractId: string | null
  contractBlockId: string | null
  mailTextId: string | null
  mailTextBlockId: string | null
  textDocumentId: string | null
  body: TemplateTexts
  advertisement: TemplateTexts
  footer: TemplateTexts
  closing: TemplateTexts
  printLayoutId: string | null
}

/** Entwurf für die Vorschau: was das gedruckte Dokument bestimmt, die Bezeichnung darf noch fehlen. */
export type TemplatePreviewInput = Pick<TemplateInput, 'departmentId' | 'name' | 'usage' | 'body' | 'advertisement' | 'footer' | 'closing' | 'printLayoutId'>

/** Eintrag der Auswahlliste für andere Masken (Offerte, Auftrag, Rechnung), ohne die Texte. */
export interface TemplateOption {
  id: string
  departmentId: string | null
  name: string
  usage: TemplateUsage
  fileName: string
  contractId: string | null
  contractBlockId: string | null
  mailTextId: string | null
  mailTextBlockId: string | null
  textDocumentId: string | null
  legacyId: number | null
  /** Drucklayout der Vorlage oder `null` (Vorgabe). */
  printLayoutId?: string | null
}

/**
 * Inhalt einer Vorlage für den Druck, in einer Sprache (ersatzweise Deutsch). `body`,
 * `advertisement`, `footer` und `closing` sind formatierter Text (anzeigen nur über
 * `RichTextView`, nie unmittelbar als HTML); `bodyPlain` usw. sind dieselben Texte als reiner
 * Text mit Zeilenumbrüchen.
 */
export interface TemplateContent {
  id: string
  departmentId: string | null
  name: string
  usage: TemplateUsage
  fileName: string
  contractId: string | null
  contractBlockId: string | null
  mailTextId: string | null
  mailTextBlockId: string | null
  textDocumentId: string | null
  language: TemplateLanguage
  body: string
  advertisement: string
  footer: string
  closing: string
  bodyPlain: string
  advertisementPlain: string
  footerPlain: string
  closingPlain: string
}

/**
 * Längen wie in der API (`Template.NameMaxLength`, `Template.FileNameMaxLength`, `Template.TextMaxLength`).
 * `text` gilt für den formatierten Text, wie er gespeichert wird, also samt seinen Elementen.
 */
export const templateLimits = { name: 200, fileName: 255, text: 100000 } as const

/** Zeichen, die ein Dateiname nicht enthalten darf (wie `Template.IsValidFileName`). */
export const forbiddenFileNameCharacters = /[\\/:*?"<>|]/

/** Schlüssel der Liste der Maske. */
export const templatesQueryKey = ['document', 'templates', 'list'] as const

/** Beginn aller Schlüssel der Auswahllisten; damit lassen sie sich nach einer Änderung gemeinsam verwerfen. */
export const templateOptionsQueryPrefix = ['document', 'templates', 'options'] as const

export const templateOptionsQueryKey = (params: { usage?: TemplateUsage; departmentId?: string | null } = {}) =>
  [...templateOptionsQueryPrefix, params.usage ?? null, params.departmentId ?? null] as const

const base = '/document/templates'

export const templateApi = {
  /** Alle Druckvorlagen; verlangt das Leserecht der Maske «Druckvorlage». */
  list: () => api<Template[]>(base),

  /**
   * Auswahlliste für andere Masken; verlangt nur eine Anmeldung. Mit `usage` die Vorlagen dieses
   * Dokuments und jene für alle Dokumente, mit `departmentId` die Vorlagen dieses Bereichs und
   * jene ohne Bereich.
   */
  options: (params: { usage?: TemplateUsage; departmentId?: string | null } = {}) => {
    const query = new URLSearchParams()
    if (params.usage !== undefined) {
      query.set('usage', params.usage)
    }
    if (params.departmentId !== undefined && params.departmentId !== null) {
      query.set('departmentId', params.departmentId)
    }
    const suffix = query.toString()
    return api<TemplateOption[]>(suffix === '' ? `${base}/options` : `${base}/options?${suffix}`)
  },

  /** Inhalt einer Vorlage für den Druck in einer Sprache; verlangt nur eine Anmeldung. */
  content: (id: string, language: TemplateLanguage = 'de') => api<TemplateContent>(`${base}/${id}/content?language=${language}`),

  create: (input: TemplateInput) => api<Template>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: TemplateInput) =>
    api<Template>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  /**
   * PDF-Vorschau des Entwurfs im Formular (nichts wird gespeichert): Briefkopf des wirksamen
   * Drucklayouts, Musteradresse, Haupttext mit Musterwerten, Mustertabelle, Grussformel, Werbetext,
   * Fusstext. Verlangt das Leserecht der Maske.
   */
  previewDraft: (input: TemplatePreviewInput, language: TemplateLanguage = 'de') =>
    fetchPdf(`${base}/preview?language=${language}`, { method: 'POST', body: input }),
}
