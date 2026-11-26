import { api } from '../../../lib/api'

/** Eine Freigabegrenze: bis zu welchem Betrag ein Benutzer in einem Modul für einen Bereich freigeben darf. */
export interface ApprovalLimit {
  id: string
  /** Nummer des Moduls (78 = Offerte). */
  module: number
  userId: string
  /** Anmeldename des Benutzers. */
  userName: string
  /** Vor- und Nachname, ersatzweise der Anmeldename. */
  userDisplayName: string
  userIsLocked: boolean
  userIsDeleted: boolean
  /** Der Benutzer ist dieser Firma zugeordnet (Maske «Firmenbenutzer»). */
  userIsMember: boolean
  /** `null`: die Grenze gilt für Belege ohne Bereich. */
  departmentId: string | null
  departmentNumber: number | null
  departmentName: string | null
  departmentIsDeleted: boolean
  /** Betrag in der Firmenwährung, bis zu dem (einschliesslich) freigegeben werden darf. */
  amount: number
  description: string
  /** Die Grenze gehört dem angemeldeten Benutzer; er kann sie nicht ändern oder löschen. */
  isOwn: boolean
  legacyId: number | null
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

/** Benutzer, für den sich eine Grenze anlegen lässt. */
export interface ApprovalLimitUser {
  id: string
  userName: string
  displayName: string
  isLocked: boolean
  /** Der angemeldete Benutzer selbst; für ihn lässt sich keine Grenze anlegen. */
  isOwn: boolean
}

/** Modul, für das sich eine Grenze erfassen lässt. */
export interface ApprovalModule {
  module: number
  name: string
}

/** Die wirksame Grenze eines Benutzers; `amount` ist `null`, wenn er keine hat und nichts freigeben darf. */
export interface EffectiveApprovalLimit {
  amount: number | null
  hasLimit: boolean
}

export interface CreateApprovalLimitInput {
  module: number
  userId: string
  departmentId: string | null
  amount: number
  description: string
}

export interface UpdateApprovalLimitInput {
  amount: number
  description: string
}

/**
 * Grenzen wie in der API (`ApprovalLimit`). Die API nimmt Beträge bis 9'999'999'999'999'999.99
 * an; die Maske begrenzt auf zwölf Stellen vor dem Komma, weil der Browser grössere Zahlen mit
 * Rappen nicht mehr genau darstellt.
 */
export const approvalLimitLimits = { description: 200, amountDecimals: 2, amountIntegerDigits: 12 } as const

const base = '/system/approval-limits'

export const approvalLimitsApi = {
  list: () => api<ApprovalLimit[]>(base),

  /** Benutzer der eigenen Firma für die Auswahl. */
  users: () => api<ApprovalLimitUser[]>(`${base}/users`),

  modules: () => api<ApprovalModule[]>(`${base}/modules`),

  /**
   * Die wirksame Grenze für ein Modul und den Bereich eines Belegs. Die eigene Grenze liest
   * jeder angemeldete Benutzer, fremde nur mit dem Leserecht der Maske.
   */
  effective: (userId: string, module: number, departmentId: string | null) =>
    api<EffectiveApprovalLimit>(
      `${base}/effective?userId=${userId}&module=${module}${departmentId === null ? '' : `&departmentId=${departmentId}`}`,
    ),

  create: (input: CreateApprovalLimitInput) => api<ApprovalLimit>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: UpdateApprovalLimitInput) =>
    api<ApprovalLimit>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
