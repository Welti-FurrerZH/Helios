import { useQuery } from '@tanstack/react-query'
import { Banner, Button, Checkbox, FieldError, FieldHint, Label, NumberInput, Section, Select } from '../../../components/ui'
import { formatRate } from '../../../lib/format'
import { useAuth } from '../../auth/authContext'
import { currencyApi, currencyOptionsQueryKey } from '../../finance/currencies/currencyApi'
import { formatAmount, parseNumber } from '../../quotation/offers/positions/offerPositionApi'
import type { Order, OrderTotals } from './orderApi'
import type { HeadDraft } from './orderDrafts'

// Bereich «Währung und Beträge» neben «Auftrag» und «Kunde» (Order.resolved.xml:1895-1942):
// Fremdwährung, Pauschal, Netto-, Rabatt- und Gesamtbetrag je in Haus- und Fremdwährung,
// Gesamtrabatt (%). Die Eingaben gehören zum Kopf und werden mit «Speichern» geschrieben; der
// Server rechnet danach alle Positionen und die Summen neu (Entwurf 5.3). Neu: Kurs des Auftrags mit
// «Kurs aktualisieren» (R-15). Unsichtbar wie im Original: Barrechnung, Projektrabatt, Skonto,
// Allg. Abzug (bleiben im Kopf erhalten).

interface Props {
  order: Order
  draft: HeadDraft
  patch: (values: Partial<HeadDraft>) => void
  /** Felder gesperrt (kein Recht, Auftrag gesperrt, lädt oder speichert). */
  disabled: boolean
  totals: OrderTotals | undefined
  totalsError: Error | null
  /** Kopf hat ungespeicherte Eingaben: «Kurs aktualisieren» wartet auf «Speichern». */
  headDirty: boolean
  refreshingRate: boolean
  onRefreshRate: () => void
  fieldError: (key: string) => string | undefined
}

const id = (key: string) => `order-amounts-${key}`

const round2 = (value: number) => Math.round((value + Number.EPSILON) * 100) / 100
const round05 = (value: number) => Math.round((value + Number.EPSILON) * 20) / 20

export function OrderTotalsPanel({ order, draft, patch, disabled, totals, totalsError, headDirty, refreshingRate, onRefreshRate, fieldError }: Props) {
  const { session } = useAuth()
  const currenciesQuery = useQuery({ queryKey: currencyOptionsQueryKey, queryFn: currencyApi.options, staleTime: 5 * 60_000 })
  const currencies = currenciesQuery.data ?? []
  const home = currencies.find((currency) => currency.id === session?.currencyId) ?? currencies.find((currency) => currency.isBaseCurrency)
  const homeCode = home?.isoCode || 'CHF'
  const foreignCode = currencies.find((currency) => currency.id === draft.currencyId)?.isoCode || 'FW'
  const showForeign = draft.currencyId !== null
  // Neue Währung: Kurs und Beträge in Fremdwährung kennt erst der Server nach dem Speichern.
  const currencyChanged = draft.currencyId !== order.data.currencyId
  const rate = order.exchangeRate > 0 ? order.exchangeRate : 1
  const unknownCurrency = draft.currencyId !== null && !currencies.some((currency) => currency.id === draft.currencyId)

  /** R-22: Eingabe in Hauswährung, Fremdwährung = Betrag / Kurs. */
  const setFlatHome = (text: string) => {
    const value = parseNumber(text)
    patch({
      flatTotal: text,
      flatInForeign: false,
      ...(value !== null && showForeign && !currencyChanged ? { flatTotalForeign: round2(value / rate).toFixed(2) } : {}),
    })
  }

  /** R-23: Eingabe in Fremdwährung, Hauswährung = Betrag × Kurs, bei CHF auf 5 Rappen. */
  const setFlatForeign = (text: string) => {
    const value = parseNumber(text)
    const converted = value === null ? null : homeCode === 'CHF' ? round05(value * rate) : round2(value * rate)
    patch({ flatTotalForeign: text, flatInForeign: true, ...(converted !== null && !currencyChanged ? { flatTotal: converted.toFixed(2) } : {}) })
  }

  const amount = (value: number | undefined) => (value === undefined ? '' : formatAmount(value))

  // Bei «Pauschal» sind Netto- und Rabattbetrag des Kopfs 0 (R-21); gerechnet werden die Positionen weiter.
  const net = draft.isFlatRate ? 0 : totals?.netAmount
  const discount = draft.isFlatRate ? 0 : totals?.discountAmount
  const netForeign = draft.isFlatRate ? 0 : totals?.netAmountForeign
  const discountForeign = draft.isFlatRate ? 0 : totals?.discountAmountForeign

  const amountRow = (label: string, homeValue: number | undefined, foreignValue: number | undefined) => (
    <>
      <Label>{label}</Label>
      <span className="py-1.5 text-right text-sm whitespace-nowrap tabular-nums">{amount(homeValue)}</span>
      {showForeign ? <span className="py-1.5 text-right text-sm whitespace-nowrap tabular-nums">{currencyChanged ? '' : amount(foreignValue)}</span> : <span />}
    </>
  )

  return (
    <Section title="Währung und Beträge">
      <div className="grid grid-cols-[7.5rem_minmax(0,1fr)_minmax(0,1fr)] items-start gap-x-3 gap-y-1.5">
        <Label htmlFor={id('currency')}>Fremdwährung</Label>
        <div className="col-span-2">
          <Select
            id={id('currency')}
            disabled={disabled || (totals?.isCurrencyRatesAvailable === false && draft.currencyId === null)}
            title={totals?.isCurrencyRatesAvailable === false ? 'Die Kurse sind noch nicht angeschlossen.' : undefined}
            value={draft.currencyId ?? ''}
            onChange={(event) => patch({ currencyId: event.target.value === '' ? null : event.target.value })}
          >
            <option value="">(keine)</option>
            {currencies
              .filter((currency) => currency.id !== home?.id || currency.id === draft.currencyId)
              .map((currency) => (
                <option key={currency.id} value={currency.id}>
                  {currency.label}
                </option>
              ))}
            {unknownCurrency && <option value={draft.currencyId ?? ''}>{currenciesQuery.isFetching ? '…' : '(nicht mehr vorhanden)'}</option>}
          </Select>
        </div>

        {showForeign && (
          <>
            <Label>Kurs</Label>
            <div className="col-span-2 flex flex-wrap items-center gap-x-2 gap-y-1">
              <span className="py-1.5 text-sm tabular-nums">{currencyChanged ? 'am Auftragsdatum' : formatRate(rate)}</span>
              <Button
                size="sm"
                icon="refresh"
                disabled={disabled || currencyChanged || headDirty || refreshingRate}
                title={headDirty ? 'Zuerst speichern.' : 'Kurs am Auftragsdatum neu lesen; Preise und Beträge in Fremdwährung werden neu gerechnet.'}
                onClick={onRefreshRate}
              >
                {refreshingRate ? 'Liest …' : 'Kurs aktualisieren'}
              </Button>
            </div>
          </>
        )}

        <span />
        <div className="col-span-2">
          <Checkbox
            fieldHeight
            label="Pauschal"
            checked={draft.isFlatRate}
            disabled={disabled}
            onChange={(checked) => patch({ isFlatRate: checked })}
          />
        </div>

        <span />
        <span className="text-right text-xs font-semibold text-ink-muted">{homeCode}</span>
        <span className="text-right text-xs font-semibold text-ink-muted">{showForeign ? foreignCode : ''}</span>

        {amountRow('Nettobetrag', net, netForeign)}
        {amountRow('Rabattbetrag', discount, discountForeign)}

        <Label htmlFor="order-flatTotal" required={draft.isFlatRate}>
          Gesamtbetrag
        </Label>
        {draft.isFlatRate ? (
          <>
            <NumberInput
              id="order-flatTotal"
              disabled={disabled}
              invalid={fieldError('flatTotal') !== undefined}
              value={draft.flatTotal}
              onChange={(event) => setFlatHome(event.target.value)}
            />
            {showForeign ? (
              <NumberInput
                aria-label={`Gesamtbetrag ${foreignCode}`}
                disabled={disabled || currencyChanged}
                value={currencyChanged ? '' : draft.flatTotalForeign}
                onChange={(event) => setFlatForeign(event.target.value)}
              />
            ) : (
              <span />
            )}
          </>
        ) : (
          <>
            <span className="py-1.5 text-right text-sm font-semibold whitespace-nowrap tabular-nums">{amount(totals?.totalAmount)}</span>
            {showForeign ? (
              <span className="py-1.5 text-right text-sm font-semibold whitespace-nowrap tabular-nums">{currencyChanged ? '' : amount(totals?.totalAmountForeign)}</span>
            ) : (
              <span />
            )}
          </>
        )}

        <Label htmlFor="order-discountPercent">Gesamtrabatt (%)</Label>
        <NumberInput
          id="order-discountPercent"
          disabled={disabled}
          invalid={fieldError('discountPercent') !== undefined}
          value={draft.discountPercent}
          onChange={(event) => patch({ discountPercent: event.target.value })}
        />
        <span />
      </div>

      {(fieldError('flatTotal') ?? fieldError('discountPercent') ?? fieldError('currencyId')) && (
        <FieldError>{fieldError('flatTotal') ?? fieldError('discountPercent') ?? fieldError('currencyId')}</FieldError>
      )}
      {draft.isFlatRate && totals !== undefined && <FieldHint>Summe der Positionen: {formatAmount(totals.totalAmount)} {homeCode}</FieldHint>}
      {totals !== undefined && totals.optionTotalAmount !== 0 && (
        <FieldHint>
          Davon Positionen optionaler Bestellungen: {formatAmount(totals.optionTotalAmount)} {homeCode}
        </FieldHint>
      )}
      {currencyChanged && <FieldHint>Kurs und Beträge in {showForeign ? foreignCode : homeCode} nach dem Speichern.</FieldHint>}
      {totals?.isExchangeRateMissing === true && !currencyChanged && (
        <Banner tone="warning" role="status" card className="mt-2">
          <p className="text-xs">Am Auftragsdatum ist für {foreignCode} kein Kurs erfasst; gerechnet wird mit 1.</p>
        </Banner>
      )}
      {totals !== undefined && totals.warnings.length > 0 && (
        <Banner tone="warning" role="status" card className="mt-2">
          {totals.warnings.map((warning) => (
            <p key={warning} className="text-xs">
              {warning}
            </p>
          ))}
        </Banner>
      )}
      {totalsError !== null && (
        <Banner tone="error" role="alert" card className="mt-2">
          <p className="text-xs">Die Beträge konnten nicht geladen werden: {totalsError.message}</p>
        </Banner>
      )}
    </Section>
  )
}
