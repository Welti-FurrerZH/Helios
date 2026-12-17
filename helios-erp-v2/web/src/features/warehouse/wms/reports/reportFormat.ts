import { formatDate } from '../../../../lib/format'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { formatDossierNumber } from '../../../project/dossiers/dossierApi'
import { wmsClientLabel } from '../shared/wmsFormat'
import { wmsReportValueKinds, type WmsReportCell, type WmsReportClientOption, type WmsReportColumn } from './wmsReportsApi'

// Zellen der Tabelle «Lager-Auswertungen» als Text (reine Funktionen, ohne React; Tests in `tests/`). Zahlen mit
// Tausender-Trennzeichen, Datum «TT.MM.JJJJ». Dossier- und Auftragsnummern zeigt Helios überall in ihrer Schreibweise
// («226.11.04.003», «300-00001»). Der Server (OL) liefert sie in L12, L13 und L16 schon als Text in dieser Schreibweise,
// auch im Excel; der Text bleibt, wie er ist. Liefert eine Liste die Nummer als ganze Zahl, schreibt die Maske sie hier
// (Nachprüfung W6, Punkt 1; Abgleich W6).

const integerFormat = new Intl.NumberFormat('de-CH', { maximumFractionDigits: 0 })
const decimalFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

type ColumnLook = Pick<WmsReportColumn, 'key' | 'kind'>

/** Spalten mit Nummern statt Mengen (Schlüssel wie `WmsReportColumnKeys` auf dem Server) und ihre Schreibweise. */
const identifierFormats: ReadonlyMap<string, (value: number) => string> = new Map([
  ['dossierNumber', formatDossierNumber],
  ['orderNumber', formatOrderNumber],
])

/** Spalte mit Dossier- oder Auftragsnummer: links, in ihrer Schreibweise (wie die übrigen Listen von Helios). */
export const isIdentifierColumn = (column: ColumnLook): boolean => identifierFormats.has(column.key)

/** Spalte mit Mengen oder Beträgen: rechtsbündig. */
export const isNumericColumn = (column: ColumnLook): boolean =>
  !isIdentifierColumn(column) &&
  (column.kind === wmsReportValueKinds.integer || column.kind === wmsReportValueKinds.decimal || column.kind === wmsReportValueKinds.percent)

/** «JJJJ-MM-TTThh:mm…» als «TT.MM.JJJJ hh:mm» in Ortszeit. */
function formatDateTime(value: string): string {
  const moment = new Date(value)
  if (Number.isNaN(moment.getTime())) {
    return value
  }
  const pad = (part: number) => String(part).padStart(2, '0')
  return `${pad(moment.getDate())}.${pad(moment.getMonth() + 1)}.${moment.getFullYear()} ${pad(moment.getHours())}:${pad(moment.getMinutes())}`
}

/** Zelle als Text nach der Spalte. Text, den der Server für eine Zahl liefert (z. B. «–»), bleibt, wie er ist. */
export function formatReportCell(value: WmsReportCell, column: ColumnLook): string {
  if (value === null) {
    return ''
  }
  if (typeof value === 'boolean') {
    return value ? 'ja' : 'nein'
  }
  if (typeof value === 'number') {
    const identifier = identifierFormats.get(column.key)
    if (identifier !== undefined) {
      return identifier(value)
    }
    switch (column.kind) {
      case wmsReportValueKinds.integer:
        return integerFormat.format(value)
      case wmsReportValueKinds.percent:
        return `${decimalFormat.format(value)} %`
      case wmsReportValueKinds.decimal:
        return decimalFormat.format(value)
      default:
        return String(value)
    }
  }
  if (column.kind === wmsReportValueKinds.date) {
    return formatDate(value.slice(0, 10))
  }
  if (column.kind === wmsReportValueKinds.dateTime) {
    return formatDateTime(value)
  }
  return value
}

/** Einträge der Auswahl «Lagerkunde» aus der Route der Listen, beschriftet wie der Baustein `ClientFilter`. */
export function reportClientOptions(clients: readonly WmsReportClientOption[]): { id: string; label: string }[] {
  return clients.map((client) => ({ id: client.id, label: `${wmsClientLabel(client)}${client.isActive ? '' : ' (inaktiv)'}` }))
}
