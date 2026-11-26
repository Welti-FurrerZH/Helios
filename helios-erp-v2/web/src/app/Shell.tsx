import { useQuery, useQueryClient } from '@tanstack/react-query'
import { memo, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { AppBar, Banner, BannerAction, Button, Icon, ProductName } from '../components/ui'
import type { SessionInfo } from '../features/auth/authApi'
import { useAuth } from '../features/auth/authContext'
import { ChangePasswordDialog } from '../features/auth/ChangePasswordDialog'
import { ReloginDialog } from '../features/auth/ReloginDialog'
import { MenuBar } from './MenuBar'
import { availableScreens, tidyMenu } from './menuModel'
import { menuQueryKey, navigationApi } from './navigationApi'
import { ScreenErrorBoundary } from './ScreenErrorBoundary'
import type { OpenScreen, OpenScreenResult, ScreenRequest } from './screenProps'
import { getScreen, isScreenAvailable } from './screens'
import { StartPage } from './StartPage'
import { installTruncationTitles } from './truncationTitles'
import { UserMenu } from './UserMenu'

// Rahmen der Anwendung (Original: Hauptfenster mit Menüleiste und MDI-Leiste).
// Oben die Kopfleiste mit dem Hauptmenü, darunter die geöffneten Masken als Registerkarten.
// Aussehen: docs/gestaltung/gestaltungsgrundlage.md (Kopfleiste im tiefen Markenton, helle Leiste
// der Registerkarten, aktive Karte mit Fläche und Akzentlinie).
// Jede Maske ist höchstens einmal offen. Alle offenen Masken bleiben eingehängt und werden
// nur ausgeblendet, damit ihre Eingaben einen Wechsel der Registerkarte überstehen.
//
// Aus demselben Grund bleibt der Rahmen bestehen, wenn die Sitzung verloren geht oder ein neues
// Passwort verlangt wird (`lock`): Er wird gesperrt und abgedeckt, bis der Benutzer wieder
// arbeiten darf. Abgebaut wird er nur bei Abmeldung und Benutzerwechsel.
//
// Eine Maske kann eine andere mit einem Datensatz öffnen: `openScreen(screenKey, request)` aus
// `ScreenProps` (Geschäftskern-Vertrag 5, V-04). Der Rahmen stellt die Anfrage der Zielmaske über
// `ScreenProps.request` zu, je Aufruf mit neuer `nonce`; die Maske wertet sie mit `useScreenRequest`
// einmal aus. Anfragen liegen nur im Speicher und gelten der eingehängten Maske: Weder ein Neuladen
// der Seite noch ein Neuaufbau der Maske führt eine Anfrage ein zweites Mal aus.

/** Warum der Rahmen gesperrt ist: erneute Anmeldung nötig oder Passwortänderung verlangt. */
export type ShellLock = 'relogin' | 'password'

interface TabState {
  /** Schlüssel der geöffneten Masken in der Reihenfolge der Registerkarten. */
  open: string[]
  active: string | null
}

const noTabs: TabState = { open: [], active: null }

// Die Registerkarten stehen in `sessionStorage`, damit ein Neuladen der Seite sie wiederherstellt.
function readTabs(storageKey: string): TabState {
  try {
    const raw = window.sessionStorage.getItem(storageKey)
    if (raw === null) {
      return noTabs
    }
    const stored = JSON.parse(raw) as { open?: unknown; active?: unknown }
    const open = Array.isArray(stored.open) ? [...new Set(stored.open.filter((key): key is string => typeof key === 'string'))] : []
    const active = typeof stored.active === 'string' && open.includes(stored.active) ? stored.active : null
    return { open, active }
  } catch {
    // Speicher gesperrt oder Inhalt unlesbar: ohne Registerkarten beginnen.
    return noTabs
  }
}

function writeTabs(storageKey: string, tabs: TabState) {
  try {
    window.sessionStorage.setItem(storageKey, JSON.stringify(tabs))
  } catch {
    // Ohne Speicher gehen die Registerkarten beim Neuladen verloren; mehr nicht.
  }
}

const domId = (screenKey: string) => screenKey.replace(/[^A-Za-z0-9_-]/g, '_')

export function Shell({ session, lock = null }: { session: SessionInfo; lock?: ShellLock | null }) {
  const { signOut } = useAuth()
  const queryClient = useQueryClient()

  const menuQuery = useQuery({ queryKey: menuQueryKey, queryFn: navigationApi.menu })
  const menu = useMemo(() => tidyMenu(menuQuery.data?.menu ?? []), [menuQuery.data])
  const screenLinks = useMemo(() => availableScreens(menu), [menu])
  const menuLoaded = menuQuery.data !== undefined

  // Das Menü hängt von den Rechten ab. Ändern sie sich in der laufenden Sitzung, wird es neu
  // geladen; bis die Antwort da ist, gilt das bisherige Menü weiter.
  const permissionsKey = useMemo(() => [...session.permissions].sort().join('\n'), [session.permissions])
  const menuPermissionsKey = useRef(permissionsKey)
  useEffect(() => {
    if (menuPermissionsKey.current !== permissionsKey) {
      menuPermissionsKey.current = permissionsKey
      void queryClient.invalidateQueries({ queryKey: menuQueryKey })
    }
  }, [permissionsKey, queryClient])

  // Gekürzte Texte zeigen beim Darüberfahren den ganzen Text (in allen Masken).
  useEffect(() => installTruncationTitles(), [])

  // Je Benutzer und Firma getrennt, damit eine andere Anmeldung im selben Fenster nichts erbt.
  const storageKey = `helios.tabs:${session.companyId}:${session.userName}`
  const [tabs, setTabs] = useState<TabState>(() => readTabs(storageKey))
  useEffect(() => writeTabs(storageKey, tabs), [storageKey, tabs])

  // Anfragen an die Masken (V-04): je Maske die zuletzt zugestellte. Absichtlich nicht in
  // `sessionStorage`, damit ein Neuladen der Seite keine Anfrage ein zweites Mal ausführt.
  const [requests, setRequests] = useState<ReadonlyMap<string, ScreenRequest>>(() => new Map())
  const lastNonce = useRef(0)

  const [dirtyScreens, setDirtyScreens] = useState<ReadonlySet<string>>(() => new Set())
  const [passwordDialogOpen, setPasswordDialogOpen] = useState(false)
  const [notice, setNotice] = useState<string | null>(null)

  // Titel der Masken, die in diesem Rahmen schon als Registerkarte zu sehen waren.
  const [shownTitles, setShownTitles] = useState<ReadonlyMap<string, string>>(() => new Map())

  // Geöffnet wird nur, was das Menü diesem Benutzer freigibt – auch bei wiederhergestellten
  // Registerkarten. Solange das Menü lädt, ist darum noch keine Maske zu sehen.
  // Gibt das Menü eine Maske nicht mehr frei, die bereits offen ist (Rechte geändert), bleibt ihre
  // Registerkarte stehen und zeigt «Kein Zugriff mehr»: Sie stillschweigend zu schliessen, würfe
  // nicht gespeicherte Eingaben weg.
  const openTabs = useMemo(() => {
    const titles = new Map(screenLinks.map((link) => [link.screenKey, link.title]))
    return tabs.open.flatMap((screenKey) => {
      const title = titles.get(screenKey)
      if (title !== undefined) {
        return [{ screenKey, title, accessible: true }]
      }
      const shownTitle = shownTitles.get(screenKey)
      return shownTitle === undefined ? [] : [{ screenKey, title: shownTitle, accessible: false }]
    })
  }, [screenLinks, tabs.open, shownTitles])
  useEffect(() => {
    setShownTitles((current) => {
      const changed = openTabs.filter((tab) => tab.accessible && current.get(tab.screenKey) !== tab.title)
      if (changed.length === 0) {
        return current
      }
      const next = new Map(current)
      for (const tab of changed) {
        next.set(tab.screenKey, tab.title)
      }
      return next
    })
  }, [openTabs])
  const activeKey = openTabs.some((tab) => tab.screenKey === tabs.active) ? tabs.active : (openTabs.at(-1)?.screenKey ?? null)

  // Öffnet oder aktiviert die Registerkarte einer Maske; mit `request` erhält die Maske zudem eine neue
  // Anfrage. Wie für die Registerkarten oben gilt: nur eine gebaute Maske, die das Menü dem Benutzer
  // freigibt. Sonst ändert sich nichts, und das Ergebnis sagt dem Aufrufer, warum (V-04).
  const openScreen: OpenScreen = useCallback(
    (screenKey: string, request?: Omit<ScreenRequest, 'nonce'>): OpenScreenResult => {
      if (!isScreenAvailable(screenKey)) {
        return 'unknown'
      }
      if (!screenLinks.some((link) => link.screenKey === screenKey)) {
        return 'denied'
      }
      if (request !== undefined) {
        lastNonce.current += 1
        const delivered: ScreenRequest = { ...request, nonce: lastNonce.current }
        setRequests((current) => new Map(current).set(screenKey, delivered))
      }
      setTabs((current) => ({ open: current.open.includes(screenKey) ? current.open : [...current.open, screenKey], active: screenKey }))
      return 'opened'
    },
    [screenLinks],
  )

  /** Verwirft die Anfrage an eine Maske, deren eingehängte Fassung wegfällt. */
  const dropRequest = useCallback((screenKey: string) => {
    setRequests((current) => {
      if (!current.has(screenKey)) {
        return current
      }
      const next = new Map(current)
      next.delete(screenKey)
      return next
    })
  }, [])

  // Gibt das Menü eine offene Maske nicht mehr frei und hält sie nichts Ungespeichertes, wird sie
  // abgebaut (unten); ihre Anfrage verfällt dann. Kehrt der Zugriff zurück, beginnt die Maske ohne sie.
  useEffect(() => {
    for (const tab of openTabs) {
      if (!tab.accessible && !dirtyScreens.has(tab.screenKey)) {
        dropRequest(tab.screenKey)
      }
    }
  }, [openTabs, dirtyScreens, dropRequest])

  const activateTab = (screenKey: string) => setTabs((current) => ({ ...current, active: screenKey }))

  const closeTab = (screenKey: string, title: string) => {
    if (dirtyScreens.has(screenKey) && !window.confirm(`Die Maske «${title}» enthält nicht gespeicherte Änderungen. Trotzdem schliessen?`)) {
      return
    }
    // Aktiv wird die Nachbarin rechts, sonst die links.
    const index = openTabs.findIndex((tab) => tab.screenKey === screenKey)
    const neighbour = openTabs[index + 1] ?? openTabs[index - 1]
    setTabs((current) => ({
      open: current.open.filter((key) => key !== screenKey),
      active: current.active === screenKey || current.active === null ? (neighbour?.screenKey ?? null) : current.active,
    }))
    dropRequest(screenKey)
  }

  const onDirtyChange = useCallback((screenKey: string, dirty: boolean) => {
    setDirtyScreens((current) => {
      if (current.has(screenKey) === dirty) {
        return current
      }
      const next = new Set(current)
      if (dirty) {
        next.add(screenKey)
      } else {
        next.delete(screenKey)
      }
      return next
    })
  }, [])

  /** Fragt nach, bevor alle Masken aufgegeben werden; ohne nicht gespeicherte Änderungen gibt es nichts zu fragen. */
  const confirmLoss = (action: string) => {
    const unsaved = openTabs.filter((tab) => dirtyScreens.has(tab.screenKey)).map((tab) => `«${tab.title}»`)
    return unsaved.length === 0 || window.confirm(`Nicht gespeicherte Änderungen in ${unsaved.join(', ')} gehen verloren. Trotzdem ${action}?`)
  }

  const onSignOut = () => {
    if (!confirmLoss('abmelden')) {
      return
    }
    setNotice(null)
    signOut().catch((failure: unknown) => {
      setNotice(`Die Abmeldung ist fehlgeschlagen: ${failure instanceof Error ? failure.message : String(failure)}`)
    })
  }

  const environmentLabel = (session.environmentLabel ?? '').trim()
  // Das Original färbte sein Fenster auf Testsystemen rot. Hier bleibt die Kopfleiste im Markenton –
  // sie ist das Erkennungszeichen der Anwendung – und trägt ausserhalb des Produktivsystems einen
  // durchgehenden Streifen in der Signalfarbe und das Kennzeichen der Umgebung.
  const nonProduction = environmentLabel !== ''

  return (
    <>
      {/* Gesperrt nimmt der Rahmen weder Maus noch Tastatur an; der Dialog darüber deckt ihn ab. */}
      <div className="flex h-full flex-col bg-canvas" inert={lock !== null}>
        <AppBar signal={nonProduction} className="relative z-20">
          <ProductName />

          {menuLoaded ? (
            <>
              <MenuBar nodes={menu} onOpenScreen={openScreen} />
              <div className="min-w-0 flex-1" />
            </>
          ) : (
            <div className="min-w-0 flex-1 text-header-ink/75">
              {menuQuery.isError ? (
                <span role="alert">
                  Das Menü konnte nicht geladen werden.{' '}
                  <button
                    type="button"
                    className="rounded-sm font-medium text-brand-700 underline underline-offset-2 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-brand-600"
                    onClick={() => void menuQuery.refetch()}
                  >
                    Erneut versuchen
                  </button>
                </span>
              ) : (
                'Menü wird geladen …'
              )}
            </div>
          )}

          {nonProduction && (
            <span
              className="shrink-0 whitespace-nowrap rounded-full bg-signal px-2.5 py-0.5 text-xs font-bold uppercase tracking-wide text-signal-ink"
              title="Dies ist nicht das Produktivsystem."
            >
              {environmentLabel}
            </span>
          )}
          {/* Wird das Fenster eng, kürzen sich Firma und Bereich; das Menü bleibt vollständig. */}
          <span className="min-w-0 max-w-64 truncate text-header-ink/85" title="Firma">
            {session.companyName}
          </span>
          {session.department && (
            <span className="min-w-0 max-w-48 truncate text-header-ink/85" title={`Bereich ${session.department.number}`}>
              {session.department.name || session.department.abbreviation || String(session.department.number)}
            </span>
          )}
          <span aria-hidden="true" className="h-5 w-px shrink-0 bg-header-ink/20" />
          <UserMenu
            displayName={session.displayName || session.userName}
            userName={session.userName}
            roleName={session.roleName}
            onChangePassword={() => setPasswordDialogOpen(true)}
            onSignOut={onSignOut}
          />
        </AppBar>

        {notice && (
          <Banner tone="error" role="alert" action={<BannerAction onClick={() => setNotice(null)}>Schliessen</BannerAction>}>
            <p className="font-medium">{notice}</p>
          </Banner>
        )}

        {openTabs.length > 0 && (
          <div role="tablist" aria-label="Geöffnete Masken" className="flex h-9 shrink-0 items-end gap-0.5 border-b border-line bg-canvas px-2">
            {openTabs.map((tab) => {
              const selected = tab.screenKey === activeKey
              const dirty = dirtyScreens.has(tab.screenKey)
              return (
                <div
                  key={tab.screenKey}
                  role="presentation"
                  // Aktive Karte: Fläche der Maske darunter und Akzentlinie oben (Rand plus innerer Schatten, zusammen 2 px).
                  className={`relative -mb-px flex h-8 min-w-0 items-center rounded-t-control border border-b-0 ${selected ? 'border-line border-t-brand-600 bg-surface text-ink shadow-[inset_0_1px_0_var(--color-brand-600)]' : 'border-transparent text-ink-muted hover:bg-surface-hover hover:text-ink'}`}
                >
                  <button
                    type="button"
                    role="tab"
                    id={`tab-${domId(tab.screenKey)}`}
                    aria-selected={selected}
                    aria-controls={`panel-${domId(tab.screenKey)}`}
                    title={tab.title}
                    onClick={() => activateTab(tab.screenKey)}
                    className="flex h-full min-w-0 items-center gap-1.5 rounded-tl-control pl-3 pr-1.5 font-medium focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-focus"
                  >
                    <span className="truncate">{tab.title}</span>
                    {dirty && (
                      <span className="size-1.5 shrink-0 rounded-full bg-warning" title="Nicht gespeicherte Änderungen">
                        <span className="sr-only"> (nicht gespeicherte Änderungen)</span>
                      </span>
                    )}
                  </button>
                  <button
                    type="button"
                    aria-label={`«${tab.title}» schliessen`}
                    title="Schliessen"
                    onClick={() => closeTab(tab.screenKey, tab.title)}
                    className="mr-1 flex size-6 shrink-0 items-center justify-center rounded-control text-ink-subtle hover:bg-line hover:text-ink focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-focus"
                  >
                    <Icon name="close" size={14} />
                  </button>
                </div>
              )
            })}
          </div>
        )}

        <main className="min-h-0 flex-1">
          {openTabs.map((tab) => {
            const selected = tab.screenKey === activeKey
            return (
              <div
                key={tab.screenKey}
                role="tabpanel"
                id={`panel-${domId(tab.screenKey)}`}
                aria-labelledby={`tab-${domId(tab.screenKey)}`}
                className={selected ? 'h-full' : 'hidden'}
              >
                {!tab.accessible && (
                  <NoAccessNotice title={tab.title} unsaved={dirtyScreens.has(tab.screenKey)} onClose={() => closeTab(tab.screenKey, tab.title)} />
                )}
                {/* Ohne Zugriff bleibt die Maske nur eingehängt (unsichtbar und gesperrt), solange sie nicht gespeicherte
                    Eingaben hält. Sie steht immer an derselben Stelle, damit sie dabei nicht neu aufgebaut wird. */}
                {(tab.accessible || dirtyScreens.has(tab.screenKey)) && (
                  <div className={tab.accessible ? 'h-full' : 'hidden'} inert={!tab.accessible}>
                    {/* Hinter einem Dialog oder der Sperre gilt keine Maske als aktiv, damit Ctrl+S dort nichts speichert. */}
                    <ScreenHost
                      screenKey={tab.screenKey}
                      title={tab.title}
                      active={selected && tab.accessible && !passwordDialogOpen && lock === null}
                      request={requests.get(tab.screenKey)}
                      openScreen={openScreen}
                      onDirtyChange={onDirtyChange}
                      dropRequest={dropRequest}
                    />
                  </div>
                )}
              </div>
            )
          })}
          {openTabs.length === 0 && <StartPage session={session} />}
        </main>

        {passwordDialogOpen && <ChangePasswordDialog onClose={() => setPasswordDialogOpen(false)} />}
      </div>

      {lock === 'relogin' && <ReloginDialog confirmDiscard={() => confirmLoss('als anderer Benutzer anmelden')} />}
      {lock === 'password' && <ChangePasswordDialog forced overlay confirmSignOut={() => confirmLoss('abmelden')} />}
    </>
  )
}

/** Inhalt einer Registerkarte, deren Maske das Menü dem Benutzer nicht mehr freigibt. */
function NoAccessNotice(props: { title: string; unsaved: boolean; onClose: () => void }) {
  return (
    <div className="h-full overflow-auto bg-canvas px-6 py-6">
      <Banner tone="warning" role="alert" card className="max-w-2xl">
        <p className="font-medium">Kein Zugriff mehr</p>
        <p className="mt-1">Die Maske «{props.title}» steht diesem Benutzer nicht mehr zur Verfügung.</p>
        {props.unsaved && (
          <p className="mt-1">
            Sie enthält nicht gespeicherte Eingaben. Diese bleiben erhalten, solange die Registerkarte offen ist, und sind wieder zu sehen, sobald der Zugriff
            zurückkehrt.
          </p>
        )}
        <div className="mt-3">
          <Button onClick={props.onClose}>Registerkarte schliessen</Button>
        </div>
      </Banner>
    </div>
  )
}

/**
 * Hängt eine Maske aus dem Verzeichnis ein, hinter einer eigenen Fehlergrenze: Stürzt die Maske ab,
 * zeigt ihre Registerkarte eine Meldung mit «Maske neu laden»; die übrigen Registerkarten laufen weiter.
 * Reicht der Maske ihre Anfrage und `openScreen` weiter (V-04).
 * Rendert nur neu, wenn sich für die Maske etwas ändert.
 */
const ScreenHost = memo(function ScreenHost(props: {
  screenKey: string
  title: string
  active: boolean
  request: ScreenRequest | undefined
  openScreen: OpenScreen
  onDirtyChange: (screenKey: string, dirty: boolean) => void
  dropRequest: (screenKey: string) => void
}) {
  const { screenKey, title, active, request, openScreen, onDirtyChange, dropRequest } = props
  const reportDirty = useCallback((dirty: boolean) => onDirtyChange(screenKey, dirty), [onDirtyChange, screenKey])
  // Nach einem Absturz beginnt die Maske ohne ihre bisherige Anfrage: Hätte gerade diese den Fehler
  // ausgelöst, stürzte die Maske sonst bei jedem «Maske neu laden» erneut ab.
  const onCrash = useCallback(() => {
    reportDirty(false)
    dropRequest(screenKey)
  }, [reportDirty, dropRequest, screenKey])
  // Jeder Neuaufbau nach einem Absturz ist ein neuer Versuch mit frischem Zustand.
  const [attempt, setAttempt] = useState(0)
  const Component = getScreen(screenKey)?.component
  if (!Component) {
    return null
  }
  return (
    <ScreenErrorBoundary key={attempt} title={title} onCrash={onCrash} onReload={() => setAttempt((current) => current + 1)}>
      <Component active={active} onDirtyChange={reportDirty} request={request} openScreen={openScreen} />
    </ScreenErrorBoundary>
  )
})
