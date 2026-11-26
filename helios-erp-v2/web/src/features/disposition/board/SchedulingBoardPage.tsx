import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { type KeyboardEvent as ReactKeyboardEvent, type PointerEvent, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { useScreenRequest } from '../../../app/useScreenRequest'
import { Banner, BannerAction, Bar, MainPane, Screen, Split, ToolbarStatus } from '../../../components/ui'
import { formatDate, todayIso } from '../../../lib/format'
import { useAuth } from '../../auth/authContext'
import { orderPermissions, ordersQueryKey } from '../../order/orders/orderApi'
import { SeriesDialog } from '../../order/orders/resources/SeriesDialog'
import { confirmDiscard } from '../../quotation/offers/offerDrafts'
import { departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { type TypeLookupOptions, typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import {
  type Board,
  type BoardAbsence,
  type BoardAssignment,
  boardApi,
  boardCapabilitiesQueryKey,
  boardDepartmentsQueryKey,
  boardPermissions,
  boardQueryKey,
  type BoardResource,
  type BoardTaskChange,
  type BoardTaskMode,
  boardTaskModes,
  boardTypeGroups,
  defaultCapabilities,
  isConflictsRejection,
  isPersonKind,
  toApiError,
  transferStatus,
} from '../api/boardApi'
import {
  addDays,
  beginPointerDrag,
  clamp,
  dateRangesOverlap,
  dayWidthOf,
  diffDays,
  formatDayShort,
  isIsoDate,
  type MinuteWindow,
  minutesToX,
  startOfWeek,
  type TimeScale,
  type TimeUnit,
  useSyncedScrollLeft,
  useTimeScale,
} from '../timeline'
import { flagsWidth, headWidthFor, weekDayMinWidth } from './boardLayout'
import { BoardLegend } from './BoardLegend'
import {
  assignBlockReason,
  buildResourceLoad,
  canChange,
  canMoveDay,
  canToggleTransfer,
  changeOf,
  checkDraft,
  demandOf,
  lastDateOf,
  type LeaveLabel,
  losesAssignments,
  resourceKeyOf,
  type ResourceLoad,
  type TaskDraft,
  type TaskTimes,
  viewOf,
  type ViewTask,
  withBarWindow,
  withDayShift,
  withFirstTimes,
  withLicenseNames,
  withoutResource,
  withResourcePatch,
  withResources,
  withTimes,
} from './boardModel'
import { type BoardOptionItem, BoardToolbar } from './BoardToolbar'
import { ConflictDialog, type ConflictDialogItem } from './dialogs/ConflictDialog'
import { SetTimeDialog } from './dialogs/SetTimeDialog'
import { TaskTimeDialog } from './dialogs/TaskTimeDialog'
import { ResourceTabs } from './ResourceTabs'
import { TaskDetailPanel } from './TaskDetailPanel'
import { type SelectHow, TaskGrid } from './TaskGrid'
import { UntimedList } from './UntimedList'
import { type BoardDrag, type BoardDragHint, type BoardDragState, type BoardDropTarget, useBoardDrag } from './useBoardDrag'
import { SchedulingPrintDialog } from '../print'
import { useBoardDraft } from './useBoardDraft'
import { type BoardViewMode, useBoardSettings } from './useBoardSettings'
import { WeekView } from './WeekView'

// Maske «Disposition» – die Tafel (Original: Context «Scheduling», Scheduling.resolved.xml; Entwurf
// Disposition 2.1 bis 2.3, 5.1 bis 5.4, 8.4). Anordnung wie im Original: oben die Leiste (Optionen,
// Datum, Bereich, Disponieren), links die Legende, in der Mitte oben «Auftrag» mit je einer Zeile je
// Etappe und unten die Reiter der Ressourcen und «Überlappender Auftrag», rechts «Auftragsausführung».
//
// Die Tafel speichert nichts selbst: Änderungen sammelt sie als Entwurf je Etappe (`useBoardDraft`);
// «Speichern» (Ctrl+S) schickt je geänderter Etappe einen Befehl mit ihrer Versionsmarke. Was gelingt,
// ist gespeichert; Fehler stehen je Etappe, Konflikte verlangen eine Bestätigung (Reg. C-055).
// Nach dem Öffnen lädt die Tafel sofort den Ist-Stand (Entwurf 5.1). Sprung aus dem Auftrag:
// `request.payload` mit `{ date, departmentId, taskId }`.

interface TaskFailure {
  label: string
  message: string
  /** Die Etappe wurde inzwischen geändert (veraltete Versionsmarke). */
  isConflict: boolean
}

interface SaveJob {
  taskId: string
  label: string
  version: number
  change: BoardTaskChange
  /** Namen der Ressourcen je Schlüssel, für die Texte der Konflikte. */
  names: Record<string, string>
  /** Die Etappe erhält neue Ressourcen: Sie wird vor den übrigen gespeichert (Entwurf 5.3, «Ziel zuerst»). */
  adds: boolean
}

interface SaveOutcome {
  saved: string[]
  failed: Record<string, TaskFailure>
  conflicted: { job: SaveJob; texts: string[] }[]
  fresh: Board | null
}

interface Notice {
  tone: 'info' | 'success' | 'warning'
  text: string
}

const emptySet: ReadonlySet<string> = new Set()
const emptyLoad: ResourceLoad = { bars: new Map(), overlapping: new Set(), conflicts: new Map() }
const byNumber: TypeLookupOptions = { order: 'Number' }
const fiveMinutes = 5 * 60_000

const plural = (count: number, one: string, many: string): string => `${count} ${count === 1 ? one : many}`

const omit = <T,>(record: Record<string, T>, key: string): Record<string, T> => {
  if (record[key] === undefined) {
    return record
  }
  const rest = { ...record }
  delete rest[key]
  return rest
}

/** Ressource zu einer Zuteilung, wenn sie nicht (mehr) in der Liste der Tafel steht. */
const resourceOfAssignment = (assignment: BoardAssignment): BoardResource => ({
  resourceKind: assignment.resourceKind,
  resourceId: assignment.resourceId,
  name: assignment.resourceName,
  group: 0,
  departmentId: null,
  isPartnerDepartment: false,
  mainFunctionId: assignment.functionId,
  points: 0,
  sortOrder: 0,
  mobile: assignment.mobile,
  isNotified: false,
})

export function SchedulingBoardPage({ active, onDirtyChange, request, openScreen }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Tafel nur lesbar; die API prüft dieselben Rechte noch einmal.
  const { hasPermission, session } = useAuth()
  const canView = hasPermission(boardPermissions.view)
  const canEdit = hasPermission(boardPermissions.edit)
  const isAdministrator = session?.isAdministrator === true
  const ownDepartment = session?.department ?? null
  const { settings, update: updateSettings } = useBoardSettings()
  const today = todayIso()

  const [date, setDate] = useState(today)
  const [chosenDepartmentId, setChosenDepartmentId] = useState(ownDepartment?.id ?? '')
  const [selectedTaskId, setSelectedTaskId] = useState<string | null>(null)
  const [checkedIds, setCheckedIds] = useState<ReadonlySet<string>>(emptySet)
  const [selectedKeys, setSelectedKeys] = useState<ReadonlySet<string>>(emptySet)
  const [failures, setFailures] = useState<Record<string, TaskFailure>>({})
  const [pageError, setPageError] = useState<string | null>(null)
  const [notice, setNotice] = useState<Notice | null>(null)
  const [timeDialogId, setTimeDialogId] = useState<string | null>(null)
  const [setTimeId, setSetTimeId] = useState<string | null>(null)
  const [seriesTask, setSeriesTask] = useState<{ orderId: string; taskId: string } | null>(null)
  const [conflictPrompt, setConflictPrompt] = useState<{ job: SaveJob; texts: string[] }[] | null>(null)
  const [pendingTaskId, setPendingTaskId] = useState<string | null>(null)
  const [printing, setPrinting] = useState(false)
  const [middleWidth, setMiddleWidth] = useState(0)
  const [splitDrag, setSplitDrag] = useState<number | null>(null)

  const view = settings.view
  const days = view === 'week' ? 7 : 1
  const from = view === 'week' ? startOfWeek(date) : date
  const last = addDays(from, days - 1)

  // ---- Lesen -----------------------------------------------------------------------------------

  const capabilitiesQuery = useQuery({ queryKey: boardCapabilitiesQueryKey, queryFn: boardApi.capabilities, enabled: canView, staleTime: fiveMinutes, retry: false })
  const capabilities = capabilitiesQuery.data ?? defaultCapabilities

  const departmentsQuery = useQuery({ queryKey: boardDepartmentsQueryKey, queryFn: () => departmentsApi.options({ schedulingOnly: true }), staleTime: fiveMinutes })
  const departments = useMemo(() => (departmentsQuery.data ?? []).filter((entry) => !entry.isDeleted), [departmentsQuery.data])
  // Vorgabe ist der Bereich des Benutzers; ein Administrator ohne Bereich beginnt beim ersten Dispositionsbereich.
  const departmentId = chosenDepartmentId !== '' ? chosenDepartmentId : isAdministrator ? (departments[0]?.id ?? '') : ''
  const department = departments.find((entry) => entry.id === departmentId)

  const boardKey = boardQueryKey(from, departmentId, days)
  const boardQuery = useQuery({
    queryKey: boardKey,
    queryFn: () => boardApi.get(from, departmentId, days),
    enabled: canView && departmentId !== '',
    staleTime: 30_000,
    refetchOnWindowFocus: false,
  })
  // Bewilligungen des Bedarfs: Der Server liefert die Nummer, die Bezeichnung steht in der Typenliste (1047).
  const licenseQuery = useQuery({
    queryKey: typeLookupQueryKey(boardTypeGroups.license, byNumber),
    queryFn: () => typesApi.lookup(boardTypeGroups.license, byNumber),
    staleTime: fiveMinutes,
  })
  const board = useMemo(() => {
    const names = new Map((licenseQuery.data ?? []).map((type) => [type.number, type.name]))
    return withLicenseNames(boardQuery.data, (number) => names.get(number) ?? `Bewilligung ${number}`)
  }, [boardQuery.data, licenseQuery.data])
  const loading = boardQuery.isFetching

  const employeeLeaveQuery = useQuery({
    queryKey: typeLookupQueryKey(boardTypeGroups.employeeLeave, byNumber),
    queryFn: () => typesApi.lookup(boardTypeGroups.employeeLeave, byNumber),
    staleTime: fiveMinutes,
  })
  const vehicleLeaveQuery = useQuery({
    queryKey: typeLookupQueryKey(boardTypeGroups.vehicleLeave, byNumber),
    queryFn: () => typesApi.lookup(boardTypeGroups.vehicleLeave, byNumber),
    staleTime: fiveMinutes,
  })
  const addressKindQuery = useQuery({
    queryKey: typeLookupQueryKey(boardTypeGroups.addressKind, byNumber),
    queryFn: () => typesApi.lookup(boardTypeGroups.addressKind, byNumber),
    staleTime: fiveMinutes,
  })
  const employeeLeaveTypes = useMemo(() => employeeLeaveQuery.data ?? [], [employeeLeaveQuery.data])
  const vehicleLeaveTypes = useMemo(() => vehicleLeaveQuery.data ?? [], [vehicleLeaveQuery.data])

  /** Art eines Ausfalls wie im Original (Reg. C-053): Kürzel und Bezeichnung; fehlt die Art, «Ausfall». */
  const leaveLabelOf = useCallback(
    (absence: BoardAbsence): LeaveLabel => {
      const types = isPersonKind(absence.resourceKind) ? employeeLeaveTypes : vehicleLeaveTypes
      const type = absence.leaveType === null ? undefined : types.find((entry) => entry.number === absence.leaveType)
      return {
        code: absence.leaveAbbreviation !== '' ? absence.leaveAbbreviation : (type?.abbreviation ?? ''),
        name: absence.leaveName !== '' ? absence.leaveName : (type?.name ?? 'Ausfall'),
      }
    },
    [employeeLeaveTypes, vehicleLeaveTypes],
  )

  const addressKindName = useCallback((kind: number): string => addressKindQuery.data?.find((entry) => entry.number === kind)?.name ?? '', [addressKindQuery.data])

  // ---- Entwürfe und was die Tafel daraus zeigt -------------------------------------------------

  const { entries, update: updateDraft, discard: discardDraft } = useBoardDraft()

  const functionNames = useMemo(() => new Map((board?.functions ?? []).map((entry) => [entry.id, entry.name])), [board])
  const functionName = useCallback((id: string) => functionNames.get(id) ?? '', [functionNames])

  const allViews = useMemo(() => {
    if (board === undefined) {
      return []
    }
    const seen = new Set<string>()
    const result: ViewTask[] = []
    for (const task of [...board.tasks, ...board.untimedTasks]) {
      if (!seen.has(task.taskId)) {
        seen.add(task.taskId)
        result.push(viewOf(task, entries[task.taskId], functionName))
      }
    }
    return result
  }, [board, entries, functionName])

  const viewsById = useMemo(() => new Map(allViews.map((entry) => [entry.task.taskId, entry])), [allViews])
  /** Etappen mit Zeit im Zeitraum der Tafel, in der Reihenfolge des Servers (Regel R-04). */
  const timedViews = useMemo(
    () => allViews.filter((entry) => entry.window !== null && dateRangesOverlap(entry.draft.dateFrom, lastDateOf(entry.draft), from, last)),
    [allViews, from, last],
  )
  const untimedViews = useMemo(() => allViews.filter((entry) => entry.window === null), [allViews])
  const dirtyViews = useMemo(() => allViews.filter((entry) => entry.dirty), [allViews])
  const isDirty = dirtyViews.length > 0
  const outdatedCount = dirtyViews.filter((entry) => entry.outdated).length

  const resourcesByKey = useMemo(() => new Map((board?.resources ?? []).map((entry) => [resourceKeyOf(entry.resourceKind, entry.resourceId), entry])), [board])
  const load = useMemo(() => (board === undefined ? emptyLoad : buildResourceLoad(board, timedViews, from, days, leaveLabelOf)), [board, timedViews, from, days, leaveLabelOf])
  const conflictIds = useMemo(() => new Set(load.conflicts.keys()), [load])
  const errorIds = useMemo(() => new Set(Object.keys(failures)), [failures])

  const selectedView = selectedTaskId === null ? null : (viewsById.get(selectedTaskId) ?? null)
  const selectedDemand = useMemo(() => (selectedView === null ? [] : demandOf(selectedView.task, selectedView.draft, functionName)), [selectedView, functionName])
  const siblings = useMemo(
    () =>
      selectedView === null
        ? []
        : allViews.filter((entry) => entry.task.orderId === selectedView.task.orderId && entry.task.taskId !== selectedView.task.taskId && entry.draft.resources.length > 0),
    [allViews, selectedView],
  )
  const locations = useMemo(
    () =>
      (department?.locations ?? [])
        .filter((entry) => !entry.isDeleted)
        .map((entry) => ({ id: entry.id, name: entry.abbreviation !== '' && entry.abbreviation !== entry.name ? `${entry.abbreviation} – ${entry.name}` : entry.name })),
    [department],
  )

  // ---- Masse und Zeitachse ---------------------------------------------------------------------

  const middleRef = useRef<HTMLDivElement | null>(null)
  useLayoutEffect(() => {
    const element = middleRef.current
    if (element === null) {
      return undefined
    }
    const measure = () => setMiddleWidth(Math.round(element.clientWidth))
    measure()
    if (typeof ResizeObserver === 'undefined') {
      return undefined
    }
    const observer = new ResizeObserver(measure)
    observer.observe(element)
    return () => observer.disconnect()
  }, [])

  const headWidth = headWidthFor(middleWidth)
  // Sichtbare Breite der Zeitspalte: Mitte ohne Zeilenkopf, die beiden schmalen Spalten und den Rollbalken.
  const timeWidth = Math.max(0, middleWidth - headWidth - flagsWidth - 16)
  const { scale: dayScale, setUnit } = useTimeScale(settings.unitMinutes, timeWidth)
  const weekDayWidth = Math.max(weekDayMinWidth, Math.floor(timeWidth / 7))
  const weekScale = useMemo<TimeScale>(() => ({ unitMinutes: 720, pxPerUnit: weekDayWidth / 2 }), [weekDayWidth])
  const scale = view === 'week' ? weekScale : dayScale
  const scroll = useSyncedScrollLeft()

  // Beim Öffnen und beim Wechsel der Ansicht steht der Tag bei 06:00, wenn er breiter ist als die Spalte.
  const scrolledFor = useRef('')
  useEffect(() => {
    if (middleWidth === 0 || scrolledFor.current === view) {
      return
    }
    scrolledFor.current = view
    scroll.scrollTo(view === 'day' && dayWidthOf(dayScale) > timeWidth + 1 ? minutesToX(6 * 60, dayScale) : 0)
  }, [view, middleWidth, dayScale, timeWidth, scroll])

  const onUnitChange = (unit: TimeUnit) => {
    setUnit(unit)
    updateSettings({ unitMinutes: unit })
  }

  const split = splitDrag ?? settings.split
  const startSplitDrag = (event: PointerEvent<HTMLDivElement>) => {
    const height = middleRef.current?.clientHeight ?? 0
    if (height <= 0) {
      return
    }
    const start = settings.split
    const at = (dy: number) => clamp(start + dy / height, 0.2, 0.8)
    beginPointerDrag(
      event,
      {
        onMove: (_dx, dy) => setSplitDrag(at(dy)),
        onEnd: (_dx, dy) => {
          setSplitDrag(null)
          updateSettings({ split: at(dy) })
        },
        onCancel: () => setSplitDrag(null),
      },
      2,
    )
  }
  const onSplitKeyDown = (event: ReactKeyboardEvent<HTMLDivElement>) => {
    if (event.key === 'ArrowUp' || event.key === 'ArrowDown') {
      event.preventDefault()
      updateSettings({ split: clamp(settings.split + (event.key === 'ArrowUp' ? -0.05 : 0.05), 0.2, 0.8) })
    }
  }

  // ---- Wechsel von Tag, Bereich und Ansicht ----------------------------------------------------

  const clearMessages = useCallback(() => {
    setFailures({})
    setPageError(null)
    setNotice(null)
  }, [])

  /** Vor jedem Wechsel und vor dem Neuladen: ungespeicherte Änderungen nur nach Rückfrage verwerfen (Entwurf 5). */
  const leave = (): boolean => {
    if (isDirty && !confirmDiscard()) {
      return false
    }
    discardDraft()
    clearMessages()
    setCheckedIds(emptySet)
    return true
  }

  const onDateChange = (next: string) => {
    if (next !== date && leave()) {
      setDate(next)
    }
  }
  const onStep = (direction: -1 | 1) => onDateChange(addDays(date, direction * days))
  const onDepartmentChange = (next: string) => {
    if (next !== departmentId && leave()) {
      setChosenDepartmentId(next)
      setSelectedTaskId(null)
      setSelectedKeys(emptySet)
    }
  }
  const onViewChange = (next: BoardViewMode) => {
    if (next !== view && leave()) {
      updateSettings({ view: next })
    }
  }
  /** «Manuelles disponieren» (und «Disponieren»): lädt den Ist-Stand neu. */
  const onLoad = () => {
    if (leave()) {
      void boardQuery.refetch()
    }
  }
  /** «Aktuellen Stand laden»: verwirft die Eingaben und liest neu. */
  const reload = (taskIds?: readonly string[]) => {
    discardDraft(taskIds)
    clearMessages()
    void boardQuery.refetch()
  }

  // ---- Schreibende Aufrufe ----------------------------------------------------------------------

  const save = useMutation({
    // Nacheinander, jede Etappe mit ihrer eigenen Versionsmarke. Was gelingt, ist gespeichert.
    mutationFn: async (run: { jobs: SaveJob[]; accept: boolean; invalid: Record<string, TaskFailure> }): Promise<SaveOutcome> => {
      const outcome: SaveOutcome = { saved: [], failed: { ...run.invalid }, conflicted: [], fresh: null }
      for (const job of run.jobs) {
        try {
          await boardApi.saveTask(job.taskId, job.version, job.change, run.accept)
          outcome.saved.push(job.taskId)
        } catch (reason) {
          const error = toApiError(reason)
          if (!run.accept && isConflictsRejection(error)) {
            let texts: string[]
            try {
              const conflicts = await boardApi.checkConflicts(job.taskId, job.change.dateFrom, job.change.dateTo, job.change.resources)
              texts = conflicts.map((entry) => {
                const name = job.names[resourceKeyOf(entry.resourceKind, entry.resourceId)] ?? ''
                return name === '' ? entry.text : `${name}: ${entry.text}`
              })
            } catch {
              texts = error.details.map((detail) => detail.message)
            }
            outcome.conflicted.push({ job, texts })
          } else {
            const messages = error.details.length > 1 ? `${error.message} ${error.details.map((detail) => detail.message).join(' ')}` : error.message
            outcome.failed[job.taskId] = { label: job.label, message: messages, isConflict: error.isConflict && !isConflictsRejection(error) }
          }
        }
      }
      if (outcome.saved.length > 0) {
        try {
          outcome.fresh = await boardApi.get(from, departmentId, days)
        } catch {
          outcome.fresh = null
        }
      }
      return outcome
    },
    onSuccess: (outcome) => {
      if (outcome.fresh !== null) {
        queryClient.setQueryData(boardKey, outcome.fresh)
      } else if (outcome.saved.length > 0) {
        void queryClient.invalidateQueries({ queryKey: boardKey })
      }
      if (outcome.saved.length > 0) {
        // Die Maske «Auftrag» zeigt dieselben Etappen und Zuteilungen.
        void queryClient.invalidateQueries({ queryKey: ordersQueryKey })
      }
      discardDraft(outcome.saved)
      setFailures(outcome.failed)
      setPageError(null)
      setConflictPrompt(outcome.conflicted.length > 0 ? outcome.conflicted : null)
      const failedCount = Object.keys(outcome.failed).length
      setNotice(
        outcome.saved.length > 0 && failedCount === 0 && outcome.conflicted.length === 0
          ? { tone: 'success', text: `${plural(outcome.saved.length, 'Bestellung', 'Bestellungen')} gespeichert.` }
          : null,
      )
    },
    onError: (reason) => setPageError(toApiError(reason).message),
  })

  const bulk = useMutation({
    mutationFn: (run: { tasks: { taskId: string; version: number; label: string }[]; mode: BoardTaskMode }) =>
      boardApi.setTasksState(
        run.tasks.map((entry) => ({ taskId: entry.taskId, version: entry.version })),
        run.mode,
      ),
    onSuccess: (results, run) => {
      const failed: Record<string, TaskFailure> = {}
      for (const result of results) {
        if (!result.succeeded) {
          failed[result.taskId] = { label: run.tasks.find((entry) => entry.taskId === result.taskId)?.label ?? '', message: result.message ?? 'Nicht ausgeführt.', isConflict: false }
        }
      }
      const done = run.tasks.length - Object.keys(failed).length
      setFailures(failed)
      setPageError(null)
      setNotice({ tone: done > 0 ? 'success' : 'warning', text: `${done} von ${plural(run.tasks.length, 'Bestellung', 'Bestellungen')} ${run.mode === boardTaskModes.locked ? 'disponiert' : 'zurückgesetzt'}.` })
      void queryClient.invalidateQueries({ queryKey: boardKey })
      void queryClient.invalidateQueries({ queryKey: ordersQueryKey })
    },
    onError: (reason) => setPageError(toApiError(reason).message),
  })

  const busy = save.isPending || bulk.isPending
  const canSave = canEdit && isDirty && !busy
  /** Während gespeichert wird, bleibt die Tafel unverändert: Der gespeicherte Stand ersetzt danach die Entwürfe. */
  const mayEdit = canEdit && !busy

  // ---- Änderungen am Entwurf --------------------------------------------------------------------

  const change = useCallback(
    (target: ViewTask, apply: (draft: TaskDraft) => TaskDraft) => {
      updateDraft(target.task, apply)
      setFailures((current) => omit(current, target.task.taskId))
    },
    [updateDraft],
  )

  const refuse = (text: string) => setNotice({ tone: 'warning', text })

  /** Teilt Ressourcen einer Etappe zu (Entwurf 5.3; Regeln R-10, R-11, R-13, R-25). */
  const assign = (keys: readonly string[], taskId: string | null) => {
    if (!mayEdit) {
      return
    }
    if (keys.length === 0) {
      refuse('Bitte zuerst eine Ressource wählen.')
      return
    }
    const target = taskId === null ? undefined : viewsById.get(taskId)
    if (target === undefined) {
      refuse('Bitte zuerst eine Bestellung wählen.')
      return
    }
    const reason = assignBlockReason(target)
    if (reason !== null) {
      refuse(reason)
      return
    }
    const present = new Set(target.draft.resources.map((entry) => resourceKeyOf(entry.resourceKind, entry.resourceId)))
    const resources = keys.flatMap((key) => {
      const resource = resourcesByKey.get(key)
      return resource !== undefined && !present.has(key) ? [resource] : []
    })
    if (resources.length === 0) {
      refuse(keys.length === 1 ? 'Die Ressource ist dieser Bestellung bereits zugeteilt.' : 'Die gewählten Ressourcen sind dieser Bestellung bereits zugeteilt.')
      return
    }
    change(target, (draft) => withResources(draft, resources))
    setSelectedTaskId(target.task.taskId)
    setNotice(null)
  }

  /** Verschiebt eine Zuteilung auf eine andere Etappe: Entfernen in der Quelle, Zuteilen im Ziel mit derselben Funktion. */
  const moveAssignment = (fromTaskId: string, key: string, toTaskId: string) => {
    const source = viewsById.get(fromTaskId)
    const target = viewsById.get(toTaskId)
    const assignment = source?.draft.resources.find((entry) => resourceKeyOf(entry.resourceKind, entry.resourceId) === key)
    if (!mayEdit || source === undefined || target === undefined || assignment === undefined || fromTaskId === toTaskId) {
      return
    }
    const reason = assignBlockReason(target)
    if (reason !== null) {
      refuse(reason)
      return
    }
    if (!canChange(source) || assignment.isProtected) {
      refuse(`${source.number} – die Zuteilung lässt sich nicht entfernen.`)
      return
    }
    if (target.draft.resources.some((entry) => resourceKeyOf(entry.resourceKind, entry.resourceId) === key)) {
      refuse('Die Ressource ist dieser Bestellung bereits zugeteilt.')
      return
    }
    const resource = resourcesByKey.get(key) ?? resourceOfAssignment(assignment)
    change(target, (draft) => withResources(draft, [resource], () => assignment.functionId))
    change(source, (draft) => withoutResource(draft, key))
    setSelectedTaskId(toTaskId)
    setNotice(null)
  }

  /** Verschiebt eine Etappe um ganze Tage (Wochenansicht; Entwurf 5.2). Sie bleibt im Zeitraum der Tafel. */
  const moveDay = (target: ViewTask, shift: number) => {
    if (!mayEdit || shift === 0) {
      return
    }
    if (!canMoveDay(target)) {
      refuse(`${target.number} lässt sich nicht mehr auf einen anderen Tag verschieben.`)
      return
    }
    if (!dateRangesOverlap(addDays(target.draft.dateFrom, shift), addDays(lastDateOf(target.draft), shift), from, last)) {
      refuse('Verschieben über die gezeigte Woche hinaus: bitte zuerst die Woche wechseln.')
      return
    }
    change(target, (draft) => withDayShift(draft, shift))
    setNotice(null)
  }

  const onBarChange = (target: ViewTask, window: MinuteWindow) => {
    if (mayEdit && canChange(target)) {
      change(target, (draft) => withBarWindow(draft, window))
    }
  }
  const onToggleSlip = (target: ViewTask) => {
    if (mayEdit && canChange(target)) {
      change(target, (draft) => ({ ...draft, isOpportunitySlip: !draft.isOpportunitySlip }))
    }
  }
  const onToggleTransfer = (target: ViewTask) => {
    if (mayEdit && canToggleTransfer(target)) {
      change(target, (draft) => ({ ...draft, transferStatus: draft.transferStatus === transferStatus.none ? transferStatus.marked : transferStatus.none }))
    }
  }
  const onCopyFrom = (sourceId: string) => {
    const source = viewsById.get(sourceId)
    if (source === undefined || selectedView === null || !mayEdit) {
      return
    }
    const reason = assignBlockReason(selectedView)
    if (reason !== null) {
      refuse(reason)
      return
    }
    // «Zuteilungen übernehmen von …» (Entwurf 5.3): Ressourcen, Funktionen und Leiter; Zeiten nach R-11.
    const functions = new Map(source.draft.resources.map((entry) => [resourceKeyOf(entry.resourceKind, entry.resourceId), entry.functionId]))
    const leader = source.draft.resources.find((entry) => entry.isLeader)
    change(selectedView, (draft) => {
      const next = withResources(
        draft,
        source.draft.resources.map((entry) => resourcesByKey.get(resourceKeyOf(entry.resourceKind, entry.resourceId)) ?? resourceOfAssignment(entry)),
        (resource) => functions.get(resourceKeyOf(resource.resourceKind, resource.resourceId)) ?? resource.mainFunctionId,
      )
      return leader !== undefined && !next.resources.some((entry) => entry.isLeader) ? withResourcePatch(next, resourceKeyOf(leader.resourceKind, leader.resourceId), { isLeader: true }) : next
    })
  }

  const openTimeDialog = (target: ViewTask) => {
    if (!mayEdit || !canChange(target)) {
      return
    }
    setSelectedTaskId(target.task.taskId)
    // Eine Etappe ohne Zeit erhält ihre Zeiten über «Zeit festlegen und disponieren» (mit dem Tag der Tafel).
    if (target.window === null) {
      setSetTimeId(target.task.taskId)
    } else {
      setTimeDialogId(target.task.taskId)
    }
  }
  const onTimesConfirmed = (times: TaskTimes) => {
    const target = timeDialogId === null ? undefined : viewsById.get(timeDialogId)
    setTimeDialogId(null)
    if (target !== undefined) {
      change(target, (draft) => withTimes(draft, times))
    }
  }
  const onFirstTimesConfirmed = (times: TaskTimes) => {
    const target = setTimeId === null ? undefined : viewsById.get(setTimeId)
    setSetTimeId(null)
    if (target !== undefined) {
      change(target, (draft) => withFirstTimes(draft, date, times))
      setSelectedTaskId(target.task.taskId)
    }
  }

  // ---- Auswahl ----------------------------------------------------------------------------------

  const selectTask = (taskId: string, how: SelectHow) => {
    if (how === 'toggle') {
      setCheckedIds((current) => {
        const next = new Set(current)
        if (!next.delete(taskId)) {
          next.add(taskId)
        }
        return next
      })
    } else if (how === 'range' && selectedTaskId !== null) {
      const ids = timedViews.map((entry) => entry.task.taskId)
      const a = ids.indexOf(selectedTaskId)
      const b = ids.indexOf(taskId)
      if (a >= 0 && b >= 0) {
        setCheckedIds(new Set(ids.slice(Math.min(a, b), Math.max(a, b) + 1)))
      }
    } else {
      setCheckedIds(emptySet)
    }
    setSelectedTaskId(taskId)
  }

  const openDetail = (taskId: string) => {
    setSelectedTaskId(taskId)
    updateSettings({ detailOpen: true })
  }

  const openOrder = (target: ViewTask) => {
    const result = openScreen?.('Order', { recordId: target.task.orderId })
    if (result !== 'opened') {
      setNotice({ tone: 'info', text: result === 'denied' ? 'Sie haben keinen Zugriff auf die Maske «Auftrag».' : 'Die Maske «Auftrag» lässt sich nicht öffnen.' })
    }
  }

  // ---- Ziehen und Fallenlassen ------------------------------------------------------------------

  const hintFor = (state: BoardDragState): BoardDragHint | null => {
    if (state.drag.kind === 'task') {
      return state.day === null ? null : { text: `Verschieben auf ${formatDayShort(state.day)}`, blocked: false }
    }
    const target = state.taskId === null ? undefined : viewsById.get(state.taskId)
    if (target === undefined || (state.drag.kind === 'assignment' && state.drag.fromTaskId === state.taskId)) {
      return null
    }
    const reason = assignBlockReason(target)
    return reason !== null ? { text: reason, blocked: true } : { text: `Zuteilen: ${target.number}`, blocked: false }
  }

  const onDrop = (dropped: BoardDrag, target: BoardDropTarget) => {
    if (dropped.kind === 'resources') {
      if (target.taskId !== null) {
        assign(dropped.keys, target.taskId)
      }
    } else if (dropped.kind === 'assignment') {
      if (target.taskId !== null && target.taskId !== dropped.fromTaskId) {
        moveAssignment(dropped.fromTaskId, dropped.key, target.taskId)
      }
    } else if (target.day !== null) {
      const moved = viewsById.get(dropped.taskId)
      if (moved !== undefined) {
        moveDay(moved, diffDays(dropped.day, target.day))
      }
    }
  }

  const drag = useBoardDrag({ hintFor, onDrop })

  const startResourceDrag = (event: PointerEvent<Element>, keys: string[]) => {
    const first = keys[0] === undefined ? undefined : resourcesByKey.get(keys[0])
    drag.start(event, { kind: 'resources', keys, label: keys.length === 1 ? (first?.name ?? 'Ressource') : `${keys.length} Ressourcen` })
  }
  const startJobDrag = (event: PointerEvent<Element>, taskId: string, key: string, label: string) => drag.start(event, { kind: 'assignment', fromTaskId: taskId, key, label })
  const startTaskDrag = (event: PointerEvent<Element>, target: ViewTask, day: string) => drag.start(event, { kind: 'task', taskId: target.task.taskId, day, label: target.label })

  // ---- Speichern --------------------------------------------------------------------------------


  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    if (!canSave) {
      return
    }
    const jobs: SaveJob[] = []
    const invalid: Record<string, TaskFailure> = {}
    const losing: string[] = []
    for (const entry of dirtyViews) {
      const message = checkDraft(entry)
      if (message !== null) {
        invalid[entry.task.taskId] = { label: entry.label, message, isConflict: false }
        continue
      }
      if (losesAssignments(entry)) {
        losing.push(entry.label)
      }
      const known = new Set(entry.task.assignments.map((assignment) => resourceKeyOf(assignment.resourceKind, assignment.resourceId)))
      jobs.push({
        taskId: entry.task.taskId,
        label: entry.label,
        version: entry.baseVersion,
        change: changeOf(entry.draft),
        names: Object.fromEntries(entry.draft.resources.map((resource) => [resourceKeyOf(resource.resourceKind, resource.resourceId), resource.resourceName])),
        adds: entry.draft.resources.some((resource) => !known.has(resourceKeyOf(resource.resourceKind, resource.resourceId))),
      })
    }
    // Regel R-18: An einer offenen Etappe bleiben nur Wünsche; das Original verwarf die Zuteilungen stillschweigend.
    if (
      losing.length > 0 &&
      !window.confirm(
        `Diese Bestellungen sind weder gesperrt noch «Tmp». Ihre Zuteilungen werden nicht gespeichert, nur Wünsche bleiben:\n\n${losing.slice(0, 10).join('\n')}${losing.length > 10 ? '\n…' : ''}\n\nTrotzdem speichern?`,
      )
    ) {
      return
    }
    setNotice(null)
    if (jobs.length === 0) {
      setFailures(invalid)
      return
    }
    jobs.sort((a, b) => Number(b.adds) - Number(a.adds))
    startSave({ jobs, accept: false, invalid })
  }, [canSave, dirtyViews, startSave])

  /** «Trotzdem zuteilen»: speichert die Etappen mit Konflikten mit Bestätigung (Regel R-24). */
  const onAcceptConflicts = () => {
    if (conflictPrompt === null) {
      return
    }
    // Der Stand der Entwürfe gilt, nicht der beim ersten Versuch: Die Versionsmarke ist dieselbe geblieben.
    const jobs = conflictPrompt.map((entry) => entry.job)
    save.mutate({ jobs, accept: true, invalid: failures })
  }

  const bulkTargets = (checkedIds.size > 0 ? [...checkedIds] : selectedTaskId !== null ? [selectedTaskId] : []).flatMap((id) => {
    const target = viewsById.get(id)
    return target === undefined ? [] : [target]
  })
  /** «Auftrag disponieren» und «Auftragsstatus zurücksetzen» (Optionen; Entwurf 5.2): je Etappe ein Befehl, Ergebnis je Etappe. */
  const runBulk = (mode: BoardTaskMode) => {
    if (!canEdit || bulkTargets.length === 0 || busy) {
      return
    }
    if (bulkTargets.some((entry) => entry.dirty)) {
      refuse('Die gewählten Bestellungen enthalten ungespeicherte Änderungen. Bitte zuerst speichern.')
      return
    }
    if (
      mode === boardTaskModes.reset &&
      !window.confirm(`Soll der Status von ${plural(bulkTargets.length, 'Bestellung', 'Bestellungen')} zurückgesetzt werden? Zuteilungen ohne Wunsch-Kennzeichen entfallen.`)
    ) {
      return
    }
    setNotice(null)
    bulk.mutate({ tasks: bulkTargets.map((entry) => ({ taskId: entry.task.taskId, version: entry.task.version, label: entry.label })), mode })
  }

  // ---- Drucken: Dialog «Disposition Liste wählen» des Pakets D6 (Entwurf 5.6) ---------------------

  const onPrint = useMemo(() => (departmentId === '' ? null : () => setPrinting(true)), [departmentId])

  // ---- Anfragen anderer Masken -----------------------------------------------------------------

  useScreenRequest(request, (next) => {
    const payload = next.payload ?? {}
    const text = (key: string) => (typeof payload[key] === 'string' && payload[key] !== '' ? (payload[key] as string) : null)
    const taskId = text('taskId') ?? (next.recordId !== undefined && next.recordId !== '' ? next.recordId : null)
    const nextDate = isIsoDate(payload.date) ? payload.date : null
    const nextDepartment = text('departmentId')
    if (next.action !== undefined || (taskId === null && nextDate === null && nextDepartment === null)) {
      return
    }
    if (isDirty && !confirmDiscard()) {
      return
    }
    discardDraft()
    clearMessages()
    setCheckedIds(emptySet)
    if (nextDate !== null) {
      setDate(nextDate)
    }
    // Einen fremden Bereich öffnet nur ein Administrator (Regel R-09); sonst bleibt der eigene.
    if (nextDepartment !== null && (isAdministrator || nextDepartment === ownDepartment?.id)) {
      setChosenDepartmentId(nextDepartment)
    }
    if (view !== 'day') {
      updateSettings({ view: 'day' })
    }
    setPendingTaskId(taskId)
  })

  // Die Etappe aus der Anfrage wählen, sobald die Tafel sie geladen hat.
  useEffect(() => {
    if (pendingTaskId === null || board === undefined) {
      return
    }
    setPendingTaskId(null)
    if (board.tasks.some((task) => task.taskId === pendingTaskId)) {
      setSelectedTaskId(pendingTaskId)
    } else if (board.untimedTasks.some((task) => task.taskId === pendingTaskId)) {
      setSelectedTaskId(pendingTaskId)
      updateSettings({ resourceTab: 'untimed' })
    } else {
      setNotice({ tone: 'info', text: 'Die Bestellung steht an diesem Tag und in diesem Bereich nicht in der Tafel.' })
    }
  }, [pendingTaskId, board, updateSettings])

  // ---- Tastatur, Rahmen, Browser ---------------------------------------------------------------

  // Ctrl+S speichert, Ctrl+P druckt – nur in der sichtbaren Maske.
  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if (!(event.ctrlKey || event.metaKey) || event.altKey) {
        return
      }
      const key = event.key.toLowerCase()
      if (key === 's') {
        event.preventDefault()
        onSave()
      } else if (key === 'p' && onPrint !== null) {
        event.preventDefault()
        onPrint()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active, onSave, onPrint])

  useEffect(() => {
    onDirtyChange?.(isDirty)
  }, [isDirty, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])

  useEffect(() => {
    if (!isDirty) {
      return
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [isDirty])

  // ---- Ausgabe ----------------------------------------------------------------------------------

  const options: BoardOptionItem[] = [
    { key: 'legend', label: 'Legende', checked: settings.legendOpen, onSelect: () => updateSettings({ legendOpen: !settings.legendOpen }) },
    { key: 'detail', label: 'Auftragsausführung', checked: settings.detailOpen, onSelect: () => updateSettings({ detailOpen: !settings.detailOpen }) },
    { key: 'tips', label: 'Zeit-Informationstips anzeigen', checked: settings.showTips, onSelect: () => updateSettings({ showTips: !settings.showTips }) },
    { key: 'all', label: 'Alle auswählen', separated: true, disabled: timedViews.length === 0, onSelect: () => setCheckedIds(new Set(timedViews.map((entry) => entry.task.taskId))) },
    { key: 'none', label: 'Auswahl aufheben', disabled: checkedIds.size === 0, onSelect: () => setCheckedIds(emptySet) },
    { key: 'schedule', label: 'Auftrag disponieren', separated: true, disabled: !canEdit || busy || bulkTargets.length === 0, onSelect: () => runBulk(boardTaskModes.locked) },
    { key: 'reset', label: 'Auftragsstatus zurücksetzen', disabled: !canEdit || busy || bulkTargets.length === 0, onSelect: () => runBulk(boardTaskModes.reset) },
    {
      key: 'time',
      label: 'Ausführungszeit ändern',
      separated: true,
      disabled: !canEdit || selectedView === null || !canChange(selectedView),
      onSelect: () => selectedView !== null && openTimeDialog(selectedView),
    },
  ]

  const departmentOptions = useMemo(() => {
    const list = departments.map((entry) => ({ id: entry.id, label: `${entry.number} ${entry.name}` }))
    // Der eigene Bereich bleibt beschriftet, auch wenn er kein Dispositionsbereich (mehr) ist.
    if (ownDepartment !== null && departmentId === ownDepartment.id && !list.some((entry) => entry.id === ownDepartment.id)) {
      list.push({ id: ownDepartment.id, label: `${ownDepartment.number} ${ownDepartment.name}` })
    }
    return list
  }, [departments, ownDepartment, departmentId])

  const blockReason = useCallback((target: ViewTask) => assignBlockReason(target), [])
  const draggingOnto = drag.state !== null && drag.state.drag.kind !== 'task'
  const detailDrop =
    draggingOnto && selectedView !== null && drag.state?.taskId === selectedView.task.taskId ? (assignBlockReason(selectedView) === null ? 'target' : 'blocked') : 'none'
  const failureList = Object.entries(failures)
  const selectedFailure = selectedTaskId === null ? undefined : failures[selectedTaskId]
  const timeDialogView = timeDialogId === null ? undefined : viewsById.get(timeDialogId)
  const setTimeView = setTimeId === null ? undefined : viewsById.get(setTimeId)
  const conflictItems: ConflictDialogItem[] = (conflictPrompt ?? []).map((entry) => ({ taskId: entry.job.taskId, label: entry.job.label, conflicts: entry.texts }))
  const loadError = boardQuery.error === null ? null : toApiError(boardQuery.error)

  return (
    <Screen>
      <BoardToolbar
        canSave={canSave}
        saving={save.isPending}
        onSave={onSave}
        onPrint={onPrint}
        options={options}
        date={date}
        onStep={onStep}
        onDateChange={onDateChange}
        view={view}
        onViewChange={onViewChange}
        departments={departmentOptions}
        departmentId={departmentId}
        departmentLocked={!isAdministrator}
        onDepartmentChange={onDepartmentChange}
        showProposal={capabilities.proposal}
        onProposal={onLoad}
        onManual={onLoad}
        loading={loading}
        busy={busy}
      />

      {!canView && (
        <Banner tone="neutral" role="status">
          <p className="font-medium">Sie haben kein Recht, die Disposition zu sehen.</p>
        </Banner>
      )}
      {canView && departmentId === '' && !departmentsQuery.isLoading && (
        <Banner tone="neutral" role="status">
          <p className="font-medium">{isAdministrator ? 'Es ist kein Dispositionsbereich eingerichtet.' : 'Ihrem Benutzer ist kein Bereich zugeordnet.'}</p>
        </Banner>
      )}
      {(pageError ?? loadError?.message) && (
        <Banner tone="error" role="alert" action={loadError !== null && pageError === null ? <BannerAction onClick={() => void boardQuery.refetch()}>Erneut laden</BannerAction> : undefined}>
          <p className="font-medium">{pageError ?? loadError?.message}</p>
        </Banner>
      )}
      {failureList.length > 0 && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{plural(failureList.length, 'Bestellung wurde', 'Bestellungen wurden')} nicht gespeichert.</p>
          <ul className="mt-1 list-inside list-disc text-xs">
            {failureList.slice(0, 4).map(([taskId, failure]) => (
              <li key={taskId} className="truncate">
                {failure.label !== '' ? `${failure.label}: ` : ''}
                {failure.message}
              </li>
            ))}
            {failureList.length > 4 && <li>… und {failureList.length - 4} weitere (in der Tafel markiert)</li>}
          </ul>
          {failureList.some(([, failure]) => failure.isConflict) && (
            <BannerAction onClick={() => reload(failureList.filter(([, failure]) => failure.isConflict).map(([taskId]) => taskId))} disabled={busy}>
              Aktuellen Stand laden (Eingaben dieser Bestellungen verwerfen)
            </BannerAction>
          )}
        </Banner>
      )}
      {outdatedCount > 0 && failureList.length === 0 && (
        <Banner tone="warning" role="status">
          <p className="font-medium">{plural(outdatedCount, 'geänderte Bestellung wurde', 'geänderte Bestellungen wurden')} inzwischen von jemand anderem geändert.</p>
          <p className="text-xs">Die eigenen Eingaben beruhen auf dem früheren Stand und sind nicht überschrieben worden.</p>
          <BannerAction onClick={() => reload(dirtyViews.filter((entry) => entry.outdated).map((entry) => entry.task.taskId))} disabled={busy}>
            Aktuellen Stand laden (Eingaben verwerfen)
          </BannerAction>
        </Banner>
      )}
      {canView && !capabilities.orders && (
        <Banner tone="neutral" role="status">
          <p>Die Verbindung zum Auftrag fehlt: Die Tafel zeigt nur Ressourcen und Ausfälle.</p>
        </Banner>
      )}
      {notice !== null && notice.tone !== 'success' && (
        <Banner tone={notice.tone} role="status" action={<BannerAction onClick={() => setNotice(null)}>Schliessen</BannerAction>}>
          <p>{notice.text}</p>
        </Banner>
      )}

      <Split>
        <BoardLegend open={settings.legendOpen} onToggle={() => updateSettings({ legendOpen: !settings.legendOpen })} employeeLeaveTypes={employeeLeaveTypes} vehicleLeaveTypes={vehicleLeaveTypes} />

        <MainPane as="section" aria-label="Tafel">
          <div ref={middleRef} className="flex min-h-0 flex-1 flex-col">
            <div className="flex min-h-0 flex-col" style={{ flex: `${split} 1 0%` }}>
              {view === 'day' ? (
                <TaskGrid
                  views={timedViews}
                  date={from}
                  scale={dayScale}
                  headWidth={headWidth}
                  selectedId={selectedTaskId}
                  checkedIds={checkedIds}
                  conflictIds={conflictIds}
                  errorIds={errorIds}
                  drag={drag.state}
                  blockReason={blockReason}
                  canEdit={mayEdit}
                  showTips={settings.showTips}
                  loading={loading && board === undefined}
                  scroll={scroll}
                  onUnitChange={onUnitChange}
                  onSelect={selectTask}
                  onOpenDetail={openDetail}
                  onOpenOrder={openOrder}
                  onEditTime={openTimeDialog}
                  onBarChange={onBarChange}
                  onToggleSlip={onToggleSlip}
                  onToggleTransfer={onToggleTransfer}
                  onAssignSelected={(target) => assign([...selectedKeys], target.task.taskId)}
                />
              ) : (
                <WeekView
                  views={timedViews}
                  from={from}
                  days={days}
                  today={today}
                  scale={weekScale}
                  dayWidth={weekDayWidth}
                  headWidth={headWidth}
                  selectedId={selectedTaskId}
                  checkedIds={checkedIds}
                  conflictIds={conflictIds}
                  errorIds={errorIds}
                  drag={drag.state}
                  blockReason={blockReason}
                  canEdit={mayEdit}
                  showTips={settings.showTips}
                  loading={loading && board === undefined}
                  scroll={scroll}
                  onSelect={selectTask}
                  onOpenDetail={openDetail}
                  onOpenOrder={openOrder}
                  onEditTime={openTimeDialog}
                  onStartTaskDrag={startTaskDrag}
                  onMoveDay={moveDay}
                  onAssignSelected={(target) => assign([...selectedKeys], target.task.taskId)}
                />
              )}
            </div>
            <div
              role="separator"
              aria-orientation="horizontal"
              aria-label="Teilung zwischen Auftrag und Ressourcen"
              aria-valuemin={20}
              aria-valuemax={80}
              aria-valuenow={Math.round(split * 100)}
              tabIndex={0}
              title="Teilung verstellen (ziehen oder Pfeil auf/ab)"
              onPointerDown={startSplitDrag}
              onKeyDown={onSplitKeyDown}
              className="h-1.5 shrink-0 cursor-row-resize touch-none border-y border-line bg-surface-muted hover:bg-line-strong focus-visible:outline-2 focus-visible:-outline-offset-1 focus-visible:outline-focus"
            />
            <div className="flex min-h-0 flex-col" style={{ flex: `${1 - split} 1 0%` }}>
              <ResourceTabs
                resources={board?.resources ?? []}
                load={load}
                from={from}
                days={days}
                today={today}
                scale={scale}
                headWidth={headWidth}
                tab={settings.resourceTab}
                onTabChange={(tab) => updateSettings({ resourceTab: tab })}
                selectedKeys={selectedKeys}
                onSelectionChange={setSelectedKeys}
                selectedTaskId={selectedTaskId}
                canEdit={mayEdit}
                showTips={settings.showTips}
                loading={loading && board === undefined}
                scroll={scroll}
                onStartResourceDrag={startResourceDrag}
                onStartJobDrag={startJobDrag}
                onAssign={(keys) => assign(keys, selectedTaskId)}
                onSelectTask={(taskId) => selectTask(taskId, 'single')}
                untimedCount={untimedViews.length}
                untimed={
                  <UntimedList
                    views={untimedViews}
                    truncated={board?.untimedTruncated === true}
                    selectedId={selectedTaskId}
                    canEdit={mayEdit}
                    loading={loading && board === undefined}
                    onSelect={(taskId) => selectTask(taskId, 'single')}
                    onSetTime={openTimeDialog}
                  />
                }
              />
            </div>
          </div>
        </MainPane>

        <TaskDetailPanel
          open={settings.detailOpen}
          onToggle={() => updateSettings({ detailOpen: !settings.detailOpen })}
          view={selectedView}
          demand={selectedDemand}
          functions={board?.functions ?? []}
          locations={locations}
          conflicts={selectedTaskId === null ? undefined : load.conflicts.get(selectedTaskId)}
          failure={selectedFailure === undefined ? null : { message: selectedFailure.message, isConflict: selectedFailure.isConflict }}
          canEdit={mayEdit}
          capabilities={capabilities}
          siblings={siblings}
          addressKindName={addressKindName}
          dropState={detailDrop}
          canCreateSeries={hasPermission(orderPermissions.schedule)}
          onModeChange={(mode) => selectedView !== null && change(selectedView, (draft) => ({ ...draft, mode }))}
          onLocationChange={(locationId) => selectedView !== null && change(selectedView, (draft) => ({ ...draft, dispoLocationId: locationId }))}
          onPatchResource={(key, patch) => selectedView !== null && change(selectedView, (draft) => withResourcePatch(draft, key, patch))}
          onRemoveResource={(key) => selectedView !== null && change(selectedView, (draft) => withoutResource(draft, key))}
          onStartAssignmentDrag={(event, key, label) => selectedView !== null && startJobDrag(event, selectedView.task.taskId, key, label)}
          onCopyFrom={onCopyFrom}
          onEditTime={() => selectedView !== null && openTimeDialog(selectedView)}
          onOpenOrder={() => selectedView !== null && openOrder(selectedView)}
          onDiscard={() => {
            if (selectedView !== null) {
              discardDraft([selectedView.task.taskId])
              setFailures((current) => omit(current, selectedView.task.taskId))
            }
          }}
          onReload={() => selectedView !== null && reload([selectedView.task.taskId])}
          onSeries={() => selectedView !== null && setSeriesTask({ orderId: selectedView.task.orderId, taskId: selectedView.task.taskId })}
        />
      </Split>

      <Bar position="bottom">
        <span className="shrink-0 text-xs tabular-nums text-ink-subtle">
          {formatDate(from)}
          {days > 1 ? ` – ${formatDate(last)}` : ''} · {plural(timedViews.length, 'Bestellung', 'Bestellungen')} · {untimedViews.length} ohne Zeit · {plural(board?.resources.length ?? 0, 'Ressource', 'Ressourcen')}
          {checkedIds.size > 0 ? ` · ${checkedIds.size} markiert` : ''}
        </span>
        {notice !== null && notice.tone === 'success' ? (
          <span role="status" className="min-w-0 flex-1 truncate text-xs font-medium text-success-text">
            {notice.text}
          </span>
        ) : (
          <span className="min-w-0 flex-1 truncate text-xs text-ink-subtle">Tastatur: Pfeile wählen · Eingabe öffnet die Auftragsausführung · Z teilt zu · Entf entfernt · Ctrl+Pfeil verschiebt</span>
        )}
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">{dirtyViews.length} geändert – Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Bar>

      {timeDialogView !== undefined && (
        <TaskTimeDialog
          taskLabel={timeDialogView.label}
          initial={{
            depotTimeFrom: timeDialogView.draft.depotTimeFrom,
            depotTimeTo: timeDialogView.draft.depotTimeTo,
            customerTimeFrom: timeDialogView.draft.customerTimeFrom,
            customerTimeTo: timeDialogView.draft.customerTimeTo,
          }}
          hint={timeDialogView.state === 'open' ? 'Mit der Zeitänderung wird die Bestellung vorläufig disponiert («Tmp»).' : undefined}
          onCancel={() => setTimeDialogId(null)}
          onConfirm={onTimesConfirmed}
        />
      )}
      {setTimeView !== undefined && <SetTimeDialog taskLabel={setTimeView.label} date={date} onCancel={() => setSetTimeId(null)} onConfirm={onFirstTimesConfirmed} />}
      {conflictPrompt !== null && conflictItems.length > 0 && <ConflictDialog items={conflictItems} busy={save.isPending} onCancel={() => setConflictPrompt(null)} onAccept={onAcceptConflicts} />}
      {seriesTask !== null && (
        <SeriesDialog
          orderId={seriesTask.orderId}
          taskId={seriesTask.taskId}
          onClose={() => setSeriesTask(null)}
          onCreated={() => {
            void queryClient.invalidateQueries({ queryKey: boardKey })
          }}
        />
      )}
      {printing && departmentId !== '' && <SchedulingPrintDialog date={date} departmentId={departmentId} onClose={() => setPrinting(false)} />}
      {drag.ghost}
    </Screen>
  )
}
