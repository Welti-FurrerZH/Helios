import type { ReactNode } from 'react'
import { Button } from './Button'
import { cx } from './cx'
import { Icon } from './icons'

export interface PagerProps {
  /** Gezeigte Seite, ab 1. */
  page: number
  totalPages: number
  onPrevious: () => void
  onNext: () => void
  /** Sperrt beide Schaltflächen, solange eine Seite geladen wird. */
  busy?: boolean
  /** Text zwischen den Schaltflächen; ohne Angabe «Seite 2 von 7». `null` blendet ihn aus. */
  label?: ReactNode
  className?: string
}

/**
 * Blättern: «Zurück», Zähler, «Weiter». Auf der ersten Seite ist «Zurück» gesperrt, auf der
 * letzten «Weiter». Die Maske behält ihre Seitenzahl und ihre Abfrage; der Baustein meldet nur die Klicks.
 */
export function Pager({ page, totalPages, onPrevious, onNext, busy = false, label, className }: PagerProps) {
  const pages = Math.max(1, totalPages)
  const shown = Math.min(Math.max(1, page), pages)
  return (
    <div className={cx('flex items-center gap-2 text-xs text-ink-muted', className)}>
      <Button size="sm" icon="chevronLeft" disabled={page <= 1 || busy} onClick={onPrevious}>
        Zurück
      </Button>
      {label !== null && (
        <span className="tabular-nums">
          {label ?? (
            <>
              Seite {shown} von {pages}
            </>
          )}
        </span>
      )}
      <Button size="sm" disabled={page >= pages || busy} onClick={onNext}>
        Weiter
        <Icon name="chevronRight" size={14} />
      </Button>
    </div>
  )
}
