import { todayIso } from '../../../../lib/format'
import { parseOrderNumber } from '../../../order/feedback/feedbackFormat'
import type { ReportFilterForm } from './ReportFilterBar'
import {
  wmsReportFilterFields,
  wmsSerialOrderFilters,
  wmsStockHistoryReportKind,
  type WmsReportDefinition,
  type WmsReportFilter,
  type WmsReportKind,
} from './wmsReportsApi'

// Letzte Auswahl je Auswertung im Browser (Entwurf 5.9, Annahme): gewählte Auswertung und die Filterzeile je
// Auswertung, je Firma und Benutzer. Gemerkt werden nur Ids, Daten und Zahlen; ob es den Lagerkunden noch gibt,
// zeigt die Auswahl selbst («(nicht in der Liste)»).

export interface ReportSelections {
  kind: number | null
  forms: Record<string, ReportFilterForm>
}

const storagePrefix = 'helios.wms.reports'

export const selectionsKey = (companyId: string | undefined, userName: string | undefined) => `${storagePrefix}.${companyId ?? '-'}.${userName ?? '-'}`

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value)

const text = (value: unknown, fallback: string) => (typeof value === 'string' ? value : fallback)

function readForm(value: unknown, fallback: ReportFilterForm): ReportFilterForm {
  if (!isRecord(value)) {
    return fallback
  }
  const serialOrder = typeof value.serialOrder === 'number' && Object.values(wmsSerialOrderFilters).includes(value.serialOrder as 1 | 2 | 3) ? value.serialOrder : fallback.serialOrder
  return {
    clientId: typeof value.clientId === 'string' && value.clientId !== '' ? value.clientId : null,
    date: text(value.date, fallback.date),
    from: text(value.from, fallback.from),
    to: text(value.to, fallback.to),
    orderNumber: text(value.orderNumber, ''),
    serialOrder,
    distanceId: typeof value.distanceId === 'string' && value.distanceId !== '' ? value.distanceId : null,
  }
}

export function loadSelections(key: string): ReportSelections {
  try {
    const stored: unknown = JSON.parse(window.localStorage.getItem(key) ?? 'null')
    if (!isRecord(stored)) {
      return { kind: null, forms: {} }
    }
    const forms: Record<string, ReportFilterForm> = {}
    if (isRecord(stored.forms)) {
      for (const [kind, form] of Object.entries(stored.forms)) {
        forms[kind] = readForm(form, defaultForm(null, Number(kind)))
      }
    }
    return { kind: typeof stored.kind === 'number' ? stored.kind : null, forms }
  } catch {
    return { kind: null, forms: {} }
  }
}

export function storeSelections(key: string, selections: ReportSelections): void {
  try {
    window.localStorage.setItem(key, JSON.stringify(selections))
  } catch {
    // Ohne Speicher im Browser gilt die Auswahl bis zum Schliessen der Maske.
  }
}

/** Längste Eingabe der Auftrags-Nr. («9999-99999» und Leerzeichen um den Bindestrich). */
export const orderNumberMaxLength = 12

/** Erster Tag des laufenden Monats als «JJJJ-MM-TT». */
function monthStart(today: string): string {
  return `${today.slice(0, 8)}01`
}

/** Vortag eines Datums «JJJJ-MM-TT» (über Monats- und Jahresgrenzen); unlesbar bleibt der Wert, wie er ist. */
export function previousDay(iso: string): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso)
  if (match === null) {
    return iso
  }
  return new Date(Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3]) - 1)).toISOString().slice(0, 10)
}

/**
 * Vorgabe der Filterzeile: Stichtag heute, Zeitraum vom Monatsersten bis heute, alle Seriennummern. L04 liest den Lauf
 * der Bestandshistorie, den erst der Nachtlauf schreibt; vor ihm gäbe es für heute nie einen Lauf, darum dort gestern.
 */
export function defaultForm(clientId: string | null, kind: WmsReportKind | null = null): ReportFilterForm {
  const today = todayIso()
  const date = kind === wmsStockHistoryReportKind ? previousDay(today) : today
  return { clientId, date, from: monthStart(today), to: today, orderNumber: '', serialOrder: wmsSerialOrderFilters.all, distanceId: null }
}

/**
 * Filter für den Server aus der Filterzeile – nur die Felder der Auswertung – oder die Gründe, warum sie so nicht
 * geht (WR-M80; der Server prüft dasselbe noch einmal).
 */
export function toFilter(definition: WmsReportDefinition, form: ReportFilterForm): { filter: WmsReportFilter; problems: string[] } {
  const has = (field: number) => definition.filters.includes(field)
  const problems: string[] = []
  const today = todayIso()

  const allClients = has(wmsReportFilterFields.allClients) && form.clientId === null
  if (has(wmsReportFilterFields.client) && form.clientId === null && !allClients) {
    problems.push('Bitte einen Lagerkunden wählen.')
  }

  const date = has(wmsReportFilterFields.date) ? form.date : ''
  if (has(wmsReportFilterFields.date)) {
    if (date === '') {
      problems.push('Bitte einen Stichtag eingeben.')
    } else if (date > today) {
      problems.push('Der Stichtag darf nicht nach heute liegen.')
    }
  }

  const withPeriod = has(wmsReportFilterFields.period)
  if (withPeriod) {
    if (form.from === '' || form.to === '') {
      problems.push('Bitte den Zeitraum «von» und «bis» eingeben.')
    } else if (form.from > form.to) {
      problems.push('«von» darf nicht nach «bis» liegen.')
    }
  }

  // Auftrags-Nr. wie überall in Helios: «300-00001», «300-1» oder «30000001».
  let orderNumber: number | null = null
  if (has(wmsReportFilterFields.orderNumber)) {
    const parsed = parseOrderNumber(form.orderNumber)
    if (parsed.valid) {
      orderNumber = parsed.value
    } else {
      problems.push('Die Auftrags-Nr. ist keine gültige Nummer (z. B. «300-00001»).')
    }
  }

  return {
    filter: {
      clientId: has(wmsReportFilterFields.client) && !allClients ? form.clientId : null,
      allClients,
      date: date === '' ? null : date,
      from: withPeriod && form.from !== '' ? form.from : null,
      to: withPeriod && form.to !== '' ? form.to : null,
      orderNumber,
      serialOrder: has(wmsReportFilterFields.serialOrderFilter) ? form.serialOrder : null,
      distanceId: has(wmsReportFilterFields.distance) ? form.distanceId : null,
    },
    problems,
  }
}
