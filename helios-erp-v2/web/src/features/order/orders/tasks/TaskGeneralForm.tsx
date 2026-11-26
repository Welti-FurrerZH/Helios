import { useQuery } from '@tanstack/react-query'
import type { ReactNode } from 'react'
import { Checkbox, Field, FormGrid, Label, NumberInput, Select, TextInput } from '../../../../components/ui'
import { formatDate } from '../../../../lib/format'
import { apiDate, apiId, apiTime, type SelectOption, shortTime, typeOptions } from '../../../quotation/offers/offerDrafts'
import { useOfferDepartments, useOfferTypeValues } from '../../../quotation/offers/OfferHeaderForm'
import { OfferSaveForm, type OfferSaving } from '../../../quotation/offers/OfferSaveForm'
import { orderLimits, orderTypeGroups } from '../orderApi'
import { defaultDepotTimes, type TaskDraft } from '../orderDrafts'
import { type OrderTask, orderTaskApi, orderTaskDefaultsQueryKey } from './orderTaskApi'

// Angaben der gewählten Etappe im Reiter «Allgemein» (Order.resolved.xml:1964-2030): «In
// Disposition anzeigen» mit Dispositionsbereich, Arbeitsschrittnr., Optionen, Bezeichnung,
// Datum/Zeit (Text), Datumsbereich, Depot- und Kunden-Zeit im 15-Minuten-Raster, Pause,
// Versicherung und «Disponieren». Die Gruppen einer Zeile brechen als Ganzes um: Beschriftung und
// Feld bleiben zusammen. «Rücknahme» bleibt wie im Original unsichtbar.

interface Props {
  task: OrderTask
  draft: TaskDraft
  set: <K extends keyof TaskDraft>(key: K, value: TaskDraft[K]) => void
  patch: (values: Partial<TaskDraft>) => void
  /** Felder gesperrt (kein Recht, Etappe nicht bearbeitbar, lädt oder speichert). */
  disabled: boolean
  fieldError: (key: string) => string | undefined
  saving: OfferSaving
  /** Schaltfläche «Disponieren» (Paket 6) oder ihr Platzhalter. */
  scheduleAction: ReactNode
}

const id = (key: string) => `order-task-${key}`

export function TaskGeneralForm({ task, draft, set, patch, disabled, fieldError, saving, scheduleAction }: Props) {
  const { departments } = useOfferDepartments()
  const insurances = useOfferTypeValues(orderTypeGroups.taskInsurance).values
  // Zeiten von «Depot» (R-31, auf dem Server einstellbar) und Abschlussdatum des Dossiers (R-33).
  const defaultsQuery = useQuery({ queryKey: orderTaskDefaultsQueryKey(task.orderId), queryFn: () => orderTaskApi.defaults(task.orderId), enabled: task.orderId !== '', staleTime: 5 * 60_000 })
  const depotStart = defaultsQuery.data?.depotSwitchStart ?? defaultDepotTimes.from
  const depotStop = defaultsQuery.data?.depotSwitchStop ?? defaultDepotTimes.to
  const closingDate = defaultsQuery.data?.dossierClosingDate ?? null

  // Dispositionsbereich: nur Bereiche mit Kennzeichen «Dispositionsbereich» (X:1274).
  const schedulingOptions: SelectOption[] = departments
    .filter((department) => department.isSchedulingDepartment && !department.isDeleted)
    .map((department) => ({ value: department.id, label: department.name }))
  if (draft.schedulingDepartmentId !== null && !schedulingOptions.some((option) => option.value === draft.schedulingDepartmentId)) {
    const known = departments.find((department) => department.id === draft.schedulingDepartmentId)
    schedulingOptions.push({ value: draft.schedulingDepartmentId, label: known ? `${known.name}${known.isDeleted ? ' (gelöscht)' : ''}` : '…' })
  }

  // «Versicherung durch WF» zeigte das Original nur einer Firma (X:573-574); hier, sobald der Typ Werte hat.
  const insuranceOptions = typeOptions(insurances, draft.insuranceNumber)
  const showInsurance = insuranceOptions.length > 0

  const depotActive = draft.depotTimeFrom !== null || draft.depotTimeTo !== null || draft.customerTimeFrom !== null || draft.customerTimeTo !== null

  /** R-31: «Depot» setzt alle vier Zeiten auf die Vorgabe; ausschalten leert sie. */
  const toggleDepot = (checked: boolean) =>
    patch(
      checked
        ? { depotTimeFrom: depotStart, depotTimeTo: depotStop, customerTimeFrom: depotStart, customerTimeTo: depotStop }
        : { depotTimeFrom: null, depotTimeTo: null, customerTimeFrom: null, customerTimeTo: null },
    )

  const time = (key: 'depotTimeFrom' | 'depotTimeTo' | 'customerTimeFrom' | 'customerTimeTo', label?: string) => (
    <TextInput
      id={id(key)}
      aria-label={label}
      type="time"
      step={900}
      className="w-28"
      disabled={disabled || !depotActive}
      aria-invalid={fieldError(key) !== undefined}
      value={shortTime(draft[key])}
      onChange={(event) => set(key, apiTime(event.target.value))}
    />
  )

  const timeError = fieldError('depotTimeFrom') ?? fieldError('depotTimeTo') ?? fieldError('customerTimeFrom') ?? fieldError('customerTimeTo')

  return (
    <OfferSaveForm saving={saving} label="Bestellung">
      <FormGrid className="grid-cols-[9rem_minmax(0,1fr)]">
        <span />
        <Field error={fieldError('schedulingDepartmentId') ?? fieldError('showInScheduling')}>
          <div className="flex flex-wrap items-center gap-x-5 gap-y-2">
            <Checkbox fieldHeight disabled={disabled} checked={draft.showInScheduling} onChange={(checked) => set('showInScheduling', checked)}>
              In Disposition anzeigen
            </Checkbox>
            <span className="flex items-center gap-2">
              <Label htmlFor={id('schedulingDepartmentId')} required={draft.showInScheduling}>
                Dispositionsbereich
              </Label>
              <Select
                id={id('schedulingDepartmentId')}
                className="w-56"
                disabled={disabled}
                aria-invalid={fieldError('schedulingDepartmentId') !== undefined}
                value={draft.schedulingDepartmentId ?? ''}
                onChange={(event) => set('schedulingDepartmentId', apiId(event.target.value))}
              >
                <option value="">(keiner)</option>
                {schedulingOptions.map((option) => (
                  <option key={option.value} value={option.value}>
                    {option.label}
                  </option>
                ))}
              </Select>
            </span>
          </div>
        </Field>

        <Label htmlFor={id('number')}>Arbeitsschrittnr.</Label>
        <Field error={fieldError('name') ?? fieldError('dateTimeText')}>
          <div className="flex flex-wrap items-center gap-x-5 gap-y-2">
            <span className="flex items-center gap-3">
              <TextInput id={id('number')} className="w-16" readOnly value={String(task.number)} />
              <Checkbox fieldHeight disabled={disabled} checked={draft.isOption} onChange={(checked) => set('isOption', checked)}>
                Optionen
              </Checkbox>
            </span>
            <span className="flex min-w-72 flex-1 items-center gap-2">
              <Label htmlFor={id('name')}>Bezeichnung</Label>
              <div className="min-w-0 flex-1">
                <TextInput
                  id={id('name')}
                  maxLength={orderLimits.taskName}
                  disabled={disabled}
                  aria-invalid={fieldError('name') !== undefined}
                  value={draft.name}
                  onChange={(event) => set('name', event.target.value)}
                />
              </div>
            </span>
            <span className="flex min-w-72 flex-1 items-center gap-2">
              <Label htmlFor={id('dateTimeText')}>Datum/Zeit (Text)</Label>
              <div className="min-w-0 flex-1">
                <TextInput
                  id={id('dateTimeText')}
                  maxLength={orderLimits.taskDateTimeText}
                  disabled={disabled}
                  value={draft.dateTimeText}
                  onChange={(event) => set('dateTimeText', event.target.value)}
                />
              </div>
            </span>
          </div>
        </Field>

        <Label htmlFor={id('dateFrom')} required>
          Datumsbereich
        </Label>
        <Field
          error={fieldError('dateFrom') ?? fieldError('dateTo') ?? timeError ?? fieldError('breakHours') ?? fieldError('insuranceNumber')}
          hint={closingDate !== null ? `Das Dossier schliesst am ${formatDate(closingDate)}; spätere Daten lehnt der Server ab.` : undefined}
        >
          <div className="flex flex-wrap items-center gap-x-5 gap-y-2">
            <span className="flex items-center gap-2">
              <TextInput
                id={id('dateFrom')}
                type="date"
                className="w-40"
                required
                disabled={disabled}
                aria-invalid={fieldError('dateFrom') !== undefined}
                value={draft.dateFrom}
                onChange={(event) => set('dateFrom', event.target.value)}
              />
              <span className="text-sm text-ink-muted">–</span>
              <TextInput
                id={id('dateTo')}
                type="date"
                aria-label="Datum bis"
                className="w-40"
                disabled={disabled}
                aria-invalid={fieldError('dateTo') !== undefined}
                value={draft.dateTo ?? ''}
                onChange={(event) => set('dateTo', apiDate(event.target.value))}
              />
            </span>
            <span className="flex items-center gap-2">
              <Checkbox fieldHeight disabled={disabled} checked={depotActive} title="Zeiten der Bestellung" onChange={toggleDepot}>
                Depot
              </Checkbox>
              {time('depotTimeFrom', 'Depot von')}
              <span className="text-sm text-ink-muted">–</span>
              {time('depotTimeTo', 'Depot bis')}
            </span>
            <span className="flex items-center gap-2">
              <Label htmlFor={id('customerTimeFrom')}>Kunde</Label>
              {time('customerTimeFrom')}
              <span className="text-sm text-ink-muted">–</span>
              {time('customerTimeTo', 'Kunde bis')}
            </span>
            <span className="flex items-center gap-2">
              <Label htmlFor={id('breakHours')}>Pause</Label>
              <NumberInput
                id={id('breakHours')}
                className="w-20"
                disabled={disabled}
                aria-invalid={fieldError('breakHours') !== undefined}
                value={draft.breakHours}
                onChange={(event) => set('breakHours', event.target.value)}
              />
            </span>
            {showInsurance && (
              <span className="flex items-center gap-2">
                <Label htmlFor={id('insuranceNumber')}>Versicherung durch WF</Label>
                <Select id={id('insuranceNumber')} className="w-44" disabled={disabled} value={String(draft.insuranceNumber)} onChange={(event) => set('insuranceNumber', Number(event.target.value))}>
                  <option value="0">(keine)</option>
                  {insuranceOptions.map((option) => (
                    <option key={option.value} value={option.value}>
                      {option.label}
                    </option>
                  ))}
                </Select>
              </span>
            )}
          </div>
        </Field>

        <span />
        <div>{scheduleAction}</div>
      </FormGrid>
    </OfferSaveForm>
  )
}
