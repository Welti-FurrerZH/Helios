import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { type PointerEvent as ReactPointerEvent, useState } from 'react'
import { Banner, Bar, Button, cx, ListMessage, Pager, ScrollArea, SearchInput, Table, TableHead, Td, Th, Tr } from '../../../components/ui'
import { type ContainerRow, containerListQueryKey, structureApi } from './structureApi'
import { formatMeasure } from './structureFormat'
import type { LocationKind } from './warehouseTypes'

// Reiter «Container» und «Palettenplatz/Liftvan» (XW:1167-1224): alle Container bzw. Liftvans mit
// Nummer, Name, im Lager, Vermietet, Länge, Breite, Höhe; dazu der Lagerort (nur im Sichtbereich,
// R-L05). Zeilen ausserhalb des Sichtbereichs stehen grau da und lassen sich weder wählen noch öffnen.
// Leiste mit «Hinzufügen» und Suche, Blättern darunter. Ein Container/Liftvan aus dem Baum, der auf
// die Liste gezogen wird, wird ausgecheckt (R-L07); aus der Liste in den Baum gezogen, eingecheckt.

export interface ContainerListProps {
  kind: Extract<LocationKind, 5 | 6>
  selectedId: string | null
  onSelect: (row: ContainerRow) => void
  onOpen: (row: ContainerRow) => void
  /** `null`: «Hinzufügen» gesperrt. */
  onAdd: (() => void) | null
  /** `null`: Ziehen gesperrt. */
  onDragRow: ((event: ReactPointerEvent<Element>, row: ContainerRow) => void) | null
  /** Ein Ort aus dem Baum wird gerade über die Liste gezogen und liesse sich hier auschecken. */
  checkOutTarget: boolean
}

const yesNo = (value: boolean) => (value ? 'Ja' : 'Nein')

const outsideScope = 'Liegt in einem Lager ausserhalb Ihres Bereichs'

export function ContainerList({ kind, selectedId, onSelect, onOpen, onAdd, onDragRow, checkOutTarget }: ContainerListProps) {
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const [page, setPage] = useState(1)
  const { data, isFetching, isLoading, error } = useQuery({
    queryKey: containerListQueryKey(kind, term, page),
    queryFn: () => structureApi.containers(kind, term, page),
    placeholderData: keepPreviousData,
  })
  const rows = data?.items ?? []
  const noun = kind === 5 ? 'Container' : 'Liftvan'
  const search = () => {
    setTerm(text.trim())
    setPage(1)
  }

  return (
    <div
      className={cx('flex min-h-0 flex-1 flex-col', checkOutTarget && 'outline outline-2 -outline-offset-2 outline-focus')}
      data-warehouse-checkout={kind}
    >
      <Bar>
        <Button size="sm" icon="plus" disabled={onAdd === null} onClick={() => onAdd?.()}>
          Hinzufügen
        </Button>
        <SearchInput
          className="w-64"
          aria-label={`${noun} suchen`}
          placeholder="Nummer oder Name"
          value={text}
          onChange={(event) => setText(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
              event.preventDefault()
              search()
            }
          }}
        />
        <Button size="sm" icon="search" onClick={search}>
          Suchen
        </Button>
      </Bar>
      <ScrollArea>
        {error && (
          <Banner tone="error" role="alert" className="m-2">
            {(error as Error).message}
          </Banner>
        )}
        <Table singleLine aria-label={kind === 5 ? 'Container' : 'Palettenplätze und Liftvans'}>
          <TableHead>
            <tr>
              <Th className="w-28">Nummer</Th>
              <Th>Name</Th>
              <Th className="w-20">im Lager</Th>
              <Th className="w-20">Vermietet</Th>
              <Th numeric className="w-20">
                Länge (m)
              </Th>
              <Th numeric className="w-20">
                Breite (m)
              </Th>
              <Th numeric className="w-20">
                Höhe (m)
              </Th>
              <Th className="w-56">Lagerort</Th>
            </tr>
          </TableHead>
          <tbody>
            {rows.map((row) => (
              <Tr
                key={row.id}
                selected={row.isVisible && selectedId === row.id}
                muted={!row.isVisible}
                plain={!row.isVisible}
                focusable={row.isVisible}
                title={row.isVisible ? undefined : outsideScope}
                onClick={row.isVisible ? () => onSelect(row) : undefined}
                onDoubleClick={row.isVisible ? () => onOpen(row) : undefined}
                onPointerDown={onDragRow && row.isVisible && row.canEdit ? (event) => onDragRow(event, row) : undefined}
              >
                <Td title={row.isVisible ? row.number : outsideScope}>{row.number}</Td>
                <Td title={row.isVisible ? row.name : outsideScope}>{row.name}</Td>
                <Td>{yesNo(row.isCheckedIn)}</Td>
                <Td>{yesNo(row.isRented)}</Td>
                <Td numeric>{formatMeasure(row.lengthM)}</Td>
                <Td numeric>{formatMeasure(row.breadthM)}</Td>
                <Td numeric>{formatMeasure(row.heightM)}</Td>
                <Td title={row.path}>{row.path}</Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && !error && rows.length === 0 && <ListMessage>{term ? `Kein ${noun} gefunden.` : `Kein ${noun}.`}</ListMessage>}
      </ScrollArea>
      <Bar position="bottom">
        <Pager
          page={data?.page ?? page}
          totalPages={data?.totalPages ?? 0}
          busy={isFetching}
          onPrevious={() => setPage((current) => Math.max(1, current - 1))}
          onNext={() => setPage((current) => current + 1)}
          label={data ? `${data.totalCount} Einträge` : undefined}
        />
      </Bar>
    </div>
  )
}
