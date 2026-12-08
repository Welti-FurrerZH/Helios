import { useState, type FormEvent } from 'react'
import { Banner, Button, Dialog, DialogActions, Field, Fieldset, FormGrid, NumberInput, Select, TextInput } from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { todayIso } from '../../../../lib/format'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { formatQuantity, lineMoveTypeLabels, lineMoveTypes, messageOf, parseBookingQuantity, storageLimits, type LineMoveType } from '../shared/storageFormat'
import type { LineBookingInput, StorageRentLine } from './customerStorageApi'

// Dialog «Buchung» des Reiters «Artikel» (Original `dlgGoods` «Mietkonto», Gruppe «Güter»; Entwurf
// Kundenlager 5.2, R-KL-13 bis R-KL-17): Menge (Vorgabe 1), Datum (Valuta, Vorgabe heute), Typ (Einlagerung
// oder Auslagerung, Pflicht) und Buchungstext. Eine Auslagerung über den Saldo und eine Buchung auf eine
// geschlossene Zeile lehnt der Server ab (A-KL-03); die Maske meldet die Auslagerung über den Saldo schon vorher.

interface Props {
  line: StorageRentLine
  orderNumber: number
  busy: boolean
  failure: unknown
  onCancel: () => void
  onConfirm: (input: LineBookingInput) => void
}

export function RentBookingDialog({ line, orderNumber, busy, failure, onCancel, onConfirm }: Props) {
  const [quantity, setQuantity] = useState('1')
  const [valueDate, setValueDate] = useState(todayIso())
  const [moveType, setMoveType] = useState<LineMoveType | ''>('')
  const [text, setText] = useState('')
  const [submitted, setSubmitted] = useState(false)

  const parsedQuantity = parseBookingQuantity(quantity)
  const tooMuch = moveType === lineMoveTypes.remove && parsedQuantity !== null && parsedQuantity > line.balance
  const errors = {
    quantity:
      parsedQuantity === null
        ? 'Die Menge muss grösser als 0 sein, mit höchstens zwei Nachkommastellen.'
        : tooMuch
          ? `Ausgelagert werden höchstens ${formatQuantity(line.balance)} (Saldo).`
          : undefined,
    valueDate: valueDate === '' ? 'Bitte ein Datum angeben.' : undefined,
    moveType: moveType === '' ? 'Bitte den Typ wählen.' : undefined,
  }
  const fieldMessage = (property: string) => (failure instanceof ApiError ? failure.messageFor(property) : undefined)

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setSubmitted(true)
    if (errors.quantity || errors.valueDate || errors.moveType || parsedQuantity === null || moveType === '') {
      return
    }
    onConfirm({ version: line.version, moveType, quantity: parsedQuantity, valueDate, bookingText: text.trim() === '' ? null : text.trim() })
  }

  return (
    <Dialog title="Buchung Lagermiete" size="md" onClose={onCancel} dismissible={!busy}>
      <p className="truncate text-ink-muted" title={`${line.itemNumber} ${line.itemName}`}>
        {`Auftrag ${formatOrderNumber(orderNumber)} · ${line.itemNumber} ${line.itemName} · Saldo ${formatQuantity(line.balance)}`}
      </p>
      {failure !== null && failure !== undefined && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{messageOf(failure)}</p>
        </Banner>
      )}
      <form onSubmit={submit} noValidate className="flex flex-col gap-4">
        <Fieldset legend="Güter" framed disabled={busy}>
          <FormGrid className="grid-cols-[8rem_minmax(0,1fr)] items-center gap-x-3 gap-y-1.5">
            <Field label="Menge" htmlFor="storage-line-booking-quantity" required error={submitted ? (errors.quantity ?? fieldMessage('Quantity')) : fieldMessage('Quantity')}>
              <NumberInput
                id="storage-line-booking-quantity"
                className="w-32 text-right"
                value={quantity}
                invalid={submitted && errors.quantity !== undefined}
                onChange={(event) => setQuantity(event.target.value)}
                autoFocus
              />
            </Field>
            <Field label="Datum (Valuta)" htmlFor="storage-line-booking-date" required error={submitted ? (errors.valueDate ?? fieldMessage('ValueDate')) : fieldMessage('ValueDate')}>
              <TextInput
                id="storage-line-booking-date"
                type="date"
                className="w-40"
                value={valueDate}
                invalid={submitted && errors.valueDate !== undefined}
                onChange={(event) => setValueDate(event.target.value)}
              />
            </Field>
            <Field label="Typ" htmlFor="storage-line-booking-type" required error={submitted ? (errors.moveType ?? fieldMessage('MoveType')) : fieldMessage('MoveType')}>
              <Select
                id="storage-line-booking-type"
                value={moveType}
                invalid={submitted && errors.moveType !== undefined}
                onChange={(event) => setMoveType(event.target.value === '' ? '' : (Number(event.target.value) as LineMoveType))}
              >
                <option value="">(bitte wählen)</option>
                <option value={lineMoveTypes.storeIn}>{lineMoveTypeLabels[lineMoveTypes.storeIn]}</option>
                <option value={lineMoveTypes.remove}>{lineMoveTypeLabels[lineMoveTypes.remove]}</option>
              </Select>
            </Field>
            <Field label="Buchungstext" htmlFor="storage-line-booking-text" error={fieldMessage('BookingText')}>
              <TextInput id="storage-line-booking-text" maxLength={storageLimits.bookingText} value={text} onChange={(event) => setText(event.target.value)} />
            </Field>
          </FormGrid>
        </Fieldset>
        <DialogActions>
          <Button onClick={onCancel} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={busy || moveType === ''} title={moveType === '' ? 'Bitte zuerst den Typ wählen.' : undefined}>
            {busy ? 'Bucht …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
