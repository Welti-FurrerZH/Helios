import { api } from '../../../lib/api'

/** Kundengruppe. */
export interface CustomerGroup {
  id: string
  /** Name; unter den Gruppen der Firma eindeutig. */
  name: string
  /** Typ als Nummer, unverändert wie im Original (`intType`); 0 = kein Typ. */
  typeNumber: number
  /** Priorität: ein kurzer Text, nach dem Listen und Planung ordnen (als Text, nicht als Zahl). */
  grade: string
  /** Id des Bereichs (Maske «Bereich»); `null` = kein Bereich. */
  departmentId: string | null
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

export interface CustomerGroupInput {
  name: string
  typeNumber: number
  grade: string
  departmentId: string | null
}

/** Eintrag der Auswahlliste, wie andere Masken (Kunde, Mitarbeiter-Team) ihn lesen. */
export interface CustomerGroupOption {
  id: string
  name: string
  typeNumber: number
  grade: string
  departmentId: string | null
  /** Schlüssel im Altsystem; `null` bei neu angelegten Gruppen. */
  legacyId: number | null
}

/**
 * Gruppenschlüssel des Typs in der Maske «Typen», aus dem der Typ einer Kundengruppe gewählt wird.
 *
 * Offen (`null`): Das Original lädt die Typ-Gruppe 1, die es nicht gibt (`CustomerGroup.resolved.xml:43`),
 * das Feld ist dort gesperrt und keine Prozedur liest `tblCustomerGroup.intType`. Der Kandidat 1003
 * «Kundentyp» ist der Typ des Kunden selbst (`Customer.resolved.xml:98`), nicht belegt für die Gruppe.
 * Solange der Schlüssel offen ist, zeigt die Maske die gespeicherte Nummer nur an. Sobald er feststeht,
 * genügt es, ihn hier einzutragen: Die Maske bietet dann die Werte dieses Typs zur Auswahl an.
 */
export const customerGroupTypeKey = null as number | null

/** Längen wie in der API (`CustomerGroup.NameMaxLength`, `CustomerGroup.GradeMaxLength`). */
export const customerGroupLimits = { name: 200, grade: 5 } as const

/** Schlüssel der Gruppenliste im Abfrage-Cache. */
export const customerGroupsQueryKey = ['customer', 'groups'] as const

/** Schlüssel der Auswahlliste im Abfrage-Cache; beginnt mit `customerGroupsQueryKey`. */
export const customerGroupOptionsQueryKey = (departmentId?: string) => [...customerGroupsQueryKey, 'options', departmentId ?? null] as const

const base = '/customer/groups'

export const customerGroupApi = {
  list: () => api<CustomerGroup[]>(base),

  /**
   * Kundengruppen für die Auswahlliste einer anderen Maske, sortiert nach Priorität und Name;
   * mit `departmentId` nur die Gruppen dieses Bereichs. Verlangt nur eine Anmeldung, kein Recht
   * auf die Maske «Kundengruppe».
   */
  options: (departmentId?: string) =>
    api<CustomerGroupOption[]>(departmentId === undefined ? `${base}/options` : `${base}/options?departmentId=${encodeURIComponent(departmentId)}`),

  create: (input: CustomerGroupInput) => api<CustomerGroup>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: CustomerGroupInput) =>
    api<CustomerGroup>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
