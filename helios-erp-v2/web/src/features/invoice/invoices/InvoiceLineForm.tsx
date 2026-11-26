import { RichTextEditor } from '../../../components/richtext/RichTextEditor'
import { Checkbox, Field, FieldHint, FormGrid, Label, LinkButton, ListMessage, Select, TextInput } from '../../../components/ui'
import { formatOrderNumber } from '../../../lib/orderNumber'
import type { TypeValueItem } from '../../systemadmin/types/typesApi'
import { formatPercent, type InvoiceCalc, isRentKind, type LineDraft } from './invoiceDrafts'
import { lineKindLabel, useLedgerAccountOptions, useVatOptions, vatOptionLabel } from './invoiceOptions'
import { invoiceLimits, type InvoiceLineInput } from './invoiceTypes'

// Reiter «Details» → «Position» (Original `tbpDetailsPosition`, XI:1305-1360): die gewählte Position.
// Links «Auftr.-Nr.», «Dokumentnr.», «Name» (nur bei überschreibbarem Artikel änderbar), «Typ»,
// «Konto Nr.», «Konto», «MwSt.», «Datum (Von)», «Datum (Bis)» und «Abschlussrechnung» (stehen immer
// da, änderbar nur bei Miete, XI:535-537); rechts der «Textblock» als formatierter Text. Ab 760 px Breite
// stehen beide Teile nebeneinander (links 26rem), sonst untereinander.

const id = (key: string) => `invoice-line-${key}`

interface Props {
  entry: LineDraft | undefined
  calc: InvoiceCalc
  disabled: boolean
  /** Stichtag der MwSt.-Auswahl. */
  vatDate: string
  itemGroupTypes: readonly TypeValueItem[]
  onChange: (key: string, patch: Partial<InvoiceLineInput>) => void
  onOpenOrder: (orderId: string) => void
}

export function InvoiceLineForm({ entry, calc, disabled, vatDate, itemGroupTypes, onChange, onOpenOrder }: Props) {
  const accounts = useLedgerAccountOptions()
  const vatOptions = useVatOptions(vatDate)

  if (entry === undefined) {
    return <ListMessage>Keine Position gewählt. In der «Liste» eine Position wählen.</ListMessage>
  }
  const line = entry.line
  const result = calc.lines[entry.key]
  const set = (patch: Partial<InvoiceLineInput>) => onChange(entry.key, patch)
  const accountKnown = line.ledgerAccountId === null || accounts.some((account) => account.id === line.ledgerAccountId)
  const vatKnown = line.vatCodeId === null || vatOptions.some((option) => option.vatCodeId === line.vatCodeId)
  const rent = isRentKind(line.kind)

  const chooseAccount = (accountId: string) => {
    const account = accounts.find((entryAccount) => entryAccount.id === accountId)
    set({ ledgerAccountId: accountId === '' ? null : accountId, ledgerAccountNumber: account?.accountNumber ?? '' })
  }

  return (
    <div className="@container">
      <div className="grid gap-x-6 gap-y-4 @[760px]:grid-cols-[26rem_minmax(0,1fr)]">
        <FormGrid as="fieldset" disabled={disabled} className="grid-cols-[8rem_minmax(0,1fr)] content-start items-center">
          <Label htmlFor={id('order')}>Auftr.-Nr.</Label>
          <div className="flex items-center gap-2">
            <TextInput id={id('order')} readOnly className="w-32" value={formatOrderNumber(line.orderNumber)} />
            {line.orderId !== null && (
              <LinkButton onClick={() => line.orderId !== null && onOpenOrder(line.orderId)} title="Auftrag in der Maske «Auftrag» öffnen">
                zum Auftrag
              </LinkButton>
            )}
          </div>

          <Label htmlFor={id('document')}>Dokumentnr.</Label>
          <TextInput id={id('document')} readOnly className="w-32" value={line.documentNumber > 0 ? String(line.documentNumber) : ''} />

          <Label htmlFor={id('name')}>Name</Label>
          <Field hint={line.isOverwritable ? undefined : 'Nur bei überschreibbarem Artikel änderbar.'}>
            <TextInput
              id={id('name')}
              readOnly={!line.isOverwritable}
              maxLength={invoiceLimits.itemName}
              value={line.itemName}
              onChange={(event) => set({ itemName: event.target.value })}
            />
          </Field>

          <Label htmlFor={id('kind')}>Typ</Label>
          <TextInput id={id('kind')} readOnly value={lineKindLabel(itemGroupTypes, line.kind)} />

          <Label htmlFor={id('accountNumber')}>Konto Nr.</Label>
          <Select id={id('accountNumber')} value={line.ledgerAccountId ?? ''} onChange={(event) => chooseAccount(event.target.value)}>
            <option value="">{line.ledgerAccountId === null && line.ledgerAccountNumber !== '' ? line.ledgerAccountNumber : '(Konto des Artikels)'}</option>
            {!accountKnown && line.ledgerAccountId !== null && <option value={line.ledgerAccountId}>{line.ledgerAccountNumber || '(nicht in der Liste)'}</option>}
            {accounts.map((account) => (
              <option key={account.id} value={account.id}>
                {account.accountNumber}
              </option>
            ))}
          </Select>

          <Label htmlFor={id('account')}>Konto</Label>
          <Select id={id('account')} value={line.ledgerAccountId ?? ''} onChange={(event) => chooseAccount(event.target.value)}>
            <option value="">{result?.ledgerAccountName || '(Konto des Artikels)'}</option>
            {!accountKnown && line.ledgerAccountId !== null && <option value={line.ledgerAccountId}>{result?.ledgerAccountName || '(nicht in der Liste)'}</option>}
            {accounts.map((account) => (
              <option key={account.id} value={account.id}>
                {account.description || account.accountNumber}
              </option>
            ))}
          </Select>

          <Label htmlFor={id('vat')} required>
            MwSt.
          </Label>
          <Field
            hint={
              entry.checked && result !== undefined && line.vatCodeId !== null && result.vatRatePercent === null
                ? undefined
                : result?.vatRatePercent !== undefined && result.vatRatePercent !== null
                  ? `Satz am Stichtag: ${formatPercent(result.vatRatePercent)}`
                  : undefined
            }
            error={entry.checked && result !== undefined && line.vatCodeId !== null && result.vatRatePercent === null ? 'Am Stichtag gilt kein Satz; abschliessen ist so nicht möglich (R-43).' : undefined}
          >
            <Select id={id('vat')} aria-required="true" value={line.vatCodeId ?? ''} onChange={(event) => set({ vatCodeId: event.target.value === '' ? null : event.target.value })}>
              <option value="">(bitte wählen)</option>
              {!vatKnown && line.vatCodeId !== null && <option value={line.vatCodeId}>(nicht in der Liste)</option>}
              {vatOptions.map((option) => (
                <option key={option.vatCodeId} value={option.vatCodeId}>
                  {vatOptionLabel(option)}
                </option>
              ))}
            </Select>
          </Field>

          {/* Wie im Original immer da (grdPosition Zeilen 10-12); änderbar nur bei Typ Miete (XI:535-537). */}
          <Label htmlFor={id('dateFrom')}>Datum (Von)</Label>
          <TextInput
            id={id('dateFrom')}
            type="date"
            disabled={!rent}
            title={rent ? undefined : 'Nur bei Typ Miete'}
            value={line.dateFrom ?? ''}
            onChange={(event) => set({ dateFrom: event.target.value === '' ? null : event.target.value })}
          />

          <Label htmlFor={id('dateTo')}>Datum (Bis)</Label>
          <TextInput
            id={id('dateTo')}
            type="date"
            disabled={!rent}
            title={rent ? undefined : 'Nur bei Typ Miete'}
            value={line.dateTo ?? ''}
            onChange={(event) => set({ dateTo: event.target.value === '' ? null : event.target.value })}
          />

          <span />
          <Checkbox fieldHeight disabled={!rent} title={rent ? undefined : 'Nur bei Typ Miete'} checked={line.isFinalInvoice} onChange={(checked) => set({ isFinalInvoice: checked })}>
            Abschlussrechnung
          </Checkbox>
          {!entry.checked && (
            <>
              <span />
              <FieldHint tone="warning">Nicht angekreuzt: Die Position wird nicht gerechnet und nicht gespeichert.</FieldHint>
            </>
          )}
        </FormGrid>

        <div className="min-w-0">
          <Label htmlFor={id('textBlock')} stacked>
            Textblock
          </Label>
          <RichTextEditor
            key={entry.key}
            id={id('textBlock')}
            ariaLabel="Textblock der Position"
            value={line.textBlock}
            disabled={disabled}
            minHeightPx={220}
            onChange={(value) => set({ textBlock: value })}
          />
        </div>
      </div>
    </div>
  )
}
