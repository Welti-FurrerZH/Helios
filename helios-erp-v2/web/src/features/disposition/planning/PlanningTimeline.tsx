import { type KeyboardEvent, type ReactNode, type UIEvent, useCallback, useLayoutEffect, useMemo, useState } from 'react'
import { Badge, cx, ListMessage } from '../../../components/ui'
import { formatDate } from '../../../lib/format'
import type { PlanningFunctionRow, PlanningTask } from '../api/planningApi'
import {
  dayWidthOf,
  diffDays,
  formatMinutes,
  type MinuteWindow,
  minutesPerDay,
  minutesToX,
  TimeAxis,
  TimeBar,
  type TimeScale,
  useSyncedScrollLeft,
  useVirtualRows,
  visibleRange,
} from '../timeline'
import {
  bandClass,
  bandTextClass,
  formatDayHeader,
  formatQuantity,
  isTaskScheduled,
  isWeekend,
  runWindow,
  taskBarClass,
  taskLastDay,
  taskRowHeader,
  taskTooltip,
  taskWindow,
} from './planningModel'

// Reiter «Allgemein», Mitte und unten: oben «Auftrag» (Zeile je Etappe, Spalte je Tag, Balken der
// Depot-Zeit), unten «Ressource» (Zeile je Funktion, je Tag das Farbband der Restmenge). Beide Raster
// teilen die Zeitachse und rollen waagrecht gemeinsam (Original: xsPlanningManager.cs:860-923).
// Gezeichnet wird nur der sichtbare Ausschnitt: Zeilen über `useVirtualRows`, Tage über `visibleRange`.

/** Höhe einer Zeile (wie in der Tafel). */
const rowHeight = 24
/** Höhe des Spaltenkopfs: Datum und darunter die Uhrzeiten. */
const headHeight = 40
/** Breite des Zeilenkopfs in Pixeln; die Klasse dazu ist `w-64`. */
const headerWidth = 256

export interface PlanningTimelineProps {
  /** Tage des Zeitraums in ihrer Reihenfolge (ISO-Datum). */
  days: string[]
  /** Raster und Mindestbreite eines Schritts; breiter wird er nur, um die sichtbare Breite zu füllen. */
  scale: TimeScale
  tasks: PlanningTask[]
  functions: PlanningFunctionRow[]
  functionName: (id: string | null) => string
  /** Menü «Ansicht», «Ressource Zeitanzeige»: Spaltenkopf des Rasters «Ressource». */
  showResourceTimeStrip: boolean
  today: string
  /** Doppelklick auf Zeilenkopf oder Balken öffnet den Auftrag. */
  onOpenOrder: (orderId: string) => void
}

interface TaskRow {
  task: PlanningTask
  header: string
  window: MinuteWindow | null
  firstDay: number
  lastDay: number
  scheduled: boolean
}

export function PlanningTimeline({ days, scale: baseScale, tasks, functions, functionName, showResourceTimeStrip, today, onOpenOrder }: PlanningTimelineProps) {
  const sync = useSyncedScrollLeft()
  const rows = useVirtualRows(tasks.length, rowHeight, headHeight)
  const [view, setView] = useState({ left: 0, width: 0 })

  // Wenige Tage in grobem Raster füllen die sichtbare Breite; sonst gilt die Vorgabebreite und es rollt waagrecht.
  const scale = useMemo<TimeScale>(() => {
    const units = (minutesPerDay / baseScale.unitMinutes) * Math.max(1, days.length)
    const free = view.width - headerWidth - 1
    const fitted = free > 0 ? Math.floor((free / units) * 100) / 100 : 0
    return fitted > baseScale.pxPerUnit ? { unitMinutes: baseScale.unitMinutes, pxPerUnit: fitted } : baseScale
  }, [baseScale, days.length, view.width])
  const dayWidth = dayWidthOf(scale)
  const trackWidth = dayWidth * days.length
  const contentWidth = headerWidth + trackWidth
  const firstDate = days[0] ?? today

  // Waagrechter Ausschnitt, auf ganze Tage gerundet: Rollen innerhalb eines Tages zeichnet nichts neu.
  const measureX = useCallback(
    (element: HTMLElement) => {
      const left = Math.floor(element.scrollLeft / dayWidth) * dayWidth
      const width = element.clientWidth
      setView((current) => (current.left === left && current.width === width ? current : { left, width }))
    },
    [dayWidth],
  )

  const { ref: rowsRef, onScroll: onRowsScroll } = rows
  const taskScrollRef = useCallback(
    (element: HTMLDivElement | null) => {
      rowsRef.current = element
      return sync.register(element)
    },
    [rowsRef, sync],
  )

  useLayoutEffect(() => {
    const element = rowsRef.current
    if (element === null) {
      return undefined
    }
    measureX(element)
    if (typeof ResizeObserver === 'undefined') {
      return undefined
    }
    const observer = new ResizeObserver(() => measureX(element))
    observer.observe(element)
    return () => observer.disconnect()
  }, [rowsRef, measureX])

  const onTaskScroll = (event: UIEvent<HTMLDivElement>) => {
    onRowsScroll()
    sync.sync(event.currentTarget)
    measureX(event.currentTarget)
  }
  const onResourceScroll = (event: UIEvent<HTMLDivElement>) => {
    sync.sync(event.currentTarget)
    measureX(event.currentTarget)
  }

  const dayRange = visibleRange(view.left, Math.max(view.width, dayWidth), dayWidth, days.length, 1)
  const visibleDays = useMemo(() => {
    const result: number[] = []
    for (let index = dayRange.first; index <= dayRange.last; index++) {
      result.push(index)
    }
    return result
  }, [dayRange.first, dayRange.last])

  const taskRows = useMemo<TaskRow[]>(
    () =>
      tasks.map((task) => ({
        task,
        header: taskRowHeader(task),
        window: taskWindow(task),
        firstDay: diffDays(firstDate, task.dateFrom),
        lastDay: diffDays(firstDate, taskLastDay(task)),
        scheduled: isTaskScheduled(task),
      })),
    [tasks, firstDate],
  )

  const dayHeads = (
    <div className="relative shrink-0" style={{ width: trackWidth }}>
      {visibleDays.map((index) => {
        const day = days[index]
        if (day === undefined) {
          return null
        }
        return (
          <div
            key={day}
            className={cx('absolute inset-y-0 flex flex-col overflow-hidden border-l border-line-strong', day === today && 'bg-brand-50')}
            style={{ left: index * dayWidth, width: dayWidth }}
          >
            <span className={cx('flex h-5 shrink-0 items-center truncate px-1.5 text-xs font-medium tabular-nums', isWeekend(day) ? 'text-ink-subtle' : 'text-ink')}>
              {formatDayHeader(day, dayWidth < 140)}
            </span>
            <div className="h-5 shrink-0">
              <TimeAxis date={day} scale={scale} />
            </div>
          </div>
        )
      })}
    </div>
  )

  // Hintergrund der Zeitspalten: Tagesgrenzen, Wochenende und heutiger Tag, einmal für alle Zeilen.
  const dayGrid = (
    <div aria-hidden="true" className="pointer-events-none absolute inset-y-0" style={{ left: headerWidth, width: trackWidth }}>
      {visibleDays.map((index) => {
        const day = days[index]
        if (day === undefined) {
          return null
        }
        return (
          <div
            key={day}
            className={cx('absolute inset-y-0 border-l border-line', day === today ? 'bg-brand-50/60' : isWeekend(day) && 'bg-surface-muted')}
            style={{ left: index * dayWidth, width: dayWidth }}
          />
        )
      })}
    </div>
  )

  const openOnEnter = (event: KeyboardEvent<HTMLButtonElement>, orderId: string) => {
    if (event.key === 'Enter') {
      event.preventDefault()
      onOpenOrder(orderId)
    }
  }

  return (
    <div className="flex min-h-0 flex-1 flex-col bg-surface">
      <section aria-label="Auftrag" className="flex min-h-24 flex-[3] flex-col">
        <div ref={taskScrollRef} onScroll={onTaskScroll} className="min-h-0 flex-1 overflow-auto">
          <GridHead title="Auftrag" count={tasks.length} width={contentWidth} height={headHeight}>
            {dayHeads}
          </GridHead>
          <div className="relative min-w-full" style={{ width: contentWidth, height: rows.totalHeight }}>
            {dayGrid}
            {taskRows.slice(rows.first, rows.last + 1).map((row, offset) => {
              const index = rows.first + offset
              const tooltip = taskTooltip(row.task, functionName)
              const from = Math.max(dayRange.first, row.firstDay)
              const to = Math.min(dayRange.last, row.lastDay)
              const bars: ReactNode[] = []
              if (row.window !== null) {
                for (let day = from; day <= to; day++) {
                  bars.push(
                    <TimeBar
                      key={day}
                      from={null}
                      to={null}
                      window={row.window}
                      dayIndex={day}
                      scale={scale}
                      rowHeight={rowHeight}
                      tone={taskBarClass(row.scheduled)}
                      title={tooltip}
                      onDoubleClick={() => onOpenOrder(row.task.orderId)}
                    />,
                  )
                }
              }
              return (
                <div key={row.task.taskId} className="group absolute left-0 flex min-w-full border-b border-line" style={{ top: index * rowHeight, height: rowHeight, width: contentWidth }}>
                  <button
                    type="button"
                    title={tooltip}
                    onDoubleClick={() => onOpenOrder(row.task.orderId)}
                    onKeyDown={(event) => openOnEnter(event, row.task.orderId)}
                    className="sticky left-0 z-10 flex w-64 shrink-0 items-center border-r border-line-strong bg-surface px-4 text-left text-sm text-ink group-hover:bg-surface-hover focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-focus"
                  >
                    <span className="truncate">{row.header}</span>
                  </button>
                  <div className="relative shrink-0" style={{ width: trackWidth }}>
                    {bars}
                  </div>
                </div>
              )
            })}
          </div>
          {tasks.length === 0 && <ListMessage dense>Keine Etappen mit Zeit im gewählten Zeitraum.</ListMessage>}
        </div>
      </section>

      <section aria-label="Ressource" className="flex min-h-24 flex-[2] flex-col border-t border-line-strong">
        <div ref={sync.register} onScroll={onResourceScroll} className="min-h-0 flex-1 overflow-auto">
          <GridHead title="Ressource" count={functions.length} width={contentWidth} height={showResourceTimeStrip ? headHeight : rowHeight}>
            {showResourceTimeStrip ? dayHeads : null}
          </GridHead>
          <div className="relative min-w-full" style={{ width: contentWidth }}>
            {dayGrid}
            {functions.map((row) => (
              <div key={row.functionId} className="group relative flex min-w-full border-b border-line" style={{ height: rowHeight, width: contentWidth }}>
                <div
                  className="sticky left-0 z-10 flex w-64 shrink-0 items-center gap-2 border-r border-line-strong bg-surface px-4 text-sm text-ink group-hover:bg-surface-hover"
                  title={`${row.name} (${formatQuantity(row.available)})${row.isForVehicles ? ' – Fahrzeugtyp' : ''}`}
                >
                  <span className="min-w-0 flex-1 truncate">{row.name}</span>
                  <span className="shrink-0 text-xs tabular-nums text-ink-muted">({formatQuantity(row.available)})</span>
                </div>
                <div className="relative shrink-0" style={{ width: trackWidth }}>
                  {visibleDays.flatMap((index) => {
                    const day = row.days[index]
                    if (day === undefined) {
                      return []
                    }
                    return day.runs.map((run) => {
                      const span = runWindow(run)
                      const width = minutesToX(span.end - span.start, scale)
                      return (
                        <div
                          key={`${day.date}-${span.start}`}
                          title={`${formatDate(day.date)}, ${formatMinutes(span.start)}–${formatMinutes(span.end)}\n${row.name}\nMenge: ${formatQuantity(run.rest)}`}
                          className={cx('absolute inset-y-0.5 overflow-hidden text-center text-xs leading-5 tabular-nums', bandClass(run.band), bandTextClass(run.band))}
                          style={{ left: index * dayWidth + minutesToX(span.start, scale), width }}
                        >
                          {width >= 28 ? formatQuantity(run.rest) : null}
                        </div>
                      )
                    })
                  })}
                </div>
              </div>
            ))}
          </div>
          {functions.length === 0 && <ListMessage dense>Keine Funktionen mit verfügbarer Menge.</ListMessage>}
        </div>
      </section>
    </div>
  )
}

/** Haftender Kopf eines Rasters: links der Titel mit Zähler (im Original die Gruppenüberschrift), rechts die Tagesspalten. */
function GridHead({ title, count, width, height, children }: { title: string; count: number; width: number; height: number; children: ReactNode }) {
  return (
    <div className="sticky top-0 z-20 flex min-w-full border-b border-line-strong bg-surface-muted" style={{ width, height }}>
      <div className="sticky left-0 z-30 flex w-64 shrink-0 items-center gap-2 border-r border-line-strong bg-surface-muted px-4">
        <h3 className="text-xs font-semibold uppercase tracking-wide text-ink-subtle">{title}</h3>
        <Badge>{count}</Badge>
      </div>
      {children}
    </div>
  )
}
