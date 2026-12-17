import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { type JSX, useMemo, useState } from 'react'
import { Badge, Button, CellButton, Dialog, DialogActions, ListMessage, Pager, SearchInput, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { wmsItemApi, wmsItemListQueryKey } from '../items/wmsItemApi'
import { formatWmsQuantity } from './wmsFormat'

// Auswahl eines Kundenartikels eines Lagerkunden (Entwurf Teil 2 8.5): Suche auf dem Server nach
// Artikelnummer oder Bezeichnung, geblättert, Doppelklick oder «Übernehmen» wählt.

/** Gewählter Kundenartikel. */
export interface WmsItemOption {
  id: string
  number: string
  name: string
  hasSerialNumbers: boolean
}

export interface WmsItemPickerProps {
  clientId: string
  open: boolean
  /** Nur aktive Kundenartikel (Vorgabe: ja). */
  activeOnly?: boolean
  onPick: (item: WmsItemOption) => void
  onClose: () => void
}

const pageSize = 50

export function WmsItemPicker(props: WmsItemPickerProps): JSX.Element {
  // Der Dialog ist offen, solange er eingehängt ist; geschlossen bleibt nichts im Dokument.
  return props.open ? <PickerDialog {...props} /> : <></>
}

function PickerDialog({ clientId, activeOnly = true, onPick, onClose }: WmsItemPickerProps) {
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const [page, setPage] = useState(1)
  const [chosen, setChosen] = useState<WmsItemOption | null>(null)
  const search = useMemo(() => ({ clientId, search: term, onlyActive: activeOnly, page, pageSize }), [clientId, term, activeOnly, page])
  const { data, isFetching, error } = useQuery({
    queryKey: wmsItemListQueryKey(search),
    queryFn: () => wmsItemApi.list(search),
    placeholderData: keepPreviousData,
  })
  const rows = data?.items ?? []
  const start = () => {
    setTerm(text.trim())
    setPage(1)
    setChosen(null)
  }
  const take = (item: WmsItemOption | null) => {
    if (item !== null) {
      onPick(item)
    }
  }

  return (
    <Dialog title="Kundenartikel wählen" size="lg" onClose={onClose}>
      <div className="flex gap-2">
        <SearchInput
          aria-label="Artikelnummer oder Bezeichnung"
          placeholder="Artikelnummer oder Bezeichnung"
          value={text}
          autoFocus
          onChange={(event) => setText(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
              event.preventDefault()
              start()
            }
          }}
        />
        <Button onClick={start}>Suchen</Button>
      </div>
      <div className="max-h-96 min-h-48 overflow-auto rounded-card border border-line">
        <Table dense singleLine>
          <TableHead>
            <tr>
              <Th className="w-40">Artikelnr.</Th>
              <Th>Bezeichnung</Th>
              <Th className="w-24">Serien-Nr.</Th>
              <Th className="w-24" numeric>
                verfügbar
              </Th>
            </tr>
          </TableHead>
          <tbody>
            {rows.map((row) => {
              const option: WmsItemOption = { id: row.id, number: row.number, name: row.name, hasSerialNumbers: row.hasSerialNumbers }
              const isChosen = chosen?.id === row.id
              return (
                <Tr key={row.id} selected={isChosen} muted={!row.isActive} onDoubleClick={() => take(option)}>
                  <Td flush>
                    <CellButton selected={isChosen} onClick={() => setChosen(option)}>
                      {row.number}
                    </CellButton>
                  </Td>
                  <Td>{row.name}</Td>
                  <Td>{row.hasSerialNumbers ? 'ja' : 'nein'}</Td>
                  <Td numeric>{formatWmsQuantity(row.available)}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {isFetching && rows.length === 0 && <ListMessage loading dense>Lädt …</ListMessage>}
        {error && <ListMessage dense className="text-danger-text">{(error as Error).message}</ListMessage>}
        {!isFetching && !error && rows.length === 0 && <ListMessage dense>Kein Kundenartikel gefunden.</ListMessage>}
      </div>
      <div className="flex items-center justify-between gap-2">
        <span className="text-xs text-ink-muted">
          {data !== undefined && <Badge>{data.totalCount}</Badge>} Treffer
        </span>
        <Pager page={page} totalPages={data?.totalPages ?? 1} busy={isFetching} onPrevious={() => setPage((value) => Math.max(1, value - 1))} onNext={() => setPage((value) => value + 1)} />
      </div>
      <DialogActions>
        <Button onClick={onClose}>Abbrechen</Button>
        <Button variant="primary" disabled={chosen === null} onClick={() => take(chosen)}>
          Übernehmen
        </Button>
      </DialogActions>
    </Dialog>
  )
}
