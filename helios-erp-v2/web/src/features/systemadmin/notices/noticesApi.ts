import { api } from '../../../lib/api'

/** Interne Mitteilung, wie die Maske «Text Dashboard (interne Mitteilungen)» sie zeigt. */
export interface Notice {
  id: string
  /** Feld «Datum» als ISO-Datum (JJJJ-MM-TT): ab diesem Tag erscheint die Mitteilung auf der Startseite. */
  issueDate: string
  title: string
  /** Reiner Text mit Zeilenumbrüchen (`\n`). Nie als HTML ausgeben. */
  text: string
  /** Feld «Sortierung»: Reihenfolge auf der Startseite, aufsteigend. */
  sortOrder: number
  isActive: boolean
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

export interface NoticeInput {
  issueDate: string
  title: string
  text: string
  sortOrder: number
  isActive: boolean
}

/** Mitteilung für die Startseite: nur, was dort gezeigt wird. */
export interface CurrentNotice {
  id: string
  issueDate: string
  title: string
  /** Reiner Text mit Zeilenumbrüchen (`\n`). Nie als HTML ausgeben. */
  text: string
}

/** Schlüssel der Liste der Maske im Abfrage-Cache. */
export const noticesQueryKey = ['systemadmin', 'notices'] as const

/** Schlüssel der heute gültigen Mitteilungen (Startseite) im Abfrage-Cache. */
export const currentNoticesQueryKey = ['systemadmin', 'notices-current'] as const

const base = '/system/notices'

export const noticesApi = {
  list: () => api<Notice[]>(base),

  /** Die heute gültigen Mitteilungen; jeder angemeldete Benutzer darf sie lesen. */
  current: () => api<CurrentNotice[]>(`${base}/current`),

  create: (input: NoticeInput) => api<Notice>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: NoticeInput) =>
    api<Notice>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
