import { api } from '../../../lib/api'

/** Sprachen, in denen ein Textblock Titel und Text führt. */
export const contractLanguages = ['de', 'fr', 'it', 'en'] as const
export type ContractLanguage = (typeof contractLanguages)[number]

/** Titel und Text eines Textblocks in einer Sprache (ohne Rückfall auf Deutsch). */
export interface ContractBlockText {
  language: string
  /** Titel als reiner Text. */
  title: string
  /**
   * Vertragstext als formatierter Text (geprüftes HTML-Bruchstück, `docs/druck/formatierte-texte.md`).
   * Ausgegeben wird er nur über `RichTextEditor` und `RichTextView`, nie direkt als HTML; als
   * reiner Text über `richTextToPlain`.
   */
  text: string
}

/** Textblock eines Vertrags. */
export interface ContractBlock {
  id: string
  legacyId: number | null
  sortOrder: number
  /** Immer alle vier Sprachen in der Reihenfolge de, fr, it, en. */
  texts: ContractBlockText[]
}

/** Vertrag (Gruppe) mit seinen Textblöcken. */
export interface Contract {
  id: string
  legacyId: number | null
  sortOrder: number
  name: string
  /** Bereich (Maske «Bereich») oder `null` für alle Bereiche. */
  departmentId: string | null
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. Sie wechselt auch bei Änderungen an Textblöcken. */
  version: number
  blocks: ContractBlock[]
}

/** Textblock beim Speichern: ohne `id` wird er angelegt, mit `id` geändert. */
export interface ContractBlockInput {
  id: string | null
  sortOrder: number
  texts: ContractBlockText[]
}

/** Der ganze Inhalt der Maske. Textblöcke, die fehlen, werden gelöscht; Sprachen, die fehlen, verlieren ihre Texte. */
export interface ContractInput {
  sortOrder: number
  name: string
  departmentId: string | null
  blocks: ContractBlockInput[]
}

/** Eintrag der Auswahlliste für andere Masken (z. B. «Vorlage»). */
export interface ContractOption {
  id: string
  legacyId: number | null
  sortOrder: number
  name: string
  departmentId: string | null
  blocks: {
    id: string
    legacyId: number | null
    sortOrder: number
    /** Titel auf Deutsch. */
    title: string
  }[]
}

/**
 * Grenzen wie in der API (`Contract`, `ContractBlock`). `text` gilt für die gespeicherte
 * Zeichenkette des formatierten Textes, also samt den Elementen der Formatierung.
 */
export const contractLimits = { name: 200, title: 255, text: 100000, sortOrder: 999999 } as const

const base = '/quotation/contracts'

export const contractApi = {
  /** Alle Verträge mit Textblöcken; verlangt das Leserecht der Maske «Vertrag». */
  list: () => api<Contract[]>(base),

  /**
   * Auswahlliste für andere Masken; verlangt nur eine Anmeldung. Mit `departmentId` die Verträge
   * dieses Bereichs und jene ohne Bereich, sonst alle. Je Textblock nur der Titel; den
   * Vertragstext liefert nur `list`.
   */
  options: (departmentId?: string) =>
    api<ContractOption[]>(departmentId === undefined ? `${base}/options` : `${base}/options?departmentId=${encodeURIComponent(departmentId)}`),

  create: (input: ContractInput) => api<Contract>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: ContractInput) =>
    api<Contract>(`${base}/${id}`, { method: 'PUT', body: { version, data: input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
