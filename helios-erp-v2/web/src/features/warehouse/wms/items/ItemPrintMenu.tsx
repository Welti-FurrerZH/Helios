import { type JSX, useEffect, useId, useRef, useState } from 'react'
import { ToolbarButton } from '../../../../components/ui'
import { InfoSheetDialog } from './InfoSheetDialog'

// «Drucken ▾» der Maske «Kundenartikel» (Original Dialog «Artikel Liste wählen», `RPW/dlgItemSelectPrintlist.cs:57-69`;
// WR-M19): «Artikelinfoblatt» und «Seriennummer-Etiketten», die zwei Einträge, die XS:Lager anbietet und nutzt.
// Das Artikelnummer-Etikett ist im Original programmiert, aber nicht wählbar (FW-02); es entfällt (C-097, wie der
// Druck von OD, `WmsPrintContracts.cs:9-12`). «PNG zu Jpg» entfällt (W-WM-02). Ausgabe als PDF (WR-M64).

export interface ItemPrintMenuProps {
  clientId: string | null
  /** Der gewählte Artikel. */
  item: { id: string; number: string; name: string } | null
  /** «Seriennummer-Etiketten»: in den Reiter «Artikel Seriennummern» wechseln (dort markieren und drucken). */
  onSerialLabels: () => void
  /** Zählt bei jedem Ctrl+P hoch: öffnet das Menü. */
  openRequest: number
}

type Open = 'none' | 'menu' | 'infoSheet'

export function ItemPrintMenu({ clientId, item, onSerialLabels, openRequest }: ItemPrintMenuProps): JSX.Element {
  const [open, setOpen] = useState<Open>('none')
  const menuId = useId()
  const box = useRef<HTMLDivElement>(null)
  const [seenRequest, setSeenRequest] = useState(openRequest)
  if (seenRequest !== openRequest) {
    setSeenRequest(openRequest)
    if (clientId !== null) {
      setOpen('menu')
    }
  }

  // Ein Klick ausserhalb oder Escape schliesst das Menü.
  useEffect(() => {
    if (open !== 'menu') {
      return
    }
    const onPointer = (event: PointerEvent) => {
      if (box.current !== null && !box.current.contains(event.target as Node)) {
        setOpen('none')
      }
    }
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setOpen('none')
      }
    }
    window.addEventListener('pointerdown', onPointer)
    window.addEventListener('keydown', onKey)
    return () => {
      window.removeEventListener('pointerdown', onPointer)
      window.removeEventListener('keydown', onKey)
    }
  }, [open])

  const entry = 'block w-full px-3 py-1.5 text-left text-sm text-ink hover:bg-surface-hover focus-visible:bg-surface-hover focus-visible:outline-none'

  return (
    <div ref={box} className="relative">
      <ToolbarButton
        icon="print"
        aria-haspopup="menu"
        aria-expanded={open === 'menu'}
        aria-controls={menuId}
        title="Drucken (Ctrl+P)"
        disabled={clientId === null}
        onClick={() => setOpen(open === 'menu' ? 'none' : 'menu')}
      >
        Drucken ▾
      </ToolbarButton>
      {open === 'menu' && (
        <div id={menuId} role="menu" className="absolute left-0 top-full z-30 mt-1 w-60 rounded-card border border-line bg-surface-raised py-1 shadow-dialog">
          <button type="button" role="menuitem" autoFocus className={entry} onClick={() => setOpen('infoSheet')}>
            Artikelinfoblatt …
          </button>
          <button
            type="button"
            role="menuitem"
            className={entry}
            onClick={() => {
              setOpen('none')
              onSerialLabels()
            }}
          >
            Seriennummer-Etiketten
          </button>
        </div>
      )}
      {open === 'infoSheet' && clientId !== null && <InfoSheetDialog clientId={clientId} item={item} onClose={() => setOpen('none')} />}
    </div>
  )
}
