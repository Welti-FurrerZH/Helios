import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query'
import { type FormEvent, type JSX, useState } from 'react'
import { Banner, Button, Dialog, DialogActions, ListMessage, Pager, SearchInput, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { formatDate } from '../../../../lib/format'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { formatDossierNumber } from '../../../project/dossiers/dossierApi'
import { WmsCloseTaskButton } from '../structure/WmsCloseTaskButton'
import { type WmsDeskLineProposal, type WmsDeskTask, type WmsDirection, wmsDeskApi, wmsDeskQueryKey, wmsDeskTasksQueryKey } from './wmsDeskApi'

// Dialog «aus Auftrag übernehmen» der Handbuchung der Kundenartikel (Entwurf Teil 2 2.12, WR-M78):
// Etappen des gewählten Lagerkunden mit offenen Kundenartikel-Zeilen der Richtung; eine Etappe, die ein
// anderer Benutzer am Scanner bearbeitet, ist sichtbar, aber nicht wählbar. In der Knopfleiste wie im
// Original «Auftrag schliessen» (`WCTX/Warehouse:735`).

export interface DeskTaskDialogProps {
  clientId: string
  /** 1 = Auslagern (Lieferung), 2 = Einlagern (Rücknahme). */
  direction: WmsDirection
  onTake: (task: WmsDeskTask, lines: WmsDeskLineProposal[]) => void
  onClose: () => void
}

const messageOf = (failure: unknown) => (failure instanceof Error ? failure.message : 'Der Aufruf ist gescheitert.')

/** «‹Nr›-M‹n›» wie die Spalte «Bestellung» des Lagers. */
export function orderTaskText(orderNumber: number, taskNumber: number): string {
  return `${formatOrderNumber(orderNumber) || orderNumber}-M${taskNumber}`
}

export function DeskTaskDialog({ clientId, direction, onTake, onClose }: DeskTaskDialogProps): JSX.Element {
  const queryClient = useQueryClient()
  const [text, setText] = useState('')
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [chosen, setChosen] = useState<WmsDeskTask | null>(null)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const tasks = useQuery({
    queryKey: wmsDeskTasksQueryKey(clientId, direction, search, page),
    queryFn: () => wmsDeskApi.tasks(clientId, direction, search, page),
    placeholderData: keepPreviousData,
  })

  const find = (event: FormEvent) => {
    event.preventDefault()
    setSearch(text.trim())
    setPage(1)
    setChosen(null)
  }

  const take = async (task: WmsDeskTask | null) => {
    if (task === null || busy || task.lockedByName !== null) {
      return
    }
    setBusy(true)
    setFailure(null)
    try {
      const lines = await wmsDeskApi.taskLines(task.taskId, direction)
      if (lines.length === 0) {
        setFailure('Die Etappe hat keine offenen Kundenartikel-Zeilen mehr.')
        return
      }
      onTake(task, lines)
    } catch (error) {
      setFailure(messageOf(error))
    } finally {
      setBusy(false)
    }
  }

  const rows = tasks.data?.items ?? []
  return (
    <Dialog title={direction === 1 ? 'aus Auftrag übernehmen – Auslagern' : 'aus Auftrag übernehmen – Einlagern'} size="lg" onClose={onClose} dismissible={!busy}>
      <form onSubmit={find} className="flex gap-2" noValidate>
        <SearchInput aria-label="Auftrag oder Kunde" placeholder="Auftragsnummer oder Kunde" value={text} maxLength={100} onChange={(event) => setText(event.target.value)} />
        <Button type="submit" icon="search">
          Suchen
        </Button>
      </form>
      {(tasks.error || failure) && <Banner tone="error">{failure ?? messageOf(tasks.error)}</Banner>}
      <div className="h-72 overflow-auto rounded-control border border-line">
        <Table singleLine dense>
          <TableHead>
            <tr>
              <Th className="w-32">Dossier</Th>
              <Th className="w-32">Auftrag-Etappe</Th>
              <Th className="w-24">Datum</Th>
              <Th>Kunde</Th>
              <Th className="w-20" numeric>
                offen
              </Th>
              <Th className="w-36">in Bearbeitung von</Th>
            </tr>
          </TableHead>
          <tbody>
            {rows.map((task) => {
              const locked = task.lockedByName !== null
              return (
                <Tr
                  key={task.taskId}
                  focusable={!locked}
                  muted={locked}
                  selected={chosen?.taskId === task.taskId}
                  title={locked ? `in Bearbeitung von ${task.lockedByName ?? ''}` : undefined}
                  onClick={() => (locked ? undefined : setChosen(task))}
                  onDoubleClick={() => {
                    if (!locked) {
                      setChosen(task)
                      void take(task)
                    }
                  }}
                >
                  <Td>{formatDossierNumber(task.dossierNumber)}</Td>
                  <Td>{orderTaskText(task.orderNumber, task.taskNumber)}</Td>
                  <Td>{formatDate(task.dateFrom)}</Td>
                  <Td title={task.customerName}>{task.customerName}</Td>
                  <Td numeric>{task.openLineCount}</Td>
                  <Td title={task.lockedByName ?? undefined}>{task.lockedByName ?? ''}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {rows.length === 0 && (
          <ListMessage loading={tasks.isLoading}>{tasks.isLoading ? 'Lädt …' : 'Keine Etappe mit offenen Kundenartikel-Zeilen dieser Richtung.'}</ListMessage>
        )}
      </div>
      <Pager
        page={page}
        totalPages={Math.max(1, tasks.data?.totalPages ?? 1)}
        busy={tasks.isFetching}
        onPrevious={() => setPage((value) => Math.max(1, value - 1))}
        onNext={() => setPage((value) => value + 1)}
        label={tasks.data ? `${tasks.data.totalCount} Etappen` : undefined}
      />
      <DialogActions>
        <WmsCloseTaskButton
          taskId={chosen?.taskId ?? null}
          onClosed={() => {
            setChosen(null)
            void queryClient.invalidateQueries({ queryKey: wmsDeskQueryKey })
          }}
        />
        <Button variant="ghost" disabled={busy} onClick={onClose}>
          Abbrechen
        </Button>
        <Button variant="primary" disabled={chosen === null || chosen.lockedByName !== null || busy} onClick={() => void take(chosen)}>
          Übernehmen
        </Button>
      </DialogActions>
    </Dialog>
  )
}
