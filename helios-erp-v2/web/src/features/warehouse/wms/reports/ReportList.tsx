import { ListMessage, ScrollArea, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import type { WmsReportDefinition, WmsReportKind } from './wmsReportsApi'

// Linke Spalte der Maske «Lager-Auswertungen»: die 16 Auswertungen mit Nr. und Titel wie die Mappen (Entwurf 2.12).
// Eine Zeile wählt man mit Klick, Enter oder Leertaste.

export interface ReportListProps {
  definitions: readonly WmsReportDefinition[]
  selected: WmsReportKind | null
  loading: boolean
  onSelect: (kind: WmsReportKind) => void
}

export function ReportList({ definitions, selected, loading, onSelect }: ReportListProps) {
  return (
    <ScrollArea>
      <Table dense singleLine aria-label="Auswertungen">
        <TableHead>
          <tr>
            <Th className="w-14">Nr.</Th>
            <Th>Auswertung</Th>
          </tr>
        </TableHead>
        <tbody>
          {definitions.map((definition) => {
            const isSelected = definition.kind === selected
            return (
              <Tr
                key={definition.kind}
                selected={isSelected}
                focusable
                aria-selected={isSelected}
                onClick={() => onSelect(definition.kind)}
              >
                <Td className="tabular-nums">{definition.code}</Td>
                <Td>{definition.title}</Td>
              </Tr>
            )
          })}
        </tbody>
      </Table>
      {loading && <ListMessage loading>Lädt …</ListMessage>}
      {!loading && definitions.length === 0 && <ListMessage>Keine Auswertungen.</ListMessage>}
    </ScrollArea>
  )
}
