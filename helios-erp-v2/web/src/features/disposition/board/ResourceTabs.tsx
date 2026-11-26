import { type KeyboardEvent, type PointerEvent, type ReactNode, useCallback, useDeferredValue, useId, useMemo, useState } from 'react'
import { Badge, cx, Icon, ListMessage, SearchInput, TabBar, TabButton } from '../../../components/ui'
import { type BoardResource, resourceGroups } from '../api/boardApi'
import { dayWidthOf, minutesToX, type SyncedScrollLeft, tickMinutesFor, TimeAxis, TimeBar, type TimeScale, useVirtualRows } from '../timeline'
import { absenceTone, outsideJobTone, resourceToneOf, taskTones } from './boardColors'
import { flagsWidth, headerHeight, rowHeight } from './boardLayout'
import { resourceKeyOf, type ResourceBar, type ResourceLoad } from './boardModel'
import type { ResourceTab } from './useBoardSettings'

// Unterer Bereich der Tafel (Scheduling.resolved.xml:566-591): Reiter «Mitarbeiter (fix)», «Fahrzeug
// (fix)», «Ressource (temp)» mit je einer Zeile je Ressource (Spalte «Benachrichtigt», Zeitspalte mit
// Einsätzen und Ausfällen) und «Überlappender Auftrag». Der Partnerbereich ist eine einklappbare
// Gruppe statt einer Trennzeile; das Suchfeld über der Liste ist neu (Entwurf 8.4). Ressourcen lassen
// sich einzeln oder zu mehreren (Umschalt, Ctrl) wählen und auf eine Etappe ziehen; mit der Tastatur
// wählen die Pfeile, die Leertaste markiert, Eingabe oder «Z» teilt der gewählten Etappe zu.

type Row = { kind: 'resource'; resource: BoardResource; key: string } | { kind: 'group'; count: number }

const tabGroups: Record<Exclude<ResourceTab, 'untimed'>, readonly number[]> = {
  employees: [resourceGroups.employeeFix],
  vehicles: [resourceGroups.vehicleFix],
  temporary: [resourceGroups.employeeTemp, resourceGroups.partner, resourceGroups.agencyEmployee, resourceGroups.agencyVehicle],
}

export interface ResourceTabsProps {
  resources: readonly BoardResource[]
  load: ResourceLoad
  /** Erster Tag der Achse und Anzahl Tage (1 Tag, 7 Woche). */
  from: string
  days: number
  today: string
  scale: TimeScale
  headWidth: number
  tab: ResourceTab
  onTabChange: (tab: ResourceTab) => void
  selectedKeys: ReadonlySet<string>
  onSelectionChange: (keys: Set<string>) => void
  selectedTaskId: string | null
  canEdit: boolean
  showTips: boolean
  loading: boolean
  scroll: SyncedScrollLeft
  /** Beginn des Ziehens von Ressourcen (aus dem Zeilenkopf). */
  onStartResourceDrag: (event: PointerEvent<Element>, keys: string[]) => void
  /** Beginn des Ziehens eines Einsatzes auf eine andere Etappe. */
  onStartJobDrag: (event: PointerEvent<Element>, taskId: string, resourceKey: string, label: string) => void
  /** Teilt die Ressourcen der gewählten Etappe zu (Doppelklick, Eingabe, «Z»). */
  onAssign: (keys: string[]) => void
  onSelectTask: (taskId: string) => void
  untimedCount: number
  /** Inhalt des Reiters «Überlappender Auftrag». */
  untimed: ReactNode
}

export function ResourceTabs({
  resources,
  load,
  from,
  days,
  today,
  scale,
  headWidth,
  tab,
  onTabChange,
  selectedKeys,
  onSelectionChange,
  selectedTaskId,
  canEdit,
  showTips,
  loading,
  scroll,
  onStartResourceDrag,
  onStartJobDrag,
  onAssign,
  onSelectTask,
  untimedCount,
  untimed,
}: ResourceTabsProps) {
  const gridId = useId()
  const [term, setTerm] = useState('')
  const [partnerOpen, setPartnerOpen] = useState(true)
  const [activeKey, setActiveKey] = useState<string | null>(null)
  const deferredTerm = useDeferredValue(term)

  const rowList = useMemo<Row[]>(() => {
    if (tab === 'untimed') {
      return []
    }
    const groups = tabGroups[tab]
    const needle = deferredTerm.trim().toLowerCase()
    const shown = resources.filter((resource) => groups.includes(resource.group) && (needle === '' || resource.name.toLowerCase().includes(needle)))
    const toRow = (resource: BoardResource): Row => ({ kind: 'resource', resource, key: resourceKeyOf(resource.resourceKind, resource.resourceId) })
    const own = shown.filter((resource) => !resource.isPartnerDepartment).map(toRow)
    const partner = shown.filter((resource) => resource.isPartnerDepartment).map(toRow)
    if (partner.length === 0) {
      return own
    }
    return [...own, { kind: 'group', count: partner.length }, ...(partnerOpen ? partner : [])]
  }, [resources, tab, deferredTerm, partnerOpen])

  const rows = useVirtualRows(rowList.length, rowHeight, headerHeight)
  const { register } = scroll
  const { attach } = rows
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

  const keys = useMemo(() => rowList.flatMap((row) => (row.kind === 'resource' ? [row.key] : [])), [rowList])
  const leftWidth = headWidth + flagsWidth
  const dayWidth = dayWidthOf(scale)
  const lineStep = days === 1 ? minutesToX(Math.max(60, tickMinutesFor(scale, 24)), scale) : dayWidth

  const select = (key: string, how: 'single' | 'toggle' | 'range') => {
    if (how === 'toggle') {
      const next = new Set(selectedKeys)
      if (!next.delete(key)) {
        next.add(key)
      }
      onSelectionChange(next)
    } else if (how === 'range' && activeKey !== null && keys.includes(activeKey)) {
      const a = keys.indexOf(activeKey)
      const b = keys.indexOf(key)
      onSelectionChange(new Set(keys.slice(Math.min(a, b), Math.max(a, b) + 1)))
      return
    } else {
      onSelectionChange(new Set([key]))
    }
    setActiveKey(key)
  }

  const keysToAct = (key: string): string[] => (selectedKeys.has(key) ? keys.filter((entry) => selectedKeys.has(entry)) : [key])

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.target !== event.currentTarget || keys.length === 0) {
      return
    }
    const index = activeKey === null ? -1 : keys.indexOf(activeKey)
    const moveTo = (position: number) => {
      const key = keys[Math.min(keys.length - 1, Math.max(0, position))]
      if (key === undefined) {
        return
      }
      if (event.shiftKey && activeKey !== null) {
        const next = new Set(selectedKeys)
        next.add(activeKey)
        next.add(key)
        onSelectionChange(next)
      } else if (!event.ctrlKey && !event.metaKey) {
        onSelectionChange(new Set([key]))
      }
      setActiveKey(key)
      rows.reveal(rowList.findIndex((row) => row.kind === 'resource' && row.key === key))
    }
    const key = event.key
    if (key === 'ArrowDown') {
      moveTo(index + 1)
    } else if (key === 'ArrowUp') {
      moveTo(index < 0 ? 0 : index - 1)
    } else if (key === 'Home') {
      moveTo(0)
    } else if (key === 'End') {
      moveTo(keys.length - 1)
    } else if ((event.ctrlKey || event.metaKey) && (key === 'a' || key === 'A')) {
      onSelectionChange(new Set(keys))
    } else if (key === 'Escape' && selectedKeys.size > 0) {
      onSelectionChange(new Set())
    } else if (activeKey === null || index < 0) {
      return
    } else if (key === ' ') {
      select(activeKey, 'toggle')
    } else if ((key === 'Enter' || key === 'z' || key === 'Z') && !event.ctrlKey && !event.metaKey) {
      onAssign(keysToAct(activeKey))
    } else {
      return
    }
    event.preventDefault()
  }

  const barTone = (bar: ResourceBar): string => (bar.type === 'job' && bar.tone !== null ? taskTones[bar.tone].className : bar.type === 'absence' ? absenceTone.className : outsideJobTone.className)

  const visible: number[] = []
  for (let index = rows.first; index <= rows.last; index++) {
    visible.push(index)
  }

  return (
    <>
      <TabBar>
        <TabButton current={tab} tab="employees" onSelect={onTabChange}>
          Mitarbeiter (fix)
        </TabButton>
        <TabButton current={tab} tab="vehicles" onSelect={onTabChange}>
          Fahrzeug (fix)
        </TabButton>
        <TabButton current={tab} tab="temporary" onSelect={onTabChange}>
          Ressource (temp)
        </TabButton>
        <TabButton current={tab} tab="untimed" onSelect={onTabChange}>
          <span className="inline-flex items-center gap-1.5">
            Überlappender Auftrag
            {untimedCount > 0 && <Badge tone="warning">{untimedCount}</Badge>}
          </span>
        </TabButton>
      </TabBar>

      {tab === 'untimed' ? (
        untimed
      ) : (
        <div
          ref={setContainer}
          onScroll={(event) => {
            rows.onScroll()
            scroll.sync(event.currentTarget)
          }}
          tabIndex={0}
          role="grid"
          aria-label="Ressourcen"
          aria-multiselectable="true"
          aria-rowcount={rowList.length}
          aria-activedescendant={activeKey !== null && keys.includes(activeKey) ? `${gridId}-${activeKey}` : undefined}
          onKeyDown={onKeyDown}
          className="relative min-h-0 flex-1 overflow-auto bg-surface focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-focus"
        >
          <div className="relative" style={{ width: leftWidth + dayWidth * days }}>
            <div role="row" className="sticky top-0 z-20 flex border-b border-line-strong bg-surface-muted" style={{ height: headerHeight }}>
              <div className="sticky left-0 z-30 flex shrink-0 items-center border-r border-line-strong bg-surface-muted text-xs font-semibold text-ink-muted" style={{ width: leftWidth }}>
                <div role="columnheader" className="min-w-0 flex-1 pl-3 pr-1.5">
                  <SearchInput type="text" aria-label="Ressourcen suchen" placeholder="Suchen (Name)" value={term} onChange={(event) => setTerm(event.target.value)} />
                </div>
                <span role="columnheader" title="Benachrichtigt" className="shrink-0 truncate text-center" style={{ width: flagsWidth }}>
                  Ben.
                </span>
              </div>
              <TimeAxis date={from} scale={scale} days={days} today={today} />
            </div>

            <div className="relative" style={{ height: rows.totalHeight }}>
              <div
                aria-hidden="true"
                className="pointer-events-none absolute inset-y-0 [background-image:linear-gradient(to_right,var(--color-line)_1px,transparent_1px)]"
                style={{ left: leftWidth, width: dayWidth * days, backgroundSize: `${lineStep}px 100%` }}
              />
              {visible.map((index) => {
                const row = rowList[index]
                if (row === undefined) {
                  return null
                }
                if (row.kind === 'group') {
                  return (
                    <div key="partner" role="row" className="absolute left-0 flex w-full border-b border-line bg-surface-muted" style={{ top: index * rowHeight, height: rowHeight }}>
                      <button
                        type="button"
                        aria-expanded={partnerOpen}
                        onClick={() => setPartnerOpen((open) => !open)}
                        className="sticky left-0 flex items-center gap-1 px-3 text-xs font-semibold text-ink-muted focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-focus"
                      >
                        <Icon name={partnerOpen ? 'chevronDown' : 'chevronRight'} size={12} />
                        Partnerbereich ({row.count})
                      </button>
                    </div>
                  )
                }
                const { resource, key } = row
                const isSelected = selectedKeys.has(key)
                const isActive = key === activeKey
                const tone = resourceToneOf(resource.group)
                const bars = load.bars.get(key) ?? []
                const acting = keysToAct(key)
                return (
                  <div
                    key={key}
                    id={`${gridId}-${key}`}
                    role="row"
                    aria-rowindex={index + 1}
                    aria-selected={isSelected}
                    onClick={(event) => select(key, event.ctrlKey || event.metaKey ? 'toggle' : event.shiftKey ? 'range' : 'single')}
                    className="group absolute left-0 flex w-full cursor-default border-b border-line"
                    style={{ top: index * rowHeight, height: rowHeight }}
                  >
                    <div
                      onPointerDown={canEdit ? (event) => onStartResourceDrag(event, acting) : undefined}
                      onDoubleClick={() => canEdit && onAssign(acting)}
                      title={showTips ? `${resource.name} – ${tone.label}${resource.mobile !== '' ? `\nMobil ${resource.mobile}` : ''}` : undefined}
                      className={cx(
                        'sticky left-0 z-10 flex shrink-0 select-none items-center border-r border-line-strong',
                        isSelected ? 'bg-brand-50 shadow-[inset_3px_0_0_var(--color-brand-600)]' : 'bg-surface group-hover:bg-surface-hover',
                        isActive && 'outline-1 -outline-offset-1 outline-focus',
                        canEdit && 'cursor-grab touch-none active:cursor-grabbing',
                      )}
                      style={{ width: leftWidth }}
                    >
                      <div role="rowheader" className="flex min-w-0 flex-1 items-center gap-1.5 pl-3 pr-1 text-xs">
                        <span title={tone.label} className={cx('flex h-4.5 w-7 shrink-0 items-center justify-center rounded-sm border font-semibold', tone.className)}>
                          {tone.code}
                        </span>
                        <span className="truncate">{resource.name}</span>
                        {load.overlapping.has(key) && <Icon name="warning" size={12} title="Überschneidung" className="text-warning-text" />}
                      </div>
                      <span role="gridcell" className="flex shrink-0 items-center justify-center border-l border-line text-success-text" style={{ width: flagsWidth, height: rowHeight }}>
                        {resource.isNotified && <Icon name="check" size={14} title="Benachrichtigt" />}
                      </span>
                    </div>
                    <div role="gridcell" className="relative shrink-0" style={{ width: dayWidth * days }}>
                      {bars.map(({ item, lane, lanes }) => {
                        const taskId = item.taskId
                        const movable = canEdit && item.movable && taskId !== null
                        return (
                          <TimeBar
                            key={item.id}
                            from={null}
                            to={null}
                            window={item}
                            dayIndex={item.dayIndex}
                            lane={lane}
                            lanes={lanes}
                            rowHeight={rowHeight}
                            scale={scale}
                            tone={barTone(item)}
                            hatched={item.hatched}
                            selected={taskId !== null && taskId === selectedTaskId}
                            title={showTips ? item.title : undefined}
                            label={item.label}
                            onPointerDown={movable ? (event) => onStartJobDrag(event, taskId, key, `${resource.name}: ${item.label}`) : undefined}
                            onClick={
                              taskId !== null
                                ? (event) => {
                                    event.stopPropagation()
                                    onSelectTask(taskId)
                                  }
                                : undefined
                            }
                          />
                        )
                      })}
                    </div>
                  </div>
                )
              })}
            </div>
          </div>
          {loading && <ListMessage loading className="sticky left-0">Lädt …</ListMessage>}
          {!loading && rowList.length === 0 && <ListMessage className="sticky left-0">{term.trim() !== '' ? 'Keine Ressource gefunden.' : 'Keine Ressource in diesem Bereich.'}</ListMessage>}
        </div>
      )}
    </>
  )
}
