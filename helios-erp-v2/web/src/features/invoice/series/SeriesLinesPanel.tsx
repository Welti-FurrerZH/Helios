import { useState } from 'react'
import {
  Bar,
  Button,
  Checkbox,
  Field,
  FormGrid,
  Label,
  ListMessage,
  NumberInput,
  ScrollArea,
  Select,
  TabBar,
  TabButton,
  Table,
  TableHead,
  Td,
  TextInput,
  Th,
  Tr,
} from '../../../components/ui'
import { RichTextEditor } from '../../../components/richtext/RichTextEditor'
import { formatOrderNumber } from '../../../lib/orderNumber'
import type { VatRateOnDate } from '../../finance/vat/vatApi'
import { factorKinds, formatAmount, parseDecimal, rentKinds, type SeriesInvoice, type SeriesLine } from './seriesApi'

// Gruppe «Rechnungsdetail» der Serienfakturierung (Original `InvoiceSeries.resolved.xml:914-1002`):
// Reiter «Liste» (Raster der Positionen) und «Position» (Felder der gewählten Position), darunter die
// Leiste mit «Hinzufügen» und dem Zähler. Änderbar sind nach R-83 Stunden/Periode, Menge, Preis,
// Rabatt und MwSt.; «Konto Nr.» ist gesperrt. Beträge rechnet der Server.

export type SeriesDetailTab = 'list' | 'position'

const kindText: Record<number, string> = {
  0: '',
  1: 'Verkauf',
  2: 'Dienstleistung',
  3: 'Miete',
  4: 'Gebühr',
  6: 'Pauschal national',
  7: 'Pauschal international',
  31: 'Lagermiete',
}

export interface SeriesLinesPanelProps {
  invoice: SeriesInvoice | null
  /** MwSt.-Codes mit dem am Rechnungsdatum gültigen Satz. */
  vatCodes: readonly VatRateOnDate[]
  tab: SeriesDetailTab
  onTabChange: (tab: SeriesDetailTab) => void
  selectedKey: string | null
  onSelect: (key: string) => void
  /** Betragsspalten in der Rechnungswährung statt in der Hauswährung. */
  foreignView: boolean
  onForeignViewChange: (foreign: boolean) => void
  /** Die Rechnung wird gerade neu gerechnet. */
  calculating: boolean
  disabled: boolean
  /** Änderung an einer Position; `recalculate` = die Beträge hängen davon ab. */
  onLineChange: (key: string, patch: Partial<SeriesLine>, recalculate: boolean) => void
  onAdd: () => void
}

export function SeriesLinesPanel(props: SeriesLinesPanelProps) {
  const { invoice, vatCodes, tab, onTabChange, selectedKey, onSelect, foreignView, onForeignViewChange, calculating, disabled, onLineChange, onAdd } = props
  const lines = invoice?.lines ?? []
  const editable = invoice !== null && invoice.isEditable && !disabled
  const foreign = foreignView && invoice !== null && invoice.isForeignCurrency
  const selected = lines.find((line) => line.key === selectedKey) ?? null
  const checkedCount = lines.filter((line) => line.isSelected).length
  const currency = invoice === null ? '' : foreign ? invoice.currencyIsoCode : ''

  return (
    <section aria-label="Rechnungsdetail" className="flex min-h-0 flex-1 flex-col">
      <TabBar title="Rechnungsdetail">
        <TabButton current={tab} tab="list" onSelect={onTabChange}>
          Liste
        </TabButton>
        <TabButton current={tab} tab="position" onSelect={onTabChange} disabled={selected === null} title={selected === null ? 'Zuerst eine Position wählen.' : undefined}>
          Position
        </TabButton>
      </TabBar>

      {tab === 'list' || selected === null ? (
        <ScrollArea>
          <Table dense className="min-w-[94rem] table-fixed">
            <TableHead>
              <tr>
                <Th className="w-10">
                  <span className="sr-only">Auf der Rechnung</span>
                </Th>
                <Th className="w-24">Auftr.-Nr.</Th>
                <Th className="w-28">Referenz</Th>
                <Th className="w-20">Konto Nr.</Th>
                <Th className="w-28">Typ</Th>
                <Th className="w-24" numeric>
                  Dokumentnr.
                </Th>
                <Th>Artikel</Th>
                <Th className="w-28" numeric>
                  Stunden/Periode
                </Th>
                <Th className="w-24" numeric>
                  Menge
                </Th>
                <Th className="w-28" numeric>
                  Preis{currency === '' ? '' : ` ${currency}`}
                </Th>
                <Th className="w-20" numeric>
                  Rabatt
                </Th>
                <Th className="w-40">MwSt.</Th>
                <Th className="w-28" numeric>
                  Nettobetrag
                </Th>
                <Th className="w-28" numeric>
                  Rabattbetrag
                </Th>
                <Th className="w-28" numeric>
                  MwSt.-Betrag
                </Th>
                <Th className="w-28" numeric>
                  Gesamtbetrag
                </Th>
              </tr>
            </TableHead>
            <tbody>
              {lines.map((line) => (
                <LineRow
                  key={line.key}
                  line={line}
                  vatCodes={vatCodes}
                  selected={line.key === selectedKey}
                  editable={editable}
                  foreign={foreign}
                  onSelect={() => onSelect(line.key)}
                  onChange={(patch, recalculate) => onLineChange(line.key, patch, recalculate)}
                />
              ))}
            </tbody>
          </Table>
          {invoice === null && <ListMessage dense>Keine Rechnung gewählt.</ListMessage>}
          {invoice !== null && lines.length === 0 && <ListMessage dense>Die Rechnung hat keine Position.</ListMessage>}
        </ScrollArea>
      ) : (
        <ScrollArea>
          <PositionForm
            line={selected}
            vatCodes={vatCodes}
            editable={editable}
            onChange={(patch, recalculate) => onLineChange(selected.key, patch, recalculate)}
          />
        </ScrollArea>
      )}

      <Bar position="bottom" className="flex-wrap">
        <Button size="sm" icon="plus" disabled={!editable} onClick={onAdd}>
          Hinzufügen
        </Button>
        <span>
          {checkedCount} von {lines.length} angekreuzt
        </span>
        {calculating && <span role="status">Rechnet …</span>}
        <Checkbox
          className="ml-auto"
          checked={foreign}
          disabled={invoice === null || !invoice.isForeignCurrency}
          title={invoice !== null && !invoice.isForeignCurrency ? 'Die Rechnung lautet auf die Hauswährung.' : undefined}
          onChange={onForeignViewChange}
        >
          Fremdwährung anzeigen{invoice !== null && invoice.isForeignCurrency ? ` (${invoice.currencyIsoCode})` : ''}
        </Checkbox>
      </Bar>
    </section>
  )
}

// ---- Zeile des Rasters --------------------------------------------------------------------------

interface LineRowProps {
  line: SeriesLine
  vatCodes: readonly VatRateOnDate[]
  selected: boolean
  editable: boolean
  foreign: boolean
  onSelect: () => void
  onChange: (patch: Partial<SeriesLine>, recalculate: boolean) => void
}

function LineRow({ line, vatCodes, selected, editable, foreign, onSelect, onChange }: LineRowProps) {
  const hasFactor = factorKinds.includes(line.kind)
  const name = `${line.itemNumber} ${line.itemName}`.trim()
  return (
    <Tr selected={selected} muted={!line.isSelected} onClick={onSelect}>
      <Td>
        <Checkbox fieldHeight aria-label={`Position «${name}» auf der Rechnung`} checked={line.isSelected} disabled={!editable} onChange={(checked) => onChange({ isSelected: checked }, true)} />
      </Td>
      <Td className="truncate">{formatOrderNumber(line.orderNumber)}</Td>
      <Td className="truncate">{line.orderReference}</Td>
      <Td className="truncate">{line.ledgerAccountNumber}</Td>
      <Td className="truncate">{kindText[line.kind] ?? ''}</Td>
      <Td numeric>{line.documentNumber === 0 ? '' : line.documentNumber}</Td>
      <Td className="truncate">
        {name}
        {line.hasReturns ? ' *' : ''}
      </Td>
      <Td numeric>
        <NumberCell key={line.factor} label={`Stunden/Periode, ${name}`} value={line.factor} disabled={!editable || !hasFactor} onCommit={(value) => onChange({ factor: value }, true)} />
      </Td>
      <Td numeric>
        <NumberCell key={line.quantity} label={`Menge, ${name}`} value={line.quantity} disabled={!editable} onCommit={(value) => onChange({ quantity: value }, true)} />
      </Td>
      <Td numeric>
        <NumberCell
          key={foreign ? line.unitPriceForeign : line.unitPrice}
          label={`Preis, ${name}`}
          value={foreign ? line.unitPriceForeign : line.unitPrice}
          disabled={!editable}
          min={0}
          onCommit={(value) => onChange(foreign ? { unitPriceForeign: value } : { unitPrice: value }, true)}
        />
      </Td>
      <Td numeric>
        <NumberCell
          key={line.discountPercent}
          label={`Rabatt, ${name}`}
          value={line.discountPercent}
          disabled={!editable || !line.isDiscountAllowed}
          min={0}
          max={100}
          onCommit={(value) => onChange({ discountPercent: value }, true)}
        />
      </Td>
      <Td>
        <VatSelect label={`MwSt., ${name}`} vatCodes={vatCodes} value={line.vatCodeId} disabled={!editable} onChange={(vatCodeId) => onChange({ vatCodeId }, true)} />
      </Td>
      <Td numeric>{formatAmount(foreign ? line.netAmountForeign : line.netAmount)}</Td>
      <Td numeric>{formatAmount(foreign ? line.discountAmountForeign : line.discountAmount)}</Td>
      <Td numeric>{formatAmount(foreign ? line.vatAmountForeign : line.vatAmount)}</Td>
      <Td numeric>{formatAmount(foreign ? line.grossAmountForeign : line.grossAmount)}</Td>
    </Tr>
  )
}

/**
 * Zahlenfeld einer Zelle: übernimmt die Eingabe beim Verlassen oder mit Enter, wenn sie eine gültige Zahl ist.
 * Der Aufrufer gibt den Wert als `key` mit: Liefert der Server nach dem Rechnen einen anderen Wert, entsteht das
 * Feld neu und zeigt ihn.
 */
function NumberCell(props: { label: string; value: number; disabled: boolean; min?: number; max?: number; onCommit: (value: number) => void }) {
  const { label, value, disabled, min, max, onCommit } = props
  const [text, setText] = useState(value.toFixed(2))
  const [invalid, setInvalid] = useState(false)

  const commit = () => {
    const parsed = parseDecimal(text)
    if (parsed === null || (min !== undefined && parsed < min) || (max !== undefined && parsed > max)) {
      setInvalid(true)
      return
    }
    setInvalid(false)
    const rounded = Math.round(parsed * 100) / 100
    if (rounded !== value) {
      onCommit(rounded)
    } else {
      setText(value.toFixed(2))
    }
  }

  return (
    <NumberInput
      aria-label={label}
      invalid={invalid}
      disabled={disabled}
      value={text}
      onClick={(event) => event.stopPropagation()}
      onChange={(event) => setText(event.target.value)}
      onBlur={commit}
      onKeyDown={(event) => {
        if (event.key === 'Enter') {
          event.preventDefault()
          commit()
        }
      }}
    />
  )
}

function VatSelect(props: { id?: string; label: string; vatCodes: readonly VatRateOnDate[]; value: string | null; disabled: boolean; onChange: (vatCodeId: string | null) => void }) {
  const { id, label, vatCodes, value, disabled, onChange } = props
  const known = value === null || vatCodes.some((code) => code.vatCodeId === value)
  return (
    <Select
      id={id}
      aria-label={id === undefined ? label : undefined}
      disabled={disabled}
      invalid={value === null}
      value={value ?? ''}
      onClick={(event) => event.stopPropagation()}
      onChange={(event) => onChange(event.target.value === '' ? null : event.target.value)}
    >
      <option value="">(kein Code)</option>
      {!known && value !== null && <option value={value}>(nicht mehr gültig)</option>}
      {vatCodes.map((code) => (
        <option key={code.vatCodeId} value={code.vatCodeId}>
          {code.name}
        </option>
      ))}
    </Select>
  )
}

// ---- Reiter «Position» --------------------------------------------------------------------------

function PositionForm(props: { line: SeriesLine; vatCodes: readonly VatRateOnDate[]; editable: boolean; onChange: (patch: Partial<SeriesLine>, recalculate: boolean) => void }) {
  const { line, vatCodes, editable, onChange } = props
  const isRent = rentKinds.includes(line.kind)
  return (
    <div className="@container p-4">
      <div className="grid gap-x-6 gap-y-3 @4xl:grid-cols-[26rem_1fr]">
        <FormGrid className="grid-cols-[8rem_1fr] items-center">
          <Label htmlFor="series-pos-order">Auftr.-Nr.</Label>
          <TextInput id="series-pos-order" className="w-40" readOnly value={formatOrderNumber(line.orderNumber)} />

          <Label htmlFor="series-pos-document">Dokumentnr.</Label>
          <TextInput id="series-pos-document" className="w-40" readOnly value={line.documentNumber === 0 ? '' : String(line.documentNumber)} />

          <Label htmlFor="series-pos-name">Name</Label>
          <TextInput
            id="series-pos-name"
            maxLength={500}
            readOnly={!line.isOverwritable || !editable}
            value={line.itemName}
            onChange={(event) => onChange({ itemName: event.target.value }, false)}
          />

          <Label htmlFor="series-pos-kind">Typ</Label>
          <TextInput id="series-pos-kind" className="w-56" readOnly value={kindText[line.kind] ?? ''} />

          <Label htmlFor="series-pos-account-no">Konto Nr.</Label>
          <TextInput id="series-pos-account-no" className="w-40" readOnly value={line.ledgerAccountNumber} />

          <Label htmlFor="series-pos-account">Konto</Label>
          <TextInput id="series-pos-account" readOnly value={line.ledgerAccountName} />

          <Label htmlFor="series-pos-vat" required>
            MwSt.
          </Label>
          <Field hint={line.vatRatePercent === null ? undefined : `Satz am Stichtag: ${line.vatRatePercent.toFixed(2)} %`}>
            <VatSelect id="series-pos-vat" label="MwSt." vatCodes={vatCodes} value={line.vatCodeId} disabled={!editable} onChange={(vatCodeId) => onChange({ vatCodeId }, true)} />
          </Field>

          {/* Datum und «Abschlussrechnung» nur bei Typ Miete (`XS:535-537`). */}
          <Label htmlFor="series-pos-from">Datum (Von)</Label>
          <TextInput
            id="series-pos-from"
            type="date"
            className="w-40"
            disabled={!editable || !isRent}
            value={line.dateFrom ?? ''}
            onChange={(event) => onChange({ dateFrom: event.target.value === '' ? null : event.target.value }, true)}
          />

          <Label htmlFor="series-pos-to">Datum (Bis)</Label>
          <TextInput
            id="series-pos-to"
            type="date"
            className="w-40"
            disabled={!editable || !isRent}
            value={line.dateTo ?? ''}
            onChange={(event) => onChange({ dateTo: event.target.value === '' ? null : event.target.value }, true)}
          />

          <span />
          <Checkbox fieldHeight checked={line.isFinalInvoice} disabled={!editable || !isRent} onChange={(checked) => onChange({ isFinalInvoice: checked }, false)}>
            Abschlussrechnung
          </Checkbox>
        </FormGrid>

        <div className="min-w-0">
          <Label strong>Textblock</Label>
          <RichTextEditor ariaLabel="Textblock" minHeightPx={220} disabled={!editable} value={line.textBlock} onChange={(value) => onChange({ textBlock: value }, false)} />
        </div>
      </div>
    </div>
  )
}
