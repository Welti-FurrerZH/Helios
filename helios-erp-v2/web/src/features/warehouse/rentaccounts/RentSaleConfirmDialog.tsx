import { Banner, Button, Dialog, DialogActions } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { formatOrderNumber } from '../../../lib/orderNumber'
import { formatRentQuantity } from './rentAccountApi'
import type { RentLine } from './rentAccountTypes'

// Rückfrage zu «Offener Saldo Verkauf» (Entwurf Mietkonto 2.7, R-14 bis R-19): Der Server legt im Auftrag
// eine Verkaufsposition über den Saldo an, bucht «Verkauf» ins Journal und schliesst die Position.

interface Props {
  line: RentLine
  busy: boolean
  failure: unknown
  onCancel: () => void
  onConfirm: () => void
}

export function RentSaleConfirmDialog({ line, busy, failure, onCancel, onConfirm }: Props) {
  const message = failure instanceof ApiError ? failure.message : failure ? 'Unerwarteter Fehler.' : null
  return (
    <Dialog title="Offener Saldo Verkauf" size="sm" onClose={onCancel} dismissible={!busy}>
      <p>{`Offenen Saldo von ${formatRentQuantity(line.balance)} als Verkauf verrechnen?`}</p>
      <p className="text-ink-muted">
        {`Auftrag ${formatOrderNumber(line.orderNumber)}, Arbeitsschritt ${line.taskNumber} · ${line.itemNumber} ${line.itemName}. Die Position wird danach geschlossen.`}
      </p>
      {message !== null && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{message}</p>
        </Banner>
      )}
      <DialogActions>
        <Button onClick={onCancel} disabled={busy}>
          Abbrechen
        </Button>
        <Button variant="primary" onClick={onConfirm} disabled={busy}>
          {busy ? 'Verrechnet …' : 'Verkauf verrechnen'}
        </Button>
      </DialogActions>
    </Dialog>
  )
}
