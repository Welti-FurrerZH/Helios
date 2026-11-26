import { createContext, useContext } from 'react'
import type { LoginInput, SessionInfo } from './authApi'

export interface AuthContextValue {
  /** «loading»: Sitzung wird geprüft; «error»: Prüfung nicht möglich (z. B. Server nicht erreichbar). */
  status: 'loading' | 'error' | 'ready'
  /** Fehler der Sitzungsprüfung, solange `status` «error» ist. */
  error: Error | null
  /**
   * Laufende Sitzung; `null`, wenn niemand angemeldet ist. Solange `reauthRequired` gilt, steht
   * hier weiterhin die zuletzt bekannte Sitzung des Benutzers, dessen Masken noch offen sind.
   */
  session: SessionInfo | null
  /**
   * Die Sitzung des angemeldeten Benutzers ist abgelaufen oder wurde beendet, ohne dass er sich
   * abgemeldet hat. Seine Masken bleiben bestehen, sind aber gesperrt, bis er sich erneut anmeldet.
   */
  reauthRequired: boolean
  /**
   * Ob der angemeldete Benutzer das Recht hat. Massgebend sind allein die Rechte seiner Rolle:
   * Das Kennzeichen «Administrator» ersetzt sie nicht.
   */
  hasPermission: (permission: string) => boolean
  /** Meldet an. Wirft bei einem Fehler den `ApiError` der API. */
  signIn: (input: LoginInput) => Promise<SessionInfo>
  /**
   * Meldet denselben Benutzer an derselben Firma erneut an, nachdem die Sitzung verloren ging.
   * Liefert die Anmeldung einen anderen Benutzer oder eine andere Firma, gilt das als Benutzerwechsel.
   */
  reauthenticate: (password: string) => Promise<SessionInfo>
  /** Meldet ab. Wirft, wenn die Abmeldung den Server nicht erreicht hat (die Sitzung besteht dann weiter). */
  signOut: () => Promise<void>
  /**
   * Gibt nach einem Sitzungsverlust die gesperrten Masken samt ihren Eingaben auf, damit sich ein
   * anderer Benutzer anmelden kann. Ohne Sitzungsverlust geschieht nichts.
   */
  discardSession: () => void
  /**
   * Liest die Sitzung neu von der API, z. B. nach einer Passwortänderung. Wirft nicht; liefert
   * `false`, wenn die Sitzung nicht gelesen werden konnte (z. B. Server nicht erreichbar).
   */
  refreshSession: () => Promise<boolean>
}

export const AuthContext = createContext<AuthContextValue | null>(null)

export function useAuth(): AuthContextValue {
  const value = useContext(AuthContext)
  if (!value) {
    throw new Error('useAuth wurde ausserhalb von AuthProvider verwendet.')
  }
  return value
}
