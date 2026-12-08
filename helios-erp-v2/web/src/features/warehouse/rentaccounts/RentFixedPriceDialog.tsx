import { useState, type FormEvent } from 'react'
import { Banner, Button, Dialog, DialogActions, Field, Fieldset, FormGrid, NumberInput } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { formatOrderNumber } from '../../../lib/orderNumber'
import { formatRentMoney, formatRentQuantity } from './rentAccountApi'
import { rentFixedPriceMax, type RentLine } from './rentAccountTypes'

// Dialog «Festpreis» der Maske «Mietkonto» (Reg. C-091): «Festpreis je Periode» einer offenen Position setzen
// oder entfernen. Gesetzt verrechnen Einzelrechnung und Serie Festpreis × Perioden, unabhängig von der Menge;
// die Menge im Mietkonto bleibt. Im Original gab es kein Feld, die Pauschale wurde auf der Rechnung von Hand
// gesetzt (R-39). Prüfen und Speichern macht der Server; der Dialog prüft vorab dieselben Grenzen.

interface Props {
  line: RentLine
  busy: boolean
  failure: unknown
  onCancel: () => void
  onConfirm: (fixedPricePerPeriod: number | null) => void
}

function parsePrice(text: string): number | null {
  const normalised = text.trim().replace(/['’\s]/g, '').replace(',', '.')
  if (!/^\d+(\.\d{1,2})?$/.test(normalised)) {
    return null
  }
  const value = Number(normalised)
  return value <= rentFixedPriceMax ? value : null
}

export function RentFixedPriceDialog({ line, busy, failure, onCancel, onConfirm }: Props) {
  const [price, setPrice] = useState(line.fixedPricePerPeriod === null ? '' : line.fixedPricePerPeriod.toFixed(2))
  const [submitted, setSubmitted] = useState(false)

  const parsed = parsePrice(price)
  const error = parsed === null ? `Bitte einen Betrag von 0.00 bis ${formatRentMoney(rentFixedPriceMax)} mit höchstens zwei Nachkommastellen angeben.` : undefined
  const serverMessage = failure instanceof ApiError ? failure.message : failure ? 'Unerwarteter Fehler.' : null
  const fieldMessage = failure instanceof ApiError ? failure.messageFor('FixedPricePerPeriod') : undefined
  const hint = line.isWarehouseRent
    ? 'Lagermiete: eine Periode ist ein Monat. Verrechnet wird Festpreis × Perioden, unabhängig von der Menge.'
    : 'Mietartikel: ein Halbmonat zählt 0.5 Perioden. Verrechnet wird Festpreis × Perioden, unabhängig von der Menge.'

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setSubmitted(true)
    if (parsed === null) {
      return
    }
    onConfirm(parsed)
  }

  return (
    <Dialog title="Festpreis je Periode" size="md" onClose={onCancel} dismissible={!busy}>
      <p className="text-ink-muted">
        {`Auftrag ${formatOrderNumber(line.orderNumber)}, Arbeitsschritt ${line.taskNumber} · ${line.itemNumber} ${line.itemName} · Saldo ${formatRentQuantity(line.balance)}`}
      </p>
      {serverMessage !== null && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{serverMessage}</p>
        </Banner>
      )}
      <form onSubmit={submit} noValidate className="flex flex-col gap-4">
        <Fieldset legend="Festpreis" framed>
          <FormGrid className="grid-cols-[12rem_1fr] items-center gap-x-3 gap-y-1.5">
            <Field label="Festpreis je Periode (CHF)" htmlFor="rent-fixed-price" required error={submitted ? (error ?? fieldMessage) : fieldMessage} hint={hint}>
              <NumberInput
                id="rent-fixed-price"
                className="w-36 text-right"
                value={price}
                invalid={submitted && error !== undefined}
                onChange={(event) => setPrice(event.target.value)}
                autoFocus
              />
            </Field>
          </FormGrid>
        </Fieldset>
        <DialogActions>
          <Button onClick={onCancel} disabled={busy}>
            Abbrechen
          </Button>
          {line.fixedPricePerPeriod !== null && (
            <Button onClick={() => onConfirm(null)} disabled={busy} title="Ohne Festpreis rechnet die Rechnung wieder Menge × Preis.">
              Entfernen
            </Button>
          )}
          <Button type="submit" variant="primary" disabled={busy}>
            {busy ? 'Speichert …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
