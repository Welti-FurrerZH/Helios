import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query'
import { Fragment, type JSX, type ReactNode, useEffect, useMemo, useRef, useState } from 'react'
import {
  Banner,
  Bar,
  Button,
  Checkbox,
  cx,
  Icon,
  Label,
  ListMessage,
  NumberInput,
  SearchInput,
  Select,
  TabBar,
  TabButton,
  Table,
  TableHead,
  Td,
  TextInput,
  Th,
  ToolbarButton,
  ToolbarSeparator,
  Tr,
} from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { useAuth } from '../../../auth/authContext'
import type { ItemStorageTabProps } from '../../bookings/ItemStorageTab'
import { type BookingMode, bookingModeTitles, defaultDescription, descriptionMaxLength } from '../../bookings/bookingsApi'
import { structureQueryKey } from '../../structure/structureApi'
import type { WarehouseNodeRef } from '../../structure/warehouseTypes'
import {
  bookedText,
  chosenByItem,
  deskGroupOptions,
  type DeskLine,
  type DeskPlace,
  formatDeskQuantity,
  itemLabel,
  itemOfProposal,
  lineProblem,
  lineQuantity,
  listProblem,
  mergeLine,
  openByItem,
  overOpenText,
  serialTotal,
  shortTaskLines,
  toInput,
} from './deskBookingRules'
import { DeskTaskDialog, orderTaskText } from './DeskTaskDialog'
import { SerialNumbersDialog } from './SerialNumbersDialog'
import {
  deskLimits,
  deskPermissions,
  directionOf,
  type WmsBookingResult,
  type WmsDeskItem,
  type WmsDeskLineProposal,
  type WmsDeskSerialCheck,
  type WmsDeskTask,
  wmsDeskApi,
  wmsDeskGroupsQueryKey,
  wmsDeskItemsQueryKey,
  wmsDeskQueryKey,
  wmsDeskSourcesQueryKey,
  wmsDeskTargetsQueryKey,
} from './wmsDeskApi'

// Erfassung der Kundenartikel im Reiter «Artikel-Lagerung» der Maske «Lager» (Entwurf Teil 2 2.12,
// 4.8 WR-M76 bis WR-M79, 5.8; F-14 vom 08.12.2026; Original `WCTX/Warehouse:1304-1363`). Aufbau wie
// der Reiter von LB (`ItemStorageTab.tsx`): Unterreiter, Leiste, Zeile «Lagerkunde» (`filterRow`),
// Erfassung in drei Zeilen, Liste, Buchungsknopf rechts unten. Anders als dort: kein Valutafeld, kein
// «Mietartikel Rücknahme» (W-WM-13), Seriennummern je Zeile, nur Fächer der WMS-Lagerhäuser. Eine Buchung
// bucht alle Zeilen oder keine; der Vorgangsschlüssel entsteht mit der ersten Zeile und bleibt bis zum
// Erfolg (WR-40). Die Meldungen kommen vom Server und stehen unter ihrer Zeile.

export interface WmsDeskBookingTabProps extends ItemStorageTabProps {
  clientId: string
  clientName: string
  /** Kundenartikel eines gezogenen Bestandsknotens (geprüft von der Hülle); kommt mit `droppedNode`. */
  presetItem: WmsDeskItem | null
  /** Zeile zwischen Leiste und Erfassung: die Zeile «Lagerkunde». */
  filterRow?: ReactNode
  /** Meldet die Zahl der Zeilen aller Unterreiter (Rückfrage beim Wechsel des Lagerkunden). */
  onLineCountChange?: (count: number) => void
}

type ModeKey = 'store' | 'remove' | 'move'

const modes: Record<ModeKey, BookingMode> = { store: 1, remove: 2, move: 3 }

/** Unterreiter wie im Original (`WCTX/Warehouse:1305-1307`). */
const modeLabels: Record<ModeKey, string> = { store: 'Artikel einlagern / Korrekturen', remove: 'Artikel auslagern', move: 'Artikel umlagern' }

const modeKeys: ModeKey[] = ['store', 'remove', 'move']

interface EntryForm {
  groupId: string
  itemSearch: string
  item: WmsDeskItem | null
  quantity: string
  serials: string[]
  warnings: string[]
  unknownSerials: string[]
  source: DeskPlace | null
  targetSearch: string
  target: DeskPlace | null
  description: string
}

interface TaskChoice {
  task: WmsDeskTask
  proposals: WmsDeskLineProposal[]
}

interface ModeState {
  form: EntryForm
  lines: DeskLine[]
  marked: ReadonlySet<string>
  /** Vorgangsschlüssel; entsteht mit der ersten Zeile, neu erst nach einer gelungenen Buchung. */
  bookingId: string | null
  task: TaskChoice | null
  /** «neue Seriennummern erfassen» (nur einlagern ohne Etappe). */
  registerNew: boolean
  /** Meldungen des Servers je Zeile (Schlüssel der Zeile). */
  issues: ReadonlyMap<string, string[]>
}

interface Notice {
  tone: 'success' | 'warning' | 'error' | 'info'
  text: string
  details: string[]
}

type SerialTarget = { kind: 'form' } | { kind: 'line'; key: string }

const emptyForm = (description: string, groupId = ''): EntryForm => ({
  groupId,
  itemSearch: '',
  item: null,
  quantity: '',
  serials: [],
  warnings: [],
  unknownSerials: [],
  source: null,
  targetSearch: '',
  target: null,
  description,
})

const newState = (description: string, groupId = ''): ModeState => ({
  form: emptyForm(description, groupId),
  lines: [],
  marked: new Set(),
  bookingId: null,
  task: null,
  registerNew: false,
  issues: new Map(),
})

const needsSource = (mode: ModeKey) => mode !== 'store'
const needsTarget = (mode: ModeKey) => mode !== 'remove'

const messageOf = (failure: unknown) => (failure instanceof Error ? failure.message : 'Der Aufruf ist gescheitert.')

let lineCounter = 0
const nextKey = () => `desk-${++lineCounter}`

/** Feld der Erfassung mit Beschriftung darüber (wie LB). */
function StackedField({ label, htmlFor, required, className, children }: { label: string; htmlFor: string; required?: boolean; className?: string; children: ReactNode }) {
  return (
    <div className={cx('min-w-0', className)}>
      <Label htmlFor={htmlFor} required={required} stacked className="truncate">
        {label}
      </Label>
      {children}
    </div>
  )
}

/** Pfad kürzen und ganz als Titel zeigen. */
function PathText({ text, empty = '–' }: { text: string; empty?: string }) {
  return <span title={text || undefined}>{text || empty}</span>
}

/** Warnungen und neue Nummern aus der Vorprüfung. */
function checkFacts(checks: readonly WmsDeskSerialCheck[]): { warnings: string[]; unknownSerials: string[] } {
  return {
    warnings: checks.filter((check) => check.isWarning && check.message).map((check) => `${check.number}: ${check.message ?? ''}`),
    unknownSerials: checks.filter((check) => !check.isKnown && (check.rule === null || check.isWarning)).map((check) => check.number),
  }
}

export function WmsDeskBookingTab(props: WmsDeskBookingTabProps): JSX.Element {
  const { clientId, clientName, presetItem, filterRow, selectedNode, droppedNode, onBooked, onLineCountChange } = props
  const queryClient = useQueryClient()
  const { hasPermission, session } = useAuth()
  const canEdit = hasPermission(deskPermissions.stockEdit) && hasPermission(deskPermissions.edit)
  const userName = session?.displayName ?? ''
  const describe = (key: ModeKey) => defaultDescription(modes[key], new Date(), userName)
  const freshStates = (): Record<ModeKey, ModeState> => ({ store: newState(describe('store')), remove: newState(describe('remove')), move: newState(describe('move')) })

  const [mode, setMode] = useState<ModeKey>('store')
  const [states, setStates] = useState<Record<ModeKey, ModeState>>(freshStates)
  const [stateClient, setStateClient] = useState(clientId)
  const [notice, setNotice] = useState<Notice | null>(null)
  const [busy, setBusy] = useState(false)
  const [serialDialog, setSerialDialog] = useState<SerialTarget | null>(null)
  const [taskDialog, setTaskDialog] = useState(false)

  // Neuer Lagerkunde: alle Listen leer (die Rückfrage stellt die Hülle), der Unterreiter bleibt (A-WM-18).
  if (stateClient !== clientId) {
    setStateClient(clientId)
    setStates(freshStates())
    setNotice(null)
  }

  const state = states[mode]
  const { form } = state
  const update = (change: (current: ModeState) => ModeState) => setStates((all) => ({ ...all, [mode]: change(all[mode]) }))
  const setForm = (change: Partial<EntryForm>) => update((current) => ({ ...current, form: { ...current.form, ...change } }))

  const totalLines = states.store.lines.length + states.remove.lines.length + states.move.lines.length
  useEffect(() => {
    onLineCountChange?.(totalLines)
  }, [totalLines, onLineCountChange])

  // ---- Auswahllisten -----------------------------------------------------------------------------

  // Artikelgruppen des Lagerkunden über die Route der Handbuchung (gleiche Rechte wie die übrigen Auswahllisten;
  // Nachzug W6), in der Reihenfolge des Servers wie im Original (Reihenfolge, Name).
  const groupList = useQuery({
    queryKey: wmsDeskGroupsQueryKey(clientId),
    queryFn: () => wmsDeskApi.groups(clientId),
    staleTime: 60_000,
  })
  const groups = useMemo(() => deskGroupOptions(groupList.data ?? []), [groupList.data])

  const itemSearch = { clientId, search: form.itemSearch, groupId: form.groupId || undefined, pageSize: deskLimits.itemPageSize }
  const items = useQuery({
    queryKey: wmsDeskItemsQueryKey(itemSearch),
    queryFn: () => wmsDeskApi.items(itemSearch),
    enabled: state.task === null,
    placeholderData: keepPreviousData,
  })
  const sources = useQuery({
    queryKey: wmsDeskSourcesQueryKey(form.item?.itemId ?? ''),
    queryFn: () => wmsDeskApi.sources(form.item?.itemId ?? ''),
    enabled: form.item !== null && needsSource(mode),
  })
  const targets = useQuery({
    queryKey: wmsDeskTargetsQueryKey(form.targetSearch),
    queryFn: () => wmsDeskApi.targets(form.targetSearch),
    enabled: needsTarget(mode),
    placeholderData: keepPreviousData,
  })

  // Gibt es genau ein Fach mit Bestand, ist es vorbelegt (WR-M76).
  useEffect(() => {
    const only = sources.data?.length === 1 ? sources.data[0] : undefined
    if (only !== undefined && needsSource(mode) && form.item?.itemId !== undefined && form.source === null) {
      setForm({ source: { id: only.locationId, label: only.code || only.path } })
    }
    // Abhängig nur vom Ergebnis der Abfrage.
  }, [sources.data])

  const taskItems = useMemo(() => {
    const seen = new Map<string, WmsDeskItem>()
    for (const proposal of state.task?.proposals ?? []) {
      if (!seen.has(proposal.itemId)) {
        seen.set(proposal.itemId, itemOfProposal(proposal, clientId))
      }
    }
    return [...seen.values()]
  }, [state.task, clientId])
  const itemOptions: WmsDeskItem[] = state.task !== null ? taskItems : (items.data?.items ?? [])

  // ---- Zeilen ------------------------------------------------------------------------------------

  const open = state.task === null ? null : openByItem(state.task.proposals)

  /** Legt Zeilen in die Liste (zusammengeführt nach WR-M76) und prüft die Grenzen; `false`, wenn abgelehnt. */
  const addLines = (added: DeskLine[]): boolean => {
    let merged = state.lines
    for (const line of added) {
      merged = mergeLine(merged, line)
    }
    const problem = listProblem(merged)
    if (problem !== null) {
      setNotice({ tone: 'error', text: problem, details: [] })
      return false
    }
    if (open !== null) {
      const chosen = chosenByItem(merged)
      for (const line of added) {
        const limit = open.get(line.item.itemId) ?? 0
        const total = chosen.get(line.item.itemId) ?? 0
        if (total > limit) {
          setNotice({ tone: 'error', text: overOpenText(itemLabel(line.item), total, limit), details: [] })
          return false
        }
      }
    }
    update((current) => ({ ...current, lines: merged, bookingId: current.bookingId ?? crypto.randomUUID() }))
    return true
  }

  const addSingle = () => {
    const item = form.item
    if (item === null) {
      setNotice({ tone: 'error', text: 'Zuerst einen Artikel wählen.', details: [] })
      return
    }
    if (item.hasSerialNumbers && form.serials.length === 0) {
      setNotice({ tone: 'error', text: `Artikel ${item.number} führt Seriennummern: Wählen Sie die Seriennummern.`, details: [] })
      return
    }
    const proposal = state.task?.proposals.find((entry) => entry.itemId === item.itemId)
    const added = addLines([
      {
        key: nextKey(),
        item,
        quantity: item.hasSerialNumbers ? String(form.serials.length) : form.quantity,
        serialNumbers: item.hasSerialNumbers ? form.serials : [],
        source: needsSource(mode) ? form.source : null,
        target: needsTarget(mode) ? form.target : null,
        description: form.description,
        taskLineId: proposal?.lineId ?? null,
        warnings: form.warnings,
        unknownSerials: form.unknownSerials,
      },
    ])
    if (added) {
      setForm({ quantity: '', serials: [], warnings: [], unknownSerials: [] })
      setNotice(null)
    }
  }

  const takeTask = (task: WmsDeskTask, proposals: WmsDeskLineProposal[]) => {
    setTaskDialog(false)
    setNotice(null)
    let lines: DeskLine[] = []
    for (const proposal of proposals) {
      const item = itemOfProposal(proposal, clientId)
      lines = mergeLine(lines, {
        key: nextKey(),
        item,
        quantity: item.hasSerialNumbers ? '0' : String(proposal.openQuantity),
        serialNumbers: [],
        source: needsSource(mode) && proposal.sourceLocationId !== null ? { id: proposal.sourceLocationId, label: proposal.sourceCode ?? '' } : null,
        target: null,
        description: state.form.description,
        taskLineId: proposal.lineId,
      })
    }
    if (lines.length > deskLimits.maxLines) {
      setNotice({ tone: 'warning', text: `Die Etappe hat ${lines.length} offene Zeilen; übernommen sind die ersten 200 (Grenze einer Buchung).`, details: [] })
    }
    update((current) => ({
      ...newState(current.form.description, current.form.groupId),
      form: { ...emptyForm(current.form.description, current.form.groupId) },
      lines: lines.slice(0, deskLimits.maxLines),
      bookingId: crypto.randomUUID(),
      task: { task, proposals },
    }))
  }

  const openTaskDialog = () => {
    if (state.lines.length > 0 && !window.confirm('Die erfasste Liste wird geleert. Fortfahren?')) {
      return
    }
    setTaskDialog(true)
  }

  const removeMarked = () =>
    update((current) => ({
      ...current,
      lines: current.lines.filter((line) => !current.marked.has(line.key)),
      marked: new Set(),
      issues: new Map([...current.issues].filter(([key]) => !current.marked.has(key))),
    }))

  const reset = () => {
    update((current) => newState(describe(mode), current.form.groupId))
    setNotice(null)
  }

  const toggle = (key: string) =>
    update((current) => {
      const marked = new Set(current.marked)
      if (marked.has(key)) {
        marked.delete(key)
      } else {
        marked.add(key)
      }
      return { ...current, marked }
    })

  const changeLine = (key: string, change: Partial<DeskLine>) =>
    update((current) => ({
      ...current,
      lines: current.lines.map((line) => (line.key === key ? { ...line, ...change } : line)),
      issues: new Map([...current.issues].filter(([issueKey]) => issueKey !== key)),
    }))

  /** Quelle bzw. Ziel aus der Erfassung gilt auch für die markierten Zeilen (Quelle nur bei gleichem Artikel, wie LB). */
  const applyToMarked = (field: 'source' | 'target', value: DeskPlace | null) =>
    update((current) => {
      const applies = (line: DeskLine) => current.marked.has(line.key) && (field === 'target' || line.item.itemId === current.form.item?.itemId)
      const form =
        field === 'source'
          ? { ...current.form, source: value, ...(current.form.source?.id !== value?.id ? { serials: [], quantity: current.form.item?.hasSerialNumbers ? '' : current.form.quantity } : {}) }
          : { ...current.form, target: value }
      return {
        ...current,
        form,
        lines: current.lines.map((line) => {
          if (!applies(line)) {
            return line
          }
          if (field === 'target') {
            return { ...line, target: value }
          }
          // Seriennummern gehören zur Quelle: Ein anderes Fach verlangt eine neue Wahl.
          const sameSource = line.source?.id === value?.id
          return sameSource ? line : { ...line, source: value, serialNumbers: line.item.hasSerialNumbers ? [] : line.serialNumbers, quantity: line.item.hasSerialNumbers ? '0' : line.quantity }
        }),
      }
    })

  // ---- Ziehen und Auswahl im Baum ---------------------------------------------------------------

  const lastDrop = useRef<WarehouseNodeRef | null>(null)
  useEffect(() => {
    if (droppedNode === null || droppedNode === lastDrop.current || !canEdit) {
      return
    }
    lastDrop.current = droppedNode
    const field = 'dropTarget' in droppedNode ? droppedNode.dropTarget : null
    const node = droppedNode
    if (node.kind === 'stock' && node.itemId) {
      if (presetItem === null || presetItem.itemId !== node.itemId) {
        return
      }
      const source = { id: node.locationId, label: node.path }
      if (field === 'list' && mode !== 'store') {
        // Ziehen eines Bestands auf die Liste: Zeile mit Quelle = Fach (wie LB); Seriennummern wählt der Benutzer.
        addLines([
          {
            key: nextKey(),
            item: presetItem,
            quantity: presetItem.hasSerialNumbers ? '0' : String(node.quantity ?? ''),
            serialNumbers: [],
            source,
            target: null,
            description: states[mode].form.description,
            taskLineId: null,
          },
        ])
      } else {
        setForm({ item: presetItem, source: needsSource(mode) ? source : null, serials: [], quantity: '', warnings: [], unknownSerials: [] })
      }
      return
    }
    if (node.kind === 4 && needsTarget(mode) && field === 'target') {
      // Nur ein auf «Ziel» gezogenes Fach setzt das Ziel aller markierten Zeilen und der Erfassung (5.8 A 3).
      applyToMarked('target', { id: node.locationId, label: node.path })
    }
    // Abhängig nur vom Wurf: Jeder Wurf ist ein neues Objekt.
  }, [droppedNode])

  const lastSelected = useRef<WarehouseNodeRef | null>(null)
  useEffect(() => {
    if (selectedNode === null || selectedNode === lastSelected.current) {
      return
    }
    lastSelected.current = selectedNode
    if (selectedNode.kind === 4 && needsTarget(mode) && states[mode].form.target === null) {
      setForm({ target: { id: selectedNode.locationId, label: selectedNode.path } })
    }
  }, [selectedNode])

  // ---- Seriennummern ----------------------------------------------------------------------------

  const chosen = chosenByItem(state.lines)
  const dialogLine = serialDialog?.kind === 'line' ? state.lines.find((line) => line.key === serialDialog.key) : undefined
  const dialogItem = serialDialog?.kind === 'form' ? form.item : (dialogLine?.item ?? null)
  const dialogSource = serialDialog?.kind === 'form' ? form.source : (dialogLine?.source ?? null)
  const dialogValue = serialDialog?.kind === 'form' ? form.serials : (dialogLine?.serialNumbers ?? [])
  const dialogMax =
    open === null || dialogItem === null
      ? null
      : Math.max(0, (open.get(dialogItem.itemId) ?? 0) - (chosen.get(dialogItem.itemId) ?? 0) + (dialogLine !== undefined ? lineQuantity(dialogLine) : 0))

  /**
   * Übernimmt die Nummern des Dialogs. Bei einer Zeile der Liste gelten dieselben Grenzen wie beim Hinzufügen
   * (2'000 Nummern, keine Nummer in zwei Zeilen); sonst bleibt der Dialog mit der Meldung offen.
   */
  const applySerials = (numbers: string[], checks: WmsDeskSerialCheck[]): string | null => {
    const facts = checkFacts(checks)
    if (serialDialog?.kind === 'form') {
      setForm({ serials: numbers, quantity: String(numbers.length), ...facts })
    } else if (dialogLine !== undefined) {
      const problem = listProblem(state.lines.map((line) => (line.key === dialogLine.key ? { ...line, serialNumbers: numbers } : line)))
      if (problem !== null) {
        return problem
      }
      changeLine(dialogLine.key, { serialNumbers: numbers, quantity: String(numbers.length), ...facts })
    }
    setSerialDialog(null)
    return null
  }

  // ---- Buchen ------------------------------------------------------------------------------------

  const problems = new Map(state.lines.map((line) => [line.key, lineProblem(line, modes[mode], state.task !== null)]))
  const overOpen =
    open === null
      ? []
      : [...chosen].flatMap(([itemId, total]) => {
          const limit = open.get(itemId) ?? 0
          const item = state.lines.find((line) => line.item.itemId === itemId)?.item
          return total > limit && item !== undefined ? [overOpenText(itemLabel(item), total, limit)] : []
        })
  const wholeList = listProblem(state.lines)
  const allValid = state.lines.length > 0 && [...problems.values()].every((problem) => problem === null) && overOpen.length === 0 && wholeList === null

  const book = async () => {
    const current = state
    const registerNew = mode === 'store' && current.registerNew && current.task === null
    const unknown = registerNew ? current.lines.reduce((sum, line) => sum + (line.unknownSerials?.length ?? 0), 0) : 0
    if (unknown > 0 && !window.confirm(`${unknown} Seriennummern sind nicht erfasst. Sie werden neu erfasst und eingelagert. Buchen?`)) {
      return
    }
    if (current.task !== null) {
      const short = shortTaskLines(current.task.proposals, chosenByItem(current.lines))
      const what = mode === 'remove' ? 'Auslagerung' : 'Einlagerung'
      const label = orderTaskText(current.task.task.orderNumber, current.task.task.taskNumber)
      if (!window.confirm(`Die ${what} der Etappe ${label} wird damit abgeschlossen. ${short} Zeilen bleiben ohne oder mit kleinerer Lieferung. Buchen?`)) {
        return
      }
    }
    const bookingId = current.bookingId ?? crypto.randomUUID()
    if (current.bookingId === null) {
      update((latest) => ({ ...latest, bookingId }))
    }
    setBusy(true)
    setNotice(null)
    let result: WmsBookingResult
    try {
      result = await wmsDeskApi.book({
        bookingId,
        clientId,
        mode: modes[mode],
        taskId: current.task?.task.taskId ?? null,
        registerNewSerials: registerNew,
        lines: toInput(current.lines),
      })
    } catch (error) {
      // Der Vorgangsschlüssel bleibt: Ein erneutes Senden bucht nicht doppelt.
      setNotice({
        tone: 'error',
        text: error instanceof ApiError && error.isConflict ? `${error.message} Bitte erneut buchen.` : messageOf(error),
        details: error instanceof ApiError ? error.details.map((detail) => detail.message).filter((text) => text !== error.message) : [],
      })
      setBusy(false)
      return
    }
    setBusy(false)
    const warnings = result.issues.filter((issue) => issue.isWarning).map((issue) => issue.message)
    if (!result.applied) {
      const keyOf = new Map(current.lines.map((line, index) => [index + 1, line.key]))
      const issues = new Map<string, string[]>()
      const general: string[] = []
      for (const issue of result.issues) {
        const key = keyOf.get(issue.lineNumber)
        if (key === undefined) {
          general.push(issue.message)
        } else {
          issues.set(key, [...(issues.get(key) ?? []), issue.message])
        }
      }
      update((latest) => ({ ...latest, issues }))
      setNotice({
        tone: 'error',
        text: issues.size > 0 ? `Nichts gebucht: ${issues.size} Zeile${issues.size === 1 ? '' : 'n'} fehlerhaft.` : 'Nichts gebucht.',
        details: general,
      })
      return
    }
    update((latest) => newState(describe(mode), latest.form.groupId))
    setNotice({ tone: warnings.length > 0 ? 'warning' : 'success', text: bookedText(result.serialCount, result.quantity), details: warnings })
    void queryClient.invalidateQueries({ queryKey: wmsDeskQueryKey })
    void queryClient.invalidateQueries({ queryKey: structureQueryKey })
    onBooked()
  }

  // ---- Darstellung -------------------------------------------------------------------------------

  const showSource = needsSource(mode)
  const showTarget = needsTarget(mode)
  const hasTask = state.task !== null
  const markedCount = state.marked.size
  const sourceOptions = sources.data ?? []
  const targetOptions = targets.data ?? []
  const locked = !canEdit || busy
  const columnCount = 6 + (hasTask ? 1 : 0) + (showSource ? 1 : 0) + (showTarget ? 1 : 0)
  const serialCount = serialTotal(state.lines)
  const taskText = state.task === null ? '' : orderTaskText(state.task.task.orderNumber, state.task.task.taskNumber)

  return (
    <div className="flex min-h-0 flex-1 flex-col">
      <TabBar>
        {modeKeys.map((key) => (
          <TabButton key={key} tab={key} current={mode} onSelect={setMode} disabled={busy}>
            {modeLabels[key]}
          </TabButton>
        ))}
      </TabBar>

      {/* Leiste: Buchungsart, die drei Knöpfe, Valuta als Text, «neue Seriennummern erfassen». */}
      <Bar className="flex-wrap gap-x-1 gap-y-1 py-1">
        <span className="mr-2 text-sm font-semibold text-ink">{bookingModeTitles[modes[mode]]}</span>
        <ToolbarButton icon="plus" disabled={locked || form.item === null} onClick={addSingle}>
          Einzelner Artikel hinzufügen
        </ToolbarButton>
        <ToolbarButton icon="download" disabled={locked || mode === 'move'} title={mode === 'move' ? 'Beim Umlagern gibt es keinen Auftrag.' : undefined} onClick={openTaskDialog}>
          aus Auftrag übernehmen
        </ToolbarButton>
        <ToolbarButton icon="undo" disabled={busy} onClick={reset}>
          Zurücksetzen
        </ToolbarButton>
        <ToolbarSeparator />
        <span className="text-sm text-ink-muted" title="Kundenartikel bucht das System immer mit dem heutigen Tag.">
          Valuta: heute
        </span>
        {mode === 'store' && (
          <Checkbox
            className="ml-2"
            label="neue Seriennummern erfassen"
            checked={state.registerNew && !hasTask}
            disabled={locked || hasTask}
            title={hasTask ? 'Mit Lagerauftrag werden keine neuen Seriennummern erfasst.' : 'Unbekannte Nummern im selben Vorgang erfassen und einlagern.'}
            onChange={(checked) => update((current) => ({ ...current, registerNew: checked }))}
          />
        )}
      </Bar>

      {notice && (
        <Banner tone={notice.tone}>
          <p className="font-medium">{notice.text}</p>
          {notice.details.length > 0 && (
            <ul className="mt-1 list-disc pl-5 text-sm">
              {notice.details.map((detail) => (
                <li key={detail}>{detail}</li>
              ))}
            </ul>
          )}
        </Banner>
      )}

      {filterRow}

      {/* Erfassung in drei Zeilen (2.12), Beschriftung über dem Feld. */}
      <fieldset className="flex shrink-0 flex-col gap-1.5 border-b border-line bg-surface px-4 py-2" disabled={locked}>
        <div className="flex flex-wrap gap-x-2 gap-y-1.5" data-warehouse-drop="item">
          <StackedField label="Bestellung" htmlFor="desk-order" className="w-[160px]">
            <TextInput id="desk-order" readOnly value={taskText} title={state.task?.task.customerName} />
          </StackedField>
          <StackedField label="Artikelgruppe" htmlFor="desk-group" className="w-[200px]">
            <Select
              id="desk-group"
              value={form.groupId}
              disabled={hasTask}
              title={groupList.isError ? `Gruppen nicht geladen: ${messageOf(groupList.error)}` : undefined}
              onChange={(event) => setForm({ groupId: event.target.value, item: null, source: null, serials: [], quantity: '' })}
            >
              <option value="">(alle)</option>
              {groups.map((group) => (
                <option key={group.id} value={group.id}>
                  {group.name}
                </option>
              ))}
            </Select>
          </StackedField>
          <StackedField label="Artikel" htmlFor="desk-item" required className="w-[420px]">
            <div className="flex gap-1">
              <SearchInput
                aria-label="Kundenartikel suchen"
                placeholder="Suchen"
                className="w-28 shrink-0"
                value={form.itemSearch}
                disabled={hasTask}
                onChange={(event) => setForm({ itemSearch: event.target.value })}
              />
              <Select
                id="desk-item"
                aria-required
                className="min-w-0 flex-1"
                title={form.item ? itemLabel(form.item) : undefined}
                value={form.item?.itemId ?? ''}
                onChange={(event) => {
                  const option = itemOptions.find((entry) => entry.itemId === event.target.value) ?? null
                  setForm({ item: option, source: null, serials: [], quantity: '', warnings: [], unknownSerials: [] })
                }}
              >
                <option value="">{items.isFetching && !hasTask ? 'Lädt …' : '(Kundenartikel wählen)'}</option>
                {form.item !== null && !itemOptions.some((entry) => entry.itemId === form.item?.itemId) && <option value={form.item.itemId}>{itemLabel(form.item)}</option>}
                {itemOptions.map((option) => (
                  <option key={option.itemId} value={option.itemId}>
                    {`${itemLabel(option)}${hasTask ? '' : ` · ${formatDeskQuantity(option.stock)}${option.reserved !== 0 ? ` (res. ${formatDeskQuantity(option.reserved)})` : ''}`}${option.hasSerialNumbers ? ' · SN' : ''}`}
                  </option>
                ))}
              </Select>
            </div>
          </StackedField>
        </div>

        <div className="flex flex-wrap items-end gap-x-2 gap-y-1.5">
          <StackedField label="Menge" htmlFor="desk-quantity" required className="w-24">
            <NumberInput
              id="desk-quantity"
              aria-required
              value={form.item?.hasSerialNumbers ? String(form.serials.length) : form.quantity}
              readOnly={form.item?.hasSerialNumbers === true}
              title={form.item?.hasSerialNumbers ? 'Anzahl der gewählten Seriennummern' : undefined}
              onChange={(event) => setForm({ quantity: event.target.value })}
            />
          </StackedField>
          <Button
            size="sm"
            className="mb-0.5"
            disabled={form.item === null || !form.item.hasSerialNumbers || (needsSource(mode) && form.source === null)}
            title={form.item !== null && !form.item.hasSerialNumbers ? 'Mengenartikel: ohne Seriennummern' : needsSource(mode) && form.source === null ? 'Zuerst die Quelle wählen.' : undefined}
            onClick={() => setSerialDialog({ kind: 'form' })}
          >
            {`Seriennummern… (${form.serials.length})`}
          </Button>
          {showSource && (
            <StackedField label="Quelle" htmlFor="desk-source" required className={showTarget ? 'w-[300px]' : 'min-w-[300px] flex-1'}>
              <Select
                id="desk-source"
                aria-required
                title={form.source?.label}
                value={form.source?.id ?? ''}
                disabled={form.item === null}
                onChange={(event) => {
                  const option = sourceOptions.find((entry) => entry.locationId === event.target.value)
                  applyToMarked('source', option ? { id: option.locationId, label: option.code || option.path } : null)
                }}
              >
                <option value="">
                  {form.item === null ? '(zuerst Artikel wählen)' : sources.isFetching ? 'Lädt …' : sourceOptions.length === 0 ? '(kein Bestand im Sichtbereich)' : '(Quelle wählen)'}
                </option>
                {form.source !== null && !sourceOptions.some((entry) => entry.locationId === form.source?.id) && <option value={form.source.id}>{form.source.label}</option>}
                {sourceOptions.map((option) => (
                  <option key={option.locationId} value={option.locationId} title={option.path}>
                    {`${option.code || option.path} · ${formatDeskQuantity(option.quantity)}${option.serialCount > 0 ? ` · ${option.serialCount} SN` : ''}`}
                  </option>
                ))}
              </Select>
            </StackedField>
          )}
          {showTarget && (
            <StackedField label="Ziel" htmlFor="desk-target" required className={showSource ? 'w-[340px]' : 'min-w-[300px] flex-1'}>
              <div className="flex gap-1" data-warehouse-drop="target">
                <SearchInput
                  aria-label="Zielfach suchen"
                  placeholder="Platzcode"
                  className="w-28 shrink-0"
                  value={form.targetSearch}
                  onChange={(event) => setForm({ targetSearch: event.target.value })}
                />
                <Select
                  id="desk-target"
                  aria-required
                  className="min-w-0 flex-1"
                  title={form.target?.label}
                  value={form.target?.id ?? ''}
                  onChange={(event) => {
                    const option = targetOptions.find((entry) => entry.locationId === event.target.value)
                    applyToMarked('target', option ? { id: option.locationId, label: option.code || option.path } : null)
                  }}
                >
                  <option value="">{targets.isFetching ? 'Lädt …' : '(Zielfach wählen oder Fach hierher ziehen)'}</option>
                  {form.target !== null && !targetOptions.some((entry) => entry.locationId === form.target?.id) && <option value={form.target.id}>{form.target.label}</option>}
                  {targetOptions.map((option) => (
                    <option key={option.locationId} value={option.locationId} title={option.path}>
                      {option.code || option.path}
                    </option>
                  ))}
                </Select>
              </div>
            </StackedField>
          )}
        </div>

        <div className="flex flex-wrap gap-x-2 gap-y-1.5">
          <StackedField label="Beschreibung" htmlFor="desk-description" required className="min-w-[240px] flex-1">
            <TextInput
              id="desk-description"
              aria-required
              maxLength={descriptionMaxLength}
              value={form.description}
              onChange={(event) => setForm({ description: event.target.value })}
            />
          </StackedField>
        </div>
        {markedCount > 0 && (showSource || showTarget) && (
          <p className="text-xs text-ink-subtle">
            {`${showTarget ? 'Ziel' : 'Quelle'} aus der Erfassung gilt auch für ${markedCount} markierte Zeile${markedCount === 1 ? '' : 'n'}${showSource ? ' (Quelle nur bei gleichem Artikel)' : ''}.`}
          </p>
        )}
        {form.warnings.length > 0 && <p className="text-xs text-warning-text">{form.warnings.join(' · ')}</p>}
      </fieldset>

      {/* Leiste der Liste. */}
      <Bar className="py-1">
        <ToolbarButton icon="trash" danger disabled={locked || markedCount === 0} onClick={removeMarked}>
          Einträge entfernen
        </ToolbarButton>
        <span className="ml-auto text-xs text-ink-subtle">
          {`${state.lines.length} Zeile${state.lines.length === 1 ? '' : 'n'}${markedCount > 0 ? `, ${markedCount} markiert` : ''} · ${serialCount} Seriennummern · höchstens 200 Zeilen und 2'000 Seriennummern`}
        </span>
      </Bar>

      <div className="min-h-32 flex-1 overflow-auto bg-surface" data-warehouse-drop={mode === 'store' ? undefined : 'list'}>
        <Table singleLine dense className="min-w-[56rem]">
          <TableHead>
            <tr>
              <Th className="w-8">
                <span className="sr-only">Markiert</span>
              </Th>
              <Th>Artikel</Th>
              {hasTask && <Th className="w-32">Bestellung</Th>}
              {showSource && <Th>Quelle</Th>}
              {showTarget && <Th>Ziel</Th>}
              <Th className="w-24" numeric>
                Menge
              </Th>
              <Th className="w-24">Seriennr.</Th>
              <Th>Beschreibung</Th>
              <Th className="w-8">
                <span className="sr-only">Gültig</span>
              </Th>
            </tr>
          </TableHead>
          <tbody>
            {state.lines.map((line, index) => {
              const issues = state.issues.get(line.key) ?? []
              const problem = problems.get(line.key) ?? null
              const message = issues.length > 0 ? issues.join(' ') : problem
              const itemOpen = open?.get(line.item.itemId) ?? 0
              const itemChosen = chosen.get(line.item.itemId) ?? 0
              const notes = [...issues, ...(line.warnings ?? [])]
              return (
                <Fragment key={line.key}>
                  <Tr selected={state.marked.has(line.key)} tone={issues.length > 0 ? 'invalid' : undefined} onClick={() => toggle(line.key)}>
                    <Td>
                      <Checkbox
                        aria-label={`Zeile ${index + 1} markieren`}
                        checked={state.marked.has(line.key)}
                        disabled={busy}
                        onClick={(event) => event.stopPropagation()}
                        onChange={() => toggle(line.key)}
                      />
                    </Td>
                    <Td>
                      <PathText text={itemLabel(line.item)} />
                    </Td>
                    {hasTask && (
                      <Td tone={itemChosen > itemOpen ? 'invalid' : undefined} title={taskText}>
                        {`${formatDeskQuantity(itemChosen)} von ${formatDeskQuantity(itemOpen)}`}
                      </Td>
                    )}
                    {showSource && (
                      <Td tone={line.source === null ? 'invalid' : undefined}>
                        <PathText text={line.source?.label ?? ''} />
                      </Td>
                    )}
                    {showTarget && (
                      <Td tone={line.target === null ? 'invalid' : undefined}>
                        <PathText text={line.target?.label ?? ''} />
                      </Td>
                    )}
                    <Td numeric>
                      {line.item.hasSerialNumbers ? (
                        <span title="Anzahl der Seriennummern">{line.serialNumbers.length}</span>
                      ) : (
                        <NumberInput
                          aria-label={`Menge Zeile ${index + 1}`}
                          className="min-h-7 py-0.5 text-right"
                          value={line.quantity}
                          disabled={locked}
                          invalid={problem !== null && problem.startsWith('Die Menge')}
                          onClick={(event) => event.stopPropagation()}
                          onChange={(event) => changeLine(line.key, { quantity: event.target.value })}
                        />
                      )}
                    </Td>
                    <Td tone={line.item.hasSerialNumbers && line.serialNumbers.length === 0 ? 'invalid' : undefined}>
                      {line.item.hasSerialNumbers ? (
                        <Button
                          size="sm"
                          variant="ghost"
                          disabled={locked}
                          title={line.serialNumbers.slice(0, 20).join(', ') || 'Seriennummern wählen'}
                          onClick={(event) => {
                            event.stopPropagation()
                            setSerialDialog({ kind: 'line', key: line.key })
                          }}
                        >
                          {line.serialNumbers.length === 0 ? 'wählen' : String(line.serialNumbers.length)}
                        </Button>
                      ) : (
                        <span className="text-ink-subtle">–</span>
                      )}
                    </Td>
                    <Td>
                      <PathText text={line.description} />
                    </Td>
                    <Td title={message ?? 'gültig'}>
                      {message ? (
                        <span className="text-danger-text">
                          <Icon name="error" size={14} />
                        </span>
                      ) : (
                        <span className="text-success-text">
                          <Icon name="check" size={14} />
                        </span>
                      )}
                    </Td>
                  </Tr>
                  {notes.length > 0 && (
                    <Tr plain>
                      <Td />
                      <Td colSpan={columnCount - 1} className={issues.length > 0 ? 'whitespace-normal text-xs text-danger-text' : 'whitespace-normal text-xs text-warning-text'}>
                        {notes.join(' · ')}
                      </Td>
                    </Tr>
                  )}
                </Fragment>
              )
            })}
          </tbody>
        </Table>
        {state.lines.length === 0 && (
          <ListMessage dense>
            {mode === 'store'
              ? `Keine Zeilen. Kundenartikel von ${clientName} erfassen und «Einzelner Artikel hinzufügen» oder «aus Auftrag übernehmen».`
              : `Keine Zeilen. Kundenartikel von ${clientName} erfassen${mode === 'remove' ? ', «aus Auftrag übernehmen»' : ''} oder einen Bestand aus dem Baum hierher ziehen.`}
          </ListMessage>
        )}
      </div>

      <div className="flex shrink-0 items-center justify-end gap-3 border-t border-line bg-surface px-4 py-2">
        {wholeList !== null && <span className="truncate text-xs text-danger-text">{wholeList}</span>}
        {wholeList === null && overOpen.length > 0 && <span className="truncate text-xs text-danger-text">{overOpen.join(' ')}</span>}
        {state.lines.length > 0 && !allValid && overOpen.length === 0 && wholeList === null && (
          <span className="text-xs text-danger-text">Nicht alle Zeilen sind vollständig.</span>
        )}
        <Button variant="primary" disabled={locked || !allValid} onClick={() => void book()}>
          {busy ? 'Bucht …' : bookingModeTitles[modes[mode]]}
        </Button>
      </div>

      {serialDialog !== null && dialogItem !== null && (
        <SerialNumbersDialog
          mode={modes[mode]}
          clientId={clientId}
          item={dialogItem}
          source={needsSource(mode) ? dialogSource : null}
          forTask={hasTask}
          registerNew={mode === 'store' && state.registerNew && !hasTask}
          value={dialogValue}
          maxCount={dialogMax}
          onApply={applySerials}
          onClose={() => setSerialDialog(null)}
        />
      )}
      {taskDialog && directionOf(modes[mode]) !== null && (
        <DeskTaskDialog clientId={clientId} direction={directionOf(modes[mode]) ?? 1} onTake={takeTask} onClose={() => setTaskDialog(false)} />
      )}
    </div>
  )
}
