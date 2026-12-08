import { useState, type FormEvent } from 'react'
import { Banner, Button, Dialog, DialogActions, Field, TextInput } from '../../../../components/ui'
import { todayIso } from '../../../../lib/format'
import { messageOf } from '../shared/storageFormat'

// Dialog «Datum (Valuta)» vor dem «Speichern» der Gütertabelle (Entwurf Kundenlager 5.4, R-KL-22): eine
// Valuta für alle Bewegungen dieser Speicherung, Vorgabe heute. «Abbrechen» speichert nicht (das Original
// speichert dann mit dem Tagesdatum).

interface Props {
  /** Anzahl neuer Güter (Einlagerung) und geänderter Zeilen (Umlagerung, Nettogewicht). */
  newCount: number
  changedCount: number
  /** Lagermiete-Zeile, auf die eingelagert wird. */
  lineCaption: string
  busy: boolean
  failure: unknown
  onCancel: () => void
  onConfirm: (valueDate: string) => void
}

export function StoreValueDateDialog({ newCount, changedCount, lineCaption, busy, failure, onCancel, onConfirm }: Props) {
  const [valueDate, setValueDate] = useState(todayIso())
  const [submitted, setSubmitted] = useState(false)
  const error = valueDate === '' ? 'Bitte ein Datum angeben.' : undefined

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setSubmitted(true)
    if (error === undefined) {
      onConfirm(valueDate)
    }
  }

  const parts = [newCount > 0 ? `${newCount} ${newCount === 1 ? 'neues Gut' : 'neue Güter'}` : '', changedCount > 0 ? `${changedCount} ${changedCount === 1 ? 'geänderte Zeile' : 'geänderte Zeilen'}` : ''].filter(
    (part) => part !== '',
  )

  return (
    <Dialog title="Güter speichern" size="sm" onClose={onCancel} dismissible={!busy}>
      <p>{`${parts.join(', ')}.`}</p>
      <p className="truncate text-ink-muted" title={lineCaption}>
        {`Lagermiete-Zeile: ${lineCaption}`}
      </p>
      {failure !== null && failure !== undefined && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{messageOf(failure)}</p>
        </Banner>
      )}
      <form onSubmit={submit} noValidate className="flex flex-col gap-4">
        <Field label="Datum (Valuta)" htmlFor="storage-store-date" layout="stacked" required error={submitted ? error : undefined}>
          <TextInput
            id="storage-store-date"
            type="date"
            className="w-40"
            value={valueDate}
            invalid={submitted && error !== undefined}
            disabled={busy}
            onChange={(event) => setValueDate(event.target.value)}
            autoFocus
          />
        </Field>
        <DialogActions>
          <Button onClick={onCancel} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" icon="save" disabled={busy}>
            {busy ? 'Speichert …' : 'Speichern'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
