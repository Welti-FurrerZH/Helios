import { useState } from 'react'
import { Banner, Button, Dialog, DialogActions, Field, FormGrid, Label, Select, TextInput } from '../../../components/ui'
import type { CustomerOption } from '../../customer/customers/customerApi'
import { customerLabel, OrderCustomerPicker } from '../../order/orders/OrderCustomerPicker'
import { useOfferDepartments } from '../../quotation/offers/OfferHeaderForm'
import { kindLabel, useInvoiceTypeValues } from './invoiceOptions'
import { invoiceKinds, invoiceTypeGroups, type InvoiceWithoutOrderInput } from './invoiceTypes'

// Dialog «Neue Rechnung erstellen (ohne Auftrag)» (Original `dlgNewInvoiceWithoutOrder`, XI:632-660,
// Weg W-6): «Bereich»* (nur Administratoren wählen frei, XI:198), «Sparte»*, «Kunde»*, «Rechnungsart»,
// «Datum (Valuta)» (gesperrt ohne «Valutadatum (Rechnung) mutierbar», R-77; Original
// xsInvoiceManager.cs:195-199, :371-377). «Ok» holt den Vorschlag des Servers; gespeichert wird erst
// mit «Speichern».

interface Props {
  /** Bereich des Benutzers; Vorgabe und für Nicht-Administratoren fest. */
  ownDepartmentId: string
  isAdministrator: boolean
  /** R-77: Das Valutadatum ist für diesen Benutzer änderbar (Kennzeichen der Firma oder des Benutzers). */
  canEditValueDate: boolean
  busy: boolean
  error: string | null
  onClose: () => void
  onCreate: (input: InvoiceWithoutOrderInput) => void
}

export function NewInvoiceDialog({ ownDepartmentId, isAdministrator, canEditValueDate, busy, error, onClose, onCreate }: Props) {
  const { departments } = useOfferDepartments()
  const kinds = useInvoiceTypeValues(invoiceTypeGroups.kind)
  const [departmentId, setDepartmentId] = useState(ownDepartmentId)
  const [branchId, setBranchId] = useState('')
  const [customer, setCustomer] = useState<CustomerOption | null>(null)
  const [kind, setKind] = useState<number>(invoiceKinds.invoice)
  const [valueDate, setValueDate] = useState('')
  const [problem, setProblem] = useState<string | null>(null)

  const department = departments.find((entry) => entry.id === departmentId)
  const branches = (department?.branches ?? []).filter((entry) => !entry.isDeleted)
  const kindChoices = kinds.filter((value) => !value.isDeleted).map((value) => value.number)
  const shownKinds = kindChoices.length > 0 ? kindChoices : [invoiceKinds.invoice, invoiceKinds.creditNote]

  const submit = () => {
    const missing = departmentId === '' ? 'Bitte den Bereich wählen.' : branchId === '' ? 'Bitte die Sparte wählen.' : customer === null ? 'Bitte den Kunden wählen.' : null
    setProblem(missing)
    if (missing !== null || customer === null) {
      return
    }
    onCreate({
      departmentId,
      branchId,
      customerId: customer.id,
      kind: kind === invoiceKinds.creditNote ? invoiceKinds.creditNote : invoiceKinds.invoice,
      // Ohne das Recht bestimmt der Server das Valutadatum (R-77).
      valueDate: !canEditValueDate || valueDate === '' ? null : valueDate,
    })
  }

  return (
    <Dialog title="Neue Rechnung erstellen (ohne Auftrag)" onClose={onClose} dismissible={!busy} size="md">
      <form
        noValidate
        className="flex flex-col gap-3.5"
        onSubmit={(event) => {
          event.preventDefault()
          submit()
        }}
      >
        {(problem ?? error) && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{problem ?? error}</p>
          </Banner>
        )}
        <FormGrid className="grid-cols-[8rem_minmax(0,1fr)] items-center">
          <Label htmlFor="invoice-new-department" required>
            Bereich
          </Label>
          <Select
            id="invoice-new-department"
            aria-required="true"
            // Bereich nur für Administratoren wählbar (XI:198).
            disabled={!isAdministrator && ownDepartmentId !== ''}
            value={departmentId}
            onChange={(event) => {
              setDepartmentId(event.target.value)
              setBranchId('')
            }}
          >
            <option value="">(bitte wählen)</option>
            {departments
              .filter((entry) => !entry.isDeleted || entry.id === departmentId)
              .map((entry) => (
                <option key={entry.id} value={entry.id}>
                  {entry.name}
                </option>
              ))}
          </Select>

          <Label htmlFor="invoice-new-branch" required>
            Sparte
          </Label>
          <Select id="invoice-new-branch" aria-required="true" disabled={department === undefined} value={branchId} onChange={(event) => setBranchId(event.target.value)}>
            <option value="">(bitte wählen)</option>
            {branches.map((entry) => (
              <option key={entry.id} value={entry.id}>
                {entry.name}
              </option>
            ))}
          </Select>

          <Label htmlFor="invoice-new-customer" required>
            Kunde
          </Label>
          <Field>
            {customer !== null ? (
              <div className="flex items-center gap-2">
                <TextInput id="invoice-new-customer" readOnly className="min-w-0 flex-1" value={customerLabel(customer)} />
                <Button size="sm" onClick={() => setCustomer(null)}>
                  Ändern
                </Button>
              </div>
            ) : (
              <OrderCustomerPicker inputId="invoice-new-customer" label="Kunde suchen" onPick={setCustomer} />
            )}
          </Field>

          <Label htmlFor="invoice-new-kind">Rechnungsart</Label>
          <Select id="invoice-new-kind" className="max-w-56" value={String(kind)} onChange={(event) => setKind(Number(event.target.value))}>
            {shownKinds.map((value) => (
              <option key={value} value={String(value)}>
                {kindLabel(kinds, value)}
              </option>
            ))}
          </Select>

          <Label htmlFor="invoice-new-valuedate">Datum (Valuta)</Label>
          <Field hint={canEditValueDate ? undefined : 'Das Valutadatum ist für diesen Benutzer nicht änderbar (R-77).'}>
            <TextInput id="invoice-new-valuedate" type="date" className="w-44" disabled={!canEditValueDate} value={canEditValueDate ? valueDate : ''} onChange={(event) => setValueDate(event.target.value)} />
          </Field>
        </FormGrid>
        <DialogActions>
          <Button onClick={onClose} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={busy}>
            {busy ? 'Lädt …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
