import { api } from '../../../lib/api'

/** Rolle einer Firma, wie die Maske «Rolle» sie zeigt. */
export interface Role {
  id: string
  name: string
  description: string
  /** Anzahl der Benutzer der Firma mit dieser Rolle. Eine Rolle mit Benutzern lässt sich nicht löschen. */
  memberCount: number
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

export interface RoleInput {
  name: string
  description: string
}

/** Schlüssel der Rollenliste im Abfrage-Cache. */
export const rolesQueryKey = ['systemadmin', 'roles'] as const

/** Name der Geschäftsregel, mit der die API das Löschen einer Rolle mit Benutzern ablehnt. */
export const roleHasMembersRule = 'systemadmin.role.has_members'

const base = '/system/roles'

export const rolesApi = {
  list: () => api<Role[]>(base),

  create: (input: RoleInput) => api<Role>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: RoleInput) =>
    api<Role>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
