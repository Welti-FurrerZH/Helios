import { api } from '../../../lib/api'

/** Zuordnung eines Benutzers zur Firma («Firmenbenutzer»). */
export interface Membership {
  id: string
  userId: string
  /** Anmeldename des Benutzers. */
  userName: string
  /** Vor- und Nachname, ersatzweise der Anmeldename. */
  displayName: string
  /** Der Benutzer ist gesperrt (Maske «Benutzer»). */
  isUserLocked: boolean
  /** Der Benutzer ist gelöscht; die Zuordnung ist ohne Wirkung und kann entfernt werden. */
  isUserDeleted: boolean
  roleId: string
  roleName: string
  isAdministrator: boolean
  /** Leer bedeutet «Drucker der Firma». */
  printer1: string
  printer2: string
  printer3: string
  /** Bereich, in dem der Benutzer in der Firma arbeitet; `null` ohne Bereich. */
  departmentId: string | null
  departmentNumber: number | null
  departmentAbbreviation: string
  departmentName: string
  /** Der eingetragene Bereich ist gelöscht; die Sitzung des Benutzers hat dann keinen Bereich. */
  isDepartmentDeleted: boolean
  /** Die Zuordnung des angemeldeten Benutzers: Rolle, Bereich und «Administrator» sind gesperrt, Löschen ebenso. */
  isOwn: boolean
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

/** Benutzer ohne Zuordnung zu einer Firma. */
export interface AssignableUser {
  id: string
  userName: string
  displayName: string
  isLocked: boolean
}

export interface RoleOption {
  id: string
  name: string
}

/** Auswahllisten des Formulars. `assignableUsers` ist ohne Änderungsrecht leer. */
export interface MembershipLookups {
  assignableUsers: AssignableUser[]
  roles: RoleOption[]
}

/** Angaben, die sich an einer bestehenden Zuordnung ändern lassen. */
export interface MembershipInput {
  roleId: string
  /** `null` bedeutet «kein Bereich». Gesendet wird immer der ganze Stand. */
  departmentId: string | null
  isAdministrator: boolean
  printer1: string
  printer2: string
  printer3: string
}

/** Angaben beim Zuordnen: zusätzlich der Benutzer. Er lässt sich danach nicht mehr ändern. */
export interface NewMembershipInput extends MembershipInput {
  userId: string
}

const base = '/system/memberships'

export const membershipsApi = {
  list: () => api<Membership[]>(base),

  lookups: () => api<MembershipLookups>(`${base}/lookups`),

  create: (input: NewMembershipInput) => api<Membership>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: MembershipInput) =>
    api<Membership>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
