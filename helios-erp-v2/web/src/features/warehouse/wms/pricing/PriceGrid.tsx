import type { JSX } from 'react'
import { NumberInput, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { formatWmsQuantity } from '../shared/wmsFormat'
import type { WmsLineType, WmsPriceCategory } from './priceModelApi'
import { cellPrice, type DistanceDraft, type PriceCell, priceKey, type StepDraft } from './priceModelDraft'

// Raster 1 «Preise» (Original Pivot «Kategorie × Distanz» über «Prozessschritt», `CTW/xsItemPriceModel.cs:244-272`;
// WR-M26 bis WR-M28): zweizeiliger Kopf (Kategorie, darunter ihre Distanzen), Zeilen die Schritte, Zellen
// Zahlenfelder `w-20`. Doppelklick auf eine Distanz öffnet «Distanz ändern», auf einen Schritt «Schritt
// ändern». Ein Klick in eine Zelle wählt Kategorie und Distanz für die Raster darunter.

export interface PriceGridProps {
  categories: WmsPriceCategory[]
  distances: DistanceDraft[]
  steps: StepDraft[]
  lineTypes: WmsLineType[]
  prices: Record<string, string>
  defaultDistanceId: string | null
  selected: PriceCell | null
  disabled: boolean
  onSelect: (cell: PriceCell) => void
  onPrice: (key: string, text: string) => void
  onEditDistance: (distance: DistanceDraft) => void
  onEditStep: (step: StepDraft) => void
}

export function PriceGrid({
  categories,
  distances,
  steps,
  lineTypes,
  prices,
  defaultDistanceId,
  selected,
  disabled,
  onSelect,
  onPrice,
  onEditDistance,
  onEditStep,
}: PriceGridProps): JSX.Element {
  const typeOf = (number: number) => lineTypes.find((type) => type.number === number)
  return (
    <Table dense singleLine className="w-max min-w-full">
      <TableHead>
        <tr>
          <Th rowSpan={2} className="sticky left-0 z-[1] min-w-56 bg-surface-muted align-bottom">
            Prozessschritt
          </Th>
          {categories.map((category) => (
            <Th key={category.id} colSpan={Math.max(1, distances.length)} className="border-l border-line text-center" title={`Kategorie ${category.number}`}>
              {category.name || category.number}
            </Th>
          ))}
        </tr>
        <tr>
          {categories.map((category) =>
            distances.length === 0 ? (
              <Th key={`${category.id}-none`} className="border-l border-line font-normal text-ink-subtle">
                (keine Distanz)
              </Th>
            ) : (
              distances.map((distance, index) => {
                const isSelected = selected?.categoryId === category.id && selected.distanceKey === distance.key
                return (
                  <Th
                    key={`${category.id}-${distance.key}`}
                    className={`cursor-pointer font-normal ${index === 0 ? 'border-l border-line' : ''} ${isSelected ? 'bg-brand-50 text-brand-800' : ''}`}
                    title={`${formatWmsQuantity(distance.kmFrom)}–${formatWmsQuantity(distance.kmTo)} km${distance.showInPortal ? ' · im Portal' : ''}${distance.id !== null && distance.id === defaultDistanceId ? ' · Vorgabe-Distanz des Lagerkunden' : ''}${disabled ? '' : ' · Doppelklick: ändern oder löschen'}`}
                    onDoubleClick={() => !disabled && onEditDistance(distance)}
                  >
                    {distance.description}
                    {distance.id !== null && distance.id === defaultDistanceId && <span aria-label="Vorgabe"> *</span>}
                  </Th>
                )
              })
            ),
          )}
        </tr>
      </TableHead>
      <tbody>
        {steps.map((step) => {
          const type = typeOf(step.lineTypeNumber)
          return (
            <Tr key={step.key}>
              <Td
                className="sticky left-0 z-[1] cursor-pointer bg-surface"
                title={`${type !== undefined ? `Auftragstyp ${type.letter} – ${type.name}` : `Auftragstyp ${step.lineTypeNumber}`}${disabled ? '' : ' · Doppelklick: umbenennen oder löschen'}`}
                onDoubleClick={() => !disabled && onEditStep(step)}
              >
                <span className="mr-1.5 inline-block w-6 text-xs text-ink-muted">{type?.letter ?? step.lineTypeNumber}</span>
                {step.description}
              </Td>
              {categories.map((category) =>
                distances.map((distance, index) => {
                  const key = priceKey(category.id, distance.key, step.key)
                  const text = prices[key] ?? ''
                  const isSelected = selected?.categoryId === category.id && selected.distanceKey === distance.key
                  return (
                    <Td key={key} flush className={`px-1 py-0.5 ${index === 0 ? 'border-l border-line' : ''} ${isSelected ? 'bg-brand-50' : ''}`}>
                      <NumberInput
                        className="h-7 w-20"
                        aria-label={`Preis ${step.description}, ${category.name}, ${distance.description}`}
                        readOnly={disabled}
                        invalid={cellPrice(text) === undefined}
                        value={text}
                        onFocus={() => onSelect({ categoryId: category.id, distanceKey: distance.key })}
                        onChange={(event) => onPrice(key, event.target.value)}
                      />
                    </Td>
                  )
                }),
              )}
            </Tr>
          )
        })}
      </tbody>
    </Table>
  )
}
