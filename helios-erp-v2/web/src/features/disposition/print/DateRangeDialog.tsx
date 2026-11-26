import { useQuery } from '@tanstack/react-query'
import { type FormEvent, useId, useState } from 'react'
import { Button, Dialog, DialogActions, Field, FieldHint, Select, TextInput } from '../../../components/ui'
import { employeeApi, employeeOptionsQueryKey } from '../../employee/employees/employeeApi'
import { dispositionListMaxRangeDays, type DispositionListSort } from '../api/printApi'

// Zweiter Dialog der Listen mit Zeitraum (Original: «Datum wählen» der Lade- Abladeliste,
// «Mitarbeiter Einsatz» der Mitarbeitereinsatzliste, Dialog der Auftragsliste): «Datum von:» und
// «bis:», beide mit dem Tag der Tafel vorbelegt; für die Mitarbeitereinsatzliste die aktiven
// Mitarbeiter des Bereichs mit einem leeren ersten Eintrag (im Nachbau = alle Mitarbeiter; das
// Original druckt dann eine leere Liste); für die Auftragsliste die Sortierung.

export interface DateRangeValues {
  dateFrom: string
  dateTo: string
  /** Leer = alle Mitarbeiter. */
  staffMemberId: string
  sort: DispositionListSort
}

export interface DateRangeDialogProps {
  /** Titel wie im Original, z. B. «Datum wählen». */
  title: string
  /** Vorbelegung für «Datum von» und «bis» als «JJJJ-MM-TT». */
  date: string
  departmentId: string
  withStaffMember: boolean
  withSort: boolean
  onCancel: () => void
  /** Wird im Klick auf «OK» gerufen (der Aufrufer darf darin ein Fenster öffnen). */
  onConfirm: (values: DateRangeValues) => void
}

const dayMs = 86_400_000

function daysBetween(from: string, to: string): number {
  return Math.round((Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / dayMs)
}

/** Meldung zum Zeitraum; `undefined`, wenn er gültig ist (gleich wie der Server). */
export function dateRangeError(dateFrom: string, dateTo: string): string | undefined {
  if (dateFrom === '' || dateTo === '') {
    return 'Bitte «Datum von» und «bis» wählen.'
  }
  const days = daysBetween(dateFrom, dateTo)
  if (!Number.isFinite(days)) {
    return 'Bitte «Datum von» und «bis» wählen.'
  }
  if (days < 0) {
    return '«Datum bis» darf nicht vor «Datum von» liegen.'
  }
  return days > dispositionListMaxRangeDays ? `Der Zeitraum darf höchstens ${dispositionListMaxRangeDays} Tage umfassen.` : undefined
}

export function DateRangeDialog({ title, date, departmentId, withStaffMember, withSort, onCancel, onConfirm }: DateRangeDialogProps) {
  const fromId = useId()
  const toId = useId()
  const staffId = useId()
  const sortId = useId()
  const [dateFrom, setDateFrom] = useState(date)
  const [dateTo, setDateTo] = useState(date)
  const [staffMemberId, setStaffMemberId] = useState('')
  const [sort, setSort] = useState<DispositionListSort>(1)
  const [submitted, setSubmitted] = useState(false)

  const staffFilter = { departmentId }
  const staffQuery = useQuery({
    queryKey: employeeOptionsQueryKey(staffFilter),
    queryFn: () => employeeApi.options(staffFilter),
    enabled: withStaffMember,
  })

  const error = dateRangeError(dateFrom, dateTo)

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setSubmitted(true)
    if (error === undefined) {
      onConfirm({ dateFrom, dateTo, staffMemberId, sort })
    }
  }

  return (
    <Dialog title={title} size="sm" onClose={onCancel}>
      <form onSubmit={submit} noValidate className="flex flex-col gap-3.5">
        <FieldHint className="mt-0">Wählen Sie den Zeitraum für die Liste.</FieldHint>
        <div className="flex flex-wrap items-start gap-3">
          <Field label="Datum von:" htmlFor={fromId} layout="stacked">
            <TextInput id={fromId} type="date" className="w-40" autoFocus required value={dateFrom} onChange={(event) => setDateFrom(event.target.value)} />
          </Field>
          <Field label="bis:" htmlFor={toId} layout="stacked">
            <TextInput id={toId} type="date" className="w-40" required min={dateFrom || undefined} value={dateTo} onChange={(event) => setDateTo(event.target.value)} />
          </Field>
        </div>
        {submitted && error !== undefined && (
          <FieldHint tone="error" role="alert" className="mt-0">
            {error}
          </FieldHint>
        )}

        {withStaffMember && (
          <Field
            label="Mitarbeiter"
            htmlFor={staffId}
            layout="stacked"
            hint={staffQuery.error ? undefined : 'Ohne Auswahl werden alle Mitarbeiter mit Einsätzen gedruckt.'}
            error={staffQuery.error ? 'Die Mitarbeiter konnten nicht geladen werden.' : undefined}
          >
            <Select id={staffId} value={staffMemberId} disabled={staffQuery.isPending} onChange={(event) => setStaffMemberId(event.target.value)}>
              <option value="">(alle Mitarbeiter)</option>
              {(staffQuery.data ?? []).map((member) => (
                <option key={member.id} value={member.id}>
                  {member.displayName}
                </option>
              ))}
            </Select>
          </Field>
        )}

        {withSort && (
          <Field label="Sortierung" htmlFor={sortId} layout="stacked">
            <Select id={sortId} value={sort} onChange={(event) => setSort(event.target.value === '2' ? 2 : 1)}>
              <option value={1}>nach Datum, Auftrags-Nr.</option>
              <option value={2}>nach Auftrags-Nr., Datum</option>
            </Select>
          </Field>
        )}

        <DialogActions>
          <Button onClick={onCancel}>Abbrechen</Button>
          <Button type="submit" variant="primary">
            OK
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
