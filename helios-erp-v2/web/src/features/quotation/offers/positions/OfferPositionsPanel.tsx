import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Fragment, type KeyboardEvent, useEffect, useRef, useState } from 'react'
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
  Section,
  TabBar,
  TabButton,
  Table,
  TableHead,
  Td,
  Th,
  Tr,
} from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { currencyApi, currencyOptionsQueryKey } from '../../../finance/currencies/currencyApi'
import { type OfferPartProps, useOfferPartUnsaved } from '../offerTypes'
import { OfferItemPicker } from './OfferItemPicker'
import {
  formatAmount,
  type OfferAmounts,
  type OfferPosition,
  type OfferPositionInput,
  offerAmountsQueryKey,
  offerPositionApi,
  offerPositionsQueryKey,
  type PositionKind,
  positionKinds,
  positionLimits,
  type PositionTab,
  positionTabs,
  parseNumber,
} from './offerPositionApi'

// Teil «Details» unter der gewählten Etappe (Paket 2, Entwurf Offerte 8.2; Original
// `gbxQuotationDetail`, CTX:1757-1840): Unterreiter je Art mit Anzahl im Titel, Leiste «Auswahl»,
// «Fremdwährung», «Rabatt (%)» mit «berechnen», Suche mit «Finde Nächstes». Jede Zeile wird beim
// Verlassen (oder mit Enter) sofort gespeichert; der Server rechnet Zeile und Summen.

/** Eingaben einer Zeile, solange sie nicht gespeichert sind, mit der Versionsmarke, auf der sie beruhen. */
interface RowDraft {
  version: number
  quantity: string
  period: string
  unitPrice: string
  unitPriceForeign: string
  /** Der Preis in Fremdwährung wurde eingegeben: er bestimmt den Preis. */
  foreignEdited: boolean
  discountPercent: string
}

const noPositions: OfferPosition[] = []

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const fixed2 = (value: number): string => value.toFixed(2)

function draftOf(position: OfferPosition): RowDraft {
  return {
    version: position.version,
    quantity: String(position.quantity),
    period: String(position.period),
    unitPrice: fixed2(position.unitPrice),
    unitPriceForeign: fixed2(position.unitPriceForeign),
    foreignEdited: false,
    discountPercent: String(position.discountPercent),
  }
}

/** Warum der Rabatt einer Zeile nicht eingegeben werden kann; `null`, wenn er es kann. */
function discountLock(position: OfferPosition, headerDiscount: number): string | null {
  if (position.kind === positionKinds.fee) {
    return 'Gebühren haben keinen Rabatt der Zeile.'
  }
  if (!position.isDiscountAllowed) {
    return 'Der Artikel ist nicht rabattberechtigt.'
  }
  return headerDiscount !== 0 ? `Es gilt der Gesamtrabatt von ${headerDiscount} %.` : null
}

export function OfferPositionsPanel(props: OfferPartProps) {
  const { offerId, stageId, language, reloadKey, onAmountsChanged } = props
  const queryClient = useQueryClient()

  const positionsQuery = useQuery({ queryKey: offerPositionsQueryKey(offerId), queryFn: () => offerPositionApi.list(offerId) })
  const amountsQuery = useQuery({ queryKey: offerAmountsQueryKey(offerId), queryFn: () => offerPositionApi.amounts(offerId) })
  const currenciesQuery = useQuery({ queryKey: currencyOptionsQueryKey, queryFn: currencyApi.options, staleTime: 5 * 60_000 })

  // Kopf gespeichert oder neu geladen: Positionen und Summen können sich geändert haben.
  const firstReload = useRef(true)
  useEffect(() => {
    if (firstReload.current) {
      firstReload.current = false
      return
    }
    void queryClient.invalidateQueries({ queryKey: offerPositionsQueryKey(offerId) })
    void queryClient.invalidateQueries({ queryKey: offerAmountsQueryKey(offerId) })
  }, [reloadKey, offerId, queryClient])

  const [tabKey, setTabKey] = useState<string>(positionTabs[0]!.key)
  const [showForeign, setShowForeign] = useState(false)
  const [drafts, setDrafts] = useState<Record<string, RowDraft>>({})
  const [pickerOpen, setPickerOpen] = useState(false)
  const [discountText, setDiscountText] = useState('0')
  const [search, setSearch] = useState('')
  const [foundId, setFoundId] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [error, setError] = useState<ApiError | null>(null)

  // Wechsel der Offerte oder der Etappe (der Rahmen hat vorher nachgefragt): Die Eingaben der Zeilen sind verworfen.
  const draftScope = `${offerId}/${stageId ?? ''}`
  const [shownScope, setShownScope] = useState(draftScope)
  if (shownScope !== draftScope) {
    setShownScope(draftScope)
    setDrafts({})
    setMessage(null)
  }
  useOfferPartUnsaved(props, 'details', Object.keys(drafts).length > 0)

  const amounts = amountsQuery.data
  const positions = positionsQuery.data ?? noPositions
  const stagePositions = stageId === null ? noPositions : positions.filter((position) => position.stageId === stageId)
  const countOf = (tab: PositionTab) => stagePositions.filter((position) => tab.kinds.includes(position.kind)).length
  const tabs = positionTabs.filter((tab) => tab.addKind !== null || countOf(tab) > 0)
  const tab = tabs.find((entry) => entry.key === tabKey) ?? tabs[0]!
  const rows = stagePositions.filter((position) => tab.kinds.includes(position.kind))

  const hasForeign = amounts?.currencyId != null
  const foreignVisible = hasForeign && showForeign
  const foreignCode = currenciesQuery.data?.find((currency) => currency.id === amounts?.currencyId)?.isoCode || 'FW'
  const homeCode = currenciesQuery.data?.find((currency) => currency.isBaseCurrency)?.isoCode || 'CHF'
  const headerDiscount = amounts?.discountPercent ?? 0
  const canEdit = !props.readOnly && amounts?.isLocked !== true && tab.addKind !== null

  const changed = (next?: OfferAmounts) => {
    setError(null)
    setMessage(null)
    if (next !== undefined) {
      queryClient.setQueryData(offerAmountsQueryKey(offerId), next)
    }
    void queryClient.invalidateQueries({ queryKey: offerPositionsQueryKey(offerId) })
    void queryClient.invalidateQueries({ queryKey: offerAmountsQueryKey(offerId) })
    onAmountsChanged()
  }
  const failed = (failure: unknown) => {
    setNotice(null)
    setError(toApiError(failure))
  }

  const add = useMutation({
    mutationFn: (job: { kind: PositionKind; itemIds: string[] }) => offerPositionApi.add(offerId, stageId!, job.kind, job.itemIds),
    onSuccess: (result) => {
      setPickerOpen(false)
      changed(result.amounts)
      const parts: string[] = []
      if (result.skippedItemIds.length > 0) {
        parts.push(`${result.skippedItemIds.length} Artikel standen in dieser Etappe schon und wurden übergangen.`)
      }
      if (result.itemIdsWithoutPrice.length > 0) {
        parts.push(`${result.itemIdsWithoutPrice.length} Artikel haben in der Preisliste keinen Preis; ihr Preis ist 0.`)
      }
      setNotice(parts.length > 0 ? parts.join(' ') : null)
    },
    onError: failed,
  })

  const update = useMutation({
    mutationFn: (job: { position: OfferPosition; draft: RowDraft; input: OfferPositionInput }) =>
      offerPositionApi.update(offerId, job.position.id, job.input),
    onSuccess: (result, job) => {
      setDrafts((current) => {
        const next = { ...current }
        // Nur verwerfen, wenn seit dem Senden nichts mehr eingegeben wurde.
        if (next[job.position.id] === job.draft) {
          delete next[job.position.id]
        }
        return next
      })
      setNotice(null)
      changed(result)
    },
    onError: failed,
  })

  const remove = useMutation({
    mutationFn: (position: OfferPosition) => offerPositionApi.remove(offerId, position.id, position.version),
    onSuccess: (result, position) => {
      setDrafts((current) => {
        const next = { ...current }
        delete next[position.id]
        return next
      })
      setNotice(null)
      changed(result)
    },
    onError: failed,
  })

  const setDiscount = useMutation({
    mutationFn: (job: { kind: PositionKind; percent: number }) => offerPositionApi.setDiscount(offerId, stageId!, job.kind, job.percent),
    onSuccess: (result) => {
      setNotice(null)
      changed(result)
    },
    onError: failed,
  })

  const busy = add.isPending || update.isPending || remove.isPending || setDiscount.isPending

  const reload = () => {
    setDrafts({})
    setError(null)
    setMessage(null)
    void positionsQuery.refetch()
    void amountsQuery.refetch()
  }

  // ---- Zeilen ändern -------------------------------------------------------------------------

  const draftFor = (position: OfferPosition): RowDraft => drafts[position.id] ?? draftOf(position)

  const edit = (position: OfferPosition, change: Partial<RowDraft>) =>
    setDrafts((current) => ({ ...current, [position.id]: { ...(current[position.id] ?? draftOf(position)), ...change } }))

  const discard = (position: OfferPosition) =>
    setDrafts((current) => {
      const next = { ...current }
      delete next[position.id]
      return next
    })

  /** Prüft und speichert die Eingaben einer Zeile; ohne Änderung geschieht nichts. */
  const commit = (position: OfferPosition) => {
    const draft = drafts[position.id]
    if (draft === undefined || update.isPending) {
      return
    }
    const quantity = parseNumber(draft.quantity)
    const period = parseNumber(draft.period)
    const unitPrice = parseNumber(draft.unitPrice)
    const unitPriceForeign = draft.foreignEdited ? parseNumber(draft.unitPriceForeign) : null
    const discountPercent = parseNumber(draft.discountPercent)
    if (quantity === null || period === null || unitPrice === null || discountPercent === null || (draft.foreignEdited && unitPriceForeign === null)) {
      setMessage(`${position.itemNumber}: Bitte Zahlen mit höchstens zwei Nachkommastellen eingeben.`)
      return
    }
    if (Math.abs(quantity) > positionLimits.quantityMax || Math.abs(period) > positionLimits.quantityMax || Math.abs(unitPrice) > positionLimits.unitPriceMax) {
      setMessage(`${position.itemNumber}: Die Zahl ist zu gross.`)
      return
    }
    if (discountPercent < 0 || discountPercent > 100) {
      setMessage(`${position.itemNumber}: Der Rabatt muss zwischen 0 und 100 % liegen.`)
      return
    }
    const unchanged =
      quantity === position.quantity &&
      period === position.period &&
      unitPrice === position.unitPrice &&
      !draft.foreignEdited &&
      discountPercent === position.discountPercent
    if (unchanged) {
      discard(position)
      return
    }
    setMessage(null)
    update.mutate({
      position,
      draft,
      input: { version: draft.version, quantity, period, unitPrice, unitPriceForeign, discountPercent },
    })
  }

  const onRowKeyDown = (position: OfferPosition) => (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'Enter') {
      event.preventDefault()
      commit(position)
    } else if (event.key === 'Escape') {
      event.preventDefault()
      discard(position)
    }
  }

  const onRemove = (position: OfferPosition) => {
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
    if (tab.addKind !== null) {
      setMessage(null)
      setDiscount.mutate({ kind: tab.addKind, percent })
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
      const candidate = rows[(start + step) % rows.length]!
      if (candidate.itemNumber.toLowerCase().includes(text) || candidate.itemName.toLowerCase().includes(text)) {
        setFoundId(candidate.id)
        document.getElementById(`offer-position-${candidate.id}`)?.scrollIntoView({ block: 'nearest' })
        return
      }
    }
    setFoundId(null)
    setMessage(`Keine Position mit «${search.trim()}» in «${tab.label}».`)
  }

  // ---- Ausgabe ----------------------------------------------------------------------------------

  if (stageId === null) {
    return (
      <Section title="Details">
        <FieldHint className="mt-0">Bitte zuerst eine Etappe wählen.</FieldHint>
      </Section>
    )
  }

  const presentItemIds = new Set(
    stagePositions.filter((position) => tab.kinds.includes(position.kind)).map((position) => position.itemId),
  )
  const columnCount = 4 + (tab.factor !== null ? 1 : 0) + (tab.hasDiscount ? 1 : 0) + (foreignVisible ? 2 : 0) + (canEdit ? 1 : 0)
  const groups: { label: string | null; items: OfferPosition[] }[] =
    tab.key === 'rent' && rows.some((position) => position.kind === positionKinds.warehouseRent)
      ? [
          { label: 'Miete', items: rows.filter((position) => position.kind === positionKinds.rent) },
          { label: 'Lagermiete', items: rows.filter((position) => position.kind === positionKinds.warehouseRent) },
        ]
      : [{ label: null, items: rows }]

  const numberCell = (position: OfferPosition, field: 'quantity' | 'period' | 'unitPrice' | 'unitPriceForeign' | 'discountPercent', label: string, lock: string | null = null) => {
    const draft = draftFor(position)
    const disabled = !canEdit || busy || lock !== null
    return (
      <Td numeric>
        <NumberInput
          aria-label={`${label} ${position.itemNumber}`}
          className="w-20"
          title={lock ?? undefined}
          disabled={disabled}
          value={draft[field]}
          onChange={(event) =>
            edit(
              position,
              field === 'unitPriceForeign' ? { unitPriceForeign: event.target.value, foreignEdited: true } : ({ [field]: event.target.value } as Partial<RowDraft>),
            )
          }
          onKeyDown={onRowKeyDown(position)}
        />
      </Td>
    )
  }

  const row = (position: OfferPosition) => {
    const draft = drafts[position.id]
    const lock = discountLock(position, headerDiscount)
    const factorHint = position.usesFactor ? null : 'Ohne Wirkung: Der Artikel trägt «Pauschalpreis».'
    return (
      <Tr
        key={position.id}
        id={`offer-position-${position.id}`}
        plain
        selected={foundId === position.id}
        tone={draft !== undefined ? 'changed' : undefined}
        onBlur={(event) => {
          if (!event.currentTarget.contains(event.relatedTarget as Node | null)) {
            commit(position)
          }
        }}
      >
        <Td>
          <span className="tabular-nums">{position.itemNumber}</span> {position.itemName}
        </Td>
        {tab.factor === 'hoursBefore' && numberCell(position, 'period', 'Stunden', factorHint)}
        {numberCell(position, 'quantity', 'Menge')}
        {tab.factor === 'periodAfter' && numberCell(position, 'period', 'Periode', factorHint)}
        {numberCell(position, 'unitPrice', 'Preis')}
        {foreignVisible && numberCell(position, 'unitPriceForeign', `Preis ${foreignCode}`)}
        {tab.hasDiscount && numberCell(position, 'discountPercent', 'Rabatt', lock)}
        <Td numeric>{formatAmount(position.totalAmount)}</Td>
        {foreignVisible && <Td numeric>{formatAmount(position.totalAmountForeign)}</Td>}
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

  const shownError = error ?? (positionsQuery.error as Error | null) ?? (amountsQuery.error as Error | null)

  return (
    <Section title="Details">
      <TabBar>
        {tabs.map((entry) => (
          <TabButton key={entry.key} tab={entry.key} current={tab.key} onSelect={(key) => setTabKey(key)}>
            {`${entry.label} (${countOf(entry)})`}
          </TabButton>
        ))}
      </TabBar>

      <div className="flex flex-wrap items-center gap-x-3 gap-y-2 py-2">
        <Button
          size="sm"
          icon="plus"
          disabled={!canEdit || busy || amounts?.itemsAvailable === false}
          title={amounts?.itemsAvailable === false ? 'Die Artikel sind noch nicht angeschlossen.' : `Artikel der Art «${tab.label}» wählen`}
          onClick={() => setPickerOpen(true)}
        >
          Auswahl
        </Button>
        <Checkbox
          label="Fremdwährung"
          checked={foreignVisible}
          disabled={!hasForeign}
          title={hasForeign ? 'Preise und Beträge in Fremdwährung zeigen' : 'Die Offerte hat keine Fremdwährung.'}
          onChange={setShowForeign}
        />
        {tab.hasDiscount && (
          <span className="flex items-center gap-1.5">
            <Label htmlFor="offer-positions-discount">Rabatt (%)</Label>
            <NumberInput
              id="offer-positions-discount"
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
          <p className="font-medium">{message ?? shownError!.message}</p>
          {message === null && error !== null && error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail, index) => (
                <li key={index}>{detail.message}</li>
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
              {canEdit && (
                <Th className="w-10">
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
        {!positionsQuery.isLoading && !positionsQuery.error && rows.length === 0 && (
          <ListMessage dense>Keine Position dieser Art in dieser Etappe.</ListMessage>
        )}
      </div>
      {tab.addKind === null && rows.length > 0 && (
        <FieldHint>Positionen aus dem Altsystem, deren Artikel heute zu keiner der sechs Arten gehört; sie lassen sich nur lesen.</FieldHint>
      )}

      {pickerOpen && tab.addKind !== null && (
        <OfferItemPicker
          tab={tab}
          language={language}
          presentItemIds={presentItemIds}
          busy={add.isPending}
          onCancel={() => setPickerOpen(false)}
          onConfirm={(itemIds) => add.mutate({ kind: tab.addKind!, itemIds })}
        />
      )}
    </Section>
  )
}
