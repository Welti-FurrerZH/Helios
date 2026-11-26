import { api } from '../../../lib/api'

/** Buchungskonto. */
export interface LedgerAccount {
  id: string
  /** Kontonummer (Feld «Konto Nr.»), wie sie an die Buchhaltung übergeben wird. */
  accountNumber: string
  /** Beschreibung; darf leer sein. */
  description: string
  /** Nummer des Werts im Typ «Kontoart» (Gruppenschlüssel 1152); 0 = kein Typ. */
  typeNumber: number
  /** Id des Bereichs (Maske «Bereich»); `null` = kein Bereich. */
  departmentId: string | null
  /** Schlüssel im Altsystem (`intLedgerID`), nur bei übernommenen Konten. */
  legacyId: number | null
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

export interface LedgerAccountInput {
  accountNumber: string
  description: string
  typeNumber: number
  departmentId: string | null
}

/** Eintrag der Auswahlliste, wie andere Masken (Artikel, Rechnung, Auftrag) ihn lesen. */
export type LedgerAccountOption = Omit<LedgerAccount, 'version'>

/** Filter der Auswahlliste; ohne Angabe alle Konten. */
export interface LedgerAccountOptionsFilter {
  /** Nur Konten dieses Bereichs; Konten ohne Bereich gehören dann nicht dazu. */
  departmentId?: string
  /** Nur Konten dieses Typs (Nummer im Typ «Kontoart»). */
  typeNumber?: number
}

/** Gruppenschlüssel des Typs «Kontoart» in der Maske «Typen» (`TypeGroupKeys.LedgerAccountType`). */
export const ledgerAccountTypeKey = 1152

/** Längen wie in der API (`LedgerAccount.AccountNumberMaxLength`, `LedgerAccount.DescriptionMaxLength`). */
export const ledgerAccountLimits = { accountNumber: 20, description: 100 } as const

/** Schlüssel der Kontenliste im Abfrage-Cache. */
export const ledgerAccountsQueryKey = ['finance', 'ledgeraccounts'] as const

/** Schlüssel der Auswahlliste im Abfrage-Cache; beginnt mit `ledgerAccountsQueryKey`. */
export const ledgerAccountOptionsQueryKey = (filter: LedgerAccountOptionsFilter = {}) =>
  [...ledgerAccountsQueryKey, 'options', filter.departmentId ?? null, filter.typeNumber ?? null] as const

const base = '/finance/ledger-accounts'

function optionsPath(filter: LedgerAccountOptionsFilter): string {
  const query = new URLSearchParams()
  if (filter.departmentId !== undefined) {
    query.set('departmentId', filter.departmentId)
  }
  if (filter.typeNumber !== undefined) {
    query.set('typeNumber', String(filter.typeNumber))
  }
  const text = query.toString()
  return `${base}/options${text === '' ? '' : `?${text}`}`
}

export const ledgerAccountApi = {
  list: () => api<LedgerAccount[]>(base),

  /**
   * Buchungskonten für die Auswahlliste einer anderen Maske, sortiert nach Kontonummer; mit
   * `departmentId` nur die Konten dieses Bereichs, mit `typeNumber` nur die dieses Typs.
   * Verlangt nur eine Anmeldung, kein Recht auf die Maske «Buchungskonto».
   */
  options: (filter: LedgerAccountOptionsFilter = {}) => api<LedgerAccountOption[]>(optionsPath(filter)),

  create: (input: LedgerAccountInput) => api<LedgerAccount>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: LedgerAccountInput) =>
    api<LedgerAccount>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
