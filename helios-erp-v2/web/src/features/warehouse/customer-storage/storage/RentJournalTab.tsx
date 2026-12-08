import type { UseQueryResult } from '@tanstack/react-query'
import { ListMessage, Pager, ScrollArea, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { formatDate } from '../../../../lib/format'
import { formatInstantDate, formatInstantTime, formatQuantity, lineMoveTypeLabels, messageOf, type StoragePage } from '../shared/storageFormat'
import type { RentJournalRow } from './customerStorageApi'

// Oberer Reiter «Journal» der Maske «Kundenlager» (Original `dgrRentAccountJournal`): alle Buchungen der
// Lagermiete-Zeilen des Auftrags, neueste Valuta zuerst, auf dem Server geblättert. Nur Anzeige.

interface PagerProps {
  query: UseQueryResult<StoragePage<unknown>>
  page: number
  onPage: (page: number) => void
}

/** Zähler und Blättern eines Journals; steht in der Zeile der Reiter. */
export function JournalPager({ query, page, onPage }: PagerProps) {
  const data = query.data
  if (data === undefined) {
    return null
  }
  return (
    <>
      <span className="text-xs text-ink-muted tabular-nums" role="status">
        {`${data.totalCount} ${data.totalCount === 1 ? 'Buchung' : 'Buchungen'}`}
      </span>
      {data.totalPages > 1 && (
        <Pager
          page={page}
          totalPages={data.totalPages}
          busy={query.isFetching}
          onPrevious={() => onPage(Math.max(1, page - 1))}
          onNext={() => onPage(Math.min(data.totalPages, page + 1))}
        />
      )}
    </>
  )
}

interface Props {
  query: UseQueryResult<StoragePage<RentJournalRow>>
  /** Ein Auftrag ist geladen. */
  loaded: boolean
}

export function RentJournalTab({ query, loaded }: Props) {
  const rows = loaded ? (query.data?.items ?? []) : []
  return (
    <ScrollArea>
      <Table dense singleLine className="min-w-[60rem]">
        <TableHead>
          <tr>
            <Th className="w-24">Artikelnr.</Th>
            <Th>Artikel</Th>
            <Th className="w-28">Typ</Th>
            <Th numeric className="w-20">
              Menge
            </Th>
            <Th>Text</Th>
            <Th className="w-28">Datum (Valuta)</Th>
            <Th className="w-24">Datum</Th>
            <Th className="w-16">Zeit</Th>
          </tr>
        </TableHead>
        <tbody>
          {rows.map((row) => (
            <Tr key={row.id} plain>
              <Td>{row.itemNumber}</Td>
              <Td>{row.itemName}</Td>
              <Td>{lineMoveTypeLabels[row.moveType] ?? `Typ ${row.moveType}`}</Td>
              <Td numeric>{formatQuantity(row.quantity)}</Td>
              <Td>{row.text}</Td>
              <Td className="tabular-nums">{formatDate(row.valueDate)}</Td>
              <Td className="tabular-nums">{formatInstantDate(row.movedAt)}</Td>
              <Td className="tabular-nums">{formatInstantTime(row.movedAt)}</Td>
            </Tr>
          ))}
        </tbody>
      </Table>
      {loaded && query.isLoading && (
        <ListMessage dense loading>
          Lädt …
        </ListMessage>
      )}
      {loaded && query.error && (
        <ListMessage dense role="alert">
          {messageOf(query.error)}
        </ListMessage>
      )}
      {loaded && !query.isLoading && !query.error && rows.length === 0 && <ListMessage dense>Keine Buchungen.</ListMessage>}
    </ScrollArea>
  )
}
