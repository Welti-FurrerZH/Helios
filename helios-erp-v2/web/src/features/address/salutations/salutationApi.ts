import { api } from '../../../lib/api'

/** Sprachen, in denen eine Anrede neben Deutsch geführt wird (für Dokumente in dieser Sprache). */
export const translationLanguages = ['fr', 'it', 'en'] as const

export type TranslationLanguage = (typeof translationLanguages)[number]

/** Texte einer Anrede in einer Sprache. */
export interface SalutationText {
  /** Sprachcode: «de», «fr», «it» oder «en». */
  language: string
  /** Anrede, z. B. «Herr». */
  name: string
  /** Briefanrede, z. B. «Sehr geehrter Herr». */
  letterForm: string
}

/** Anrede, wie die Maske «Anrede» sie zeigt. */
export interface Salutation {
  id: string
  /** Anrede auf Deutsch. */
  name: string
  /** Briefanrede auf Deutsch. */
  letterForm: string
  /** Unpersönliche Anrede (z. B. «Firma»): Briefanrede ohne Namen, keine Anrede im Adressblock. */
  isImpersonal: boolean
  /** Erfasste Übersetzungen; Sprachen ohne Text fehlen. */
  translations: SalutationText[]
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

export interface SalutationInput {
  name: string
  letterForm: string
  isImpersonal: boolean
  translations: SalutationText[]
}

/**
 * Anrede für Auswahllisten anderer Masken (Adresse, Kontakt, Benutzer). `texts` beginnt mit
 * Deutsch; es folgen die erfassten Übersetzungen.
 */
export interface SalutationOption {
  id: string
  legacyId: number | null
  isImpersonal: boolean
  /** Gelöscht: steht nicht mehr zur Auswahl, bestehende Verweise bleiben lesbar. */
  isDeleted: boolean
  texts: SalutationText[]
}

/** Schlüssel der Anredeliste im Abfrage-Cache. */
export const salutationsQueryKey = ['address', 'salutations'] as const

/** Schlüssel der Auswahlliste im Abfrage-Cache; nach Änderungen an Anreden wird sie verworfen. */
export const salutationOptionsQueryKey = ['address', 'salutation-options'] as const

const base = '/address/salutations'

export const salutationApi = {
  list: () => api<Salutation[]>(base),

  /** Auswahlliste für andere Masken; verlangt kein Recht auf die Maske «Anrede». */
  options: (includeDeleted = false) => api<SalutationOption[]>(`${base}/options${includeDeleted ? '?includeDeleted=true' : ''}`),

  create: (input: SalutationInput) => api<Salutation>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: SalutationInput) =>
    api<Salutation>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
