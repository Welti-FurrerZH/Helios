import { type KeyboardEvent, type PointerEvent, useCallback, useEffect, useId, useMemo, useState } from 'react'
import { Badge, cx, Icon, Spinner } from '../../../components/ui'
import { datesFrom, formatWindow, type SyncedScrollLeft, TimeAxis, type TimeScale, useVirtualRows } from '../timeline'
import { taskToneOrder, taskTones } from './boardColors'
import { cardHeight, flagsWidth, headerHeight } from './boardLayout'
import { canMoveDay, lastDateOf, taskTipOf, type ViewTask } from './boardModel'
import type { SelectHow } from './TaskGrid'
import type { BoardDragState } from './useBoardDrag'

// Wochenansicht, oberer Bereich (Entwurf Disposition 8.4, Bedienung 3; neu gegenüber dem Original):
// sieben Tagesspalten, je Etappe ein Kärtchen an jedem Tag ihres Zeitraums. Ein Kärtchen auf einen
// anderen Tag ziehen verschiebt die Etappe (5.2); eine Ressource auf ein Kärtchen ziehen teilt zu.
// Tastatur: Pfeile wählen das Kärtchen, Ctrl+Pfeil links/rechts verschiebt um einen Tag.

export interface WeekViewProps {
  views: readonly ViewTask[]
  from: string
  days: number
  today: string
  /** Massstab, bei dem ein Tag so breit ist wie eine Tagesspalte (derselbe wie im Ressourcenraster darunter). */
  scale: TimeScale
  dayWidth: number
  headWidth: number
  selectedId: string | null
  checkedIds: ReadonlySet<string>
  conflictIds: ReadonlySet<string>
  errorIds: ReadonlySet<string>
  drag: BoardDragState | null
  blockReason: (view: ViewTask) => string | null
  canEdit: boolean
  showTips: boolean
  loading: boolean
  scroll: SyncedScrollLeft
  onSelect: (taskId: string, how: SelectHow) => void
  onOpenDetail: (taskId: string) => void
  onOpenOrder: (view: ViewTask) => void
  onEditTime: (view: ViewTask) => void
  /** Beginn des Ziehens eines Kärtchens; `date` ist der Tag der Spalte, aus der es gezogen wird. */
  onStartTaskDrag: (event: PointerEvent<Element>, view: ViewTask, date: string) => void
  onMoveDay: (view: ViewTask, days: number) => void
  onAssignSelected: (view: ViewTask) => void
}

export function WeekView({
  views,
  from,
  days,
  today,
  scale,
  dayWidth,
  headWidth,
  selectedId,
  checkedIds,
  conflictIds,
  errorIds,
  drag,
  blockReason,
  canEdit,
  showTips,
  loading,
  scroll,
  onSelect,
  onOpenDetail,
  onOpenOrder,
  onEditTime,
  onStartTaskDrag,
  onMoveDay,
  onAssignSelected,
}: WeekViewProps) {
  const gridId = useId()
  const dates = useMemo(() => datesFrom(from, days), [from, days])
  const [cursorDay, setCursorDay] = useState(0)

  /** Kärtchen je Tag: Etappen, deren Zeitraum den Tag enthält, nach Beginn geordnet. */
  const columns = useMemo(
    () =>
      dates.map((date) =>
        views
          .filter((view) => view.draft.dateFrom <= date && date <= lastDateOf(view.draft))
          .map((view, index) => ({ view, index }))
          .sort((a, b) => (a.view.window?.start ?? 0) - (b.view.window?.start ?? 0) || a.index - b.index)
          .map((entry) => entry.view),
      ),
    [dates, views],
  )
  const longest = columns.reduce((max, column) => Math.max(max, column.length), 0)
  const rows = useVirtualRows(longest, cardHeight, headerHeight, 3)
  const leftWidth = headWidth + flagsWidth

  const counts = useMemo(() => {
    const result: Record<number, number> = { 1: 0, 5: 0, 24: 0, 25: 0 }
    for (const view of views) {
      result[view.tone] = (result[view.tone] ?? 0) + 1
    }
    return result
  }, [views])

  // Tag und Platz des gewählten Kärtchens; bei mehrtägigen Etappen gilt der Tag, in dem zuletzt gewählt wurde.
  const position = useMemo(() => {
    if (selectedId === null) {
      return null
    }
    const order = [cursorDay, ...columns.map((_, day) => day).filter((day) => day !== cursorDay)]
    for (const day of order) {
      const index = columns[day]?.findIndex((view) => view.task.taskId === selectedId) ?? -1
      if (index >= 0) {
        return { day, index }
      }
    }
    return null
  }, [columns, selectedId, cursorDay])

  const { reveal, attach } = rows
  useEffect(() => {
    if (position !== null) {
      reveal(position.index)
    }
  }, [position, reveal])

  const { register } = scroll
  const setContainer = useCallback(
    (element: HTMLDivElement | null) => {
      const detach = attach(element)
      const unregister = register(element)
      return () => {
        detach?.()
        unregister?.()
      }
    },
    [attach, register],
  )

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.target !== event.currentTarget) {
      return
    }
    const view = position === null ? undefined : columns[position.day]?.[position.index]
    const go = (day: number, index: number) => {
      const column = columns[day]
      const next = column?.[Math.min(column.length - 1, Math.max(0, index))]
      if (next !== undefined) {
        setCursorDay(day)
        onSelect(next.task.taskId, 'single')
      }
    }
    /** Nächste Spalte mit Kärtchen in der Richtung. */
    const sideways = (step: number) => {
      for (let day = (position?.day ?? (step > 0 ? -1 : days)) + step; day >= 0 && day < days; day += step) {
        if ((columns[day]?.length ?? 0) > 0) {
          go(day, position?.index ?? 0)
          return
        }
      }
    }
    const key = event.key
    if ((event.ctrlKey || event.metaKey) && (key === 'ArrowLeft' || key === 'ArrowRight')) {
      if (view !== undefined && position !== null && canEdit && canMoveDay(view)) {
        const step = key === 'ArrowLeft' ? -1 : 1
        setCursorDay(Math.min(days - 1, Math.max(0, position.day + step)))
        onMoveDay(view, step)
      }
    } else if (event.ctrlKey || event.metaKey || event.altKey) {
      return
    } else if (key === 'ArrowDown') {
      go(position?.day ?? cursorDay, (position?.index ?? -1) + 1)
    } else if (key === 'ArrowUp') {
      go(position?.day ?? cursorDay, (position?.index ?? 1) - 1)
    } else if (key === 'ArrowRight') {
      sideways(1)
    } else if (key === 'ArrowLeft') {
      sideways(-1)
    } else if (view === undefined) {
      return
    } else if (key === 'Enter') {
      onOpenDetail(view.task.taskId)
    } else if (key === ' ') {
      onSelect(view.task.taskId, 'toggle')
    } else if (key === 'z' || key === 'Z') {
      onAssignSelected(view)
    } else if (key === 't' || key === 'T' || key === 'F2') {
      onEditTime(view)
    } else {
      return
    }
    event.preventDefault()
  }

  const draggingOnto = drag !== null && drag.drag.kind !== 'task'
  const draggingTask = drag !== null && drag.drag.kind === 'task'

  return (
    <div
      ref={setContainer}
      onScroll={(event) => {
        rows.onScroll()
        scroll.sync(event.currentTarget)
      }}
      tabIndex={0}
      role="group"
      aria-label="Auftrag, Woche"
      aria-activedescendant={position !== null && selectedId !== null ? `${gridId}-${position.day}-${selectedId}` : undefined}
      onKeyDown={onKeyDown}
      className="relative min-h-0 flex-1 overflow-auto bg-surface focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-focus"
    >
      <div className="relative flex min-h-full flex-col" style={{ width: leftWidth + dayWidth * days }}>
        <div className="sticky top-0 z-20 flex shrink-0 border-b border-line-strong bg-surface-muted" style={{ height: headerHeight }}>
          <div className="sticky left-0 z-30 flex shrink-0 items-center gap-1.5 border-r border-line-strong bg-surface-muted pl-3 pr-1.5" style={{ width: leftWidth }}>
            <span className="truncate text-sm font-semibold text-ink">Auftrag</span>
            <Badge>{views.length}</Badge>
          </div>
          <TimeAxis date={from} scale={scale} days={days} today={today} />
        </div>

        <div className="relative flex flex-1" style={{ minHeight: rows.totalHeight + 8 }}>
          <div className="sticky left-0 z-10 shrink-0 border-r border-line-strong bg-surface" style={{ width: leftWidth }}>
            <div className="sticky px-3 py-2 text-xs text-ink-muted" style={{ top: headerHeight }}>
              <ul className="space-y-0.5">
                {taskToneOrder.map((value) => (
                  <li key={value} className="flex items-center gap-2">
                    <span aria-hidden="true" className={cx('flex h-4.5 w-9 shrink-0 items-center justify-center rounded-sm border font-semibold', taskTones[value].className)}>
                      {taskTones[value].code}
                    </span>
                    <span className="min-w-0 flex-1 truncate">{taskTones[value].label}</span>
                    <span className="tabular-nums text-ink">{counts[value] ?? 0}</span>
                  </li>
                ))}
              </ul>
              <p className="mt-2 text-ink-subtle">Kärtchen auf einen anderen Tag ziehen verschiebt die Bestellung.</p>
              {loading && (
                <p className="mt-2 flex items-center gap-2 text-ink-subtle">
                  <Spinner />
                  Lädt …
                </p>
              )}
              {!loading && views.length === 0 && <p className="mt-2 text-ink-subtle">Keine Bestellung mit Zeit in dieser Woche.</p>}
            </div>
          </div>

          {columns.map((column, day) => {
            const date = dates[day] ?? from
            const isDropDay = draggingTask && drag?.day === date
            return (
              <div
                key={date}
                data-drop-day={date}
                className={cx('absolute inset-y-0 border-l border-line', isDropDay && 'bg-brand-50', date === today && !isDropDay && 'bg-surface-muted')}
                style={{ left: leftWidth + day * dayWidth, width: dayWidth }}
              >
                {column.slice(rows.first, rows.last + 1).map((view, offset) => {
                  const index = rows.first + offset
                  const id = view.task.taskId
                  const isSelected = id === selectedId
                  const reason = draggingOnto ? blockReason(view) : null
                  const isTarget = draggingOnto && drag?.taskId === id
                  const movable = canEdit && canMoveDay(view)
                  const hasError = errorIds.has(id)
                  const tip = showTips ? taskTipOf(view) : undefined
                  return (
                    <div
                      key={id}
                      id={`${gridId}-${day}-${id}`}
                      data-drop-task={id}
                      title={tip}
                      onPointerDown={movable ? (event) => onStartTaskDrag(event, view, date) : undefined}
                      onClick={(event) => {
                        setCursorDay(day)
                        onSelect(id, event.ctrlKey || event.metaKey ? 'toggle' : event.shiftKey ? 'range' : 'single')
                      }}
                      onDoubleClick={() => onOpenOrder(view)}
                      className={cx(
                        'absolute inset-x-0.5 flex select-none flex-col justify-center overflow-hidden rounded-control border px-1.5 text-xs',
                        taskTones[view.tone].className,
                        isSelected && 'outline-2 outline-offset-0 outline-focus',
                        isTarget && (reason === null ? 'outline-2 outline-offset-0 outline-brand-600' : 'outline-2 outline-offset-0 outline-danger'),
                        movable && 'cursor-grab touch-none active:cursor-grabbing',
                      )}
                      style={{ top: index * cardHeight + 4, height: cardHeight - 4 }}
                    >
                      <span className="flex items-center gap-1">
                        {checkedIds.has(id) && <Icon name="check" size={12} title="markiert" />}
                        {(view.state === 'scheduled' || view.state === 'beyond') && <Icon name="lock" size={12} title="Disponiert" />}
                        {view.state === 'temporary' && <span className="font-semibold">Tmp</span>}
                        <span title={tip} className="truncate tabular-nums">
                          {view.window === null ? 'ohne Zeit' : formatWindow(view.window)}
                        </span>
                        {view.dirty && <span role="img" aria-label="geändert" title="geändert, nicht gespeichert" className="size-1.5 shrink-0 rounded-full bg-warning" />}
                        {conflictIds.has(id) && <Icon name="warning" size={12} title="Überschneidung" />}
                        {hasError && <Icon name="error" size={12} title="Nicht gespeichert" />}
                      </span>
                      <span className="flex items-center gap-1">
                        <Icon name="user" size={12} />
                        <span className="tabular-nums">{view.draft.resources.length}</span>
                        {view.hasLeader && <span className="font-semibold">TL</span>}
                        {view.missing > 0 && <span className="shrink-0 font-semibold">fehlt {view.missing}</span>}
                        <span title={tip} className="truncate">
                          {view.label}
                        </span>
                      </span>
                    </div>
                  )
                })}
              </div>
            )
          })}
        </div>
      </div>
    </div>
  )
}
