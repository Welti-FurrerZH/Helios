import { type ReactNode, useState } from 'react'
import { Shell } from './app/Shell'
import { AppBar, Banner, BannerAction, ProductName, Spinner } from './components/ui'
import type { SessionInfo } from './features/auth/authApi'
import { useAuth } from './features/auth/authContext'
import { ChangePasswordDialog } from './features/auth/ChangePasswordDialog'
import { LoginPage } from './features/auth/LoginPage'

// Einstieg: Sitzung prüfen → Anmeldung, solange niemand angemeldet ist → erzwungene
// Passwortänderung, falls verlangt → Rahmen mit Menü und Masken.
//
// Steht der Rahmen einmal, wird er nur noch bei Abmeldung und Benutzerwechsel abgebaut. Geht die
// Sitzung verloren oder verlangt sie ein neues Passwort, bleibt er gesperrt hinter dem jeweiligen
// Dialog bestehen – sonst wären die nicht gespeicherten Eingaben aller Registerkarten weg.

const sameUser = (a: SessionInfo, b: SessionInfo) => a.companyId === b.companyId && a.userName === b.userName

export function App() {
  const { status, error, session, reauthRequired, refreshSession } = useAuth()

  // Sitzung, mit der der Rahmen gezeigt wird. Verlangt die Sitzung ein neues Passwort, ist es die
  // letzte desselben Benutzers davor – oder keine, wenn für ihn noch kein Rahmen steht.
  const [shownShellSession, setShownShellSession] = useState<SessionInfo | null>(null)
  const shellSession =
    session === null ? null
    : !session.mustChangePassword ? session
    : shownShellSession !== null && sameUser(shownShellSession, session) ? shownShellSession
    : null
  if (shellSession !== shownShellSession) {
    // Abgeleiteter Zustand, beim Rendern nachgeführt: Der Rahmen darf keinen Durchgang lang fehlen.
    setShownShellSession(shellSession)
  }

  if (status === 'loading') {
    return (
      <Splash>
        <p className="flex items-center gap-2 text-ink-muted">
          <Spinner />
          Helios ERP wird geladen …
        </p>
      </Splash>
    )
  }

  if (status === 'error') {
    return (
      <Splash>
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{error?.message ?? 'Die Sitzung konnte nicht geprüft werden.'}</p>
          <BannerAction onClick={() => void refreshSession()}>Erneut versuchen</BannerAction>
        </Banner>
      </Splash>
    )
  }

  if (!session) {
    return <LoginPage />
  }

  if (!shellSession) {
    // Es steht kein Rahmen, der erhalten werden müsste (der Benutzer kam über die erzwungene
    // Passwortänderung nie hinaus): Nach einem Sitzungsverlust genügt die gewöhnliche Anmeldung.
    return reauthRequired ? <LoginPage /> : <ChangePasswordDialog forced />
  }

  // Der Schlüssel sorgt dafür, dass der Rahmen bei einem Benutzerwechsel neu aufgebaut wird.
  return (
    <Shell
      key={`${shellSession.companyId}:${shellSession.userName}`}
      session={shellSession}
      lock={reauthRequired ? 'relogin' : session.mustChangePassword ? 'password' : null}
    />
  )
}

function Splash({ children }: { children: ReactNode }) {
  return (
    <div className="flex h-full flex-col bg-canvas">
      <AppBar>
        <ProductName />
      </AppBar>
      <main className="flex min-h-0 flex-1 items-start justify-center px-4 pt-[12vh]">{children}</main>
    </div>
  )
}
