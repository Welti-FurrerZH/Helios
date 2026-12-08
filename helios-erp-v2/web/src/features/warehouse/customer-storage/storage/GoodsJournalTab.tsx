import type { UseQueryResult } from '@tanstack/react-query'
import { ListMessage, ScrollArea, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { formatDate } from '../../../../lib/format'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { formatInstantDate, formatInstantTime, formatQuantity, labelText, messageOf, movementLabel, type StoragePage } from '../shared/storageFormat'
import type { GoodsJournalRow } from './customerStorageApi'

// Unterer Reiter «Journal» der Maske «Kundenlager» (Original `dgrGoodsJournal`): alle Buchungen der Güter,
// die einer Lagermiete-Zeile des Auftrags zugeordnet sind (A-KL-14), auf dem Server geblättert. Nur Anzeige.
// Die Spalten für Zoll, Künstler und Titel des Originals entfallen (W-KL-02, W-KL-03).

interface Props {
  query: UseQueryResult<StoragePage<GoodsJournalRow>>
  /** Ein Auftrag ist geladen. */
  loaded: boolean
}

export function GoodsJournalTab({ query, loaded }: Props) {
  const rows = loaded ? (query.data?.items ?? []) : []
  return (
    <ScrollArea>
      <Table dense singleLine className="min-w-[96rem]">
        <TableHead>
          <tr>
            <Th>Güter</Th>
            <Th numeric className="w-16">
              Nr.
            </Th>
            <Th numeric className="w-24">
              Etiketten-Nr.
            </Th>
            <Th className="w-28">Typ</Th>
            <Th numeric className="w-20">
              Menge
            </Th>
            <Th className="w-56">Text</Th>
            <Th>Lagerort (von)</Th>
            <Th>Lagerort (nach)</Th>
            <Th className="w-28">Datum (Valuta)</Th>
            <Th className="w-24">Datum</Th>
            <Th className="w-16">Zeit</Th>
            <Th className="w-24">Auftr.-Nr.</Th>
          </tr>
        </TableHead>
        <tbody>
          {rows.map((row) => (
            <Tr key={row.id} plain>
              <Td>{row.goodDescription}</Td>
              <Td numeric>{row.uniqueNumber}</Td>
              <Td numeric>{labelText(row.labelNumber)}</Td>
              <Td>{movementLabel(row.movement)}</Td>
              <Td numeric>{formatQuantity(row.quantity)}</Td>
              <Td>{row.text}</Td>
              <Td>{row.fromPath}</Td>
              <Td>{row.toPath}</Td>
              <Td className="tabular-nums">{formatDate(row.valueDate)}</Td>
              <Td className="tabular-nums">{formatInstantDate(row.movedAt)}</Td>
              <Td className="tabular-nums">{formatInstantTime(row.movedAt)}</Td>
              <Td className="tabular-nums">{formatOrderNumber(row.orderNumber)}</Td>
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
