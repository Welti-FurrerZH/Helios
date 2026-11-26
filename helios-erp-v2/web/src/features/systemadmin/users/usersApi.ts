import { api } from '../../../lib/api'

/**
 * Benutzer, wie die Maske «Benutzer» ihn zeigt. Das Passwort gehört nie dazu; die Maske
 * erfährt nur, ob eines gesetzt ist.
 */
export interface User {
  id: string
  userName: string
  firstName: string
  lastName: string
  /** Vor- und Nachname, ersatzweise der Benutzername. */
  displayName: string
  /** Kürzel (Feld «Initiale»). */
  initials: string
  /** Mitarbeiter-Nummer; `null`, wenn keine erfasst ist. */
  abacusNumber: number | null
  email: string
  phone: string
  fax: string
  website: string
  street: string
  postalCode: string
  city: string
  /** Feld «Funktion». */
  jobFunction: string
  /** Feld «Kaderstufe». */
  managementLevel: string
  languageCode: string
  workLanguageCode: string
  /** Feld «Gesperrt». */
  isLocked: boolean
  /** «Aussendienst». */
  isFieldStaff: boolean
  /** «Auftragstransfer». */
  canTransferOrders: boolean
  /** «Vermittler». */
  isMiddleman: boolean
  /** «Kann Kunde sperren». */
  canLockCustomers: boolean
  /** «Valutadatum (Rechnung) mutierbar». */
  canEditInvoiceValueDate: boolean
  hasPassword: boolean
  /** Der Benutzer muss das Passwort bei der nächsten Anmeldung ersetzen. */
  mustChangePassword: boolean
  /** Zeitpunkt der letzten Anmeldung (ISO 8601) oder `null`. */
  lastSignInAt: string | null
  /** Die Anmeldung ist nach zu vielen Fehlversuchen vorübergehend gesperrt. */
  isLockedOut: boolean
  /** Ende dieser Sperre (ISO 8601) oder `null`. */
  lockoutEnd: string | null
  /** Der Benutzer ist der eigenen Firma zugeordnet (Maske «Firmenbenutzer»). */
  isCompanyMember: boolean
  /** Seine Zuordnung zur eigenen Firma trägt das Kennzeichen «Administrator». */
  isAdministrator: boolean
  belongsToOtherCompany: boolean
  /** Es ist der angemeldete Benutzer selbst. */
  isCurrentUser: boolean
  /**
   * Der Benutzer darf von hier aus geändert und gelöscht werden (das Recht der eigenen Rolle
   * vorausgesetzt). `false`, wenn er auch einer anderen Firma angehört oder Administrator ist
   * und der Angemeldete nicht.
   */
  editable: boolean
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

export interface UserInput {
  userName: string
  firstName: string
  lastName: string
  initials: string
  abacusNumber: number | null
  email: string
  phone: string
  fax: string
  website: string
  street: string
  postalCode: string
  city: string
  jobFunction: string
  managementLevel: string
  languageCode: string
  workLanguageCode: string
  isLocked: boolean
  isFieldStaff: boolean
  canTransferOrders: boolean
  isMiddleman: boolean
  canLockCustomers: boolean
  canEditInvoiceValueDate: boolean
}

/**
 * Benutzer in der Auswahlliste einer anderen Maske (Offerte, Dossier, Auftrag, Adresse). Bewusst
 * ohne E-Mail, Telefon, Anschrift und Rechte.
 */
export interface UserOption {
  id: string
  /** Vor- und Nachname, ersatzweise der Benutzername. */
  displayName: string
  userName: string
  /** Kürzel (Feld «Initiale»); darf leer sein. */
  initials: string
  /** Feld «Gesperrt». Gesperrte Benutzer erscheinen in der Liste nur, wenn sie ausdrücklich verlangt sind. */
  isLocked: boolean
  /** Bereich, in dem der Benutzer in der eigenen Firma arbeitet, oder `null` (auch ohne Zuordnung zur Firma). */
  departmentId: string | null
  /** Schlüssel im Altsystem, nur für übernommene Benutzer. */
  legacyId: number | null
  /** «Aussendienst»: steht in der Auswahl der Berater/Vermittler und der Verkäufer. */
  isFieldStaff: boolean
  /** «Vermittler»: steht in der Auswahl der Berater/Vermittler, nicht der Sachbearbeiter und Verkäufer. */
  isMiddleman: boolean
  /** «Kann Kunde sperren». */
  canLockCustomers: boolean
  /** «Auftragstransfer»: darf im Dossier Aufträge übertragen. */
  canTransferOrders: boolean
  /** Gelöscht: steht nicht mehr zur Auswahl, bestehende Verweise bleiben lesbar. */
  isDeleted: boolean
  /** Der eigenen Firma zugeordnet; in `options` immer `true`, nach Id auch `false` («nicht mehr in der Firma»). */
  isCompanyMember: boolean
}

/** Schlüssel der Benutzerliste im Abfrage-Cache (derselbe wie in der Maske «Benutzer»). */
export const usersQueryKey = ['systemadmin', 'users'] as const

/**
 * Schlüssel der Auswahlliste im Abfrage-Cache; beginnt mit `usersQueryKey`, damit eine Änderung
 * in der Maske «Benutzer» auch die Auswahllisten erneuern kann.
 */
export const userOptionsQueryKey = (includeInactive = false, includeDeleted = false) =>
  [...usersQueryKey, 'options', includeInactive, includeDeleted] as const

/** Schlüssel eines Benutzers, wie andere Masken ihn anzeigen (`option`). */
export const userOptionQueryKey = (id: string) => [...usersQueryKey, 'option', id] as const

/** Höchstens so viele Ids nimmt der Server je Anfrage an (Vertrag K-6); `optionsByIds` teilt grössere Mengen auf. */
export const userOptionsByIdsLimit = 200

/** Schlüssel einer gebündelten Abfrage nach Ids (`optionsByIds`), in der Reihenfolge der Ids. */
export const userOptionsByIdsQueryKey = (ids: readonly string[]) => [...usersQueryKey, 'options-by-ids', ...ids] as const

const base = '/system/users'

/** Jede Id einmal, in Teilen zu höchstens `userOptionsByIdsLimit`. */
function idChunks(ids: readonly string[]): string[][] {
  const unique = [...new Set(ids)]
  const chunks: string[][] = []
  for (let start = 0; start < unique.length; start += userOptionsByIdsLimit) {
    chunks.push(unique.slice(start, start + userOptionsByIdsLimit))
  }
  return chunks
}

export const usersApi = {
  list: () => api<User[]>(base),

  /**
   * Benutzer der eigenen Firma für die Auswahlliste einer anderen Maske, sortiert nach dem
   * angezeigten Namen. Verlangt nur eine Anmeldung, kein Recht auf die Maske «Benutzer». Mit
   * `includeInactive` auch gesperrte, mit `includeDeleted` auch gelöschte Benutzer, um einen
   * bestehenden Datensatz zu beschriften.
   */
  options: (includeInactive = false, includeDeleted = false) =>
    api<UserOption[]>(`${base}/options?includeInactive=${includeInactive}&includeDeleted=${includeDeleted}`),

  /**
   * Ein Benutzer für die Anzeige in anderen Masken, auch ein gesperrter, gelöschter oder der
   * Firma nicht mehr zugeordneter (`isDeleted`, `isCompanyMember`). Verlangt nur eine Anmeldung.
   */
  option: (id: string) => api<UserOption>(`${base}/options/${id}`),

  /**
   * Mehrere Benutzer für die Listen anderer Masken, gekennzeichnet wie bei `option`; unbekannte
   * Ids fehlen. Jeder Benutzer einmal, in der Reihenfolge von `ids`. Ohne Ids keine Anfrage;
   * mehr als 200 Ids gehen in mehreren Anfragen. Verlangt nur eine Anmeldung.
   */
  optionsByIds: async (ids: readonly string[]): Promise<UserOption[]> => {
    const parts = await Promise.all(
      idChunks(ids).map((chunk) => api<UserOption[]>(`${base}/options/by-ids`, { method: 'POST', body: chunk })),
    )
    return parts.flat()
  },

  get: (id: string) => api<User>(`${base}/${id}`),

  create: (input: UserInput) => api<User>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: UserInput) =>
    api<User>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),

  /**
   * Setzt das Passwort für die erste Anmeldung. Der Benutzer muss es danach durch ein eigenes
   * ersetzen; seine offenen Sitzungen enden.
   */
  setPassword: (id: string, newPassword: string) =>
    api<void>(`${base}/${id}/password`, { method: 'PUT', body: { newPassword } }),
}

/**
 * Name eines Benutzers in Auswahllisten und Listen wie im Original (`strUserName`, Bindung
 * `displaymembers="{'strUserName'}"`): Eine Person hat dort oft je Standort ein eigenes Konto
 * («Muster Hans Bern», «Muster Hans Lager»), die nur der Benutzername unterscheidet. Vor- und
 * Nachname allein ergäben gleich lautende Einträge. Ersatzweise der Anzeigename.
 */
export const userOptionName = (user: { userName: string; displayName: string }): string => user.userName || user.displayName
