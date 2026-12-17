import type { JSX } from 'react'
import { Checkbox, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { formatWmsMoney } from '../shared/wmsFormat'
import type { WmsLineType } from './priceModelApi'
import { cellPrice, groupKey, type PriceCell, priceKey, type StepDraft } from './priceModelDraft'

// Raster 2 «Schritte je Auftragstyp» (Original Pivot «Typ» über «Beschreibung, Preis», Wert «isFilled»,
// `CTW/xsItemPriceModel.cs:273-300`, `:358-380`; WR-M29): Zeilen die Auftragstypen, Spalten die Schritte
// mit dem Preis der gewählten Zelle; das Häkchen ordnet den Schritt dem Auftragstyp zu. Die Zuordnung gilt
// für den Lagerkunden, nicht je Zelle (Tabelle `tblItemPriceModelStepsGroup` wie im Original).

export interface StepAssignmentGridProps {
  lineTypes: WmsLineType[]
  steps: StepDraft[]
  groups: Record<string, string | null>
  prices: Record<string, string>
  selected: PriceCell | null
  disabled: boolean
  onToggle: (lineTypeNumber: number, stepKey: string, on: boolean) => void
}

export function StepAssignmentGrid({ lineTypes, steps, groups, prices, selected, disabled, onToggle }: StepAssignmentGridProps): JSX.Element {
  const priceOf = (step: StepDraft) => {
    if (selected === null) {
      return ''
    }
    const value = cellPrice(prices[priceKey(selected.categoryId, selected.distanceKey, step.key)])
    return value === null || value === undefined ? '–' : formatWmsMoney(value)
  }
  return (
    <Table dense singleLine className="w-max min-w-full">
      <TableHead>
        <tr>
          <Th rowSpan={2} className="sticky left-0 z-[1] min-w-56 bg-surface-muted align-bottom">
            Typ
          </Th>
          {steps.map((step) => (
            <Th key={step.key} className="border-l border-line text-center">
              {step.description}
            </Th>
          ))}
        </tr>
        <tr>
          {steps.map((step) => (
            <Th key={step.key} numeric className="border-l border-line font-normal text-ink-muted">
              {priceOf(step)}
            </Th>
          ))}
        </tr>
      </TableHead>
      <tbody>
        {lineTypes.map((type) => (
          <Tr key={type.number}>
            <Td className="sticky left-0 z-[1] bg-surface">
              <span className="mr-1.5 inline-block w-6 text-xs text-ink-muted">{type.letter}</span>
              {type.name}
            </Td>
            {steps.map((step) => {
              const on = groups[groupKey(type.number, step.key)] !== undefined
              return (
                <Td key={step.key} className="border-l border-line text-center">
                  <Checkbox
                    aria-label={`${step.description} für ${type.name}`}
                    className="justify-center"
                    checked={on}
                    disabled={disabled}
                    onChange={(checked) => onToggle(type.number, step.key, checked)}
                  />
                </Td>
              )
            })}
          </Tr>
        ))}
      </tbody>
    </Table>
  )
}
