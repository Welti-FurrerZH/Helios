import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Banner, BannerAction, Button, Card, Field, FieldError, LinkButton, ListMessage, PaneTitle, Table, TableHead, Td, TextInput, Th, Tr } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import {
  type AgencyEmployeePeriod,
  agencyEmployeeApi,
  agencyEmployeeOptionsQueryPrefix,
  agencyEmployeePeriodsQueryKey,
  agencyEmployeePeriodsQueryPrefix,
} from './agencyEmployeeApi'

// Liste «Detail» der Maske «Agenturmitarbeiter» (Original: tblTempResourceDetail): die Zeiträume,
// in denen der Mitarbeiter zur Verfügung steht. Die Einsatzplanung bietet ihn nur an Tagen an,
// die in einem Zeitraum liegen.
//
// Bedient wird die Liste wie in der Maske «Agenturfahrzeug» (AgencyVehiclePeriodsPanel): Jeder
// Zeitraum wird sofort gespeichert (Hinzufügen, Ändern, Löschen), nicht erst mit «Speichern» der
// Maske, und trägt eine eigene Versionsmarke. Ein neuer Zeitraum ist wie im Original auf heute
// voreingestellt. Überschneidungen mit einem anderen Zeitraum desselben Mitarbeiters lehnt die
// API ab; übernommene Überschneidungen bleiben bestehen und lassen sich ändern und löschen.

interface Props {
  /** Der gespeicherte Agenturmitarbeiter, dessen Zeiträume gezeigt werden. */
  employeeId: string
  /** Der Benutzer darf den Agenturmitarbeiter ändern. */
  canEdit: boolean
}

/** Zeitraum, der gerade in der Zeile geändert wird. */
interface RowEdit {
  id: string
  /** Versionsmarke, auf der die Eingabe beruht. */
  version: number
  dateFrom: string
  dateTo: string
}

const noPeriods: AgencyEmployeePeriod[] = []

const pad = (value: number): string => String(value).padStart(2, '0')

/** Heute nach der Uhr des Benutzers als «JJJJ-MM-TT». */
function todayIso(): string {
  const now = new Date()
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`
}

/** «JJJJ-MM-TT» als «TT.MM.JJJJ». */
function formatDate(iso: string): string {
  const [year, month, day] = iso.split('-')
  return year !== undefined && month !== undefined && day !== undefined ? `${day}.${month}.${year}` : iso
}

/** Prüft vor dem Senden, was sich ohne die API entscheiden lässt. Überschneidungen prüft die API. */
function checkRange(dateFrom: string, dateTo: string): string | null {
  if (dateFrom === '' || dateTo === '') {
    return 'Bitte Beginn und Ende des Zeitraums eingeben.'
  }
  // Beide Werte haben die Form «JJJJ-MM-TT» und lassen sich als Text vergleichen.
  if (dateTo < dateFrom) {
    return 'Das Ende des Zeitraums darf nicht vor dem Beginn liegen.'
  }
  return null
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

export function AgencyEmployeePeriodsPanel({ employeeId, canEdit }: Props) {
  const queryClient = useQueryClient()
  const queryKey = agencyEmployeePeriodsQueryKey(employeeId)
  const { data, isLoading, error: loadError, refetch } = useQuery({
    queryKey,
    queryFn: () => agencyEmployeeApi.periods(employeeId),
  })
  const periods = data ?? noPeriods

  const [newFrom, setNewFrom] = useState<string>(todayIso)
  const [newTo, setNewTo] = useState<string>(todayIso)
  const [rowEdit, setRowEdit] = useState<RowEdit | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const [hint, setHint] = useState<string | null>(null)

  /** Die Zeiträume stehen fest; Auswahllisten nach Tag und Übersichten anderer Masken gelten als veraltet. */
  const applied = (list: AgencyEmployeePeriod[] | null) => {
    if (list !== null) {
      queryClient.setQueryData<AgencyEmployeePeriod[]>(queryKey, list)
    }
    void queryClient.invalidateQueries({ queryKey: agencyEmployeeOptionsQueryPrefix })
    void queryClient.invalidateQueries({ queryKey: [...agencyEmployeePeriodsQueryPrefix, 'range'] })
    setError(null)
    setHint(null)
  }

  const add = useMutation({
    mutationFn: (range: { dateFrom: string; dateTo: string }) => agencyEmployeeApi.createPeriod(employeeId, range.dateFrom, range.dateTo),
    onSuccess: (list) => applied(list),
    onError: (failure) => setError(toApiError(failure)),
  })

  const change = useMutation({
    mutationFn: (edit: RowEdit) => agencyEmployeeApi.updatePeriod(employeeId, edit.id, edit.version, edit.dateFrom, edit.dateTo),
    onSuccess: (list) => {
      applied(list)
      setRowEdit(null)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async (period: AgencyEmployeePeriod): Promise<string> => {
      await agencyEmployeeApi.removePeriod(employeeId, period.id, period.version)
      return period.id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<AgencyEmployeePeriod[]>(queryKey, (list = []) => list.filter((entry) => entry.id !== id))
      applied(null)
      setRowEdit((current) => (current?.id === id ? null : current))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = add.isPending || change.isPending || remove.isPending
  const disabled = busy || !canEdit

  const onAdd = () => {
    const problem = checkRange(newFrom, newTo)
    setHint(problem)
    if (problem !== null) {
      setError(null)
      return
    }
    add.mutate({ dateFrom: newFrom, dateTo: newTo })
  }

  const onChange = () => {
    if (rowEdit === null) {
      return
    }
    const problem = checkRange(rowEdit.dateFrom, rowEdit.dateTo)
    setHint(problem)
    if (problem !== null) {
      setError(null)
      return
    }
    change.mutate(rowEdit)
  }

  const onRemove = (period: AgencyEmployeePeriod) => {
    if (window.confirm(`Soll der Zeitraum ${formatDate(period.dateFrom)} – ${formatDate(period.dateTo)} gelöscht werden?`)) {
      remove.mutate(period)
    }
  }

  /** Lädt die Zeiträume neu und verwirft eine begonnene Änderung. */
  const reload = () => {
    setError(null)
    setHint(null)
    setRowEdit(null)
    void refetch()
  }

  return (
    <section className="flex min-h-48 flex-col" aria-label="Zeiträume">
      <PaneTitle level={3} className="mb-1">
        Detail: verfügbar von – bis
      </PaneTitle>

      {(error ?? loadError) && (
        <Banner tone="error" role="alert" card className="mb-2">
          <p className="font-medium">{(error ?? (loadError as Error)).message}</p>
          {(error?.isConflict || loadError) && (
            <BannerAction onClick={reload}>
              Zeiträume neu laden
            </BannerAction>
          )}
        </Banner>
      )}
      {hint !== null && (
        <FieldError role="alert" className="mb-2">
          {hint}
        </FieldError>
      )}

      {canEdit && (
        <div className="mb-2 flex flex-wrap items-end gap-2">
          <Field label="Datum (Von)" htmlFor="agency-employee-period-from" layout="stacked">
            <TextInput
              id="agency-employee-period-from"
              type="date"
              className="block w-40"
              value={newFrom}
              disabled={disabled}
              onChange={(event) => {
                const value = event.target.value
                setNewFrom(value)
                // Ein Ende vor dem neuen Beginn folgt dem Beginn, wie bei einem Tag zu erwarten.
                if (value !== '' && (newTo === '' || newTo < value)) {
                  setNewTo(value)
                }
              }}
            />
          </Field>
          <Field label="Datum (Bis)" htmlFor="agency-employee-period-to" layout="stacked">
            <TextInput
              id="agency-employee-period-to"
              type="date"
              className="block w-40"
              value={newTo}
              min={newFrom === '' ? undefined : newFrom}
              disabled={disabled}
              onChange={(event) => setNewTo(event.target.value)}
            />
          </Field>
          <Button icon="plus" disabled={disabled} onClick={onAdd}>
            {add.isPending ? 'Speichert …' : 'Hinzufügen'}
          </Button>
        </div>
      )}

      <Card className="max-h-64 min-h-0 flex-1 overflow-auto">
        <Table dense>
          <TableHead>
            <tr>
              <Th>Datum (Von)</Th>
              <Th>Datum (Bis)</Th>
              {canEdit && <Th className="w-44" />}
            </tr>
          </TableHead>
          <tbody>
            {periods.map((period) => {
              const edit = rowEdit?.id === period.id ? rowEdit : null
              return (
                <Tr key={period.id} plain>
                  {edit === null ? (
                    <>
                      <Td>{formatDate(period.dateFrom)}</Td>
                      <Td>{formatDate(period.dateTo)}</Td>
                    </>
                  ) : (
                    <>
                      <Td>
                        <TextInput
                          type="date"
                          aria-label="Datum (Von)"
                          className="w-40"
                          value={edit.dateFrom}
                          disabled={disabled}
                          onChange={(event) => setRowEdit({ ...edit, dateFrom: event.target.value })}
                        />
                      </Td>
                      <Td>
                        <TextInput
                          type="date"
                          aria-label="Datum (Bis)"
                          className="w-40"
                          value={edit.dateTo}
                          disabled={disabled}
                          onChange={(event) => setRowEdit({ ...edit, dateTo: event.target.value })}
                        />
                      </Td>
                    </>
                  )}
                  {canEdit && (
                    <Td className="whitespace-nowrap text-right">
                      {edit === null ? (
                        <>
                          <LinkButton
                            disabled={disabled}
                            onClick={() => {
                              setHint(null)
                              setError(null)
                              setRowEdit({ id: period.id, version: period.version, dateFrom: period.dateFrom, dateTo: period.dateTo })
                            }}
                          >
                            Ändern
                          </LinkButton>
                          <LinkButton tone="danger" className="ml-3" disabled={disabled} onClick={() => onRemove(period)}>
                            Löschen
                          </LinkButton>
                        </>
                      ) : (
                        <>
                          <LinkButton disabled={disabled} onClick={onChange}>
                            {change.isPending ? 'Speichert …' : 'Übernehmen'}
                          </LinkButton>
                          <LinkButton
                            className="ml-3"
                            disabled={busy}
                            onClick={() => {
                              setHint(null)
                              setRowEdit(null)
                            }}
                          >
                            Abbrechen
                          </LinkButton>
                        </>
                      )}
                    </Td>
                  )}
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {isLoading && (
          <ListMessage loading dense>
            Lädt …
          </ListMessage>
        )}
        {!isLoading && !loadError && periods.length === 0 && (
          <ListMessage dense>
            Noch kein Zeitraum erfasst. Ohne Zeitraum bietet die Einsatzplanung den Mitarbeiter an keinem Tag an.
          </ListMessage>
        )}
      </Card>
    </section>
  )
}
