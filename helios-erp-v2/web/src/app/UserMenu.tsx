import { type KeyboardEvent, useEffect, useId, useRef, useState } from 'react'
import { Icon } from '../components/ui'

// Kleines Menü am Benutzernamen rechts in der Kopfleiste: «Passwort ändern», «Abmelden».
// Vor dem Namen steht ein Kreis mit den Initialen.

/** Initialen für den Kreis: erster Buchstabe des ersten und des letzten Worts des Namens. */
function initialsOf(name: string): string {
  const words = name.trim().split(/\s+/).filter((word) => word !== '')
  const first = Array.from(words[0] ?? '')[0] ?? ''
  const last = words.length > 1 ? (Array.from(words.at(-1) ?? '')[0] ?? '') : ''
  return (first + last).toUpperCase()
}

interface UserMenuProps {
  displayName: string
  userName: string
  roleName: string
  onChangePassword: () => void
  onSignOut: () => void
}

export function UserMenu({ displayName, userName, roleName, onChangePassword, onSignOut }: UserMenuProps) {
  const [open, setOpen] = useState(false)
  const rootRef = useRef<HTMLDivElement>(null)
  const buttonRef = useRef<HTMLButtonElement>(null)
  const focusFirst = useRef(false)
  const menuId = useId()

  const items = () => Array.from(rootRef.current?.querySelectorAll<HTMLButtonElement>('[role="menuitem"]') ?? [])

  // Nach dem Öffnen per Tastatur steht der Fokus auf dem ersten Eintrag.
  useEffect(() => {
    if (open && focusFirst.current) {
      focusFirst.current = false
      items()[0]?.focus()
    }
  }, [open])

  // Klick ausserhalb schliesst das Menü.
  useEffect(() => {
    if (!open) {
      return undefined
    }
    const onPointerDown = (event: PointerEvent) => {
      if (event.target instanceof Node && !rootRef.current?.contains(event.target)) {
        setOpen(false)
      }
    }
    document.addEventListener('pointerdown', onPointerDown)
    return () => document.removeEventListener('pointerdown', onPointerDown)
  }, [open])

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.key === 'Escape') {
      if (open) {
        event.preventDefault()
        setOpen(false)
        buttonRef.current?.focus()
      }
      return
    }
    if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') {
      return
    }
    event.preventDefault()
    if (!open) {
      focusFirst.current = true
      setOpen(true)
      return
    }
    const list = items()
    const index = list.findIndex((item) => item === document.activeElement)
    const delta = event.key === 'ArrowDown' ? 1 : -1
    const next = index === -1 ? (delta === 1 ? 0 : list.length - 1) : (index + delta + list.length) % list.length
    list[next]?.focus()
  }

  const choose = (action: () => void) => {
    // Der Fokus geht zurück auf die Schaltfläche des Menüs: Der gewählte Eintrag verschwindet gleich,
    // und ein Dialog, den er öffnet, gibt den Fokus nach dem Schliessen dorthin zurück.
    buttonRef.current?.focus()
    setOpen(false)
    action()
  }

  const itemClass =
    'flex w-full items-center gap-2.5 whitespace-nowrap rounded-control px-2.5 py-1.5 text-left hover:bg-surface-hover focus-visible:bg-brand-50 focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-focus'
  const initials = initialsOf(displayName)

  return (
    <div
      ref={rootRef}
      // Wird das Fenster eng, kürzt sich der Name; der Kreis mit den Initialen bleibt.
      className="relative min-w-0"
      onKeyDown={onKeyDown}
      onBlur={(event) => {
        // Der Fokus wandert aus dem Menü hinaus (Tab): schliessen.
        if (event.relatedTarget instanceof Node && !rootRef.current?.contains(event.relatedTarget)) {
          setOpen(false)
        }
      }}
    >
      <button
        ref={buttonRef}
        type="button"
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? menuId : undefined}
        title={`Angemeldet als ${userName}`}
        onClick={(event) => {
          focusFirst.current = !open && event.detail === 0
          setOpen(!open)
        }}
        className="flex h-9 max-w-full min-w-0 items-center gap-2 overflow-hidden whitespace-nowrap rounded-control pl-1 pr-2 transition-colors hover:bg-surface-hover focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-brand-600 aria-expanded:bg-surface-hover"
      >
        <span aria-hidden="true" className="flex size-7 shrink-0 items-center justify-center rounded-full bg-brand-100 text-xs font-semibold text-brand-700">
          {initials !== '' ? initials : <Icon name="user" size={14} />}
        </span>
        <span className="max-w-48 truncate">{displayName}</span>
        <Icon name="chevronDown" size={14} className="text-header-ink/60" />
      </button>
      {open && (
        <div
          id={menuId}
          role="menu"
          aria-label="Benutzer"
          className="absolute right-0 top-full z-30 mt-2.5 min-w-52 rounded-card border border-line bg-surface-raised p-1 text-ink shadow-overlay"
        >
          <p className="-mx-1 mb-1 border-b border-line px-3.5 pb-2 pt-1.5 text-xs text-ink-subtle">
            {userName} · {roleName}
          </p>
          <button type="button" role="menuitem" className={itemClass} onClick={() => choose(onChangePassword)}>
            <Icon name="key" className="text-ink-subtle" />
            Passwort ändern
          </button>
          <button type="button" role="menuitem" className={itemClass} onClick={() => choose(onSignOut)}>
            <Icon name="signOut" className="text-ink-subtle" />
            Abmelden
          </button>
        </div>
      )}
    </div>
  )
}
