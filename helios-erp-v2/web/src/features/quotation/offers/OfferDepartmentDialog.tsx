import { useId, useState } from 'react'
import { Button, Dialog, DialogActions, Field, FormGrid, Label, Select } from '../../../components/ui'
import { useOfferDepartments } from './OfferHeaderForm'

// Neue Offerte für einen Benutzer ohne eigenen Bereich (z. B. Administrator ohne Zuordnung) und ohne
// geladene Offerte: Der Bereich bestimmt Nummernkreis und Vorgaben, darum wird er vor dem Anlegen
// gewählt. Benutzer mit eigenem Bereich sehen diesen Dialog nie.

interface OfferDepartmentDialogProps {
  busy: boolean
  onCancel: () => void
  onConfirm: (departmentId: string) => void
}

export function OfferDepartmentDialog({ busy, onCancel, onConfirm }: OfferDepartmentDialogProps) {
  const { departments, failed } = useOfferDepartments()
  const [departmentId, setDepartmentId] = useState('')
  const [missing, setMissing] = useState(false)
  const selectId = useId()
  const selectable = departments.filter((department) => !department.isDeleted)

  return (
    <Dialog title="Neue Offerte" dismissible={!busy} onClose={onCancel} size="md">
      <form
        noValidate
        className="flex flex-col gap-3.5"
        onSubmit={(event) => {
          event.preventDefault()
          if (departmentId === '') {
            setMissing(true)
            return
          }
          onConfirm(departmentId)
        }}
      >
        <p className="text-sm text-ink-muted">Ihr Benutzer ist keinem Bereich zugeordnet. In welchem Bereich soll die Offerte angelegt werden?</p>
        <FormGrid className="grid-cols-[6rem_minmax(0,1fr)]">
          <Label htmlFor={selectId} required>
            Bereich
          </Label>
          <Field error={failed ? 'Die Bereiche konnten nicht geladen werden.' : missing && departmentId === '' ? 'Bitte den Bereich wählen.' : undefined}>
            <Select
              id={selectId}
              className="w-full"
              value={departmentId}
              disabled={busy}
              invalid={missing && departmentId === ''}
              onChange={(event) => setDepartmentId(event.target.value)}
              autoFocus
            >
              <option value="">(Bereich wählen)</option>
              {selectable.map((department) => (
                <option key={department.id} value={department.id}>
                  {department.number} {department.name}
                </option>
              ))}
            </Select>
          </Field>
        </FormGrid>
        <DialogActions>
          <Button type="button" onClick={onCancel} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={busy}>
            Anlegen
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
