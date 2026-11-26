import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Banner, Button, Checkbox, Dialog, DialogActions, ListMessage, Pager, SearchInput, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { itemApi, type ItemLanguage, itemLanguages, itemOptionsQueryKey, type ItemOption } from '../../../item/items/itemApi'
import { positionLimits, type PositionTab } from './offerPositionApi'

// Artikelauswahl je Art (Original: Dialoge `selQuotationDetail1…7`, `CTX:1253-1306`): mehrere
// Artikel ankreuzen und übernehmen. Gezeigt werden nur aktive Artikel der Art ohne Hilfsartikel,
// mit Bezeichnung in der Sprache der Offerte (Entwurf 4.1). Artikel, die in der Etappe schon
// stehen, sind angekreuzt und gesperrt: Das Original legt sie nicht doppelt an.

interface Props {
  tab: PositionTab
  language: string
  /** Artikel, die in der Etappe mit dieser Art schon stehen. */
  presentItemIds: ReadonlySet<string>
  busy: boolean
  onCancel(): void
  onConfirm(itemIds: string[]): void
}

const pageSize = 50

const asItemLanguage = (language: string): ItemLanguage =>
  (itemLanguages as readonly string[]).includes(language) ? (language as ItemLanguage) : 'de'

export function OfferItemPicker({ tab, language, presentItemIds, busy, onCancel, onConfirm }: Props) {
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [chosen, setChosen] = useState<Map<string, ItemOption>>(() => new Map())

  const filter = {
    search: search.trim() === '' ? undefined : search.trim(),
    groupTypeNumber: tab.groupTypeNumber ?? undefined,
    page,
    pageSize,
    language: asItemLanguage(language),
  }
  const { data, isLoading, isFetching, error } = useQuery({
    queryKey: itemOptionsQueryKey(filter),
    queryFn: () => itemApi.options(filter),
    placeholderData: (previous) => previous,
  })
  const items = data?.items ?? []

  const toggle = (item: ItemOption, checked: boolean) =>
    setChosen((current) => {
      const next = new Map(current)
      if (checked) {
        next.set(item.id, item)
      } else {
        next.delete(item.id)
      }
      return next
    })

  const tooMany = chosen.size > positionLimits.maxItemsPerCall

  return (
    <Dialog title={tab.label} size="lg" dismissible={!busy} onClose={onCancel}>
      <form
        className="flex flex-col gap-3"
        onSubmit={(event) => {
          event.preventDefault()
          if (chosen.size > 0 && !tooMany) {
            onConfirm([...chosen.keys()])
          }
        }}
      >
        <SearchInput
          type="search"
          autoFocus
          aria-label="Artikel suchen"
          placeholder="Suchen (Artikelnummer, Bezeichnung)"
          value={search}
          onChange={(event) => {
            setSearch(event.target.value)
            setPage(1)
          }}
        />
        {error && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{(error as Error).message}</p>
          </Banner>
        )}
        <div className="max-h-[50vh] overflow-y-auto">
          <Table dense>
            <TableHead>
              <tr>
                <Th className="w-10">
                  <span className="sr-only">Wählen</span>
                </Th>
                <Th className="w-32">Artikelnr.</Th>
                <Th>Bezeichnung</Th>
              </tr>
            </TableHead>
            <tbody>
              {items.map((item) => {
                const present = presentItemIds.has(item.id)
                const checked = present || chosen.has(item.id)
                return (
                  <Tr key={item.id} plain muted={present}>
                    <Td>
                      <Checkbox
                        aria-label={`${item.number} wählen`}
                        checked={checked}
                        disabled={present || busy}
                        title={present ? 'Steht in dieser Etappe schon.' : undefined}
                        onChange={(value) => toggle(item, value)}
                      />
                    </Td>
                    <Td className="tabular-nums">{item.number}</Td>
                    <Td>{item.name}</Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {isLoading && (
            <ListMessage loading dense>
              Lädt …
            </ListMessage>
          )}
          {!isLoading && !error && items.length === 0 && <ListMessage dense>Kein Artikel dieser Art gefunden.</ListMessage>}
        </div>
        <div className="flex items-center gap-3 text-xs text-ink-subtle">
          <span>{chosen.size === 1 ? '1 Artikel gewählt' : `${chosen.size} Artikel gewählt`}</span>
          {tooMany && <span className="text-danger">Höchstens {positionLimits.maxItemsPerCall} Artikel in einem Zug.</span>}
          <Pager
            className="ml-auto"
            page={data?.page ?? page}
            totalPages={data?.totalPages ?? 1}
            busy={isFetching}
            onPrevious={() => setPage((current) => Math.max(1, current - 1))}
            onNext={() => setPage((current) => current + 1)}
          />
        </div>
        <DialogActions>
          <Button onClick={onCancel} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={busy || chosen.size === 0 || tooMany}>
            {busy ? 'Übernimmt …' : 'Übernehmen'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
