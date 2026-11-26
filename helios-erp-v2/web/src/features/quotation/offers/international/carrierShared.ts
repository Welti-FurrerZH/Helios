import { type QueryClient, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect } from 'react'
import { ApiError } from '../../../../lib/api'
import { type CurrencyOption, currencyApi, currencyOptionsQueryKey } from '../../../finance/currencies/currencyApi'
import { type VatRateOnDate, vatApi } from '../../../finance/vat/vatApi'
import { type TypeValueItem, typeLookupQueryKey, typesApi } from '../../../systemadmin/types/typesApi'
import { carrierTypeGroupKey, type OfferCarrier, type OfferCarrierList, offerCarrierApi, offerCarriersQueryKey } from './offerCarrierApi'

// Gemeinsames der Reiter «International» und «International Kalkulation»: beide lesen dieselbe
// Liste der Verkehrsträger aus dem Abfrage-Cache und schreiben jede Antwort dorthin zurück.

const noCarrierTypes: TypeValueItem[] = []
const noCurrencies: CurrencyOption[] = []
const noVatCodes: VatRateOnDate[] = []

/** Auch gelöschte Werte, damit ein gespeicherter Verkehrsträger beschriftet bleibt. */
const carrierLookupOptions = { includeDeleted: true } as const

export const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

/** Verkehrsträger der Offerte; lädt neu, wenn der Kopf gespeichert oder neu geladen wurde (`reloadKey`). */
export function useOfferCarriers(offerId: string, reloadKey: number) {
  const queryClient = useQueryClient()
  const query = useQuery({ queryKey: offerCarriersQueryKey(offerId), queryFn: () => offerCarrierApi.list(offerId) })
  useEffect(() => {
    if (reloadKey > 0) {
      void queryClient.invalidateQueries({ queryKey: offerCarriersQueryKey(offerId) })
    }
  }, [offerId, reloadKey, queryClient])
  return query
}

/** Schreibt einen Verkehrsträger aus einer Antwort in die Liste im Cache (neu: hinten angehängt). */
export function storeCarrier(queryClient: QueryClient, offerId: string, carrier: OfferCarrier) {
  queryClient.setQueryData<OfferCarrierList>(offerCarriersQueryKey(offerId), (list) => {
    if (list === undefined) {
      return list
    }
    const exists = list.carriers.some((entry) => entry.id === carrier.id)
    const carriers = exists ? list.carriers.map((entry) => (entry.id === carrier.id ? carrier : entry)) : [...list.carriers, carrier]
    return { ...list, carriers: [...carriers].sort((a, b) => a.sortOrder - b.sortOrder || a.id.localeCompare(b.id)) }
  })
}

/** Entfernt einen gelöschten Verkehrsträger aus der Liste im Cache. */
export function dropCarrier(queryClient: QueryClient, offerId: string, carrierId: string) {
  queryClient.setQueryData<OfferCarrierList>(offerCarriersQueryKey(offerId), (list) =>
    list === undefined ? list : { ...list, carriers: list.carriers.filter((entry) => entry.id !== carrierId) },
  )
}

/** Werte des Typs «Verkehrsträger» (1240). */
export function useCarrierTypes() {
  const query = useQuery({
    queryKey: typeLookupQueryKey(carrierTypeGroupKey, carrierLookupOptions),
    queryFn: () => typesApi.lookup(carrierTypeGroupKey, carrierLookupOptions),
  })
  return { carrierTypes: query.data ?? noCarrierTypes, error: query.error }
}

/** Beschriftung eines Verkehrsträgers; ohne passenden Wert die Nummer, 0 leer. */
export function carrierTypeLabel(values: readonly TypeValueItem[], number: number): string {
  if (number === 0) {
    return ''
  }
  const known = values.find((value) => value.number === number)
  return known ? `${known.name}${known.isDeleted ? ' (gelöscht)' : ''}` : `Nr. ${number}`
}

/** Einträge der Auswahl: nicht gelöschte Werte und zusätzlich der gespeicherte, auch wenn er gelöscht ist. */
export function carrierTypeOptions(values: readonly TypeValueItem[], current: number): { value: number; label: string }[] {
  const options = values.filter((value) => !value.isDeleted).map((value) => ({ value: value.number, label: value.name }))
  if (current !== 0 && !options.some((option) => option.value === current)) {
    options.push({ value: current, label: carrierTypeLabel(values, current) })
  }
  return options
}

/** Währungen für die Auswahl der Kalkulationszeilen. */
export function useCurrencies() {
  const query = useQuery({ queryKey: currencyOptionsQueryKey, queryFn: currencyApi.options })
  return query.data ?? noCurrencies
}

/** MwSt.-Codes mit dem Satz am Offertdatum. */
export function useVatCodes(offerDate: string) {
  const query = useQuery({ queryKey: ['finance', 'vat', 'valid', offerDate], queryFn: () => vatApi.listValid(offerDate) })
  return query.data ?? noVatCodes
}
