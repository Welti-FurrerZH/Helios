import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { type JSX, useMemo, useState } from 'react'
import { Badge, Banner, Bar, Button, CellButton, Checkbox, ListMessage, Pager, ScrollArea, SectionTitle, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { type PdfPreview, PdfPreviewDialog } from '../../../document/printlayouts/PdfPreviewDialog'
import type { PagedResult } from '../clients/wmsClientApi'
import { printSerialLabels, wmsPrintLimits } from '../shared/wmsPrintApi'
import { serialStateIssued, serialStateText } from '../shared/wmsFormat'
import { itemSerialSearch, type WmsItemRow, type WmsSerialRow, wmsItemApi, wmsSerialListQueryKey, wmsSerialsQueryKey } from './wmsItemApi'

// Reiter «Artikel Seriennummern» der Maske «Kundenartikel» (Original `WCTX/Item:710-760`; Entwurf 2.12,
// WR-M15, WR-M60): links die Artikel (Artikelnr., Bezeichnung), rechts die Seriennummern des gewählten
// Artikels, geblättert. Nur lesen: keine neue Seriennummer und kein Löschen (das Original zeigte die
// Gruppe «Hinzufügen» nicht; die Prozedur dazu fehlt in beiden Datenbanken, FW-04, FW-05). Markierte
// Zeilen druckt «Etiketten drucken»; «nicht gedruckte» markiert alle ohne Druckkennzeichen. Ein Treffer aus
// «Seriennummer suchen» engt die Liste auf ihn ein (er steht so auf der ersten Seite); «alle Seriennummern» hebt
// das auf.

/** Treffer aus «Seriennummer suchen». */
export interface SerialHighlight {
  itemId: string
  number: string
}

export interface ItemSerialsTabProps {
  items: PagedResult<WmsItemRow> | undefined
  itemsLoading: boolean
  itemsFetching: boolean
  itemPage: number
  onItemPage: (page: number) => void
  selectedItemId: string | null
  onSelectItem: (id: string) => void
  /** Seriennummer, die hervorgehoben wird (aus «Seriennummer suchen»); gilt nur beim Artikel des Treffers. */
  highlight: SerialHighlight | null
  /** «alle Seriennummern»: den Treffer vergessen. */
  onClearHighlight: () => void
  /** Recht `warehouse.wms.items.edit`: Druckkennzeichen setzen. */
  canMarkPrinted: boolean
  onSearchSerial: () => void
}

const pageSize = 50
const markPageSize = 200

const remarkOf = (serial: WmsSerialRow): string => (serial.state === serialStateIssued ? 'bei Kunde' : serial.locationCode)

export function ItemSerialsTab({
  items,
  itemsLoading,
  itemsFetching,
  itemPage,
  onItemPage,
  selectedItemId,
  onSelectItem,
  highlight,
  onClearHighlight,
  canMarkPrinted,
  onSearchSerial,
}: ItemSerialsTabProps): JSX.Element {
  const queryClient = useQueryClient()
  const hit = highlight !== null && highlight.itemId === selectedItemId ? highlight.number : null
  // Die Seite gilt für einen Artikel und einen Treffer; ein Wechsel beginnt wieder bei Seite 1.
  const pageOwner = `${selectedItemId ?? ''}|${hit ?? ''}`
  const [page, setPage] = useState({ owner: pageOwner, page: 1 })
  const currentPage = page.owner === pageOwner ? page.page : 1
  const [marked, setMarked] = useState<{ itemId: string | null; ids: ReadonlySet<string> }>({ itemId: selectedItemId, ids: new Set() })
  const markedIds = marked.itemId === selectedItemId ? marked.ids : new Set<string>()
  const [markPrinted, setMarkPrinted] = useState(canMarkPrinted)
  const [preview, setPreview] = useState<PdfPreview | null>(null)
  const [warnings, setWarnings] = useState<string[]>([])
  const [error, setError] = useState<ApiError | null>(null)

  const search = useMemo(() => itemSerialSearch(selectedItemId ?? '', currentPage, pageSize, hit), [selectedItemId, currentPage, hit])
  const serials = useQuery({
    queryKey: wmsSerialListQueryKey(search),
    queryFn: () => wmsItemApi.serials(search),
    enabled: selectedItemId !== null,
    placeholderData: keepPreviousData,
  })
  const rows = selectedItemId !== null ? (serials.data?.items ?? []) : []

  const setMarks = (ids: readonly string[], on: boolean) => {
    const next = new Set(markedIds)
    for (const id of ids) {
      if (on) {
        next.add(id)
      } else {
        next.delete(id)
      }
    }
    setMarked({ itemId: selectedItemId, ids: next })
  }

  /** Markiert alle Seriennummern des Artikels ohne Druckkennzeichen (alle Seiten, höchstens so viele wie ein Druck). */
  const markNotPrinted = useMutation({
    mutationFn: async (itemId: string) => {
      const ids: string[] = []
      for (let next = 1; ids.length < wmsPrintLimits.maxLabelsPerPrint; next += 1) {
        const result = await wmsItemApi.serials({ itemId, isPrinted: false, page: next, pageSize: markPageSize })
        ids.push(...result.items.map((serial) => serial.id))
        if (next >= result.totalPages) {
          break
        }
      }
      return { itemId, ids: ids.slice(0, wmsPrintLimits.maxLabelsPerPrint) }
    },
    onSuccess: ({ itemId, ids }) => {
      setError(null)
      setMarked({ itemId, ids: new Set(ids) })
    },
    onError: (failure) => setError(failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), [])),
  })

  const print = useMutation({
    mutationFn: (job: { ids: string[]; markPrinted: boolean }) => printSerialLabels(job.ids, job.markPrinted),
    onSuccess: (result, job) => {
      setError(null)
      setWarnings(result.warnings)
      setPreview({ title: 'Seriennummer-Etiketten', pdf: result.blob, fileName: result.fileName })
      if (job.markPrinted) {
        void queryClient.invalidateQueries({ queryKey: wmsSerialsQueryKey })
      }
    },
    onError: (failure) => setError(failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), [])),
  })

  const itemRows = items?.items ?? []
  const allMarked = rows.length > 0 && rows.every((row) => markedIds.has(row.id))
  const someMarked = rows.some((row) => markedIds.has(row.id))

  return (
    <div className="flex min-h-0 flex-1">
      {/* ---- links: Artikel ---- */}
      <section aria-label="Artikel" className="flex w-[40%] min-w-[20rem] shrink-0 flex-col border-r border-line">
        <ScrollArea>
          <Table singleLine dense>
            <TableHead>
              <tr>
                <Th className="w-36">Artikelnr.</Th>
                <Th>Bezeichnung</Th>
              </tr>
            </TableHead>
            <tbody>
              {itemRows.map((row) => {
                const isSelected = row.id === selectedItemId
                return (
                  <Tr key={row.id} selected={isSelected} muted={!row.isActive}>
                    <Td flush>
                      <CellButton selected={isSelected} onClick={() => onSelectItem(row.id)}>
                        {row.number}
                      </CellButton>
                    </Td>
                    <Td>
                      {row.name}
                      {!row.hasSerialNumbers && <span className="ml-1 text-xs text-ink-subtle">(ohne Serien-Nr.)</span>}
                    </Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {itemsLoading && <ListMessage loading dense>Lädt …</ListMessage>}
          {!itemsLoading && itemRows.length === 0 && <ListMessage dense>Kein Kundenartikel.</ListMessage>}
        </ScrollArea>
        {items !== undefined && items.totalPages > 1 && (
          <Bar position="bottom">
            <Pager page={itemPage} totalPages={items.totalPages} busy={itemsFetching} onPrevious={() => onItemPage(Math.max(1, itemPage - 1))} onNext={() => onItemPage(itemPage + 1)} />
          </Bar>
        )}
      </section>

      {/* ---- rechts: Seriennummern ---- */}
      <section aria-labelledby="wms-item-serials" className="flex min-w-0 flex-1 flex-col">
        <Bar className="flex-wrap">
          <SectionTitle id="wms-item-serials" rule={false} className="mb-0" addon={serials.data !== undefined && selectedItemId !== null ? <Badge>{serials.data.totalCount}</Badge> : undefined}>
            Seriennummer
          </SectionTitle>
          <Button
            size="sm"
            icon="print"
            disabled={markedIds.size === 0 || print.isPending}
            onClick={() => print.mutate({ ids: [...markedIds], markPrinted: markPrinted && canMarkPrinted })}
          >
            {print.isPending ? 'Druckt …' : `Etiketten drucken${markedIds.size > 0 ? ` (${markedIds.size})` : ''}`}
          </Button>
          {canMarkPrinted && <Checkbox label="als gedruckt kennzeichnen" checked={markPrinted} onChange={setMarkPrinted} />}
          <Button size="sm" disabled={selectedItemId === null || markNotPrinted.isPending} onClick={() => selectedItemId !== null && markNotPrinted.mutate(selectedItemId)}>
            nicht gedruckte
          </Button>
          <Button size="sm" icon="search" className="ml-auto" title="Seriennummer suchen (F3)" onClick={onSearchSerial}>
            Seriennummer suchen
          </Button>
        </Bar>
        {hit !== null && (
          <Bar className="text-xs">
            <span className="text-ink-muted">
              Treffer der Suche: <span className="font-mono text-ink">{hit}</span>
            </span>
            <Button size="sm" variant="ghost" onClick={onClearHighlight}>
              alle Seriennummern
            </Button>
          </Bar>
        )}
        {(error ?? serials.error) && (
          <Banner tone="error">
            <p className="font-medium">{(error ?? (serials.error as Error)).message}</p>
          </Banner>
        )}
        {warnings.length > 0 && (
          <Banner tone="warning" action={<Button size="sm" variant="ghost" onClick={() => setWarnings([])}>Schliessen</Button>}>
            <ul className="list-inside list-disc text-xs">
              {warnings.map((warning) => (
                <li key={warning}>{warning}</li>
              ))}
            </ul>
          </Banner>
        )}
        <ScrollArea>
          <Table singleLine dense>
            <TableHead>
              <tr>
                <Th className="w-10">
                  <Checkbox
                    aria-label="Alle Seriennummern der Seite markieren"
                    checked={allMarked}
                    indeterminate={someMarked && !allMarked}
                    disabled={rows.length === 0}
                    onChange={(checked) => setMarks(rows.map((row) => row.id), checked)}
                  />
                </Th>
                <Th className="w-44">Seriennummer</Th>
                <Th className="w-32">Status</Th>
                <Th className="w-20">gedruckt</Th>
                <Th>Bemerkung</Th>
              </tr>
            </TableHead>
            <tbody>
              {rows.map((row) => (
                <Tr key={row.id} tone={hit !== null && row.number === hit ? 'changed' : undefined}>
                  <Td>
                    <Checkbox aria-label={`Seriennummer ${row.number} markieren`} checked={markedIds.has(row.id)} onChange={(checked) => setMarks([row.id], checked)} />
                  </Td>
                  <Td mono>{row.number}</Td>
                  <Td>{row.stateText || serialStateText(row.state)}</Td>
                  <Td>{row.isPrinted ? 'ja' : ''}</Td>
                  <Td muted>{remarkOf(row)}</Td>
                </Tr>
              ))}
            </tbody>
          </Table>
          {selectedItemId === null && <ListMessage dense>Links einen Artikel wählen.</ListMessage>}
          {selectedItemId !== null && serials.isLoading && <ListMessage loading dense>Lädt …</ListMessage>}
          {selectedItemId !== null && !serials.isLoading && !serials.error && rows.length === 0 && <ListMessage dense>Keine Seriennummer.</ListMessage>}
        </ScrollArea>
        {serials.data !== undefined && serials.data.totalPages > 1 && selectedItemId !== null && (
          <Bar position="bottom">
            <Pager
              page={currentPage}
              totalPages={serials.data.totalPages}
              busy={serials.isFetching}
              onPrevious={() => setPage({ owner: pageOwner, page: Math.max(1, currentPage - 1) })}
              onNext={() => setPage({ owner: pageOwner, page: currentPage + 1 })}
            />
          </Bar>
        )}
      </section>
      {preview !== null && <PdfPreviewDialog preview={preview} onClose={() => setPreview(null)} />}
    </div>
  )
}
