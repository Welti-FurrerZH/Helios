import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { type FormEvent, useState } from 'react'
import {
  Banner,
  Button,
  Dialog,
  DialogActions,
  FieldHint,
  FormGrid,
  Label,
  ListMessage,
  Pager,
  SearchInput,
  Table,
  TableHead,
  Td,
  TextInput,
  Th,
  Tr,
} from '../../../components/ui'
import { formatDate } from '../../../lib/format'
import { formatOrderNumber } from '../../../lib/orderNumber'
import { formatDossierNumber } from '../../project/dossiers/dossierApi'
import { WmsCloseTaskButton } from '../wms/structure/WmsCloseTaskButton'
import {
  type BookingLineProposal,
  bookingsApi,
  type IssueTask,
  issueTasksQueryKey,
  parseOrderNumber,
  type ReturnProposal,
} from './bookingsApi'

// Dialoge des Reiters «Artikel-Lagerung» (Entwurf «Lager» 2.1): «aus Auftrag übernehmen» beim
// Auslagern (R-L27) und «Artikel einlagern» beim Einlagern (R-L31).

const messageOf = (failure: unknown) => (failure instanceof Error ? failure.message : 'Der Aufruf ist gescheitert.')

// ---------------------------------------------------------------------------------------------
// «aus Auftrag übernehmen»
// ---------------------------------------------------------------------------------------------

interface IssueTaskDialogProps {
  onClose: () => void
  /** Die Zeilen der gewählten Etappe. */
  onTake: (lines: BookingLineProposal[]) => void
}

/** Etappen mit auszulagernden Positionen im eigenen Bereich; eine wählen, «Übernehmen». */
export function IssueTaskDialog({ onClose, onTake }: IssueTaskDialogProps) {
  const [text, setText] = useState('')
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [chosen, setChosen] = useState<IssueTask | null>(null)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const tasks = useQuery({
    queryKey: issueTasksQueryKey(search, page),
    queryFn: () => bookingsApi.issueTasks(search, page),
    placeholderData: keepPreviousData,
  })

  const find = (event: FormEvent) => {
    event.preventDefault()
    setSearch(text.trim())
    setPage(1)
    setChosen(null)
  }

  const take = async (task: IssueTask | null) => {
    if (task === null || busy) {
      return
    }
    setBusy(true)
    setFailure(null)
    try {
      const lines = await bookingsApi.issueLines(task.taskId)
      if (lines.length === 0) {
        setFailure('Die Etappe hat keine auszulagernden Positionen mehr.')
        return
      }
      onTake(lines)
    } catch (error) {
      setFailure(messageOf(error))
    } finally {
      setBusy(false)
    }
  }

  const rows = tasks.data?.items ?? []
  return (
    <Dialog title="aus Auftrag übernehmen" size="lg" onClose={onClose} dismissible={!busy}>
      <form onSubmit={find} className="flex gap-2" noValidate>
        <SearchInput
          aria-label="Auftrag"
          placeholder="Auftragsnummer, z. B. 150-00123 oder 150-00123-M2"
          value={text}
          maxLength={50}
          onChange={(event) => setText(event.target.value)}
        />
        <Button type="submit" icon="search">
          Suchen
        </Button>
      </form>
      {(tasks.error || failure) && (
        <Banner tone="error" role="alert">
          {failure ?? messageOf(tasks.error)}
        </Banner>
      )}
      <div className="h-80 overflow-auto rounded-control border border-line">
        <Table singleLine dense>
          <TableHead>
            <tr>
              <Th className="w-32">Dossier</Th>
              <Th className="w-28">Auftrag</Th>
              <Th className="w-32" numeric>
                Arbeitsschrittnr.
              </Th>
              <Th className="w-28">Datum (Von)</Th>
              <Th>Kunde</Th>
            </tr>
          </TableHead>
          <tbody>
            {rows.map((task) => (
              <Tr
                key={task.taskId}
                focusable
                selected={chosen?.taskId === task.taskId}
                onClick={() => setChosen(task)}
                onDoubleClick={() => {
                  setChosen(task)
                  void take(task)
                }}
              >
                <Td>{formatDossierNumber(task.dossierNumber)}</Td>
                <Td>{formatOrderNumber(task.orderNumber)}</Td>
                <Td numeric>{task.taskNumber}</Td>
                <Td>{formatDate(task.dateFrom)}</Td>
                <Td title={task.customerName}>{task.customerName}</Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {rows.length === 0 && (
          <ListMessage loading={tasks.isLoading}>{tasks.isLoading ? 'Lädt …' : 'Keine Etappe mit auszulagernden Positionen.'}</ListMessage>
        )}
      </div>
      <Pager
        page={page}
        totalPages={tasks.data?.totalPages ?? 1}
        busy={tasks.isFetching}
        onPrevious={() => setPage((value) => Math.max(1, value - 1))}
        onNext={() => setPage((value) => value + 1)}
        label={tasks.data ? `${tasks.data.totalCount} Etappen` : undefined}
      />
      <DialogActions>
        <WmsCloseTaskButton taskId={chosen?.taskId ?? null} onClosed={() => void tasks.refetch()} />
        <Button variant="ghost" disabled={busy} onClick={onClose}>
          Abbrechen
        </Button>
        <Button variant="primary" disabled={chosen === null || busy} onClick={() => void take(chosen)}>
          Übernehmen
        </Button>
      </DialogActions>
    </Dialog>
  )
}

// ---------------------------------------------------------------------------------------------
// «Artikel einlagern»
// ---------------------------------------------------------------------------------------------

interface ReturnDialogProps {
  onClose: () => void
  /** Der Vorschlag der Rücknahme. */
  onTake: (proposal: ReturnProposal) => void
}

/** Auftrags- und Arbeitsschrittnummer der Rücknahme; Ok liest den Vorschlag (R-L31). */
export function ReturnDialog({ onClose, onTake }: ReturnDialogProps) {
  const [order, setOrder] = useState('')
  const [task, setTask] = useState('')
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    const orderNumber = parseOrderNumber(order)
    const taskNumber = /^\d{1,4}$/.test(task.trim()) ? Number(task.trim()) : 0
    if (orderNumber === null || taskNumber < 1) {
      setFailure('Auftrags- und Arbeitsschrittnummer sind Pflicht.')
      return
    }
    setBusy(true)
    setFailure(null)
    try {
      onTake(await bookingsApi.returnLines(orderNumber, taskNumber))
    } catch (error) {
      setFailure(messageOf(error))
    } finally {
      setBusy(false)
    }
  }

  return (
    <Dialog title="Artikel einlagern" onClose={onClose} dismissible={!busy}>
      <form onSubmit={(event) => void submit(event)} noValidate className="flex flex-col gap-3">
        <FormGrid className="grid-cols-[8.5rem_1fr] items-center gap-x-3 gap-y-1.5">
          <Label htmlFor="booking-return-order" required>
            Auftr.-Nr.
          </Label>
          <TextInput
            id="booking-return-order"
            inputMode="numeric"
            placeholder="z. B. 150-00123"
            aria-required
            autoFocus
            value={order}
            onChange={(event) => setOrder(event.target.value)}
          />
          <Label htmlFor="booking-return-task" required>
            Arbeitsschrittnr.
          </Label>
          <TextInput
            id="booking-return-task"
            inputMode="numeric"
            aria-required
            value={task}
            onChange={(event) => setTask(event.target.value)}
          />
        </FormGrid>
        {failure !== null && <FieldHint tone="error">{failure}</FieldHint>}
        <DialogActions>
          <Button variant="ghost" disabled={busy} onClick={onClose}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={busy}>
            Ok
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
