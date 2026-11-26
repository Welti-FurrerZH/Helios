import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Banner, BannerAction, Button, Field, FieldHint, Fieldset, Label, ListMessage, Select, Table, TableHead, Td, TextInput, Th, Tr } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { type TypeValueItem, typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import {
  type EmployeeLeave,
  employeeApi,
  employeeLeavesQueryKey,
  employeeLeavesQueryPrefix,
  employeeLimits,
  employeeTypeGroups,
} from './employeeApi'

// Registerkarte «Verfügbarkeit» der Maske «Mitarbeiter»: die Absenzen des Mitarbeiters in einem Jahr
// (Original: tblEmployeeLeaveDetail im Kalender «UtilisationViewer»). Jede Absenz wird sofort
// gespeichert; sie gehört nicht zu den Eingaben des Formulars.
//
// Der Grund der Absenz (Typ 1024: Ferien, Militär, Krankheit, Unfall usw.) ist eine heikle Angabe:
// Nur ein Administrator sieht und setzt ihn. Allen anderen liefert die API ihn nicht, und was sie
// senden, übernimmt sie nicht; die Spalte und das Feld erscheinen für sie gar nicht.

interface Props {
  employeeId: string
  /** Ohne Änderungsrecht nur lesen. */
  canEdit: boolean
  /** Der Benutzer trägt das Kennzeichen «Administrator»: Er sieht und setzt den Grund der Absenz. */
  isAdministrator: boolean
}

/** Eingaben für eine neue Absenz oder für die Zeile, die gerade geändert wird. */
interface LeaveDraft {
  dateFrom: string
  /** Nur beim Erfassen: letzter Tag des Zeitraums; leer für einen einzelnen Tag. */
  dateTo: string
  timeFrom: string
  timeTo: string
  /** Grund als Nummer des Typs 1024, leer ohne. Nur für Administratoren. */
  reason: string
}

const emptyDraft = (): LeaveDraft => ({ dateFrom: '', dateTo: '', timeFrom: '', timeTo: '', reason: '' })

const noLeaves: EmployeeLeave[] = []
const noReasons: TypeValueItem[] = []
const reasonLookup = { order: 'Number', includeDeleted: true } as const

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

/** Prüft vor dem Senden, was sich ohne die API entscheiden lässt. Liefert die Meldung oder `null`. */
function checkDraft(draft: LeaveDraft, isNew: boolean): string | null {
  const from = parseDay(draft.dateFrom)
  if (!from) {
    return 'Bitte den Tag der Absenz eingeben.'
  }
  if (isNew && draft.dateTo !== '') {
    const to = parseDay(draft.dateTo)
    if (!to || to < from) {
      return 'Das Ende des Zeitraums darf nicht vor dem Beginn liegen.'
    }
    const days = Math.round((to.getTime() - from.getTime()) / 86_400_000) + 1
    if (days > employeeLimits.leaveRangeMaxDays) {
      return `Eine Absenz kann in einem Zug für höchstens ${employeeLimits.leaveRangeMaxDays} Tage erfasst werden.`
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

export function EmployeeLeavesPanel({ employeeId, canEdit, isAdministrator }: Props) {
  const queryClient = useQueryClient()
  // Die Gründe (Typ 1024) braucht nur, wer sie sehen darf.
  const reasonQuery = useQuery({
    queryKey: typeLookupQueryKey(employeeTypeGroups.leaveReason, reasonLookup),
    queryFn: () => typesApi.lookup(employeeTypeGroups.leaveReason, reasonLookup),
    enabled: isAdministrator,
  })
  const reasons = reasonQuery.data ?? noReasons
  const reasonName = (number: number | null): string =>
    number === null ? '' : (reasons.find((entry) => entry.number === number)?.name ?? `Nr. ${number}`)
  /** Wählbare Gründe: die nicht gelöschten und zusätzlich der gerade gespeicherte. */
  const reasonOptions = (current: string) => {
    const options = reasons.filter((entry) => !entry.isDeleted).map((entry) => ({ value: String(entry.number), label: entry.name }))
    if (current !== '' && !options.some((option) => option.value === current)) {
      const known = reasons.find((entry) => String(entry.number) === current)
      options.push({ value: current, label: known ? `${known.name} (gelöscht)` : `Nr. ${current}` })
    }
    return options
  }
  const [year, setYear] = useState(() => new Date().getFullYear())
  const from = `${year}-01-01`
  const to = `${year}-12-31`
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: employeeLeavesQueryKey(employeeId, from, to),
    queryFn: () => employeeApi.leaves(employeeId, from, to),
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
    // Eine neue oder verschobene Absenz kann in einem anderen Jahr liegen: alle Listen sind veraltet.
    void queryClient.invalidateQueries({ queryKey: employeeLeavesQueryPrefix })
  }
  const failed = (failure: unknown) => {
    setMessage(null)
    setError(toApiError(failure))
  }

  const create = useMutation({
    mutationFn: (draft: LeaveDraft) =>
      employeeApi.createLeaves(employeeId, {
        dateFrom: draft.dateFrom,
        dateTo: draft.dateTo === '' ? null : draft.dateTo,
        timeFrom: apiTime(draft.timeFrom),
        timeTo: apiTime(draft.timeTo),
        // Den Grund sendet nur ein Administrator; von anderen übernähme die API ihn ohnehin nicht.
        ...(isAdministrator ? { leaveReason: draft.reason === '' ? null : Number(draft.reason) } : {}),
      }),
    onSuccess: () => {
      setNewDraft(emptyDraft())
      done()
    },
    onError: failed,
  })

  const update = useMutation({
    mutationFn: (job: { id: string; version: number; draft: LeaveDraft }) =>
      employeeApi.updateLeave(employeeId, job.id, job.version, {
        date: job.draft.dateFrom,
        timeFrom: apiTime(job.draft.timeFrom),
        timeTo: apiTime(job.draft.timeTo),
        // Ohne Angabe bleibt der Grund unverändert; 0 entfernt ihn.
        ...(isAdministrator ? { leaveReason: job.draft.reason === '' ? 0 : Number(job.draft.reason) } : {}),
      }),
    onSuccess: () => {
      setEditing(null)
      done()
    },
    onError: failed,
  })

  const remove = useMutation({
    mutationFn: (job: { id: string; version: number }) => employeeApi.removeLeave(employeeId, job.id, job.version),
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

  const onRemove = (leave: EmployeeLeave) => {
    if (window.confirm(`Soll die Absenz vom ${formatDay(leave.date)} gelöscht werden?`)) {
      remove.mutate({ id: leave.id, version: leave.version })
    }
  }

  const startEditing = (leave: EmployeeLeave) => {
    setMessage(null)
    setError(null)
    setEditing({
      id: leave.id,
      version: leave.version,
      draft: {
        dateFrom: leave.date,
        dateTo: '',
        timeFrom: shortTime(leave.timeFrom),
        timeTo: shortTime(leave.timeTo),
        reason: leave.leaveReason === null ? '' : String(leave.leaveReason),
      },
    })
  }

  /** Lädt den aktuellen Stand; eine Zeile in Bearbeitung wird dabei aufgegeben. */
  const reload = () => {
    setEditing(null)
    setError(null)
    setMessage(null)
    void refetch()
    if (isAdministrator) {
      void reasonQuery.refetch()
    }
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
          {leaves.length === 1 ? '1 Absenz' : `${leaves.length} Absenzen`} im Jahr {year}
        </span>
      </div>

      {(message ?? error ?? loadError) && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{message ?? (error ?? (loadError as Error)).message}</p>
          {message === null && error?.isConflict && <BannerAction onClick={reload}>Aktuellen Stand laden</BannerAction>}
        </Banner>
      )}

      {canEdit && (
        <Fieldset framed legend="Absenz erfassen" disabled={busy} className="flex flex-wrap items-end gap-2">
          <Field label="von" htmlFor="empleave-new-from" layout="stacked">
            <TextInput id="empleave-new-from" type="date" value={newDraft.dateFrom} onChange={(event) => setNew('dateFrom', event.target.value)} />
          </Field>
          <Field label="bis (leer: ein Tag)" htmlFor="empleave-new-to" layout="stacked">
            <TextInput id="empleave-new-to" type="date" value={newDraft.dateTo} onChange={(event) => setNew('dateTo', event.target.value)} />
          </Field>
          <Field label="Zeit von" htmlFor="empleave-new-time-from" layout="stacked">
            <TextInput
              id="empleave-new-time-from"
              type="time"
              step={900}
              value={newDraft.timeFrom}
              onChange={(event) => setNew('timeFrom', event.target.value)}
            />
          </Field>
          <Field label="Zeit bis" htmlFor="empleave-new-time-to" layout="stacked">
            <TextInput
              id="empleave-new-time-to"
              type="time"
              step={900}
              value={newDraft.timeTo}
              onChange={(event) => setNew('timeTo', event.target.value)}
            />
          </Field>
          {isAdministrator && (
            <Field label="Grund (nur Administratoren)" htmlFor="empleave-new-reason" layout="stacked">
              <Select id="empleave-new-reason" value={newDraft.reason} onChange={(event) => setNew('reason', event.target.value)}>
                <option value="">(kein Grund)</option>
                {reasonOptions(newDraft.reason).map((option) => (
                  <option key={option.value} value={option.value}>
                    {option.label}
                  </option>
                ))}
              </Select>
            </Field>
          )}
          <Button variant="primary" onClick={onCreate}>
            {create.isPending ? 'Speichert …' : 'Erfassen'}
          </Button>
          <FieldHint className="mt-0 w-full">Ohne Zeiten gilt die Absenz den ganzen Tag. Für einen Zeitraum entsteht je Tag eine Zeile.</FieldHint>
        </Fieldset>
      )}

      <Table dense className="max-w-3xl">
        <TableHead sticky={false}>
          <tr>
            <Th>Tag</Th>
            <Th className="w-28">von</Th>
            <Th className="w-28">bis</Th>
            {isAdministrator && <Th>Grund</Th>}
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
                {isAdministrator && (
                  <Td>
                    <Select aria-label="Grund" value={editing.draft.reason} onChange={(event) => setEdit('reason', event.target.value)}>
                      <option value="">(kein Grund)</option>
                      {reasonOptions(editing.draft.reason).map((option) => (
                        <option key={option.value} value={option.value}>
                          {option.label}
                        </option>
                      ))}
                    </Select>
                  </Td>
                )}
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
                <Td className="tabular-nums">{leave.timeFrom === null ? 'ganzer Tag' : shortTime(leave.timeFrom)}</Td>
                <Td className="tabular-nums">{shortTime(leave.timeTo)}</Td>
                {isAdministrator && <Td>{reasonName(leave.leaveReason)}</Td>}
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
      {!isLoading && !loadError && leaves.length === 0 && <ListMessage dense>Keine Absenz in diesem Jahr.</ListMessage>}
    </div>
  )
}
