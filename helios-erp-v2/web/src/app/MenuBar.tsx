import { type KeyboardEvent, useEffect, useRef, useState } from 'react'
import { Badge, Icon } from '../components/ui'
import { kindOf, type MenuItemKind } from './menuModel'
import type { MenuNode } from './navigationApi'

// Hauptmenü in der Kopfzeile (Original: Menüleiste des Hauptfensters).
// Oberste Einträge öffnen ein Menü nach unten, Untermenüs klappen seitlich auf.
//
// Welche Menüs offen sind, beschreibt `openPath`: der Pfad (Indizes je Ebene) zum tiefsten
// Eintrag, dessen Untermenü offen ist; leer = alles zu. Jeder Eintrag trägt seinen Pfad in
// `data-menu-path`, jede Liste den Pfad ihres Elterneintrags in `data-menu-list` – darüber
// findet die Tastatursteuerung Nachbarn und setzt den Fokus.

type Path = readonly number[]

const pathId = (path: Path) => path.join('.')
const startsWith = (path: Path, prefix: Path) => prefix.every((value, index) => path[index] === value)

type FocusRequest = { kind: 'item'; path: string } | { kind: 'first' | 'last'; list: string }

interface MenuListProps {
  label: string
  nodes: MenuNode[]
  parentPath: Path
  openPath: Path
  flyout: boolean
  onHover: (path: Path, kind: MenuItemKind) => void
  onActivate: (path: Path, node: MenuNode, kind: MenuItemKind, viaKeyboard: boolean) => void
}

export function MenuBar({ nodes, onOpenScreen }: { nodes: MenuNode[]; onOpenScreen: (screenKey: string) => void }) {
  const [openPath, setOpenPath] = useState<Path>([])
  const barRef = useRef<HTMLElement>(null)
  const focusRequest = useRef<FocusRequest | null>(null)
  const hoverTimer = useRef<number | undefined>(undefined)
  const isOpen = openPath.length > 0

  /** Die wählbaren Einträge einer Liste, in Anzeigereihenfolge. */
  const itemsOf = (list: string) =>
    Array.from(barRef.current?.querySelectorAll<HTMLButtonElement>(`[data-menu-list="${list}"] > li > button:not(:disabled)`) ?? [])

  // Fokuswünsche erfüllen, sobald das betreffende Menü gerendert ist.
  useEffect(() => {
    const request = focusRequest.current
    if (!request) {
      return
    }
    focusRequest.current = null
    if (request.kind === 'item') {
      barRef.current?.querySelector<HTMLButtonElement>(`[data-menu-path="${request.path}"]`)?.focus()
    } else {
      const items = itemsOf(request.list)
      const target = request.kind === 'first' ? items[0] : items.at(-1)
      target?.focus()
    }
  })

  // Klick ausserhalb schliesst das Menü.
  useEffect(() => {
    if (!isOpen) {
      return undefined
    }
    const onPointerDown = (event: PointerEvent) => {
      if (event.target instanceof Node && !barRef.current?.contains(event.target)) {
        setOpenPath([])
      }
    }
    document.addEventListener('pointerdown', onPointerDown)
    return () => document.removeEventListener('pointerdown', onPointerDown)
  }, [isOpen])

  useEffect(() => () => window.clearTimeout(hoverTimer.current), [])

  const closeAll = () => {
    window.clearTimeout(hoverTimer.current)
    setOpenPath([])
  }

  const onActivate = (path: Path, node: MenuNode, kind: MenuItemKind, viaKeyboard: boolean) => {
    window.clearTimeout(hoverTimer.current)
    if (kind === 'submenu') {
      // Ein zweiter Mausklick auf den obersten Eintrag schliesst das Menü wieder.
      if (path.length === 1 && !viaKeyboard && startsWith(openPath, path)) {
        setOpenPath([])
        return
      }
      setOpenPath(path)
      if (viaKeyboard) {
        focusRequest.current = { kind: 'first', list: pathId(path) }
      }
      return
    }
    if (kind === 'screen' && node.screenKey !== null) {
      setOpenPath([])
      onOpenScreen(node.screenKey)
    }
  }

  // Mit der Maus: Ist ein Menü offen, folgen die Menüs dem Zeiger.
  const onHover = (path: Path, kind: MenuItemKind) => {
    if (!isOpen) {
      return
    }
    window.clearTimeout(hoverTimer.current)
    if (path.length === 1) {
      if (kind === 'submenu') {
        setOpenPath(path)
      }
      return
    }
    // Kurz verzögert, damit der schräge Weg in ein Untermenü es nicht gleich wieder schliesst.
    const next = kind === 'submenu' ? path : path.slice(0, -1)
    // Wurde das Menü inzwischen geschlossen, bleibt es zu.
    hoverTimer.current = window.setTimeout(
      () => setOpenPath((current) => (current.length === 0 || pathId(current) === pathId(next) ? current : next)),
      120,
    )
  }

  const onKeyDown = (event: KeyboardEvent<HTMLElement>) => {
    if (event.key === 'Escape') {
      if (isOpen) {
        event.preventDefault()
        focusRequest.current = { kind: 'item', path: String(openPath[0]) }
        closeAll()
      }
      return
    }
    if (event.key === 'Tab') {
      if (isOpen) {
        closeAll()
      }
      return
    }

    const button = event.target instanceof Element ? event.target.closest<HTMLButtonElement>('button[data-menu-path]') : null
    const ownPath = button?.dataset.menuPath
    if (!button || ownPath === undefined) {
      return
    }
    const path = ownPath.split('.').map(Number)
    const parentList = pathId(path.slice(0, -1))
    const isTop = path.length === 1
    const hasSubmenu = button.getAttribute('aria-haspopup') === 'menu'

    /** Zum nächsten oder vorherigen Eintrag derselben Liste, am Ende umlaufend. */
    const step = (delta: 1 | -1) => {
      const items = itemsOf(parentList)
      const index = items.indexOf(button)
      items[(index + delta + items.length) % items.length]?.focus()
    }

    /** Das eigene Untermenü öffnen und dessen ersten oder letzten Eintrag fokussieren. */
    const openOwn = (edge: 'first' | 'last') => {
      window.clearTimeout(hoverTimer.current)
      setOpenPath(path)
      focusRequest.current = { kind: edge, list: ownPath }
    }

    /** Zum benachbarten obersten Eintrag; war ein Menü offen, öffnet sich auch dort das Menü. */
    const switchTop = (delta: 1 | -1) => {
      const tops = itemsOf('')
      const index = tops.findIndex((entry) => entry.dataset.menuPath === String(path[0]))
      const next = tops[(index + delta + tops.length) % tops.length]
      const nextPath = next?.dataset.menuPath
      if (!next || nextPath === undefined) {
        return
      }
      window.clearTimeout(hoverTimer.current)
      if (isOpen && next.getAttribute('aria-haspopup') === 'menu') {
        setOpenPath([Number(nextPath)])
        focusRequest.current = { kind: 'first', list: nextPath }
      } else {
        setOpenPath([])
        next.focus()
      }
    }

    let handled = true
    switch (event.key) {
      case 'ArrowRight':
        if (!isTop && hasSubmenu) {
          openOwn('first')
        } else {
          switchTop(1)
        }
        break
      case 'ArrowLeft':
        if (path.length > 2) {
          // Untermenü schliessen, zurück zum Eintrag, der es geöffnet hat.
          window.clearTimeout(hoverTimer.current)
          setOpenPath(path.slice(0, -2))
          focusRequest.current = { kind: 'item', path: parentList }
        } else {
          switchTop(-1)
        }
        break
      case 'ArrowDown':
        if (!isTop) {
          step(1)
        } else if (hasSubmenu) {
          openOwn('first')
        } else {
          handled = false
        }
        break
      case 'ArrowUp':
        if (!isTop) {
          step(-1)
        } else if (hasSubmenu) {
          openOwn('last')
        } else {
          handled = false
        }
        break
      case 'Home':
        if (isTop) {
          handled = false
        } else {
          itemsOf(parentList)[0]?.focus()
        }
        break
      case 'End':
        if (isTop) {
          handled = false
        } else {
          itemsOf(parentList).at(-1)?.focus()
        }
        break
      default:
        handled = false
    }
    if (handled) {
      event.preventDefault()
    }
  }

  return (
    <nav ref={barRef} aria-label="Hauptmenü" className="shrink-0 self-stretch" onKeyDown={onKeyDown}>
      <ul role="menubar" data-menu-list="" className="flex h-full items-stretch gap-0.5">
        {nodes.map((node, index) => {
          if (node.separator) {
            return <li key={index} role="separator" className="mx-1.5 my-3.5 w-px bg-header-ink/15" />
          }
          const kind = kindOf(node)
          const path = [index]
          const expanded = kind === 'submenu' && openPath[0] === index
          return (
            <li key={index} role="none" className="relative flex items-center" onMouseEnter={() => onHover(path, kind)}>
              <button
                type="button"
                role="menuitem"
                data-menu-path={pathId(path)}
                aria-haspopup={kind === 'submenu' ? 'menu' : undefined}
                aria-expanded={kind === 'submenu' ? expanded : undefined}
                disabled={kind === 'disabled' || kind === 'pending'}
                onClick={(event) => onActivate(path, node, kind, event.detail === 0)}
                className="flex h-8 items-center gap-1.5 whitespace-nowrap rounded-control px-2.5 font-medium text-header-ink/85 transition-colors hover:bg-brand-50 hover:text-brand-700 focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-brand-600 disabled:cursor-default disabled:font-normal disabled:text-header-ink/45 disabled:hover:bg-transparent aria-expanded:bg-brand-100 aria-expanded:text-brand-700"
              >
                {node.title}
                {kind === 'pending' && <span className="rounded-full bg-header-ink/10 px-1.5 text-[11px]">folgt</span>}
              </button>
              {expanded && (
                <MenuList label={node.title} nodes={node.children} parentPath={path} openPath={openPath} flyout={false} onHover={onHover} onActivate={onActivate} />
              )}
            </li>
          )
        })}
      </ul>
    </nav>
  )
}

function MenuList({ label, nodes, parentPath, openPath, flyout, onHover, onActivate }: MenuListProps) {
  return (
    <ul
      role="menu"
      aria-label={label}
      data-menu-list={pathId(parentPath)}
      // Schwebende Fläche mit Schatten. Ein Untermenü schliesst seitlich an seinen Eintrag an:
      // 5 px nach oben und 6 px nach rechts gleichen Innenabstand und Rand des Elternmenüs aus.
      className={`absolute z-30 min-w-56 rounded-card border border-line bg-surface-raised p-1 text-ink shadow-overlay ${flyout ? 'left-full top-0 -mt-[5px] ml-1.5' : 'left-0 top-full mt-1'}`}
    >
      {nodes.map((node, index) => {
        if (node.separator) {
          return <li key={index} role="separator" className="-mx-1 my-1 border-t border-line" />
        }
        const kind = kindOf(node)
        const path = [...parentPath, index]
        const expanded = kind === 'submenu' && startsWith(openPath, path)
        return (
          <li key={index} role="none" className="relative" onMouseEnter={() => onHover(path, kind)}>
            <button
              type="button"
              role="menuitem"
              // Innerhalb der Menüs bewegt man sich mit den Pfeiltasten; Tab verlässt das Menü.
              tabIndex={-1}
              data-menu-path={pathId(path)}
              aria-haspopup={kind === 'submenu' ? 'menu' : undefined}
              aria-expanded={kind === 'submenu' ? expanded : undefined}
              disabled={kind === 'disabled' || kind === 'pending'}
              onClick={(event) => onActivate(path, node, kind, event.detail === 0)}
              className={`flex w-full items-center gap-4 whitespace-nowrap rounded-control px-2.5 py-1.5 text-left hover:bg-surface-hover focus-visible:bg-brand-50 focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-focus disabled:cursor-default disabled:text-ink-disabled disabled:hover:bg-transparent ${expanded ? 'bg-surface-hover' : ''}`}
            >
              <span className="flex-1">{node.title}</span>
              {kind === 'pending' && <Badge>folgt</Badge>}
              {kind === 'submenu' && <Icon name="chevronRight" size={14} className="text-ink-subtle" />}
            </button>
            {expanded && <MenuList label={node.title} nodes={node.children} parentPath={path} openPath={openPath} flyout onHover={onHover} onActivate={onActivate} />}
          </li>
        )
      })}
    </ul>
  )
}
