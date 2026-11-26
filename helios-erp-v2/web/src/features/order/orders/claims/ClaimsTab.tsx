import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import {
  Banner,
  BannerAction,
  Button,
  CellButton,
  Field,
  FormGrid,
  Label,
  ListMessage,
  NumberInput,
  Section,
  Select,
  Table,
  TableHead,
  Td,
  Textarea,
  TextInput,
  Th,
  Tr,
} from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import { formatDate } from '../../../../lib/format'
import { formatAmount, formatInput, parseDecimal } from '../../../quotation/offers/international/offerCarrierApi'
import { toApiError, typeLabel, typeOptions } from '../../../quotation/offers/offerDrafts'
import { useOfferTypeValues } from '../../../quotation/offers/OfferHeaderForm'
import type { OrderTabProps } from '../extensions'
import { claimDataOf, claimTypeGroups, type OrderClaim, orderClaimApi, type OrderClaimData, orderClaimLimits, orderClaimsQueryKey } from './orderClaimApi'

// Reiter «Schadenfall» des Auftrags (Order.resolved.xml, tbpOrderClaim; Entwurf Auftrag 2.2, 3.6,
// Paket 7). Wie im Original links die Liste (Nr., Eingang, Referenz), rechts das Detail mit «Neu» und
// «Löschen» und der Beschreibung, darunter das Journal. Jeder Schadenfall wird für sich und sofort
// gespeichert: beim Verlassen eines geänderten Felds, eine Auswahl gleich beim Wählen. Das Journal
// schreibt der Server nach R-40 (Status, Statusdatum, Auszahlung oder Auszahlungsdatum geändert und
// ein Statusdatum gesetzt); die Maske zeigt es nur. Die Beschreibung ist reiner Text (Entwurf 3.12).

/** Eingaben als Text, so wie der Benutzer sie tippt. */
interface ClaimDraft {
  insuranceReferenceNo: string
  claimTypeNumber: number
  originatorNumber: number
  insuranceTypeNumber: number
  franchiseTypeNumber: number
  coverageTypeNumber: number
  claimDate: string
  insuranceSum: string
  claimAmount: string
  compensation: string
  paymentDate: string
  claimPayment: string
  statusDate: string
  statusNumber: number
  description: string
}

type AmountField = 'insuranceSum' | 'claimAmount' | 'compensation' | 'claimPayment'
type TypeField = 'claimTypeNumber' | 'originatorNumber' | 'insuranceTypeNumber' | 'franchiseTypeNumber' | 'coverageTypeNumber' | 'statusNumber'
type DateField = 'claimDate' | 'paymentDate' | 'statusDate'

const amountLabels: Record<AmountField, string> = {
  insuranceSum: 'Versicherungssumme',
  claimAmount: 'Schadenshöhe',
  compensation: 'Vergütung Versicherung',
  claimPayment: 'Auszahlung',
}

const draftOf = (claim: OrderClaim): ClaimDraft => ({
  insuranceReferenceNo: claim.insuranceReferenceNo,
  claimTypeNumber: claim.claimTypeNumber,
  originatorNumber: claim.originatorNumber,
  insuranceTypeNumber: claim.insuranceTypeNumber,
  franchiseTypeNumber: claim.franchiseTypeNumber,
  coverageTypeNumber: claim.coverageTypeNumber,
  claimDate: claim.claimDate ?? '',
  insuranceSum: formatInput(claim.insuranceSum, 2, true),
  claimAmount: formatInput(claim.claimAmount, 2, true),
  compensation: formatInput(claim.compensation, 2, true),
  paymentDate: claim.paymentDate ?? '',
  claimPayment: formatInput(claim.claimPayment, 2, true),
  statusDate: claim.statusDate ?? '',
  statusNumber: claim.statusNumber,
  description: claim.description,
})

function toData(draft: ClaimDraft): { data: OrderClaimData | null; errors: Partial<Record<string, string>> } {
  const errors: Partial<Record<string, string>> = {}
  const amounts = {} as Record<AmountField, number>
  for (const field of Object.keys(amountLabels) as AmountField[]) {
    const value = parseDecimal(draft[field], 2, false)
    if (value === null) {
      errors[field] = `${amountLabels[field]}: bitte einen Betrag ab 0 mit höchstens zwei Nachkommastellen eingeben.`
    } else {
      amounts[field] = value
    }
  }
  if (Object.keys(errors).length > 0) {
    return { data: null, errors }
  }
  const date = (value: string) => (value === '' ? null : value)
  return {
    errors,
    data: {
      insuranceReferenceNo: draft.insuranceReferenceNo.trim(),
      claimTypeNumber: draft.claimTypeNumber,
      originatorNumber: draft.originatorNumber,
      insuranceTypeNumber: draft.insuranceTypeNumber,
      franchiseTypeNumber: draft.franchiseTypeNumber,
      coverageTypeNumber: draft.coverageTypeNumber,
      claimDate: date(draft.claimDate),
      ...amounts,
      paymentDate: date(draft.paymentDate),
      statusDate: date(draft.statusDate),
      statusNumber: draft.statusNumber,
      description: draft.description.trim(),
    },
  }
}

const sameData = (a: OrderClaimData, b: OrderClaimData) => JSON.stringify(a) === JSON.stringify(b)

export function ClaimsTab(props: OrderTabProps) {
  const { orderId, readOnly } = props
  const queryClient = useQueryClient()
  const listKey = orderClaimsQueryKey(orderId)
  const query = useQuery({ queryKey: listKey, queryFn: () => orderClaimApi.list(orderId) })
  const claims = query.data?.orderId === orderId ? query.data.claims : []
  const editable = !readOnly && (query.data?.isEditable ?? false)

  const types = {
    claimTypeNumber: useOfferTypeValues(claimTypeGroups.claimType).values,
    originatorNumber: useOfferTypeValues(claimTypeGroups.originator).values,
    insuranceTypeNumber: useOfferTypeValues(claimTypeGroups.insuranceType).values,
    franchiseTypeNumber: useOfferTypeValues(claimTypeGroups.franchiseType).values,
    coverageTypeNumber: useOfferTypeValues(claimTypeGroups.coverageType).values,
    statusNumber: useOfferTypeValues(claimTypeGroups.claimStatus).values,
  }

  const [selectedId, setSelectedId] = useState<string | null>(null)
  const selected = claims.find((claim) => claim.id === selectedId) ?? claims[0] ?? null
  const [draft, setDraft] = useState<{ claimId: string; values: ClaimDraft } | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<Partial<Record<string, string>>>({})

  // Wechsel des Auftrags: Wahl und Eingaben gehörten zum bisherigen.
  const [draftOrderId, setDraftOrderId] = useState(orderId)
  if (draftOrderId !== orderId) {
    setDraftOrderId(orderId)
    setSelectedId(null)
    setDraft(null)
    setError(null)
    setFieldErrors({})
  }

  const values = selected === null ? null : draft !== null && draft.claimId === selected.id ? draft.values : draftOf(selected)
  const reread = () => queryClient.invalidateQueries({ queryKey: listKey })

  const save = useMutation({
    mutationFn: async (job: { claim: OrderClaim; data: OrderClaimData }) => {
      await orderClaimApi.update(orderId, job.claim.id, job.claim.version, job.data)
      await reread()
      return job.claim.id
    },
    onSuccess: (claimId) => {
      setDraft((current) => (current !== null && current.claimId === claimId ? null : current))
      setError(null)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const create = useMutation({
    mutationFn: async () => {
      const id = await orderClaimApi.create(orderId)
      await reread()
      return id
    },
    onSuccess: (id) => {
      setSelectedId(id)
      setDraft(null)
      setError(null)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async (claim: OrderClaim) => {
      await orderClaimApi.remove(orderId, claim.id, claim.version)
      await reread()
    },
    onSuccess: () => {
      setSelectedId(null)
      setDraft(null)
      setError(null)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || create.isPending || remove.isPending
  const formDisabled = !editable || selected === null || remove.isPending

  const set = (changes: Partial<ClaimDraft>) => {
    if (selected !== null && values !== null) {
      setDraft({ claimId: selected.id, values: { ...values, ...changes } })
    }
  }

  const commit = (next: ClaimDraft | null = values) => {
    if (selected === null || next === null || !editable) {
      return
    }
    const { data, errors } = toData(next)
    setFieldErrors(errors)
    if (data === null) {
      return
    }
    if (sameData(data, claimDataOf(selected))) {
      if (!save.isPending) {
        setDraft((current) => (current !== null && current.claimId === selected.id ? null : current))
      }
      return
    }
    save.mutate({ claim: selected, data })
  }

  const select = (claim: OrderClaim) => {
    if (selected !== null && claim.id !== selected.id) {
      commit()
    }
    setSelectedId(claim.id)
    setFieldErrors({})
  }

  const onDelete = () => {
    if (selected !== null && window.confirm(`Den Schadenfall ${selected.number} samt Journal löschen?`)) {
      remove.mutate(selected)
    }
  }

  const typeSelect = (field: TypeField, label: string, id: string) => (
    <>
      <Label htmlFor={id}>{label}</Label>
      <Select
        id={id}
        value={String(values?.[field] ?? 0)}
        onChange={(event) => {
          if (values === null || selected === null) {
            return
          }
          const next = { ...values, [field]: Number(event.target.value) }
          setDraft({ claimId: selected.id, values: next })
          commit(next)
        }}
      >
        <option value="0">(keine Angabe)</option>
        {typeOptions(types[field], values?.[field] ?? 0).map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </Select>
    </>
  )

  const dateInput = (field: DateField, label: string, id: string) => (
    <>
      <Label htmlFor={id}>{label}</Label>
      <TextInput
        id={id}
        type="date"
        className="w-40"
        value={values?.[field] ?? ''}
        onChange={(event) => set({ [field]: event.target.value } as Partial<ClaimDraft>)}
        onBlur={() => commit()}
      />
    </>
  )

  const amountInput = (field: AmountField, id: string) => (
    <>
      <Label htmlFor={id}>{amountLabels[field]}</Label>
      <Field error={fieldErrors[field]}>
        <NumberInput
          id={id}
          className="w-40"
          inputMode="decimal"
          maxLength={18}
          invalid={fieldErrors[field] !== undefined}
          value={values?.[field] ?? ''}
          onChange={(event) => set({ [field]: event.target.value } as Partial<ClaimDraft>)}
          onBlur={() => commit()}
        />
      </Field>
    </>
  )

  const failure = error ?? (query.error ? toApiError(query.error) : null)

  return (
    <Section
      title="Schadenfall"
      addon={
        <span className="flex items-center gap-2">
          <Button size="sm" icon="plus" onClick={() => create.mutate()} disabled={!editable || busy}>
            {create.isPending ? 'Legt an …' : 'Neu'}
          </Button>
          <Button size="sm" icon="trash" variant="danger" onClick={onDelete} disabled={!editable || selected === null || busy}>
            {remove.isPending ? 'Löscht …' : 'Löschen'}
          </Button>
          {save.isPending && <span className="text-xs text-ink-subtle">Speichert …</span>}
        </span>
      }
    >
      {failure !== null && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{failure.message}</p>
          {failure.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {failure.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {failure.isConflict && (
            <BannerAction
              onClick={() => {
                setDraft(null)
                setError(null)
                void reread()
              }}
            >
              Aktuellen Stand laden (Eingaben verwerfen)
            </BannerAction>
          )}
        </Banner>
      )}

      <div className="grid grid-cols-[18rem_minmax(0,1fr)] gap-5">
        {/* Liste der Schadenfälle (dlvOrderClaim). */}
        <div className="max-h-[32rem] overflow-auto">
          <Table dense singleLine>
            <TableHead>
              <tr>
                <Th className="w-14" numeric>
                  Nr.
                </Th>
                <Th className="w-28">Eingang</Th>
                <Th>Referenz</Th>
              </tr>
            </TableHead>
            <tbody>
              {claims.map((claim) => {
                const isSelected = selected?.id === claim.id
                return (
                  <Tr key={claim.id} selected={isSelected}>
                    <Td flush>
                      <CellButton selected={isSelected} onClick={() => select(claim)}>
                        <span className="tabular-nums">{claim.number}</span>
                      </CellButton>
                    </Td>
                    <Td>{claim.claimDate === null ? '' : formatDate(claim.claimDate)}</Td>
                    <Td>{claim.insuranceReferenceNo}</Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {!query.isLoading && claims.length === 0 && <ListMessage dense>Kein Schadenfall erfasst.</ListMessage>}
          {query.isLoading && <ListMessage dense loading>Lädt …</ListMessage>}
        </div>

        {/* Detail (grdOrderClaimDetail) und Journal (dgrOrderClaimJournal). */}
        {selected !== null && values !== null && (
          <div className="flex min-w-0 flex-col gap-4">
            <fieldset disabled={formDisabled} className="grid grid-cols-[minmax(0,32rem)_minmax(14rem,1fr)] gap-5">
              <FormGrid className="grid-cols-[11rem_minmax(0,1fr)] items-center content-start">
                <Label htmlFor="order-claim-reference">Referenz Versicherung</Label>
                <TextInput
                  id="order-claim-reference"
                  maxLength={orderClaimLimits.reference}
                  value={values.insuranceReferenceNo}
                  onChange={(event) => set({ insuranceReferenceNo: event.target.value })}
                  onBlur={() => commit()}
                />
                {typeSelect('claimTypeNumber', 'Schadensart', 'order-claim-type')}
                {typeSelect('originatorNumber', 'Verursacher', 'order-claim-originator')}
                {typeSelect('insuranceTypeNumber', 'Versicherungsart', 'order-claim-insurance')}
                {typeSelect('franchiseTypeNumber', 'Selbstbehalt', 'order-claim-franchise')}
                {typeSelect('coverageTypeNumber', 'Deckung', 'order-claim-coverage')}
                {dateInput('claimDate', 'Eingang Schadensfall', 'order-claim-date')}
                {amountInput('insuranceSum', 'order-claim-insurance-sum')}
                {amountInput('claimAmount', 'order-claim-amount')}
                {amountInput('compensation', 'order-claim-compensation')}
                <hr className="col-span-2 my-1 border-line" />
                {dateInput('paymentDate', 'Auszahlungsdatum', 'order-claim-payment-date')}
                {amountInput('claimPayment', 'order-claim-payment')}
                {dateInput('statusDate', 'Datum Status', 'order-claim-status-date')}
                {typeSelect('statusNumber', 'Status Schadensfall', 'order-claim-status')}
              </FormGrid>
              <div className="flex min-w-0 flex-col">
                <Label htmlFor="order-claim-description" stacked>
                  Beschreibung
                </Label>
                <Textarea
                  id="order-claim-description"
                  className="min-h-64 flex-1"
                  maxLength={orderClaimLimits.description}
                  value={values.description}
                  onChange={(event) => set({ description: event.target.value })}
                  onBlur={() => commit()}
                />
              </div>
            </fieldset>

            <div className="max-h-56 overflow-auto">
              <Table dense singleLine>
                <TableHead>
                  <tr>
                    <Th className="w-28">Datum Status</Th>
                    <Th>Status Schadensfall</Th>
                    <Th className="w-36">Auszahlungsdatum</Th>
                    <Th className="w-32" numeric>
                      Auszahlung
                    </Th>
                  </tr>
                </TableHead>
                <tbody>
                  {selected.journal.map((entry) => (
                    <Tr key={entry.id}>
                      <Td>{entry.statusDate === null ? '' : formatDate(entry.statusDate)}</Td>
                      <Td>{typeLabel(types.statusNumber, entry.statusNumber)}</Td>
                      <Td>{entry.paymentDate === null ? '' : formatDate(entry.paymentDate)}</Td>
                      <Td numeric>{formatAmount(entry.claimPayment)}</Td>
                    </Tr>
                  ))}
                </tbody>
              </Table>
              {selected.journal.length === 0 && <ListMessage dense>Noch kein Journaleintrag (entsteht mit einem Statusdatum).</ListMessage>}
            </div>
          </div>
        )}
      </div>
    </Section>
  )
}
