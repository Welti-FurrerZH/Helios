import { api } from '../../lib/api'

/** Firma (Mandant), an der man sich anmelden kann. */
export interface Company {
  id: string
  name: string
}

/** Bereich, in dem der angemeldete Benutzer in der Firma arbeitet. */
export interface SessionDepartment {
  id: string
  /** Nummer des Bereichs; Teil der Auftrags- und der Rechnungsnummer. */
  number: number
  /** Abkürzung; Beginn der Offertnummer. */
  abbreviation: string
  name: string
}

/** Angaben zur laufenden Sitzung, wie sie die API nach der Anmeldung liefert. */
export interface SessionInfo {
  userName: string
  displayName: string
  companyId: string
  companyName: string
  roleName: string
  isAdministrator: boolean
  /** Der Benutzer muss zuerst sein Passwort ändern, bevor er weiterarbeiten darf. */
  mustChangePassword: boolean
  languageCode: string
  permissions: string[]
  /** Ablaufzeitpunkt der Sitzung (ISO 8601), nach der Uhr des Servers. */
  expiresAt: string
  /**
   * Sekunden bis zum Ende der Sitzung, wenn nichts weiter geschieht – vom Server berechnet und
   * darum unabhängig von der Uhr des Arbeitsplatzes. Gilt ab dem Eintreffen der Antwort.
   */
  expiresInSeconds: number
  /** Bezeichnung der Umgebung, z. B. «TEST»; leer auf dem Produktivsystem. */
  environmentLabel: string
  passwordMinLength: number
  /** Bereich des Benutzers in der Firma; `null`, wenn er keinen hat oder der Bereich gelöscht ist. */
  department: SessionDepartment | null
  /** Hauswährung der Firma (Id einer Währung); `null`, wenn keine eingetragen ist. */
  currencyId: string | null
  /** Schalter der Firma «Valutadatum änderbar». */
  isInvoiceValueDateEditable: boolean
  /** Wirksame Drucker: der der Firmenzuordnung, sonst der der Firma; leer, wenn keiner eingetragen ist. */
  printer1: string
  printer2: string
  printer3: string
}

export interface LoginInput {
  userName: string
  password: string
  companyId: string
}

export const sessionQueryKey = ['auth', 'session'] as const
export const companiesQueryKey = ['auth', 'companies'] as const

export const authApi = {
  companies: () => api<Company[]>('/auth/companies'),

  login: (input: LoginInput) => api<SessionInfo>('/auth/login', { method: 'POST', body: input }),

  session: () => api<SessionInfo>('/auth/session'),

  logout: () => api<void>('/auth/logout', { method: 'POST' }),

  changePassword: (currentPassword: string, newPassword: string) =>
    api<void>('/auth/change-password', { method: 'POST', body: { currentPassword, newPassword } }),
}
