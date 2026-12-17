import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Fragment, type KeyboardEvent, useState } from 'react'
import {
  Banner,
  BannerAction,
  Button,
  Checkbox,
  FieldHint,
  Label,
  ListMessage,
  NumberInput,
  RowHeader,
  SearchInput,
  TabBar,
  TabButton,
  Table,
  TableHead,
  Td,
  Th,
  Tr,
} from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import { useAuth } from '../../../auth/authContext'
import { currencyApi, currencyOptionsQueryKey } from '../../../finance/currencies/currencyApi'
import { toApiError } from '../../../quotation/offers/offerDrafts'
import { formatAmount, parseNumber } from '../../../quotation/offers/positions/offerPositionApi'
import { type PositionTabExtension, positionTabs as positionTabExtensions } from '../extensions'
import { orderApi, orderLimits, orderTotalsQueryKey } from '../orderApi'
import { ItemPicker } from './ItemPicker'
import { feeGroupType, isInTab, type OrderPosition, orderPositionsQueryKey, orderTaskApi, type PositionInput, type PositionTab, positionTabs } from './orderTaskApi'

// Positionen der gewählten Etappe (Unterreiter «Details/Adressen», Order.resolved.xml:2031-2118):
// sechs Listen je Art mit Anzahl im Titel, Leiste «Auswahl», «Fremdwährung», «Rabatt (%)» mit
// «berechnen», Suche mit «Finde Nächstes». Jede Zeile wird beim Verlassen (oder mit Enter) sofort
// gespeichert; der Server rechnet Zeile und Summen (Entwurf 5.3). «Bestand» folgt mit dem Lager (R-29).

interface Props {
  orderId: string
  taskId: string
  language: string
  /** Gespeicherte Fremdwährung des Auftrags; `null` = Hauswährung. */
  currencyId: string | null
  /** Gespeicherter Gesamtrabatt des Kopfs (R-03, R-07). */
  headerDiscount: number
  /** Kein Recht, Auftrag gesperrt oder Etappe nicht bearbeitbar. */
  readOnly: boolean
  /** Positionen haben sich geändert: Summen und Liste der Etappen neu lesen. */
  onChanged: () => void
}

/** Eingaben einer Zeile, solange sie nicht gespeichert sind, mit der Versionsmarke, auf der sie beruhen. */
interface RowDraft {
  version: number
  quantity: string
  factor: string
  unitPrice: string
  unitPriceForeign: string
  /** Der Preis in Fremdwährung wurde eingegeben: er bestimmt den Preis (R-17). */
  foreignEdited: boolean
  discountPercent: string
}

const noPositions: OrderPosition[] = []

const noExtensions: PositionTabExtension[] = []

/** Unterreiter anderer Pakete, die bei dieser Etappe erscheinen (z. B. «Möbel» des WMS); ein Fehler gilt als «nein». */
async function shownExtensions(orderId: string, taskId: string): Promise<PositionTabExtension[]> {
  const checked = await Promise.all(
    positionTabExtensions.map(async (entry) => {
      try {
        return (await entry.appliesTo(orderId, taskId)) ? entry : null
      } catch {
        return null
      }
    }),
  )
  return checked.filter((entry): entry is PositionTabExtension => entry !== null)
}

const draftOf = (position: OrderPosition): RowDraft => ({
  version: position.version,
  quantity: String(position.quantity),
  factor: String(position.factor),
  unitPrice: position.unitPrice.toFixed(2),
  unitPriceForeign: position.unitPriceForeign.toFixed(2),
  foreignEdited: false,
  discountPercent: String(position.discountPercent),
})

/** Warum der Rabatt einer Zeile nicht eingegeben werden kann; `null`, wenn er es kann (R-03). */
function discountLock(position: OrderPosition, headerDiscount: number): string | null {
  if (position.groupTypeNumber === feeGroupType) {
    return 'Gebühren haben keinen Rabatt der Zeile.'
  }
  if (!position.isDiscountAllowed) {
    return 'Der Artikel ist nicht rabattberechtigt.'
  }
  return headerDiscount !== 0 ? `Es gilt der Gesamtrabatt von ${headerDiscount} %.` : null
}

export function PositionGrid({ orderId, taskId, language, currencyId, headerDiscount, readOnly, onChanged }: Props) {
  const queryClient = useQueryClient()
  const { session } = useAuth()
  const positionsQuery = useQuery({ queryKey: orderPositionsQueryKey(orderId, taskId), queryFn: () => orderTaskApi.positions(orderId, taskId) })
  const currenciesQuery = useQuery({ queryKey: currencyOptionsQueryKey, queryFn: currencyApi.options, staleTime: 5 * 60_000 })

  const [tabKey, setTabKey] = useState<string>(positionTabs[0]?.key ?? 'service')
  const [showForeign, setShowForeign] = useState(false)
  const [drafts, setDrafts] = useState<Record<string, RowDraft>>({})
  const [pickerOpen, setPickerOpen] = useState(false)
  const [discountText, setDiscountText] = useState('0')
  const [search, setSearch] = useState('')
  const [foundId, setFoundId] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [error, setError] = useState<ApiError | null>(null)

  // Ob Artikel und Preise angeschlossen sind, sagt die Summenabfrage (dieselbe wie im Kopf).
  const totalsQuery = useQuery({ queryKey: orderTotalsQueryKey(orderId), queryFn: () => orderApi.totals(orderId) })
  const catalogMissing = totalsQuery.data?.isItemCatalogAvailable === false

  // Unterreiter anderer Pakete stehen nach «Dienstleistung» (extensions.ts, `positionTabs`).
  const extensionQuery = useQuery({
    queryKey: ['order', 'positionTabExtensions', orderId, taskId],
    queryFn: () => shownExtensions(orderId, taskId),
    enabled: positionTabExtensions.length > 0,
    staleTime: 5 * 60_000,
  })
  const extensionTabs = extensionQuery.data ?? noExtensions
  const extension = extensionTabs.find((entry) => entry.key === tabKey) ?? null

  const positions = positionsQuery.data ?? noPositions
  const countOf = (tab: PositionTab) => positions.filter((position) => isInTab(position, tab)).length
  const tabs = positionTabs.filter((tab) => tab.groupTypeNumber !== null || countOf(tab) > 0)
  const tab = tabs.find((entry) => entry.key === tabKey) ?? tabs[0] ?? positionTabs[0]!
  const rows = positions.filter((position) => isInTab(position, tab))

  const hasForeign = currencyId !== null
  const foreignVisible = hasForeign && showForeign
  const currencies = currenciesQuery.data ?? []
  const foreignCode = currencies.find((currency) => currency.id === currencyId)?.isoCode || 'FW'
  const homeCode = (currencies.find((currency) => currency.id === session?.currencyId) ?? currencies.find((currency) => currency.isBaseCurrency))?.isoCode || 'CHF'
  const canEdit = !readOnly && tab.groupTypeNumber !== null

  const changed = () => {
    setError(null)
    setMessage(null)
    void queryClient.invalidateQueries({ queryKey: orderPositionsQueryKey(orderId, taskId) })
    void queryClient.invalidateQueries({ queryKey: orderTotalsQueryKey(orderId) })
    onChanged()
  }
  const failed = (failure: unknown) => setError(toApiError(failure))

  const add = useMutation({
    mutationFn: (itemIds: string[]) =>
      orderTaskApi.addPositions(
        orderId,
        taskId,
        itemIds.map((itemId) => ({ itemId, quantity: null, unitPrice: null })),
      ),
    onSuccess: (result) => {
      setPickerOpen(false)
      changed()
      const parts: string[] = []
      if (result.skippedItemIds.length > 0) {
        parts.push(`${result.skippedItemIds.length} Artikel standen in dieser Bestellung schon und wurden übergangen.`)
      }
      if (result.itemIdsWithoutPrice.length > 0) {
        parts.push(`${result.itemIdsWithoutPrice.length} Artikel haben in der Preisliste keinen Preis; ihr Preis ist 0.`)
      }
      setNotice(parts.length > 0 ? parts.join(' ') : null)
    },
    onError: failed,
  })

  const update = useMutation({
    mutationFn: (job: { position: OrderPosition; draft: RowDraft; input: PositionInput }) => orderTaskApi.updatePosition(orderId, job.position.id, job.input),
    onSuccess: (_result, job) => {
      setDrafts((current) => {
        const next = { ...current }
        // Nur verwerfen, wenn seit dem Senden nichts mehr eingegeben wurde.
        if (next[job.position.id] === job.draft) {
          delete next[job.position.id]
        }
        return next
      })
      changed()
    },
    onError: failed,
  })

  const remove = useMutation({
    mutationFn: (position: OrderPosition) => orderTaskApi.removePosition(orderId, position.id, position.version),
    onSuccess: (_result, position) => {
      setDrafts((current) => {
        const next = { ...current }
        delete next[position.id]
        return next
      })
      changed()
    },
    onError: failed,
  })

  const applyDiscount = useMutation({
    mutationFn: (job: { groupTypeNumber: number; percent: number }) => orderTaskApi.applyGroupDiscount(orderId, taskId, job.groupTypeNumber, job.percent),
    onSuccess: changed,
    onError: failed,
  })

  const busy = add.isPending || update.isPending || remove.isPending || applyDiscount.isPending

  const reload = () => {
    setDrafts({})
    setError(null)
    setMessage(null)
    void positionsQuery.refetch()
  }

  // ---- Zeilen ändern -------------------------------------------------------------------------

  const draftFor = (position: OrderPosition): RowDraft => drafts[position.id] ?? draftOf(position)

  const edit = (position: OrderPosition, change: Partial<RowDraft>) =>
    setDrafts((current) => ({ ...current, [position.id]: { ...(current[position.id] ?? draftOf(position)), ...change } }))

  const discard = (position: OrderPosition) =>
    setDrafts((current) => {
      const next = { ...current }
      delete next[position.id]
      return next
    })

  /** Prüft und speichert die Eingaben einer Zeile; ohne Änderung geschieht nichts. */
  const commit = (position: OrderPosition) => {
    const draft = drafts[position.id]
    if (draft === undefined || update.isPending) {
      return
    }
    const quantity = parseNumber(draft.quantity)
    const factor = parseNumber(draft.factor)
    const unitPrice = parseNumber(draft.unitPrice)
    const unitPriceForeign = draft.foreignEdited ? parseNumber(draft.unitPriceForeign) : null
    const discountPercent = parseNumber(draft.discountPercent)
    const label = position.itemNumber || position.itemName
    if (quantity === null || factor === null || unitPrice === null || discountPercent === null || (draft.foreignEdited && unitPriceForeign === null)) {
      setMessage(`${label}: Bitte Zahlen mit höchstens zwei Nachkommastellen eingeben.`)
      return
    }
    if (Math.abs(quantity) > orderLimits.quantityMax || Math.abs(factor) > orderLimits.quantityMax || Math.abs(unitPrice) > orderLimits.moneyMax) {
      setMessage(`${label}: Die Zahl ist zu gross.`)
      return
    }
    if (discountPercent < 0 || discountPercent > 100) {
      setMessage(`${label}: Der Rabatt muss zwischen 0 und 100 % liegen.`)
      return
    }
    const unchanged =
      quantity === position.quantity && factor === position.factor && unitPrice === position.unitPrice && !draft.foreignEdited && discountPercent === position.discountPercent
    if (unchanged) {
      discard(position)
      return
    }
    setMessage(null)
    update.mutate({ position, draft, input: { version: draft.version, quantity, factor, unitPrice, unitPriceForeign, discountPercent } })
  }

  const onRowKeyDown = (position: OrderPosition) => (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'Enter') {
      event.preventDefault()
      commit(position)
    } else if (event.key === 'Escape') {
      event.preventDefault()
      discard(position)
    }
  }

  const onRemove = (position: OrderPosition) => {
    if (window.confirm(`Soll die Position «${position.itemNumber} ${position.itemName}» gelöscht werden?`)) {
      remove.mutate(position)
    }
  }

  // ---- Leiste ----------------------------------------------------------------------------------

  const onCalculateDiscount = () => {
    const percent = parseNumber(discountText)
    if (percent === null || percent < 0 || percent > 100) {
      setMessage('Der Rabatt muss zwischen 0 und 100 % liegen und darf höchstens zwei Nachkommastellen haben.')
      return
    }
    if (tab.groupTypeNumber !== null) {
      setMessage(null)
      applyDiscount.mutate({ groupTypeNumber: tab.groupTypeNumber, percent })
    }
  }

  const onFindNext = () => {
    const text = search.trim().toLowerCase()
    if (text === '' || rows.length === 0) {
      setFoundId(null)
      return
    }
    const start = foundId === null ? -1 : rows.findIndex((position) => position.id === foundId)
    for (let step = 1; step <= rows.length; step++) {
      const candidate = rows[(start + step) % rows.length]
      if (candidate !== undefined && (candidate.itemNumber.toLowerCase().includes(text) || candidate.itemName.toLowerCase().includes(text))) {
        setFoundId(candidate.id)
        document.getElementById(`order-position-${candidate.id}`)?.scrollIntoView({ block: 'nearest' })
        return
      }
    }
    setFoundId(null)
    setMessage(`Keine Position mit «${search.trim()}» in «${tab.label}».`)
  }

  // ---- Ausgabe ----------------------------------------------------------------------------------

  const presentItemIds = new Set(rows.map((position) => position.itemId))
  const columnCount =
    4 + (tab.factor !== null ? 1 : 0) + (tab.hasDiscount ? 1 : 0) + (foreignVisible ? 2 : 0) + (tab.hasDelivered ? 1 : 0) + (canEdit ? 1 : 0)
  const groups: { label: string | null; items: OrderPosition[] }[] =
    tab.key === 'rent' && rows.some((position) => position.isWarehouseRent)
      ? [
          { label: 'Miete', items: rows.filter((position) => !position.isWarehouseRent) },
          { label: 'Lagermiete', items: rows.filter((position) => position.isWarehouseRent) },
        ]
      : [{ label: null, items: rows }]

  const numberCell = (position: OrderPosition, key: 'quantity' | 'factor' | 'unitPrice' | 'unitPriceForeign' | 'discountPercent', label: string, lock: string | null = null) => {
    const draft = draftFor(position)
    return (
      <Td numeric>
        <NumberInput
          aria-label={`${label} ${position.itemNumber}`}
          className="w-20"
          title={lock ?? undefined}
          disabled={!canEdit || busy || lock !== null}
          value={draft[key]}
          onChange={(event) =>
            edit(position, key === 'unitPriceForeign' ? { unitPriceForeign: event.target.value, foreignEdited: true } : ({ [key]: event.target.value } as Partial<RowDraft>))
          }
          onKeyDown={onRowKeyDown(position)}
        />
      </Td>
    )
  }

  const row = (position: OrderPosition) => {
    const lock = discountLock(position, headerDiscount)
    // R-01: Stunden bzw. Periode zählen nicht bei Artikeln mit Pauschalpreis.
    const factorLock = position.isFlatPrice ? 'Ohne Wirkung: Der Artikel trägt «Pauschalpreis».' : null
    return (
      <Tr
        key={position.id}
        id={`order-position-${position.id}`}
        plain
        selected={foundId === position.id}
        tone={drafts[position.id] !== undefined ? 'changed' : undefined}
        onBlur={(event) => {
          if (!event.currentTarget.contains(event.relatedTarget as Node | null)) {
            commit(position)
          }
        }}
      >
        <Td>
          <span className="tabular-nums">{position.itemNumber}</span> {position.itemName}
        </Td>
        {tab.factor === 'hoursBefore' && numberCell(position, 'factor', 'Stunden', factorLock)}
        {numberCell(position, 'quantity', 'Menge')}
        {tab.factor === 'periodAfter' && numberCell(position, 'factor', 'Periode', factorLock)}
        {numberCell(position, 'unitPrice', 'Preis')}
        {foreignVisible && numberCell(position, 'unitPriceForeign', `Preis ${foreignCode}`)}
        {tab.hasDiscount && numberCell(position, 'discountPercent', 'Rabatt', lock)}
        <Td numeric>{formatAmount(position.totalAmount)}</Td>
        {foreignVisible && <Td numeric>{formatAmount(position.totalAmountForeign)}</Td>}
        {tab.hasDelivered && <Td numeric>{position.deliveredQuantity}</Td>}
        {canEdit && (
          <Td className="text-right">
            <Button
              size="sm"
              variant="ghost-danger"
              icon="trash"
              aria-label={`Position ${position.itemNumber} löschen`}
              title="Position löschen"
              disabled={busy}
              onClick={() => onRemove(position)}
            />
          </Td>
        )}
      </Tr>
    )
  }

  const shownError = error ?? (positionsQuery.error as Error | null)

  const currentTab = extension?.key ?? tab.key
  const tabBar = (
    <TabBar>
      {tabs.map((entry) => (
        <Fragment key={entry.key}>
          <TabButton tab={entry.key} current={currentTab} onSelect={setTabKey}>
            {`${entry.label} (${countOf(entry)})`}
          </TabButton>
          {entry.key === 'service' &&
            extensionTabs.map((added) => (
              <TabButton key={added.key} tab={added.key} current={currentTab} onSelect={setTabKey}>
                {added.title}
              </TabButton>
            ))}
        </Fragment>
      ))}
    </TabBar>
  )

  if (extension !== null) {
    return (
      <section aria-label="Positionen" className="min-w-0">
        {tabBar}
        {extension.component({ orderId, taskId, readOnly, onChanged })}
      </section>
    )
  }

  return (
    <section aria-label="Positionen" className="min-w-0">
      {tabBar}

      <div className="flex flex-wrap items-center gap-x-3 gap-y-2 py-2">
        <Button
          size="sm"
          icon="plus"
          disabled={!canEdit || busy || catalogMissing}
          title={catalogMissing ? 'Die Artikel sind noch nicht angeschlossen.' : `Artikel der Art «${tab.label}» wählen`}
          onClick={() => setPickerOpen(true)}
        >
          Auswahl
        </Button>
        <Checkbox
          label="Fremdwährung"
          checked={foreignVisible}
          disabled={!hasForeign}
          title={hasForeign ? 'Preise und Beträge in Fremdwährung zeigen' : 'Der Auftrag hat keine Fremdwährung.'}
          onChange={setShowForeign}
        />
        {tab.hasDiscount && (
          <span className="flex items-center gap-1.5">
            <Label htmlFor={`order-positions-discount-${taskId}`}>Rabatt (%)</Label>
            <NumberInput
              id={`order-positions-discount-${taskId}`}
              className="w-16"
              disabled={!canEdit || busy}
              value={discountText}
              onChange={(event) => setDiscountText(event.target.value)}
              onKeyDown={(event) => {
                if (event.key === 'Enter') {
                  event.preventDefault()
                  onCalculateDiscount()
                }
              }}
            />
            <Button size="sm" disabled={!canEdit || busy || rows.length === 0} title="Rabatt für alle Positionen dieser Art setzen" onClick={onCalculateDiscount}>
              berechnen
            </Button>
          </span>
        )}
        <span className="ml-auto flex items-center gap-1.5">
          <SearchInput
            className="w-44"
            aria-label="In den Positionen suchen"
            value={search}
            onChange={(event) => {
              setSearch(event.target.value)
              setFoundId(null)
            }}
            onKeyDown={(event) => {
              if (event.key === 'Enter') {
                event.preventDefault()
                onFindNext()
              }
            }}
          />
          <Button size="sm" icon="search" aria-label="Finde Nächstes" title="Finde Nächstes" onClick={onFindNext} />
        </span>
      </div>

      {headerDiscount !== 0 && tab.hasDiscount && (
        <FieldHint className="mt-0 mb-2">Es gilt der Gesamtrabatt von {headerDiscount} % für alle rabattberechtigten Positionen.</FieldHint>
      )}

      {(message ?? shownError) && (
        <Banner tone="error" role="alert" card className="mb-2">
          <p className="font-medium">{message ?? shownError?.message}</p>
          {message === null && error !== null && error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {message === null && error?.isConflict && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
        </Banner>
      )}

      {notice !== null && (
        <Banner tone="info" role="status" card className="mb-2" action={<BannerAction onClick={() => setNotice(null)}>Schliessen</BannerAction>}>
          <p>{notice}</p>
        </Banner>
      )}

      <div className="overflow-x-auto">
        <Table dense singleLine className="min-w-[44rem]">
          <TableHead sticky={false}>
            <tr>
              <Th>Artikel</Th>
              {tab.factor === 'hoursBefore' && (
                <Th numeric className="w-24">
                  Stunden
                </Th>
              )}
              <Th numeric className="w-24">
                Menge
              </Th>
              {tab.factor === 'periodAfter' && (
                <Th numeric className="w-24">
                  Periode
                </Th>
              )}
              <Th numeric className="w-24">
                Preis {foreignVisible ? homeCode : ''}
              </Th>
              {foreignVisible && (
                <Th numeric className="w-24">
                  Preis {foreignCode}
                </Th>
              )}
              {tab.hasDiscount && (
                <Th numeric className="w-24">
                  Rabatt
                </Th>
              )}
              <Th numeric className="w-28">
                Gesamt {foreignVisible ? homeCode : ''}
              </Th>
              {foreignVisible && (
                <Th numeric className="w-28">
                  Gesamt {foreignCode}
                </Th>
              )}
              {tab.hasDelivered && (
                <Th numeric className="w-28">
                  Liefermenge
                </Th>
              )}
              {canEdit && (
                <Th className="w-12">
                  <span className="sr-only">Löschen</span>
                </Th>
              )}
            </tr>
          </TableHead>
          <tbody>
            {groups.map((group) => (
              <Fragment key={group.label ?? 'all'}>
                {group.label !== null && group.items.length > 0 && (
                  <Tr group>
                    <RowHeader group colSpan={columnCount}>
                      {group.label}
                    </RowHeader>
                  </Tr>
                )}
                {group.items.map(row)}
              </Fragment>
            ))}
          </tbody>
        </Table>
        {positionsQuery.isLoading && (
          <ListMessage loading dense>
            Lädt …
          </ListMessage>
        )}
        {!positionsQuery.isLoading && !positionsQuery.error && rows.length === 0 && <ListMessage dense>Keine Position dieser Art in dieser Bestellung.</ListMessage>}
      </div>
      {tab.groupTypeNumber === null && rows.length > 0 && (
        <FieldHint>Positionen aus dem Altsystem, deren Artikel zu keiner der sechs Arten gehört; sie lassen sich nur lesen.</FieldHint>
      )}

      {pickerOpen && tab.groupTypeNumber !== null && (
        <ItemPicker tab={tab} language={language} presentItemIds={presentItemIds} busy={add.isPending} onCancel={() => setPickerOpen(false)} onConfirm={(itemIds) => add.mutate(itemIds)} />
      )}
    </section>
  )
}
