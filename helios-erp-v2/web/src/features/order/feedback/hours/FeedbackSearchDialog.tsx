import { orderStatusLabel } from '../../../../lib/orderStatus'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useId, useMemo, useState } from 'react'
import { Bar, Button, Checkbox, Dialog, DialogActions, Field, FieldError, ListMessage, Pager, ScrollArea, Table, TableHead, Td, TextInput, Th, Tr } from '../../../../components/ui'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { customerApi, customerOptionsByIdsQueryKey } from '../../../customer/customers/customerApi'
import { useOfferTypeValues } from '../../../quotation/offers/OfferHeaderForm'
import { toApiError } from '../../../quotation/offers/offerDrafts'
import { orderTypeGroups } from '../../orders/orderApi'
import { feedbackApi, type FeedbackTaskSearch, feedbackTaskSearchQueryKey, findDossierByNumber } from '../feedbackApi'
import { dateText, parseDossierNumber, parseOrderNumber } from '../feedbackFormat'

// Suchdialog des Reiters «Arbeitszeiten» (Original: Suchdialog der Maske «Auftragsrückmeldung»,
// PostOrder.resolved.xml:305-377; Entwurf Rückmeldung 2.5, RF-20 bis RF-23): Dossier, Auftr.-Nr., Datum
// von – bis, «Rückgemeldet», «nicht disponiert», «Suchen»; Trefferliste mit Einfachauswahl, «Ok» lädt den
// Auftrag der gewählten Etappe. Gesucht und geblättert wird auf dem Server; ohne «Suchen» wird nichts
// gelesen. Wie im Original gibt es keinen Filter auf den Bereich (RF-22).

interface Props {
  /** Vorbelegung, z. B. nach einem Sprung aus dem Auftrag. */
  preset: { dossier: string; order: string }
  /** Die Etappe, die gerade geladen ist. */
  selectedTaskId: string | null
  onClose(): void
  onPick(taskId: string): void
}

const pageSize = 50

type Criteria = Omit<FeedbackTaskSearch, 'page' | 'pageSize'>

interface Draft {
  dossier: string
  order: string
  dateFrom: string
  dateTo: string
  reported: boolean
  notScheduled: boolean
}

export function FeedbackSearchDialog({ preset, selectedTaskId, onClose, onPick }: Props) {
  const uid = useId()
  const statuses = useOfferTypeValues(orderTypeGroups.status).values

  const [draft, setDraft] = useState<Draft>({ dossier: preset.dossier, order: preset.order, dateFrom: '', dateTo: '', reported: false, notScheduled: false })
  // Mit einer Auftragsnummer aus der Vorbelegung wird sofort gesucht.
  const [applied, setApplied] = useState<Criteria | null>(() => {
    const order = parseOrderNumber(preset.order)
    return order.valid && order.value !== null && preset.dossier.trim() === ''
      ? { orderNumber: order.value, dossierId: null, dateFrom: null, dateTo: null, reported: false, notScheduled: false }
      : null
  })
  const [missingDossier, setMissingDossier] = useState(false)
  const [page, setPage] = useState(1)
  const [selectedId, setSelectedId] = useState<string | null>(selectedTaskId)
  const [message, setMessage] = useState<string | null>(null)
  const [resolving, setResolving] = useState(false)

  const search = useMemo<FeedbackTaskSearch | null>(() => (applied === null ? null : { ...applied, page, pageSize }), [applied, page])
  const list = useQuery({
    queryKey: feedbackTaskSearchQueryKey(search),
    queryFn: () => feedbackApi.searchTasks(search ?? { orderNumber: null, dossierId: null, dateFrom: null, dateTo: null, reported: false, notScheduled: false, page: 1, pageSize }),
    enabled: search !== null,
    placeholderData: keepPreviousData,
  })
  const items = useMemo(() => (search === null ? [] : (list.data?.items ?? [])), [search, list.data])
  const totalPages = search === null ? 1 : (list.data?.totalPages ?? 1)
  const totalCount = search === null ? 0 : (list.data?.totalCount ?? 0)

  // Namen der Kunden gebündelt nachlesen: der Server liefert nur die Id (Entwurf 6.2).
  const customerIds = useMemo(() => [...new Set(items.flatMap((item) => (item.customerId === null ? [] : [item.customerId])))].sort(), [items])
  const customersQuery = useQuery({
    queryKey: customerOptionsByIdsQueryKey(customerIds),
    queryFn: () => customerApi.optionsByIds(customerIds),
    enabled: customerIds.length > 0,
    staleTime: 60_000,
  })
  const customerNames = useMemo(() => new Map((customersQuery.data ?? []).map((customer) => [customer.id, customer.name])), [customersQuery.data])

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) => setDraft((current) => ({ ...current, [key]: value }))

  const onSearch = async () => {
    if (resolving) {
      return
    }
    const dossier = parseDossierNumber(draft.dossier)
    const order = parseOrderNumber(draft.order)
    const problem = !dossier.valid
      ? 'Die Dossiernummer ist nicht lesbar (Beispiel: 226.11.04.003).'
      : !order.valid
        ? 'Die Auftr.-Nr. ist nicht lesbar (Beispiel: 300-00001).'
        : draft.dateFrom !== '' && draft.dateTo !== '' && draft.dateFrom > draft.dateTo
          ? '«Datum von» liegt nach «bis».'
          : null
    setMessage(problem)
    if (problem !== null) {
      return
    }
    let dossierId: string | null = null
    let missing = false
    if (dossier.value !== null) {
      setResolving(true)
      try {
        const hit = await findDossierByNumber(dossier.value)
        dossierId = hit?.id ?? null
        missing = hit === null
      } catch (failure) {
        setMessage(toApiError(failure).message)
        return
      } finally {
        setResolving(false)
      }
    }
    setMissingDossier(missing)
    setPage(1)
    setSelectedId(null)
    // Ein unbekanntes Dossier ergibt eine leere Liste; gesucht wird dann nicht.
    const next: Criteria | null = missing
      ? null
      : {
          orderNumber: order.value,
          dossierId,
          dateFrom: draft.dateFrom === '' ? null : draft.dateFrom,
          dateTo: draft.dateTo === '' ? null : draft.dateTo,
          reported: draft.reported,
          notScheduled: draft.notScheduled,
        }
    // Dieselben Kriterien noch einmal: neu lesen (sonst liest die Abfrage von selbst).
    const repeated = next !== null && applied !== null && page === 1 && JSON.stringify(next) === JSON.stringify(applied)
    setApplied(next)
    if (repeated) {
      void list.refetch()
    }
  }

  const busy = resolving || list.isFetching

  return (
    <Dialog title="Auftragsrückmeldung suchen" size="xl" onClose={onClose}>
      <form
        noValidate
        className="flex flex-wrap items-end gap-x-4 gap-y-2"
        onSubmit={(event) => {
          event.preventDefault()
          void onSearch()
        }}
      >
        <Field label="Dossier" htmlFor={`${uid}-dossier`} layout="stacked">
          <TextInput
            id={`${uid}-dossier`}
            autoFocus
            className="w-36 tabular-nums"
            inputMode="numeric"
            autoComplete="off"
            value={draft.dossier}
            onChange={(event) => set('dossier', event.target.value)}
          />
        </Field>
        <Field label="Auftr.-Nr." htmlFor={`${uid}-order`} layout="stacked">
          <TextInput id={`${uid}-order`} className="w-32 tabular-nums" autoComplete="off" value={draft.order} onChange={(event) => set('order', event.target.value)} />
        </Field>
        <Field label="Datum von" htmlFor={`${uid}-from`} layout="stacked">
          <TextInput id={`${uid}-from`} type="date" className="w-40" value={draft.dateFrom} onChange={(event) => set('dateFrom', event.target.value)} />
        </Field>
        <Field label="bis" htmlFor={`${uid}-to`} layout="stacked">
          <TextInput id={`${uid}-to`} type="date" className="w-40" value={draft.dateTo} onChange={(event) => set('dateTo', event.target.value)} />
        </Field>
        <Checkbox fieldHeight checked={draft.reported} title="Etappen mit Status 30 bis 40 statt der disponierten (25 bis 29)" onChange={(checked) => set('reported', checked)}>
          Rückgemeldet
        </Checkbox>
        <Checkbox fieldHeight checked={draft.notScheduled} title="Auch nie disponierte Etappen (Status 15 bis 29)" onChange={(checked) => set('notScheduled', checked)}>
          nicht disponiert
        </Checkbox>
        <Button type="submit" icon="search" disabled={resolving}>
          {busy ? 'Sucht …' : 'Suchen'}
        </Button>
      </form>
      {message !== null && (
        <FieldError role="alert" className="mt-0">
          {message}
        </FieldError>
      )}

      <div className="-mx-6 flex h-[45vh] min-h-56 flex-col border-y border-line">
        <ScrollArea>
          <Table dense singleLine>
            <TableHead>
              <tr>
                <Th className="w-28">Auftrags-Nr.</Th>
                <Th className="w-20">Rapport</Th>
                <Th className="w-40">Referenz Auftrags-Nr.</Th>
                <Th className="w-32">Status</Th>
                <Th>Kunde</Th>
                <Th className="w-24">Datum von</Th>
                <Th className="w-24">Datum bis</Th>
                <Th className="w-20">Zeit von</Th>
                <Th className="w-20">Zeit bis</Th>
              </tr>
            </TableHead>
            <tbody>
              {items.map((item) => {
                const isSelected = item.taskId === selectedId
                return (
                  <Tr
                    key={item.taskId}
                    selected={isSelected}
                    focusable
                    aria-current={isSelected ? 'true' : undefined}
                    onClick={() => setSelectedId(item.taskId)}
                    onDoubleClick={() => onPick(item.taskId)}
                    onKeyDown={(event) => {
                      // Enter auf der gewählten Zeile lädt sie; auf einer anderen wählt es sie zuerst.
                      if (event.key === 'Enter' && event.target === event.currentTarget && isSelected) {
                        event.preventDefault()
                        onPick(item.taskId)
                      }
                    }}
                  >
                    <Td className="tabular-nums">{formatOrderNumber(item.orderNumber)}</Td>
                    <Td className="tabular-nums">{item.taskNumber > 0 ? item.taskNumber : ''}</Td>
                    <Td className="tabular-nums">{formatOrderNumber(item.sourceOrderNumber)}</Td>
                    <Td>{orderStatusLabel(statuses, item.status)}</Td>
                    <Td>{item.customerId === null ? '' : (customerNames.get(item.customerId) ?? (customersQuery.isFetching ? '…' : ''))}</Td>
                    <Td className="tabular-nums">{dateText(item.dateFrom)}</Td>
                    <Td className="tabular-nums">{dateText(item.dateTo)}</Td>
                    <Td className="tabular-nums">{item.timeFrom ?? ''}</Td>
                    <Td className="tabular-nums">{item.timeTo ?? ''}</Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {search === null && !missingDossier && <ListMessage dense>Dossier, Auftr.-Nr. oder ein Datum eingeben und «Suchen» wählen. Gezeigt werden die disponierten, noch nicht rückgemeldeten Etappen; «Rückgemeldet» zeigt die bereits rückgemeldeten.</ListMessage>}
          {missingDossier && <ListMessage dense>Es gibt kein Dossier mit dieser Nummer.</ListMessage>}
          {search !== null && list.isLoading && (
            <ListMessage loading dense>
              Lädt …
            </ListMessage>
          )}
          {search !== null && list.error && <ListMessage dense>{(list.error as Error).message}</ListMessage>}
          {search !== null && !list.isLoading && !list.error && items.length === 0 && <ListMessage dense>Keine Etappe gefunden.</ListMessage>}
        </ScrollArea>
        <Bar position="bottom">
          <span className="text-xs text-ink-muted tabular-nums">{totalCount === 1 ? '1 Etappe' : `${totalCount.toLocaleString('de-CH')} Etappen`}</span>
          <Pager
            className="ml-auto"
            page={page}
            totalPages={totalPages}
            busy={list.isFetching}
            onPrevious={() => setPage((current) => Math.max(1, current - 1))}
            onNext={() => setPage((current) => Math.min(totalPages, current + 1))}
          />
        </Bar>
      </div>

      <DialogActions>
        <Button onClick={onClose}>Abbrechen</Button>
        <Button variant="primary" disabled={selectedId === null} onClick={() => selectedId !== null && onPick(selectedId)}>
          Ok
        </Button>
      </DialogActions>
    </Dialog>
  )
}
