import { useMutation, useQuery } from '@tanstack/react-query'
import { type FormEvent, useEffect, useId, useMemo, useState } from 'react'
import {
  Banner,
  Button,
  Checkbox,
  Chip,
  Dialog,
  DialogActions,
  Field,
  FormGrid,
  Label,
  NumberInput,
  Select,
  Table,
  TableHead,
  Td,
  TextInput,
  Th,
  Tr,
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { countriesQueryKey, countryApi } from '../../address/countries/countryApi'
import type { CustomerOption } from '../../customer/customers/customerApi'
import { customerLabel, OrderCustomerPicker } from '../../order/orders/OrderCustomerPicker'
import { departmentsApi } from '../../systemadmin/departments/departmentsApi'
import {
  departmentOptionLabel,
  departmentOptionsParams,
  departmentOptionsQueryKey,
  type LocationData,
  type LocationDetail,
  type LocationNode,
  locationLimits,
  structureApi,
} from './structureApi'
import { formatMeasure, measureText, parseMeasure } from './structureFormat'
import { canContain, isMovableKind, isStockKind, type LocationKind, locationKindNames } from './warehouseTypes'

// Eigenschaften-Dialoge (XW:714-970) je Art: Lager (Bereich, Name*, Kunde, Summen R-L08, Adresse,
// Reparatur), Stockwerk und Gestell (Name*, Volumen), Fach (Name*, Volumen, OZL, ZFL, Reservieren,
// Bereiche), Container und Liftvan (Name, Nummer*, im Lager, Vermietet, Masse, Volumen, Bereiche).
// «Verfügbar/Belegt (total)», «Volumen (belegt)» und «Transfer (Kran)» entfallen (W-L04, W-L06).
// OK speichert sofort mit der Versionsmarke (A-L04).

export type LocationDialogMode =
  | { type: 'create'; kind: LocationKind; parent: LocationNode | null }
  | { type: 'edit'; detail: LocationDetail }

export interface LocationDialogProps {
  mode: LocationDialogMode
  isAdministrator: boolean
  onClose: () => void
  onSaved: (detail: LocationDetail) => void
  /** «Bereiche zuordnen» (nur beim Ändern). */
  onEditShares: (detail: LocationDetail) => void
  onDirtyChange: (dirty: boolean) => void
}

interface FormState {
  name: string
  number: string
  volume: string
  length: string
  breadth: string
  height: string
  departmentId: string
  customer: { id: string; label: string } | null
  street1: string
  street2: string
  postalCode: string
  city: string
  countryId: string
  phone: string
  fax: string
  isRepair: boolean
  isBonded: boolean
  isFreeZone: boolean
  isReserved: boolean
  checkedIn: boolean
}

type FieldErrors = Partial<Record<'name' | 'number' | 'volume' | 'length' | 'breadth' | 'height' | 'departmentId', string>>

function initialState(mode: LocationDialogMode): FormState {
  if (mode.type === 'edit') {
    const detail = mode.detail
    return {
      name: detail.name,
      number: detail.number,
      volume: measureText(detail.volumeM3),
      length: measureText(detail.lengthM),
      breadth: measureText(detail.breadthM),
      height: measureText(detail.heightM),
      departmentId: detail.departmentId ?? '',
      customer: detail.customerId ? { id: detail.customerId, label: detail.customerName || '(unbekannter Kunde)' } : null,
      street1: detail.street1,
      street2: detail.street2,
      postalCode: detail.postalCode,
      city: detail.city,
      countryId: detail.countryId ?? '',
      phone: detail.phone,
      fax: detail.fax,
      isRepair: detail.isRepair,
      isBonded: detail.isBonded,
      isFreeZone: detail.isFreeZone,
      isReserved: detail.isReserved,
      checkedIn: detail.isCheckedIn,
    }
  }
  return {
    name: '',
    number: '',
    volume: '',
    length: '',
    breadth: '',
    height: '',
    departmentId: '',
    customer: null,
    street1: '',
    street2: '',
    postalCode: '',
    city: '',
    countryId: '',
    phone: '',
    fax: '',
    isRepair: false,
    isBonded: false,
    isFreeZone: false,
    isReserved: false,
    checkedIn: mode.parent !== null && canContain(mode.parent.kind, mode.kind),
  }
}

function validate(kind: LocationKind, state: FormState, departmentRequired: boolean): { errors: FieldErrors; data: LocationData | null } {
  const errors: FieldErrors = {}
  const movable = isMovableKind(kind)
  if (!movable && state.name.trim() === '') {
    errors.name = 'Bitte einen Namen eingeben.'
  }
  if (movable && state.number.trim() === '') {
    errors.number = 'Bitte eine Nummer eingeben.'
  }
  if (departmentRequired && state.departmentId === '') {
    errors.departmentId = 'Bitte einen Bereich wählen.'
  }
  const measure = (key: 'volume' | 'length' | 'breadth' | 'height') => {
    const value = parseMeasure(state[key], locationLimits.maxMeasure)
    if (value === null) {
      errors[key] = 'Zahl ab 0 mit höchstens zwei Nachkommastellen.'
      return 0
    }
    return value
  }
  const volume = kind === 1 ? 0 : measure('volume')
  const length = movable ? measure('length') : 0
  const breadth = movable ? measure('breadth') : 0
  const height = movable ? measure('height') : 0
  if (Object.keys(errors).length > 0) {
    return { errors, data: null }
  }
  return {
    errors,
    data: {
      name: state.name.trim(),
      number: movable ? state.number.trim() : '',
      volumeM3: volume,
      departmentId: kind === 1 && state.departmentId !== '' ? state.departmentId : null,
      customerId: kind === 1 ? (state.customer?.id ?? null) : null,
      street1: kind === 1 ? state.street1.trim() : '',
      street2: kind === 1 ? state.street2.trim() : '',
      postalCode: kind === 1 ? state.postalCode.trim() : '',
      city: kind === 1 ? state.city.trim() : '',
      countryId: kind === 1 && state.countryId !== '' ? state.countryId : null,
      phone: kind === 1 ? state.phone.trim() : '',
      fax: kind === 1 ? state.fax.trim() : '',
      isRepair: kind === 1 && state.isRepair,
      isBonded: kind === 4 && state.isBonded,
      isFreeZone: kind === 4 && state.isFreeZone,
      isReserved: kind === 4 && state.isReserved,
      lengthM: length,
      breadthM: breadth,
      heightM: height,
    },
  }
}

export function LocationDialog({ mode, isAdministrator, onClose, onSaved, onEditShares, onDirtyChange }: LocationDialogProps) {
  const id = useId()
  const kind = mode.type === 'edit' ? mode.detail.kind : mode.kind
  const detail = mode.type === 'edit' ? mode.detail : null
  const [initial] = useState(() => initialState(mode))
  const [state, setState] = useState<FormState>(initial)
  const [errors, setErrors] = useState<FieldErrors>({})
  const readOnly = detail !== null && !detail.canEdit
  const departmentEditable = detail !== null ? detail.canChangeDepartment : isAdministrator
  const flagsEditable = detail === null || detail.canEditFlags
  const checkInPossible = mode.type === 'create' && mode.parent !== null && canContain(mode.parent.kind, kind)
  const dirty = useMemo(() => JSON.stringify(state) !== JSON.stringify(initial), [state, initial])

  useEffect(() => {
    onDirtyChange(dirty)
  }, [dirty, onDirtyChange])
  useEffect(() => () => onDirtyChange(false), [onDirtyChange])

  const departments = useQuery({
    queryKey: departmentOptionsQueryKey,
    queryFn: () => departmentsApi.options(departmentOptionsParams),
    enabled: kind === 1,
  })
  const countries = useQuery({
    queryKey: countriesQueryKey('de'),
    queryFn: () => countryApi.list('de'),
    enabled: kind === 1,
  })

  const save = useMutation({
    mutationFn: (data: LocationData) =>
      mode.type === 'edit'
        ? structureApi.update(mode.detail.id, mode.detail.version, data)
        : structureApi.create(mode.kind, state.checkedIn && mode.parent ? mode.parent.id : null, data),
    onSuccess: (saved) => onSaved(saved),
  })

  const set = <K extends keyof FormState>(key: K, value: FormState[K]) => setState((current) => ({ ...current, [key]: value }))

  const submit = (event: FormEvent) => {
    event.preventDefault()
    if (readOnly) {
      return
    }
    const result = validate(kind, state, kind === 1 && departmentEditable && (detail === null || detail.departmentId !== null))
    setErrors(result.errors)
    if (result.data) {
      save.mutate(result.data)
    }
  }

  const title = `${locationKindNames[kind]}${detail ? ` «${detail.label}»` : ' – neu'}`
  const busy = save.isPending
  const failure = save.error instanceof ApiError ? save.error : save.error ? new ApiError(0, '', save.error.message, []) : null
  const movable = isMovableKind(kind)

  const measureField = (key: 'volume' | 'length' | 'breadth' | 'height', label: string) => (
    <Field label={label} htmlFor={`${id}-${key}`} error={errors[key]}>
      <NumberInput
        id={`${id}-${key}`}
        className="w-32"
        value={state[key]}
        invalid={errors[key] !== undefined}
        onChange={(event) => set(key, event.target.value)}
      />
    </Field>
  )

  return (
    <Dialog title={title} size={kind === 1 ? 'md' : 'sm'} dismissible={!busy} onClose={onClose}>
      <form onSubmit={submit} noValidate>
        {failure && (
          <Banner tone="error" role="alert" className="mb-3">
            {failure.isConflict ? 'Der Ort wurde inzwischen geändert. Bitte schliessen und neu öffnen.' : failure.message}
          </Banner>
        )}
        <FormGrid as="fieldset" disabled={readOnly || busy} className="grid-cols-[9rem_1fr]">
          {kind === 1 && (
            <Field label="Bereich" htmlFor={`${id}-department`} required={departmentEditable} error={errors.departmentId}>
              <Select
                id={`${id}-department`}
                value={state.departmentId}
                disabled={!departmentEditable}
                invalid={errors.departmentId !== undefined}
                onChange={(event) => set('departmentId', event.target.value)}
              >
                <option value="">{departmentEditable ? '– wählen –' : detail ? detail.departmentName || '–' : 'Eigener Bereich'}</option>
                {(departments.data ?? [])
                  .filter((department) => !department.isDeleted || department.id === detail?.departmentId)
                  .map((department) => (
                    <option key={department.id} value={department.id}>
                      {departmentOptionLabel(department)}
                    </option>
                  ))}
              </Select>
            </Field>
          )}
          <Field label="Name" htmlFor={`${id}-name`} required={!movable} error={errors.name}>
            <TextInput
              id={`${id}-name`}
              value={state.name}
              maxLength={locationLimits.name}
              invalid={errors.name !== undefined}
              onChange={(event) => set('name', event.target.value)}
            />
          </Field>
          {movable && (
            <Field label="Nummer" htmlFor={`${id}-number`} required error={errors.number}>
              <TextInput
                id={`${id}-number`}
                className="w-48"
                value={state.number}
                maxLength={locationLimits.number}
                invalid={errors.number !== undefined}
                onChange={(event) => set('number', event.target.value)}
              />
            </Field>
          )}
          {movable && (
            <>
              <span />
              <div className="flex flex-wrap gap-x-6 gap-y-1">
                <Checkbox
                  label="im Lager"
                  checked={state.checkedIn}
                  disabled={!checkInPossible}
                  title={mode.type === 'create' && !checkInPossible ? 'Einchecken nur unter einem Fach (Liftvan auch unter einem Container).' : undefined}
                  onChange={(checked) => set('checkedIn', checked)}
                />
                <Checkbox label="Vermietet" checked={detail?.isRented ?? false} disabled />
              </div>
            </>
          )}
          {kind === 1 && (
            <>
              <Label>Kunde</Label>
              <div className="min-w-0">
                {state.customer ? (
                  <Chip onRemove={readOnly ? undefined : () => set('customer', null)} removeLabel="Kunde entfernen">
                    {state.customer.label}
                  </Chip>
                ) : (
                  <OrderCustomerPicker
                    inputId={`${id}-customer`}
                    label="Kunde suchen"
                    disabled={readOnly || busy}
                    onPick={(customer: CustomerOption) => set('customer', { id: customer.id, label: customerLabel(customer) })}
                  />
                )}
              </div>
              {detail?.totals && (
                <>
                  <Label>Gestelle (total)</Label>
                  <TextInput className="w-32" readOnly value={String(detail.totals.racks)} aria-label="Gestelle (total)" />
                  <Label>Fächer (total)</Label>
                  <TextInput className="w-32" readOnly value={String(detail.totals.bins)} aria-label="Fächer (total)" />
                  <Label>Volumen (total)</Label>
                  <TextInput className="w-32" readOnly value={formatMeasure(detail.totals.volumeM3)} aria-label="Volumen (total)" />
                </>
              )}
              <Field label="Strasse 1" htmlFor={`${id}-street1`}>
                <TextInput id={`${id}-street1`} value={state.street1} maxLength={locationLimits.street} onChange={(event) => set('street1', event.target.value)} />
              </Field>
              <Field label="Strasse 2" htmlFor={`${id}-street2`}>
                <TextInput id={`${id}-street2`} value={state.street2} maxLength={locationLimits.street} onChange={(event) => set('street2', event.target.value)} />
              </Field>
              <Label htmlFor={`${id}-zip`}>Plz./Ort</Label>
              <div className="flex gap-2">
                <TextInput
                  id={`${id}-zip`}
                  className="w-24"
                  aria-label="Postleitzahl"
                  value={state.postalCode}
                  maxLength={locationLimits.postalCode}
                  onChange={(event) => set('postalCode', event.target.value)}
                />
                <TextInput aria-label="Ort" value={state.city} maxLength={locationLimits.city} onChange={(event) => set('city', event.target.value)} />
              </div>
              <Field label="Land" htmlFor={`${id}-country`}>
                <Select id={`${id}-country`} value={state.countryId} onChange={(event) => set('countryId', event.target.value)}>
                  <option value="">–</option>
                  {(countries.data ?? [])
                    .filter((country) => !country.isDeleted || country.id === state.countryId)
                    .map((country) => (
                      <option key={country.id} value={country.id}>
                        {country.name}
                      </option>
                    ))}
                </Select>
              </Field>
              <Field label="Telefon" htmlFor={`${id}-phone`}>
                <TextInput id={`${id}-phone`} value={state.phone} maxLength={locationLimits.phone} onChange={(event) => set('phone', event.target.value)} />
              </Field>
              <Field label="Telefax" htmlFor={`${id}-fax`}>
                <TextInput id={`${id}-fax`} value={state.fax} maxLength={locationLimits.phone} onChange={(event) => set('fax', event.target.value)} />
              </Field>
              <span />
              <Checkbox label="Reparatur" checked={state.isRepair} onChange={(checked) => set('isRepair', checked)} />
            </>
          )}
          {movable && (
            <>
              {measureField('length', 'Länge (m)')}
              {measureField('breadth', 'Breite (m)')}
              {measureField('height', 'Höhe (m)')}
            </>
          )}
          {kind !== 1 && measureField('volume', 'Volumen (m³)')}
          {kind === 4 && (
            <>
              <span />
              <div className="flex flex-wrap gap-x-6 gap-y-1">
                <Checkbox
                  label="OZL"
                  checked={state.isBonded}
                  disabled={!flagsEditable}
                  title={flagsEditable ? 'Offenes Zolllager' : 'Nur an einem Fach ohne Unterorte, Bestand und Belegung (sonst Administrator).'}
                  onChange={(checked) => set('isBonded', checked)}
                />
                <Checkbox
                  label="ZFL"
                  checked={state.isFreeZone}
                  disabled={!flagsEditable}
                  title={flagsEditable ? 'Zollfreilager' : 'Nur an einem Fach ohne Unterorte, Bestand und Belegung (sonst Administrator).'}
                  onChange={(checked) => set('isFreeZone', checked)}
                />
                <Checkbox label="Reservieren" checked={state.isReserved} onChange={(checked) => set('isReserved', checked)} />
              </div>
            </>
          )}
        </FormGrid>
        {isStockKind(kind) && (
          <div className="mt-3">
            <div className="mb-1 flex items-center justify-between gap-2">
              <span className="text-xs font-semibold text-ink-muted">Bereiche</span>
              <Button
                size="sm"
                disabled={detail === null || !detail.canEditShares || busy || dirty}
                title={
                  detail === null
                    ? 'Nach dem Anlegen; ein neuer Ort erhält den Bereich des Benutzers.'
                    : !detail.canEditShares
                      ? 'Nur der Administrator ordnet Bereiche zu.'
                      : dirty
                        ? 'Zuerst die Änderungen speichern.'
                        : undefined
                }
                onClick={() => detail && onEditShares(detail)}
              >
                Bereiche zuordnen
              </Button>
            </div>
            <div className="max-h-32 overflow-auto rounded-control border border-line">
              <Table singleLine dense aria-label="Zugeordnete Bereiche">
                <TableHead>
                  <tr>
                    <Th>Beschreibung</Th>
                  </tr>
                </TableHead>
                <tbody>
                  {(detail?.shares ?? []).map((share) => (
                    <Tr key={share.departmentId} plain>
                      <Td>{share.departmentName || share.departmentId}</Td>
                    </Tr>
                  ))}
                </tbody>
              </Table>
            </div>
          </div>
        )}
        <DialogActions>
          <Button onClick={onClose} disabled={busy}>
            {readOnly ? 'Schliessen' : 'Abbrechen'}
          </Button>
          {!readOnly && (
            <Button variant="primary" type="submit" disabled={busy}>
              OK
            </Button>
          )}
        </DialogActions>
      </form>
    </Dialog>
  )
}
