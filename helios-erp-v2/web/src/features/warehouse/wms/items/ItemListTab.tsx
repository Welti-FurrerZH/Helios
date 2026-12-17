import { type JSX, useState } from 'react'
import { Badge, Bar, CellButton, ListMessage, Pager, ScrollArea, SearchInput, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import type { PagedResult } from '../clients/wmsClientApi'
import { formatWmsQuantity } from '../shared/wmsFormat'
import type { WmsItemRow } from './wmsItemApi'

// Reiter «Liste» der Maske «Kundenartikel» (Original `WCTX/Item:765-776`; Entwurf 2.12): die Artikel
// des Lagerkunden geblättert. Die Spalten des Originals, die nur Artikel des ERP kennen (1. Buchungskonto,
// «drucken auf Materialschein», überschreibbar, Mitarbeiter Funktion, Fahrzeugtyp), entfallen; dafür
// stehen Kategorie, Lagermenge und Reservierte Menge da (Felder des Reiters «Allgemein», WR-M12; eine
// «verfügbare Menge» kennt das Original nicht). Klick wählt den Artikel, Doppelklick öffnet ihn im Reiter
// «Allgemein». Keine Markierung: sie diente nur den Artikelnummer-Etiketten, die entfallen (FW-02, C-097).

export interface ItemListTabProps {
  data: PagedResult<WmsItemRow> | undefined
  isLoading: boolean
  isFetching: boolean
  error: Error | null
  selectedId: string | null
  onSelect: (id: string) => void
  onOpen: (id: string) => void
  search: string
  onSearch: (text: string) => void
  page: number
  onPage: (page: number) => void
}

export function ItemListTab({ data, isLoading, isFetching, error, selectedId, onSelect, onOpen, search, onSearch, page, onPage }: ItemListTabProps): JSX.Element {
  const [text, setText] = useState(search)
  const rows = data?.items ?? []
  return (
    <div className="flex min-h-0 flex-1 flex-col">
      <Bar>
        <SearchInput
          aria-label="Artikel suchen"
          placeholder="Artikelnr. oder Bezeichnung"
          className="max-w-72"
          maxLength={200}
          value={text}
          onChange={(event) => {
            setText(event.target.value)
            if (event.target.value === '') {
              onSearch('')
            }
          }}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
              event.preventDefault()
              onSearch(text)
            }
          }}
        />
        <span className="ml-auto text-xs text-ink-muted">
          {data !== undefined && <Badge>{data.totalCount}</Badge>} Artikel
        </span>
      </Bar>
      <ScrollArea>
        <Table singleLine dense>
          <TableHead>
            <tr>
              <Th>Bezeichnung</Th>
              <Th className="w-40">Artikelnr.</Th>
              <Th className="w-44">Artikelgruppe</Th>
              <Th className="w-36">Kategorie</Th>
              <Th className="w-24">mit Serien-Nr.</Th>
              <Th className="w-24" numeric>
                Lagermenge
              </Th>
              <Th className="w-24" numeric>
                Reserviert
              </Th>
            </tr>
          </TableHead>
          <tbody>
            {rows.map((row) => {
              const isSelected = row.id === selectedId
              return (
                <Tr key={row.id} selected={isSelected} muted={!row.isActive} onDoubleClick={() => onOpen(row.id)}>
                  <Td flush>
                    <CellButton selected={isSelected} onClick={() => onSelect(row.id)}>
                      {row.name || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}
                    </CellButton>
                  </Td>
                  <Td>{row.number}</Td>
                  <Td>{row.groupName}</Td>
                  <Td>{row.categoryName}</Td>
                  <Td>{row.hasSerialNumbers ? 'ja' : 'nein'}</Td>
                  <Td numeric>{formatWmsQuantity(row.inStock)}</Td>
                  <Td numeric>{formatWmsQuantity(row.reserved)}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {error && <ListMessage className="text-danger-text">{error.message}</ListMessage>}
        {!isLoading && !error && rows.length === 0 && <ListMessage>Kein Kundenartikel gefunden.</ListMessage>}
      </ScrollArea>
      {data !== undefined && data.totalPages > 1 && (
        <Bar position="bottom">
          <Pager page={page} totalPages={data.totalPages} busy={isFetching} onPrevious={() => onPage(Math.max(1, page - 1))} onNext={() => onPage(page + 1)} />
        </Bar>
      )}
    </div>
  )
}
