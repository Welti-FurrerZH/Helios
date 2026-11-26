import { orderStatusLabel } from '../../../../lib/orderStatus'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useEffectEvent, useId, useMemo, useRef, useState } from 'react'
import { Banner, BannerAction, Bar, Button, Label, ListMessage, PaneTitle, ScrollArea, SectionTitle, Table, TableHead, TextInput, Th } from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { useAuth } from '../../../auth/authContext'
import { formatDossierNumber } from '../../../project/dossiers/dossierApi'
import { useOfferTypeValues } from '../../../quotation/offers/OfferHeaderForm'
import { confirmDiscard, toApiError } from '../../../quotation/offers/offerDrafts'
import { orderApi, orderTypeGroups } from '../../orders/orderApi'
import {
  feedbackApi,
  type FeedbackJump,
  feedbackLimits,
  feedbackPermissions,
  feedbackStatus,
  type FeedbackTabProps,
  findDossierByNumber,
  orderFeedbackQueryKey,
  type PositionReportCriteria,
  type PositionReportInput,
  type PositionReportRow as PositionRow,
  type PositionReportSheet,
  positionReportsQueryKey,
} from '../feedbackApi'
import { formatMoney, parseDossierNumber, parseOrderNumber, parseTaskNumber, splitTaskLabel, taskLabel } from '../feedbackFormat'
import { useTabActions } from '../useTabActions'
import { AddPositionDialog, type AddedPosition } from './AddPositionDialog'
import { AmortizationPrintDialog, type AmortizationPrintPreset } from './AmortizationPrintDialog'
import { defaultTaskId, sumAmounts } from './positionReportMath'
import { positionCellId, PositionReportRow } from './PositionReportRow'
import { type CellColumn, keyOf, kindOf, type RowEdit, type RowKind, rowLabel, type ViewRow, viewOf } from './positionRows'

// Reiter «Auftragsdetail» (Original: Maske «Auftragsdetail rückmelden», PostOrderDetail.resolved.xml;
// Entwurf Rückmeldung 2.5, 4.1, 5.1 bis 5.5): Kopfzeile Dossier / Auftrags-Nr. / «-M» mit «Anzeigen»,
// Gruppe «Bestellung» mit der Leiste «Auftragsdetail» («Hinzufügen», «Löschen») und der Tabelle der
// Positionen Verkauf und Miete. Angehakte Zeilen werden mit «Speichern» gespeichert; «Gesamt»
// rechnet beim Ändern von Menge oder Preis mit (RF-10). Gelesen wird je «Anzeigen» einmal vom Server
// (höchstens 2'000 Zeilen, RF-14); nichts wird beim Anzeigen gespeichert.

/** Was gerade gezeigt wird: die Auswahl des letzten «Anzeigen». */
interface Shown extends PositionReportCriteria {
  /** Eingegebene Dossiernummer, zur Anzeige. */
  dossierNumber: number | null
  /** Die Dossiernummer gibt es nicht: die Liste bleibt leer (RF-01). */
  dossierMissing: boolean
}

const emptySheet: PositionReportSheet = { orderId: null, orderNumber: null, tasks: [], rows: [], isTruncated: false, priceSourceAvailable: true }
const noRows: PositionRow[] = []
const noCriteria: PositionReportCriteria = { dossierId: null, orderNumber: null, taskNumber: null }

const criteriaOf = (shown: Shown): PositionReportCriteria => ({ dossierId: shown.dossierId, orderNumber: shown.orderNumber, taskNumber: shown.taskNumber })

export function PositionReportTab(props: FeedbackTabProps) {
  const { readOnly, jump } = props
  const uid = useId()
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  const canDelete = hasPermission(feedbackPermissions.delete)
  const statuses = useOfferTypeValues(orderTypeGroups.status).values

  const dossierInput = useRef<HTMLInputElement>(null)
  const addedCounter = useRef(0)
  const pendingFocus = useRef<string | null>(null)

  const [form, setForm] = useState({ dossier: '', order: '', task: '' })
  const [shown, setShown] = useState<Shown | null>(null)
  const [resolving, setResolving] = useState(false)
  const [edits, setEdits] = useState<Record<string, RowEdit>>({})
  const [added, setAdded] = useState<{ key: string; row: PositionRow }[]>([])
  const [selectedKey, setSelectedKey] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const [addOpen, setAddOpen] = useState(false)
  const [printPreset, setPrintPreset] = useState<AmortizationPrintPreset | null>(null)

  const criteria = useMemo(() => (shown === null || shown.dossierMissing ? null : criteriaOf(shown)), [shown])
  const query = useQuery({
    queryKey: positionReportsQueryKey(criteria),
    queryFn: () => feedbackApi.listPositions(criteria ?? noCriteria),
    enabled: criteria !== null,
    // Der Stand ändert sich nicht unter den Eingaben weg; neu gelesen wird mit «Anzeigen» und «Aktualisieren».
    refetchOnWindowFocus: false,
  })
  const sheet = criteria === null ? emptySheet : (query.data ?? emptySheet)
  const serverRows = criteria === null ? noRows : (query.data?.rows ?? noRows)

  /** Alle Zeilen der Tabelle: die des Servers in seiner Reihenfolge (RF-06), dahinter die hinzugefügten. */
  const entries = useMemo<{ key: string; kind: RowKind; row: PositionRow }[]>(
    () => [...serverRows.map((row, index) => ({ key: keyOf(row, index), kind: kindOf(row), row })), ...added.map((entry) => ({ key: entry.key, kind: 'added' as const, row: entry.row }))],
    [serverRows, added],
  )
  const views = useMemo<ViewRow[]>(() => entries.map((entry) => viewOf(entry.key, entry.kind, entry.row, edits[entry.key])), [entries, edits])

  const dirty = views.some((view) => view.changed)
  const selected = views.find((view) => view.key === selectedKey) ?? null

  // ---- Anzeigen --------------------------------------------------------------------------------

  const clearInput = () => {
    setEdits({})
    setAdded([])
    setSelectedKey(null)
    setMessage(null)
    setNotice(null)
    setError(null)
  }

  /** Zeigt die Auswahl; bei unveränderter Auswahl wird neu gelesen. */
  const apply = (next: Shown) => {
    clearInput()
    const same = shown !== null && JSON.stringify(shown) === JSON.stringify(next)
    setShown(next)
    if (same && !next.dossierMissing) {
      void query.refetch()
    }
  }

  const onShow = async () => {
    if (resolving || (dirty && !confirmDiscard())) {
      return
    }
    // «300-00001-M2» im Feld «Auftrags-Nr.» wird in Auftrag und Etappe zerlegt.
    const split = splitTaskLabel(form.order)
    const orderText = split?.order ?? form.order
    const taskText = split?.task ?? form.task
    if (split !== null) {
      setForm((current) => ({ ...current, order: split.order, task: split.task }))
    }
    const dossier = parseDossierNumber(form.dossier)
    const order = parseOrderNumber(orderText)
    const task = parseTaskNumber(taskText)
    // RF-01: mindestens Dossier oder Auftrag; die Etappe wirkt nur mit der Auftragsnummer.
    const problem = !dossier.valid
      ? 'Die Dossiernummer ist nicht lesbar (Beispiel: 226.11.04.003).'
      : !order.valid
        ? 'Die Auftrags-Nr. ist nicht lesbar (Beispiel: 300-00001).'
        : !task.valid
          ? 'Die Etappe («-M») ist eine Zahl ab 1.'
          : dossier.value === null && order.value === null
            ? 'Bitte ein Dossier oder eine Auftrags-Nr. eingeben.'
            : task.value !== null && order.value === null
              ? 'Die Etappe («-M») wirkt nur zusammen mit der Auftrags-Nr.'
              : null
    if (problem !== null) {
      setError(null)
      setMessage(problem)
      return
    }
    let dossierId: string | null = null
    let dossierMissing = false
    if (dossier.value !== null) {
      setResolving(true)
      try {
        const hit = await findDossierByNumber(dossier.value)
        dossierId = hit?.id ?? null
        dossierMissing = hit === null
      } catch (failure) {
        setMessage(null)
        setError(toApiError(failure))
        return
      } finally {
        setResolving(false)
      }
    }
    apply({ dossierId, dossierNumber: dossier.value, orderNumber: order.value, taskNumber: task.value, dossierMissing })
  }

  /** Aktuellen Stand laden: Eingaben verwerfen und neu lesen. */
  const reload = () => {
    clearInput()
    if (criteria !== null) {
      void query.refetch()
    }
  }

  const onRefresh = () => {
    if (dirty && !confirmDiscard()) {
      return
    }
    reload()
  }

  // Sprung aus einer anderen Maske: Auftrag (und Etappe) anzeigen. Der Rahmen hat bei ungespeicherten
  // Eingaben schon nachgefragt.
  const handledJump = useRef<number | null>(null)
  const onJump = useEffectEvent(async (next: FeedbackJump) => {
    let orderNumber = next.orderNumber
    let taskNumber = next.taskNumber
    try {
      if (orderNumber === null && next.taskId !== null) {
        const taskId = next.taskId
        const feedback = await queryClient.fetchQuery({ queryKey: orderFeedbackQueryKey(taskId), queryFn: () => feedbackApi.orderFeedback(taskId) })
        orderNumber = feedback.orderNumber
        taskNumber = feedback.tasks.find((task) => task.taskId === taskId)?.taskNumber ?? null
      } else if (orderNumber === null && next.orderId !== null) {
        orderNumber = (await orderApi.get(next.orderId)).number
      }
    } catch (failure) {
      setMessage(null)
      setError(toApiError(failure))
      return
    }
    if (orderNumber === null || orderNumber <= 0) {
      return
    }
    const validTask = taskNumber !== null && taskNumber > 0 ? taskNumber : null
    setForm({ dossier: '', order: formatOrderNumber(orderNumber), task: validTask === null ? '' : String(validTask) })
    apply({ dossierId: null, dossierNumber: null, orderNumber, taskNumber: validTask, dossierMissing: false })
  })
  useEffect(() => {
    if (jump === null || jump === undefined || jump.nonce === handledJump.current) {
      return
    }
    handledJump.current = jump.nonce
    void onJump(jump)
  }, [jump])

  // ---- Zeilen ändern ---------------------------------------------------------------------------
  // Die Aufrufe bleiben über alle Darstellungen dieselben, damit unveränderte Zeilen nicht neu
  // dargestellt werden (`PositionReportRow`).

  const onEdit = useCallback(
    (key: string, kind: RowKind, change: RowEdit) =>
      setEdits((current) => {
        // Wer Menge oder Preis eines Vorschlags ändert, will ihn speichern: das Häkchen kommt von selbst.
        const autoCheck = kind === 'proposal' && change.checked === undefined ? { checked: true } : {}
        return { ...current, [key]: { ...current[key], ...change, ...autoCheck } }
      }),
    [],
  )

  const onTidy = useCallback(
    (key: string, column: CellColumn, text: string) =>
      setEdits((current) => {
        const edit = current[key]
        const field = column === 'q' ? 'quantity' : 'price'
        // Nur eine vorhandene Eingabe wird in die einheitliche Schreibweise gebracht.
        return edit === undefined || edit[field] === undefined || edit[field] === text ? current : { ...current, [key]: { ...edit, [field]: text } }
      }),
    [],
  )

  const onDiscardRow = useCallback(
    (key: string) =>
      setEdits((current) => {
        if (current[key] === undefined) {
          return current
        }
        const next = { ...current }
        delete next[key]
        return next
      }),
    [],
  )

  // Nach «Hinzufügen» steht der Zeiger in «Menge Amort.» der neuen Zeile.
  useEffect(() => {
    const key = pendingFocus.current
    if (key === null) {
      return
    }
    const index = entries.findIndex((entry) => entry.key === key)
    if (index >= 0) {
      pendingFocus.current = null
      const target = document.getElementById(positionCellId(uid, 'q', index))
      if (target instanceof HTMLInputElement) {
        target.focus()
        target.select()
      }
    }
  })

  // ---- Hinzufügen, Löschen ----------------------------------------------------------------------

  const addLock = readOnly
    ? 'Nur Lesen'
    : sheet.orderId === null || sheet.orderNumber === null
      ? 'Zum Hinzufügen zuerst einen Auftrag anzeigen (Auftrags-Nr.).'
      : sheet.tasks.length === 0
        ? 'Der Auftrag hat keine Etappe.'
        : null

  const onAdded = (position: AddedPosition) => {
    const task = sheet.tasks.find((entry) => entry.taskId === position.taskId)
    if (sheet.orderId === null || sheet.orderNumber === null || task === undefined) {
      return
    }
    addedCounter.current += 1
    const key = `n:${addedCounter.current}`
    const row: PositionRow = {
      id: null,
      version: 0,
      orderId: sheet.orderId,
      orderNumber: sheet.orderNumber,
      taskId: task.taskId,
      taskNumber: task.taskNumber,
      taskDateFrom: task.dateFrom,
      positionId: null,
      itemId: position.item.id,
      itemNumber: position.item.number,
      itemName: position.item.name,
      groupTypeNumber: position.item.groupTypeNumber,
      quantity: 0,
      deliveredQuantity: 0,
      // RF-08: Menge Amort. 0, Status 30.
      amortizedQuantity: 0,
      unitPrice: position.unitPrice,
      amount: 0,
      status: feedbackStatus.reported,
    }
    setAdded((current) => [...current, { key, row }])
    setSelectedKey(key)
    pendingFocus.current = key
    setAddOpen(false)
    setMessage(null)
  }

  const remove = useMutation({
    mutationFn: (view: ViewRow) => feedbackApi.deletePosition(view.row.id ?? '', view.row.version),
    onSuccess: (_result, view) => {
      onDiscardRow(view.key)
      setSelectedKey(null)
      setError(null)
      setMessage(null)
      setNotice(`${rowLabel(view.row)}: Die Amortisationszeile ist gelöscht; die Position erscheint wieder als Vorschlag.`)
      void queryClient.invalidateQueries({ queryKey: positionReportsQueryKey(criteria) })
    },
    onError: (failure) => {
      setMessage(null)
      setError(toApiError(failure))
    },
  })

  const deleteLock =
    selected === null
      ? 'Zuerst eine Zeile markieren.'
      : readOnly
        ? 'Nur Lesen'
        : selected.kind === 'proposal'
          ? 'Ein Vorschlag ist nicht gespeichert; es gibt nichts zu löschen.'
          : selected.kind === 'saved' && !canDelete
            ? 'Zum Löschen fehlt das Recht.'
            : null

  const onDelete = () => {
    if (selected === null || deleteLock !== null || remove.isPending) {
      return
    }
    if (selected.kind === 'added') {
      setAdded((current) => current.filter((entry) => entry.key !== selected.key))
      onDiscardRow(selected.key)
      setSelectedKey(null)
      return
    }
    if (window.confirm(`Soll die Amortisationszeile «${rowLabel(selected.row)}» gelöscht werden?`)) {
      remove.mutate(selected)
    }
  }

  // ---- Speichern -------------------------------------------------------------------------------

  const saving = useMutation({ mutationFn: (rows: PositionReportInput[]) => feedbackApi.savePositions(rows) })

  const save = async (): Promise<boolean> => {
    if (readOnly || saving.isPending) {
      return false
    }
    // RF-07: gespeichert werden die angehakten Zeilen, die neu sind oder geändert wurden.
    const targets = views.filter((view) => view.changed && view.checked)
    if (targets.length === 0) {
      return !dirty
    }
    const broken = targets.filter((view) => view.quantity === null || view.unitPrice === null)
    if (broken.length > 0) {
      setError(null)
      setMessage(
        `Menge Amort. und Preis sind Zahlen von 0 bis 99'999'999.99 mit höchstens zwei Nachkommastellen. Bitte berichtigen: ${broken
          .slice(0, 5)
          .map((view) => rowLabel(view.row))
          .join(', ')}${broken.length > 5 ? ` und ${broken.length - 5} weitere` : ''}.`,
      )
      return false
    }
    if (targets.length > feedbackLimits.positionRowsPerSave) {
      setError(null)
      setMessage(`Es lassen sich höchstens ${feedbackLimits.positionRowsPerSave} Zeilen auf einmal speichern (angehakt: ${targets.length}). Bitte in Teilen speichern.`)
      return false
    }
    const rows = targets.map(
      (view): PositionReportInput => ({
        id: view.row.id,
        expectedVersion: view.row.id === null ? null : view.row.version,
        taskId: view.row.taskId,
        positionId: view.row.positionId,
        itemId: view.row.itemId,
        amortizedQuantity: view.quantity ?? 0,
        unitPrice: view.unitPrice ?? 0,
      }),
    )
    try {
      await saving.mutateAsync(rows)
    } catch (failure) {
      setMessage(null)
      setError(toApiError(failure))
      return false
    }
    clearInput()
    setNotice(rows.length === 1 ? '1 Zeile gespeichert.' : `${rows.length} Zeilen gespeichert.`)
    await query.refetch()
    return true
  }

  // ---- Drucken, Suchen -------------------------------------------------------------------------

  const onPrint = () =>
    setPrintPreset(
      shown !== null
        ? {
            dossier: shown.dossierNumber === null ? '' : formatDossierNumber(shown.dossierNumber),
            order: shown.orderNumber === null ? '' : formatOrderNumber(shown.orderNumber),
            task: shown.taskNumber === null ? '' : String(shown.taskNumber),
          }
        : { dossier: form.dossier.trim(), order: form.order.trim(), task: form.task.trim() },
    )

  const busy = resolving || query.isFetching || saving.isPending || remove.isPending

  useTabActions(
    props,
    {
      save,
      print: onPrint,
      refresh: onRefresh,
      // F3 setzt den Zeiger in das Feld «Dossier» (Entwurf 2.5).
      search: () => {
        dossierInput.current?.focus()
        dossierInput.current?.select()
      },
      discard: clearInput,
    },
    { dirty, busy },
  )

  // ---- Ausgabe ----------------------------------------------------------------------------------

  const inputsDisabled = readOnly || saving.isPending
  const checkedViews = views.filter((view) => view.checked)
  const total = sumAmounts(checkedViews.map((view) => view.amount ?? 0))
  const loadError = criteria !== null && query.error ? (query.error as Error) : null
  const shownError = message ?? (error ?? loadError)?.message ?? null
  const shownLabel =
    shown === null
      ? ''
      : [
          shown.dossierNumber === null ? '' : `Dossier ${formatDossierNumber(shown.dossierNumber)}`,
          shown.orderNumber === null ? '' : `Auftrag ${taskLabel(shown.orderNumber, shown.taskNumber)}`,
        ]
          .filter((part) => part !== '')
          .join(' · ')

  return (
    <>
      <Bar
        as="form"
        onSubmit={(event) => {
          event.preventDefault()
          void onShow()
        }}
      >
        <div className="flex flex-wrap items-center gap-x-5 gap-y-2">
          <span className="flex items-center gap-2">
            <Label htmlFor={`${uid}-dossier`}>Dossier</Label>
            <TextInput
              id={`${uid}-dossier`}
              ref={dossierInput}
              className="w-32 tabular-nums"
              inputMode="numeric"
              autoComplete="off"
              value={form.dossier}
              onChange={(event) => setForm((current) => ({ ...current, dossier: event.target.value }))}
            />
          </span>
          <span className="flex items-center gap-2">
            <Label htmlFor={`${uid}-order`}>Auftrags-Nr.</Label>
            <TextInput
              id={`${uid}-order`}
              className="w-32 tabular-nums"
              autoComplete="off"
              value={form.order}
              onChange={(event) => setForm((current) => ({ ...current, order: event.target.value }))}
            />
            <Label htmlFor={`${uid}-task`}>-M</Label>
            <TextInput
              id={`${uid}-task`}
              className="w-14 tabular-nums"
              inputMode="numeric"
              autoComplete="off"
              title="Etappe (Arbeitsschrittnr.); wirkt nur zusammen mit der Auftrags-Nr."
              value={form.task}
              onChange={(event) => setForm((current) => ({ ...current, task: event.target.value }))}
            />
          </span>
          <Button type="submit" icon="search" disabled={resolving}>
            {resolving ? 'Sucht …' : 'Anzeigen'}
          </Button>
        </div>
      </Bar>

      {shownError !== null && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{shownError}</p>
          {message === null && error !== null && error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {message === null && error?.isConflict && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
        </Banner>
      )}

      {sheet.isTruncated && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Es gibt mehr Zeilen, als gezeigt werden können. Bitte Auftrag oder Etappe angeben.</p>
        </Banner>
      )}

      {criteria !== null && query.data !== undefined && !sheet.priceSourceAvailable && (
        <Banner tone="neutral" role="status">
          <p>Die interne Preisliste ist nicht angeschlossen: Vorgeschlagene Preise sind 0; bitte den Preis eingeben.</p>
        </Banner>
      )}

      {notice !== null && (
        <Banner tone="success" role="status" action={<BannerAction onClick={() => setNotice(null)}>Schliessen</BannerAction>}>
          <p>{notice}</p>
        </Banner>
      )}

      <Bar role="group" aria-label="Bestellung">
        <PaneTitle level={3} className="mb-0 mr-2">
          Bestellung
        </PaneTitle>
        <SectionTitle level={4} rule={false} className="mb-0 mr-1">
          Auftragsdetail
        </SectionTitle>
        <Button size="sm" icon="plus" disabled={addLock !== null || saving.isPending} title={addLock ?? 'Artikel hinzufügen, der nicht bestellt war'} onClick={() => setAddOpen(true)}>
          Hinzufügen
        </Button>
        <Button
          size="sm"
          icon="trash"
          disabled={deleteLock !== null || remove.isPending || saving.isPending}
          title={deleteLock ?? (selected === null ? undefined : `Zeile «${rowLabel(selected.row)}» löschen`)}
          onClick={onDelete}
        >
          {remove.isPending ? 'Löscht …' : 'Löschen'}
        </Button>
        {shownLabel !== '' && <span className="ml-auto min-w-0 truncate text-xs text-ink-muted tabular-nums">{shownLabel}</span>}
      </Bar>

      <ScrollArea>
        <Table dense singleLine className="min-w-[72rem]">
          <TableHead>
            <tr>
              <Th className="w-12">
                <span className="sr-only">Speichern</span>
              </Th>
              <Th className="w-24">Auftrag</Th>
              <Th className="w-32">Arbeitsschrittnr.</Th>
              <Th className="w-24">Bestelldatum</Th>
              <Th>Artikel</Th>
              <Th numeric className="w-20">
                Menge
              </Th>
              <Th numeric className="w-24">
                Liefermenge
              </Th>
              <Th numeric className="w-24">
                Menge Amort.
              </Th>
              <Th numeric className="w-24">
                Preis
              </Th>
              <Th numeric className="w-24">
                Gesamt
              </Th>
              <Th className="w-36">Status</Th>
            </tr>
          </TableHead>
          <tbody>
            {entries.map((entry, index) => (
              <PositionReportRow
                key={entry.key}
                rowKey={entry.key}
                kind={entry.kind}
                row={entry.row}
                edit={edits[entry.key]}
                index={index}
                cellPrefix={uid}
                selected={entry.key === selectedKey}
                readOnly={readOnly}
                disabled={inputsDisabled}
                statusLabel={orderStatusLabel(statuses, entry.row.status)}
                onSelect={setSelectedKey}
                onEdit={onEdit}
                onTidy={onTidy}
                onDiscard={onDiscardRow}
              />
            ))}
          </tbody>
        </Table>
        {shown === null && <ListMessage dense>Dossier und/oder Auftrags-Nr. eingeben und «Anzeigen» wählen.</ListMessage>}
        {shown !== null && shown.dossierMissing && (
          <ListMessage dense>Es gibt kein Dossier mit der Nummer {shown.dossierNumber === null ? '' : formatDossierNumber(shown.dossierNumber)}.</ListMessage>
        )}
        {criteria !== null && query.isLoading && (
          <ListMessage loading dense>
            Lädt …
          </ListMessage>
        )}
        {criteria !== null && !query.isLoading && loadError === null && views.length === 0 && <ListMessage dense>Keine Position der Arten Verkauf oder Miete gefunden.</ListMessage>}
      </ScrollArea>

      <Bar position="bottom">
        <span className="text-xs text-ink-muted tabular-nums">
          {views.length === 1 ? '1 Zeile' : `${views.length.toLocaleString('de-CH')} Zeilen`}, davon {checkedViews.length.toLocaleString('de-CH')} angehakt
        </span>
        <span className="ml-auto text-xs text-ink-muted">Gesamt der angehakten Zeilen</span>
        <span className="font-semibold tabular-nums">{formatMoney(total)}</span>
      </Bar>

      {addOpen && sheet.orderNumber !== null && (
        <AddPositionDialog
          orderNumber={sheet.orderNumber}
          tasks={sheet.tasks}
          defaultTaskId={defaultTaskId(sheet.tasks, selected?.row.taskId ?? null, shown?.taskNumber ?? null)}
          priceSourceAvailable={sheet.priceSourceAvailable}
          onCancel={() => setAddOpen(false)}
          onAdd={onAdded}
        />
      )}

      {printPreset !== null && <AmortizationPrintDialog preset={printPreset} onClose={() => setPrintPreset(null)} />}
    </>
  )
}
