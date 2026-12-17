import { type FormEvent, type JSX, useState } from 'react'
import { Button, Checkbox, Dialog, DialogActions, Field, FieldHint, FormGrid, Label, NumberInput, TextInput } from '../../../../components/ui'
import { decimalInputText, formatWmsQuantity, parseWmsDecimal } from '../shared/wmsFormat'
import { priceModelLimits } from './priceModelApi'

// Dialog «Distanz» des Preismodells (Original `CTW/NewDistanceDialog.cs:34-91`; WR-M27): Bezeichnung,
// Km von ≤ Km bis, beide ab 0; «im Portal zeigen» (Spalte «im Web zeigen» der Tabelle, im Original ohne
// Feld im Dialog). Überschneidung mit einer anderen Distanz nur als Hinweis (neu, Annahme).

export interface DistanceValue {
  description: string
  kmFrom: number
  kmTo: number
  showInPortal: boolean
}

export interface DistanceDialogProps {
  title: string
  initial?: DistanceValue
  /** Die übrigen Distanzen des Modells, für den Hinweis auf Überschneidungen. */
  others: { description: string; kmFrom: number; kmTo: number }[]
  onDelete?: () => void
  onSubmit: (value: DistanceValue) => void
  onClose: () => void
}

export function DistanceDialog({ title, initial, others, onDelete, onSubmit, onClose }: DistanceDialogProps): JSX.Element {
  const [description, setDescription] = useState(initial?.description ?? '')
  const [kmFrom, setKmFrom] = useState(initial !== undefined ? decimalInputText(initial.kmFrom) : '')
  const [kmTo, setKmTo] = useState(initial !== undefined ? decimalInputText(initial.kmTo) : '')
  const [showInPortal, setShowInPortal] = useState(initial?.showInPortal ?? false)
  const [errors, setErrors] = useState<{ description?: string; kmFrom?: string; kmTo?: string }>({})

  const from = parseWmsDecimal(kmFrom, priceModelLimits.maxKm)
  const to = parseWmsDecimal(kmTo, priceModelLimits.maxKm)
  const overlapping = from !== null && to !== null && from <= to ? others.filter((other) => from < other.kmTo && other.kmFrom < to) : []

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const next: typeof errors = {}
    if (description.trim() === '') {
      next.description = 'Bitte eine Bezeichnung eingeben.'
    }
    if (from === null) {
      next.kmFrom = 'Bitte eine Zahl ab 0 mit höchstens zwei Nachkommastellen eingeben.'
    }
    if (to === null) {
      next.kmTo = 'Bitte eine Zahl ab 0 mit höchstens zwei Nachkommastellen eingeben.'
    } else if (from !== null && to < from) {
      next.kmTo = '«Km bis» muss mindestens «Km von» sein.'
    }
    setErrors(next)
    if (Object.keys(next).length === 0 && from !== null && to !== null) {
      onSubmit({ description: description.trim(), kmFrom: from, kmTo: to, showInPortal })
    }
  }

  return (
    <Dialog title={title} size="sm" onClose={onClose}>
      <form onSubmit={submit} noValidate className="flex flex-col gap-3">
        <FormGrid className="grid-cols-[auto_minmax(0,1fr)] items-center">
          <Label htmlFor="wms-distance-name" required>
            Bezeichnung
          </Label>
          <Field error={errors.description}>
            <TextInput
              id="wms-distance-name"
              autoFocus
              aria-required="true"
              maxLength={priceModelLimits.text}
              invalid={errors.description !== undefined}
              value={description}
              onChange={(event) => setDescription(event.target.value)}
            />
          </Field>
          <Label htmlFor="wms-distance-from" required>
            Km von
          </Label>
          <Field error={errors.kmFrom}>
            <NumberInput id="wms-distance-from" className="w-28" invalid={errors.kmFrom !== undefined} value={kmFrom} onChange={(event) => setKmFrom(event.target.value)} />
          </Field>
          <Label htmlFor="wms-distance-to" required>
            Km bis
          </Label>
          <Field error={errors.kmTo}>
            <NumberInput id="wms-distance-to" className="w-28" invalid={errors.kmTo !== undefined} value={kmTo} onChange={(event) => setKmTo(event.target.value)} />
          </Field>
          <span />
          <Checkbox label="im Portal zeigen" checked={showInPortal} onChange={setShowInPortal} />
        </FormGrid>
        {overlapping.length > 0 && (
          <FieldHint tone="warning">
            Überschneidet sich mit {overlapping.map((other) => `«${other.description}» (${formatWmsQuantity(other.kmFrom)}–${formatWmsQuantity(other.kmTo)} km)`).join(', ')}.
          </FieldHint>
        )}
        <DialogActions>
          {onDelete !== undefined && (
            <Button variant="ghost-danger" icon="trash" className="mr-auto" onClick={onDelete}>
              Löschen
            </Button>
          )}
          <Button onClick={onClose}>Abbrechen</Button>
          <Button variant="primary" type="submit">
            Ok
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
