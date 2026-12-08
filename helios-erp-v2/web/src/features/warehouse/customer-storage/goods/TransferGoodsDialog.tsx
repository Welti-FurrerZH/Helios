import { useState, type FormEvent } from 'react'
import { Banner, Button, Dialog, DialogActions, Field, FormGrid, Label } from '../../../../components/ui'
import { customerApi } from '../../../customer/customers/customerApi'
import { RentOptionPicker, type RentPickedOption } from '../../rentaccounts/RentOptionPicker'
import { messageOf } from '../shared/storageFormat'
import { customerGoodsQueryKey } from './goodsApi'

// Dialog «Güter zu neuem Kunden transferieren» (Original `dlgTransfer`; Entwurf Kundenlager 5.8, R-KL-33):
// der neue Kunde. Transferiert werden nur Güter ohne Bestand an Lager; die übrigen meldet die Maske danach
// mit «Eintrag ist gesperrt!» (F-KL-21). Derselbe Kunde ist kein Ziel.

interface Props {
  /** Bisheriger Kunde. */
  customer: RentPickedOption
  /** Anzahl der gewählten Güter. */
  goodCount: number
  busy: boolean
  failure: unknown
  onCancel: () => void
  onConfirm: (target: RentPickedOption) => void
}

export function TransferGoodsDialog({ customer, goodCount, busy, failure, onCancel, onConfirm }: Props) {
  const [target, setTarget] = useState<RentPickedOption | null>(null)
  const [submitted, setSubmitted] = useState(false)

  const sameCustomer = target !== null && target.id === customer.id
  const error = target === null ? 'Bitte den neuen Kunden wählen.' : sameCustomer ? 'Die Güter gehören bereits diesem Kunden.' : undefined

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setSubmitted(true)
    if (target === null || sameCustomer) {
      return
    }
    onConfirm(target)
  }

  return (
    <Dialog title="Güter zu neuem Kunden transferieren" size="md" onClose={onCancel} dismissible={!busy}>
      <p className="truncate text-ink-muted" title={customer.label}>
        {`${goodCount} ${goodCount === 1 ? 'Gut' : 'Güter'} von ${customer.label}`}
      </p>
      {failure !== null && failure !== undefined && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{messageOf(failure)}</p>
        </Banner>
      )}
      <form onSubmit={submit} noValidate className="flex flex-col gap-4">
        <FormGrid className="grid-cols-[7rem_minmax(0,1fr)] items-start gap-x-3 gap-y-1.5">
          <Label htmlFor="goods-transfer-customer" required>
            Neuer Kunde
          </Label>
          <Field className="min-w-0" error={submitted || sameCustomer ? error : undefined}>
            <RentOptionPicker
              inputId="goods-transfer-customer"
              label="Neuer Kunde"
              placeholder="Name oder Kunden-Nr."
              emptyText="Kein Kunde gefunden."
              queryKey={[...customerGoodsQueryKey, 'transfer-customer-options']}
              disabled={busy}
              search={async (term) => {
                const found = await customerApi.options({ search: term, pageSize: 20 })
                return found.items.map((entry) => ({
                  id: entry.id,
                  label: `${entry.number > 0 ? `${entry.number} ` : ''}${entry.name || '(ohne Namen)'}`,
                  detail: entry.id === customer.id ? 'bisheriger Kunde' : undefined,
                }))
              }}
              value={target}
              onChange={(next) => {
                setTarget(next)
                setSubmitted(false)
              }}
            />
          </Field>
        </FormGrid>
        <p className="text-xs text-ink-muted">Güter mit Bestand an Lager bleiben beim bisherigen Kunden.</p>
        <DialogActions>
          <Button onClick={onCancel} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={busy || target === null || sameCustomer} title={target === null ? 'Bitte zuerst den neuen Kunden wählen.' : undefined}>
            {busy ? 'Transferiert …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
