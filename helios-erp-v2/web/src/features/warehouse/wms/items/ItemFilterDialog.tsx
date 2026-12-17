import { type JSX, useState } from 'react'
import { Button, Checkbox, Dialog, DialogActions } from '../../../../components/ui'

// Dialog «Daten filtern» der Maske «Kundenartikel» (Original `WCTX/Item:293-335`, `:140-152`; WR-M18):
// «nur aktive Artikel»; Ok, Zurücksetzen, Abbrechen. Vorgabe: aus.

export interface ItemFilter {
  onlyActive: boolean
}

export const defaultItemFilter: ItemFilter = { onlyActive: false }

export function ItemFilterDialog({ filter, onApply, onClose }: { filter: ItemFilter; onApply: (filter: ItemFilter) => void; onClose: () => void }): JSX.Element {
  const [onlyActive, setOnlyActive] = useState(filter.onlyActive)
  return (
    <Dialog title="Daten filtern" onClose={onClose}>
      <Checkbox label="nur aktive Artikel" checked={onlyActive} autoFocus onChange={setOnlyActive} />
      <DialogActions>
        <Button onClick={() => onApply(defaultItemFilter)}>Zurücksetzen</Button>
        <Button onClick={onClose}>Abbrechen</Button>
        <Button variant="primary" onClick={() => onApply({ onlyActive })}>
          Ok
        </Button>
      </DialogActions>
    </Dialog>
  )
}
