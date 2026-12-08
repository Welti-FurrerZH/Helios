import { useState, type FormEvent } from 'react'
import { Banner, Button, Checkbox, Dialog, DialogActions, Field, Fieldset, FormGrid, NumberInput } from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { messageOf, parsePositiveInteger, storageLimits } from '../shared/storageFormat'

// Dialog «Kunden-Güter» der Schaltfläche «Neu» (Original `dlgNew`, Gruppe «Neue Datensätze»; Entwurf
// Kundenlager 5.8, R-KL-30): Anzahl 1 bis 1000 (Vorgabe 1) und «Ist Kiste». Der Server legt die Güter sofort
// an – mit neuer Nr. und der nächsten Etiketten-Nr. aus dem Bereich der Objekte bzw. der Kisten.

interface Props {
  customerName: string
  busy: boolean
  failure: unknown
  onCancel: () => void
  onConfirm: (count: number, isCrate: boolean) => void
}

export function NewGoodsDialog({ customerName, busy, failure, onCancel, onConfirm }: Props) {
  const [count, setCount] = useState('1')
  const [isCrate, setIsCrate] = useState(false)
  const [submitted, setSubmitted] = useState(false)

  const parsed = parsePositiveInteger(count)
  const countError = typeof parsed !== 'number' || parsed > storageLimits.maxNewGoods ? `Die Anzahl ist eine ganze Zahl von 1 bis ${storageLimits.maxNewGoods}.` : undefined
  const serverMessage = failure instanceof ApiError ? failure.messageFor('Count') : undefined

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setSubmitted(true)
    if (countError !== undefined || typeof parsed !== 'number') {
      return
    }
    onConfirm(parsed, isCrate)
  }

  return (
    <Dialog title="Kunden-Güter" size="sm" onClose={onCancel} dismissible={!busy}>
      <p className="truncate text-ink-muted" title={customerName}>
        {customerName}
      </p>
      {failure !== null && failure !== undefined && serverMessage === undefined && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{messageOf(failure)}</p>
        </Banner>
      )}
      <form onSubmit={submit} noValidate className="flex flex-col gap-4">
        <Fieldset legend="Neue Datensätze" framed disabled={busy}>
          <FormGrid className="grid-cols-[6rem_minmax(0,1fr)] items-center gap-x-3 gap-y-1.5">
            <Field label="Anzahl" htmlFor="goods-new-count" required error={submitted ? (countError ?? serverMessage) : serverMessage}>
              <NumberInput
                id="goods-new-count"
                inputMode="numeric"
                className="w-28"
                maxLength={4}
                value={count}
                invalid={submitted && countError !== undefined}
                onChange={(event) => setCount(event.target.value)}
                autoFocus
              />
            </Field>
            <span aria-hidden="true" />
            <Checkbox fieldHeight checked={isCrate} onChange={setIsCrate} label="Ist Kiste" title="Kisten erhalten ihre Etiketten-Nr. aus dem Bereich der Kisten." />
          </FormGrid>
        </Fieldset>
        <DialogActions>
          <Button onClick={onCancel} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={busy}>
            {busy ? 'Legt an …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
