import { useQuery } from '@tanstack/react-query'
import { useMemo, useState, type FormEvent } from 'react'
import { Banner, Button, Dialog, DialogActions, Field, Fieldset, FormGrid, NumberInput, Select, TextInput } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { todayIso } from '../../../lib/format'
import { formatOrderNumber } from '../../../lib/orderNumber'
import { typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import { formatRentQuantity } from './rentAccountApi'
import { rentMoveTypeLabels, rentMoveTypes, rentTypeGroups, type RentBookingInput, type RentLine, type RentMoveType } from './rentAccountTypes'

// Dialog «Mietkonto» der Schaltfläche «Buchung» (Entwurf Mietkonto 2.7,
// R-07 bis R-10), Gruppe «Güter»: Menge (Vorgabe 1), Datum (Valuta, Vorgabe heute), Typ (Pflicht) und
// Buchungstext. Ohne Text bucht der Server «Lieferung» bzw. «Rücknahme» (F-04). Eine Rücknahme über den
// Saldo und eine Buchung auf eine geschlossene Position lehnt der Server ab (F-03, F-04).

/** Längster Buchungstext (Server: `RentalValues.TextMaxLength`). */
const textMaxLength = 1000

interface Props {
  line: RentLine
  busy: boolean
  failure: unknown
  onCancel: () => void
  onConfirm: (input: RentBookingInput) => void
}

function parseQuantity(text: string): number | null {
  const normalised = text.trim().replace(/['’\s]/g, '').replace(',', '.')
  if (!/^\d+(\.\d{1,2})?$/.test(normalised)) {
    return null
  }
  const value = Number(normalised)
  return value > 0 ? value : null
}

export function RentBookingDialog({ line, busy, failure, onCancel, onConfirm }: Props) {
  const [quantity, setQuantity] = useState('1')
  const [valueDate, setValueDate] = useState(todayIso())
  const [moveType, setMoveType] = useState<RentMoveType | ''>('')
  const [text, setText] = useState('')
  const [submitted, setSubmitted] = useState(false)

  const moveTypes = useQuery({
    queryKey: typeLookupQueryKey(rentTypeGroups.moveType, { order: 'Number' }),
    queryFn: () => typesApi.lookup(rentTypeGroups.moveType, { order: 'Number' }),
    staleTime: 5 * 60_000,
  })
  const options = useMemo(() => {
    const known = new Map((moveTypes.data ?? []).map((entry) => [entry.number, entry.name]))
    return ([rentMoveTypes.delivery, rentMoveTypes.return] as const).map((number) => ({ number, name: known.get(number) || rentMoveTypeLabels[number] }))
  }, [moveTypes.data])

  const parsedQuantity = parseQuantity(quantity)
  const quantityError = parsedQuantity === null ? 'Die Menge muss grösser als 0 sein, mit höchstens zwei Nachkommastellen.' : undefined
  const returnTooLarge = moveType === rentMoveTypes.return && parsedQuantity !== null && parsedQuantity > line.balance
  const errors = {
    quantity: quantityError ?? (returnTooLarge ? `Zurückgenommen werden höchstens ${formatRentQuantity(line.balance)} (Saldo).` : undefined),
    valueDate: valueDate === '' ? 'Bitte ein Datum angeben.' : undefined,
    moveType: moveType === '' ? 'Bitte den Typ wählen.' : undefined,
  }
  const serverMessage = failure instanceof ApiError ? failure.message : failure ? 'Unerwarteter Fehler.' : null
  const fieldMessage = (property: string) => (failure instanceof ApiError ? failure.messageFor(property) : undefined)

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setSubmitted(true)
    if (errors.quantity || errors.valueDate || errors.moveType || parsedQuantity === null || moveType === '') {
      return
    }
    onConfirm({ version: line.version, moveType, quantity: parsedQuantity, valueDate, text: text.trim() === '' ? undefined : text.trim() })
  }

  return (
    <Dialog title="Mietkonto" size="md" onClose={onCancel} dismissible={!busy}>
      <p className="text-ink-muted">
        {`Auftrag ${formatOrderNumber(line.orderNumber)}, Arbeitsschritt ${line.taskNumber} · ${line.itemNumber} ${line.itemName} · Saldo ${formatRentQuantity(line.balance)}`}
      </p>
      {serverMessage !== null && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{serverMessage}</p>
        </Banner>
      )}
      <form onSubmit={submit} noValidate className="flex flex-col gap-4">
        <Fieldset legend="Güter" framed>
          <FormGrid className="grid-cols-[8rem_1fr] items-center gap-x-3 gap-y-1.5">
            <Field label="Menge" htmlFor="rent-booking-quantity" required error={submitted ? (errors.quantity ?? fieldMessage('Quantity')) : fieldMessage('Quantity')}>
              <NumberInput
                id="rent-booking-quantity"
                className="w-32 text-right"
                value={quantity}
                invalid={submitted && errors.quantity !== undefined}
                onChange={(event) => setQuantity(event.target.value)}
                autoFocus
              />
            </Field>
            <Field label="Datum (Valuta)" htmlFor="rent-booking-date" required error={submitted ? (errors.valueDate ?? fieldMessage('ValueDate')) : fieldMessage('ValueDate')}>
              <TextInput
                id="rent-booking-date"
                type="date"
                className="w-40"
                value={valueDate}
                invalid={submitted && errors.valueDate !== undefined}
                onChange={(event) => setValueDate(event.target.value)}
              />
            </Field>
            <Field label="Typ" htmlFor="rent-booking-type" required error={submitted ? (errors.moveType ?? fieldMessage('MoveType')) : fieldMessage('MoveType')}>
              <Select
                id="rent-booking-type"
                value={moveType}
                invalid={submitted && errors.moveType !== undefined}
                onChange={(event) => setMoveType(event.target.value === '' ? '' : (Number(event.target.value) as RentMoveType))}
              >
                <option value="">(bitte wählen)</option>
                {options.map((option) => (
                  <option key={option.number} value={option.number}>
                    {option.name}
                  </option>
                ))}
              </Select>
            </Field>
            <Field label="Buchungstext" htmlFor="rent-booking-text" error={fieldMessage('Text')} hint="Ohne Text: «Lieferung» bzw. «Rücknahme».">
              <TextInput id="rent-booking-text" maxLength={textMaxLength} value={text} onChange={(event) => setText(event.target.value)} />
            </Field>
          </FormGrid>
        </Fieldset>
        <DialogActions>
          <Button onClick={onCancel} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={busy}>
            {busy ? 'Bucht …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
