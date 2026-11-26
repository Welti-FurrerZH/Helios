import { useQuery } from '@tanstack/react-query'
import { useDeferredValue, useEffect, useId, useRef, useState } from 'react'
import { Button, Chip, Dialog, DialogActions, Field, NumberInput, ResultItem, ResultList, ResultMessage, SearchInput, SegmentedControl, Select, TextInput } from '../../../../components/ui'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { itemApi, type ItemOption, itemOptionsQueryKey } from '../../../item/items/itemApi'
import { amortizationPriceQueryKey, feedbackApi, materialKinds, type PositionReportTask } from '../feedbackApi'
import { dateText, moneyText, parseAmount } from '../feedbackFormat'
import { materialSuffix } from './positionReportMath'

// Dialog «Neue Position erstellen» (Original: «Neue Rechnungsposition erstellen», dlgInvoiceDetail,
// PostOrderDetail.resolved.xml:270-312; Entwurf Rückmeldung 2.5, RF-08, A-Rm-10): Auftr.-Nr. (gesperrt),
// Etappe, Artikel der Arten Verkauf und Miete, Preis. Der Preis kommt aus der internen Preisliste
// (RF-04) und bleibt änderbar. Der Dialog legt nichts an: Die Zeile wird mit «Speichern» gespeichert.

/** Was der Dialog zurückgibt. */
export interface AddedPosition {
  taskId: string
  item: ItemOption
  unitPrice: number
}

interface Props {
  orderNumber: number
  tasks: readonly PositionReportTask[]
  /** Vorgabe der Etappe nach RF-08. */
  defaultTaskId: string | null
  priceSourceAvailable: boolean
  onCancel(): void
  onAdd(position: AddedPosition): void
}

type Kind = 'sale' | 'rent'

const hitCount = 20

export function AddPositionDialog({ orderNumber, tasks, defaultTaskId, priceSourceAvailable, onCancel, onAdd }: Props) {
  const uid = useId()
  const priceInput = useRef<HTMLInputElement>(null)
  const hitList = useRef<HTMLDivElement>(null)
  const [taskId, setTaskId] = useState(defaultTaskId ?? tasks[0]?.taskId ?? '')
  const [kind, setKind] = useState<Kind>('sale')
  const [text, setText] = useState('')
  const [item, setItem] = useState<ItemOption | null>(null)
  const [priceText, setPriceText] = useState('')
  const [priceTouched, setPriceTouched] = useState(false)
  const [submitted, setSubmitted] = useState(false)

  // Gesucht wird auf dem Server; die Abfrage folgt der Eingabe mit kleinem Abstand.
  const term = useDeferredValue(text.trim())
  const filter = { search: term === '' ? undefined : term, groupTypeNumber: materialKinds[kind], page: 1, pageSize: hitCount, language: 'de' as const }
  const itemsQuery = useQuery({
    queryKey: itemOptionsQueryKey(filter),
    queryFn: () => itemApi.options(filter),
    enabled: item === null,
    placeholderData: (previous) => previous,
  })
  const hits = itemsQuery.data?.items ?? []
  const moreHits = (itemsQuery.data?.totalCount ?? 0) > hits.length

  const itemId = item?.id ?? ''
  const priceQuery = useQuery({
    queryKey: amortizationPriceQueryKey(itemId),
    queryFn: () => feedbackApi.amortizationPrice(itemId),
    enabled: item !== null,
    staleTime: 60_000,
  })
  const listPrice = item === null ? undefined : priceQuery.data
  const shownPrice = priceTouched ? priceText : listPrice === undefined ? '' : moneyText(listPrice)
  const price = parseAmount(shownPrice)

  // Nach der Wahl des Artikels steht der Zeiger im Preis.
  useEffect(() => {
    if (item !== null) {
      priceInput.current?.focus()
    }
  }, [item])

  const pick = (option: ItemOption) => {
    setItem(option)
    setPriceTouched(false)
    setPriceText('')
  }

  /** Die Trefferliste gehört zur Eingabe im Suchfeld (die Abfrage folgt ihr mit kleinem Abstand). */
  const hitsSettled = term === text.trim() && !itemsQuery.isFetching
  const focusFirstHit = () => hitList.current?.querySelector('button')?.focus()

  const priceHint =
    item === null
      ? undefined
      : priceQuery.isFetching
        ? 'Der Preis wird gelesen …'
        : priceQuery.isError
          ? 'Der Preis konnte nicht gelesen werden; bitte eingeben.'
          : !priceSourceAvailable
            ? 'Die interne Preisliste ist nicht angeschlossen; bitte den Preis eingeben.'
            : listPrice === 0
              ? 'Der Artikel hat in der internen Preisliste keinen Preis.'
              : 'Preis der internen Preisliste von heute; er lässt sich ändern.'

  return (
    <Dialog title="Neue Position erstellen" size="md" onClose={onCancel}>
      <form
        noValidate
        className="flex flex-col gap-3.5"
        onSubmit={(event) => {
          event.preventDefault()
          setSubmitted(true)
          if (item !== null && taskId !== '' && price.valid && !priceQuery.isFetching) {
            onAdd({ taskId, item, unitPrice: price.value ?? 0 })
          }
        }}
      >
        <div className="grid grid-cols-2 gap-x-4">
          <Field label="Auftr.-Nr." htmlFor={`${uid}-order`} layout="stacked">
            <TextInput id={`${uid}-order`} className="tabular-nums" readOnly tabIndex={-1} value={formatOrderNumber(orderNumber)} />
          </Field>
          <Field label="Etappe" htmlFor={`${uid}-task`} layout="stacked" required error={submitted && taskId === '' ? 'Bitte eine Etappe wählen.' : undefined}>
            <Select id={`${uid}-task`} aria-required="true" value={taskId} onChange={(event) => setTaskId(event.target.value)}>
              {tasks.map((task) => (
                <option key={task.taskId} value={task.taskId}>
                  {`M${task.taskNumber}${task.dateFrom === null ? '' : ` – ${dateText(task.dateFrom)}`}`}
                </option>
              ))}
            </Select>
          </Field>
        </div>

        <Field label="Artikel" htmlFor={`${uid}-item`} layout="stacked" required error={submitted && item === null ? 'Bitte einen Artikel wählen.' : undefined}>
          {item === null ? (
            <>
              <div className="flex items-center gap-2">
                <SegmentedControl<Kind>
                  aria-label="Art des Artikels"
                  className="shrink-0"
                  value={kind}
                  onChange={setKind}
                  items={[
                    { value: 'sale', label: 'Verkauf' },
                    { value: 'rent', label: 'Miete' },
                  ]}
                />
                <SearchInput
                  id={`${uid}-item`}
                  type="text"
                  autoFocus
                  autoComplete="off"
                  className="min-w-0 flex-1"
                  placeholder="Suchen (Artikelnummer, Bezeichnung)"
                  value={text}
                  onChange={(event) => setText(event.target.value)}
                  onKeyDown={(event) => {
                    // Enter übernimmt den einzigen Treffer; bei mehreren geht der Zeiger in die Liste (auch Pfeil ab).
                    if (event.key === 'Enter') {
                      event.preventDefault()
                      const only = hitsSettled && hits.length === 1 ? hits[0] : undefined
                      if (only !== undefined) {
                        pick(only)
                      } else if (hitsSettled) {
                        focusFirstHit()
                      }
                    } else if (event.key === 'ArrowDown') {
                      event.preventDefault()
                      focusFirstHit()
                    }
                  }}
                />
              </div>
              <div ref={hitList}>
                <ResultList className="max-h-56">
                  {itemsQuery.isFetching && hits.length === 0 && <ResultMessage>Sucht …</ResultMessage>}
                  {itemsQuery.error && <ResultMessage tone="error">{(itemsQuery.error as Error).message}</ResultMessage>}
                  {!itemsQuery.isFetching && !itemsQuery.error && hits.length === 0 && <ResultMessage>Kein Artikel gefunden.</ResultMessage>}
                  {hits.map((option) => (
                    <ResultItem key={option.id} detail={option.name} onClick={() => pick(option)}>
                      <span className="tabular-nums">{option.number}</span>
                    </ResultItem>
                  ))}
                  {moreHits && <ResultMessage>Weitere Treffer: bitte die Suche eingrenzen.</ResultMessage>}
                </ResultList>
              </div>
            </>
          ) : (
            <Chip removeLabel={`Artikel «${item.number} ${item.name}» entfernen`} onRemove={() => setItem(null)}>
              <span className="tabular-nums">{item.number}</span> {item.name} {materialSuffix(item.groupTypeNumber)}
            </Chip>
          )}
        </Field>

        <Field
          label="Preis"
          htmlFor={`${uid}-price`}
          layout="stacked"
          error={!price.valid ? 'Zahl von 0 bis 99\'999\'999.99 mit höchstens zwei Nachkommastellen.' : undefined}
          hint={priceHint}
        >
          <NumberInput
            id={`${uid}-price`}
            ref={priceInput}
            className="w-32"
            invalid={!price.valid}
            disabled={item === null}
            value={shownPrice}
            onChange={(event) => {
              setPriceTouched(true)
              setPriceText(event.target.value)
            }}
          />
        </Field>

        <DialogActions>
          <Button onClick={onCancel}>Abbrechen</Button>
          <Button type="submit" variant="primary" icon="plus" disabled={priceQuery.isFetching}>
            Hinzufügen
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
