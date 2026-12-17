import { Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { formatReportCell, isIdentifierColumn, isNumericColumn } from './reportFormat'
import type { WmsReportCell, WmsReportColumn } from './wmsReportsApi'

// Tabelle einer Auswertung (Entwurf 2.12, 8.7): eine Zeile je Eintrag (`Table singleLine`), Spaltenköpfe und Breiten
// vom Server, Zahlen rechtsbündig, Datum «TT.MM.JJJJ», Dossier- und Auftragsnummern in ihrer Schreibweise
// (`reportFormat.ts`), Summenzeile, wo die Mappe eine hat. Breite Listen (L01 mit einer Spalte je Prozessschritt)
// rollen waagrecht.

/** Nummern links mit gleich breiten Ziffern, wie in den übrigen Listen von Helios. */
const cellClass = (column: WmsReportColumn) => (isIdentifierColumn(column) ? 'tabular-nums' : undefined)

/** Breite einer Spalte aus der Zeichenzahl der Definition (mit Innenabstand), mindestens vier Zeichen. */
const widthOf = (column: WmsReportColumn) => `calc(${Math.max(4, column.widthChars)}ch + 1rem)`

export interface ReportTableProps {
  columns: readonly WmsReportColumn[]
  rows: readonly (readonly WmsReportCell[])[]
  totals: readonly WmsReportCell[] | null
  /** Nummer der ersten Zeile der Seite (ab 0), für den Schlüssel der Zeilen. */
  offset: number
}

export function ReportTable({ columns, rows, totals, offset }: ReportTableProps) {
  const minWidth = `calc(${columns.reduce((sum, column) => sum + Math.max(4, column.widthChars), 0)}ch + ${columns.length}rem)`
  return (
    <Table dense singleLine style={{ minWidth }}>
      <TableHead>
        <tr>
          {columns.map((column) => (
            <Th key={column.key} numeric={isNumericColumn(column)} style={{ width: widthOf(column) }}>
              {column.header}
            </Th>
          ))}
        </tr>
      </TableHead>
      <tbody>
        {rows.map((row, index) => (
          <Tr key={offset + index} plain>
            {columns.map((column, cell) => (
              <Td key={column.key} numeric={isNumericColumn(column)} className={cellClass(column)}>
                {formatReportCell(row[cell] ?? null, column)}
              </Td>
            ))}
          </Tr>
        ))}
      </tbody>
      {totals !== null && rows.length > 0 && (
        <tfoot>
          <Tr plain className="border-t border-line-strong bg-surface-muted font-semibold">
            {columns.map((column, cell) => (
              <Td key={column.key} numeric={isNumericColumn(column)} className={cellClass(column)}>
                {cell === 0 && (totals[0] ?? null) === null ? 'Total' : formatReportCell(totals[cell] ?? null, column)}
              </Td>
            ))}
          </Tr>
        </tfoot>
      )}
    </Table>
  )
}
