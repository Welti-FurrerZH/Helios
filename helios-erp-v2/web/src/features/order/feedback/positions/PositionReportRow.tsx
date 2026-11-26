import { type KeyboardEvent, memo } from 'react'
import { Badge, Checkbox, NumberInput, Td, Tr } from '../../../../components/ui'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import type { PositionReportRow as PositionRow } from '../feedbackApi'
import { dateText, formatMoney, formatQuantity } from '../feedbackFormat'
import { materialSuffix } from './positionReportMath'
import { type CellColumn, type RowEdit, type RowKind, rowLabel, tidyText, viewOf } from './positionRows'

// Eine Zeile der Tabelle im Reiter «Auftragsdetail». Sie wird nur neu dargestellt, wenn sich ihre eigenen
// Angaben ändern: Bei bis zu 2'000 Zeilen (RF-14) bleibt das Tippen in «Menge Amort.» und «Preis» flüssig.
// Tab geht wie im Original durch Häkchen, Menge Amort. und Preis; Enter übernimmt das Feld und geht in
// dieselbe Spalte der nächsten Zeile (Umschalt+Enter: der vorigen); Escape verwirft die Eingaben der Zeile.

interface Props {
  rowKey: string
  kind: RowKind
  row: PositionRow
  edit: RowEdit | undefined
  index: number
  /** Vorsilbe der `id` der Eingabefelder (`${cellPrefix}-q-3`). */
  cellPrefix: string
  selected: boolean
  readOnly: boolean
  /** Eingaben gesperrt: nur Lesen oder es wird gerade gespeichert. */
  disabled: boolean
  statusLabel: string
  onSelect: (key: string) => void
  onEdit: (key: string, kind: RowKind, change: RowEdit) => void
  /** Übernimmt die Eingabe eines Felds in einheitlicher Schreibweise. */
  onTidy: (key: string, column: CellColumn, text: string) => void
  onDiscard: (key: string) => void
}

/** `id` des Eingabefelds einer Zeile. */
export const positionCellId = (cellPrefix: string, column: CellColumn, index: number): string => `${cellPrefix}-${column}-${index}`

const numberHint = "Zahl von 0 bis 99'999'999.99 mit höchstens zwei Nachkommastellen"

export const PositionReportRow = memo(function PositionReportRow({ rowKey, kind, row, edit, index, cellPrefix, selected, readOnly, disabled, statusLabel, onSelect, onEdit, onTidy, onDiscard }: Props) {
  const view = viewOf(rowKey, kind, row, edit)
  const label = rowLabel(row)
  const invalid = view.quantity === null || view.unitPrice === null

  const focusCell = (column: CellColumn, target: number) => {
    const input = document.getElementById(positionCellId(cellPrefix, column, target))
    if (input instanceof HTMLInputElement) {
      input.focus()
      input.select()
    }
  }

  const onKeyDown = (column: CellColumn) => (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'Enter') {
      event.preventDefault()
      onTidy(rowKey, column, tidyText(view, column))
      focusCell(column, event.shiftKey ? index - 1 : index + 1)
    } else if (event.key === 'Escape' && edit !== undefined) {
      event.preventDefault()
      onDiscard(rowKey)
    }
  }

  const numberCell = (column: CellColumn, title: string) => {
    const value = column === 'q' ? view.quantity : view.unitPrice
    return (
      <Td numeric tone={value === null ? 'invalid' : undefined}>
        <NumberInput
          id={positionCellId(cellPrefix, column, index)}
          aria-label={`${title} ${label}`}
          className="w-20"
          invalid={value === null}
          title={readOnly ? 'Nur Lesen' : value === null ? numberHint : undefined}
          disabled={disabled}
          value={column === 'q' ? view.quantityText : view.priceText}
          onChange={(event) => onEdit(rowKey, kind, column === 'q' ? { quantity: event.target.value } : { price: event.target.value })}
          onBlur={() => onTidy(rowKey, column, tidyText(view, column))}
          onKeyDown={onKeyDown(column)}
        />
      </Td>
    )
  }

  return (
    <Tr plain selected={selected} tone={invalid ? 'invalid' : view.changed ? 'changed' : undefined} onClick={() => onSelect(rowKey)} onFocus={() => onSelect(rowKey)}>
      <Td>
        <Checkbox
          aria-label={`${label} speichern`}
          checked={view.checked}
          disabled={disabled || kind !== 'proposal'}
          title={
            readOnly
              ? 'Nur Lesen'
              : kind === 'saved'
                ? 'Gespeicherte Zeile; entfernt wird sie mit «Löschen».'
                : kind === 'added'
                  ? 'Neue Position; sie wird mit «Speichern» gespeichert.'
                  : 'Angehakte Zeilen werden gespeichert.'
          }
          onChange={(checked) => onEdit(rowKey, kind, { checked })}
        />
      </Td>
      <Td className="tabular-nums">{formatOrderNumber(row.orderNumber)}</Td>
      <Td className="tabular-nums">{row.taskNumber > 0 ? row.taskNumber : ''}</Td>
      <Td className="tabular-nums">{dateText(row.taskDateFrom)}</Td>
      <Td>
        <span className="flex items-center">
          <span className="truncate">
            <span className="tabular-nums">{row.itemNumber}</span> {row.itemName} {materialSuffix(row.groupTypeNumber)}
          </span>
          {kind === 'added' && (
            <Badge tone="info" className="ml-2">
              neu
            </Badge>
          )}
          {kind !== 'added' && view.changed && (
            <Badge tone="warning" className="ml-2">
              ungespeichert
            </Badge>
          )}
        </span>
      </Td>
      <Td numeric>{formatQuantity(row.quantity)}</Td>
      <Td numeric>{formatQuantity(row.deliveredQuantity)}</Td>
      {numberCell('q', 'Menge Amort.')}
      {numberCell('p', 'Preis')}
      <Td numeric>{view.amount === null ? '–' : formatMoney(view.amount)}</Td>
      <Td>{statusLabel}</Td>
    </Tr>
  )
})
