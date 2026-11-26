import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Banner, BannerAction, Button, Field, FieldHint, Fieldset, Label, ListMessage, Select, Table, TableHead, Td, TextInput, Th, Tr } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import type { TypeValueItem } from '../../systemadmin/types/typesApi'
import { type VehicleLeave, vehicleApi, vehicleLeavesQueryKey, vehicleLeavesQueryPrefix, vehicleLimits } from './vehicleApi'

// Registerkarte «Verfügbarkeit» der Maske «Fahrzeug»: die Ausfälle des Fahrzeugs in einem Jahr
// (Original: tblVehicleLeaveDetail im Kalender «UtilisationViewer»). Jeder Ausfall wird sofort
// gespeichert; er gehört nicht zu den Eingaben des Formulars.

interface Props {
  vehicleId: string
  /** Ohne Änderungsrecht nur lesen. */
  canEdit: boolean
  /** Gründe eines Ausfalls aus der Typenverwaltung (Typ 1155), auch gelöschte zur Beschriftung. */
  leaveTypes: readonly TypeValueItem[]
}

/** Eingaben für einen neuen Ausfall oder für die Zeile, die gerade geändert wird. */
interface LeaveDraft {
  leaveType: string
  dateFrom: string
  /** Nur beim Erfassen: letzter Tag des Zeitraums; leer für einen einzelnen Tag. */
  dateTo: string
  timeFrom: string
  timeTo: string
}

const emptyDraft = (): LeaveDraft => ({ leaveType: '', dateFrom: '', dateTo: '', timeFrom: '', timeTo: '' })

const noLeaves: VehicleLeave[] = []

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const dayFormat = new Intl.DateTimeFormat('de-CH', { weekday: 'short', day: '2-digit', month: '2-digit', year: 'numeric' })

/** «JJJJ-MM-TT» als Datum des Kalenders, ohne Verschiebung durch die Zeitzone. */
function parseDay(value: string): Date | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value)
  if (!match) {
    return null
  }
  const date = new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3]))
  return date.getMonth() === Number(match[2]) - 1 ? date : null
}

function formatDay(value: string): string {
  const date = parseDay(value)
  return date ? dayFormat.format(date) : value
}

/** «HH:mm:ss» der API als «HH:mm». */
const shortTime = (value: string | null): string => (value === null ? '' : value.slice(0, 5))

/** «HH:mm» des Eingabefelds in der Form der API; leer heisst «keine Zeit». */
const apiTime = (value: string): string | null => (value === '' ? null : `${value.slice(0, 5)}:00`)

function typeLabel(values: readonly TypeValueItem[], number: number): string {
  if (number === 0) {
    return '(ohne Grund)'
  }
  return values.find((value) => value.number === number)?.name ?? `Nr. ${number}`
}

/** Prüft vor dem Senden, was sich ohne die API entscheiden lässt. Liefert die Meldung oder `null`. */
function checkDraft(draft: LeaveDraft, isNew: boolean): string | null {
  if (draft.leaveType === '') {
    return 'Bitte einen Grund wählen.'
  }
  const from = parseDay(draft.dateFrom)
  if (!from) {
    return 'Bitte den Tag des Ausfalls eingeben.'
  }
  if (isNew && draft.dateTo !== '') {
    const to = parseDay(draft.dateTo)
    if (!to || to < from) {
      return 'Das Ende des Zeitraums darf nicht vor dem Beginn liegen.'
    }
    const days = Math.round((to.getTime() - from.getTime()) / 86_400_000) + 1
    if (days > vehicleLimits.leaveRangeMaxDays) {
      return `Ein Ausfall kann in einem Zug für höchstens ${vehicleLimits.leaveRangeMaxDays} Tage erfasst werden.`
    }
  }
  if ((draft.timeFrom === '') !== (draft.timeTo === '')) {
    return 'Beginn und Ende gehören zusammen: beide angeben oder beide leer lassen (ganzer Tag).'
  }
  if (draft.timeFrom !== '' && draft.timeFrom >= draft.timeTo) {
    return 'Das Ende muss nach dem Beginn liegen.'
  }
  return null
}

export function VehicleLeavesPanel({ vehicleId, canEdit, leaveTypes }: Props) {
  const queryClient = useQueryClient()
  const [year, setYear] = useState(() => new Date().getFullYear())
  const from = `${year}-01-01`
  const to = `${year}-12-31`
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: vehicleLeavesQueryKey(vehicleId, from, to),
    queryFn: () => vehicleApi.leaves(vehicleId, from, to),
  })
  const leaves = data ?? noLeaves

  const [newDraft, setNewDraft] = useState<LeaveDraft>(emptyDraft)
  /** Die Zeile, die gerade geändert wird, mit der Versionsmarke, auf der die Eingaben beruhen. */
  const [editing, setEditing] = useState<{ id: string; version: number; draft: LeaveDraft } | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [error, setError] = useState<ApiError | null>(null)

  const done = () => {
    setError(null)
    setMessage(null)
    // Ein neuer oder verschobener Ausfall kann in einem anderen Jahr liegen: alle Listen sind veraltet.
    void queryClient.invalidateQueries({ queryKey: vehicleLeavesQueryPrefix })
  }
  const failed = (failure: unknown) => {
    setMessage(null)
    setError(toApiError(failure))
  }

  const create = useMutation({
    mutationFn: (draft: LeaveDraft) =>
      vehicleApi.createLeaves(vehicleId, {
        leaveType: Number(draft.leaveType),
        dateFrom: draft.dateFrom,
        dateTo: draft.dateTo === '' ? null : draft.dateTo,
        timeFrom: apiTime(draft.timeFrom),
        timeTo: apiTime(draft.timeTo),
      }),
    onSuccess: () => {
      setNewDraft(emptyDraft())
      done()
    },
    onError: failed,
  })

  const update = useMutation({
    mutationFn: (job: { id: string; version: number; draft: LeaveDraft }) =>
      vehicleApi.updateLeave(vehicleId, job.id, job.version, {
        leaveType: Number(job.draft.leaveType),
        date: job.draft.dateFrom,
        timeFrom: apiTime(job.draft.timeFrom),
        timeTo: apiTime(job.draft.timeTo),
      }),
    onSuccess: () => {
      setEditing(null)
      done()
    },
    onError: failed,
  })

  const remove = useMutation({
    mutationFn: (job: { id: string; version: number }) => vehicleApi.removeLeave(vehicleId, job.id, job.version),
    onSuccess: done,
    onError: failed,
  })

  const busy = create.isPending || update.isPending || remove.isPending

  const onCreate = () => {
    const problem = checkDraft(newDraft, true)
    setMessage(problem)
    if (problem === null) {
      setError(null)
      create.mutate(newDraft)
    }
  }

  const onUpdate = () => {
    if (editing === null) {
      return
    }
    const problem = checkDraft(editing.draft, false)
    setMessage(problem)
    if (problem === null) {
      setError(null)
      update.mutate(editing)
    }
  }

  const onRemove = (leave: VehicleLeave) => {
    if (window.confirm(`Soll der Ausfall vom ${formatDay(leave.date)} gelöscht werden?`)) {
      remove.mutate({ id: leave.id, version: leave.version })
    }
  }

  const startEditing = (leave: VehicleLeave) => {
    setMessage(null)
    setError(null)
    setEditing({
      id: leave.id,
      version: leave.version,
      draft: {
        leaveType: leave.leaveType > 0 ? String(leave.leaveType) : '',
        dateFrom: leave.date,
        dateTo: '',
        timeFrom: shortTime(leave.timeFrom),
        timeTo: shortTime(leave.timeTo),
      },
    })
  }

  /** Lädt den aktuellen Stand; eine Zeile in Bearbeitung wird dabei aufgegeben. */
  const reload = () => {
    setEditing(null)
    setError(null)
    setMessage(null)
    void refetch()
  }

  const typeOptions = (current: string) => {
    const options = leaveTypes.filter((value) => !value.isDeleted).map((value) => ({ value: String(value.number), label: value.name }))
    if (current !== '' && !options.some((option) => option.value === current)) {
      const known = leaveTypes.find((value) => String(value.number) === current)
      options.push({ value: current, label: known ? `${known.name} (gelöscht)` : `Nr. ${current}` })
    }
    return options
  }

  const setNew = <K extends keyof LeaveDraft>(key: K, value: LeaveDraft[K]) => setNewDraft((current) => ({ ...current, [key]: value }))
  const setEdit = <K extends keyof LeaveDraft>(key: K, value: LeaveDraft[K]) =>
    setEditing((current) => (current === null ? null : { ...current, draft: { ...current.draft, [key]: value } }))

  return (
    <div className="flex flex-col gap-3">
      <div className="flex items-center gap-2">
        <Label>Jahr</Label>
        <Button size="sm" icon="chevronLeft" onClick={() => setYear((current) => current - 1)} aria-label="Vorheriges Jahr" title="Vorheriges Jahr" />
        <span className="w-12 text-center text-sm font-semibold tabular-nums">{year}</span>
        <Button size="sm" icon="chevronRight" onClick={() => setYear((current) => current + 1)} aria-label="Nächstes Jahr" title="Nächstes Jahr" />
        <Button size="sm" onClick={reload} disabled={busy || isFetching}>
          {isFetching ? 'Lädt …' : 'Aktualisieren'}
        </Button>
        <span className="ml-2 text-xs text-ink-subtle">
          {leaves.length === 1 ? '1 Ausfall' : `${leaves.length} Ausfälle`} im Jahr {year}
        </span>
      </div>

      {(message ?? error ?? loadError) && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{message ?? (error ?? (loadError as Error)).message}</p>
          {message === null && error?.isConflict && <BannerAction onClick={reload}>Aktuellen Stand laden</BannerAction>}
        </Banner>
      )}

      {canEdit && (
        <Fieldset framed legend="Ausfall erfassen" disabled={busy} className="flex flex-wrap items-end gap-2">
          <Field label="Grund" htmlFor="vehleave-new-type" layout="stacked">
            <Select id="vehleave-new-type" value={newDraft.leaveType} onChange={(event) => setNew('leaveType', event.target.value)}>
              <option value="">(bitte wählen)</option>
              {typeOptions(newDraft.leaveType).map((option) => (
                <option key={option.value} value={option.value}>
                  {option.label}
                </option>
              ))}
            </Select>
          </Field>
          <Field label="von" htmlFor="vehleave-new-from" layout="stacked">
            <TextInput id="vehleave-new-from" type="date" value={newDraft.dateFrom} onChange={(event) => setNew('dateFrom', event.target.value)} />
          </Field>
          <Field label="bis (leer: ein Tag)" htmlFor="vehleave-new-to" layout="stacked">
            <TextInput id="vehleave-new-to" type="date" value={newDraft.dateTo} onChange={(event) => setNew('dateTo', event.target.value)} />
          </Field>
          <Field label="Zeit von" htmlFor="vehleave-new-time-from" layout="stacked">
            <TextInput
              id="vehleave-new-time-from"
              type="time"
              step={900}
              value={newDraft.timeFrom}
              onChange={(event) => setNew('timeFrom', event.target.value)}
            />
          </Field>
          <Field label="Zeit bis" htmlFor="vehleave-new-time-to" layout="stacked">
            <TextInput
              id="vehleave-new-time-to"
              type="time"
              step={900}
              value={newDraft.timeTo}
              onChange={(event) => setNew('timeTo', event.target.value)}
            />
          </Field>
          <Button variant="primary" onClick={onCreate}>
            {create.isPending ? 'Speichert …' : 'Erfassen'}
          </Button>
          <FieldHint className="mt-0 w-full">Ohne Zeiten gilt der Ausfall den ganzen Tag. Für einen Zeitraum entsteht je Tag eine Zeile.</FieldHint>
        </Fieldset>
      )}

      <Table dense>
        <TableHead sticky={false}>
          <tr>
            <Th>Tag</Th>
            <Th>Grund</Th>
            <Th className="w-28">von</Th>
            <Th className="w-28">bis</Th>
            {canEdit && <Th className="w-44" />}
          </tr>
        </TableHead>
        <tbody>
          {leaves.map((leave) =>
            editing !== null && editing.id === leave.id ? (
              <Tr key={leave.id} selected>
                <Td>
                  <TextInput type="date" aria-label="Tag" value={editing.draft.dateFrom} onChange={(event) => setEdit('dateFrom', event.target.value)} />
                </Td>
                <Td>
                  <Select aria-label="Grund" value={editing.draft.leaveType} onChange={(event) => setEdit('leaveType', event.target.value)}>
                    <option value="">(bitte wählen)</option>
                    {typeOptions(editing.draft.leaveType).map((option) => (
                      <option key={option.value} value={option.value}>
                        {option.label}
                      </option>
                    ))}
                  </Select>
                </Td>
                <Td>
                  <TextInput
                    type="time"
                    step={900}
                    aria-label="Zeit von"
                    value={editing.draft.timeFrom}
                    onChange={(event) => setEdit('timeFrom', event.target.value)}
                  />
                </Td>
                <Td>
                  <TextInput
                    type="time"
                    step={900}
                    aria-label="Zeit bis"
                    value={editing.draft.timeTo}
                    onChange={(event) => setEdit('timeTo', event.target.value)}
                  />
                </Td>
                <Td className="text-right">
                  <Button variant="primary" size="sm" onClick={onUpdate} disabled={busy}>
                    {update.isPending ? 'Speichert …' : 'Speichern'}
                  </Button>{' '}
                  <Button size="sm" onClick={() => setEditing(null)} disabled={busy}>
                    Abbrechen
                  </Button>
                </Td>
              </Tr>
            ) : (
              <Tr key={leave.id} plain>
                <Td className="tabular-nums">{formatDay(leave.date)}</Td>
                <Td>{typeLabel(leaveTypes, leave.leaveType)}</Td>
                <Td className="tabular-nums">{leave.timeFrom === null ? 'ganzer Tag' : shortTime(leave.timeFrom)}</Td>
                <Td className="tabular-nums">{shortTime(leave.timeTo)}</Td>
                {canEdit && (
                  <Td className="text-right">
                    <Button size="sm" onClick={() => startEditing(leave)} disabled={busy || editing !== null}>
                      Ändern
                    </Button>{' '}
                    <Button size="sm" onClick={() => onRemove(leave)} disabled={busy || editing !== null}>
                      Löschen
                    </Button>
                  </Td>
                )}
              </Tr>
            ),
          )}
        </tbody>
      </Table>
      {isLoading && (
        <ListMessage loading dense>
          Lädt …
        </ListMessage>
      )}
      {!isLoading && !loadError && leaves.length === 0 && <ListMessage dense>Kein Ausfall in diesem Jahr.</ListMessage>}
    </div>
  )
}
