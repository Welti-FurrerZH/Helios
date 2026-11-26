import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Banner, CellButton, Checkbox, FieldHint, ListMessage, Section, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { customerApi, customerOptionsByIdsQueryKey } from '../../../customer/customers/customerApi'
import { useCurrencies, useVatCodes } from '../../../quotation/offers/international/carrierShared'
import { formatAmount } from '../../../quotation/offers/international/offerCarrierApi'
import { typeLabel } from '../../../quotation/offers/offerDrafts'
import { useOfferTypeValues } from '../../../quotation/offers/OfferHeaderForm'
import type { OrderTabProps } from '../extensions'
import {
  carrierTypeGroup,
  type OrderCarrier,
  orderCarrierApi,
  orderCarrierCalculationQueryKey,
  orderCarriersQueryKey,
  profitLineKind,
} from './orderCarrierApi'

// Reiter «International Kalkulation» des Auftrags (Order.resolved.xml, tbpInternationalCalculation;
// Entwurf Auftrag 2.2, 2.3, W-07). Nur Anzeige: oben die Verkehrsträger mit den Werten aus der
// Offerte (im Original alle Spalten gesperrt), darunter die mitgenommene Kalkulation des gewählten
// Verkehrsträgers. Bearbeitet wird die Kalkulation in der Offerte; das Original speichert sie im
// Auftrag nie (W-07), seine Werkzeugleiste verweist auf die Tabellen der Offerte (2.3). Die Zeile
// «Profit» bleibt wie in der Offerte verborgen. Das Original blendet das Raster der Zeilen aus
// (dgrCalculationGrid, visible="false"); der Entwurf (2.2, 8.3) zeigt sie lesend.

const volumeFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 1, maximumFractionDigits: 1 })
const quantityFormat = new Intl.NumberFormat('de-CH', { maximumFractionDigits: 2 })
const rateFormat = new Intl.NumberFormat('de-CH', { maximumFractionDigits: 6 })

const zeroBlank = (value: number, format: (value: number) => string) => (value === 0 ? '' : format(value))

export function CalculationTab(props: OrderTabProps) {
  const { orderId } = props
  const listQuery = useQuery({ queryKey: orderCarriersQueryKey(orderId), queryFn: () => orderCarrierApi.list(orderId) })
  const carriers = listQuery.data?.orderId === orderId ? listQuery.data.carriers : []
  const { values: carrierTypes } = useOfferTypeValues(carrierTypeGroup)
  const vatCodes = useVatCodes(listQuery.data?.orderDate ?? '')
  const currencies = useCurrencies()

  const [selectedId, setSelectedId] = useState<string | null>(null)
  const selected = carriers.find((carrier) => carrier.id === selectedId) ?? carriers[0] ?? null

  const vatName = (id: string | null) => (id === null ? '' : (vatCodes.find((code) => code.vatCodeId === id)?.name ?? ''))
  const currencyCode = (id: string | null) => (id === null ? '' : (currencies.find((currency) => currency.id === id)?.isoCode ?? ''))

  return (
    <div className="flex flex-col gap-5">
      <Section title="Verkehrsträger" hint="Aus der Offerte übernommen; Änderungen an der Kalkulation erfolgen in der Offerte.">
        {listQuery.error && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{(listQuery.error as Error).message}</p>
          </Banner>
        )}
        <div className="max-h-64 overflow-auto">
          <Table dense singleLine className="min-w-[104rem]">
            <TableHead>
              <tr>
                <Th className="w-14" numeric>
                  Sort
                </Th>
                <Th className="w-36">Verkehrsträger</Th>
                <Th>Beschreibung</Th>
                <Th className="w-28" numeric>
                  Volumen (m³)
                </Th>
                <Th className="w-28" numeric>
                  Betrag FW
                </Th>
                <Th className="w-28" numeric>
                  Betrag CHF
                </Th>
                <Th className="w-20" numeric>
                  Marge %
                </Th>
                <Th className="w-28" numeric>
                  Marge CHF
                </Th>
                <Th className="w-28" numeric>
                  Preis VK CHF
                </Th>
                <Th className="w-28" numeric>
                  Gesamt CHF
                </Th>
                <Th className="w-28">MwSt.</Th>
                <Th className="w-24" numeric>
                  ef. Menge
                </Th>
                <Th className="w-28" numeric>
                  ef. Betrag
                </Th>
                <Th className="w-14 text-center">Aktiv</Th>
                <Th className="w-24 text-center">genehmigt</Th>
              </tr>
            </TableHead>
            <tbody>
              {carriers.map((carrier) => {
                const isSelected = selected?.id === carrier.id
                return (
                  <Tr key={carrier.id} selected={isSelected} muted={!carrier.isActive}>
                    <Td flush>
                      <CellButton selected={isSelected} onClick={() => setSelectedId(carrier.id)}>
                        <span className="tabular-nums">{carrier.sortOrder}</span>
                      </CellButton>
                    </Td>
                    <Td>{typeLabel(carrierTypes, carrier.carrierTypeNumber)}</Td>
                    <Td>{carrier.description}</Td>
                    <Td numeric>{zeroBlank(carrier.volumeM3, (value) => volumeFormat.format(value))}</Td>
                    <Td numeric>{formatAmount(carrier.amountForeign)}</Td>
                    <Td numeric>{formatAmount(carrier.amount)}</Td>
                    <Td numeric>{formatAmount(carrier.profitPercent)}</Td>
                    <Td numeric>{formatAmount(carrier.profitAmount)}</Td>
                    <Td numeric>{formatAmount(carrier.sellPrice)}</Td>
                    <Td numeric>{formatAmount(carrier.sellAmount)}</Td>
                    <Td>{vatName(carrier.vatCodeId)}</Td>
                    <Td numeric>{zeroBlank(carrier.actualQuantity, (value) => quantityFormat.format(value))}</Td>
                    <Td numeric>{formatAmount(carrier.actualAmount)}</Td>
                    <Td className="text-center">
                      <Checkbox aria-label={`Verkehrsträger ${carrier.sortOrder}: Aktiv`} checked={carrier.isActive} disabled />
                    </Td>
                    <Td className="text-center">
                      <Checkbox aria-label={`Verkehrsträger ${carrier.sortOrder}: genehmigt`} checked={carrier.isApproved} disabled />
                    </Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {!listQuery.isLoading && carriers.length === 0 && <ListMessage dense>Keine Verkehrsträger.</ListMessage>}
          {listQuery.isLoading && <ListMessage dense loading>Lädt …</ListMessage>}
        </div>
      </Section>

      {selected !== null && <CalculationLines orderId={orderId} carrier={selected} vatName={vatName} currencyCode={currencyCode} />}
    </div>
  )
}

function CalculationLines(props: {
  orderId: string
  carrier: OrderCarrier
  vatName: (id: string | null) => string
  currencyCode: (id: string | null) => string
}) {
  const { orderId, carrier } = props
  const query = useQuery({
    queryKey: [...orderCarrierCalculationQueryKey(orderId, carrier.id), carrier.version],
    queryFn: () => orderCarrierApi.calculation(orderId, carrier.id),
  })
  const lines = (query.data?.carrierId === carrier.id ? query.data.lines : []).filter((line) => line.kind !== profitLineKind)
  const agentIds = [...new Set(lines.map((line) => line.agentCustomerId).filter((id): id is string => id !== null))].sort()
  const agents = useQuery({
    queryKey: customerOptionsByIdsQueryKey(agentIds),
    queryFn: () => customerApi.optionsByIds(agentIds),
    enabled: agentIds.length > 0,
  })
  const agentName = (id: string | null) => (id === null ? '' : (agents.data?.find((entry) => entry.id === id)?.name ?? '…'))

  return (
    <Section title="Kalkulationsschema">
      {query.error && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{(query.error as Error).message}</p>
        </Banner>
      )}
      <div className="overflow-auto">
        <Table dense singleLine className="min-w-[126rem]">
          <TableHead>
            <tr>
              <Th>Beschreibung</Th>
              <Th className="w-40">Agent</Th>
              <Th className="w-20">Währung</Th>
              <Th className="w-16">Calc</Th>
              <Th className="w-20" numeric>
                Menge
              </Th>
              <Th className="w-24" numeric>
                Kurs
              </Th>
              <Th className="w-28" numeric>
                Preis FW
              </Th>
              <Th className="w-28" numeric>
                Betrag FW
              </Th>
              <Th className="w-28" numeric>
                Preis CHF
              </Th>
              <Th className="w-28" numeric>
                Betrag CHF
              </Th>
              <Th className="w-20" numeric>
                Marge %
              </Th>
              <Th className="w-28" numeric>
                Marge CHF
              </Th>
              <Th className="w-28" numeric>
                Preis VK CHF
              </Th>
              <Th className="w-28" numeric>
                Gesamt CHF
              </Th>
              <Th className="w-28">MwSt.</Th>
              <Th className="w-24" numeric>
                ef. Menge
              </Th>
              <Th className="w-28" numeric>
                ef. Betrag
              </Th>
              <Th className="w-24 text-center">inkludiert</Th>
            </tr>
          </TableHead>
          <tbody>
            {lines.map((line) => (
              <Tr key={line.id} group={line.kind !== 0}>
                <Td>{line.description}</Td>
                <Td>{agentName(line.agentCustomerId)}</Td>
                <Td>{props.currencyCode(line.currencyId)}</Td>
                <Td>{line.calcCode}</Td>
                <Td numeric>{zeroBlank(line.quantity, (value) => quantityFormat.format(value))}</Td>
                <Td numeric>{zeroBlank(line.exchangeRate, (value) => rateFormat.format(value))}</Td>
                <Td numeric>{formatAmount(line.priceForeign)}</Td>
                <Td numeric>{formatAmount(line.amountForeign)}</Td>
                <Td numeric>{formatAmount(line.price)}</Td>
                <Td numeric>{formatAmount(line.amount)}</Td>
                <Td numeric>{formatAmount(line.marginPercent)}</Td>
                <Td numeric>{formatAmount(line.marginAmount)}</Td>
                <Td numeric>{formatAmount(line.salesPrice)}</Td>
                <Td numeric>{formatAmount(line.salesAmount)}</Td>
                <Td>{props.vatName(line.vatCodeId)}</Td>
                <Td numeric>{zeroBlank(line.actualQuantity, (value) => quantityFormat.format(value))}</Td>
                <Td numeric>{formatAmount(line.actualAmount)}</Td>
                <Td className="text-center">
                  <Checkbox aria-label={`${line.description}: inkludiert`} checked={line.isIncluded} disabled />
                </Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {!query.isLoading && lines.length === 0 && <ListMessage dense>Dieser Verkehrsträger hat keine Kalkulation aus der Offerte.</ListMessage>}
        {query.isLoading && <ListMessage dense loading>Lädt …</ListMessage>}
      </div>
      <FieldHint>Die Kalkulation stammt aus der Offerte und lässt sich im Auftrag nicht bearbeiten.</FieldHint>
    </Section>
  )
}
