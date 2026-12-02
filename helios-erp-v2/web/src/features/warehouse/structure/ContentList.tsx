import { useQuery } from '@tanstack/react-query'
import type { PointerEvent as ReactPointerEvent } from 'react'
import { Banner, ListMessage, ScrollArea, Table, TableHead, Td, Th, Tr } from '../../../components/ui'
import { LocationKindIcon } from './LocationKindIcon'
import { type ContentRow, locationContentQueryKey, structureApi } from './structureApi'
import { formatOrders, formatQuantity, formatStoredSince } from './structureFormat'
import type { LocationIndex } from './warehouseTree'

// Inhaltsliste (R-L11; Original `dlvWarehouseMapping`, XW:1156-1165): die Kinder des gewählten Orts –
// Orte, Bestände, Belegungen – mit Name, Menge, Auftrag, Kunde und «LD Cre.-Datum». Doppelklick auf
// einen Ort wählt ihn im Baum; Bestände und Orte lassen sich ziehen.

export interface ContentListProps {
  /** Der Ort, dessen Inhalt gezeigt wird; `null` = keiner gewählt. */
  locationId: string | null
  index: LocationIndex
  selectedRowId: string | null
  onSelectRow: (row: ContentRow) => void
  onOpenLocation: (id: string) => void
  /** `null`: Ziehen gesperrt. */
  onDragRow: ((event: ReactPointerEvent<Element>, row: ContentRow) => void) | null
}

export function ContentList({ locationId, index, selectedRowId, onSelectRow, onOpenLocation, onDragRow }: ContentListProps) {
  const { data, isLoading, error } = useQuery({
    queryKey: locationContentQueryKey(locationId ?? ''),
    queryFn: () => structureApi.content(locationId as string),
    enabled: locationId !== null,
  })
  const rows = data ?? []

  return (
    <ScrollArea>
      {error && (
        <Banner tone="error" role="alert" className="m-2">
          {(error as Error).message}
        </Banner>
      )}
      <Table singleLine aria-label="Inhalt des gewählten Orts">
        <TableHead>
          <tr>
            <Th>Name</Th>
            <Th numeric className="w-20">
              Menge
            </Th>
            <Th className="w-24">Auftrag</Th>
            <Th className="w-48">Kunde</Th>
            <Th className="w-28">LD Cre.-Datum</Th>
          </tr>
        </TableHead>
        <tbody>
          {rows.map((row) => {
            const kind = row.rowKind === 'location' ? index.byId.get(row.id)?.kind : undefined
            const orders = formatOrders(row.orderNumbers)
            return (
              <Tr
                key={`${row.rowKind}-${row.id}`}
                selected={selectedRowId === row.id}
                focusable
                onClick={() => onSelectRow(row)}
                onDoubleClick={row.rowKind === 'location' ? () => onOpenLocation(row.id) : undefined}
                onPointerDown={onDragRow && row.rowKind !== 'occupancy' ? (event) => onDragRow(event, row) : undefined}
              >
                <Td title={row.name}>
                  <span className="flex min-w-0 items-center gap-1.5">
                    <LocationKindIcon glyph={kind ?? (row.rowKind === 'stock' ? 'stock' : row.rowKind === 'occupancy' ? 'occupancy' : 4)} />
                    <span className="truncate">{row.name}</span>
                  </span>
                </Td>
                <Td numeric>{row.quantity === null ? '' : formatQuantity(row.quantity)}</Td>
                <Td title={orders}>{orders}</Td>
                <Td title={row.customerName}>{row.customerName}</Td>
                <Td>{formatStoredSince(row.storedSince)}</Td>
              </Tr>
            )
          })}
        </tbody>
      </Table>
      {locationId === null && <ListMessage>Ort im Baum wählen.</ListMessage>}
      {locationId !== null && isLoading && <ListMessage loading>Lädt …</ListMessage>}
      {locationId !== null && !isLoading && !error && rows.length === 0 && <ListMessage>Der Ort ist leer.</ListMessage>}
    </ScrollArea>
  )
}
