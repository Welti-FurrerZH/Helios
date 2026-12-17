import { type FormEvent, type JSX, useState } from 'react'
import { Button, Dialog, DialogActions, Field, FormGrid, Label, Select, TextInput } from '../../../../components/ui'
import { priceModelLimits, type WmsLineType } from './priceModelApi'

// Namensdialog des Preismodells (Original: Eingabedialog «Neues Preismodell», «Neuer Schritt», Umbenennen
// eines Schritts mit «Löschen», `CTW/xsItemPriceModel.cs:95-170`, `:509`; WR-M25, WR-M26). Mit `lineTypes`
// fragt er zusätzlich den Auftragstyp (Liste 1087), den Teil 1 für jeden Schritt verlangt.

export interface NameDialogProps {
  title: string
  label?: string
  initialName?: string
  /** Auswahl «Auftragstyp» (nur für Schritte). */
  lineTypes?: WmsLineType[]
  initialLineType?: number
  /** Knopf «Löschen» (nur beim Ändern). */
  onDelete?: () => void
  onSubmit: (value: { name: string; lineTypeNumber: number }) => void
  onClose: () => void
}

export function NameDialog({ title, label = 'Bezeichnung', initialName = '', lineTypes, initialLineType, onDelete, onSubmit, onClose }: NameDialogProps): JSX.Element {
  const [name, setName] = useState(initialName)
  const [lineType, setLineType] = useState(initialLineType !== undefined && initialLineType > 0 ? String(initialLineType) : '')
  const [nameError, setNameError] = useState<string | undefined>(undefined)
  const [lineTypeError, setLineTypeError] = useState<string | undefined>(undefined)

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const trimmed = name.trim()
    const missingName = trimmed === ''
    const missingType = lineTypes !== undefined && lineType === ''
    setNameError(missingName ? 'Bitte eine Bezeichnung eingeben.' : undefined)
    setLineTypeError(missingType ? 'Bitte einen Auftragstyp wählen.' : undefined)
    if (!missingName && !missingType) {
      onSubmit({ name: trimmed, lineTypeNumber: lineType === '' ? 0 : Number(lineType) })
    }
  }

  return (
    <Dialog title={title} size="sm" onClose={onClose}>
      <form onSubmit={submit} noValidate className="flex flex-col gap-3">
        <FormGrid className="grid-cols-[auto_minmax(0,1fr)] items-center">
          <Label htmlFor="wms-price-name" required>
            {label}
          </Label>
          <Field error={nameError}>
            <TextInput
              id="wms-price-name"
              autoFocus
              aria-required="true"
              maxLength={priceModelLimits.text}
              invalid={nameError !== undefined}
              value={name}
              onChange={(event) => setName(event.target.value)}
            />
          </Field>
          {lineTypes !== undefined && (
            <>
              <Label htmlFor="wms-price-linetype" required>
                Auftragstyp
              </Label>
              <Field error={lineTypeError}>
                <Select id="wms-price-linetype" aria-required="true" value={lineType} onChange={(event) => setLineType(event.target.value)}>
                  <option value="">(bitte wählen)</option>
                  {lineTypes.map((type) => (
                    <option key={type.number} value={String(type.number)}>
                      {type.letter} – {type.name}
                    </option>
                  ))}
                </Select>
              </Field>
            </>
          )}
        </FormGrid>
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
