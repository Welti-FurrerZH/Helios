import { api } from '../../../lib/api'

/** Die vier Schalter einer Rolle auf einer Maske. */
export interface AccessRights {
  /** «Berechtigt»: die Maske darf geöffnet werden. */
  isEnabled: boolean
  /** «Sichtbar»: der Menüpunkt wird angezeigt. */
  isVisible: boolean
  /** «Nur Lesen»: Neu, Speichern und Löschen sind gesperrt. */
  isReadOnly: boolean
  /** «Löschen»: Datensätze dürfen gelöscht werden; wirkt nur ohne «Nur Lesen». */
  canDelete: boolean
}

export interface AccessEntry extends AccessRights {
  /** Schlüssel der Maske, z. B. «Currency». */
  screenKey: string
}

/** Eine Maske des Menüs. */
export interface AccessScreen {
  key: string
  title: string
  /** Untermenüs, die zur Maske führen, z. B. «Stammdaten», «Finanzen». */
  menuPath: string[]
  /** Ganzer Menüpfad mit Titel, z. B. «Stammdaten › Finanzen › Währung». */
  path: string
  /** Die Rechte auf dieser Maske vergibt nur, wer das Kennzeichen «Administrator» trägt. */
  requiresAdministrator: boolean
}

export interface AccessRole {
  id: string
  name: string
  /** Versionsmarke: muss beim Speichern mitgegeben werden. */
  version: number
  /** Je Maske ein Eintrag, in der Reihenfolge von `AccessMatrix.screens`. Ohne gespeicherten Eintrag sind alle Schalter aus. */
  entries: AccessEntry[]
}

/** Alle Masken in Menüreihenfolge und alle Rollen der Firma mit ihren Rechten. */
export interface AccessMatrix {
  screens: AccessScreen[]
  roles: AccessRole[]
  /** Die Rolle, mit der man angemeldet ist; `null`, wenn sie nicht bekannt ist. */
  ownRoleId: string | null
}

const base = '/system/access'

export const accessQueryKey = ['systemadmin', 'access'] as const

export const accessApi = {
  matrix: () => api<AccessMatrix>(base),

  /** Setzt die genannten Masken einer Rolle; nicht genannte bleiben unverändert. Liefert die Rolle im gespeicherten Stand. */
  updateRole: (roleId: string, version: number, entries: AccessEntry[]) =>
    api<AccessRole>(`${base}/roles/${roleId}`, { method: 'PUT', body: { version, entries } }),
}
