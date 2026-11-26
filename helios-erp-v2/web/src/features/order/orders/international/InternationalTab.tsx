import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import {
  Banner,
  BannerAction,
  Button,
  CellButton,
  Field,
  FieldHint,
  FormGrid,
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
import type { ApiError } from '../../../../lib/api'
import { cuftToM3, cuftToWeightCuft, kgToLbs, lbsToKg, m3ToCuft, m3ToWeightCuft } from '../../../../lib/freightUnits'
import { OfferAddressBox } from '../../../quotation/offers/OfferAddressBox'
import { toApiError, typeLabel, typeOptions } from '../../../quotation/offers/offerDrafts'
import { useOfferTypeValues } from '../../../quotation/offers/OfferHeaderForm'
import { formatInput, parseDecimal } from '../../../quotation/offers/international/offerCarrierApi'
import type { OrderTabProps } from '../extensions'
import { type OrderHeaderData, orderApi, orderQueryKey } from '../orderApi'
import {
  carrierDataOf,
  carrierTypeGroup,
  type OrderAgents,
  type OrderCarrier,
  type OrderCarrierData,
  orderCarrierApi,
  orderCarrierLimits,
  orderCarriersQueryKey,
} from './orderCarrierApi'

// Reiter «International» des Auftrags (Order.resolved.xml, tbpInternational; Entwurf Auftrag 2.2,
// Paket 7). Aufbau wie die Offerte: oben «Adressen» mit den drei Agenten des Kopfs, darunter
// «Frachtinformationen» mit den Angaben des gewählten Verkehrsträgers und der Liste aller
// Verkehrsträger. Jeder Verkehrsträger wird für sich und sofort gespeichert: beim Verlassen eines
// geänderten Felds. Beim Verlassen von Volumen und Gewicht rechnet die Maske die anderen Einheiten
// nach (lib/freightUnits, Vertrag V-07). Die Werte aus der Offerte (Beschreibung, Beträge, «Aktiv»,
// «genehmigt») zeigt der Reiter «International Kalkulation», nur lesend.

export function InternationalTab(props: OrderTabProps) {
  return (
    <div className="flex flex-col gap-5">
      <OrderAgentsSection {...props} />
      <OrderCarriersSection {...props} />
    </div>
  )
}

// ---------------------------------------------------------------------------------------------
// Adressen: die drei Agenten
// ---------------------------------------------------------------------------------------------

type AgentKey = 'booking' | 'origin' | 'destination'

const agentFields: { key: AgentKey; title: string; address: keyof OrderAgents; contact: keyof OrderAgents }[] = [
  { key: 'booking', title: 'Buchungs-Agent', address: 'bookingAgentAddressId', contact: 'bookingAgentContactId' },
  { key: 'origin', title: 'Absender-Agent', address: 'originAgentAddressId', contact: 'originAgentContactId' },
  { key: 'destination', title: 'Empfänger-Agent', address: 'destinationAgentAddressId', contact: 'destinationAgentContactId' },
]

const agentsOf = (data: OrderHeaderData): OrderAgents => ({
  bookingAgentAddressId: data.bookingAgentAddressId,
  bookingAgentContactId: data.bookingAgentContactId,
  originAgentAddressId: data.originAgentAddressId,
  originAgentContactId: data.originAgentContactId,
  destinationAgentAddressId: data.destinationAgentAddressId,
  destinationAgentContactId: data.destinationAgentContactId,
})

const sameAgents = (a: OrderAgents, b: OrderAgents) => agentFields.every((field) => a[field.address] === b[field.address] && a[field.contact] === b[field.contact])

/**
 * Die Agenten gehören zum Kopf, werden aber mit einem eigenen Befehl gespeichert
 * (`PUT …/agents`, Versionsmarke des Kopfs). Danach liest der Rahmen den Kopf neu.
 */
function OrderAgentsSection(props: OrderTabProps) {
  const { orderId } = props
  const { data: order } = useQuery({ queryKey: orderQueryKey(orderId), queryFn: () => orderApi.get(orderId) })
  /** Eingaben; `null`, solange nichts geändert ist (dann gilt der gelesene Stand). */
  const [draft, setDraft] = useState<{ orderId: string; values: OrderAgents } | null>(null)
  const [error, setError] = useState<ApiError | null>(null)

  const stored = order !== undefined && order.id === orderId ? agentsOf(order.data) : null
  const current = draft !== null && draft.orderId === orderId ? draft.values : stored
  const isDirty = current !== null && stored !== null && !sameAgents(current, stored)

  const save = useMutation({
    mutationFn: (values: OrderAgents) => orderCarrierApi.updateAgents(orderId, props.headerVersion ?? order?.version ?? 0, values),
    onSuccess: () => {
      setDraft(null)
      setError(null)
      props.onChanged()
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const disabled = props.readOnly || save.isPending || current === null
  const set = (values: Partial<OrderAgents>) => {
    if (current !== null) {
      setDraft({ orderId, values: { ...current, ...values } })
    }
  }

  return (
    <Section
      title="Adressen"
      addon={
        !props.readOnly && (
          <span className="flex items-center gap-2">
            <Button size="sm" disabled={!isDirty || save.isPending} onClick={() => setDraft(null)}>
              Verwerfen
            </Button>
            <Button size="sm" variant="primary" icon="save" disabled={!isDirty || save.isPending} onClick={() => current !== null && save.mutate(current)}>
              {save.isPending ? 'Speichert …' : 'Agenten speichern'}
            </Button>
          </span>
        )
      }
    >
      {error !== null && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{error.message}</p>
          {error.isConflict && (
            <BannerAction
              onClick={() => {
                setDraft(null)
                setError(null)
                props.onChanged()
              }}
            >
              Aktuellen Stand laden (Eingaben verwerfen)
            </BannerAction>
          )}
        </Banner>
      )}
      {isDirty && <FieldHint>Die Agenten werden für sich gespeichert. Ungespeicherte Eingaben im Reiter «Allgemein» vorher speichern.</FieldHint>}
      {/* Wie im Original untereinander (grdInternationalAgent: Zeilen 0 bis 2). */}
      <div className="flex flex-col gap-3">
        {agentFields.map((agent) => (
          <OfferAddressBox
            key={agent.key}
            id={`order-agent-${agent.key}`}
            title={agent.title}
            role="Agent"
            addressId={current?.[agent.address] ?? null}
            contactId={current?.[agent.contact] ?? null}
            disabled={disabled}
            onPick={(address) => set({ [agent.address]: address.id, [agent.contact]: null })}
            onClear={() => set({ [agent.address]: null, [agent.contact]: null })}
            onContactChange={(contactId) => set({ [agent.contact]: contactId })}
          />
        ))}
      </div>
    </Section>
  )
}

// ---------------------------------------------------------------------------------------------
// Frachtinformationen: Verkehrsträger
// ---------------------------------------------------------------------------------------------

/** Eingaben des Formulars als Text, so wie der Benutzer sie tippt. */
interface CarrierDraft {
  carrierTypeNumber: number
  shippingAddressId: string | null
  shippingContactId: string | null
  duration: string
  volumeM3: string
  volumeCuft: string
  weightKg: string
  weightLbs: string
  weightCuft: string
  pieceCount: string
  pickupDate: string
  deliveryDate: string
  packingDate: string
  airline: string
  shipName: string
  awb: string
  billOfLadingNo: string
  sealNo: string
  containerNo: string
  etsDate: string
  etsCity: string
  etaDate: string
  etaCity: string
  chargeableWeightText: string
  motorVehicleText: string
  liftvanCount: string
  skyboxCount: string
}

type MeasureField = 'volumeM3' | 'volumeCuft' | 'weightKg' | 'weightLbs' | 'weightCuft'
type CountField = 'pieceCount' | 'liftvanCount' | 'skyboxCount'
type TextField = 'duration' | 'airline' | 'shipName' | 'awb' | 'billOfLadingNo' | 'sealNo' | 'containerNo' | 'etsCity' | 'etaCity' | 'chargeableWeightText' | 'motorVehicleText'
type DateField = 'pickupDate' | 'deliveryDate' | 'packingDate' | 'etsDate' | 'etaDate'

const measureLabels: Record<MeasureField, string> = {
  volumeM3: 'Volumen (m³)',
  volumeCuft: 'Volumen (cu.ft.)',
  weightKg: 'Bruttogewicht',
  weightLbs: 'Gewicht (lbs)',
  weightCuft: 'Gewicht (cu.ft.)',
}

const countLabels: Record<CountField, string> = { pieceCount: 'Anzahl Collis', liftvanCount: 'Anzahl Liftvans', skyboxCount: 'Anzahl Skyboxen' }

const countText = (value: number) => (value === 0 ? '' : String(value))

const draftOf = (carrier: OrderCarrier): CarrierDraft => ({
  carrierTypeNumber: carrier.carrierTypeNumber,
  shippingAddressId: carrier.shippingAddressId,
  shippingContactId: carrier.shippingContactId,
  duration: carrier.duration,
  volumeM3: formatInput(carrier.volumeM3, 2, true),
  volumeCuft: formatInput(carrier.volumeCuft, 2, true),
  weightKg: formatInput(carrier.weightKg, 2, true),
  weightLbs: formatInput(carrier.weightLbs, 2, true),
  weightCuft: formatInput(carrier.weightCuft, 2, true),
  pieceCount: countText(carrier.pieceCount),
  pickupDate: carrier.pickupDate ?? '',
  deliveryDate: carrier.deliveryDate ?? '',
  packingDate: carrier.packingDate ?? '',
  airline: carrier.airline,
  shipName: carrier.shipName,
  awb: carrier.awb,
  billOfLadingNo: carrier.billOfLadingNo,
  sealNo: carrier.sealNo,
  containerNo: carrier.containerNo,
  etsDate: carrier.etsDate ?? '',
  etsCity: carrier.etsCity,
  etaDate: carrier.etaDate ?? '',
  etaCity: carrier.etaCity,
  chargeableWeightText: carrier.chargeableWeightText,
  motorVehicleText: carrier.motorVehicleText,
  liftvanCount: countText(carrier.liftvanCount),
  skyboxCount: countText(carrier.skyboxCount),
})

const parseMeasure = (value: string): number | null => parseDecimal(value, 2, false)

function parseCount(value: string): number | null {
  const text = value.trim()
  if (text === '') {
    return 0
  }
  return /^\d{1,9}$/.test(text) ? Number(text) : null
}

/** Angaben für die API aus den Eingaben und dem gelesenen Stand; Fehler je Feld, sonst `null`. */
function toData(carrier: OrderCarrier, draft: CarrierDraft): { data: OrderCarrierData | null; errors: Partial<Record<string, string>> } {
  const errors: Partial<Record<string, string>> = {}
  const measures = {} as Record<MeasureField, number>
  for (const field of Object.keys(measureLabels) as MeasureField[]) {
    const value = parseMeasure(draft[field])
    if (value === null) {
      errors[field] = `${measureLabels[field]}: bitte eine Zahl ab 0 mit höchstens zwei Nachkommastellen eingeben.`
    } else {
      measures[field] = value
    }
  }
  const counts = {} as Record<CountField, number>
  for (const field of Object.keys(countLabels) as CountField[]) {
    const value = parseCount(draft[field])
    if (value === null) {
      errors[field] = `${countLabels[field]}: bitte eine ganze Zahl ab 0 eingeben.`
    } else {
      counts[field] = value
    }
  }
  if (Object.keys(errors).length > 0) {
    return { data: null, errors }
  }
  const date = (value: string) => (value === '' ? null : value)
  return {
    errors,
    data: {
      ...carrierDataOf(carrier),
      carrierTypeNumber: draft.carrierTypeNumber,
      shippingAddressId: draft.shippingAddressId,
      shippingContactId: draft.shippingAddressId === null ? null : draft.shippingContactId,
      duration: draft.duration.trim(),
      ...measures,
      ...counts,
      pickupDate: date(draft.pickupDate),
      deliveryDate: date(draft.deliveryDate),
      packingDate: date(draft.packingDate),
      airline: draft.airline.trim(),
      shipName: draft.shipName.trim(),
      awb: draft.awb.trim(),
      billOfLadingNo: draft.billOfLadingNo.trim(),
      sealNo: draft.sealNo.trim(),
      containerNo: draft.containerNo.trim(),
      etsDate: date(draft.etsDate),
      etsCity: draft.etsCity.trim(),
      etaDate: date(draft.etaDate),
      etaCity: draft.etaCity.trim(),
      chargeableWeightText: draft.chargeableWeightText.trim(),
      motorVehicleText: draft.motorVehicleText.trim(),
    },
  }
}

const sameData = (a: OrderCarrierData, b: OrderCarrierData): boolean => JSON.stringify(a) === JSON.stringify(b)

function OrderCarriersSection(props: OrderTabProps) {
  const { orderId, readOnly } = props
  const queryClient = useQueryClient()
  const listKey = orderCarriersQueryKey(orderId)
  const query = useQuery({ queryKey: listKey, queryFn: () => orderCarrierApi.list(orderId) })
  const { values: carrierTypes } = useOfferTypeValues(carrierTypeGroup)
  const carriers = query.data?.orderId === orderId ? query.data.carriers : []
  const editable = !readOnly && (query.data?.isEditable ?? false)

  const [selectedId, setSelectedId] = useState<string | null>(null)
  const selected = carriers.find((carrier) => carrier.id === selectedId) ?? carriers[0] ?? null
  /** Eingaben zum gewählten Verkehrsträger; `null`, solange nichts getippt ist (dann gilt der gelesene Stand). */
  const [draft, setDraft] = useState<{ carrierId: string; values: CarrierDraft } | null>(null)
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

  const values = selected === null ? null : draft !== null && draft.carrierId === selected.id ? draft.values : draftOf(selected)

  /** Liest die Liste neu und wartet darauf, damit die Maske die neue Versionsmarke kennt. */
  const reread = () => queryClient.invalidateQueries({ queryKey: listKey })

  const save = useMutation({
    mutationFn: async (job: { carrier: OrderCarrier; data: OrderCarrierData }) => {
      await orderCarrierApi.update(orderId, job.carrier.id, job.carrier.version, job.data)
      await reread()
      return job.carrier.id
    },
    onSuccess: (carrierId) => {
      setDraft((current) => (current !== null && current.carrierId === carrierId ? null : current))
      setError(null)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const create = useMutation({
    mutationFn: async () => {
      const id = await orderCarrierApi.create(orderId)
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
    mutationFn: async (carrier: OrderCarrier) => {
      await orderCarrierApi.remove(orderId, carrier.id, carrier.version)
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

  /** Übernimmt eine Eingabe ins Formular, ohne zu speichern. */
  const set = (changes: Partial<CarrierDraft>) => {
    if (selected !== null && values !== null) {
      setDraft({ carrierId: selected.id, values: { ...values, ...changes } })
    }
  }

  /** Speichert, wenn sich gegenüber dem gelesenen Stand etwas geändert hat. */
  const commit = (next: CarrierDraft | null = values) => {
    if (selected === null || next === null || !editable) {
      return
    }
    const { data, errors } = toData(selected, next)
    setFieldErrors(errors)
    if (data === null) {
      return
    }
    if (sameData(data, carrierDataOf(selected))) {
      // Nichts geändert (z. B. zurückgetippt): Die Eingaben gelten nicht als ungespeichert.
      if (!save.isPending) {
        setDraft((current) => (current !== null && current.carrierId === selected.id ? null : current))
      }
      return
    }
    save.mutate({ carrier: selected, data })
  }

  /** Verlassen eines Masses: die anderen Einheiten nachrechnen (Original OM:2668-2960), dann speichern. */
  const leaveMeasure = (field: MeasureField) => {
    if (values === null || selected === null) {
      return
    }
    const value = parseMeasure(values[field])
    if (value === null || values[field] === draftOf(selected)[field]) {
      commit()
      return
    }
    const text = (number: number) => formatInput(number, 2, true)
    let next = values
    if (field === 'volumeM3') {
      next = { ...values, volumeCuft: text(m3ToCuft(value)), weightCuft: text(m3ToWeightCuft(value)) }
    } else if (field === 'volumeCuft') {
      next = { ...values, volumeM3: text(cuftToM3(value)), weightCuft: text(cuftToWeightCuft(value)) }
    } else if (field === 'weightKg') {
      next = { ...values, weightLbs: text(kgToLbs(value)) }
    } else if (field === 'weightLbs') {
      next = { ...values, weightKg: text(lbsToKg(value)) }
    }
    setDraft({ carrierId: selected.id, values: next })
    commit(next)
  }

  const select = (carrier: OrderCarrier) => {
    if (selected !== null && carrier.id !== selected.id) {
      commit()
    }
    setSelectedId(carrier.id)
    setFieldErrors({})
  }

  const reload = () => {
    setDraft(null)
    setError(null)
    void reread()
  }

  const onDelete = () => {
    if (selected === null) {
      return
    }
    const question =
      selected.calculationLineCount > 0
        ? 'Den gewählten Verkehrsträger samt seiner Kalkulation aus der Offerte löschen?'
        : 'Den gewählten Verkehrsträger löschen?'
    if (window.confirm(question)) {
      remove.mutate(selected)
    }
  }

  const textInput = (field: TextField, label: string, id: string) => (
    <>
      <Label htmlFor={id}>{label}</Label>
      <TextInput
        id={id}
        maxLength={orderCarrierLimits.text}
        value={values?.[field] ?? ''}
        onChange={(event) => set({ [field]: event.target.value } as Partial<CarrierDraft>)}
        onBlur={() => commit()}
      />
    </>
  )

  const measureInput = (field: MeasureField, id: string) => (
    <>
      <Label htmlFor={id}>{measureLabels[field]}</Label>
      <Field error={fieldErrors[field]}>
        <NumberInput
          id={id}
          inputMode="decimal"
          maxLength={14}
          invalid={fieldErrors[field] !== undefined}
          value={values?.[field] ?? ''}
          onChange={(event) => set({ [field]: event.target.value } as Partial<CarrierDraft>)}
          onBlur={() => leaveMeasure(field)}
        />
      </Field>
    </>
  )

  const countInput = (field: CountField, id: string) => (
    <>
      <Label htmlFor={id}>{countLabels[field]}</Label>
      <Field error={fieldErrors[field]}>
        <NumberInput
          id={id}
          inputMode="numeric"
          maxLength={9}
          invalid={fieldErrors[field] !== undefined}
          value={values?.[field] ?? ''}
          onChange={(event) => set({ [field]: event.target.value } as Partial<CarrierDraft>)}
          onBlur={() => commit()}
        />
      </Field>
    </>
  )

  const dateInput = (field: DateField, label: string, id: string) => (
    <>
      <Label htmlFor={id}>{label}</Label>
      <TextInput
        id={id}
        type="date"
        value={values?.[field] ?? ''}
        onChange={(event) => set({ [field]: event.target.value } as Partial<CarrierDraft>)}
        onBlur={() => commit()}
      />
    </>
  )

  const dateAndCity = (dateField: 'etsDate' | 'etaDate', cityField: 'etsCity' | 'etaCity', label: string, id: string) => (
    <>
      <Label htmlFor={`${id}-date`}>{label}</Label>
      <div className="flex gap-2">
        <TextInput
          id={`${id}-date`}
          type="date"
          className="w-40 shrink-0"
          value={values?.[dateField] ?? ''}
          onChange={(event) => set({ [dateField]: event.target.value } as Partial<CarrierDraft>)}
          onBlur={() => commit()}
        />
        <TextInput
          aria-label={`${label}: Ort`}
          maxLength={orderCarrierLimits.text}
          value={values?.[cityField] ?? ''}
          onChange={(event) => set({ [cityField]: event.target.value } as Partial<CarrierDraft>)}
          onBlur={() => commit()}
        />
      </div>
    </>
  )

  const failure = error ?? (query.error ? toApiError(query.error) : null)

  return (
    <Section
      title="Frachtinformationen"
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
          {failure.isConflict && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
        </Banner>
      )}

      {selected === null || values === null ? (
        <ListMessage loading={query.isLoading}>{query.isLoading ? 'Lädt …' : 'Noch kein Verkehrsträger erfasst.'}</ListMessage>
      ) : (
        <fieldset disabled={formDisabled} className="grid grid-cols-[minmax(16rem,1fr)_2fr] gap-6">
          {/* Links: Verkehrsträger und Reederei (grdOrderCarrier1). */}
          <div className="flex flex-col gap-3">
            <FormGrid className="grid-cols-[7rem_1fr] items-center">
              <Label htmlFor="order-carrier-type">Verkehrsträger</Label>
              <Select
                id="order-carrier-type"
                value={String(values.carrierTypeNumber)}
                onChange={(event) => {
                  const next = { ...values, carrierTypeNumber: Number(event.target.value) }
                  setDraft({ carrierId: selected.id, values: next })
                  commit(next)
                }}
              >
                <option value="0">(kein)</option>
                {typeOptions(carrierTypes, values.carrierTypeNumber).map((option) => (
                  <option key={option.value} value={option.value}>
                    {option.label}
                  </option>
                ))}
              </Select>
            </FormGrid>
            <OfferAddressBox
              id="order-carrier-shipping"
              title="Reederei"
              role="ShippingCompany"
              addressId={values.shippingAddressId}
              contactId={values.shippingContactId}
              disabled={formDisabled}
              onPick={(address) => {
                const next = { ...values, shippingAddressId: address.id, shippingContactId: null }
                setDraft({ carrierId: selected.id, values: next })
                commit(next)
              }}
              onClear={() => {
                const next = { ...values, shippingAddressId: null, shippingContactId: null }
                setDraft({ carrierId: selected.id, values: next })
                commit(next)
              }}
              onContactChange={(contactId) => {
                const next = { ...values, shippingContactId: contactId }
                setDraft({ carrierId: selected.id, values: next })
                commit(next)
              }}
            />
          </div>

          {/* Rechts oben: Laufzeit, Masse, Termine (grdOrderCarrier2); unten: Sendung (grdOrderCarrier3). */}
          <div className="flex flex-col gap-4">
            <FormGrid className="grid-cols-[8rem_minmax(0,1fr)_8rem_minmax(0,1fr)_7rem_minmax(0,1fr)] items-center">
              {textInput('duration', 'Laufzeit', 'order-carrier-duration')}
              <span className="col-span-4" />
              {measureInput('volumeM3', 'order-carrier-volume-m3')}
              {measureInput('volumeCuft', 'order-carrier-volume-cuft')}
              {dateInput('pickupDate', 'Abholdatum', 'order-carrier-pickup')}
              {measureInput('weightKg', 'order-carrier-weight-kg')}
              {measureInput('weightCuft', 'order-carrier-weight-cuft')}
              {dateInput('deliveryDate', 'Lieferdatum', 'order-carrier-delivery')}
              {measureInput('weightLbs', 'order-carrier-weight-lbs')}
              {countInput('pieceCount', 'order-carrier-collis')}
              {dateInput('packingDate', 'Packdatum', 'order-carrier-packing')}
            </FormGrid>
            <FormGrid className="grid-cols-[8rem_minmax(0,1fr)_10rem_minmax(0,1.4fr)] items-center">
              {textInput('airline', 'Fluglinie', 'order-carrier-airline')}
              {dateAndCity('etsDate', 'etsCity', 'ETS Datum/Ort', 'order-carrier-ets')}
              {textInput('shipName', 'Schiffsname', 'order-carrier-ship')}
              {dateAndCity('etaDate', 'etaCity', 'ETA Datum/Ort', 'order-carrier-eta')}
              {textInput('awb', 'AWB', 'order-carrier-awb')}
              {textInput('chargeableWeightText', 'Chargeable weight(lbs)', 'order-carrier-chargeable')}
              {textInput('billOfLadingNo', 'B/L Nr.', 'order-carrier-bl')}
              {textInput('motorVehicleText', 'Motor-Fahrzeug', 'order-carrier-motor')}
              {textInput('sealNo', 'Plomben Nr.', 'order-carrier-seal')}
              {countInput('liftvanCount', 'order-carrier-liftvans')}
              {textInput('containerNo', 'Container Nr.', 'order-carrier-container')}
              {countInput('skyboxCount', 'order-carrier-skyboxes')}
            </FormGrid>
          </div>
        </fieldset>
      )}

      {/* Liste der Verkehrsträger (dlvOrderCarrier). */}
      <div className="mt-4 max-h-72 overflow-auto">
        <Table dense singleLine>
          <TableHead>
            <tr>
              <Th className="w-14" numeric>
                Nr.
              </Th>
              <Th className="w-44">Verkehrsträger</Th>
              <Th>B/L Nr.</Th>
              <Th>Plomben Nr.</Th>
              <Th>Container Nr.</Th>
              <Th>Chargeable weight(lbs)</Th>
              <Th>Motor-Fahrzeug</Th>
            </tr>
          </TableHead>
          <tbody>
            {carriers.map((carrier) => {
              const isSelected = selected?.id === carrier.id
              return (
                <Tr key={carrier.id} selected={isSelected}>
                  <Td numeric>{carrier.sortOrder}</Td>
                  <Td flush>
                    <CellButton selected={isSelected} onClick={() => select(carrier)}>
                      {typeLabel(carrierTypes, carrier.carrierTypeNumber) || <span className="text-ink-subtle">(ohne Verkehrsträger)</span>}
                    </CellButton>
                  </Td>
                  <Td>{carrier.billOfLadingNo}</Td>
                  <Td>{carrier.sealNo}</Td>
                  <Td>{carrier.containerNo}</Td>
                  <Td>{carrier.chargeableWeightText}</Td>
                  <Td>{carrier.motorVehicleText}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {!query.isLoading && carriers.length === 0 && <ListMessage dense>Noch kein Verkehrsträger erfasst.</ListMessage>}
      </div>
    </Section>
  )
}
