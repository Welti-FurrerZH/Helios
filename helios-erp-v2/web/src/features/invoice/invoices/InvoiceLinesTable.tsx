import { CellButton, Checkbox, ListMessage, NumberInput, Select, Table, TableHead, Td, Th, Tr } from '../../../components/ui'
import { formatOrderNumber } from '../../../lib/orderNumber'
import type { TypeValueItem } from '../../systemadmin/types/typesApi'
import { amountsOfLine, formatMoney, formatPercent, type InvoiceCalc, type LineDraft } from './invoiceDrafts'
import { lineKindLabel, useLedgerAccountOptions, useVatOptions, vatOptionLabel } from './invoiceOptions'
import type { InvoiceLineInput } from './invoiceTypes'

// Reiter «Details» → «Liste» (Original `dgrInvoiceDetail`, XI:1281-1302): eine Zeile je Position mit
// Ankreuzfeld, im Kopf «alle ankreuzen» (`columnheadercheckbox`). Alle Spalten in der Reihenfolge des
// Originals; änderbar in der Liste sind wie im Original «Konto Nr.» (Auswahl, XI:1284), Stunden/Periode,
// Menge, Preis, Rabatt und «MwSt.» (Auswahl des Codes, XI:1294). Je Währungsansicht steht eine
// Betragsgruppe (Entwurf 8.7); «Fremdwährung» schaltet Preis und Beträge um.
//
// Breiten (Table dense, feste Aufteilung): Kästchen 40, Auftr.-Nr. 84, Konto Nr. 96, Typ 96,
// Dokumentnr. 84, Std./Per. 72, Menge 72, Preis 96, Rabatt 72, MwSt. 128, Nettobetrag 96,
// Rabattbetrag 96, MwSt.-Betrag 96, Gesamtbetrag 104 = 1232 px, «Artikel» mindestens 224 px. Die Liste
// ist darum mindestens 91rem (1456 px) breit; schmaler (z. B. bei 1280 × 760, 960 px) rollt sie waagrecht.

export type LineNumberField = 'quantity' | 'factor' | 'price' | 'discountPercent'

interface Props {
  lines: readonly LineDraft[]
  calc: InvoiceCalc
  /** Ansicht «Fremdwährung»: Preis und Beträge in der Währung der Rechnung. */
  foreign: boolean
  /** Stichtag der MwSt.-Auswahl (Kopf der Rechnung). */
  vatDate: string
  selectedKey: string | null
  onSelect: (key: string) => void
  /** Doppelklick auf den Artikel: Unterreiter «Position». */
  onOpenPosition: (key: string) => void
  disabled: boolean
  onToggle: (key: string, checked: boolean) => void
  /** Kopf-Kästchen: alle Positionen an- bzw. abwählen. */
  onToggleAll: (checked: boolean) => void
  onNumberChange: (key: string, field: LineNumberField, text: string) => void
  /** «Konto Nr.» und «MwSt.» in der Liste. */
  onLineChange: (key: string, patch: Partial<InvoiceLineInput>) => void
  itemGroupTypes: readonly TypeValueItem[]
}

export function InvoiceLinesTable({ lines, calc, foreign, vatDate, selectedKey, onSelect, onOpenPosition, disabled, onToggle, onToggleAll, onNumberChange, onLineChange, itemGroupTypes }: Props) {
  const accounts = useLedgerAccountOptions()
  const vatOptions = useVatOptions(vatDate)
  const checkedCount = lines.filter((entry) => entry.checked).length
  const allChecked = lines.length > 0 && checkedCount === lines.length

  const chooseAccount = (key: string, accountId: string) => {
    const account = accounts.find((entry) => entry.id === accountId)
    onLineChange(key, { ledgerAccountId: accountId === '' ? null : accountId, ledgerAccountNumber: account?.accountNumber ?? '' })
  }

  return (
    <>
      <Table dense className="min-w-[91rem] table-fixed">
        <TableHead>
          <tr>
            <Th className="w-10">
              <Checkbox
                fieldHeight
                aria-label="Alle Positionen auf die Rechnung"
                title="Alle ankreuzen"
                checked={allChecked}
                indeterminate={checkedCount > 0 && !allChecked}
                disabled={disabled || lines.length === 0}
                onChange={(checked) => onToggleAll(checked)}
              />
            </Th>
            <Th className="w-[5.25rem]">Auftr.-Nr.</Th>
            <Th className="w-24">Konto Nr.</Th>
            <Th className="w-24">Typ</Th>
            <Th className="w-[5.25rem]">Dokumentnr.</Th>
            <Th>Artikel</Th>
            <Th className="w-[4.5rem]" numeric title="Stunden/Periode">
              Std./Per.
            </Th>
            <Th className="w-[4.5rem]" numeric>
              Menge
            </Th>
            <Th className="w-24" numeric>
              Preis
            </Th>
            <Th className="w-[4.5rem]" numeric>
              Rabatt
            </Th>
            <Th className="w-32">MwSt.</Th>
            <Th className="w-24" numeric>
              Nettobetrag
            </Th>
            <Th className="w-24" numeric>
              Rabattbetrag
            </Th>
            <Th className="w-24" numeric>
              MwSt.-Betrag
            </Th>
            <Th className="w-[6.5rem]" numeric>
              Gesamtbetrag
            </Th>
          </tr>
        </TableHead>
        <tbody>
          {lines.map((entry, index) => {
            const line = entry.line
            const result = calc.lines[entry.key]
            const amounts = entry.checked ? amountsOfLine(calc, entry.key, foreign) : null
            const isSelected = entry.key === selectedKey
            const label = `Position ${index + 1}${line.itemName !== '' ? ` «${line.itemName}»` : ''}`
            const missingRate = entry.checked && result !== undefined && line.vatCodeId !== null && result.vatRatePercent === null
            const accountKnown = line.ledgerAccountId === null || accounts.some((account) => account.id === line.ledgerAccountId)
            const vatKnown = line.vatCodeId === null || vatOptions.some((option) => option.vatCodeId === line.vatCodeId)
            const vatTitle = missingRate ? 'Kein MwSt.-Satz am Stichtag (R-43)' : result?.vatRatePercent !== undefined && result.vatRatePercent !== null ? `Satz am Stichtag: ${formatPercent(result.vatRatePercent)}` : undefined
            return (
              <Tr key={entry.key} selected={isSelected} muted={!entry.checked} tone={missingRate ? 'invalid' : undefined} onFocus={() => onSelect(entry.key)}>
                <Td>
                  <Checkbox fieldHeight aria-label={`${label} auf die Rechnung`} checked={entry.checked} disabled={disabled} onChange={(checked) => onToggle(entry.key, checked)} />
                </Td>
                <Td className="tabular-nums">
                  <span className="block truncate">{formatOrderNumber(line.orderNumber)}</span>
                </Td>
                <Td>
                  <Select aria-label={`Konto Nr., ${label}`} title={line.ledgerAccountId === null ? 'Konto des Artikels' : undefined} disabled={disabled} value={line.ledgerAccountId ?? ''} onChange={(event) => chooseAccount(entry.key, event.target.value)}>
                    <option value="">{line.ledgerAccountId === null && line.ledgerAccountNumber !== '' ? line.ledgerAccountNumber : '(Artikel)'}</option>
                    {!accountKnown && line.ledgerAccountId !== null && <option value={line.ledgerAccountId}>{line.ledgerAccountNumber || '(nicht in der Liste)'}</option>}
                    {accounts.map((account) => (
                      <option key={account.id} value={account.id}>
                        {account.accountNumber}
                      </option>
                    ))}
                  </Select>
                </Td>
                <Td>
                  <span className="block truncate">{lineKindLabel(itemGroupTypes, line.kind)}</span>
                </Td>
                <Td className="tabular-nums">
                  <span className="block truncate">{line.documentNumber > 0 ? line.documentNumber : ''}</span>
                </Td>
                <Td flush>
                  <CellButton selected={isSelected} onClick={() => onSelect(entry.key)} onDoubleClick={() => onOpenPosition(entry.key)} title={line.itemNumber !== '' ? `${line.itemNumber} ${line.itemName}` : line.itemName}>
                    {line.itemNumber !== '' && <span className="mr-1.5 text-ink-subtle tabular-nums">{line.itemNumber}</span>}
                    {line.itemName || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}
                  </CellButton>
                </Td>
                <Td>
                  <NumberInput aria-label={`Stunden/Periode, ${label}`} disabled={disabled} value={entry.factor} onChange={(event) => onNumberChange(entry.key, 'factor', event.target.value)} />
                </Td>
                <Td>
                  <NumberInput aria-label={`Menge, ${label}`} disabled={disabled} value={entry.quantity} onChange={(event) => onNumberChange(entry.key, 'quantity', event.target.value)} />
                </Td>
                <Td>
                  <NumberInput
                    aria-label={`Preis${foreign ? ' in Fremdwährung' : ''}, ${label}`}
                    disabled={disabled}
                    value={foreign ? entry.unitPriceForeign : entry.unitPrice}
                    onChange={(event) => onNumberChange(entry.key, 'price', event.target.value)}
                  />
                </Td>
                <Td>
                  <NumberInput
                    aria-label={`Rabatt in Prozent, ${label}`}
                    disabled={disabled}
                    title={line.isDiscountAllowed ? undefined : 'Der Artikel ist nicht rabattberechtigt.'}
                    value={entry.discountPercent}
                    onChange={(event) => onNumberChange(entry.key, 'discountPercent', event.target.value)}
                  />
                </Td>
                <Td>
                  <Select
                    aria-label={`MwSt., ${label}`}
                    title={vatTitle}
                    invalid={missingRate}
                    disabled={disabled}
                    value={line.vatCodeId ?? ''}
                    onChange={(event) => onLineChange(entry.key, { vatCodeId: event.target.value === '' ? null : event.target.value })}
                  >
                    <option value="">(bitte wählen)</option>
                    {!vatKnown && line.vatCodeId !== null && <option value={line.vatCodeId}>{result?.vatKey || '(nicht in der Liste)'}</option>}
                    {vatOptions.map((option) => (
                      <option key={option.vatCodeId} value={option.vatCodeId}>
                        {vatOptionLabel(option)}
                      </option>
                    ))}
                  </Select>
                </Td>
                <Td numeric>{amounts === null ? '' : formatMoney(amounts.net)}</Td>
                <Td numeric>{amounts === null ? '' : formatMoney(amounts.discount)}</Td>
                <Td numeric>{amounts === null ? '' : formatMoney(amounts.vat)}</Td>
                <Td numeric className="font-medium">
                  {amounts === null ? '' : formatMoney(amounts.gross)}
                </Td>
              </Tr>
            )
          })}
        </tbody>
      </Table>
      {lines.length === 0 && <ListMessage dense>Keine Positionen. Eine Etappe in der Liste «Auftrag» ankreuzen oder mit «Hinzufügen» eine Position erfassen.</ListMessage>}
    </>
  )
}
