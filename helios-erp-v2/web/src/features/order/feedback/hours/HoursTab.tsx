import { orderStatusLabel } from '../../../../lib/orderStatus'
import { useQuery } from '@tanstack/react-query'
import { type ReactNode, useEffect, useEffectEvent, useId, useMemo, useRef, useState } from 'react'
import {
  Badge,
  Banner,
  BannerAction,
  Bar,
  Button,
  CellButton,
  FieldHint,
  Icon,
  ListMessage,
  PaneTitle,
  ScrollArea,
  TabBar,
  TabButton,
  Table,
  TableHead,
  Td,
  TextInput,
  Th,
  Tr,
} from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { customerApi, customerOptionsByIdsQueryKey } from '../../../customer/customers/customerApi'
import { formatDossierNumber } from '../../../project/dossiers/dossierApi'
import { useOfferTypeValues } from '../../../quotation/offers/OfferHeaderForm'
import { confirmDiscard, toApiError } from '../../../quotation/offers/offerDrafts'
import { orderApi, orderTypeGroups } from '../../orders/orderApi'
import {
  feedbackApi,
  type FeedbackJump,
  feedbackLimits,
  feedbackResourceKinds,
  type FeedbackTabProps,
  orderFeedbackQueryKey,
  type SaveTaskReportInput,
  type TaskFeedback,
} from '../feedbackApi'
import { dateText, formatQuantity, taskLabel } from '../feedbackFormat'
import { useTabActions } from '../useTabActions'
import { isPersonKind, sumOf } from './feedbackHours'
import { useFeedbackResources } from './feedbackResources'
import { FeedbackSearchDialog } from './FeedbackSearchDialog'
import { resourceFieldId, ResourceTable } from './ResourceTable'
import {
  changedRowKeys,
  checkTask,
  commitField,
  draftOfTask,
  isTaskDirty,
  newRow,
  parseRow,
  removedRowCount,
  type ResourceRowDraft,
  rowCounts,
  type RowField,
  rowLock,
  type TaskDraft,
} from './taskDrafts'

// Reiter «Arbeitszeiten» (Original: Maske «Auftragsrückmeldung», PostOrder.resolved.xml; Entwurf
// Rückmeldung 2.5, 4.2 bis 4.4, 5.6, 5.7): «Suchen» (F3) wählt eine Etappe und lädt ihren Auftrag mit
// allen Etappen, den gespeicherten Ist-Zeilen und den Vorschlägen aus der Disposition. Gruppe
// «Auftrag» (eine Textzeile), Gruppe «Details» (Etappen mit änderbarer Beschreibung), darunter die
// Unterreiter «Mitarbeiter (n)» und «Fahrzeug (n)» der gewählten Etappe mit «Neu» und «Löschen».
// «Speichern» schickt je geänderter Etappe einen Befehl, nacheinander; damit ist die Etappe
// rückgemeldet (Status 30). Die Unterliste «Extra» des Originals entfällt (W-Rm-04).

type Variant = 'person' | 'vehicle'

const noTasks: TaskFeedback[] = []
const noKeys: ReadonlySet<string> = new Set<string>()
const emptyDraft: TaskDraft = { description: '', rows: [] }
const emptyPreset = { dossier: '', order: '' }

/** Eine Angabe der Gruppe «Auftrag»: Beschriftung und Wert, zusammen in einer Zeile. */
function Fact({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex max-w-full min-w-0 items-baseline gap-1.5">
      <dt className="shrink-0 text-xs text-ink-muted">{label}</dt>
      <dd className="min-w-0 truncate text-sm text-ink">{children}</dd>
    </div>
  )
}

export function HoursTab(props: FeedbackTabProps) {
  const { active, readOnly, jump } = props
  const uid = useId()
  const statuses = useOfferTypeValues(orderTypeGroups.status).values
  const resources = useFeedbackResources()

  const newCounter = useRef(0)
  const pendingFocus = useRef<string | null>(null)

  const [loadedTaskId, setLoadedTaskId] = useState<string | null>(null)
  const [edits, setEdits] = useState<Record<string, TaskDraft>>({})
  const [selectedTaskId, setSelectedTaskId] = useState<string | null>(null)
  const [variant, setVariant] = useState<Variant>('person')
  const [selectedRowKey, setSelectedRowKey] = useState<string | null>(null)
  const [searchOpen, setSearchOpen] = useState(false)
  const [searchPreset, setSearchPreset] = useState(emptyPreset)
  const [messages, setMessages] = useState<string[]>([])
  const [invalidKeys, setInvalidKeys] = useState<ReadonlySet<string>>(noKeys)
  const [failure, setFailure] = useState<{ error: ApiError; label: string } | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  const query = useQuery({
    queryKey: orderFeedbackQueryKey(loadedTaskId),
    queryFn: () => feedbackApi.orderFeedback(loadedTaskId ?? ''),
    enabled: loadedTaskId !== null,
    // Der Stand ändert sich nicht unter den Eingaben weg; neu gelesen wird mit «Aktualisieren».
    refetchOnWindowFocus: false,
  })
  const feedback = loadedTaskId === null ? undefined : query.data
  const tasks = feedback?.tasks ?? noTasks

  /** Eingaben je Etappe im Stand des Servers. */
  const initial = useMemo(() => new Map(tasks.map((task) => [task.taskId, draftOfTask(task)])), [tasks])
  const initialOf = (taskId: string): TaskDraft => initial.get(taskId) ?? emptyDraft
  const draftOf = (taskId: string): TaskDraft => edits[taskId] ?? initialOf(taskId)

  const dirtyTasks = tasks.filter((task) => {
    const draft = edits[task.taskId]
    return draft !== undefined && isTaskDirty(draft, initialOf(task.taskId))
  })
  const dirty = dirtyTasks.length > 0

  const task = tasks.find((entry) => entry.taskId === selectedTaskId) ?? tasks.find((entry) => entry.taskId === feedback?.selectedTaskId) ?? tasks[0] ?? null
  const draft = task === null ? emptyDraft : draftOf(task.taskId)
  const shownRows = draft.rows.filter((row) => isPersonKind(row.resourceKind) === (variant === 'person'))
  const personCount = draft.rows.filter((row) => isPersonKind(row.resourceKind)).length
  const selectedRow = shownRows.find((row) => row.key === selectedRowKey) ?? null
  const tableId = `${uid}-${variant}`

  /** Warum sich eine Etappe nicht rückmelden lässt (RF-45, RF-47); `null`, wenn sie änderbar ist. */
  const taskLock = (entry: TaskFeedback): string | null =>
    readOnly
      ? 'Nur Lesen'
      : entry.isLocked
        ? 'Verrechnet: Die Rückmeldung dieser Etappe ist nur noch lesbar.'
        : !entry.isReportable
          ? `Die Etappe hat den Status «${orderStatusLabel(statuses, entry.taskStatus) || entry.taskStatus}» und lässt sich nicht rückmelden.`
          : null
  const lock = task === null ? 'Keine Etappe gewählt.' : taskLock(task)

  // ---- Laden -----------------------------------------------------------------------------------

  const clearInput = () => {
    setEdits({})
    setSelectedRowKey(null)
    setMessages([])
    setInvalidKeys(noKeys)
    setFailure(null)
    setNotice(null)
  }

  /** Lädt den Auftrag der Etappe; dieselbe Etappe wird neu gelesen. */
  const load = (taskId: string) => {
    clearInput()
    setSelectedTaskId(null)
    if (taskId === loadedTaskId) {
      void query.refetch()
    } else {
      setLoadedTaskId(taskId)
    }
  }

  const onPick = (taskId: string) => {
    if (dirty && !confirmDiscard()) {
      return
    }
    setSearchOpen(false)
    setSearchPreset(emptyPreset)
    load(taskId)
  }

  const onRefresh = () => {
    if (loadedTaskId === null || (dirty && !confirmDiscard())) {
      return
    }
    load(loadedTaskId)
  }

  // Sprung aus einer anderen Maske: mit Etappe wird ihr Auftrag geladen; nur mit Auftrag öffnet sich
  // die Suche mit seiner Nummer. Der Rahmen hat bei ungespeicherten Eingaben schon nachgefragt.
  const handledJump = useRef<number | null>(null)
  const onJump = useEffectEvent(async (next: FeedbackJump) => {
    if (next.taskId !== null) {
      load(next.taskId)
      return
    }
    let orderNumber = next.orderNumber
    if (orderNumber === null && next.orderId !== null) {
      try {
        orderNumber = (await orderApi.get(next.orderId)).number
      } catch {
        // Ohne Nummer bleibt die Suche leer; der Reiter «Auftragsdetail» meldet den Fehler.
        return
      }
    }
    if (orderNumber !== null && orderNumber > 0) {
      setSearchPreset({ dossier: '', order: formatOrderNumber(orderNumber) })
      if (active) {
        setSearchOpen(true)
      }
    }
  })
  useEffect(() => {
    if (jump === null || jump === undefined || jump.nonce === handledJump.current) {
      return
    }
    handledJump.current = jump.nonce
    void onJump(jump)
  }, [jump])

  // ---- Eingaben --------------------------------------------------------------------------------

  const updateTask = (taskId: string, change: (current: TaskDraft) => TaskDraft) =>
    setEdits((current) => ({ ...current, [taskId]: change(current[taskId] ?? initialOf(taskId)) }))

  const updateRow = (key: string, change: (row: ResourceRowDraft) => ResourceRowDraft) => {
    if (task !== null) {
      updateTask(task.taskId, (current) => ({ ...current, rows: current.rows.map((row) => (row.key === key ? change(row) : row)) }))
    }
  }

  const onRowChange = (key: string, change: Partial<ResourceRowDraft>) => {
    updateRow(key, (row) => ({ ...row, ...change }))
    if (invalidKeys.has(key)) {
      setInvalidKeys((current) => new Set([...current].filter((entry) => entry !== key)))
    }
  }

  const onRowCommit = (key: string, field: RowField) => updateRow(key, (row) => commitField(row, field))

  const selectTask = (taskId: string) => {
    if (taskId !== task?.taskId) {
      setSelectedTaskId(taskId)
      setSelectedRowKey(null)
    }
  }

  const onNew = () => {
    if (task === null || lock !== null || saving) {
      return
    }
    newCounter.current += 1
    const key = `n:${newCounter.current}`
    const kind = variant === 'person' ? feedbackResourceKinds.employee : feedbackResourceKinds.vehicle
    updateTask(task.taskId, (current) => ({ ...current, rows: [...current.rows, newRow(key, kind, task)] }))
    setSelectedRowKey(key)
    pendingFocus.current = key
  }

  // Nach «Neu» steht der Zeiger im Auswahlfeld der Ressource der neuen Zeile.
  useEffect(() => {
    const key = pendingFocus.current
    if (key === null) {
      return
    }
    const index = shownRows.findIndex((row) => row.key === key)
    if (index >= 0) {
      pendingFocus.current = null
      document.getElementById(resourceFieldId(tableId, index))?.focus()
    }
  })

  const deleteLock = lock ?? (selectedRow === null ? 'Zuerst eine Zeile markieren.' : rowLock(selectedRow))

  const onDeleteRow = () => {
    if (task === null || selectedRow === null || deleteLock !== null || saving) {
      return
    }
    const key = selectedRow.key
    updateTask(task.taskId, (current) => ({ ...current, rows: current.rows.filter((row) => row.key !== key) }))
    setSelectedRowKey(null)
  }

  // ---- Speichern -------------------------------------------------------------------------------

  const save = async (): Promise<boolean> => {
    if (readOnly || saving || feedback === undefined) {
      return false
    }
    if (dirtyTasks.length === 0) {
      return true
    }
    // Zuerst alle geänderten Etappen prüfen; gespeichert wird nur, wenn alle in Ordnung sind.
    const jobs: { taskId: string; label: string; input: SaveTaskReportInput }[] = []
    const problems: string[] = []
    const flagged: string[] = []
    for (const entry of dirtyTasks) {
      const entryDraft = draftOf(entry.taskId)
      const label = taskLabel(feedback.orderNumber, entry.taskNumber)
      if (entryDraft.description.length > feedbackLimits.description) {
        problems.push(`${label}: Die Beschreibung ist länger als ${feedbackLimits.description} Zeichen.`)
      }
      const check = checkTask(entryDraft, entry.dateFrom, (row) => `${label}, ${resources.label(row.resourceKind, row.resourceId)}`)
      problems.push(...check.messages)
      flagged.push(...check.invalidKeys)
      jobs.push({
        taskId: entry.taskId,
        label,
        // Ohne Rückmeldung keine Versionsmarke; gibt es beim Speichern doch eine, antwortet der Server mit 409.
        input: { expectedVersion: entry.reportId === null ? null : entry.reportVersion, description: entryDraft.description, rows: check.rows },
      })
    }
    setFailure(null)
    setNotice(null)
    setMessages(problems)
    setInvalidKeys(flagged.length === 0 ? noKeys : new Set(flagged))
    if (problems.length > 0) {
      return false
    }

    setSaving(true)
    const saved: typeof jobs = []
    try {
      // Je Etappe ein Befehl, nacheinander (Entwurf 5.7); beim ersten Fehler bleibt der Rest ungespeichert.
      for (const job of jobs) {
        try {
          await feedbackApi.saveTaskReport(job.taskId, job.input)
        } catch (caught) {
          setFailure({ error: toApiError(caught), label: job.label })
          break
        }
        saved.push(job)
      }
      if (saved.length > 0) {
        // Es bleiben nur die Eingaben der Etappen, die noch nicht gespeichert sind; alles andere zeigt den neuen Stand.
        const pending = new Set(jobs.filter((job) => !saved.includes(job)).map((job) => job.taskId))
        setEdits((current) => Object.fromEntries(Object.entries(current).filter(([taskId]) => pending.has(taskId))))
        await query.refetch()
        setNotice(`Gespeichert: ${saved.map((job) => job.label).join(', ')}.`)
      }
    } finally {
      setSaving(false)
    }
    return saved.length === jobs.length
  }

  /** Aktuellen Stand laden: Eingaben verwerfen und neu lesen. */
  const reload = () => {
    if (loadedTaskId !== null) {
      load(loadedTaskId)
    }
  }

  const busy = saving || query.isFetching

  useTabActions(props, { save, refresh: onRefresh, search: () => setSearchOpen(true), discard: clearInput }, { dirty, busy })

  // ---- Ausgabe ----------------------------------------------------------------------------------

  const customerId = feedback?.customerId ?? null
  const customerIds = useMemo(() => (customerId === null ? [] : [customerId]), [customerId])
  const customerQuery = useQuery({
    queryKey: customerOptionsByIdsQueryKey(customerIds),
    queryFn: () => customerApi.optionsByIds(customerIds),
    enabled: customerIds.length > 0,
    staleTime: 60_000,
  })
  const customerName = customerQuery.data?.[0]?.name ?? (customerQuery.isFetching ? '…' : '')

  const changedKeys = task === null ? noKeys : changedRowKeys(draft, initialOf(task.taskId))
  const removed = task === null ? 0 : removedRowCount(draft, initialOf(task.taskId))
  const parsedRows = shownRows.map((row) => ({ row, parsed: parseRow(row) }))
  const hoursTotal = sumOf(parsedRows.map(({ parsed }) => parsed.hours.value ?? 0))
  const kilometresTotal = sumOf(parsedRows.map(({ parsed }) => parsed.kilometres.value ?? 0))
  const breakTotal = sumOf(shownRows.map((row) => row.breakHours))
  const withoutFunction = lock !== null ? 0 : shownRows.filter((row) => row.functionId === '' && rowLock(row) === null && rowCounts(row)).length
  const loadError = loadedTaskId !== null && query.error ? (query.error as Error) : null
  const shownMessages = messages.slice(0, 8)

  return (
    <>
      {loadError !== null && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={reload}>Erneut laden</BannerAction>}>
          <p className="font-medium">{loadError.message}</p>
        </Banner>
      )}

      {messages.length > 0 && (
        <Banner tone="error" role="alert">
          <p className="font-medium">Bitte berichtigen; es wurde nichts gespeichert.</p>
          <ul className="mt-1 list-inside list-disc text-xs">
            {shownMessages.map((message) => (
              <li key={message}>{message}</li>
            ))}
            {messages.length > shownMessages.length && <li>und {messages.length - shownMessages.length} weitere</li>}
          </ul>
        </Banner>
      )}

      {failure !== null && (
        <Banner tone="error" role="alert">
          <p className="font-medium">
            {failure.label}: {failure.error.message}
          </p>
          {failure.error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {failure.error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {failure.error.isConflict && (
            <>
              <p className="text-xs">Die Etappe wurde inzwischen von jemand anderem oder von der Schnittstelle rückgemeldet.</p>
              <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>
            </>
          )}
        </Banner>
      )}

      {notice !== null && (
        <Banner tone="success" role="status" action={<BannerAction onClick={() => setNotice(null)}>Schliessen</BannerAction>}>
          <p>{notice}</p>
        </Banner>
      )}

      {resources.failed && (
        <Banner tone="neutral" role="status">
          <p>Mitarbeiter, Fahrzeuge oder Funktionen konnten nicht geladen werden; die Auswahl ist unvollständig.</p>
        </Banner>
      )}

      {loadedTaskId === null && (
        <ScrollArea className="px-4 py-3">
          <p className="text-ink-subtle">Noch kein Auftrag geladen. «Suchen» (F3) wählt eine Etappe und lädt ihren Auftrag mit den disponierten Mitarbeitern und Fahrzeugen als Vorschlag.</p>
          <div className="mt-3">
            <Button icon="search" onClick={() => setSearchOpen(true)}>
              Suchen
            </Button>
          </div>
        </ScrollArea>
      )}

      {loadedTaskId !== null && feedback === undefined && (
        <ScrollArea>
          {query.isLoading && (
            <ListMessage loading>
              Lädt …
            </ListMessage>
          )}
        </ScrollArea>
      )}

      {feedback !== undefined && (
        <>
          <section aria-labelledby={`${uid}-order-title`} className="shrink-0 border-b border-line px-4 py-2">
            <PaneTitle level={3} id={`${uid}-order-title`} className="mb-1">
              Auftrag
            </PaneTitle>
            <dl className="flex flex-wrap items-baseline gap-x-6 gap-y-1">
              <Fact label="Auftrags-Nr.">
                <span className="font-semibold tabular-nums">{formatOrderNumber(feedback.orderNumber)}</span>
                {feedback.orderTitle !== '' && ` – ${feedback.orderTitle}`}
              </Fact>
              <Fact label="Referenz Auftrags-Nr.">
                <span className="tabular-nums">{formatOrderNumber(feedback.sourceOrderNumber) || '–'}</span>
              </Fact>
              <Fact label="Status">{orderStatusLabel(statuses, feedback.orderStatus) || '–'}</Fact>
              <Fact label="Kunde">{customerName || '–'}</Fact>
              <Fact label="Dossier">
                <span className="tabular-nums">{formatDossierNumber(feedback.dossierNumber) || '–'}</span>
              </Fact>
            </dl>
          </section>

          <section aria-labelledby={`${uid}-details-title`} className="flex max-h-[36%] min-h-28 shrink-0 flex-col border-b border-line">
            <PaneTitle level={3} id={`${uid}-details-title`} className="mx-4 mt-2 mb-1 shrink-0">
              Details
            </PaneTitle>
            <div className="min-h-0 flex-1 overflow-auto">
              <Table dense singleLine className="min-w-[60rem]">
                <TableHead>
                  <tr>
                    <Th className="w-14">Nr.</Th>
                    <Th className="w-36">Status</Th>
                    <Th className="w-24">Datum von</Th>
                    <Th className="w-24">Datum bis</Th>
                    <Th className="w-20">Zeit von</Th>
                    <Th className="w-20">Zeit bis</Th>
                    <Th>Beschreibung</Th>
                    <Th className="w-44">
                      <span className="sr-only">Kennzeichen</span>
                    </Th>
                  </tr>
                </TableHead>
                <tbody>
                  {tasks.map((entry) => {
                    const entryLock = taskLock(entry)
                    const entryDraft = draftOf(entry.taskId)
                    const entryDirty = dirtyTasks.includes(entry)
                    const isSelected = entry.taskId === task?.taskId
                    return (
                      <Tr
                        key={entry.taskId}
                        selected={isSelected}
                        tone={entryDirty ? 'changed' : undefined}
                        title={readOnly ? undefined : (entryLock ?? undefined)}
                        onClick={() => selectTask(entry.taskId)}
                        onFocus={() => selectTask(entry.taskId)}
                      >
                        <Td flush className="tabular-nums">
                          <CellButton selected={isSelected} aria-label={`Etappe ${entry.taskNumber}`}>
                            {entry.taskNumber}
                          </CellButton>
                        </Td>
                        <Td>{orderStatusLabel(statuses, entry.taskStatus)}</Td>
                        <Td className="tabular-nums">{dateText(entry.dateFrom)}</Td>
                        <Td className="tabular-nums">{dateText(entry.dateTo)}</Td>
                        <Td className="tabular-nums">{entry.timeFrom ?? ''}</Td>
                        <Td className="tabular-nums">{entry.timeTo ?? ''}</Td>
                        <Td>
                          <TextInput
                            aria-label={`Beschreibung der Etappe ${entry.taskNumber}`}
                            maxLength={feedbackLimits.description}
                            title={entryLock ?? undefined}
                            disabled={entryLock !== null || saving}
                            value={entryDraft.description}
                            onChange={(event) => updateTask(entry.taskId, (current) => ({ ...current, description: event.target.value }))}
                          />
                        </Td>
                        <Td>
                          <span className="flex items-center gap-1 overflow-hidden">
                            {entry.isLocked && (
                              <Badge title="Verrechnet: Die Rückmeldung dieser Etappe ist nur noch lesbar.">
                                <Icon name="lock" size={12} className="mr-1" />
                                verrechnet
                              </Badge>
                            )}
                            {!entry.isLocked && !entry.isReportable && (
                              <Badge title="Nur Etappen mit Status 15 bis 34 lassen sich rückmelden.">
                                <Icon name="lock" size={12} className="mr-1" />
                                gesperrt
                              </Badge>
                            )}
                            {entry.isAutomatic && <Badge title="Von der Rechnung ohne Eingabe angelegt («automatisch rückgemeldet»).">automatisch</Badge>}
                            {entryDirty && <Badge tone="warning">ungespeichert</Badge>}
                          </span>
                        </Td>
                      </Tr>
                    )
                  })}
                </tbody>
              </Table>
              {tasks.length === 0 && <ListMessage dense>Der Auftrag hat keine Etappe, die sich rückmelden lässt.</ListMessage>}
            </div>
          </section>

          <TabBar>
            <TabButton tab="person" current={variant} onSelect={setVariant}>
              {`Mitarbeiter (${personCount})`}
            </TabButton>
            <TabButton tab="vehicle" current={variant} onSelect={setVariant}>
              {`Fahrzeug (${draft.rows.length - personCount})`}
            </TabButton>
          </TabBar>

          <Bar>
            <Button size="sm" icon="plus" disabled={lock !== null || saving} title={lock ?? (variant === 'person' ? 'Mitarbeiter hinzufügen, der nicht disponiert war' : 'Fahrzeug hinzufügen, das nicht disponiert war')} onClick={onNew}>
              Neu
            </Button>
            <Button size="sm" icon="trash" disabled={deleteLock !== null || saving} title={deleteLock ?? 'Markierte Zeile löschen'} onClick={onDeleteRow}>
              Löschen
            </Button>
            {task !== null && lock !== null && !readOnly && (
              <span className="flex min-w-0 items-center gap-1.5 text-xs text-ink-muted">
                <Icon name="lock" size={14} className="shrink-0" />
                <span className="truncate">{lock}</span>
              </span>
            )}
            {withoutFunction > 0 && (
              <FieldHint tone="warning" className="mt-0 ml-auto min-w-0 truncate">
                {withoutFunction === 1 ? '1 Zeile' : `${withoutFunction} Zeilen`} ohne Funktion: ohne Funktion nicht verrechenbar.
              </FieldHint>
            )}
          </Bar>

          <ScrollArea>
            <ResourceTable
              idPrefix={tableId}
              variant={variant}
              rows={shownRows}
              selectedKey={selectedRowKey}
              lock={lock}
              busy={saving}
              invalidKeys={invalidKeys}
              changedKeys={changedKeys}
              choices={variant === 'person' ? resources.persons : resources.vehicles}
              functions={variant === 'person' ? resources.personFunctions : resources.vehicleFunctions}
              resourceLabel={resources.label}
              onSelect={setSelectedRowKey}
              onChange={onRowChange}
              onCommit={onRowCommit}
            />
            {task !== null && shownRows.length === 0 && (
              <ListMessage dense>
                {variant === 'person' ? 'Kein Mitarbeiter disponiert oder rückgemeldet.' : 'Kein Fahrzeug disponiert oder rückgemeldet.'}
                {lock === null && ' «Neu» fügt eine Zeile an.'}
              </ListMessage>
            )}
          </ScrollArea>

          <Bar position="bottom">
            <span className="text-xs text-ink-muted tabular-nums">
              {task === null ? '' : `${taskLabel(feedback.orderNumber, task.taskNumber)}: `}
              {shownRows.length === 1 ? '1 Zeile' : `${shownRows.length} Zeilen`}
            </span>
            {removed > 0 && (
              <FieldHint tone="warning" className="mt-0">
                {removed === 1 ? '1 gespeicherte Zeile entfällt' : `${removed} gespeicherte Zeilen entfallen`} beim Speichern.
              </FieldHint>
            )}
            <span className="ml-auto flex items-baseline gap-5 tabular-nums">
              <span>
                <span className="mr-1.5 text-xs text-ink-muted">Stunden</span>
                <span className="font-semibold">{formatQuantity(hoursTotal)}</span>
              </span>
              {variant === 'person' ? (
                <span>
                  <span className="mr-1.5 text-xs text-ink-muted">Pause</span>
                  <span className="font-semibold">{formatQuantity(breakTotal)}</span>
                </span>
              ) : (
                <span>
                  <span className="mr-1.5 text-xs text-ink-muted">Km</span>
                  <span className="font-semibold">{formatQuantity(kilometresTotal)}</span>
                </span>
              )}
            </span>
          </Bar>
        </>
      )}

      {searchOpen && <FeedbackSearchDialog preset={searchPreset} selectedTaskId={loadedTaskId} onClose={() => setSearchOpen(false)} onPick={onPick} />}
    </>
  )
}
