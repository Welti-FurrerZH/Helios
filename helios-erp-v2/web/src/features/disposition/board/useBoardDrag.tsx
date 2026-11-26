import { type ReactNode, useCallback, useEffect, useRef, useState } from 'react'
import { cx } from '../../../components/ui'
import { beginPointerDrag, type PointerStart } from '../timeline'
import { dropDayAttribute, dropTaskAttribute } from './boardLayout'

// Ziehen und Fallenlassen zwischen den Bereichen der Tafel (Entwurf Disposition 8.4, Bedienung 1 und 3):
// Ressourcen auf eine Etappe, einen Einsatz auf eine andere Etappe, ein Kärtchen der Woche auf einen
// anderen Tag. Ziele tragen `data-drop-task` bzw. `data-drop-day`; gefunden werden sie unter dem Zeiger.
// Die Marke am Zeiger wird ohne Neuzeichnen der Maske bewegt; gezeichnet wird nur beim Wechsel des Ziels.

export type BoardDrag =
  | { kind: 'resources'; keys: string[]; label: string }
  | { kind: 'assignment'; fromTaskId: string; key: string; label: string }
  | { kind: 'task'; taskId: string; day: string; label: string }

export interface BoardDropTarget {
  taskId: string | null
  day: string | null
}

export interface BoardDragState extends BoardDropTarget {
  drag: BoardDrag
}

export interface BoardDragHint {
  text: string
  /** Das Ziel nimmt das Gezogene nicht an; der Text nennt den Grund. */
  blocked: boolean
}

interface Options {
  /** Hinweis zum Ziel unter dem Zeiger; `null` ohne Ziel. */
  hintFor: (state: BoardDragState) => BoardDragHint | null
  onDrop: (drag: BoardDrag, target: BoardDropTarget) => void
}

function targetAt(x: number, y: number): BoardDropTarget {
  const element = document.elementFromPoint(x, y)
  return {
    taskId: element?.closest(`[${dropTaskAttribute}]`)?.getAttribute(dropTaskAttribute) ?? null,
    day: element?.closest(`[${dropDayAttribute}]`)?.getAttribute(dropDayAttribute) ?? null,
  }
}

export function useBoardDrag(options: Options): { state: BoardDragState | null; start: (event: PointerStart, drag: BoardDrag) => void; ghost: ReactNode } {
  const [state, setState] = useState<BoardDragState | null>(null)
  const ghostRef = useRef<HTMLDivElement | null>(null)
  const latest = useRef(options)
  useEffect(() => {
    latest.current = options
  })

  const start = useCallback((event: PointerStart, drag: BoardDrag) => {
    let target: BoardDropTarget = { taskId: null, day: null }
    const place = (pointer: PointerEvent) => {
      if (ghostRef.current !== null) {
        ghostRef.current.style.transform = `translate(${pointer.clientX + 12}px, ${pointer.clientY + 14}px)`
      }
    }
    beginPointerDrag(event, {
      onStart: (pointer) => {
        place(pointer)
        setState({ drag, taskId: null, day: null })
      },
      onMove: (_dx, _dy, pointer) => {
        place(pointer)
        const next = targetAt(pointer.clientX, pointer.clientY)
        if (next.taskId !== target.taskId || next.day !== target.day) {
          target = next
          setState({ drag, ...next })
        }
      },
      onEnd: (_dx, _dy, pointer) => {
        const dropped = targetAt(pointer.clientX, pointer.clientY)
        setState(null)
        latest.current.onDrop(drag, dropped)
      },
      onCancel: () => setState(null),
    })
  }, [])

  const hint = state === null ? null : options.hintFor(state)
  const ghost = (
    <div
      ref={ghostRef}
      aria-hidden="true"
      className={cx(
        'pointer-events-none fixed left-0 top-0 z-50 max-w-80 rounded-control border border-line-strong bg-surface-raised px-2 py-1 text-xs shadow-overlay',
        state === null && 'hidden',
      )}
    >
      <p className="truncate font-medium text-ink">{state?.drag.label}</p>
      {hint !== null && <p className={cx('truncate', hint.blocked ? 'text-danger-text' : 'text-ink-muted')}>{hint.text}</p>}
    </div>
  )

  return { state, start, ghost }
}
