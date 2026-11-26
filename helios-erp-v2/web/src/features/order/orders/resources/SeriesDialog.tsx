import { useMutation, useQuery } from '@tanstack/react-query'
import { useId, useState } from 'react'
import { Banner, Button, Checkbox, Dialog, DialogActions, FormGrid, Label, ListMessage, NumberInput, SectionTitle, TextInput } from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import { formatDate } from '../../../../lib/format'
import { toApiError } from '../../../quotation/offers/offerDrafts'
import { type OrderTask, orderTaskApi, orderTaskQueryKey } from '../tasks/orderTaskApi'
import { addDays, assignmentApi, daysBetween, type SeriesCreated, seriesLimits, weekdayOf } from './assignmentApi'

// Dialog «Bestellung kopieren» der Schaltfläche «Serie» (Order.resolved.xml:1474-1538; Entwurf 5.7):
// Seriendauer, «Wöchentlich / Monatlich» (angehakt = wöchentlich, wie im Original vorbelegt), «Alle n
// Wochen» bzw. «Jeden n. im Monat», die Wochentage und «sofort disponieren». Je Termin legt der Server
// eine Abschrift der Bestellung mit allen Untereinträgen an (R-43 bis R-47); er begrenzt die Serie auf
// zwei Jahre und 366 Bestellungen.

interface Props {
  orderId: string
  taskId: string
  onClose: () => void
  /** Die Serie ist angelegt: Etappen neu lesen. */
  onCreated: (result: SeriesCreated) => void
}

/** Wochentage in der Anordnung des Originals; Nummern wie in .NET (0 Sonntag). */
const weekdays = [
  { day: 1, label: 'Montag' },
  { day: 2, label: 'Dienstag' },
  { day: 3, label: 'Mittwoch' },
  { day: 4, label: 'Donnerstag' },
  { day: 5, label: 'Freitag' },
  { day: 6, label: 'Samstag' },
  { day: 0, label: 'Sonntag' },
] as const

interface Draft {
  from: string
  to: string
  weekly: boolean
  interval: string
  days: number[]
  scheduleImmediately: boolean
}

const draftOf = (task: OrderTask): Draft => {
  const from = task.data.dateFrom
  return { from, to: from === '' ? '' : addDays(from, 28), weekly: true, interval: '1', days: from === '' ? [] : [weekdayOf(from)], scheduleImmediately: false }
}

function problemOf(draft: Draft): string | null {
  if (draft.from === '' || draft.to === '') {
    return 'Bitte Beginn und Ende der Serie eingeben.'
  }
  if (draft.to <= draft.from) {
    return 'Das Ende der Serie muss nach ihrem Beginn liegen.'
  }
  if (daysBetween(draft.from, draft.to) > seriesLimits.maxDays) {
    return 'Eine Serie dauert höchstens zwei Jahre.'
  }
  const interval = Number(draft.interval)
  const max = draft.weekly ? seriesLimits.maxWeeklyInterval : seriesLimits.maxMonthlyInterval
  if (!Number.isInteger(interval) || interval < 1 || interval > max) {
    return draft.weekly ? 'Wöchentlich: alle 1 bis 52 Wochen.' : 'Monatlich: der 1. bis 5. Wochentag im Monat (5 = der letzte).'
  }
  if (draft.days.length === 0) {
    return 'Bitte mindestens einen Wochentag wählen.'
  }
  return null
}

export function SeriesDialog({ orderId, taskId, onClose, onCreated }: Props) {
  const baseId = useId()
  const taskQuery = useQuery({ queryKey: orderTaskQueryKey(orderId, taskId), queryFn: () => orderTaskApi.get(orderId, taskId) })
  const task = taskQuery.data
  const [edited, setEdited] = useState<Draft | null>(null)
  const draft = edited ?? (task === undefined ? null : draftOf(task))
  const [message, setMessage] = useState<string | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const [created, setCreated] = useState<SeriesCreated | null>(null)

  const update = (change: Partial<Draft>) => {
    if (draft !== null) {
      setEdited({ ...draft, ...change })
      setMessage(null)
    }
  }

  const series = useMutation({
    mutationFn: (input: Draft) =>
      assignmentApi.series(orderId, taskId, {
        from: input.from,
        to: input.to,
        weekdays: input.days,
        interval: Number(input.interval),
        mode: input.weekly ? 0 : 1,
        scheduleImmediately: input.scheduleImmediately,
      }),
    onSuccess: (result) => {
      setError(null)
      setCreated(result)
      onCreated(result)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const submit = () => {
    if (draft === null) {
      return
    }
    const problem = problemOf(draft)
    if (problem !== null) {
      setMessage(problem)
      return
    }
    if (draft.scheduleImmediately && !window.confirm('Alle Bestellungen der Serie werden sofort disponiert. Das lässt sich nur über die Disposition rückgängig machen. Weiter?')) {
      return
    }
    series.mutate(draft)
  }

  const id = (key: string) => `${baseId}-${key}`
  const busy = series.isPending

  if (created !== null) {
    const first = created.dates[0]
    const last = created.dates[created.dates.length - 1]
    return (
      <Dialog title="Bestellung kopieren" size="md" onClose={onClose}>
        <Banner tone="success" role="status" card>
          <p className="font-medium">
            {created.taskIds.length === 1 ? 'Es wurde 1 Bestellung angelegt' : `Es wurden ${created.taskIds.length} Bestellungen angelegt`}
            {first !== undefined && last !== undefined ? ` (${formatDate(first)} bis ${formatDate(last)})` : ''}
            {created.scheduled ? ' und disponiert.' : '.'}
          </p>
        </Banner>
        <DialogActions>
          <Button variant="primary" onClick={onClose}>
            Schliessen
          </Button>
        </DialogActions>
      </Dialog>
    )
  }

  return (
    <Dialog title="Bestellung kopieren" size="md" dismissible={!busy} onClose={onClose}>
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
            submit()
          }}
        >
          <FormGrid className="grid-cols-[6rem_minmax(0,1fr)] items-center">
            <SectionTitle>Seriendauer</SectionTitle>
            <Label htmlFor={id('from')} required>
              Datum
            </Label>
            <span className="flex items-center gap-2">
              <TextInput id={id('from')} type="date" className="w-36" required disabled={busy} value={draft.from} onChange={(event) => update({ from: event.target.value })} />
              <span className="text-sm text-ink-muted">–</span>
              <TextInput id={id('to')} aria-label="Ende der Serie" type="date" className="w-36" required disabled={busy} value={draft.to} onChange={(event) => update({ to: event.target.value })} />
            </span>
          </FormGrid>

          <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
            <Checkbox fieldHeight disabled={busy} checked={draft.weekly} onChange={(checked) => update({ weekly: checked, interval: checked ? draft.interval : String(Math.min(Number(draft.interval) || 1, seriesLimits.maxMonthlyInterval)) })}>
              Wöchentlich / Monatlich
            </Checkbox>
            <span className="text-sm font-semibold">{draft.weekly ? 'Wöchentlich' : 'Monatlich'}</span>
          </div>

          <div className="flex items-center gap-2">
            <Label htmlFor={id('interval')}>{draft.weekly ? 'Alle' : 'Jeden'}</Label>
            <NumberInput id={id('interval')} className="w-16" disabled={busy} value={draft.interval} onChange={(event) => update({ interval: event.target.value })} />
            <span className="text-sm">{draft.weekly ? 'Wochen' : 'im Monat'}</span>
          </div>

          <fieldset className="m-0 grid grid-cols-4 gap-x-3 gap-y-1 border-0 p-0" aria-label="Wochentage">
            {weekdays.map((entry) => (
              <Checkbox
                key={entry.day}
                disabled={busy}
                checked={draft.days.includes(entry.day)}
                onChange={(checked) => update({ days: checked ? [...draft.days, entry.day] : draft.days.filter((day) => day !== entry.day) })}
              >
                {entry.label}
              </Checkbox>
            ))}
          </fieldset>

          <Checkbox disabled={busy} checked={draft.scheduleImmediately} onChange={(checked) => update({ scheduleImmediately: checked })}>
            <span className="font-semibold">sofort disponieren (kann nicht rückgängig gemacht werden)</span>
          </Checkbox>

          {(message ?? error) && (
            <Banner tone="error" role="alert" card>
              {message === null && error !== null && error.details.length > 1 ? (
                <ul className="list-disc pl-5 font-medium">
                  {error.details.map((detail) => (
                    <li key={detail.message}>{detail.message}</li>
                  ))}
                </ul>
              ) : (
                <p className="font-medium">{message ?? error?.message}</p>
              )}
            </Banner>
          )}

          <DialogActions>
            <Button onClick={onClose} disabled={busy}>
              Abbrechen
            </Button>
            <Button type="submit" variant="primary" disabled={busy}>
              {busy ? 'Legt an …' : 'Ok'}
            </Button>
          </DialogActions>
        </form>
      )}
    </Dialog>
  )
}
