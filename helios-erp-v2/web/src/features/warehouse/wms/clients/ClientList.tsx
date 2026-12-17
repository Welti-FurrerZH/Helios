import { type JSX, useState } from 'react'
import { Badge, Bar, CellButton, ListMessage, Pager, ScrollArea, SearchInput, SectionTitle, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import type { PagedResult, WmsClientRow } from './wmsClientApi'

// «Lagerkundenliste» rechts oben in der Maske «Lagerkunde» (Original «Mandantenliste»,
// `WCTX/CompanyDepartment:268-272`: Name 200, Abk. 60, Nummer 80). Gesucht wird auf dem Server, die
// Liste ist geblättert. Löschen geschieht über die Werkzeugleiste mit Rückfrage, nicht in der Zeile.

export interface ClientListProps {
  data: PagedResult<WmsClientRow> | undefined
  isLoading: boolean
  isFetching: boolean
  error: Error | null
  selectedId: string | null
  onSelect: (id: string) => void
  /** Suchtext; die Suche beginnt mit Enter. */
  onSearch: (text: string) => void
  page: number
  onPage: (page: number) => void
}

export function ClientList({ data, isLoading, isFetching, error, selectedId, onSelect, onSearch, page, onPage }: ClientListProps): JSX.Element {
  const [text, setText] = useState('')
  const rows = data?.items ?? []
  return (
    <section aria-labelledby="wms-client-list-title" className="flex min-h-0 flex-1 flex-col">
      <Bar>
        <SectionTitle id="wms-client-list-title" rule={false} className="mb-0" addon={data !== undefined ? <Badge>{data.totalCount}</Badge> : undefined}>
          Lagerkundenliste
        </SectionTitle>
        <SearchInput
          aria-label="Lagerkunde suchen"
          placeholder="Name, Abk. oder Nummer"
          className="ml-auto max-w-64"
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
      </Bar>
      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th>Name</Th>
              <Th className="w-16">Abk.</Th>
              <Th className="w-20" numeric>
                Nummer
              </Th>
            </tr>
          </TableHead>
          <tbody>
            {rows.map((row) => {
              const isSelected = row.id === selectedId
              return (
                <Tr key={row.id} selected={isSelected} muted={!row.isActive || row.isDeleted}>
                  <Td flush>
                    <CellButton selected={isSelected} onClick={() => onSelect(row.id)}>
                      {row.name || <span className="text-ink-subtle">(ohne Namen)</span>}
                    </CellButton>
                  </Td>
                  <Td>{row.abbreviation}</Td>
                  <Td numeric>{row.number}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {error && <ListMessage className="text-danger-text">{error.message}</ListMessage>}
        {!isLoading && !error && rows.length === 0 && <ListMessage>Kein Lagerkunde gefunden.</ListMessage>}
      </ScrollArea>
      {data !== undefined && data.totalPages > 1 && (
        <Bar position="bottom">
          <Pager page={page} totalPages={data.totalPages} busy={isFetching} onPrevious={() => onPage(Math.max(1, page - 1))} onNext={() => onPage(page + 1)} />
        </Bar>
      )}
    </section>
  )
}
