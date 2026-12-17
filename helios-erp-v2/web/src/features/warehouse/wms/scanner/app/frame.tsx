import { createContext, type ReactNode, useContext, useEffect, useRef } from 'react'
import { AppBar, Banner, cx, Icon, ProductName } from '../../../../../components/ui'
import { type ScannerMenuEntry, type ScannerPageKey } from './scannerLogic'
import { IconButton } from './ui'

// Rahmen der Scanner-App (Entwurf «Scanner-App» 8.5): Kopfzeile mit Seitentitel, Benutzername und Band der Umgebung
// (WR-S53), Seitenleiste wie heute, untere Leiste mit den Knöpfen der Seite in der heutigen Reihenfolge.

export interface ScannerFrame {
  displayName: string
  /** Band der Umgebung (z. B. «Test»); leer in der Produktion. */
  environmentLabel: string
  permissions: readonly string[]
  can: (permission: string) => boolean
  openMenu: () => void
  /** Seitenwechsel: Anlass für die Prüfung der Version (WR-S52). */
  pageChanged: () => void
  /** «Neue Version wird geladen». */
  reloading: boolean
}

const FrameContext = createContext<ScannerFrame | null>(null)

export const FrameProvider = FrameContext.Provider

export function useFrame(): ScannerFrame {
  const frame = useContext(FrameContext)
  if (!frame) {
    throw new Error('useFrame braucht den Rahmen der Scanner-App.')
  }
  return frame
}

/** Band der Umgebung in der Kopfzeile wie am Arbeitsplatz (`app/Shell.tsx`). */
export function EnvironmentBand({ label }: { label: string }) {
  if (label.trim() === '') {
    return null
  }
  return (
    <span
      className="shrink-0 whitespace-nowrap rounded-full bg-signal px-2 py-0.5 text-xs font-bold uppercase tracking-wide text-signal-ink"
      title="Dies ist nicht das Produktivsystem."
    >
      {label}
    </span>
  )
}

export interface ScannerScreenProps {
  title: string
  /** Unterseite (Positionen, Seriennummern, Artikeldetail): Pfeil zurück statt Menü. */
  onBack?: () => void
  /** Knöpfe der unteren Leiste in der heutigen Reihenfolge. */
  actions?: ReactNode
  children: ReactNode
}

/** Eine Seite der App mit Kopfzeile, Inhalt (rollt) und unterer Leiste. */
export function ScannerScreen({ title, onBack, actions, children }: ScannerScreenProps) {
  const frame = useFrame()
  const pageChanged = useRef(frame.pageChanged)

  useEffect(() => {
    pageChanged.current = frame.pageChanged
  }, [frame.pageChanged])

  useEffect(() => {
    pageChanged.current()
  }, [title])

  const environment = frame.environmentLabel.trim()
  return (
    <div className="flex h-full flex-col bg-canvas">
      <AppBar signal={environment !== ''}>
        {onBack ? (
          <IconButton icon="arrowLeft" label="Zurück" className="-ml-3" onClick={onBack} />
        ) : (
          <IconButton icon="menu" iconSize={22} label="Menü" className="-ml-3" onClick={frame.openMenu} />
        )}
        <h1 className="min-w-0 flex-1 truncate text-base font-semibold">{title}</h1>
        <EnvironmentBand label={environment} />
        <span className="max-w-[35%] truncate text-xs text-header-ink/85" title="Angemeldet">
          {frame.displayName}
        </span>
      </AppBar>
      {frame.reloading && (
        <Banner tone="info" role="status">
          <p className="font-medium">Neue Version wird geladen</p>
        </Banner>
      )}
      <main className="flex min-h-0 flex-1 flex-col overflow-y-auto">{children}</main>
      {actions && <footer className="flex shrink-0 gap-2 border-t border-line bg-surface p-2">{actions}</footer>}
    </div>
  )
}

export interface SideMenuProps {
  entries: readonly ScannerMenuEntry[]
  current: ScannerPageKey | null
  displayName: string
  personnelNumber: number | null
  deviceName: string
  /** «PIN ändern» nur in einer Gerätesitzung. */
  canChangePin: boolean
  onSelect: (key: ScannerPageKey) => void
  onChangePin: () => void
  onSignOut: () => void
  onClose: () => void
}

/** Seitenleiste wie heute (`APP/AppShell.cs`): Aufträge … Lagerinformation, neu «PIN ändern», «Abmelden». */
export function SideMenu({ entries, current, displayName, personnelNumber, deviceName, canChangePin, onSelect, onChangePin, onSignOut, onClose }: SideMenuProps) {
  const first = useRef<HTMLButtonElement>(null)
  const close = useRef(onClose)

  useEffect(() => {
    close.current = onClose
  }, [onClose])

  useEffect(() => {
    first.current?.focus()
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        event.preventDefault()
        close.current()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [])

  const entryClass = (selected: boolean) =>
    cx(
      'flex min-h-12 w-full items-center gap-3 border-l-4 px-4 text-left text-base transition-colors focus-visible:outline-2 focus-visible:outline-offset-[-2px] focus-visible:outline-focus',
      selected ? 'border-brand-600 bg-brand-50 font-semibold text-brand-700' : 'border-transparent text-ink hover:bg-surface-hover',
    )

  return (
    <div className="fixed inset-0 z-40 flex">
      <nav aria-label="Menü" className="flex w-72 max-w-[85vw] flex-col bg-surface shadow-dialog">
        <div className="border-b border-line px-4 py-3">
          <ProductName />
          <p className="mt-2 truncate text-sm font-semibold text-ink">{displayName}</p>
          <p className="truncate text-xs text-ink-muted">
            {personnelNumber !== null && `Personal-Nr. ${personnelNumber}`}
            {personnelNumber !== null && deviceName && ' · '}
            {deviceName && `Gerät ${deviceName}`}
          </p>
        </div>
        <ul className="flex-1 overflow-y-auto py-1">
          {entries.map((entry, index) => (
            <li key={entry.key}>
              <button
                ref={index === 0 ? first : undefined}
                type="button"
                aria-current={entry.key === current ? 'page' : undefined}
                className={entryClass(entry.key === current)}
                onClick={() => onSelect(entry.key)}
              >
                {entry.title}
              </button>
            </li>
          ))}
        </ul>
        <div className="border-t border-line py-1">
          {canChangePin && (
            <button type="button" className={entryClass(false)} onClick={onChangePin}>
              <Icon name="key" />
              PIN ändern
            </button>
          )}
          <button type="button" className={entryClass(false)} onClick={onSignOut}>
            <Icon name="signOut" />
            Abmelden
          </button>
        </div>
      </nav>
      <button type="button" aria-label="Menü schliessen" className="flex-1 cursor-default bg-scrim" onClick={onClose} />
    </div>
  )
}
