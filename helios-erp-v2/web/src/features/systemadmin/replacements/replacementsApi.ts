import { api } from '../../../lib/api'

/** Benutzer in der Liste der Maske «Benutzer Stellvertreter / Gruppenleiter». */
export interface ReplacementUser {
  id: string
  /** Anmeldename. */
  userName: string
  /** Vor- und Nachname, ersatzweise der Anmeldename. */
  displayName: string
  /** Der Benutzer ist gesperrt (Maske «Benutzer»). */
  isLocked: boolean
  /** Der Benutzer ist gelöscht; er steht nur noch in der Liste, weil er jemanden vertritt. */
  isDeleted: boolean
  /** Der Benutzer ist dieser Firma zugeordnet (Maske «Firmenbenutzer»). */
  isMember: boolean
  /** Anzahl der Benutzer, die er vertritt. */
  representedCount: number
  /** Lässt sich als vertretener Benutzer hinzufügen: zugeordnet, nicht gelöscht, nicht gesperrt. */
  canBeAdded: boolean
  /**
   * Früherer Benutzer: nicht gelöscht, aber der Firma nicht (mehr) zugeordnet. Er steht nur
   * noch in der Liste, weil er jemanden vertritt.
   */
  isFormerUser: boolean
}

/** Eine Stellvertretung: `userId` vertritt `representedUserId` und sieht dessen Vorgänge. */
export interface Replacement {
  id: string
  userId: string
  representedUserId: string
  /** Anmeldename des vertretenen Benutzers. */
  userName: string
  /** Vor- und Nachname des vertretenen Benutzers, ersatzweise der Anmeldename. */
  displayName: string
  isLocked: boolean
  isDeleted: boolean
  isMember: boolean
  /** Der vertretene Benutzer ist ein früherer Benutzer: nicht gelöscht, aber der Firma nicht (mehr) zugeordnet. */
  isFormerUser: boolean
}

/** Ein Benutzer mit allen Benutzern, die er vertritt. */
export interface UserReplacements {
  user: ReplacementUser
  replacements: Replacement[]
}

const base = '/system/replacements'

export const replacementsApi = {
  listUsers: () => api<ReplacementUser[]>(`${base}/users`),

  forUser: (userId: string) => api<UserReplacements>(`${base}/users/${userId}`),

  add: (userId: string, representedUserId: string) =>
    api<Replacement>(base, { method: 'POST', body: { userId, representedUserId } }),

  remove: (id: string) => api<void>(`${base}/${id}`, { method: 'DELETE' }),
}
