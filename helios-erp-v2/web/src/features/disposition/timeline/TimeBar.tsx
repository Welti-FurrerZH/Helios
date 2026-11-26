import type { MouseEvent, PointerEvent, ReactNode } from 'react'
import { cx } from '../../../components/ui'
import { dayWidthOf, type MinuteWindow, minutesToX, type TimeScale, windowOf } from './timeMath'

/** Schraffur für Wünsche und Vorläufiges: aus der Linienfarbe der Gestaltungsgrundlage, keine eigene Farbe. */
export const hatchClass = '[background-image:repeating-linear-gradient(135deg,transparent_0,transparent_4px,var(--color-line-strong)_4px,var(--color-line-strong)_6px)]'

export interface TimeBarProps {
  /** Zeit «von» und «bis» der API («HH:mm:ss»). Ohne beide gilt der ganze Tag. */
  from: string | null
  to: string | null
  scale: TimeScale
  /** Klassen für Fläche, Rand und Schrift (aus der Farbtafel der Maske). */
  tone: string
  label?: ReactNode
  /** Schraffiert (Wunsch). */
  hatched?: boolean
  title?: string
  onPointerDown?: (event: PointerEvent<HTMLDivElement>) => void
  onClick?: (event: MouseEvent<HTMLDivElement>) => void
  onDoubleClick?: (event: MouseEvent<HTMLDivElement>) => void
  /** Statt `from`/`to`: das Fenster in Minuten (z. B. die Vorschau beim Ziehen). */
  window?: MinuteWindow
  /** Tag in einer Achse über mehrere Tage, ab 0. */
  dayIndex?: number
  /** Spur und Anzahl Spuren bei Überlappung in der Zeile. */
  lane?: number
  lanes?: number
  /** Höhe der Zeile in Pixeln (Vorgabe 24). */
  rowHeight?: number
  selected?: boolean
  /** Beginn des Dehnens an einem Ende; gibt es die Angabe, trägt der Balken zwei Griffe. */
  onResizeStart?: (edge: 'start' | 'end', event: PointerEvent<HTMLSpanElement>) => void
  className?: string
  children?: ReactNode
}

/** Balken auf der Zeitachse: liegt in der Zeitspalte seiner Zeile (die `position: relative` trägt). */
export function TimeBar({
  from,
  to,
  scale,
  tone,
  label,
  hatched = false,
  title,
  onPointerDown,
  onClick,
  onDoubleClick,
  window: given,
  dayIndex = 0,
  lane = 0,
  lanes = 1,
  rowHeight = 24,
  selected = false,
  onResizeStart,
  className,
  children,
}: TimeBarProps) {
  const span = given ?? windowOf(from, to, true)
  if (span === null) {
    return null
  }
  const inner = rowHeight - 4
  const laneHeight = inner / Math.max(1, lanes)
  const height = Math.max(4, laneHeight - (lanes > 1 ? 1 : 0))
  const left = dayIndex * dayWidthOf(scale) + minutesToX(span.start, scale)
  const width = Math.max(4, minutesToX(span.end - span.start, scale) - 1)
  return (
    <div
      title={title}
      onPointerDown={onPointerDown}
      onClick={onClick}
      onDoubleClick={onDoubleClick}
      className={cx(
        'absolute flex select-none items-center overflow-hidden rounded-sm border text-xs',
        tone,
        hatched && hatchClass,
        selected && 'z-[1] outline-2 outline-offset-0 outline-focus',
        onPointerDown !== undefined && 'cursor-grab touch-none active:cursor-grabbing',
        className,
      )}
      style={{ left, width, top: 2 + lane * laneHeight, height }}
    >
      {onResizeStart !== undefined && (
        <span aria-hidden="true" className="absolute inset-y-0 left-0 z-[1] w-1.5 cursor-ew-resize touch-none" onPointerDown={(event) => onResizeStart('start', event)} />
      )}
      {/* Der Hinweis steht auch am gekürzten Text, damit der Rahmen ihn nicht durch den blossen Text ersetzt. */}
      {height >= 14 && label !== undefined && (
        <span title={title} className="min-w-0 flex-1 truncate px-1 leading-none">
          {label}
        </span>
      )}
      {height >= 14 && children}
      {onResizeStart !== undefined && (
        <span aria-hidden="true" className="absolute inset-y-0 right-0 z-[1] w-1.5 cursor-ew-resize touch-none" onPointerDown={(event) => onResizeStart('end', event)} />
      )}
    </div>
  )
}
