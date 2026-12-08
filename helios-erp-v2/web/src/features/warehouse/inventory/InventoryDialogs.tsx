import { useEffect, useState, type FormEvent } from 'react'
import { Banner, Button, Dialog, DialogActions, Field, FieldHint, FormGrid, Label, NumberInput, TextInput } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { bookingsApi } from '../bookings/bookingsApi'
import { RentOptionPicker, type RentPickedOption } from '../rentaccounts/RentOptionPicker'
import { structureApi } from '../structure/structureApi'
import type { LocationKind } from '../structure/warehouseTypes'
import { inventoryLimits, inventoryMessageOf, inventoryQueryKey, parseInventoryQuantity, type InventoryCountInput } from './inventoryApi'

// Dialoge der Maske «Lager Inventur»: «Lager-Inventur» (neu anlegen, Bezeichnung ändern; Entwurf «Lager» 2.2)
// und neu «Zählung erfassen» (Zählung von Hand, A-L12, R-L41).

interface NameProps {
  /** Vorbelegte Bezeichnung; leer beim Anlegen. */
  initialName: string
  busy: boolean
  failure: unknown
  /** Schliesst, ohne etwas zu ändern (im Original speicherte «Abbrechen» vermutlich, F-L32). */
  onCancel: () => void
  onConfirm: (name: string) => void
}

/** Dialog «Lager-Inventur» mit dem einen Feld «Inventarlauf Bezeichnung». */
export function InventoryNameDialog({ initialName, busy, failure, onCancel, onConfirm }: NameProps) {
  const [name, setName] = useState(initialName)
  const [touched, setTouched] = useState(false)
  const clean = name.trim()
  const serverError = failure instanceof ApiError ? (failure.messageFor('Name') ?? failure.message) : failure ? inventoryMessageOf(failure) : undefined
  const error = touched && clean === '' ? 'Die Bezeichnung ist Pflicht.' : serverError

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setTouched(true)
    if (clean !== '' && !busy) {
      onConfirm(clean)
    }
  }

  return (
    <Dialog title="Lager-Inventur" dismissible={!busy} onClose={onCancel}>
      <form onSubmit={submit} noValidate className="flex flex-col gap-3">
        <Field label="Inventarlauf Bezeichnung" htmlFor="inventory-name" required layout="stacked" error={error}>
          <TextInput
            id="inventory-name"
            autoFocus
            maxLength={inventoryLimits.name}
            aria-required="true"
            invalid={error !== undefined}
            value={name}
            onChange={(event) => setName(event.target.value)}
          />
        </Field>
        <DialogActions>
          <Button onClick={onCancel} disabled={busy}>
            Abbrechen
          </Button>
          <Button variant="primary" type="submit" disabled={busy}>
            {busy ? 'Speichert …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}

/** Orte, an denen gezählt wird: Fach (4), Container (5), Liftvan (6). */
const countLocationKinds: LocationKind[] = [4, 5, 6]

const locationInputId = 'inventory-count-location'

interface CountProps {
  busy: boolean
  failure: unknown
  /** In diesem Dialog schon erfasste Zählungen. */
  addedCount: number
  onClose: () => void
  /** Erfasst die Zählung; `true`, wenn sie gespeichert ist. */
  onSubmit: (input: InventoryCountInput) => Promise<boolean>
}

/**
 * Dialog «Zählung erfassen»: Lagerort (Fach, Container oder Liftvan), Artikel, Menge ab 0, Seriennummer. Nach
 * dem Erfassen bleibt der Dialog mit dem Lagerort offen, damit sich ein Ort Artikel um Artikel zählen lässt.
 */
export function InventoryCountDialog({ busy, failure, addedCount, onClose, onSubmit }: CountProps) {
  const [location, setLocation] = useState<RentPickedOption | null>(null)
  const [item, setItem] = useState<RentPickedOption | null>(null)
  const [quantity, setQuantity] = useState('')
  const [serialNumber, setSerialNumber] = useState('')
  const [touched, setTouched] = useState(false)

  // Der Dialog beginnt im Feld «Lagerort».
  useEffect(() => {
    document.getElementById(locationInputId)?.focus()
  }, [])

  const parsed = parseInventoryQuantity(quantity)
  const quantityError =
    parsed === null ? 'Die Menge ist eine Zahl ab 0 mit höchstens zwei Nachkommastellen.' : touched && parsed === undefined ? 'Die Menge fehlt.' : undefined

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    setTouched(true)
    if (location === null || item === null || typeof parsed !== 'number' || busy) {
      return
    }
    const saved = await onSubmit({ locationId: location.id, itemId: item.id, quantity: parsed, serialNumber: serialNumber.trim() || null })
    if (saved) {
      setItem(null)
      setQuantity('')
      setSerialNumber('')
      setTouched(false)
    }
  }

  return (
    <Dialog title="Zählung erfassen" size="md" dismissible={!busy} onClose={onClose}>
      <form onSubmit={(event) => void submit(event)} noValidate className="flex flex-col gap-3">
        <FormGrid className="grid-cols-[7rem_minmax(0,1fr)]">
          <Label htmlFor={locationInputId} required>
            Lagerort
          </Label>
          <Field error={touched && location === null ? 'Der Lagerort fehlt.' : undefined}>
            <RentOptionPicker
              inputId={locationInputId}
              label="Lagerort"
              placeholder="Fach, Container oder Liftvan"
              emptyText="Kein Lagerort gefunden."
              queryKey={[...inventoryQueryKey, 'location-options']}
              search={async (term) => {
                // Gesucht wird auf dem Server über den Pfad (Paket LS); ob der Ort zum Bereich der Inventur
                // gehört, prüft der Server beim Erfassen.
                const found = await structureApi.options({ kinds: countLocationKinds, search: term, page: 1, pageSize: 30 })
                return found.items.map((option) => ({ id: option.id, label: option.path }))
              }}
              disabled={busy}
              value={location}
              onChange={setLocation}
            />
          </Field>
          <Label htmlFor="inventory-count-item" required>
            Artikel
          </Label>
          <Field error={touched && item === null ? 'Der Artikel fehlt.' : undefined}>
            <RentOptionPicker
              inputId="inventory-count-item"
              label="Artikel"
              placeholder="Artikelnr. oder Bezeichnung"
              emptyText="Kein Artikel gefunden."
              queryKey={[...inventoryQueryKey, 'item-options']}
              search={async (term) => {
                const found = await bookingsApi.items({ search: term })
                return found.items.map((option) => ({ id: option.id, label: `${option.number} ${option.name}`.trim() }))
              }}
              disabled={busy}
              value={item}
              onChange={setItem}
            />
          </Field>
          <Label htmlFor="inventory-count-quantity" required>
            Menge
          </Label>
          <Field error={quantityError}>
            <NumberInput
              id="inventory-count-quantity"
              className="w-36"
              maxLength={16}
              aria-required="true"
              invalid={quantityError !== undefined}
              disabled={busy}
              value={quantity}
              onChange={(event) => setQuantity(event.target.value)}
            />
          </Field>
          <Label htmlFor="inventory-count-serial">Serien-Nr.</Label>
          <Field hint="Eine Seriennummer zählt je Inventur einmal.">
            <TextInput
              id="inventory-count-serial"
              maxLength={inventoryLimits.serialNumber}
              disabled={busy}
              value={serialNumber}
              onChange={(event) => setSerialNumber(event.target.value)}
            />
          </Field>
        </FormGrid>
        {failure !== null && failure !== undefined && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{inventoryMessageOf(failure)}</p>
          </Banner>
        )}
        {addedCount > 0 && <FieldHint role="status">{`${addedCount} Zählung${addedCount === 1 ? '' : 'en'} erfasst.`}</FieldHint>}
        <DialogActions>
          <Button onClick={onClose} disabled={busy}>
            Schliessen
          </Button>
          <Button variant="primary" type="submit" disabled={busy}>
            {busy ? 'Erfasst …' : 'Erfassen'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
