import { useMutation, useQueryClient } from '@tanstack/react-query'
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
  TextInput,
  Th,
  Tr,
} from '../../../../components/ui'
import { cuftToM3, cuftToWeightCuft, kgToLbs, lbsToKg, m3ToCuft, m3ToWeightCuft } from '../../../../lib/freightUnits'
import { OfferAddressBox } from '../OfferAddressBox'
import { OfferAgentsSection } from '../OfferAgentsSection'
import { type OfferPartProps, useOfferPartUnsaved } from '../offerTypes'
import { carrierTypeLabel, carrierTypeOptions, dropCarrier, storeCarrier, toApiError, useCarrierTypes, useOfferCarriers } from './carrierShared'
import {
  carrierDataOf,
  formatInput,
  newCarrierData,
  type OfferCarrier,
  type OfferCarrierData,
  offerCarrierApi,
  offerCarrierLimits,
  offerCarriersQueryKey,
  parseDecimal,
} from './offerCarrierApi'

// Reiter «International» der Offerte (Quotation.resolved.xml:2086-2251): oben die drei Agenten
// (Bereich «Adressen», Paket 1), darunter «Frachtinformationen» mit den Angaben des gewählten
// Verkehrsträgers und der Liste aller Verkehrsträger. Jeder Verkehrsträger wird für sich und
// sofort gespeichert (Entwurf 3.1): beim Verlassen eines geänderten Felds. Beim Verlassen von
// Volumen und Gewicht rechnet die Maske die anderen Einheiten nach (lib/freightUnits, Vertrag V-07).
// Beschreibung, «Drucken», «Aktiv» und «genehmigt» stehen im Reiter «International Kalkulation».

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
  collisCount: string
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
type CountField = 'collisCount' | 'liftvanCount' | 'skyboxCount'
type TextField = 'duration' | 'airline' | 'shipName' | 'awb' | 'billOfLadingNo' | 'sealNo' | 'containerNo' | 'etsCity' | 'etaCity' | 'chargeableWeightText' | 'motorVehicleText'
type DateField = 'pickupDate' | 'deliveryDate' | 'packingDate' | 'etsDate' | 'etaDate'

const measureLabels: Record<MeasureField, string> = {
  volumeM3: 'Volumen (m³)',
  volumeCuft: 'Volumen (cu.ft.)',
  weightKg: 'Bruttogewicht',
  weightLbs: 'Gewicht (lbs)',
  weightCuft: 'Gewicht (cu.ft.)',
}

const countLabels: Record<CountField, string> = { collisCount: 'Anzahl Collis', liftvanCount: 'Anzahl Liftvans', skyboxCount: 'Anzahl Skyboxen' }

const draftOf = (carrier: OfferCarrier): CarrierDraft => ({
  carrierTypeNumber: carrier.carrierTypeNumber,
  shippingAddressId: carrier.shippingAddressId,
  shippingContactId: carrier.shippingContactId,
  duration: carrier.duration,
  volumeM3: formatInput(carrier.volumeM3, 2, true),
  volumeCuft: formatInput(carrier.volumeCuft, 2, true),
  weightKg: formatInput(carrier.weightKg, 2, true),
  weightLbs: formatInput(carrier.weightLbs, 2, true),
  weightCuft: formatInput(carrier.weightCuft, 2, true),
  collisCount: carrier.collisCount === 0 ? '' : String(carrier.collisCount),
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
  liftvanCount: carrier.liftvanCount === 0 ? '' : String(carrier.liftvanCount),
  skyboxCount: carrier.skyboxCount === 0 ? '' : String(carrier.skyboxCount),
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
function toData(carrier: OfferCarrier, draft: CarrierDraft): { data: OfferCarrierData | null; errors: Partial<Record<string, string>> } {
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

const sameData = (a: OfferCarrierData, b: OfferCarrierData): boolean => JSON.stringify(a) === JSON.stringify(b)

export function OfferCarriersTab(props: OfferPartProps) {
  const { offerId, readOnly } = props
  const queryClient = useQueryClient()
  const query = useOfferCarriers(offerId, props.reloadKey)
  const { carrierTypes } = useCarrierTypes()
  const carriers = query.data?.carriers ?? []
  const editable = !readOnly && (query.data?.isOfferEditable ?? false)

  const [selectedId, setSelectedId] = useState<string | null>(null)
  const selected = carriers.find((carrier) => carrier.id === selectedId) ?? carriers[0] ?? null
  /** Eingaben zum gewählten Verkehrsträger; `null`, solange nichts getippt ist (dann gilt der gelesene Stand). */
  const [draft, setDraft] = useState<{ carrierId: string; values: CarrierDraft } | null>(null)
  const [error, setError] = useState<{ carrierId: string | null; failure: ReturnType<typeof toApiError> } | null>(null)
  const [fieldErrors, setFieldErrors] = useState<Partial<Record<string, string>>>({})

  // Wechsel der Offerte (der Rahmen hat vorher nachgefragt): Wahl und Eingaben gehörten zur bisherigen.
  const [draftOfferId, setDraftOfferId] = useState(offerId)
  if (draftOfferId !== offerId) {
    setDraftOfferId(offerId)
    setSelectedId(null)
    setDraft(null)
    setError(null)
    setFieldErrors({})
  }
  useOfferPartUnsaved(props, 'international', draft !== null)

  const values =selected === null ? null : draft !== null && draft.carrierId === selected.id ? draft.values : draftOf(selected)

  const save = useMutation({
    mutationFn: (job: { carrier: OfferCarrier; data: OfferCarrierData }) => offerCarrierApi.update(offerId, job.carrier.id, job.carrier.version, job.data),
    onSuccess: (saved) => {
      storeCarrier(queryClient, offerId, saved)
      setDraft((current) => (current !== null && current.carrierId === saved.id ? null : current))
      setError(null)
    },
    onError: (failure, job) => setError({ carrierId: job.carrier.id, failure: toApiError(failure) }),
  })

  const create = useMutation({
    mutationFn: () => offerCarrierApi.create(offerId, newCarrierData(0)),
    onSuccess: (created) => {
      storeCarrier(queryClient, offerId, created)
      setSelectedId(created.id)
      setDraft(null)
      setError(null)
    },
    onError: (failure) => setError({ carrierId: null, failure: toApiError(failure) }),
  })

  const remove = useMutation({
    mutationFn: (carrier: OfferCarrier) => offerCarrierApi.remove(offerId, carrier.id, carrier.version),
    onSuccess: (_, carrier) => {
      dropCarrier(queryClient, offerId, carrier.id)
      setSelectedId(null)
      setDraft(null)
      setError(null)
    },
    onError: (failure, carrier) => setError({ carrierId: carrier.id, failure: toApiError(failure) }),
  })

  const busy = save.isPending || create.isPending || remove.isPending
  const formDisabled = !editable || selected === null || remove.isPending

  /** Übernimmt eine Eingabe ins Formular, ohne zu speichern. */
  const set = (changes: Partial<CarrierDraft>) => {
    if (selected === null || values === null) {
      return
    }
    setDraft({ carrierId: selected.id, values: { ...values, ...changes } })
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

  /** Verlassen eines Masses: die anderen Einheiten nachrechnen (Original `QM:1614-1653`, `:1684-1700`, `:1802`, `:1841`), dann speichern. */
  const leaveMeasure = (field: MeasureField) => {
    if (values === null) {
      return
    }
    const value = parseMeasure(values[field])
    const original = selected === null ? null : draftOf(selected)[field]
    if (value === null || values[field] === original) {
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
    if (selected !== null) {
      setDraft({ carrierId: selected.id, values: next })
    }
    commit(next)
  }

  const select = (carrier: OfferCarrier) => {
    if (selected !== null && carrier.id !== selected.id) {
      commit()
    }
    setSelectedId(carrier.id)
    setFieldErrors({})
  }

  const reload = () => {
    setDraft(null)
    setError(null)
    void queryClient.invalidateQueries({ queryKey: offerCarriersQueryKey(offerId) })
  }

  const onDelete = () => {
    if (selected !== null && window.confirm('Den gewählten Verkehrsträger samt Kalkulation löschen?')) {
      remove.mutate(selected)
    }
  }

  const textInput = (field: TextField, label: string, id: string) => (
    <>
      <Label htmlFor={id}>{label}</Label>
      <TextInput
        id={id}
        maxLength={offerCarrierLimits.text}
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
          className="w-40"
          value={values?.[dateField] ?? ''}
          onChange={(event) => set({ [dateField]: event.target.value } as Partial<CarrierDraft>)}
          onBlur={() => commit()}
        />
        <TextInput
          aria-label={`${label}: Ort`}
          maxLength={offerCarrierLimits.text}
          value={values?.[cityField] ?? ''}
          onChange={(event) => set({ [cityField]: event.target.value } as Partial<CarrierDraft>)}
          onBlur={() => commit()}
        />
      </div>
    </>
  )

  return (
    <div className="flex flex-col gap-5 p-4">
      <OfferAgentsSection {...props} />

      <Section
        title="Frachtinformationen"
        addon={
          <span className="flex gap-2">
            <Button size="sm" icon="plus" onClick={() => create.mutate()} disabled={!editable || busy}>
              {create.isPending ? 'Legt an …' : 'Neu'}
            </Button>
            <Button size="sm" icon="trash" variant="danger" onClick={onDelete} disabled={!editable || selected === null || busy || (selected?.isApproved ?? false)}>
              {remove.isPending ? 'Löscht …' : 'Löschen'}
            </Button>
            {save.isPending && <span className="self-center">Speichert …</span>}
          </span>
        }
      >
        {(error ?? query.error) && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{error?.failure.message ?? (query.error as Error).message}</p>
            {error !== null && error.failure.details.length > 1 && (
              <ul className="mt-1 list-inside list-disc text-xs">
                {error.failure.details.map((detail) => (
                  <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
                ))}
              </ul>
            )}
            {error?.failure.isConflict && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
          </Banner>
        )}

        {selected === null || values === null ? (
          <ListMessage loading={query.isLoading}>{query.isLoading ? 'Lädt …' : 'Noch kein Verkehrsträger erfasst.'}</ListMessage>
        ) : (
          <fieldset disabled={formDisabled} className="grid grid-cols-[minmax(16rem,1fr)_2fr] gap-6">
            {/* Links: Verkehrsträger und Reederei (grdQuotationCarrier1). */}
            <div className="flex flex-col gap-3">
              <FormGrid className="grid-cols-[7rem_1fr] items-center">
                <Label htmlFor="offer-carrier-type">Verkehrsträger</Label>
                <Select
                  id="offer-carrier-type"
                  value={String(values.carrierTypeNumber)}
                  onChange={(event) => {
                    const next = { ...values, carrierTypeNumber: Number(event.target.value) }
                    setDraft({ carrierId: selected.id, values: next })
                    commit(next)
                  }}
                >
                  <option value="0">(kein)</option>
                  {carrierTypeOptions(carrierTypes, values.carrierTypeNumber).map((option) => (
                    <option key={option.value} value={option.value}>
                      {option.label}
                    </option>
                  ))}
                </Select>
              </FormGrid>
              <OfferAddressBox
                id="offer-carrier-shipping"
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

            {/* Rechts oben: Laufzeit, Masse, Termine (grdQuotationCarrier2); unten: Sendung (grdQuotationCarrier3). */}
            <div className="flex flex-col gap-4">
              <FormGrid className="grid-cols-[8rem_minmax(0,1fr)_8rem_minmax(0,1fr)_7rem_minmax(0,1fr)] items-center">
                {textInput('duration', 'Laufzeit', 'offer-carrier-duration')}
                <span className="col-span-4" />
                {measureInput('volumeM3', 'offer-carrier-volume-m3')}
                {measureInput('volumeCuft', 'offer-carrier-volume-cuft')}
                {dateInput('pickupDate', 'Abholdatum', 'offer-carrier-pickup')}
                {measureInput('weightKg', 'offer-carrier-weight-kg')}
                {measureInput('weightCuft', 'offer-carrier-weight-cuft')}
                {dateInput('deliveryDate', 'Lieferdatum', 'offer-carrier-delivery')}
                {measureInput('weightLbs', 'offer-carrier-weight-lbs')}
                {countInput('collisCount', 'offer-carrier-collis')}
                {dateInput('packingDate', 'Packdatum', 'offer-carrier-packing')}
              </FormGrid>
              <FormGrid className="grid-cols-[8rem_minmax(0,1fr)_10rem_minmax(0,1.4fr)] items-center">
                {textInput('airline', 'Fluglinie', 'offer-carrier-airline')}
                {dateAndCity('etsDate', 'etsCity', 'ETS Datum/Ort', 'offer-carrier-ets')}
                {textInput('shipName', 'Schiffsname', 'offer-carrier-ship')}
                {dateAndCity('etaDate', 'etaCity', 'ETA Datum/Ort', 'offer-carrier-eta')}
                {textInput('awb', 'AWB', 'offer-carrier-awb')}
                {textInput('chargeableWeightText', 'Chargeable weight(lbs)', 'offer-carrier-chargeable')}
                {textInput('billOfLadingNo', 'B/L Nr.', 'offer-carrier-bl')}
                {textInput('motorVehicleText', 'Motor-Fahrzeug', 'offer-carrier-motor')}
                {textInput('sealNo', 'Plomben Nr.', 'offer-carrier-seal')}
                {countInput('liftvanCount', 'offer-carrier-liftvans')}
                {textInput('containerNo', 'Container Nr.', 'offer-carrier-container')}
                {countInput('skyboxCount', 'offer-carrier-skyboxes')}
              </FormGrid>
            </div>
          </fieldset>
        )}

        {/* Liste der Verkehrsträger (dlvQuotationCarrier). */}
        <div className="mt-4 max-h-72 overflow-auto">
          <Table>
            <TableHead>
              <tr>
                <Th className="w-14" numeric>
                  Nr.
                </Th>
                <Th>Verkehrsträger</Th>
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
                  <Tr key={carrier.id} selected={isSelected} muted={!carrier.isActive}>
                    <Td numeric>{carrier.sortOrder}</Td>
                    <Td flush>
                      <CellButton selected={isSelected} onClick={() => select(carrier)}>
                        {carrierTypeLabel(carrierTypes, carrier.carrierTypeNumber) || <span className="text-ink-subtle">(ohne Verkehrsträger)</span>}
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
          {!query.isLoading && carriers.length === 0 && <ListMessage>Noch kein Verkehrsträger erfasst.</ListMessage>}
        </div>
      </Section>
    </div>
  )
}
