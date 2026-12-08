import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { Banner, Button, Checkbox, Dialog, DialogActions, ListMessage, Pager, SearchInput, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { formatQuantity, goodCaption, labelText, messageOf, storageLimits } from '../shared/storageFormat'
import { customerStorageApi, storageSelectableQueryKey, type SelectableGood } from './customerStorageApi'

// Dialog «Auswahl» des Reiters «Güter» (Original Auswahl `selGoods`; Entwurf Kundenlager 5.4, R-KL-20): die
// Güter des Kunden des Auftrags, die nicht an Lager sind und eine Menge haben, mit Häkchen; gesucht und
// geblättert wird auf dem Server. «Ok» stellt die angehakten Güter als «neu» in die Gütertabelle; eingelagert
// werden sie erst mit «Speichern».

/** Verzögerung nach dem letzten Tastendruck, bis gesucht wird. */
const typingDelayMs = 300

interface Props {
  orderId: string
  customerName: string
  /** Güter, die schon als «neu» in der Tabelle stehen. */
  alreadyChosen: ReadonlySet<string>
  onCancel: () => void
  onConfirm: (goods: SelectableGood[]) => void
}

export function GoodsSelectionDialog({ orderId, customerName, alreadyChosen, onCancel, onConfirm }: Props) {
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const [page, setPage] = useState(1)
  const [checked, setChecked] = useState<Map<string, SelectableGood>>(new Map())
  const timer = useRef<number | undefined>(undefined)
  useEffect(() => () => window.clearTimeout(timer.current), [])

  const result = useQuery({
    queryKey: storageSelectableQueryKey(orderId, term, page),
    queryFn: () => customerStorageApi.selectableGoods(orderId, term, page),
    placeholderData: keepPreviousData,
  })
  const data = result.data
  const rows = data?.items ?? []
  const selectable = rows.filter((row) => !alreadyChosen.has(row.id))
  const checkedOnPage = selectable.filter((row) => checked.has(row.id)).length

  const search = (value: string) => {
    window.clearTimeout(timer.current)
    setTerm(value.trim())
    setPage(1)
  }

  const toggle = (good: SelectableGood, on: boolean) =>
    setChecked((current) => {
      const next = new Map(current)
      if (on) {
        next.set(good.id, good)
      } else {
        next.delete(good.id)
      }
      return next
    })

  const togglePage = (on: boolean) =>
    setChecked((current) => {
      const next = new Map(current)
      for (const good of selectable) {
        if (on) {
          next.set(good.id, good)
        } else {
          next.delete(good.id)
        }
      }
      return next
    })

  const tooMany = checked.size > storageLimits.maxNewGoods

  return (
    <Dialog title="Auswahl Güter" size="lg" onClose={onCancel}>
      <p className="truncate text-ink-muted" title={customerName}>
        {`Güter von ${customerName || 'Kunde des Auftrags'}, die nicht an Lager sind.`}
      </p>
      <div className="flex items-center gap-3">
        <SearchInput
          type="search"
          aria-label="Güter suchen"
          placeholder="Etiketten-Nr., Beschreibung oder Eigentümer"
          className="w-80"
          maxLength={storageLimits.searchText}
          autoFocus
          value={text}
          onChange={(event) => {
            const value = event.target.value
            setText(value)
            window.clearTimeout(timer.current)
            timer.current = window.setTimeout(() => search(value), typingDelayMs)
          }}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
              event.preventDefault()
              search(text)
            }
          }}
        />
        <span className="text-xs text-ink-muted tabular-nums" role="status">
          {data === undefined ? '' : `${data.totalCount} Güter, ${checked.size} angehakt`}
        </span>
        {data !== undefined && data.totalPages > 1 && (
          <Pager
            className="ml-auto"
            page={page}
            totalPages={data.totalPages}
            busy={result.isFetching}
            onPrevious={() => setPage(Math.max(1, page - 1))}
            onNext={() => setPage(Math.min(data.totalPages, page + 1))}
          />
        )}
      </div>
      {result.error && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{messageOf(result.error)}</p>
        </Banner>
      )}
      <div className="max-h-[50vh] min-h-40 overflow-auto rounded-control border border-line">
        <Table dense singleLine>
          <TableHead>
            <tr>
              <Th className="w-9">
                <Checkbox
                  aria-label="Alle Güter dieser Seite anhaken"
                  checked={selectable.length > 0 && checkedOnPage === selectable.length}
                  indeterminate={checkedOnPage > 0 && checkedOnPage < selectable.length}
                  disabled={selectable.length === 0}
                  onChange={togglePage}
                />
              </Th>
              <Th numeric className="w-16">
                Nr.
              </Th>
              <Th numeric className="w-24">
                Etiketten-Nr.
              </Th>
              <Th>Beschreibung</Th>
              <Th className="w-40">Eigentümer</Th>
              <Th numeric className="w-20">
                Menge
              </Th>
              <Th numeric className="w-28">
                Nettogewicht
              </Th>
            </tr>
          </TableHead>
          <tbody>
            {rows.map((row) => {
              const taken = alreadyChosen.has(row.id)
              const isChecked = taken || checked.has(row.id)
              return (
                <Tr
                  key={row.id}
                  selected={!taken && isChecked}
                  muted={taken}
                  focusable={!taken}
                  onClick={taken ? undefined : () => toggle(row, !isChecked)}
                  title={taken ? 'Steht schon in der Gütertabelle.' : undefined}
                >
                  <Td>
                    <Checkbox
                      aria-label={`${goodCaption(row)} anhaken`}
                      checked={isChecked}
                      disabled={taken}
                      onClick={(event) => event.stopPropagation()}
                      onChange={(on) => toggle(row, on)}
                    />
                  </Td>
                  <Td numeric>{row.uniqueNumber}</Td>
                  <Td numeric>{labelText(row.labelNumber)}</Td>
                  <Td>{row.description}</Td>
                  <Td>{row.owner}</Td>
                  <Td numeric>{formatQuantity(row.quantity)}</Td>
                  <Td numeric>{formatQuantity(row.netWeight)}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {result.isLoading && (
          <ListMessage dense loading>
            Lädt …
          </ListMessage>
        )}
        {!result.isLoading && !result.error && rows.length === 0 && (
          <ListMessage dense>{term === '' ? 'Der Kunde hat keine Güter mit Menge, die nicht an Lager sind.' : 'Kein Gut passt zur Suche.'}</ListMessage>
        )}
      </div>
      {tooMany && (
        <Banner tone="warning" role="status" card>
          <p className="font-medium">{`Höchstens ${storageLimits.maxNewGoods} Güter auf einmal; angehakt sind ${checked.size}.`}</p>
        </Banner>
      )}
      <DialogActions>
        <Button onClick={onCancel}>Abbrechen</Button>
        <Button variant="primary" disabled={checked.size === 0 || tooMany} onClick={() => onConfirm([...checked.values()])}>
          Ok
        </Button>
      </DialogActions>
    </Dialog>
  )
}
