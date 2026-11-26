import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useId, useMemo, useState } from 'react'
import { Banner, Button, Dialog, DialogActions, Field, FormGrid, Label, ListMessage, SectionTitle, Select, TextInput } from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import { employeeApi, employeeLeavesQueryPrefix, employeeOptionsQueryKey, type EmployeeOptionsFilter } from '../../../employee/employees/employeeApi'
import { vehicleApi, vehicleLeavesQueryPrefix, vehicleOptionsQueryKey, type VehicleOptionsFilter } from '../../../employee/vehicles/vehicleApi'
import { apiTime, shortTime, toApiError } from '../../../quotation/offers/offerDrafts'
import { type OrderTask, orderTaskApi, orderTaskQueryKey } from '../tasks/orderTaskApi'
import {
  type AssignmentAdded,
  assignmentApi,
  busyRangeMaxDays,
  busyResourcesQueryKey,
  busyResourcesQueryPrefix,
  daysBetween,
  isDayInRange,
  type NewTaskAssignment,
  resourceKinds,
  taskAssignmentsQueryKey,
  windowsOverlap,
} from './assignmentApi'
import { skillOptions, useSkills } from './resourceOptions'

// Dialog «Ressource auswählen» (Order.resolved.xml:1354-1417): 1. Datum/Zeit (aus der Bestellung
// vorbelegt), 2. Fähigkeit, 3. Ressource. «Mitarbeiter» und «Fahrzeug» laden die Verfügbaren des
// Dispositionsbereichs (X:818-847): aktiv, ohne Absenz bzw. Ausfall, der Zeitraum und Depot-Zeit
// schneidet (Modul Mitarbeiter), und nicht schon zugeteilt (`GET order/assignments/busy`). «Ok» legt
// je gewählter Ressource eine Wunsch-Zuteilung an (X:222-286, Entwurf 5.5).

interface Props {
  orderId: string
  taskId: string
  onClose: () => void
  /** Alles angelegt: der Dialog schliesst, die Liste liest neu. */
  onAdded: (results: { label: string; added: AssignmentAdded }[]) => void
}

interface Draft {
  dateFrom: string
  dateTo: string
  /** Zeiten wie im Feld: «HH:mm» oder leer. */
  depotFrom: string
  depotTo: string
  customerFrom: string
  customerTo: string
  functionId: string
  employeeId: string
  vehicleId: string
}

const draftOf = (task: OrderTask): Draft => ({
  dateFrom: task.data.dateFrom,
  dateTo: task.data.dateTo ?? task.data.dateFrom,
  depotFrom: shortTime(task.data.depotTimeFrom),
  depotTo: shortTime(task.data.depotTimeTo),
  customerFrom: shortTime(task.data.customerTimeFrom),
  customerTo: shortTime(task.data.customerTimeTo),
  functionId: '',
  employeeId: '',
  vehicleId: '',
})

const onRaster = (value: string): boolean => value === '' || Number(value.slice(3, 5)) % 15 === 0

/** Fehler der Angaben oder `null`. */
function problemOf(draft: Draft): string | null {
  if (draft.dateFrom === '') {
    return 'Bitte das Datum eingeben.'
  }
  if (draft.dateTo !== '' && draft.dateTo < draft.dateFrom) {
    return '«Datum bis» liegt vor «Datum von».'
  }
  if ((draft.depotFrom === '') !== (draft.depotTo === '')) {
    return '«Depot von» und «Depot bis» gehören zusammen: bitte beide Zeiten eingeben oder beide leeren.'
  }
  if (draft.depotFrom === '' && (draft.customerFrom !== '' || draft.customerTo !== '')) {
    return 'Kundenzeiten gelten nur mit Depot-Zeiten: bitte zuerst «Depot von» und «Depot bis» eingeben.'
  }
  if (draft.depotFrom !== '' && draft.depotTo <= draft.depotFrom) {
    return '«Depot bis» muss nach «Depot von» liegen.'
  }
  if (![draft.depotFrom, draft.depotTo, draft.customerFrom, draft.customerTo].every(onRaster)) {
    return 'Bitte die Zeiten in Viertelstunden eingeben (z. B. 06:30).'
  }
  return null
}

export function AssignmentDialog({ orderId, taskId, onClose, onAdded }: Props) {
  const baseId = useId()
  const queryClient = useQueryClient()
  const taskQuery = useQuery({ queryKey: orderTaskQueryKey(orderId, taskId), queryFn: () => orderTaskApi.get(orderId, taskId) })
  const task = taskQuery.data
  const [draft, setDraft] = useState<Draft | null>(task === undefined ? null : draftOf(task))
  const [saving, setSaving] = useState(false)
  const [message, setMessage] = useState<string | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const skills = useSkills()

  useEffect(() => {
    if (draft === null && task !== undefined) {
      setDraft(draftOf(task))
    }
  }, [draft, task])

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) => setDraft((current) => (current === null ? current : { ...current, [key]: value }))

  // Zeitraum und Fenster der Verfügbarkeit; ohne gültige Angaben wird nichts geladen.
  const problem = draft === null ? null : problemOf(draft)
  const from = draft?.dateFrom ?? ''
  const to = draft === null ? '' : draft.dateTo === '' ? draft.dateFrom : draft.dateTo
  const windowFrom = draft !== null && draft.depotFrom !== '' ? apiTime(draft.depotFrom) : null
  const windowTo = draft !== null && draft.depotTo !== '' ? apiTime(draft.depotTo) : null
  const rangeTooLong = from !== '' && to !== '' && daysBetween(from, to) > busyRangeMaxDays
  const ready = draft !== null && problem === null && !rangeTooLong

  const departmentId = task?.data.schedulingDepartmentId ?? undefined
  const functionId = draft === null || draft.functionId === '' ? undefined : draft.functionId
  const employeeFilter: EmployeeOptionsFilter = { departmentId, functionId }
  const vehicleFilter: VehicleOptionsFilter = { departmentId }

  const employeesQuery = useQuery({ queryKey: employeeOptionsQueryKey(employeeFilter), queryFn: () => employeeApi.options(employeeFilter), enabled: task !== undefined })
  const vehiclesQuery = useQuery({ queryKey: vehicleOptionsQueryKey(vehicleFilter), queryFn: () => vehicleApi.options(vehicleFilter), enabled: task !== undefined })
  const employeeLeavesQuery = useQuery({
    queryKey: [...employeeLeavesQueryPrefix, 'range', from, to],
    queryFn: () => employeeApi.leavesInRange(from, to),
    enabled: ready,
  })
  const vehicleLeavesQuery = useQuery({
    queryKey: [...vehicleLeavesQueryPrefix, 'range', from, to],
    queryFn: () => vehicleApi.leavesInRange(from, to),
    enabled: ready,
  })
  const busyEmployeesQuery = useQuery({
    queryKey: busyResourcesQueryKey(from, to, windowFrom, windowTo, resourceKinds.employee),
    queryFn: () => assignmentApi.busy(from, to, windowFrom, windowTo, resourceKinds.employee),
    enabled: ready,
  })
  const busyVehiclesQuery = useQuery({
    queryKey: busyResourcesQueryKey(from, to, windowFrom, windowTo, resourceKinds.vehicle),
    queryFn: () => assignmentApi.busy(from, to, windowFrom, windowTo, resourceKinds.vehicle),
    enabled: ready,
  })

  const availableEmployees = useMemo(() => {
    if (!ready || employeesQuery.data === undefined || employeeLeavesQuery.data === undefined || busyEmployeesQuery.data === undefined) {
      return []
    }
    const absent = new Set(
      employeeLeavesQuery.data
        .filter((leave) => isDayInRange(leave.date, from, to) && windowsOverlap(leave.timeFrom, leave.timeTo, windowFrom, windowTo))
        .map((leave) => leave.staffMemberId),
    )
    const busy = new Set(busyEmployeesQuery.data.map((entry) => entry.resourceId))
    return employeesQuery.data.filter((entry) => entry.isActive && !absent.has(entry.id) && !busy.has(entry.id))
  }, [ready, employeesQuery.data, employeeLeavesQuery.data, busyEmployeesQuery.data, from, to, windowFrom, windowTo])

  const availableVehicles = useMemo(() => {
    if (!ready || vehiclesQuery.data === undefined || vehicleLeavesQuery.data === undefined || busyVehiclesQuery.data === undefined) {
      return []
    }
    const absent = new Set(
      vehicleLeavesQuery.data
        .filter((leave) => isDayInRange(leave.date, from, to) && windowsOverlap(leave.timeFrom, leave.timeTo, windowFrom, windowTo))
        .map((leave) => leave.vehicleId),
    )
    const busy = new Set(busyVehiclesQuery.data.map((entry) => entry.resourceId))
    return vehiclesQuery.data.filter((entry) => entry.isActive && !absent.has(entry.id) && !busy.has(entry.id))
  }, [ready, vehiclesQuery.data, vehicleLeavesQuery.data, busyVehiclesQuery.data, from, to, windowFrom, windowTo])

  // Eine gewählte Ressource, die nicht mehr verfügbar ist, fällt aus der Wahl.
  useEffect(() => {
    if (draft !== null && draft.employeeId !== '' && !availableEmployees.some((entry) => entry.id === draft.employeeId)) {
      set('employeeId', '')
    }
    if (draft !== null && draft.vehicleId !== '' && !availableVehicles.some((entry) => entry.id === draft.vehicleId)) {
      set('vehicleId', '')
    }
  }, [availableEmployees, availableVehicles, draft])

  const employeesLoading = ready && (employeesQuery.isFetching || employeeLeavesQuery.isFetching || busyEmployeesQuery.isFetching)
  const vehiclesLoading = ready && (vehiclesQuery.isFetching || vehicleLeavesQuery.isFetching || busyVehiclesQuery.isFetching)
  const loadFailure = employeesQuery.error ?? vehiclesQuery.error ?? employeeLeavesQuery.error ?? vehicleLeavesQuery.error ?? busyEmployeesQuery.error ?? busyVehiclesQuery.error

  const reloadEmployees = () => {
    void employeeLeavesQuery.refetch()
    void busyEmployeesQuery.refetch()
    void employeesQuery.refetch()
  }
  const reloadVehicles = () => {
    void vehicleLeavesQuery.refetch()
    void busyVehiclesQuery.refetch()
    void vehiclesQuery.refetch()
  }

  const submit = async () => {
    if (draft === null) {
      return
    }
    const invalid = problemOf(draft)
    if (invalid !== null) {
      setMessage(invalid)
      return
    }
    const jobs: { kind: number; id: string; label: string; functionId: string | null }[] = []
    const employee = availableEmployees.find((entry) => entry.id === draft.employeeId)
    if (employee !== undefined) {
      jobs.push({ kind: resourceKinds.employee, id: employee.id, label: employee.displayName, functionId: draft.functionId === '' ? null : draft.functionId })
    }
    const vehicle = availableVehicles.find((entry) => entry.id === draft.vehicleId)
    if (vehicle !== undefined) {
      jobs.push({ kind: resourceKinds.vehicle, id: vehicle.id, label: vehicle.displayName, functionId: vehicle.functionId })
    }
    if (jobs.length === 0) {
      setMessage('Bitte einen Mitarbeiter oder ein Fahrzeug wählen.')
      return
    }

    setMessage(null)
    setError(null)
    setSaving(true)
    const results: { label: string; added: AssignmentAdded }[] = []
    try {
      for (const job of jobs) {
        const input: NewTaskAssignment = {
          resourceKind: job.kind,
          resourceId: job.id,
          functionId: job.functionId,
          dateFrom: draft.dateFrom,
          dateTo: draft.dateTo === '' ? null : draft.dateTo,
          depotTimeFrom: apiTime(draft.depotFrom),
          depotTimeTo: apiTime(draft.depotTo),
          customerTimeFrom: apiTime(draft.customerFrom),
          customerTimeTo: apiTime(draft.customerTo),
        }
        results.push({ label: job.label, added: await assignmentApi.add(orderId, taskId, input) })
      }
      void queryClient.invalidateQueries({ queryKey: busyResourcesQueryPrefix })
      onAdded(results)
    } catch (failure) {
      setError(toApiError(failure))
      // Der Mitarbeiter (erste Zuteilung) ist schon angelegt: Wahl leeren, damit «Ok» ihn nicht noch
      // einmal anlegt, und die Liste neu lesen.
      if (results.length > 0) {
        set('employeeId', '')
        void queryClient.invalidateQueries({ queryKey: busyResourcesQueryPrefix })
        void queryClient.invalidateQueries({ queryKey: taskAssignmentsQueryKey(orderId, taskId) })
      }
    } finally {
      setSaving(false)
    }
  }

  const id = (key: string) => `${baseId}-${key}`
  const timeInput = (key: 'depotFrom' | 'depotTo' | 'customerFrom' | 'customerTo', label: string) => (
    <TextInput
      id={id(key)}
      aria-label={label}
      type="time"
      step={900}
      className="w-28"
      disabled={saving}
      value={draft?.[key] ?? ''}
      onChange={(event) => set(key, event.target.value)}
    />
  )

  const shownMessage = message ?? (problem !== null && draft !== null ? problem : rangeTooLong ? 'Der Zeitraum umfasst höchstens 400 Tage.' : null)

  return (
    <Dialog title="Ressource auswählen" size="md" dismissible={!saving} onClose={onClose}>
      {draft === null ? (
        <ListMessage loading dense>
          Lädt …
        </ListMessage>
      ) : (
        <form
          noValidate
          className="flex flex-col gap-3"
          onSubmit={(event) => {
            event.preventDefault()
            void submit()
          }}
        >
          <FormGrid className="grid-cols-[6rem_minmax(0,1fr)] items-center">
            <SectionTitle>1. Datum/Zeit</SectionTitle>
            <Label htmlFor={id('dateFrom')} required>
              Datum
            </Label>
            <span className="flex items-center gap-2">
              <TextInput id={id('dateFrom')} type="date" className="w-36" required disabled={saving} value={draft.dateFrom} onChange={(event) => set('dateFrom', event.target.value)} />
              <span className="text-sm text-ink-muted">–</span>
              <TextInput id={id('dateTo')} aria-label="Datum bis" type="date" className="w-36" disabled={saving} value={draft.dateTo} onChange={(event) => set('dateTo', event.target.value)} />
            </span>
            <Label htmlFor={id('depotFrom')}>Depot</Label>
            <span className="flex items-center gap-2">
              {timeInput('depotFrom', 'Depot von')}
              <span className="text-sm text-ink-muted">–</span>
              {timeInput('depotTo', 'Depot bis')}
            </span>
            <Label htmlFor={id('customerFrom')}>Kunde</Label>
            <span className="flex items-center gap-2">
              {timeInput('customerFrom', 'Kunde von')}
              <span className="text-sm text-ink-muted">–</span>
              {timeInput('customerTo', 'Kunde bis')}
            </span>

            <SectionTitle className="mt-2">2. Ressourcen Fähigkeiten</SectionTitle>
            <Label htmlFor={id('function')}>Fähigkeit</Label>
            <Select id={id('function')} disabled={saving} value={draft.functionId} onChange={(event) => set('functionId', event.target.value)}>
              <option value="">(alle)</option>
              {skillOptions(skills, null).map((option) => (
                <option key={option.value} value={option.value}>
                  {option.label}
                </option>
              ))}
            </Select>

            <SectionTitle className="mt-2">3. Ressource auswählen</SectionTitle>
            <Button size="sm" disabled={saving || !ready} title="Verfügbare Mitarbeiter neu laden" onClick={reloadEmployees}>
              Mitarbeiter
            </Button>
            <Field hint={ready && !employeesLoading ? `${availableEmployees.length} verfügbar` : undefined}>
              <Select
                id={id('employee')}
                aria-label="Mitarbeiter"
                disabled={saving || !ready}
                value={draft.employeeId}
                onChange={(event) => set('employeeId', event.target.value)}
              >
                <option value="">{employeesLoading ? 'Lädt …' : '(keiner)'}</option>
                {availableEmployees.map((entry) => (
                  <option key={entry.id} value={entry.id}>
                    {entry.displayName}
                  </option>
                ))}
              </Select>
            </Field>
            <Button size="sm" disabled={saving || !ready} title="Verfügbare Fahrzeuge neu laden" onClick={reloadVehicles}>
              Fahrzeug
            </Button>
            <Field hint={ready && !vehiclesLoading ? `${availableVehicles.length} verfügbar` : undefined}>
              <Select
                id={id('vehicle')}
                aria-label="Fahrzeug"
                disabled={saving || !ready}
                value={draft.vehicleId}
                onChange={(event) => set('vehicleId', event.target.value)}
              >
                <option value="">{vehiclesLoading ? 'Lädt …' : '(keines)'}</option>
                {availableVehicles.map((entry) => (
                  <option key={entry.id} value={entry.id}>
                    {entry.displayName}
                  </option>
                ))}
              </Select>
            </Field>
          </FormGrid>

          {departmentId === undefined && <p className="text-xs text-ink-subtle">Die Bestellung hat keinen Dispositionsbereich; die Listen zeigen die Ressourcen aller Bereiche.</p>}

          {(shownMessage ?? error ?? loadFailure) && (
            <Banner tone="error" role="alert" card>
              <p className="font-medium">{shownMessage ?? error?.message ?? (loadFailure as Error).message}</p>
              {error !== null && error.details.length > 1 && (
                <ul className="mt-1 list-disc pl-5">
                  {error.details.map((detail) => (
                    <li key={detail.message}>{detail.message}</li>
                  ))}
                </ul>
              )}
            </Banner>
          )}

          <DialogActions>
            <Button onClick={onClose} disabled={saving}>
              Abbrechen
            </Button>
            <Button type="submit" variant="primary" disabled={saving || !ready}>
              {saving ? 'Speichert …' : 'Ok'}
            </Button>
          </DialogActions>
        </form>
      )}
    </Dialog>
  )
}
