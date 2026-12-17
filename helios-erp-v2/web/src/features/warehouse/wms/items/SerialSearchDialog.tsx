import { useQuery } from '@tanstack/react-query'
import { type FormEvent, type JSX, useState } from 'react'
import { Badge, Button, Dialog, DialogActions, FieldError, ListMessage, SearchInput, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { serialStateIssued, serialStateText } from '../shared/wmsFormat'
import { type WmsSerialRow, wmsItemApi, wmsSerialListQueryKey } from './wmsItemApi'

// Dialog «Seriennummer suchen» der Maske «Kundenartikel» (F3; Original `WCTX/Item:340-385`; WR-M16):
// ganze Nummer oder Anfang (mindestens 4 Zeichen), über die Lagerkunden im Sichtbereich. Treffer
// Artikelnr., Bezeichnung, Seriennummer, Status, Bemerkung (bei «bei Kunde» dieser Zustand, sonst der
// Lagerort). Doppelklick öffnet den Artikel im Reiter «Artikel Seriennummern».

const minLength = 4
const pageSize = 50

export function SerialSearchDialog({ onOpen, onClose }: { onOpen: (serial: WmsSerialRow) => void; onClose: () => void }): JSX.Element {
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const [tooShort, setTooShort] = useState(false)
  const [chosen, setChosen] = useState<WmsSerialRow | null>(null)
  const search = { number: term, page: 1, pageSize }
  const { data, isFetching, error } = useQuery({
    queryKey: wmsSerialListQueryKey(search),
    queryFn: () => wmsItemApi.serials(search),
    enabled: term !== '',
  })
  // Nur Seriennummern von Kundenartikeln (mit Lagerkunde); Seriennummern der Artikel des ERP gehören nicht hierher.
  const rows = (data?.items ?? []).filter((row) => row.clientId !== null)

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const value = text.trim()
    setTooShort(value.length < minLength)
    if (value.length >= minLength) {
      setTerm(value)
      setChosen(null)
    }
  }

  return (
    <Dialog title="Seriennummer suchen" size="lg" onClose={onClose}>
      <form onSubmit={submit} className="flex items-start gap-2">
        <div className="min-w-0 flex-1">
          <SearchInput aria-label="Seriennummer" placeholder="Seriennummer oder ihr Anfang" autoFocus mono value={text} onChange={(event) => setText(event.target.value)} />
          {tooShort && <FieldError>Bitte mindestens {minLength} Zeichen eingeben.</FieldError>}
        </div>
        <Button type="submit" variant="primary">
          Suchen
        </Button>
      </form>
      <div className="max-h-96 min-h-40 overflow-auto rounded-card border border-line">
        <Table singleLine dense>
          <TableHead>
            <tr>
              <Th className="w-32">Artikelnr.</Th>
              <Th>Bezeichnung</Th>
              <Th className="w-40">Seriennummer</Th>
              <Th className="w-28">Status</Th>
              <Th className="w-40">Bemerkung</Th>
            </tr>
          </TableHead>
          <tbody>
            {rows.map((row) => (
              <Tr key={row.id} focusable selected={chosen?.id === row.id} onClick={() => setChosen(row)} onDoubleClick={() => onOpen(row)}>
                <Td>{row.itemNumber}</Td>
                <Td>{row.itemName}</Td>
                <Td mono>{row.number}</Td>
                <Td>{row.stateText || serialStateText(row.state)}</Td>
                <Td muted>{row.state === serialStateIssued ? 'bei Kunde' : row.locationCode}</Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {isFetching && <ListMessage loading dense>Sucht …</ListMessage>}
        {error && <ListMessage dense className="text-danger-text">{(error as Error).message}</ListMessage>}
        {!isFetching && !error && term !== '' && rows.length === 0 && <ListMessage dense>Keine Seriennummer gefunden.</ListMessage>}
      </div>
      {data !== undefined && data.totalCount > rows.length && (
        <p className="text-xs text-ink-muted">
          <Badge>{data.totalCount}</Badge> Treffer, die ersten {rows.length} gezeigt – bitte die Nummer genauer angeben.
        </p>
      )}
      <DialogActions>
        <Button onClick={onClose}>Schliessen</Button>
        <Button variant="primary" disabled={chosen === null} onClick={() => chosen !== null && onOpen(chosen)}>
          Artikel öffnen
        </Button>
      </DialogActions>
    </Dialog>
  )
}
