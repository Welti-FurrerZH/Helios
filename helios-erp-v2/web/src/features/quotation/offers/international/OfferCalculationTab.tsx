import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import {
  Banner,
  BannerAction,
  Button,
  CellButton,
  Checkbox,
  Dialog,
  DialogActions,
  Label,
  ListMessage,
  NumberInput,
  Section,
  Select,
  Table,
  TableHead,
  Td,
  TextInput,
  Th,
  Tr,
} from '../../../../components/ui'
import { m3ToCuft, m3ToWeightCuft } from '../../../../lib/freightUnits'
import { customerApi, customerOptionsByIdsQueryKey } from '../../../customer/customers/customerApi'
import { calculationTemplateApi } from '../../calculationtemplates/calculationTemplateApi'
import { AddressPicker } from '../OfferAddressBox'
import { type OfferPartProps, useOfferPartUnsaved } from '../offerTypes'
import { carrierTypeOptions, storeCarrier, toApiError, useCarrierTypes, useCurrencies, useOfferCarriers, useVatCodes } from './carrierShared'
import {
  calculationCostSource,
  calculationLineKind,
  carrierDataOf,
  formatAmount,
  formatInput,
  lineDataOf,
  type MarginOverrideKind,
  marginOverrideKind,
  newCarrierData,
  type OfferCalculationLine,
  type OfferCalculationLineData,
  type OfferCarrier,
  type OfferCarrierData,
  offerCarrierApi,
  offerCarrierLimits,
  offerCarriersQueryKey,
  parseDecimal,
} from './offerCarrierApi'

// Reiter «International Kalkulation» der Offerte (Quotation.resolved.xml:2255-2351; Entwurf 4.7).
// Oben die Verkehrsträger mit ihren Summen, «Drucken», «Aktiv» und «genehmigt»; unten die
// Kalkulation des gewählten Verkehrsträgers mit «Kalkulationsschema» / «Hinzufügen» und «neue
// Zeile». Jede Zeile wird beim Verlassen einer geänderten Zelle sofort gespeichert; der Server
// rechnet den ganzen Verkehrsträger neu und liefert ihn zurück. Die Zeile «Profit» bleibt wie im
// Original verborgen; an der Zeile «Total» lassen sich Marge %, Marge CHF und Gesamt CHF von Hand
// setzen (0 hebt den Handwert auf). Die MwSt. ist eine eigene Summe und steckt nicht im Gesamt.

/** Eingaben einer Zeile als Text, so wie der Benutzer sie tippt. */
interface LineDraft {
  description: string
  agentCustomerId: string | null
  currencyId: string | null
  calcCode: string
  quantity: string
  exchangeRate: string
  priceForeign: string
  amountForeign: string
  price: string
  amount: string
  marginPercent: string
  isMarginPercentManual: boolean
  salesPrice: string
  vatCodeId: string | null
  actualQuantity: string
  actualAmount: string
  isIncluded: boolean
}

type NumberField = 'quantity' | 'exchangeRate' | 'priceForeign' | 'amountForeign' | 'price' | 'amount' | 'marginPercent' | 'salesPrice' | 'actualQuantity' | 'actualAmount'

/** Nachkommastellen je Feld (Spalten der Datenbank; Kurs wie im Modul Finanzen). */
const decimalsOf: Record<NumberField, number> = {
  quantity: 2,
  exchangeRate: 4,
  priceForeign: 4,
  amountForeign: 2,
  price: 4,
  amount: 2,
  marginPercent: 2,
  salesPrice: 4,
  actualQuantity: 2,
  actualAmount: 2,
}

const labelOf: Record<NumberField, string> = {
  quantity: 'Menge',
  exchangeRate: 'Kurs',
  priceForeign: 'Preis FW',
  amountForeign: 'Betrag FW',
  price: 'Preis CHF',
  amount: 'Betrag CHF',
  marginPercent: 'Marge %',
  salesPrice: 'Preis VK CHF',
  actualQuantity: 'ef. Menge',
  actualAmount: 'ef. Betrag',
}

const lineDraftOf = (line: OfferCalculationLine): LineDraft => ({
  description: line.description,
  agentCustomerId: line.agentCustomerId,
  currencyId: line.currencyId,
  calcCode: line.calcCode,
  quantity: formatInput(line.quantity, 2, true),
  exchangeRate: formatInput(line.exchangeRate, 4),
  priceForeign: formatInput(line.priceForeign, 4, true),
  amountForeign: formatInput(line.amountForeign, 2, true),
  price: formatInput(line.price, 4, true),
  amount: formatInput(line.amount, 2, true),
  marginPercent: formatInput(line.marginPercent, 2, true),
  isMarginPercentManual: line.isMarginPercentManual,
  salesPrice: formatInput(line.salesPrice, 4, true),
  vatCodeId: line.vatCodeId,
  actualQuantity: formatInput(line.actualQuantity, 2, true),
  actualAmount: formatInput(line.actualAmount, 2, true),
  isIncluded: line.isIncluded,
})

/** Eingaben für die API; die erste fehlerhafte Zahl als Meldung, sonst `null`. */
function toLineData(line: OfferCalculationLine, draft: LineDraft): { data: OfferCalculationLineData | null; error: string | null } {
  const numbers = {} as Record<NumberField, number>
  for (const field of Object.keys(decimalsOf) as NumberField[]) {
    const value = parseDecimal(draft[field], decimalsOf[field], field !== 'exchangeRate')
    if (value === null) {
      return { data: null, error: `${labelOf[field]}: bitte eine Zahl mit höchstens ${decimalsOf[field]} Nachkommastellen eingeben.` }
    }
    numbers[field] = value
  }
  return {
    error: null,
    data: {
      ...lineDataOf(line),
      description: draft.description.trim(),
      agentCustomerId: draft.agentCustomerId,
      currencyId: draft.currencyId,
      calcCode: draft.calcCode.trim(),
      ...numbers,
      isMarginPercentManual: draft.isMarginPercentManual && numbers.marginPercent !== 0,
      vatCodeId: draft.vatCodeId,
      isIncluded: draft.isIncluded,
    },
  }
}

const sameJson = (a: unknown, b: unknown): boolean => JSON.stringify(a) === JSON.stringify(b)

export function OfferCalculationTab(props: OfferPartProps) {
  const { offerId, readOnly } = props
  const queryClient = useQueryClient()
  const query = useOfferCarriers(offerId, props.reloadKey)
  const list = query.data
  const carriers = useMemo(() => list?.carriers ?? [], [list])
  const editable = !readOnly && (list?.isOfferEditable ?? false)
  const { carrierTypes } = useCarrierTypes()
  const currencies = useCurrencies()
  const vatCodes = useVatCodes(list?.offerDate ?? props.offerDate)

  const [selectedId, setSelectedId] = useState<string | null>(null)
  const selected = carriers.find((carrier) => carrier.id === selectedId) ?? carriers[0] ?? null
  const [error, setError] = useState<ReturnType<typeof toApiError> | null>(null)
  /** Eingaben je Zeile; fehlt ein Eintrag, gilt der gelesene Stand. */
  const [lineDrafts, setLineDrafts] = useState<Record<string, LineDraft>>({})
  const [lineErrors, setLineErrors] = useState<Record<string, string>>({})
  /** Eingaben in der Liste der Verkehrsträger (Beschreibung, Volumen). */
  const [carrierDrafts, setCarrierDrafts] = useState<Record<string, { description: string; volumeM3: string }>>({})
  /** Handwerte am Total als Text, solange getippt wird. */
  const [totalDraft, setTotalDraft] = useState<{ carrierId: string; kind: MarginOverrideKind; text: string } | null>(null)
  const [templateId, setTemplateId] = useState('')
  const [stageLine, setStageLine] = useState<OfferCalculationLine | null>(null)
  const [agentLine, setAgentLine] = useState<OfferCalculationLine | null>(null)

  // Wechsel der Offerte (der Rahmen hat vorher nachgefragt): Wahl und Eingaben gehörten zur bisherigen.
  const [draftOfferId, setDraftOfferId] = useState(offerId)
  if (draftOfferId !== offerId) {
    setDraftOfferId(offerId)
    setSelectedId(null)
    setError(null)
    setLineDrafts({})
    setLineErrors({})
    setCarrierDrafts({})
    setTotalDraft(null)
    setTemplateId('')
    setStageLine(null)
    setAgentLine(null)
  }
  useOfferPartUnsaved(
    props,
    'internationalCalculation',
    Object.keys(lineDrafts).length > 0 || Object.keys(carrierDrafts).length > 0 || totalDraft !== null,
  )

  const templates = useQuery({
    queryKey: ['quotation', 'calculation-templates', 'options', selected?.carrierTypeNumber ?? 0],
    queryFn: () => calculationTemplateApi.options(selected?.carrierTypeNumber ?? 0),
    enabled: selected !== null,
  })

  // Namen der Agenten, gebündelt für alle Zeilen (Vertrag K-2).
  const agentIds = useMemo(
    () => [...new Set(carriers.flatMap((carrier) => carrier.lines.map((line) => line.agentCustomerId)).filter((id): id is string => id !== null))].sort(),
    [carriers],
  )
  const agents = useQuery({
    queryKey: customerOptionsByIdsQueryKey(agentIds),
    queryFn: () => customerApi.optionsByIds(agentIds),
    enabled: agentIds.length > 0,
  })
  const agentName = (id: string | null) => (id === null ? '' : (agents.data?.find((entry) => entry.id === id)?.name ?? '…'))

  const onSaved = (saved: OfferCarrier) => {
    storeCarrier(queryClient, offerId, saved)
    setError(null)
  }
  const onFailed = (failure: unknown) => setError(toApiError(failure))

  // ---- Verkehrsträger --------------------------------------------------------------

  const updateCarrier = useMutation({
    mutationFn: (job: { carrier: OfferCarrier; data: OfferCarrierData }) => offerCarrierApi.update(offerId, job.carrier.id, job.carrier.version, job.data),
    onSuccess: (saved) => {
      onSaved(saved)
      setCarrierDrafts(({ [saved.id]: _, ...rest }) => rest)
    },
    onError: onFailed,
  })
  const createCarrier = useMutation({
    mutationFn: () => offerCarrierApi.create(offerId, newCarrierData(0)),
    onSuccess: (created) => {
      onSaved(created)
      setSelectedId(created.id)
    },
    onError: onFailed,
  })
  const copyCarrier = useMutation({
    mutationFn: (carrier: OfferCarrier) => offerCarrierApi.copy(offerId, carrier.id),
    onSuccess: (copy) => {
      onSaved(copy)
      setSelectedId(copy.id)
    },
    onError: onFailed,
  })
  const approve = useMutation({
    mutationFn: (job: { carrier: OfferCarrier; isApproved: boolean }) => offerCarrierApi.approve(offerId, job.carrier.id, job.isApproved),
    onSuccess: onSaved,
    onError: onFailed,
  })

  const changeCarrier = (carrier: OfferCarrier, changes: Partial<OfferCarrierData>) => {
    const data = { ...carrierDataOf(carrier), ...changes }
    if (!sameJson(data, carrierDataOf(carrier))) {
      updateCarrier.mutate({ carrier, data })
    }
  }

  const commitCarrierRow = (carrier: OfferCarrier) => {
    const draft = carrierDrafts[carrier.id]
    if (draft === undefined) {
      return
    }
    const volume = parseDecimal(draft.volumeM3, 2, false)
    if (volume === null) {
      setError(toApiError(new Error('Volumen (m³): bitte eine Zahl ab 0 mit höchstens zwei Nachkommastellen eingeben.')))
      return
    }
    const changes: Partial<OfferCarrierData> = { description: draft.description.trim() }
    if (volume !== carrier.volumeM3) {
      // Wie im Reiter «International»: cu.ft. und Gewicht folgen dem Volumen (lib/freightUnits).
      Object.assign(changes, { volumeM3: volume, volumeCuft: m3ToCuft(volume), weightCuft: m3ToWeightCuft(volume) })
    }
    const data = { ...carrierDataOf(carrier), ...changes }
    if (sameJson(data, carrierDataOf(carrier))) {
      setCarrierDrafts(({ [carrier.id]: _, ...rest }) => rest)
      return
    }
    updateCarrier.mutate({ carrier, data })
  }

  // ---- Kalkulation -------------------------------------------------------------------

  const createCalculation = useMutation({
    mutationFn: (job: { carrier: OfferCarrier; templateId: string }) => offerCarrierApi.createCalculation(offerId, job.carrier.id, job.templateId),
    onSuccess: (saved) => {
      onSaved(saved)
      setTemplateId('')
    },
    onError: onFailed,
  })
  const addLine = useMutation({
    mutationFn: (carrier: OfferCarrier) => offerCarrierApi.addLine(offerId, carrier.id),
    onSuccess: onSaved,
    onError: onFailed,
  })
  const updateLine = useMutation({
    mutationFn: (job: { carrier: OfferCarrier; line: OfferCalculationLine; data: OfferCalculationLineData }) =>
      offerCarrierApi.updateLine(offerId, job.carrier.id, job.line.id, job.line.version, job.data),
    onSuccess: (saved, job) => {
      onSaved(saved)
      setLineDrafts(({ [job.line.id]: _, ...rest }) => rest)
    },
    onError: onFailed,
  })
  const removeLine = useMutation({
    mutationFn: (job: { carrier: OfferCarrier; line: OfferCalculationLine }) => offerCarrierApi.removeLine(offerId, job.carrier.id, job.line.id, job.line.version),
    onSuccess: onSaved,
    onError: onFailed,
  })
  const setMargin = useMutation({
    mutationFn: (job: { carrier: OfferCarrier; kind: MarginOverrideKind; value: number }) => offerCarrierApi.setMargin(offerId, job.carrier.id, job.kind, job.value),
    onSuccess: (saved) => {
      onSaved(saved)
      setTotalDraft(null)
    },
    onError: onFailed,
  })
  const setStages = useMutation({
    mutationFn: (job: { carrier: OfferCarrier; line: OfferCalculationLine; stageIds: string[] }) =>
      offerCarrierApi.setLineStages(offerId, job.carrier.id, job.line.id, job.line.version, job.stageIds),
    onSuccess: (saved) => {
      onSaved(saved)
      setStageLine(null)
    },
    onError: onFailed,
  })

  const busy =
    updateCarrier.isPending ||
    createCarrier.isPending ||
    copyCarrier.isPending ||
    approve.isPending ||
    createCalculation.isPending ||
    addLine.isPending ||
    updateLine.isPending ||
    removeLine.isPending ||
    setMargin.isPending ||
    setStages.isPending

  const calculationLocked = selected === null || !editable || selected.isCalculationLocked
  const draftOfLine = (line: OfferCalculationLine) => lineDrafts[line.id] ?? lineDraftOf(line)

  const setLine = (line: OfferCalculationLine, changes: Partial<LineDraft>) =>
    setLineDrafts((drafts) => ({ ...drafts, [line.id]: { ...(drafts[line.id] ?? lineDraftOf(line)), ...changes } }))

  /** Speichert die Zeile, wenn sich gegenüber dem gelesenen Stand etwas geändert hat. */
  const commitLine = (line: OfferCalculationLine, next?: LineDraft) => {
    if (selected === null || calculationLocked) {
      return
    }
    const draft = next ?? lineDrafts[line.id]
    if (draft === undefined) {
      return
    }
    const { data, error: message } = toLineData(line, draft)
    setLineErrors(({ [line.id]: _, ...rest }) => (message === null ? rest : { ...rest, [line.id]: message }))
    if (data === null) {
      return
    }
    if (sameJson(data, lineDataOf(line))) {
      setLineDrafts(({ [line.id]: _, ...rest }) => rest)
      return
    }
    updateLine.mutate({ carrier: selected, line, data })
  }

  const changeLineNow = (line: OfferCalculationLine, changes: Partial<LineDraft>) => {
    const next = { ...draftOfLine(line), ...changes }
    setLine(line, changes)
    commitLine(line, next)
  }

  const commitTotal = (carrier: OfferCarrier) => {
    if (totalDraft === null || totalDraft.carrierId !== carrier.id || calculationLocked) {
      setTotalDraft(null)
      return
    }
    const decimals = 2
    const value = parseDecimal(totalDraft.text, decimals)
    if (value === null) {
      setError(toApiError(new Error('Bitte eine Zahl mit höchstens zwei Nachkommastellen eingeben.')))
      return
    }
    const current = carrier.marginOverrideKind === totalDraft.kind ? carrier.marginOverrideValue : null
    if (current === value || (current === null && value === 0)) {
      setTotalDraft(null)
      return
    }
    setMargin.mutate({ carrier, kind: totalDraft.kind, value })
  }

  const reload = () => {
    setLineDrafts({})
    setCarrierDrafts({})
    setTotalDraft(null)
    setError(null)
    void queryClient.invalidateQueries({ queryKey: offerCarriersQueryKey(offerId) })
  }

  const limit = list?.approvalLimit ?? null
  const mayApprove = (carrier: OfferCarrier) =>
    editable && (list?.approvalAvailable ?? false) && limit !== null && carrier.salesAmount + carrier.extrasSalesAmount <= limit
  const approveTitle = (carrier: OfferCarrier): string | undefined => {
    if (!(list?.approvalAvailable ?? false)) {
      return 'Die Freigabegrenzen sind nicht erreichbar.'
    }
    if (limit === null) {
      return 'Sie haben für Offerten dieses Bereichs keine Freigabegrenze.'
    }
    return carrier.salesAmount + carrier.extrasSalesAmount > limit ? 'Ihre Freigabegrenze reicht für Verkauf und Zusätze nicht aus.' : undefined
  }

  const visibleLines = (selected?.lines ?? []).filter((line) => line.kind !== calculationLineKind.profit)
  const stagesOf = (line: OfferCalculationLine) =>
    (list?.stages ?? []).filter((stage) => line.stageIds.includes(stage.id)).map((stage) => stage.number)

  const numberCell = (line: OfferCalculationLine, draft: LineDraft, field: NumberField, locked: boolean) => (
    <Td>
      <NumberInput
        inputMode="decimal"
        maxLength={20}
        className="min-w-20"
        aria-label={`${line.description || 'Zeile'}: ${labelOf[field]}`}
        readOnly={locked}
        disabled={calculationLocked}
        value={draft[field]}
        onChange={(event) => setLine(line, field === 'marginPercent' ? { marginPercent: event.target.value, isMarginPercentManual: true } : { [field]: event.target.value } as Partial<LineDraft>)}
        onBlur={() => commitLine(line)}
      />
    </Td>
  )

  const totalCell = (carrier: OfferCarrier, kind: MarginOverrideKind, value: number, label: string) => {
    const typing = totalDraft !== null && totalDraft.carrierId === carrier.id && totalDraft.kind === kind
    const manual = carrier.marginOverrideKind === kind
    return (
      <Td tone={manual ? 'changed' : undefined}>
        <NumberInput
          inputMode="decimal"
          maxLength={20}
          className="min-w-20"
          aria-label={`Total: ${label}`}
          title={manual ? 'Von Hand gesetzt; 0 hebt den Handwert auf.' : 'Von Hand setzen'}
          disabled={calculationLocked}
          value={typing ? totalDraft.text : formatInput(value, 2)}
          onChange={(event) => setTotalDraft({ carrierId: carrier.id, kind, text: event.target.value })}
          onBlur={() => commitTotal(carrier)}
        />
      </Td>
    )
  }

  return (
    <div className="flex flex-col gap-5 p-4">
      {(error ?? query.error) && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{(error ?? (query.error as Error)).message}</p>
          {error !== null && error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {error?.isConflict && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
        </Banner>
      )}

      {/* Oben: die Verkehrsträger (dgrQuotationCarrier). */}
      <Section
        title="Verkehrsträger"
        addon={
          <span className="flex gap-2">
            <Button size="sm" icon="plus" onClick={() => createCarrier.mutate()} disabled={!editable || busy}>
              Neu
            </Button>
            <Button
              size="sm"
              icon="copy"
              onClick={() => selected !== null && copyCarrier.mutate(selected)}
              disabled={!editable || busy || selected === null}
              title="Kopiert den gewählten Verkehrsträger mit seiner Kalkulation."
            >
              Kopieren mit Kalkulation
            </Button>
            {busy && <span className="self-center">Speichert …</span>}
          </span>
        }
      >
        <div className="max-h-64 overflow-auto">
          <Table dense>
            <TableHead>
              <tr>
                <Th className="w-12" numeric>
                  Sort
                </Th>
                <Th className="w-16 text-center">Drucken</Th>
                <Th className="w-40">Verkehrsträger</Th>
                <Th>Beschreibung</Th>
                <Th className="w-24" numeric>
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
                  Gesamt CHF
                </Th>
                <Th className="w-28" numeric title="Gesamt der nicht inkludierten Zeilen">
                  Zusätze CHF
                </Th>
                <Th className="w-24" numeric title="Eigene Summe; nicht im Gesamt enthalten">
                  MwSt. CHF
                </Th>
                <Th className="w-14 text-center">Aktiv</Th>
                <Th className="w-20 text-center">genehmigt</Th>
              </tr>
            </TableHead>
            <tbody>
              {carriers.map((carrier) => {
                const isSelected = selected?.id === carrier.id
                const draft = carrierDrafts[carrier.id] ?? { description: carrier.description, volumeM3: formatInput(carrier.volumeM3, 2, true) }
                const rowDisabled = !editable || busy
                return (
                  <Tr key={carrier.id} selected={isSelected} muted={!carrier.isActive}>
                    <Td flush>
                      <CellButton selected={isSelected} onClick={() => setSelectedId(carrier.id)}>
                        <span className="tabular-nums">{carrier.sortOrder}</span>
                      </CellButton>
                    </Td>
                    <Td className="text-center">
                      <Checkbox
                        aria-label={`Verkehrsträger ${carrier.sortOrder}: Drucken`}
                        disabled={rowDisabled}
                        checked={carrier.isPrint}
                        onChange={(checked) => changeCarrier(carrier, { isPrint: checked })}
                      />
                    </Td>
                    <Td>
                      <Select
                        aria-label={`Verkehrsträger ${carrier.sortOrder}: Verkehrsträger`}
                        disabled={rowDisabled}
                        value={String(carrier.carrierTypeNumber)}
                        onChange={(event) => changeCarrier(carrier, { carrierTypeNumber: Number(event.target.value) })}
                      >
                        <option value="0">(kein)</option>
                        {carrierTypeOptions(carrierTypes, carrier.carrierTypeNumber).map((option) => (
                          <option key={option.value} value={option.value}>
                            {option.label}
                          </option>
                        ))}
                      </Select>
                    </Td>
                    <Td>
                      <TextInput
                        aria-label={`Verkehrsträger ${carrier.sortOrder}: Beschreibung`}
                        maxLength={offerCarrierLimits.description}
                        disabled={rowDisabled}
                        value={draft.description}
                        onChange={(event) => setCarrierDrafts((drafts) => ({ ...drafts, [carrier.id]: { ...draft, description: event.target.value } }))}
                        onBlur={() => commitCarrierRow(carrier)}
                      />
                    </Td>
                    <Td>
                      <NumberInput
                        aria-label={`Verkehrsträger ${carrier.sortOrder}: Volumen (m³)`}
                        inputMode="decimal"
                        maxLength={14}
                        disabled={rowDisabled}
                        value={draft.volumeM3}
                        onChange={(event) => setCarrierDrafts((drafts) => ({ ...drafts, [carrier.id]: { ...draft, volumeM3: event.target.value } }))}
                        onBlur={() => commitCarrierRow(carrier)}
                      />
                    </Td>
                    <Td numeric>{formatAmount(carrier.costAmountForeign)}</Td>
                    <Td numeric>{formatAmount(carrier.costAmount)}</Td>
                    <Td numeric>{formatAmount(carrier.marginPercent)}</Td>
                    <Td numeric>{formatAmount(carrier.marginAmount)}</Td>
                    <Td numeric>{formatAmount(carrier.salesAmount)}</Td>
                    <Td numeric>{formatAmount(carrier.extrasSalesAmount)}</Td>
                    <Td numeric>{formatAmount(carrier.vatAmount)}</Td>
                    <Td className="text-center">
                      <Checkbox
                        aria-label={`Verkehrsträger ${carrier.sortOrder}: Aktiv`}
                        disabled={rowDisabled}
                        checked={carrier.isActive}
                        onChange={(checked) => changeCarrier(carrier, { isActive: checked })}
                      />
                    </Td>
                    <Td className="text-center">
                      <Checkbox
                        aria-label={`Verkehrsträger ${carrier.sortOrder}: genehmigt`}
                        title={approveTitle(carrier)}
                        disabled={busy || !mayApprove(carrier)}
                        checked={carrier.isApproved}
                        onChange={(checked) => approve.mutate({ carrier, isApproved: checked })}
                      />
                    </Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {query.isLoading && <ListMessage loading>Lädt …</ListMessage>}
          {!query.isLoading && carriers.length === 0 && <ListMessage>Noch kein Verkehrsträger erfasst.</ListMessage>}
        </div>
      </Section>

      {/* Unten: Kalkulation des gewählten Verkehrsträgers (dgrCalculationGrid). */}
      {selected !== null && (
        <Section
          title={`Kalkulation Verkehrsträger ${selected.sortOrder}`}
          addon={
            selected.isApproved
              ? 'genehmigt – die Kalkulation ist gesperrt'
              : !selected.isActive
                ? 'nicht aktiv – «Aktiv» setzen, um die Kalkulation zu ändern'
                : undefined
          }
        >
          <div className="mb-3 flex flex-wrap items-center gap-2">
            <Label htmlFor="offer-calculation-template">Kalkulationsschema</Label>
            <Select
              id="offer-calculation-template"
              className="w-72"
              disabled={calculationLocked || selected.lines.length > 0 || busy}
              value={templateId}
              onChange={(event) => setTemplateId(event.target.value)}
            >
              <option value="">(wählen)</option>
              {(templates.data ?? []).map((template) => (
                <option key={template.id} value={template.id}>
                  {template.name}
                </option>
              ))}
            </Select>
            <Button
              size="sm"
              onClick={() => createCalculation.mutate({ carrier: selected, templateId })}
              disabled={calculationLocked || selected.lines.length > 0 || templateId === '' || busy}
              title={selected.lines.length > 0 ? 'Ein Schema lässt sich nur einem Verkehrsträger ohne Zeilen hinzufügen.' : undefined}
            >
              Hinzufügen
            </Button>
            <Button size="sm" icon="plus" className="ml-4" onClick={() => addLine.mutate(selected)} disabled={calculationLocked || busy}>
              neue Zeile
            </Button>
          </div>

          {(list?.warnings ?? []).length > 0 && (
            <Banner tone="warning" role="status" card>
              <ul className="text-xs">
                {(list?.warnings ?? []).map((warning) => (
                  <li key={warning}>{warning}</li>
                ))}
              </ul>
            </Banner>
          )}
          {Object.keys(lineErrors).length > 0 && (
            <Banner tone="error" role="alert" card>
              <ul className="text-xs">
                {Object.entries(lineErrors).map(([key, message]) => (
                  <li key={key}>{message}</li>
                ))}
              </ul>
            </Banner>
          )}

          <div className="overflow-auto">
            <Table dense>
              <TableHead>
                <tr>
                  <Th className="min-w-40">Beschreibung</Th>
                  <Th className="min-w-36">Agent</Th>
                  <Th className="min-w-24">Währung</Th>
                  <Th className="min-w-16">Calc</Th>
                  <Th numeric>Menge</Th>
                  <Th numeric>Kurs</Th>
                  <Th numeric>Preis FW</Th>
                  <Th numeric>Betrag FW</Th>
                  <Th numeric>Preis CHF</Th>
                  <Th numeric>Betrag CHF</Th>
                  <Th numeric>Marge %</Th>
                  <Th numeric>Marge CHF</Th>
                  <Th numeric>Preis VK CHF</Th>
                  <Th numeric>Gesamt CHF</Th>
                  <Th className="min-w-32">MwSt.</Th>
                  <Th numeric>ef. Menge</Th>
                  <Th numeric>ef. Betrag</Th>
                  <Th className="text-center">inkludiert</Th>
                  <Th />
                </tr>
              </TableHead>
              <tbody>
                {visibleLines.map((line) => {
                  const draft = draftOfLine(line)
                  const invalid = lineErrors[line.id] !== undefined
                  if (line.kind === calculationLineKind.total) {
                    return (
                      <Tr key={line.id} plain group>
                        <Td>
                          <TextInput
                            aria-label="Total: Beschreibung"
                            maxLength={offerCarrierLimits.lineDescription}
                            disabled={calculationLocked}
                            value={draft.description}
                            onChange={(event) => setLine(line, { description: event.target.value })}
                            onBlur={() => commitLine(line)}
                          />
                        </Td>
                        <Td colSpan={6} />
                        <Td numeric>{formatAmount(line.amountForeign)}</Td>
                        <Td />
                        <Td numeric>{formatAmount(line.amount)}</Td>
                        {totalCell(selected, marginOverrideKind.percent, selected.marginPercent, 'Marge %')}
                        {totalCell(selected, marginOverrideKind.amount, selected.marginAmount, 'Marge CHF')}
                        <Td />
                        {totalCell(selected, marginOverrideKind.salesAmount, selected.salesAmount, 'Gesamt CHF')}
                        <Td numeric>{formatAmount(line.vatAmount)}</Td>
                        <Td colSpan={4} />
                      </Tr>
                    )
                  }
                  const pricesLocked = draft.calcCode.trim() !== ''
                  const fromPositions = line.costSource !== calculationCostSource.manual
                  const stageNumbers = stagesOf(line)
                  return (
                    <Tr key={line.id} plain tone={invalid ? 'invalid' : lineDrafts[line.id] !== undefined ? 'changed' : undefined}>
                      <Td>
                        <div className="flex items-center gap-1">
                          <TextInput
                            aria-label="Beschreibung"
                            maxLength={offerCarrierLimits.lineDescription}
                            disabled={calculationLocked}
                            value={draft.description}
                            onChange={(event) => setLine(line, { description: event.target.value })}
                            onBlur={() => commitLine(line)}
                          />
                          {fromPositions && (
                            <Button
                              size="sm"
                              variant="ghost"
                              onClick={() => setStageLine(line)}
                              disabled={calculationLocked}
                              title={`Betrag aus den Positionen «${line.costSource === calculationCostSource.servicePositions ? 'Dienstleistung' : 'Verkauf'}» dieser Etappen`}
                            >
                              {stageNumbers.length === 0 ? 'Etappen …' : `Etappen ${stageNumbers.join(', ')}`}
                            </Button>
                          )}
                        </div>
                      </Td>
                      <Td>
                        <div className="flex items-center gap-1">
                          <span className="min-w-0 truncate">{agentName(draft.agentCustomerId)}</span>
                          <Button size="sm" variant="ghost" onClick={() => setAgentLine(line)} disabled={calculationLocked}>
                            {draft.agentCustomerId === null ? 'wählen' : 'ändern'}
                          </Button>
                        </div>
                      </Td>
                      <Td>
                        <Select
                          aria-label="Währung"
                          disabled={calculationLocked}
                          value={draft.currencyId ?? ''}
                          onChange={(event) =>
                            // Währung gewählt → Kurs am Offertdatum (der Server liest ihn bei Kurs 0; Entwurf 4.7).
                            changeLineNow(line, { currencyId: event.target.value === '' ? null : event.target.value, exchangeRate: '0' })
                          }
                        >
                          <option value="">CHF</option>
                          {currencies
                            .filter((currency) => !currency.isBaseCurrency)
                            .map((currency) => (
                              <option key={currency.id} value={currency.id}>
                                {currency.isoCode || currency.label}
                              </option>
                            ))}
                        </Select>
                      </Td>
                      <Td>
                        <TextInput
                          aria-label="Calc"
                          maxLength={offerCarrierLimits.calcCode}
                          className="min-w-14"
                          disabled={calculationLocked}
                          value={draft.calcCode}
                          onChange={(event) => setLine(line, { calcCode: event.target.value })}
                          onBlur={() => commitLine(line)}
                        />
                      </Td>
                      {numberCell(line, draft, 'quantity', false)}
                      {numberCell(line, draft, 'exchangeRate', false)}
                      {numberCell(line, draft, 'priceForeign', pricesLocked)}
                      {numberCell(line, draft, 'amountForeign', false)}
                      {numberCell(line, draft, 'price', pricesLocked)}
                      {numberCell(line, draft, 'amount', fromPositions)}
                      {numberCell(line, draft, 'marginPercent', false)}
                      <Td numeric>{formatAmount(line.marginAmount)}</Td>
                      {numberCell(line, draft, 'salesPrice', pricesLocked)}
                      <Td numeric>{formatAmount(line.salesAmount)}</Td>
                      <Td>
                        <Select
                          aria-label="MwSt."
                          disabled={calculationLocked}
                          value={draft.vatCodeId ?? ''}
                          onChange={(event) => changeLineNow(line, { vatCodeId: event.target.value === '' ? null : event.target.value })}
                        >
                          <option value="">(keine)</option>
                          {draft.vatCodeId !== null && !vatCodes.some((code) => code.vatCodeId === draft.vatCodeId) && (
                            <option value={draft.vatCodeId}>(unbekannt)</option>
                          )}
                          {vatCodes.map((code) => (
                            <option key={code.vatCodeId} value={code.vatCodeId}>
                              {code.name}
                              {code.percentage === null ? ' (kein Satz)' : ` ${code.percentage} %`}
                            </option>
                          ))}
                        </Select>
                      </Td>
                      {numberCell(line, draft, 'actualQuantity', false)}
                      {numberCell(line, draft, 'actualAmount', false)}
                      <Td className="text-center">
                        <Checkbox
                          aria-label="inkludiert"
                          disabled={calculationLocked}
                          checked={draft.isIncluded}
                          onChange={(checked) => changeLineNow(line, { isIncluded: checked })}
                        />
                      </Td>
                      <Td>
                        <Button
                          size="sm"
                          icon="trash"
                          aria-label="Zeile löschen"
                          title="Zeile löschen"
                          onClick={() => removeLine.mutate({ carrier: selected, line })}
                          disabled={calculationLocked || busy}
                        />
                      </Td>
                    </Tr>
                  )
                })}
              </tbody>
            </Table>
            {visibleLines.length === 0 && <ListMessage>Noch keine Kalkulation: ein Schema wählen und «Hinzufügen» oder «neue Zeile».</ListMessage>}
          </div>
          <p className="mt-2 text-xs text-ink-subtle">
            Preise mit «Calc» sind gesperrt. Ohne Währung gilt der Kurs 1; mit Währung liest der Server den Kurs am Offertdatum, wenn der Kurs leer
            oder 0 ist. Gesamt ohne MwSt.; die MwSt. steht als eigene Summe beim Verkehrsträger.
          </p>
        </Section>
      )}

      {stageLine !== null && selected !== null && (
        <StagesDialog
          stages={list?.stages ?? []}
          selected={stageLine.stageIds}
          busy={setStages.isPending}
          onCancel={() => setStageLine(null)}
          onSave={(stageIds) => setStages.mutate({ carrier: selected, line: stageLine, stageIds })}
        />
      )}

      {agentLine !== null && selected !== null && (
        <AgentDialog
          onCancel={() => setAgentLine(null)}
          onClear={() => {
            changeLineNow(agentLine, { agentCustomerId: null })
            setAgentLine(null)
          }}
          onPick={(customer) => {
            // Agent gewählt → Währung des Agenten, Kurs am Offertdatum (Entwurf 4.7, CM:530-549).
            changeLineNow(agentLine, { agentCustomerId: customer.id, currencyId: customer.currencyId, exchangeRate: '0' })
            setAgentLine(null)
          }}
        />
      )}
    </div>
  )
}

/** Dialog «Etappen»: welche Etappen den Betrag der Zeile füllen (Original `dlgQuotationTask`). */
function StagesDialog(props: {
  stages: { id: string; number: number; name: string }[]
  selected: string[]
  busy: boolean
  onCancel: () => void
  onSave: (stageIds: string[]) => void
}) {
  const [chosen, setChosen] = useState<string[]>(props.selected)
  return (
    <Dialog title="Etappen" size="md" dismissible={!props.busy} onClose={props.onCancel}>
      <div className="flex flex-col gap-2">
        {props.stages.length === 0 && <p className="text-sm text-ink-subtle">Die Offerte hat keine Etappen.</p>}
        {props.stages.map((stage) => (
          <Checkbox
            key={stage.id}
            checked={chosen.includes(stage.id)}
            onChange={(checked) => setChosen((ids) => (checked ? [...ids, stage.id] : ids.filter((id) => id !== stage.id)))}
          >
            {stage.number} {stage.name}
          </Checkbox>
        ))}
      </div>
      <DialogActions>
        <Button onClick={props.onCancel} disabled={props.busy}>
          Abbrechen
        </Button>
        <Button variant="primary" onClick={() => props.onSave(chosen)} disabled={props.busy}>
          {props.busy ? 'Speichert …' : 'Übernehmen'}
        </Button>
      </DialogActions>
    </Dialog>
  )
}

/**
 * Dialog «Agent»: eine Adresse mit dem Kennzeichen «Agent» suchen; gespeichert wird der Kunde zu
 * dieser Adresse (Original: Auswahl aus `usp_CUST_GetCustomerAgentList`).
 */
function AgentDialog(props: { onCancel: () => void; onClear: () => void; onPick: (customer: { id: string; currencyId: string | null }) => void }) {
  const [message, setMessage] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const pick = async (addressId: string) => {
    setBusy(true)
    setMessage(null)
    try {
      const page = await customerApi.options({ addressId, includeInactive: true, includeBlocked: true })
      const customer = page.items[0]
      if (customer === undefined) {
        setMessage('Zu dieser Adresse gibt es keinen Kunden.')
        return
      }
      props.onPick({ id: customer.id, currencyId: customer.currencyId })
    } catch (failure) {
      setMessage(toApiError(failure).message)
    } finally {
      setBusy(false)
    }
  }
  return (
    <Dialog title="Agent" size="md" dismissible={!busy} onClose={props.onCancel}>
      <AddressPicker inputId="offer-calculation-agent-search" label="Agent suchen" role="Agent" disabled={busy} onPick={(address) => void pick(address.id)} />
      {message !== null && <p className="mt-2 text-sm text-danger-text">{message}</p>}
      <DialogActions>
        <Button onClick={props.onClear} disabled={busy}>
          Agent entfernen
        </Button>
        <Button onClick={props.onCancel} disabled={busy}>
          Abbrechen
        </Button>
      </DialogActions>
    </Dialog>
  )
}
