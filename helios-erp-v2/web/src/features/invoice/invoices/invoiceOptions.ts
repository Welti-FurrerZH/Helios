import { useQuery } from '@tanstack/react-query'
import type { BadgeTone } from '../../../components/ui'
import { orderStatusLabel } from '../../../lib/orderStatus'
import { bankApi, bankOptionsQueryKey, type BankOption } from '../../finance/banks/bankApi'
import { currencyApi, type CurrencyOption, currencyOptionsQueryKey } from '../../finance/currencies/currencyApi'
import { ledgerAccountApi, type LedgerAccountOption, ledgerAccountOptionsQueryKey } from '../../finance/ledgeraccounts/ledgerAccountApi'
import { vatApi, type VatRateOnDate } from '../../finance/vat/vatApi'
import { useOfferTypeValues } from '../../quotation/offers/OfferHeaderForm'
import type { TypeValueItem } from '../../systemadmin/types/typesApi'
import { invoiceKinds, invoiceStatus, invoiceTypeGroups, type LedgerExportState, ledgerExportStates, paymentSlipKinds, priceLineKinds } from './invoiceTypes'

// Auswahllisten und Bezeichnungen der Maske «Rechnung». Bezeichnungen von Status, Rechnungsart und
// Zahlteil kommen aus der Typenliste (Typgruppen 1092, 1189, 1630); fehlt ein Wert dort, gilt die
// Bezeichnung des Originals.

const noBanks: BankOption[] = []
const noCurrencies: CurrencyOption[] = []
const noAccounts: LedgerAccountOption[] = []
const noVat: VatRateOnDate[] = []

/** Werte eines Typs (auch gelöschte, damit gespeicherte Werte beschriftet bleiben). */
export const useInvoiceTypeValues = (groupKey: number): TypeValueItem[] => useOfferTypeValues(groupKey).values

export function useBankOptions(): BankOption[] {
  const query = useQuery({ queryKey: bankOptionsQueryKey, queryFn: bankApi.options, staleTime: 5 * 60_000 })
  return query.data ?? noBanks
}

export function useCurrencyOptions(): CurrencyOption[] {
  const query = useQuery({ queryKey: currencyOptionsQueryKey, queryFn: currencyApi.options, staleTime: 5 * 60_000 })
  return query.data ?? noCurrencies
}

/** Buchungskonten der Kontoart 1 (R-56). */
export function useLedgerAccountOptions(): LedgerAccountOption[] {
  const filter = { typeNumber: 1 }
  const query = useQuery({ queryKey: ledgerAccountOptionsQueryKey(filter), queryFn: () => ledgerAccountApi.options(filter), staleTime: 5 * 60_000 })
  return query.data ?? noAccounts
}

export const vatOptionsQueryKey = (date: string) => ['finance', 'vat', 'valid', date] as const

/** MwSt.-Codes mit dem am Stichtag gültigen Satz. */
export function useVatOptions(date: string): VatRateOnDate[] {
  const query = useQuery({ queryKey: vatOptionsQueryKey(date), queryFn: () => vatApi.listValid(date), enabled: date !== '', staleTime: 5 * 60_000 })
  return query.data ?? noVat
}

/** Bezeichnung eines MwSt.-Codes in der Auswahl: Name und Satz am Stichtag. */
export const vatOptionLabel = (option: VatRateOnDate): string =>
  `${option.name || option.vatKey || '(ohne Namen)'}${option.percentage === null ? ' (kein Satz)' : ` (${option.percentage.toFixed(2)} %)`}`

// ---------------------------------------------------------------------------------------------
// Bezeichnungen
// ---------------------------------------------------------------------------------------------

const kindFallback: Record<number, string> = { [invoiceKinds.invoice]: 'Rechnung', [invoiceKinds.creditNote]: 'Gutschrift' }

/** «Rechnungsart» (Typgruppe 1189). */
export const kindLabel = (values: readonly TypeValueItem[], kind: number): string =>
  values.find((value) => value.number === kind)?.name ?? kindFallback[kind] ?? `Nr. ${kind}`

const statusFallback: Record<number, string> = {
  [invoiceStatus.draft]: 'Rechnung erfasst',
  [invoiceStatus.legacyClosed]: 'Rechnung abgeschlossen',
  [invoiceStatus.final]: 'Rechnung transferiert (abgeschlossen)',
}

/** «Rechnungsstatus» (Typgruppe 1092, über `orderStatusLabel`). */
export function invoiceStatusLabel(values: readonly TypeValueItem[], status: number): string {
  const label = orderStatusLabel(values, status)
  return label.startsWith('Nr. ') ? (statusFallback[status] ?? label) : label
}

export const statusTone = (status: number): BadgeTone => (status >= invoiceStatus.final ? 'success' : status >= invoiceStatus.legacyClosed ? 'neutral' : 'warning')

const slipFallback: Record<number, string> = { [paymentSlipKinds.legacyEsr]: 'ESR', [paymentSlipKinds.qr]: 'QR' }

/** «QR oder Bank (leer)» (Typgruppe 1630); 0 ist der leere Eintrag. */
export const slipLabel = (values: readonly TypeValueItem[], kind: number): string =>
  kind === paymentSlipKinds.none ? '(leer: Bankangaben)' : (values.find((value) => value.number === kind)?.name ?? slipFallback[kind] ?? `Nr. ${kind}`)

const ledgerStateNames: Record<LedgerExportState, string> = {
  [ledgerExportStates.notRequired]: 'Keine Übergabe nötig',
  [ledgerExportStates.pending]: 'Wartet auf die Übergabe an Abacus',
  [ledgerExportStates.exported]: 'An Abacus übergeben',
  [ledgerExportStates.failed]: 'Übergabe gescheitert, wird wiederholt',
  [ledgerExportStates.legacyAssumed]: 'Übernommen, gilt als übergeben',
}

/** Stand der Übergabe an die Buchhaltung (Entwurf 3.7). */
export const ledgerStateLabel = (state: LedgerExportState): string => ledgerStateNames[state] ?? ''

export const ledgerStateTone = (state: LedgerExportState): BadgeTone =>
  state === ledgerExportStates.exported || state === ledgerExportStates.legacyAssumed ? 'success' : state === ledgerExportStates.failed ? 'danger' : 'info'

const lineKindFallback: Record<number, string> = {
  [priceLineKinds.other]: 'Übrige',
  [priceLineKinds.sales]: 'Verkauf',
  [priceLineKinds.service]: 'Dienstleistung',
  [priceLineKinds.rent]: 'Miete',
  [priceLineKinds.fee]: 'Gebühr',
  [priceLineKinds.flatNational]: 'Pauschal national',
  [priceLineKinds.flatInternational]: 'Pauschal international',
  [priceLineKinds.warehouseRent]: 'Lagermiete',
}

/** «Typ» einer Position (Typgruppe 1078; 31 = Lagermiete). */
export function lineKindLabel(values: readonly TypeValueItem[], kind: number | null): string {
  if (kind === null) {
    return ''
  }
  if (kind === priceLineKinds.warehouseRent) {
    return lineKindFallback[kind] ?? ''
  }
  return values.find((value) => value.number === kind)?.name ?? lineKindFallback[kind] ?? `Nr. ${kind}`
}

/** Hält die Typgruppen bereit, die mehrere Teile der Maske zeigen. */
export function useInvoiceLabels() {
  const statuses = useInvoiceTypeValues(invoiceTypeGroups.status)
  const kinds = useInvoiceTypeValues(invoiceTypeGroups.kind)
  const itemGroupTypes = useInvoiceTypeValues(invoiceTypeGroups.itemGroupType)
  return { statuses, kinds, itemGroupTypes }
}
