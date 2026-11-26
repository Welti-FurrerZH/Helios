import { type FormEvent, useId, useState } from 'react'
import { Banner, Button, Dialog, DialogActions, Field, TextInput } from '../../../../components/ui'
import { inputToApiTime, parseTime, shortTime } from '../../timeline'
import type { TaskTimes } from '../boardModel'

// Dialog «Ausführungszeit» (Scheduling.resolved.xml:295-328): Depot Zeit (Start/Ende) und Kunde Zeit
// (Start/Ende) der gewählten Etappe. Derselbe Aufbau dient dem Dialog «Zeit festlegen und disponieren»
// (`SetTimeDialog`), der zusätzlich mindestens eine Zeit ungleich 00:00 verlangt.

export interface TaskTimeDialogProps {
  /** Titel des Dialogs. */
  title?: string
  /** Bezeichnung der Etappe («300-00012-1, Kunde, Ort»). */
  taskLabel: string
  initial: TaskTimes
  /** OK nur mit mindestens einer Zeit ungleich 00:00 (Scheduling.resolved.xml:168-171). */
  requireTime?: boolean
  /** Beschriftung der Hauptaktion. */
  confirmLabel?: string
  /** Hinweis unter den Feldern. */
  hint?: string
  onCancel: () => void
  onConfirm: (times: TaskTimes) => void
}

type FieldKey = keyof TaskTimes

const fields: { key: FieldKey; label: string }[] = [
  { key: 'depotTimeFrom', label: 'Depot Zeit (Start)' },
  { key: 'depotTimeTo', label: 'Depot Zeit (Ende)' },
  { key: 'customerTimeFrom', label: 'Kunde Zeit (Start)' },
  { key: 'customerTimeTo', label: 'Kunde Zeit (Ende)' },
]

const isSet = (value: string): boolean => {
  const minutes = parseTime(value)
  return minutes !== null && minutes > 0
}

export function TaskTimeDialog({ title = 'Ausführungszeit', taskLabel, initial, requireTime = false, confirmLabel = 'OK', hint, onCancel, onConfirm }: TaskTimeDialogProps) {
  const baseId = useId()
  const [draft, setDraft] = useState<Record<FieldKey, string>>(() => ({
    depotTimeFrom: shortTime(initial.depotTimeFrom),
    depotTimeTo: shortTime(initial.depotTimeTo),
    customerTimeFrom: shortTime(initial.customerTimeFrom),
    customerTimeTo: shortTime(initial.customerTimeTo),
  }))
  const [message, setMessage] = useState<string | null>(null)

  const outOfOrder = (from: string, to: string): boolean => from !== '' && to !== '' && (parseTime(from) ?? 0) >= (parseTime(to) ?? 0)
  const errors: Partial<Record<FieldKey, string>> = {}
  if (outOfOrder(draft.depotTimeFrom, draft.depotTimeTo)) {
    errors.depotTimeTo = '«Ende» muss nach «Start» liegen.'
  }
  if (outOfOrder(draft.customerTimeFrom, draft.customerTimeTo)) {
    errors.customerTimeTo = '«Ende» muss nach «Start» liegen.'
  }

  const onSubmit = (event: FormEvent) => {
    event.preventDefault()
    if (Object.keys(errors).length > 0) {
      setMessage('Die Zeiten sind nicht in der richtigen Reihenfolge.')
      return
    }
    if (requireTime && !fields.some((field) => isSet(draft[field.key]))) {
      setMessage('Bitte mindestens eine Zeit ungleich 00:00 angeben.')
      return
    }
    onConfirm({
      depotTimeFrom: inputToApiTime(draft.depotTimeFrom),
      depotTimeTo: inputToApiTime(draft.depotTimeTo),
      customerTimeFrom: inputToApiTime(draft.customerTimeFrom),
      customerTimeTo: inputToApiTime(draft.customerTimeTo),
    })
  }

  return (
    <Dialog title={title} size="md" onClose={onCancel}>
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-3.5">
        <p className="truncate text-sm text-ink-muted">{taskLabel}</p>
        {message !== null && (
          <Banner tone="error" card>
            <p>{message}</p>
          </Banner>
        )}
        <div className="grid grid-cols-2 gap-x-4 gap-y-3">
          {fields.map((field, index) => (
            <Field key={field.key} label={field.label} htmlFor={`${baseId}-${field.key}`} layout="stacked" error={errors[field.key]}>
              <TextInput
                id={`${baseId}-${field.key}`}
                type="time"
                step={900}
                autoFocus={index === 0}
                className="tabular-nums"
                invalid={errors[field.key] !== undefined}
                value={draft[field.key]}
                onChange={(event) => {
                  setMessage(null)
                  setDraft((current) => ({ ...current, [field.key]: event.target.value }))
                }}
              />
            </Field>
          ))}
        </div>
        {hint !== undefined && <p className="text-xs text-ink-subtle">{hint}</p>}
        <DialogActions>
          <Button onClick={onCancel}>Abbrechen</Button>
          <Button type="submit" variant="primary">
            {confirmLabel}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
