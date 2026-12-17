import { type ReactNode, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { AppBar, Banner, BannerAction, ProductName } from '../../../../../components/ui'
import { ApiError, onUnauthorized } from '../../../../../lib/api'
import { EnrollPage, LoginPage } from './auth/AuthPages'
import { readDevice } from './auth/deviceStore'
import { ChangePinDialog, ReloginDialog } from './auth/PinDialogs'
import { EnvironmentBand, FrameProvider, type ScannerFrame, SideMenu } from './frame'
import { pageOf, scannerPages } from './pages'
import { QuestionProvider } from './questions'
import { failureText, type ScannerContext, scannerApi, type ScannerSession } from './scannerApi'
import { type ScannerPageKey, startPageOf, visibleMenu } from './scannerLogic'
import { Loading, TouchButton } from './ui'
import { useVersionCheck } from './useVersionCheck'

// Wurzel der Scanner-App (Entwurf «Scanner-App» 5.1, 5.2, 8.5): Sitzung prüfen → Gerät einrichten bzw. Anmelden →
// erzwungene PIN-Änderung → Kontext (`GET context`: Name, Personal-Nr., Rechte am Gerät, Band der Umgebung) →
// Startseite «Hinzufügen». Läuft die Sitzung ab, fragt die App die PIN und arbeitet weiter (WR-S51).

type Phase =
  | { kind: 'loading' }
  | { kind: 'unreachable'; message: string }
  | { kind: 'enroll'; notice: string | null }
  | { kind: 'login'; notice: string | null }
  | { kind: 'pin'; session: ScannerSession; pin: string | null }
  | { kind: 'denied'; session: ScannerSession; message: string }
  | { kind: 'ready'; session: ScannerSession; context: ScannerContext }

const dialogOpen = () => document.querySelector('dialog[open]') !== null

export function ScannerApp() {
  const queryClient = useQueryClient()
  const [phase, setPhase] = useState<Phase>({ kind: 'loading' })
  const [page, setPage] = useState<ScannerPageKey | null>(null)
  const [menuOpen, setMenuOpen] = useState(false)
  const [pinDialog, setPinDialog] = useState(false)
  const [relogin, setRelogin] = useState(false)
  const phaseRef = useRef(phase)
  const version = useVersionCheck(() => !dialogOpen())

  useEffect(() => {
    phaseRef.current = phase
  }, [phase])

  /** Nach Anmeldung oder gefundener Sitzung: PIN-Wechsel erzwingen, sonst Kontext laden. */
  const enter = useCallback(
    async (session: ScannerSession, pin: string | null) => {
      if (session.mustChangeDevicePin) {
        setPhase({ kind: 'pin', session, pin })
        return
      }
      try {
        const context = await scannerApi.context()
        setPhase({ kind: 'ready', session, context })
        setPage((current) =>
          current && visibleMenu(context.permissions, scannerPages).some((entry) => entry.key === current) ? current : startPageOf(context.permissions, scannerPages),
        )
      } catch (failure) {
        if (failure instanceof ApiError && failure.status === 401) {
          setPhase({ kind: 'login', notice: null })
        } else if (failure instanceof ApiError && failure.status === 403) {
          setPhase({ kind: 'denied', session, message: 'Für die Scanner-App fehlt die Berechtigung.' })
        } else {
          setPhase({ kind: 'unreachable', message: failureText(failure) })
        }
      }
    },
    [],
  )

  const start = useCallback(async () => {
    setPhase({ kind: 'loading' })
    try {
      await enter(await scannerApi.session(), null)
    } catch (failure) {
      if (failure instanceof ApiError && failure.status === 401) {
        setPhase({ kind: 'login', notice: null })
      } else {
        setPhase({ kind: 'unreachable', message: failureText(failure) })
      }
    }
  }, [enter])

  useEffect(() => {
    void start()
  }, [start])

  // 401 während der Arbeit: am Gerät PIN-Dialog (WR-S51), sonst zurück zur Anmeldung.
  useEffect(
    () =>
      onUnauthorized(() => {
        const current = phaseRef.current
        if (current.kind !== 'ready') {
          return
        }
        if (current.session.isDeviceSession) {
          setRelogin(true)
        } else {
          queryClient.clear()
          setPhase({ kind: 'login', notice: 'Die Sitzung ist abgelaufen. Bitte neu anmelden.' })
        }
      }),
    [queryClient],
  )

  const signOut = useCallback(async () => {
    setMenuOpen(false)
    setPinDialog(false)
    setRelogin(false)
    try {
      await scannerApi.logout()
    } catch {
      // Die Sitzung endet spätestens nach der Untätigkeitsgrenze; die Anmeldeseite erscheint in jedem Fall.
    }
    queryClient.clear()
    setPage(null)
    setPhase({ kind: 'login', notice: null })
  }, [queryClient])

  const checkVersion = version.check
  const navigate = useCallback(
    (key: ScannerPageKey) => {
      setMenuOpen(false)
      setPage(key)
      checkVersion()
    },
    [checkVersion],
  )

  const ready = phase.kind === 'ready' ? phase : null
  const permissions = useMemo(() => ready?.context.permissions ?? [], [ready])
  const frame = useMemo<ScannerFrame>(
    () => ({
      displayName: ready ? ready.context.displayName || ready.session.displayName : '',
      environmentLabel: ready ? ready.context.environmentLabel || ready.session.environmentLabel : '',
      permissions,
      can: (permission) => permissions.includes(permission),
      openMenu: () => setMenuOpen(true),
      pageChanged: version.check,
      reloading: version.reloading,
    }),
    [ready, permissions, version.check, version.reloading],
  )

  switch (phase.kind) {
    case 'loading':
      return <Splash />
    case 'unreachable':
      return (
        <Splash>
          <Banner tone="error" card action={<BannerAction onClick={() => void start()}>Erneut versuchen</BannerAction>}>
            <p className="font-medium">{phase.message}</p>
          </Banner>
        </Splash>
      )
    case 'enroll':
      return <EnrollPage notice={phase.notice} onEnrolled={() => setPhase({ kind: 'login', notice: null })} onBack={() => setPhase({ kind: 'login', notice: null })} />
    case 'login':
      return (
        <LoginPage
          notice={phase.notice}
          onSignedIn={(session, pin) => void enter(session, pin)}
          onEnroll={(notice) => setPhase({ kind: 'enroll', notice })}
        />
      )
    case 'pin':
      return (
        <Splash label={phase.session.environmentLabel}>
          <ChangePinDialog
            forced
            knownCurrentPin={phase.pin}
            onDone={() => void start()}
            onCancel={() => void signOut()}
            onSignOut={() => void signOut()}
          />
        </Splash>
      )
    case 'denied':
      return (
        <Splash label={phase.session.environmentLabel}>
          <Banner tone="error" card>
            <p className="font-medium">{phase.message}</p>
          </Banner>
          <TouchButton className="mt-4 w-full" onClick={() => void signOut()}>
            Abmelden
          </TouchButton>
        </Splash>
      )
    case 'ready':
      break
  }

  const { session, context } = phase
  return (
    <FrameProvider value={frame}>
      <QuestionProvider>
        {page === null ? (
          <Splash label={frame.environmentLabel}>
            <Banner tone="warning" card>
              <p className="font-medium">Für keine Funktion der Scanner-App besteht ein Recht.</p>
            </Banner>
            <TouchButton className="mt-4 w-full" onClick={() => void signOut()}>
              Abmelden
            </TouchButton>
          </Splash>
        ) : (
          <Page key={page} page={page} />
        )}
        {menuOpen && (
          <SideMenu
            entries={visibleMenu(context.permissions, scannerPages)}
            current={page}
            displayName={frame.displayName}
            personnelNumber={context.personnelNumber}
            deviceName={session.deviceName || readDevice()?.deviceName || ''}
            canChangePin={session.isDeviceSession}
            onSelect={navigate}
            onChangePin={() => {
              setMenuOpen(false)
              setPinDialog(true)
            }}
            onSignOut={() => void signOut()}
            onClose={() => setMenuOpen(false)}
          />
        )}
        {pinDialog && (
          <ChangePinDialog
            forced={false}
            knownCurrentPin={null}
            onDone={() => setPinDialog(false)}
            onCancel={() => setPinDialog(false)}
            onSignOut={() => void signOut()}
          />
        )}
        {relogin && (
          <ReloginDialog
            personnelNumber={context.personnelNumber}
            onSignOut={() => void signOut()}
            onSignedIn={(next, pin) => {
              setRelogin(false)
              if (next.mustChangeDevicePin) {
                setPhase({ kind: 'pin', session: next, pin })
                return
              }
              setPhase({ kind: 'ready', session: next, context })
              void queryClient.invalidateQueries()
            }}
          />
        )}
      </QuestionProvider>
    </FrameProvider>
  )
}

/** Seite des Eintrags im Seitenregister (`pages.ts`). */
function Page({ page }: { page: ScannerPageKey }) {
  const entry = pageOf(page)
  if (!entry) {
    return null
  }
  const Component = entry.component
  return <Component title={entry.title} />
}

/** Kopfleiste mit Produktname und Inhalt in der Mitte (Laden, Fehler, erzwungener PIN-Wechsel). */
function Splash({ label = '', children }: { label?: string; children?: ReactNode }) {
  return (
    <div className="flex h-full flex-col bg-canvas">
      <AppBar signal={label.trim() !== ''}>
        <ProductName />
        <div className="min-w-0 flex-1" />
        <EnvironmentBand label={label} />
      </AppBar>
      <main className="flex min-h-0 flex-1 flex-col overflow-auto px-3 py-6">{children ?? <Loading />}</main>
    </div>
  )
}
