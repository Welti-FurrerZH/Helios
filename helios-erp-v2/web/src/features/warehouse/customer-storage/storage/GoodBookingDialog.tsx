import { useState, type FormEvent } from 'react'
import { Banner, Button, Dialog, DialogActions, Field, Fieldset, FormGrid, NumberInput, Select, TextInput } from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { todayIso } from '../../../../lib/format'
import { formatQuantity, goodCaption, messageOf, parsePositiveInteger, storageLimits } from '../shared/storageFormat'
import { goodBookingKinds, type GoodBookingInput, type GoodBookingKind } from './customerStorageApi'
import type { GoodRow } from './StoredGoodsTab'

// Dialog «Buchung» des Reiters «Güter» (Original `dlgGoods`, `validator="type:int"`; Entwurf Kundenlager
// 5.5, R-KL-27, R-KL-28): Menge als ganze Zahl (Vorgabe 1), Datum (Valuta, Vorgabe heute), Typ (Einlagerung
// oder Auslagerung, Pflicht), Buchungstext. Nur für Güter an Lager; eine Auslagerung über den Saldo lehnt
// der Server ab (A-KL-22), die Maske meldet sie schon vorher.

interface Props {
  good: GoodRow
  busy: boolean
  failure: unknown
  onCancel: () => void
  onConfirm: (input: GoodBookingInput) => void
}

export function GoodBookingDialog({ good, busy, failure, onCancel, onConfirm }: Props) {
  const [quantity, setQuantity] = useState('1')
  const [valueDate, setValueDate] = useState(todayIso())
  const [kind, setKind] = useState<GoodBookingKind | ''>('')
  const [text, setText] = useState('')
  const [submitted, setSubmitted] = useState(false)

  const balance = good.balance ?? 0
  const parsedQuantity = parsePositiveInteger(quantity)
  const quantityOk = typeof parsedQuantity === 'number'
  const tooMuch = kind === goodBookingKinds.remove && typeof parsedQuantity === 'number' && parsedQuantity > balance
  const errors = {
    quantity: !quantityOk ? 'Die Menge ist eine ganze Zahl grösser als 0.' : tooMuch ? `Ausgelagert werden höchstens ${formatQuantity(balance)} (Saldo).` : undefined,
    valueDate: valueDate === '' ? 'Bitte ein Datum angeben.' : undefined,
    kind: kind === '' ? 'Bitte den Typ wählen.' : undefined,
  }
  const fieldMessage = (property: string) => (failure instanceof ApiError ? failure.messageFor(property) : undefined)

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setSubmitted(true)
    if (errors.quantity || errors.valueDate || errors.kind || typeof parsedQuantity !== 'number' || kind === '') {
      return
    }
    onConfirm({ version: good.version, kind, quantity: parsedQuantity, valueDate, bookingText: text.trim() === '' ? null : text.trim() })
  }

  const caption = goodCaption(good)
  return (
    <Dialog title="Buchung Gut" size="md" onClose={onCancel} dismissible={!busy}>
      <p className="truncate text-ink-muted" title={caption}>
        {`${caption} · Saldo ${formatQuantity(balance)}`}
      </p>
      {failure !== null && failure !== undefined && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{messageOf(failure)}</p>
        </Banner>
      )}
      <form onSubmit={submit} noValidate className="flex flex-col gap-4">
        <Fieldset legend="Güter" framed disabled={busy}>
          <FormGrid className="grid-cols-[8rem_minmax(0,1fr)] items-center gap-x-3 gap-y-1.5">
            <Field label="Menge" htmlFor="storage-good-booking-quantity" required error={submitted ? (errors.quantity ?? fieldMessage('Quantity')) : fieldMessage('Quantity')}>
              <NumberInput
                id="storage-good-booking-quantity"
                inputMode="numeric"
                className="w-32 text-right"
                value={quantity}
                invalid={submitted && errors.quantity !== undefined}
                onChange={(event) => setQuantity(event.target.value)}
                autoFocus
              />
            </Field>
            <Field label="Datum (Valuta)" htmlFor="storage-good-booking-date" required error={submitted ? (errors.valueDate ?? fieldMessage('ValueDate')) : fieldMessage('ValueDate')}>
              <TextInput
                id="storage-good-booking-date"
                type="date"
                className="w-40"
                value={valueDate}
                invalid={submitted && errors.valueDate !== undefined}
                onChange={(event) => setValueDate(event.target.value)}
              />
            </Field>
            <Field label="Typ" htmlFor="storage-good-booking-type" required error={submitted ? (errors.kind ?? fieldMessage('Kind')) : fieldMessage('Kind')}>
              <Select
                id="storage-good-booking-type"
                value={kind}
                invalid={submitted && errors.kind !== undefined}
                onChange={(event) => setKind(event.target.value === '' ? '' : (Number(event.target.value) as GoodBookingKind))}
              >
                <option value="">(bitte wählen)</option>
                <option value={goodBookingKinds.storeIn}>Einlagerung</option>
                <option value={goodBookingKinds.remove}>Auslagerung</option>
              </Select>
            </Field>
            <Field label="Buchungstext" htmlFor="storage-good-booking-text" error={fieldMessage('BookingText')}>
              <TextInput id="storage-good-booking-text" maxLength={storageLimits.bookingText} value={text} onChange={(event) => setText(event.target.value)} />
            </Field>
          </FormGrid>
        </Fieldset>
        <DialogActions>
          <Button onClick={onCancel} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={busy || kind === ''} title={kind === '' ? 'Bitte zuerst den Typ wählen.' : undefined}>
            {busy ? 'Bucht …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
