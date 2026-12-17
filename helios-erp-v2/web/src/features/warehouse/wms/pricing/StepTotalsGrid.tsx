import type { JSX } from 'react'
import { Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { formatWmsMoney } from '../shared/wmsFormat'
import type { WmsLineType } from './priceModelApi'
import { cellPrice, groupKey, type PriceCell, priceKey, type StepDraft } from './priceModelDraft'

// Raster 3 «Summe» (Original `CTW/xsItemPriceModel.cs:301-325`, `:381`; WR-M29): je Auftragstyp die Summe
// der Preise der gewählten Zelle über die zugeordneten Schritte. Nur Anzeige.

export interface StepTotalsGridProps {
  lineTypes: WmsLineType[]
  steps: StepDraft[]
  groups: Record<string, string | null>
  prices: Record<string, string>
  selected: PriceCell | null
}

export function StepTotalsGrid({ lineTypes, steps, groups, prices, selected }: StepTotalsGridProps): JSX.Element {
  const totalOf = (lineTypeNumber: number): number => {
    if (selected === null) {
      return 0
    }
    let sum = 0
    for (const step of steps) {
      if (groups[groupKey(lineTypeNumber, step.key)] !== undefined) {
        sum += cellPrice(prices[priceKey(selected.categoryId, selected.distanceKey, step.key)]) ?? 0
      }
    }
    return Math.round(sum * 100) / 100
  }
  return (
    <Table dense singleLine className="w-max min-w-[24rem]">
      <TableHead>
        <tr>
          <Th className="min-w-56">Typ</Th>
          <Th numeric className="w-32">
            Summe
          </Th>
        </tr>
      </TableHead>
      <tbody>
        {lineTypes.map((type) => (
          <Tr key={type.number}>
            <Td>
              <span className="mr-1.5 inline-block w-6 text-xs text-ink-muted">{type.letter}</span>
              {type.name}
            </Td>
            <Td numeric>{selected === null ? '' : formatWmsMoney(totalOf(type.number))}</Td>
          </Tr>
        ))}
      </tbody>
    </Table>
  )
}
