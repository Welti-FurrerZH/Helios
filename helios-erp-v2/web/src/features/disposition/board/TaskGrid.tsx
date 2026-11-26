import { type KeyboardEvent, type PointerEvent, useCallback, useEffect, useId, useMemo, useState } from 'react'
import { Badge, cx, Icon, ListMessage, Select } from '../../../components/ui'
import { todayIso } from '../../../lib/format'
import { transferStatus } from '../api/boardApi'
import {
  beginPointerDrag,
  dayWidthOf,
  formatWindow,
  gridStepMinutes,
  isTimeUnit,
  type MinuteWindow,
  minutesToX,
  moveWindow,
  resizeWindow,
  type SyncedScrollLeft,
  tickMinutesFor,
  TimeAxis,
  TimeBar,
  type TimeScale,
  type TimeUnit,
  timeUnits,
  useVirtualRows,
  xToMinutes,
} from '../timeline'
import { slipTone, taskTones, transferTones } from './boardColors'
import { flagsWidth, flagWidth, headerHeight, rowHeight, unitLabels } from './boardLayout'
import { canChange, canToggleTransfer, taskTipOf, type ViewTask } from './boardModel'
import type { BoardDragState } from './useBoardDrag'

// Bereich «Auftrag» der Tafel (Scheduling.resolved.xml:564): je Etappe eine Zeile mit Zeilenkopf,
// «Mobil transfer», «GS» und dem Balken der Depot-Zeit auf der Zeitachse des Tages. Gezeichnet wird
// nur der sichtbare Ausschnitt. Balken lassen sich ziehen und an den Enden dehnen (Raster 15 Minuten);
// die Tastatur ist gleichwertig: Pfeile wählen, Eingabe öffnet die Detailspalte, Ctrl+Pfeil verschiebt.

export type SelectHow = 'single' | 'toggle' | 'range'

export interface TaskGridProps {
  views: readonly ViewTask[]
  date: string
  scale: TimeScale
  headWidth: number
  selectedId: string | null
  checkedIds: ReadonlySet<string>
  /** Etappen mit Konflikten in ihren Zuteilungen. */
  conflictIds: ReadonlySet<string>
  /** Etappen, deren Speichern gescheitert ist. */
  errorIds: ReadonlySet<string>
  drag: BoardDragState | null
  /** Grund, warum die Etappe nichts Gezogenes annimmt; `null`, wenn sie es annimmt. */
  blockReason: (view: ViewTask) => string | null
  canEdit: boolean
  showTips: boolean
  loading: boolean
  scroll: SyncedScrollLeft
  onUnitChange: (unit: TimeUnit) => void
  onSelect: (taskId: string, how: SelectHow) => void
  onOpenDetail: (taskId: string) => void
  onOpenOrder: (view: ViewTask) => void
  onEditTime: (view: ViewTask) => void
  onBarChange: (view: ViewTask, window: MinuteWindow) => void
  onToggleSlip: (view: ViewTask) => void
  onToggleTransfer: (view: ViewTask) => void
  /** «Z»: teilt die gewählten Ressourcen der Etappe zu. */
  onAssignSelected: (view: ViewTask) => void
}

export function TaskGrid({
  views,
  date,
  scale,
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
  onUnitChange,
  onSelect,
  onOpenDetail,
  onOpenOrder,
  onEditTime,
  onBarChange,
  onToggleSlip,
  onToggleTransfer,
  onAssignSelected,
}: TaskGridProps) {
  const gridId = useId()
  const rows = useVirtualRows(views.length, rowHeight, headerHeight)
  const [preview, setPreview] = useState<{ taskId: string; window: MinuteWindow } | null>(null)

  const leftWidth = headWidth + flagsWidth
  const dayWidth = dayWidthOf(scale)
  const lineStep = minutesToX(Math.max(60, tickMinutesFor(scale, 24)), scale)
  const selectedIndex = useMemo(() => views.findIndex((view) => view.task.taskId === selectedId), [views, selectedId])
  const today = todayIso()
  const nowX = useMemo(() => {
    if (date !== today) {
      return null
    }
    const now = new Date()
    return minutesToX(now.getHours() * 60 + now.getMinutes(), scale)
  }, [date, today, scale])

  // Die gewählte Etappe bleibt im Ausschnitt (Wahl mit der Tastatur, Sprung aus dem Auftrag).
  const { reveal, attach } = rows
  useEffect(() => {
    if (selectedIndex >= 0) {
      reveal(selectedIndex)
    }
  }, [selectedIndex, reveal])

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

  const startBarDrag = (event: PointerEvent<Element>, view: ViewTask, mode: 'move' | 'start' | 'end') => {
    const origin = view.window
    if (origin === null) {
      return
    }
    event.stopPropagation()
    let current = origin
    const taskId = view.task.taskId
    beginPointerDrag(event, {
      onMove: (dx) => {
        const delta = xToMinutes(dx, scale)
        const next = mode === 'move' ? moveWindow(origin, delta) : resizeWindow(origin, mode, delta)
        if (next.start !== current.start || next.end !== current.end) {
          current = next
          setPreview({ taskId, window: next })
        }
      },
      onEnd: () => {
        setPreview(null)
        onBarChange(view, current)
      },
      onCancel: () => setPreview(null),
    })
  }

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.target !== event.currentTarget || views.length === 0) {
      return
    }
    const view = selectedIndex >= 0 ? views[selectedIndex] : undefined
    const selectAt = (index: number) => {
      const next = views[Math.min(views.length - 1, Math.max(0, index))]
      if (next !== undefined) {
        onSelect(next.task.taskId, event.shiftKey ? 'range' : 'single')
      }
    }
    const key = event.key
    if ((event.ctrlKey || event.metaKey) && (key === 'ArrowLeft' || key === 'ArrowRight')) {
      // Ctrl+Pfeil verschiebt den Balken um einen Rasterschritt, mit Umschalt nur das Ende.
      if (view !== undefined && view.window !== null && canEdit && canChange(view)) {
        const delta = key === 'ArrowLeft' ? -gridStepMinutes : gridStepMinutes
        onBarChange(view, event.shiftKey ? resizeWindow(view.window, 'end', delta) : moveWindow(view.window, delta))
      }
    } else if (event.ctrlKey || event.metaKey || event.altKey) {
      return
    } else if (key === 'ArrowDown') {
      selectAt(selectedIndex + 1)
    } else if (key === 'ArrowUp') {
      selectAt(selectedIndex < 0 ? 0 : selectedIndex - 1)
    } else if (key === 'Home') {
      selectAt(0)
    } else if (key === 'End') {
      selectAt(views.length - 1)
    } else if (key === 'PageDown') {
      selectAt(selectedIndex + 10)
    } else if (key === 'PageUp') {
      selectAt(Math.max(0, selectedIndex - 10))
    } else if (view === undefined) {
      return
    } else if (key === 'Enter') {
      onOpenDetail(view.task.taskId)
    } else if (key === ' ') {
      onSelect(view.task.taskId, 'toggle')
    } else if (key === 'z' || key === 'Z') {
      onAssignSelected(view)
    } else if (key === 'g' || key === 'G') {
      onToggleSlip(view)
    } else if (key === 'm' || key === 'M') {
      onToggleTransfer(view)
    } else if (key === 't' || key === 'T' || key === 'F2') {
      onEditTime(view)
    } else {
      return
    }
    event.preventDefault()
  }

  const draggingOnto = drag !== null && drag.drag.kind !== 'task'
  const visible: number[] = []
  for (let index = rows.first; index <= rows.last; index++) {
    visible.push(index)
  }

  return (
    <div
      ref={setContainer}
      onScroll={(event) => {
        rows.onScroll()
        scroll.sync(event.currentTarget)
      }}
      tabIndex={0}
      role="grid"
      aria-label="Auftrag"
      aria-rowcount={views.length}
      aria-activedescendant={selectedIndex >= 0 ? `${gridId}-${selectedId ?? ''}` : undefined}
      onKeyDown={onKeyDown}
      className="relative min-h-0 flex-1 overflow-auto bg-surface focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-focus"
    >
      <div className="relative" style={{ width: leftWidth + dayWidth }}>
        <div role="row" className="sticky top-0 z-20 flex border-b border-line-strong bg-surface-muted" style={{ height: headerHeight }}>
          <div className="sticky left-0 z-30 flex shrink-0 items-center border-r border-line-strong bg-surface-muted text-xs font-semibold text-ink-muted" style={{ width: leftWidth }}>
            <div role="columnheader" className="flex min-w-0 flex-1 items-center gap-1.5 pl-3 pr-1.5">
              <span className="truncate text-sm text-ink">Auftrag</span>
              {headWidth > 200 && <Badge>{views.length}</Badge>}
              <Select
                aria-label="Raster der Zeitachse"
                title="Raster der Zeitachse"
                className="ml-auto w-[5.5rem]"
                value={scale.unitMinutes}
                onChange={(event) => {
                  const unit = Number(event.target.value)
                  if (isTimeUnit(unit)) {
                    onUnitChange(unit)
                  }
                }}
              >
                {timeUnits.map((unit) => (
                  <option key={unit} value={unit}>
                    {unitLabels[unit]}
                  </option>
                ))}
              </Select>
            </div>
            <span role="columnheader" title="Mobil transfer" className="shrink-0 text-center" style={{ width: flagWidth }}>
              MT
            </span>
            <span role="columnheader" title="GS (Gelegenheitsschein)" className="shrink-0 text-center" style={{ width: flagWidth }}>
              GS
            </span>
          </div>
          <TimeAxis date={date} scale={scale} />
        </div>

        <div className="relative" style={{ height: rows.totalHeight }}>
          <div
            aria-hidden="true"
            className="pointer-events-none absolute inset-y-0 [background-image:linear-gradient(to_right,var(--color-line)_1px,transparent_1px)]"
            style={{ left: leftWidth, width: dayWidth, backgroundSize: `${lineStep}px 100%` }}
          />
          {nowX !== null && <div aria-hidden="true" title="Jetzt" className="pointer-events-none absolute inset-y-0 z-[1] w-px bg-danger" style={{ left: leftWidth + nowX }} />}

          {visible.map((index) => {
            const view = views[index]
            if (view === undefined) {
              return null
            }
            const id = view.task.taskId
            const isSelected = id === selectedId
            const isChecked = checkedIds.has(id)
            const hasError = errorIds.has(id)
            const editable = canEdit && canChange(view)
            const reason = draggingOnto ? blockReason(view) : null
            const isTarget = draggingOnto && drag?.taskId === id
            const fill =
              isTarget ? (reason === null ? 'bg-brand-100' : 'bg-danger-soft')
              : isSelected ? 'bg-brand-50'
              : hasError ? 'bg-danger-soft'
              : view.dirty ? 'bg-warning-soft'
              : 'bg-surface group-hover:bg-surface-hover'
            const shown = preview !== null && preview.taskId === id ? preview.window : view.window
            const transfer = transferTones[view.draft.transferStatus]
            const count = view.draft.resources.length
            return (
              <div
                key={id}
                id={`${gridId}-${id}`}
                role="row"
                aria-rowindex={index + 1}
                aria-selected={isSelected || isChecked}
                data-drop-task={id}
                onClick={(event) => onSelect(id, event.ctrlKey || event.metaKey ? 'toggle' : event.shiftKey ? 'range' : 'single')}
                className={cx('group absolute left-0 flex w-full cursor-default border-b border-line', draggingOnto && reason !== null && 'text-ink-subtle')}
                style={{ top: index * rowHeight, height: rowHeight }}
              >
                <div
                  className={cx(
                    'sticky left-0 z-10 flex shrink-0 items-center border-r border-line-strong',
                    fill,
                    isSelected && 'shadow-[inset_3px_0_0_var(--color-brand-600)]',
                    !isSelected && draggingOnto && reason === null && 'shadow-[inset_3px_0_0_var(--color-brand-300)]',
                  )}
                  style={{ width: leftWidth }}
                >
                  <div role="rowheader" onDoubleClick={() => onOpenOrder(view)} className="flex min-w-0 flex-1 items-center gap-1 pl-3 pr-1 text-xs">
                    {isChecked && <Icon name="check" size={12} title="markiert" className="text-brand-700" />}
                    <span className="truncate">{view.label}</span>
                    {view.dirty && <span role="img" aria-label="geändert" title="geändert, nicht gespeichert" className="size-1.5 shrink-0 rounded-full bg-warning" />}
                    {conflictIds.has(id) && <Icon name="warning" size={12} title="Überschneidung" className="text-warning-text" />}
                    {hasError && <Icon name="error" size={12} title="Nicht gespeichert" className="text-danger-text" />}
                  </div>
                  <button
                    type="button"
                    tabIndex={-1}
                    role="gridcell"
                    aria-label={`Mobil transfer${transfer !== undefined ? `: ${transfer.label}` : ''}`}
                    aria-pressed={view.draft.transferStatus !== transferStatus.none}
                    title={transfer !== undefined ? `Mobil transfer: ${transfer.label}` : 'Mobil transfer: nicht markiert'}
                    disabled={!canEdit || !canToggleTransfer(view)}
                    onClick={(event) => {
                      event.stopPropagation()
                      onToggleTransfer(view)
                    }}
                    className="flex h-full shrink-0 items-center justify-center border-l border-line text-xs font-semibold disabled:cursor-not-allowed"
                    style={{ width: flagWidth }}
                  >
                    {transfer !== undefined && <span className={cx('flex size-4.5 items-center justify-center rounded-sm border', transfer.className)}>{transfer.code}</span>}
                  </button>
                  <button
                    type="button"
                    tabIndex={-1}
                    role="gridcell"
                    aria-label="GS (Gelegenheitsschein)"
                    aria-pressed={view.draft.isOpportunitySlip}
                    title={view.draft.isOpportunitySlip ? 'Gelegenheitsschein gesetzt' : 'Gelegenheitsschein nicht gesetzt'}
                    disabled={!editable}
                    onClick={(event) => {
                      event.stopPropagation()
                      onToggleSlip(view)
                    }}
                    className="flex h-full shrink-0 items-center justify-center border-l border-line text-xs font-semibold disabled:cursor-not-allowed"
                    style={{ width: flagWidth }}
                  >
                    {view.draft.isOpportunitySlip && <span className={cx('flex h-4.5 items-center justify-center rounded-sm border px-0.5', slipTone)}>GS</span>}
                  </button>
                </div>
                <div role="gridcell" className="relative shrink-0" style={{ width: dayWidth }}>
                  {shown !== null && (
                    <TimeBar
                      from={null}
                      to={null}
                      window={shown}
                      scale={scale}
                      tone={taskTones[view.tone].className}
                      rowHeight={rowHeight}
                      selected={isSelected}
                      title={showTips ? taskTipOf(view) : undefined}
                      onPointerDown={editable ? (event) => startBarDrag(event, view, 'move') : undefined}
                      onResizeStart={editable ? (edge, event) => startBarDrag(event, view, edge) : undefined}
                      onDoubleClick={() => onEditTime(view)}
                      label={
                        preview !== null && preview.taskId === id ? (
                          <span className="tabular-nums">{formatWindow(shown)}</span>
                        ) : (
                          <>
                            {(view.state === 'scheduled' || view.state === 'beyond') && <Icon name="lock" size={12} title="Disponiert" className="mr-1 inline-block align-[-2px]" />}
                            {view.state === 'temporary' && <span className="mr-1 font-semibold">Tmp</span>}
                            <Icon name="user" size={12} className="inline-block align-[-2px]" />
                            <span className="mr-1 tabular-nums">
                              {count}
                              <span className="sr-only"> Zuteilungen</span>
                            </span>
                            {view.hasLeader && <span className="mr-1 font-semibold" title="Teamleiter gesetzt">TL</span>}
                            {view.missing > 0 && <span className="mr-1 font-semibold">fehlt {view.missing}</span>}
                            {view.task.customerName}
                          </>
                        )
                      }
                    />
                  )}
                </div>
              </div>
            )
          })}
        </div>
      </div>
      {loading && <ListMessage loading className="sticky left-0">Lädt …</ListMessage>}
      {!loading && views.length === 0 && <ListMessage className="sticky left-0">Keine Bestellung mit Zeit an diesem Tag.</ListMessage>}
    </div>
  )
}
