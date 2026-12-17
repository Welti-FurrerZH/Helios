import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query'
import { type ReactNode, useEffect, useRef, useState } from 'react'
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
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { todayIso } from '../../../lib/format'
import { useAuth } from '../../auth/authContext'
import { itemGroupApi, itemGroupOptionsQueryKey } from '../../item/groups/itemGroupApi'
import { itemApi, itemCategoryOptionsQueryKey, itemOptionQueryKey } from '../../item/items/itemApi'
import type { LocationOption } from '../structure/structureApi'
import { structureQueryKey } from '../structure/structureApi'
import { isStockKind, type WarehouseDrop, type WarehouseNodeRef } from '../structure/warehouseTypes'
import { IssueTaskDialog, ReturnDialog } from './BookingDialogs'
import {
  bookingItemsQueryKey,
  type BookingLineInput,
  type BookingLineProposal,
  type BookingMode,
  bookingModeTitles,
  bookingPermissions,
  bookingsApi,
  bookingsQueryKey,
  bookingTargetsQueryKey,
  defaultDescription,
  descriptionMaxLength,
  isoDateFromToday,
  itemSourcesQueryKey,
  maxBookingLines,
  parseQuantity,
  type ReturnProposal,
  type StockBookingResult,
  valueDateDaysAhead,
  valueDateDaysBack,
} from './bookingsApi'

// Reiter «Artikel-Lagerung» der Maske «Lager» (Entwurf «Lager» 2.1, 8.5; Paket LB): Unterreiter
// einlagern/auslagern/umlagern, Leiste mit Valuta und den vier Knöpfen, Erfassung in drei Zeilen, Liste
// der Zeilen und rechts unten der Knopf mit dem Titel des Unterreiters. Eine Buchung bucht alle Zeilen
// oder keine (R-L20); die Id des Vorgangs bleibt bis zum Erfolg, so bucht ein wiederholtes Senden nie
// doppelt (R-L35). Fehler je Zeile kommen vom Server.

export interface ItemStorageTabProps {
  /** Gewählter Knoten des Baums oder Zeile der Inhaltsliste. */
  selectedNode: WarehouseNodeRef | null
  /** Zuletzt auf den Reiter gezogener Knoten (jeder Wurf ein neues Objekt; mit `dropTarget`). */
  droppedNode: WarehouseNodeRef | WarehouseDrop | null
  /** Nach einer gelungenen Buchung (Baum und Inhaltsliste neu lesen). */
  onBooked: () => void
  /** Zeile zwischen Leiste und Erfassung (WMS: «Lagerkunde», WMS-Welle W6, OA). */
  filterRow?: ReactNode
}

type ModeKey = 'store' | 'remove' | 'move'

const modes: Record<ModeKey, BookingMode> = { store: 1, remove: 2, move: 3 }

const modeLabels: Record<ModeKey, string> = { store: 'einlagern', remove: 'auslagern', move: 'umlagern' }

interface Picked {
  id: string
  label: string
}

interface DraftLine {
  key: number
  item: Picked
  quantity: string
  source: Picked | null
  target: Picked | null
  orderText: string
  orderId: string | null
  taskId: string | null
  positionId: string | null
  description: string
}

interface EntryForm {
  groupId: string
  categoryId: string
  itemSearch: string
  item: Picked | null
  quantity: string
  source: Picked | null
  targetSearch: string
  target: Picked | null
  description: string
}

interface ModeState {
  form: EntryForm
  lines: DraftLine[]
  marked: ReadonlySet<number>
  /** Id des Vorgangs; neu erst nach einer gelungenen Buchung. */
  bookingId: string
  /** «Mietartikel Rücknahme» (nur Einlagern). */
  isReturn: boolean
  /** Zeilen aus «Artikel einlagern»: «Einzelner Artikel hinzufügen» gesperrt (wie das Original). */
  fromOrder: boolean
  /** Meldung des Servers je Zeile (Schlüssel der Zeile). */
  issues: ReadonlyMap<number, string>
}

interface Notice {
  tone: 'success' | 'warning' | 'error' | 'info'
  text: string
  details: string[]
}

const emptyForm = (description: string): EntryForm => ({
  groupId: '',
  categoryId: '',
  itemSearch: '',
  item: null,
  quantity: '',
  source: null,
  targetSearch: '',
  target: null,
  description,
})

const newState = (description: string): ModeState => ({
  form: emptyForm(description),
  lines: [],
  marked: new Set(),
  bookingId: crypto.randomUUID(),
  isReturn: false,
  fromOrder: false,
  issues: new Map(),
})

const needsSource = (mode: ModeKey) => mode !== 'store'
const needsTarget = (mode: ModeKey) => mode !== 'remove'

/** Pfad kürzen und ganz als Titel zeigen (8.5: Pfade enden mit «…»). */
function PathText({ text, empty = '–' }: { text: string; empty?: string }) {
  return <span title={text || undefined}>{text || empty}</span>
}

/** Fehler einer Zeile, wie die Maske ihn vor dem Senden sieht (R-L20); `null` = vollständig. */
function lineProblem(mode: ModeKey, line: DraftLine): string | null {
  const quantity = parseQuantity(line.quantity)
  if (quantity === null || quantity <= 0) {
    return 'Die Menge muss grösser als 0 sein.'
  }
  if (needsSource(mode) && line.source === null) {
    return 'Die Quelle fehlt.'
  }
  if (needsTarget(mode) && line.target === null) {
    return 'Das Ziel fehlt.'
  }
  if (mode === 'move' && line.source !== null && line.source.id === line.target?.id) {
    return 'Quelle und Ziel sind verschieden.'
  }
  if (line.description.trim() === '') {
    return 'Die Beschreibung fehlt.'
  }
  return null
}

const messageOf = (failure: unknown) => (failure instanceof Error ? failure.message : 'Der Aufruf ist gescheitert.')

/** Feld der Erfassung mit Beschriftung darüber (8.5). */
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

export function ItemStorageTab({ selectedNode, droppedNode, onBooked, filterRow }: ItemStorageTabProps) {
  const queryClient = useQueryClient()
  const { hasPermission, session } = useAuth()
  const canEdit = hasPermission(bookingPermissions.edit)
  const userName = session?.displayName ?? ''
  const describe = (mode: ModeKey) => defaultDescription(modes[mode], new Date(), userName)

  const [mode, setMode] = useState<ModeKey>('store')
  const [states, setStates] = useState<Record<ModeKey, ModeState>>(() => ({
    store: newState(describe('store')),
    remove: newState(describe('remove')),
    move: newState(describe('move')),
  }))
  const [valueDate, setValueDate] = useState(todayIso)
  const [dialog, setDialog] = useState<'issue' | 'return' | null>(null)
  const [notice, setNotice] = useState<Notice | null>(null)
  const [busy, setBusy] = useState(false)
  const nextKey = useRef(1)

  const state = states[mode]
  const { form } = state
  const update = (change: (current: ModeState) => ModeState) => setStates((all) => ({ ...all, [mode]: change(all[mode]) }))
  const setForm = (change: Partial<EntryForm>) => update((current) => ({ ...current, form: { ...current.form, ...change } }))

  // ---- Auswahllisten -----------------------------------------------------------------------------

  const groups = useQuery({ queryKey: itemGroupOptionsQueryKey(), queryFn: () => itemGroupApi.options(), staleTime: 300_000 })
  const categories = useQuery({ queryKey: itemCategoryOptionsQueryKey, queryFn: itemApi.categoryOptions, staleTime: 300_000 })
  const itemSearch = { search: form.itemSearch, groupId: form.groupId || undefined, categoryId: form.categoryId || undefined }
  const items = useQuery({
    queryKey: bookingItemsQueryKey(itemSearch),
    queryFn: () => bookingsApi.items(itemSearch),
    enabled: canEdit,
    placeholderData: keepPreviousData,
  })
  const sources = useQuery({
    queryKey: itemSourcesQueryKey(form.item?.id ?? ''),
    queryFn: () => bookingsApi.itemSources(form.item?.id ?? ''),
    enabled: form.item !== null && needsSource(mode),
  })
  const targets = useQuery({
    queryKey: bookingTargetsQueryKey(form.targetSearch),
    queryFn: () => bookingsApi.targets(form.targetSearch),
    enabled: canEdit && needsTarget(mode),
    placeholderData: keepPreviousData,
  })

  // ---- Zeilen ------------------------------------------------------------------------------------

  const addLines = (lines: Omit<DraftLine, 'key'>[], fromOrder = false) => {
    const room = Math.max(0, maxBookingLines - state.lines.length)
    const added = lines.slice(0, room).map((line) => ({ ...line, key: nextKey.current++ }))
    update((current) => ({ ...current, lines: [...current.lines, ...added], fromOrder: current.fromOrder || fromOrder }))
    if (lines.length > room) {
      setNotice({ tone: 'warning', text: `Eine Buchung hat höchstens ${maxBookingLines} Zeilen; ${lines.length - room} nicht übernommen.`, details: [] })
    }
  }

  const addSingle = () => {
    if (form.item === null) {
      setNotice({ tone: 'error', text: 'Zuerst einen Artikel wählen.', details: [] })
      return
    }
    addLines([
      {
        item: form.item,
        quantity: form.quantity,
        source: needsSource(mode) ? form.source : null,
        target: needsTarget(mode) ? form.target : null,
        orderText: '',
        orderId: null,
        taskId: null,
        positionId: null,
        description: form.description,
      },
    ])
    setForm({ quantity: '' })
    setNotice(null)
  }

  const fromProposal = (proposal: BookingLineProposal): Omit<DraftLine, 'key'> => ({
    item: { id: proposal.itemId, label: `${proposal.itemNumber} ${proposal.itemName}`.trim() || proposal.itemId },
    quantity: String(proposal.quantity),
    source: proposal.sourceLocationId ? { id: proposal.sourceLocationId, label: proposal.sourcePath } : null,
    target: proposal.targetLocationId ? { id: proposal.targetLocationId, label: proposal.targetPath } : null,
    orderText: proposal.orderTaskText,
    orderId: proposal.orderId,
    taskId: proposal.taskId,
    positionId: proposal.positionId,
    description: form.description,
  })

  const takeIssue = (lines: BookingLineProposal[]) => {
    setDialog(null)
    setNotice(null)
    addLines(lines.map(fromProposal))
  }

  const takeReturn = (proposal: ReturnProposal) => {
    setDialog(null)
    setNotice(proposal.notes.length > 0 ? { tone: 'info', text: 'Hinweise zur Rücknahme', details: proposal.notes } : null)
    addLines(proposal.lines.map(fromProposal), true)
  }

  const removeMarked = () =>
    update((current) => ({
      ...current,
      lines: current.lines.filter((line) => !current.marked.has(line.key)),
      marked: new Set(),
      fromOrder: current.fromOrder && current.lines.some((line) => !current.marked.has(line.key) && line.orderId !== null),
    }))

  const reset = () => {
    update(() => newState(describe(mode)))
    setNotice(null)
  }

  const toggle = (key: number) =>
    update((current) => {
      const marked = new Set(current.marked)
      if (marked.has(key)) {
        marked.delete(key)
      } else {
        marked.add(key)
      }
      return { ...current, marked }
    })

  const changeLine = (key: number, change: Partial<DraftLine>) =>
    update((current) => ({
      ...current,
      lines: current.lines.map((line) => (line.key === key ? { ...line, ...change } : line)),
      issues: new Map([...current.issues].filter(([issueKey]) => issueKey !== key)),
    }))

  /** Quelle bzw. Ziel aus der Erfassung gilt auch für die markierten Zeilen (Quelle nur bei gleichem Artikel). */
  const applyToMarked = (field: 'source' | 'target', value: Picked | null) =>
    update((current) => {
      const applies = (line: DraftLine) => current.marked.has(line.key) && (field === 'target' || line.item.id === current.form.item?.id)
      return {
        ...current,
        form: field === 'source' ? { ...current.form, source: value } : { ...current.form, target: value },
        lines: current.lines.map((line) => (!applies(line) ? line : field === 'source' ? { ...line, source: value } : { ...line, target: value })),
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
      const itemId = node.itemId
      void queryClient
        .fetchQuery({ queryKey: itemOptionQueryKey(itemId), queryFn: () => itemApi.option(itemId) })
        .then((option) => {
          const item = { id: option.id, label: `${option.number} ${option.name}`.trim() }
          const source = { id: node.locationId, label: node.path }
          if (field === 'list' && mode !== 'store') {
            // Ziehen eines Bestands auf die Liste: Zeile mit Quelle = Ort, Menge = Bestand (2.1).
            addLines([
              {
                item,
                quantity: String(node.quantity ?? ''),
                source,
                target: null,
                orderText: '',
                orderId: null,
                taskId: null,
                positionId: null,
                description: states[mode].form.description,
              },
            ])
          } else {
            setForm({ item, source: needsSource(mode) ? source : null })
          }
        })
        .catch((error: unknown) => setNotice({ tone: 'error', text: messageOf(error), details: [] }))
      return
    }
    if (typeof node.kind === 'number' && isStockKind(node.kind) && needsTarget(mode)) {
      // Ziehen eines Orts (Art 4–6) auf «Ziel»: Ziel aller markierten Zeilen und der Erfassung.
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
    // Ein gewählter Ort füllt ein leeres Ziel der Erfassung vor; nichts sonst.
    if (typeof selectedNode.kind === 'number' && isStockKind(selectedNode.kind) && needsTarget(mode) && states[mode].form.target === null) {
      setForm({ target: { id: selectedNode.locationId, label: selectedNode.path } })
    }
  }, [selectedNode])

  // ---- Buchen ------------------------------------------------------------------------------------

  const problems = new Map(state.lines.map((line) => [line.key, lineProblem(mode, line)]))
  const allValid = state.lines.length > 0 && [...problems.values()].every((problem) => problem === null)

  const book = async () => {
    const current = state
    const lines: BookingLineInput[] = current.lines.map((line, index) => ({
      lineNumber: index + 1,
      itemId: line.item.id,
      quantity: parseQuantity(line.quantity) ?? 0,
      sourceLocationId: needsSource(mode) ? (line.source?.id ?? null) : null,
      targetLocationId: needsTarget(mode) ? (line.target?.id ?? null) : null,
      description: line.description.trim(),
      orderId: mode === 'move' ? null : line.orderId,
      taskId: mode === 'move' ? null : line.taskId,
      positionId: mode === 'move' ? null : line.positionId,
    }))
    setBusy(true)
    setNotice(null)
    let result: StockBookingResult
    try {
      result = await bookingsApi.book({
        bookingId: current.bookingId,
        mode: modes[mode],
        valueDate: mode === 'move' ? null : valueDate || null,
        isReturn: mode === 'store' && current.isReturn,
        lines,
      })
    } catch (error) {
      // Die Id bleibt: Ein erneutes Senden bucht nicht doppelt (R-L35).
      const conflict = error instanceof ApiError && error.isConflict
      setNotice({
        tone: 'error',
        text: conflict ? `${error.message} Bitte erneut buchen.` : messageOf(error),
        details: error instanceof ApiError ? error.details.map((detail) => detail.message).filter((text) => text !== error.message) : [],
      })
      setBusy(false)
      return
    }
    setBusy(false)
    if (result.issues.length > 0) {
      const keyOf = new Map(current.lines.map((line, index) => [index + 1, line.key]))
      const issues = new Map<number, string>()
      for (const issue of result.issues) {
        const key = keyOf.get(issue.lineNumber)
        if (key !== undefined) {
          issues.set(key, issues.has(key) ? `${issues.get(key)} ${issue.message}` : issue.message)
        }
      }
      update((latest) => ({ ...latest, issues }))
      setNotice({ tone: 'error', text: `Nichts gebucht: ${issues.size} Zeile${issues.size === 1 ? '' : 'n'} fehlerhaft.`, details: [] })
      return
    }
    update(() => ({ ...newState(describe(mode)), form: { ...emptyForm(describe(mode)), groupId: current.form.groupId, categoryId: current.form.categoryId } }))
    setNotice({
      tone: result.warnings.length > 0 ? 'warning' : 'success',
      text: `Gebucht: ${result.movementCount} Bewegung${result.movementCount === 1 ? '' : 'en'}.`,
      details: result.warnings,
    })
    void queryClient.invalidateQueries({ queryKey: bookingsQueryKey })
    void queryClient.invalidateQueries({ queryKey: structureQueryKey })
    onBooked()
  }

  // ---- Darstellung -------------------------------------------------------------------------------

  const showSource = needsSource(mode)
  const showTarget = needsTarget(mode)
  const showOrder = mode === 'remove' || (mode === 'store' && state.fromOrder)
  const markedCount = state.marked.size
  const sourceOptions: LocationOption[] = sources.data ?? []
  const targetOptions: LocationOption[] = targets.data?.items ?? []
  const itemOptions = items.data?.items ?? []
  const marked = state.lines.filter((line) => state.marked.has(line.key))
  const singleMarked = marked.length === 1 ? marked[0] : undefined
  const locked = !canEdit || busy

  return (
    <div className="flex min-h-0 flex-1 flex-col">
      <TabBar>
        {(Object.keys(modes) as ModeKey[]).map((key) => (
          <TabButton key={key} tab={key} current={mode} onSelect={setMode} disabled={busy}>
            {modeLabels[key]}
          </TabButton>
        ))}
      </TabBar>

      {/* Leiste: Bezeichnung der Buchungsart, Valuta, die vier Knöpfe. */}
      <Bar className="flex-wrap gap-x-1 gap-y-1 py-1">
        <span className="mr-2 text-sm font-semibold text-ink">{bookingModeTitles[modes[mode]]}</span>
        <label htmlFor="booking-value-date" className="text-sm text-ink-muted">
          Valuta
        </label>
        <TextInput
          id="booking-value-date"
          type="date"
          className="w-36"
          value={mode === 'move' ? todayIso() : valueDate}
          min={isoDateFromToday(-valueDateDaysBack)}
          max={isoDateFromToday(valueDateDaysAhead)}
          disabled={locked || mode === 'move'}
          title={mode === 'move' ? 'Beim Umlagern gilt der Buchungstag.' : undefined}
          onChange={(event) => setValueDate(event.target.value)}
        />
        <ToolbarSeparator />
        <ToolbarButton icon="plus" disabled={locked || state.fromOrder || form.item === null} onClick={addSingle}>
          Einzelner Artikel hinzufügen
        </ToolbarButton>
        <ToolbarButton icon="download" disabled={locked || mode === 'move'} onClick={() => setDialog(mode === 'store' ? 'return' : 'issue')}>
          aus Auftrag übernehmen
        </ToolbarButton>
        <ToolbarButton icon="undo" disabled={busy} onClick={reset}>
          Zurücksetzen
        </ToolbarButton>
        {mode === 'store' && (
          <Checkbox
            className="ml-2"
            label="Mietartikel Rücknahme"
            checked={state.isReturn || state.fromOrder}
            disabled={locked || state.fromOrder}
            title={state.fromOrder ? 'Zeilen aus «Artikel einlagern» sind immer Rücknahmen.' : undefined}
            onChange={(checked) => update((current) => ({ ...current, isReturn: checked }))}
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

      {/* Erfassung in drei Zeilen (8.5), Beschriftung über dem Feld. */}
      <fieldset className="flex shrink-0 flex-col gap-1.5 border-b border-line bg-surface px-4 py-2" disabled={locked}>
        <div className="flex flex-wrap gap-x-2 gap-y-1.5" data-warehouse-drop="item">
          <StackedField label="Artikelgruppe" htmlFor="booking-group" className="w-[200px]">
            <Select id="booking-group" value={form.groupId} onChange={(event) => setForm({ groupId: event.target.value, item: null, source: null })}>
              <option value="">(alle)</option>
              {(groups.data ?? []).map((group) => (
                <option key={group.id} value={group.id}>
                  {`${group.number} ${group.name}`.trim()}
                </option>
              ))}
            </Select>
          </StackedField>
          <StackedField label="Artikelkategorie" htmlFor="booking-category" className="w-[200px]">
            <Select id="booking-category" value={form.categoryId} onChange={(event) => setForm({ categoryId: event.target.value, item: null, source: null })}>
              <option value="">(alle)</option>
              {(categories.data ?? []).map((category) => (
                <option key={category.id} value={category.id}>
                  {`${category.number} ${category.name}`.trim()}
                </option>
              ))}
            </Select>
          </StackedField>
          <StackedField label="Artikel" htmlFor="booking-item" required className="w-[380px]">
            <div className="flex gap-1">
              <SearchInput
                aria-label="Artikel suchen"
                placeholder="Suchen"
                className="w-28 shrink-0"
                value={form.itemSearch}
                onChange={(event) => setForm({ itemSearch: event.target.value })}
              />
              <Select
                id="booking-item"
                aria-required
                className="min-w-0 flex-1"
                value={form.item?.id ?? ''}
                onChange={(event) => {
                  const option = itemOptions.find((entry) => entry.id === event.target.value)
                  setForm({ item: option ? { id: option.id, label: `${option.number} ${option.name}`.trim() } : null, source: null })
                }}
              >
                <option value="">{items.isFetching ? 'Lädt …' : '(Artikel wählen)'}</option>
                {form.item !== null && !itemOptions.some((entry) => entry.id === form.item?.id) && <option value={form.item.id}>{form.item.label}</option>}
                {itemOptions.map((option) => (
                  <option key={option.id} value={option.id}>
                    {`${option.number} ${option.name}`.trim()}
                  </option>
                ))}
              </Select>
            </div>
          </StackedField>
          <StackedField label="Menge" htmlFor="booking-quantity" required className="w-[120px]">
            <NumberInput id="booking-quantity" aria-required value={form.quantity} onChange={(event) => setForm({ quantity: event.target.value })} />
          </StackedField>
        </div>

        {(showSource || showTarget) && (
          <div className="flex flex-wrap gap-x-2 gap-y-1.5">
            {showSource && (
              <StackedField label="Quelle" htmlFor="booking-source" required className={showTarget ? 'w-[460px]' : 'min-w-[300px] flex-1'}>
                <Select
                  id="booking-source"
                  aria-required
                  title={form.source?.label}
                  value={form.source?.id ?? ''}
                  disabled={form.item === null}
                  onChange={(event) => {
                    const option = sourceOptions.find((entry) => entry.id === event.target.value)
                    applyToMarked('source', option ? { id: option.id, label: option.path } : null)
                  }}
                >
                  <option value="">{form.item === null ? '(zuerst Artikel wählen)' : sources.isFetching ? 'Lädt …' : sourceOptions.length === 0 ? '(kein Bestand im Sichtbereich)' : '(Quelle wählen)'}</option>
                  {form.source !== null && !sourceOptions.some((entry) => entry.id === form.source?.id) && <option value={form.source.id}>{form.source.label}</option>}
                  {sourceOptions.map((option) => (
                    <option key={option.id} value={option.id}>
                      {option.path}
                    </option>
                  ))}
                </Select>
              </StackedField>
            )}
            {showTarget && (
              <StackedField label="Ziel" htmlFor="booking-target" required className={showSource ? 'w-[460px]' : 'min-w-[300px] flex-1'}>
                <div className="flex gap-1" data-warehouse-drop="target">
                  <SearchInput
                    aria-label="Ziel suchen"
                    placeholder="Suchen"
                    className="w-28 shrink-0"
                    value={form.targetSearch}
                    onChange={(event) => setForm({ targetSearch: event.target.value })}
                  />
                  <Select
                    id="booking-target"
                    aria-required
                    className="min-w-0 flex-1"
                    title={form.target?.label}
                    value={form.target?.id ?? ''}
                    onChange={(event) => {
                      const option = targetOptions.find((entry) => entry.id === event.target.value)
                      applyToMarked('target', option ? { id: option.id, label: option.path } : null)
                    }}
                  >
                    <option value="">{targets.isFetching ? 'Lädt …' : '(Ziel wählen oder Ort hierher ziehen)'}</option>
                    {form.target !== null && !targetOptions.some((entry) => entry.id === form.target?.id) && <option value={form.target.id}>{form.target.label}</option>}
                    {targetOptions.map((option) => (
                      <option key={option.id} value={option.id}>
                        {option.path}
                      </option>
                    ))}
                  </Select>
                </div>
              </StackedField>
            )}
          </div>
        )}

        <div className="flex flex-wrap gap-x-2 gap-y-1.5">
          {showOrder && (
            <StackedField label="Bestellung" htmlFor="booking-order" className="w-[300px]">
              <TextInput id="booking-order" readOnly value={singleMarked?.orderText ?? ''} />
            </StackedField>
          )}
          <StackedField label="Beschreibung" htmlFor="booking-description" required className="min-w-[240px] flex-1">
            <TextInput
              id="booking-description"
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
      </fieldset>

      {/* Leiste der Liste. */}
      <Bar className="py-1">
        <ToolbarButton icon="trash" danger disabled={locked || markedCount === 0} onClick={removeMarked}>
          Einträge entfernen
        </ToolbarButton>
        <span className="ml-auto text-xs text-ink-subtle">
          {`${state.lines.length} Zeile${state.lines.length === 1 ? '' : 'n'}${markedCount > 0 ? `, ${markedCount} markiert` : ''}`}
        </span>
      </Bar>

      <div className="min-h-32 flex-1 overflow-auto bg-surface" data-warehouse-drop={mode === 'store' ? undefined : 'list'}>
        <Table singleLine dense>
          <TableHead>
            <tr>
              <Th className="w-8">
                <span className="sr-only">Markiert</span>
              </Th>
              <Th>Artikel</Th>
              {showOrder && <Th className="w-32">Bestellung</Th>}
              {showSource && <Th>Quelle</Th>}
              {showTarget && <Th>Ziel</Th>}
              <Th className="w-24" numeric>
                Menge
              </Th>
              <Th>Beschreibung</Th>
              <Th className="w-8">
                <span className="sr-only">Gültig</span>
              </Th>
            </tr>
          </TableHead>
          <tbody>
            {state.lines.map((line, index) => {
              const issue = state.issues.get(line.key)
              const problem = problems.get(line.key) ?? null
              const message = issue ?? problem
              return (
                <Tr key={line.key} selected={state.marked.has(line.key)} tone={issue ? 'invalid' : undefined} onClick={() => toggle(line.key)}>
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
                    <PathText text={line.item.label} />
                  </Td>
                  {showOrder && <Td>{line.orderText}</Td>}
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
                    <NumberInput
                      aria-label={`Menge Zeile ${index + 1}`}
                      className="min-h-7 py-0.5 text-right"
                      value={line.quantity}
                      disabled={locked}
                      invalid={parseQuantity(line.quantity) === null || (parseQuantity(line.quantity) ?? 0) <= 0}
                      onClick={(event) => event.stopPropagation()}
                      onChange={(event) => changeLine(line.key, { quantity: event.target.value })}
                    />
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
              )
            })}
          </tbody>
        </Table>
        {state.lines.length === 0 && (
          <ListMessage dense>
            {mode === 'store'
              ? 'Keine Zeilen. Artikel erfassen und «Einzelner Artikel hinzufügen» oder «aus Auftrag übernehmen».'
              : 'Keine Zeilen. Artikel erfassen, «aus Auftrag übernehmen» oder einen Bestand aus dem Baum hierher ziehen.'}
          </ListMessage>
        )}
      </div>

      <div className="flex shrink-0 items-center justify-end gap-3 border-t border-line bg-surface px-4 py-2">
        {state.lines.length > 0 && !allValid && <span className="text-xs text-danger-text">Nicht alle Zeilen sind vollständig.</span>}
        <Button variant="primary" disabled={locked || !allValid} onClick={() => void book()}>
          {busy ? 'Bucht …' : bookingModeTitles[modes[mode]]}
        </Button>
      </div>

      {dialog === 'issue' && <IssueTaskDialog onClose={() => setDialog(null)} onTake={takeIssue} />}
      {dialog === 'return' && <ReturnDialog onClose={() => setDialog(null)} onTake={takeReturn} />}
    </div>
  )
}
