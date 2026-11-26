import { useQuery } from '@tanstack/react-query'
import { Banner, Button, Dialog, DialogActions, ListMessage, Table, TableHead, Td, Th, Tr } from '../../../components/ui'
import { boardApi, boardTabletLogQueryKey, toApiError } from '../api/boardApi'

// Dialog «Transferstatus» der Tafel (Original: Scheduling.resolved.xml:333-368, `dlgTransferLog`;
// Prozedur `xsp_MOBJ_GetLogAndError`): eine Zeile je Ereignis der Übertragung mit den Spalten ID,
// Auftrags-Nr., Datum, Bemerkung, Typ und Fehler. Neu (Entwurf XOR 9.2): Die Spalte «Fehler» nennt den
// Grund («Kein Teamleiter mit Personalnummer.»); im Original blieb sie immer leer.

export interface TransferLogDialogProps {
  taskId: string
  /** Bezeichnung der Etappe für den Titel («300-00001-2»). */
  label: string
  onClose: () => void
}

const instantFormat = new Intl.DateTimeFormat('de-CH', {
  timeZone: 'Europe/Zurich',
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
})

/** Zeitpunkt (ISO, UTC) als «26.11.2026 17:05» in Schweizer Zeit. */
export function formatInstant(iso: string): string {
  const date = new Date(iso)
  return Number.isNaN(date.getTime()) ? iso : instantFormat.format(date).replace(',', '')
}

export function TransferLogDialog({ taskId, label, onClose }: TransferLogDialogProps) {
  const logQuery = useQuery({ queryKey: boardTabletLogQueryKey(taskId), queryFn: () => boardApi.tabletLog(taskId), staleTime: 0, retry: false })
  const rows = logQuery.data ?? []

  return (
    <Dialog title={`Transferstatus ${label}`} size="xl" onClose={onClose}>
      {logQuery.isError && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{toApiError(logQuery.error).message}</p>
        </Banner>
      )}
      <div className="max-h-[22rem] min-h-40 overflow-auto rounded-card border border-line">
        <Table dense singleLine>
          <TableHead>
            <tr>
              <Th className="w-20" numeric>
                ID
              </Th>
              <Th className="w-32">Auftrags-Nr.</Th>
              <Th className="w-32">Datum</Th>
              <Th>Bemerkung</Th>
              <Th className="w-44">Typ</Th>
              <Th>Fehler</Th>
            </tr>
          </TableHead>
          <tbody>
            {rows.map((row, index) => (
              <Tr key={`${row.occurredAt}-${index}`} plain>
                <Td numeric>{row.runNumber > 0 ? row.runNumber : ''}</Td>
                <Td className="tabular-nums">{row.orderNumber}</Td>
                <Td className="tabular-nums">{formatInstant(row.occurredAt)}</Td>
                <Td>{row.remarks}</Td>
                <Td>{row.kind}</Td>
                <Td tone={row.error !== '' ? 'invalid' : undefined}>{row.error}</Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {logQuery.isLoading && (
          <ListMessage loading dense>
            Lädt …
          </ListMessage>
        )}
        {!logQuery.isLoading && !logQuery.isError && rows.length === 0 && <ListMessage dense>Für diese Bestellung ist noch nichts übertragen worden.</ListMessage>}
      </div>
      <DialogActions>
        <Button onClick={() => void logQuery.refetch()} disabled={logQuery.isFetching}>
          {logQuery.isFetching ? 'Lädt …' : 'Aktualisieren'}
        </Button>
        <Button variant="primary" onClick={onClose} autoFocus>
          Ok
        </Button>
      </DialogActions>
    </Dialog>
  )
}
