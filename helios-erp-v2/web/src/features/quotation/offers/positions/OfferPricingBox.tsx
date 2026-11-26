import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { type FormEvent, useEffect, useRef, useState } from 'react'
import { Banner, BannerAction, Button, Checkbox, Fieldset, FieldHint, Label, NumberInput, Section, Select } from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { formatRate } from '../../../../lib/format'
import { currencyApi, currencyOptionsQueryKey } from '../../../finance/currencies/currencyApi'
import { itemPriceApi, priceListOptionsQueryKey } from '../../../item/prices/itemPriceApi'
import { offerQueryKey } from '../offerApi'
import { type Offer, type OfferPartProps, useOfferPartUnsaved } from '../offerTypes'
import {
  formatAmount,
  type OfferAmounts,
  offerAmountsQueryKey,
  offerPositionApi,
  offerPositionsQueryKey,
  type OfferPricingInput,
  type OfferPricingResult,
  parseNumber,
  positionLimits,
} from './offerPositionApi'

// Kasten «Währung und Beträge» neben dem Kopf (Paket 2, Entwurf Offerte 8.1/8.2; Original
// `grdQuotationAmounts`, CTX:1642-1687): Fremdwährung, Pauschal, Netto-, Rabatt- und
// Gesamtbetrag je in Hauswährung und Fremdwährung, Gesamtrabatt (%). Neu: Kurs der Offerte mit
// «Kurs aktualisieren» (Entwurf 4.5), MwSt. und Total inkl. MwSt. (Vertrag 4, W-11) und die
// Preisliste (Entwurf 8.1). Die Eingaben gelten mit «Übernehmen» (oder Enter); der Server prüft,
// speichert den Kopf und rechnet die Offerte neu. Die neue Versionsmarke des Kopfs geht an den Rahmen.

interface Draft {
  priceListId: string
  currencyId: string
  exchangeRate: string
  isFlatRate: boolean
  flatTotal: string
  flatTotalForeign: string
  /** Welcher der beiden Pauschalbeträge zuletzt eingegeben wurde. */
  flatInForeign: boolean
  discountPercent: string
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

function draftOf(amounts: OfferAmounts): Draft {
  return {
    priceListId: amounts.priceListId ?? '',
    currencyId: amounts.currencyId ?? '',
    exchangeRate: amounts.currencyId === null ? '' : String(amounts.exchangeRate),
    isFlatRate: amounts.isFlatRate,
    flatTotal: amounts.flatTotal.toFixed(2),
    flatTotalForeign: amounts.flatTotalForeign.toFixed(2),
    flatInForeign: false,
    discountPercent: String(amounts.discountPercent),
  }
}

const sameDraft = (a: Draft, b: Draft) =>
  a.priceListId === b.priceListId &&
  a.currencyId === b.currencyId &&
  a.exchangeRate === b.exchangeRate &&
  a.isFlatRate === b.isFlatRate &&
  a.flatTotal === b.flatTotal &&
  a.flatTotalForeign === b.flatTotalForeign &&
  a.discountPercent === b.discountPercent

export function OfferPricingBox(props: OfferPartProps) {
  const { offerId, readOnly, reloadKey, headerVersion, onHeaderVersionChanged, onAmountsChanged } = props
  const queryClient = useQueryClient()
  const id = (name: string) => `offer-pricing-${name}`

  const amountsQuery = useQuery({ queryKey: offerAmountsQueryKey(offerId), queryFn: () => offerPositionApi.amounts(offerId) })
  const amounts = amountsQuery.data
  const currenciesQuery = useQuery({ queryKey: currencyOptionsQueryKey, queryFn: currencyApi.options, staleTime: 5 * 60_000 })
  const departmentId = amounts?.departmentId
  const priceListsQuery = useQuery({
    queryKey: priceListOptionsQueryKey(departmentId),
    queryFn: () => itemPriceApi.listOptions(departmentId),
    enabled: departmentId !== undefined,
    staleTime: 5 * 60_000,
  })

  // Kopf gespeichert oder neu geladen: die Angaben können sich geändert haben.
  const firstReload = useRef(true)
  useEffect(() => {
    if (firstReload.current) {
      firstReload.current = false
      return
    }
    void queryClient.invalidateQueries({ queryKey: offerAmountsQueryKey(offerId) })
  }, [reloadKey, offerId, queryClient])

  const [draft, setDraft] = useState<Draft | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [notices, setNotices] = useState<string[]>([])
  const [error, setError] = useState<ApiError | null>(null)

  // Wechsel der Offerte (der Rahmen hat vorher nachgefragt): Die Eingaben gehörten zur bisherigen.
  const [draftOfferId, setDraftOfferId] = useState(offerId)
  if (draftOfferId !== offerId) {
    setDraftOfferId(offerId)
    setDraft(null)
    setMessage(null)
    setNotices([])
    setError(null)
  }

  // Ein Nachladen überschreibt nie ungespeicherte Eingaben: Ohne eigene Eingaben gilt der gelesene Stand.
  const loaded = amounts === undefined ? null : draftOf(amounts)
  const current = draft ?? loaded
  const isDirty = draft !== null && loaded !== null && !sameDraft(draft, loaded)

  const done = (result: OfferPricingResult) => {
    setDraft(null)
    setError(null)
    setMessage(null)
    setNotices(result.notices)
    queryClient.setQueryData(offerAmountsQueryKey(offerId), result.amounts)
    void queryClient.invalidateQueries({ queryKey: offerPositionsQueryKey(offerId) })
    onHeaderVersionChanged(result.amounts.offerVersion)
    onAmountsChanged()
  }
  const failed = (failure: unknown) => {
    setNotices([])
    setError(toApiError(failure))
  }

  const save = useMutation({ mutationFn: (input: OfferPricingInput) => offerPositionApi.changePricing(offerId, input), onSuccess: done, onError: failed })
  const refresh = useMutation({ mutationFn: () => offerPositionApi.refreshRate(offerId, headerVersion), onSuccess: done, onError: failed })
  const busy = save.isPending || refresh.isPending

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) =>
    setDraft((previous) => {
      const base = previous ?? loaded
      return base === null ? previous : { ...base, [key]: value }
    })

  /** Prüft die Eingaben vor dem Senden. Liefert die Eingabe für den Server oder setzt die Meldung. */
  const toInput = (value: Draft): OfferPricingInput | null => {
    const currencyId = value.currencyId === '' ? null : value.currencyId
    const sameCurrency = currencyId !== null && currencyId === amounts?.currencyId
    const rate = sameCurrency && value.exchangeRate.trim() !== '' ? parseNumber(value.exchangeRate, 4) : null
    if (sameCurrency && value.exchangeRate.trim() !== '' && (rate === null || rate < positionLimits.exchangeRateMin || rate > positionLimits.exchangeRateMax)) {
      setMessage('Der Kurs muss grösser als 0 sein und darf höchstens vier Nachkommastellen haben.')
      return null
    }
    const flatTotal = parseNumber(value.flatTotal)
    const flatTotalForeign = parseNumber(value.flatTotalForeign)
    if (flatTotal === null || flatTotalForeign === null || flatTotal < 0 || flatTotalForeign < 0) {
      setMessage('Der Pauschalbetrag darf nicht negativ sein und höchstens zwei Nachkommastellen haben.')
      return null
    }
    const enteredForeign = value.flatInForeign && currencyId !== null
    if (value.isFlatRate && (enteredForeign ? flatTotalForeign : flatTotal) <= 0) {
      setMessage('Bei «Pauschal» muss der Gesamtbetrag grösser als 0 sein.')
      return null
    }
    const discountPercent = parseNumber(value.discountPercent)
    if (discountPercent === null || discountPercent < 0 || discountPercent > 100) {
      setMessage('Der Gesamtrabatt muss zwischen 0 und 100 % liegen und darf höchstens zwei Nachkommastellen haben.')
      return null
    }
    return {
      version: headerVersion,
      priceListId: value.priceListId === '' ? null : value.priceListId,
      currencyId,
      exchangeRate: rate,
      isFlatRate: value.isFlatRate,
      flatTotal,
      flatTotalForeign,
      flatTotalInForeignCurrency: enteredForeign,
      discountPercent,
    }
  }

  const onSubmit = (event: FormEvent) => {
    event.preventDefault()
    if (current === null || !isDirty) {
      return
    }
    const input = toInput(current)
    if (input !== null) {
      setMessage(null)
      save.mutate(input)
    }
  }

  const reload = () => {
    setDraft(null)
    setError(null)
    setMessage(null)
    void amountsQuery.refetch()
    onAmountsChanged()
  }

  /**
   * «Übernehmen» für den Rahmen (Speichern vor dem Drucken). `true`, wenn danach nichts offen ist;
   * Prüf- und Serverfehler zeigt der Kasten selbst.
   */
  const saveDraft = async (): Promise<boolean> => {
    if (!isDirty) {
      return true
    }
    if (current === null || readOnly || amounts?.isLocked === true || busy) {
      return false
    }
    const input = toInput(current)
    if (input === null) {
      return false
    }
    setMessage(null)
    // Hat der Rahmen eben den Kopf gespeichert, steht die neue Versionsmarke schon im Abfrage-Cache,
    // aber noch nicht in `headerVersion` (die Maske ist seither nicht neu gezeichnet).
    const version = queryClient.getQueryData<Offer>(offerQueryKey(offerId))?.version ?? input.version
    try {
      await save.mutateAsync({ ...input, version })
      return true
    } catch {
      return false
    }
  }
  useOfferPartUnsaved(props, 'pricing', isDirty, saveDraft)

  if (amounts === undefined || current === null) {
    return (
      <Section title="Währung und Beträge">
        {amountsQuery.error ? (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{(amountsQuery.error as Error).message}</p>
          </Banner>
        ) : (
          <FieldHint className="mt-0">Lädt …</FieldHint>
        )}
      </Section>
    )
  }

  const currencies = currenciesQuery.data ?? []
  const homeCode = currencies.find((currency) => currency.isBaseCurrency)?.isoCode || 'CHF'
  const chosenCurrency = current.currencyId === '' ? null : current.currencyId
  const foreignCode = currencies.find((currency) => currency.id === chosenCurrency)?.isoCode || 'FW'
  const savedCurrency = amounts.currencyId
  const currencyChanged = chosenCurrency !== savedCurrency
  const showForeign = chosenCurrency !== null
  const disabled = readOnly || amounts.isLocked || busy
  const priceLists = priceListsQuery.data ?? []
  const unknownPriceList = current.priceListId !== '' && !priceLists.some((list) => list.id === current.priceListId)

  // Beträge: gespeichert ist der Stand der letzten Rechnung. Bei «Pauschal» ist der Gesamtbetrag eine Eingabe.
  const amountRow = (label: string, home: number, foreign: number) => (
    <>
      <Label>{label}</Label>
      <span className="text-right text-sm tabular-nums">{formatAmount(home)}</span>
      {showForeign ? <span className="text-right text-sm tabular-nums">{currencyChanged ? '' : formatAmount(foreign)}</span> : <span />}
    </>
  )

  return (
    <Section title="Währung und Beträge">
      <form onSubmit={onSubmit} noValidate>
        <Fieldset disabled={disabled}>
          <div className="grid grid-cols-[7.5rem_minmax(0,1fr)_minmax(0,1fr)] items-center gap-x-3 gap-y-2">
            <Label htmlFor={id('currency')}>Fremdwährung</Label>
            <div className="col-span-2">
              <Select
                id={id('currency')}
                value={current.currencyId}
                disabled={disabled || (!amounts.exchangeRatesAvailable && savedCurrency === null)}
                title={amounts.exchangeRatesAvailable ? undefined : 'Die Kurse sind noch nicht angeschlossen.'}
                onChange={(event) => {
                  set('currencyId', event.target.value)
                  set('exchangeRate', '')
                }}
              >
                <option value="">(keine)</option>
                {currencies
                  .filter((currency) => !currency.isBaseCurrency || currency.id === current.currencyId)
                  .map((currency) => (
                    <option key={currency.id} value={currency.id}>
                      {currency.label}
                    </option>
                  ))}
              </Select>
            </div>

            {showForeign && (
              <>
                <Label htmlFor={id('rate')}>Kurs</Label>
                <div className="col-span-2 flex items-center gap-2">
                  <NumberInput
                    id={id('rate')}
                    className="w-28"
                    placeholder={currencyChanged ? 'am Offertdatum' : undefined}
                    disabled={disabled || currencyChanged}
                    value={currencyChanged ? '' : current.exchangeRate}
                    onChange={(event) => set('exchangeRate', event.target.value)}
                  />
                  <Button
                    size="sm"
                    icon="refresh"
                    disabled={disabled || currencyChanged || isDirty || !amounts.exchangeRatesAvailable}
                    title="Kurs am Offertdatum neu lesen; die Preise in Fremdwährung werden neu gebildet."
                    onClick={() => refresh.mutate()}
                  >
                    {refresh.isPending ? 'Liest …' : 'Kurs aktualisieren'}
                  </Button>
                </div>
              </>
            )}

            <span />
            <div className="col-span-2">
              <Checkbox label="Pauschal" checked={current.isFlatRate} disabled={disabled} onChange={(value) => set('isFlatRate', value)} />
            </div>

            <span />
            <span className="text-center text-xs font-semibold text-ink-muted">{homeCode}</span>
            <span className="text-center text-xs font-semibold text-ink-muted">{showForeign ? foreignCode : ''}</span>

            {amountRow('Nettobetrag', amounts.subtotal, amounts.subtotalForeign)}
            {amountRow('Rabattbetrag', amounts.discount, amounts.discountForeign)}

            <Label htmlFor={id('flat')} required={current.isFlatRate}>
              Gesamtbetrag
            </Label>
            {current.isFlatRate ? (
              <>
                <NumberInput
                  id={id('flat')}
                  disabled={disabled}
                  value={current.flatTotal}
                  onChange={(event) => {
                    set('flatTotal', event.target.value)
                    set('flatInForeign', false)
                  }}
                />
                {showForeign ? (
                  <NumberInput
                    aria-label={`Gesamtbetrag ${foreignCode}`}
                    disabled={disabled}
                    value={current.flatTotalForeign}
                    onChange={(event) => {
                      set('flatTotalForeign', event.target.value)
                      set('flatInForeign', true)
                    }}
                  />
                ) : (
                  <span />
                )}
              </>
            ) : (
              <>
                <span className="text-right text-sm font-semibold tabular-nums">{formatAmount(amounts.totalExclVat)}</span>
                {showForeign ? (
                  <span className="text-right text-sm font-semibold tabular-nums">{currencyChanged ? '' : formatAmount(amounts.totalExclVatForeign)}</span>
                ) : (
                  <span />
                )}
              </>
            )}

            <Label>MwSt.</Label>
            <span className="text-right text-sm tabular-nums">{formatAmount(amounts.vatAmount)}</span>
            <span />

            <Label>Total inkl. MwSt.</Label>
            <span className="text-right text-sm font-semibold tabular-nums">{formatAmount(amounts.totalInclVat)}</span>
            <span />

            <Label htmlFor={id('discount')}>Gesamtrabatt (%)</Label>
            <NumberInput id={id('discount')} disabled={disabled} value={current.discountPercent} onChange={(event) => set('discountPercent', event.target.value)} />
            <span />

            <Label htmlFor={id('pricelist')}>Preisliste</Label>
            <div className="col-span-2">
              <Select id={id('pricelist')} value={current.priceListId} disabled={disabled} onChange={(event) => set('priceListId', event.target.value)}>
                <option value="">(Kunde bzw. Standard)</option>
                {priceLists.map((list) => (
                  <option key={list.id} value={list.id}>
                    {list.name}
                  </option>
                ))}
                {unknownPriceList && <option value={current.priceListId}>(nicht mehr vorhanden)</option>}
              </Select>
            </div>
          </div>

          {amounts.vatLines.length > 0 && (
            <ul className="mt-2 text-xs text-ink-subtle">
              {amounts.vatLines.map((line) => (
                <li key={line.vatCodeId} className="tabular-nums">
                  MwSt. {line.ratePercent} % auf {formatAmount(line.baseAmount)}: {formatAmount(line.vatAmount)}
                </li>
              ))}
            </ul>
          )}
          {amounts.optionTotal !== 0 && (
            <FieldHint>Davon Positionen optionaler Etappen: {formatAmount(amounts.optionTotal)} {homeCode}</FieldHint>
          )}
          {showForeign && !currencyChanged && (
            <FieldHint>
              Kurs {formatRate(amounts.exchangeRate)}: 1 {foreignCode} = {formatRate(amounts.exchangeRate)} {homeCode}
            </FieldHint>
          )}

          {!readOnly && !amounts.isLocked && (
            <div className="mt-3 flex items-center gap-2">
              <Button type="submit" size="sm" variant="primary" icon="save" disabled={busy || !isDirty}>
                {save.isPending ? 'Übernimmt …' : 'Übernehmen'}
              </Button>
              <Button size="sm" icon="undo" disabled={busy || !isDirty} onClick={() => setDraft(null)}>
                Verwerfen
              </Button>
              {isDirty && <span className="text-xs text-ink-subtle">Nicht übernommene Änderungen</span>}
            </div>
          )}
        </Fieldset>
      </form>

      {(message ?? error) && (
        <Banner tone="error" role="alert" card className="mt-3">
          <p className="font-medium">{message ?? error!.message}</p>
          {message === null && error?.isConflict && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
        </Banner>
      )}
      {notices.length > 0 && (
        <Banner tone="info" role="status" card className="mt-3" action={<BannerAction onClick={() => setNotices([])}>Schliessen</BannerAction>}>
          {notices.map((notice) => (
            <p key={notice}>{notice}</p>
          ))}
        </Banner>
      )}
      {amounts.warnings.length > 0 && (
        <Banner tone="warning" role="status" card className="mt-3">
          {amounts.warnings.map((warning) => (
            <p key={warning} className="text-xs">
              {warning}
            </p>
          ))}
        </Banner>
      )}
    </Section>
  )
}
