import { useState } from 'react'
import { Button, Field, FormGrid, Label, Section, Textarea, TextInput } from '../../../components/ui'
import type { CustomerOption } from '../../customer/customers/customerApi'
import { OrderCustomerPicker } from '../../order/orders/OrderCustomerPicker'
import { OfferAddressBox } from '../../quotation/offers/OfferAddressBox'
import type { HeaderDraft } from './invoiceDrafts'
import { invoiceLimits } from './invoiceTypes'

// Reiter «Allgemein», Gruppe «Debitor» (Original `gbxCustomer`, XI:1195-1242): «Kunde» mit «…» (Maske
// «Kunde») und der Suche auf dem Server (im Original «Kunden laden»), «Kunden-Nr.», «Rechnungsadresse»
// (Adresse und Kontakt) und «Adresse (alternativ)» als freier Text, der im Druck die Anschrift ersetzt.
// Wird der Kunde gewechselt, folgt die Rechnungsadresse (R-03) und der MwSt.-Code eines internen Kunden
// (R-44, rechnet der Server).

const id = (key: string) => `invoice-debtor-${key}`

interface Props {
  draft: HeaderDraft
  disabled: boolean
  onChange: (patch: Partial<HeaderDraft>, options?: { customerChanged?: boolean }) => void
  fieldError: (key: string) => string | undefined
  onOpenCustomer: (customerId: string) => void
}

export function InvoiceDebtorBox({ draft, disabled, onChange, fieldError, onOpenCustomer }: Props) {
  const [picking, setPicking] = useState(false)
  const customerText = draft.customerId === null ? '' : `${draft.customerNumber !== null ? `${draft.customerNumber} ` : ''}${draft.customerName || '(ohne Namen)'}`

  const pick = (customer: CustomerOption) => {
    setPicking(false)
    if (customer.id === draft.customerId) {
      return
    }
    onChange(
      {
        customerId: customer.id,
        customerName: customer.name,
        customerNumber: customer.number > 0 ? customer.number : null,
        // R-03: Rechnungsadresse des Kunden, sonst die Kundenadresse; Kontakt leer.
        invoiceAddressId: customer.invoiceAddressId ?? customer.addressId,
        invoiceContactId: null,
      },
      { customerChanged: true },
    )
  }

  return (
    <Section title="Debitor" level={3} className="min-w-0">
      <FormGrid as="fieldset" disabled={disabled} className="grid-cols-[12rem_minmax(0,1fr)] items-center">
        <Label htmlFor={id('customer')} required>
          Kunde
        </Label>
        <Field error={fieldError('customerId')}>
          <div className="flex items-center gap-2">
            <TextInput id={id('customer')} readOnly aria-required="true" invalid={fieldError('customerId') !== undefined} value={customerText} className="min-w-0 flex-1" />
            <Button
              size="sm"
              disabled={draft.customerId === null}
              onClick={() => draft.customerId !== null && onOpenCustomer(draft.customerId)}
              title="Kunde in der Maske «Kunde» öffnen"
              aria-label="Kunde öffnen"
            >
              …
            </Button>
            {!disabled && (
              <Button size="sm" icon="search" onClick={() => setPicking((current) => !current)} aria-expanded={picking} title="Anderen Kunden wählen">
                Kunden laden
              </Button>
            )}
          </div>
          {picking && !disabled && (
            <div className="mt-2">
              <OrderCustomerPicker inputId={id('customer-search')} label="Kunde suchen" onPick={pick} />
            </div>
          )}
        </Field>

        <Label htmlFor={id('customerNumber')}>Kunden-Nr.</Label>
        <TextInput id={id('customerNumber')} className="w-40" readOnly value={draft.customerNumber === null ? '' : String(draft.customerNumber)} />
      </FormGrid>

      <div className="mt-3">
        <OfferAddressBox
          id={id('address')}
          title="Rechnungsadresse"
          addressId={draft.invoiceAddressId}
          contactId={draft.invoiceContactId}
          disabled={disabled}
          hint={draft.invoiceAddressId === null ? 'Ohne Wahl gilt die Adresse des Kunden.' : undefined}
          onPick={(address) => onChange({ invoiceAddressId: address.id, invoiceContactId: null })}
          onClear={() => onChange({ invoiceAddressId: null, invoiceContactId: null })}
          onContactChange={(contactId) => onChange({ invoiceContactId: contactId })}
          error={fieldError('invoiceAddressId')}
        />
      </div>

      <Field label="Adresse (alternativ)" htmlFor={id('addressText')} layout="stacked" error={fieldError('addressText')} hint="Ersetzt im Druck die Rechnungsadresse, wenn er Text enthält." className="mt-3">
        <Textarea
          id={id('addressText')}
          rows={5}
          maxLength={invoiceLimits.addressText}
          disabled={disabled}
          value={draft.addressText}
          onChange={(event) => onChange({ addressText: event.target.value })}
        />
      </Field>
    </Section>
  )
}
