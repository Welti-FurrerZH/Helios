import { type KeyboardEvent, useEffect, useId, useRef, useState } from 'react'
import { Icon, ToolbarButton } from '../../../components/ui'
import { type LocationKind, locationKindNames, locationKinds } from './warehouseTypes'

// Menü «Neu» mit den sechs Arten in der Reihenfolge des Original (XW:1076-1132). Gesperrt ist eine
// Art, die unter dem gewählten Ort nicht stehen darf (R-L01); Container und Liftvan gehen immer
// (ohne passenden Ort «nicht im Lager»). Bedienung wie das Menü «Optionen» der Disposition.

const itemClass =
  'flex w-full items-center gap-2 rounded-control px-2.5 py-1.5 text-left text-sm text-ink hover:bg-surface-hover focus-visible:bg-brand-50 focus-visible:outline-none disabled:cursor-not-allowed disabled:bg-transparent disabled:text-ink-disabled'

export interface NewLocationMenuProps {
  disabled: boolean
  isAllowed: (kind: LocationKind) => boolean
  onSelect: (kind: LocationKind) => void
}

export function NewLocationMenu({ disabled, isAllowed, onSelect }: NewLocationMenuProps) {
  const [open, setOpen] = useState(false)
  const rootRef = useRef<HTMLDivElement | null>(null)
  const menuId = useId()

  useEffect(() => {
    if (!open) {
      return undefined
    }
    const onPointerDown = (event: PointerEvent) => {
      if (rootRef.current !== null && event.target instanceof Node && !rootRef.current.contains(event.target)) {
        setOpen(false)
      }
    }
    document.addEventListener('pointerdown', onPointerDown, true)
    rootRef.current?.querySelector<HTMLButtonElement>('[role="menuitem"]:not(:disabled)')?.focus()
    return () => document.removeEventListener('pointerdown', onPointerDown, true)
  }, [open])

  const close = (returnFocus: boolean) => {
    setOpen(false)
    if (returnFocus) {
      rootRef.current?.querySelector<HTMLButtonElement>(':scope > button')?.focus()
    }
  }

  const onMenuKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const entries = Array.from(event.currentTarget.querySelectorAll<HTMLButtonElement>('[role="menuitem"]:not(:disabled)'))
    const position = entries.findIndex((entry) => entry === document.activeElement)
    let target: HTMLButtonElement | undefined
    if (event.key === 'ArrowDown') {
      target = entries[(position + 1) % entries.length]
    } else if (event.key === 'ArrowUp') {
      target = entries[position <= 0 ? entries.length - 1 : position - 1]
    } else if (event.key === 'Home') {
      target = entries[0]
    } else if (event.key === 'End') {
      target = entries[entries.length - 1]
    } else if (event.key === 'Escape') {
      event.stopPropagation()
      close(true)
      return
    } else if (event.key === 'Tab') {
      close(false)
      return
    } else {
      return
    }
    event.preventDefault()
    target?.focus()
  }

  return (
    <div ref={rootRef} className="relative">
      <ToolbarButton
        icon="plus"
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? menuId : undefined}
        disabled={disabled}
        onClick={() => setOpen((current) => !current)}
        onKeyDown={(event) => {
          if (event.key === 'ArrowDown' && !open) {
            event.preventDefault()
            setOpen(true)
          }
        }}
      >
        Neu
        <Icon name="chevronDown" size={14} />
      </ToolbarButton>
      {open && (
        <div
          id={menuId}
          role="menu"
          aria-label="Neu"
          onKeyDown={onMenuKeyDown}
          className="absolute left-0 top-full z-40 mt-1 w-60 rounded-card border border-line bg-surface-raised p-1 shadow-overlay"
        >
          {locationKinds.map((kind) => (
            <button
              key={kind}
              type="button"
              role="menuitem"
              disabled={!isAllowed(kind)}
              className={itemClass}
              onClick={() => {
                close(true)
                onSelect(kind)
              }}
            >
              {locationKindNames[kind]}
            </button>
          ))}
        </div>
      )}
    </div>
  )
}
