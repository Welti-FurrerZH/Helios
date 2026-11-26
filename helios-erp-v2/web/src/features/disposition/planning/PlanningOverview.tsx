import { useMemo } from 'react'
import { Badge, Bar, cx, ListMessage, SectionTitle } from '../../../components/ui'
import type { PlanningColumn, PlanningDayParts, PlanningFunctionRow } from '../api/planningApi'
import { dayParts, formatDayLong, formatQuantity, isWeekend, overviewColumnClass } from './planningModel'

// Reiter «weitere Angaben»: «Ressourcen-Übersicht». Zeile je Tag, Spalten Personen, die Funktionen mit
// Bedarf im Zeitraum und Fahrzeuge, jede mit den vier Tagesabschnitten Nacht, Morgen, Nachmittag,
// Abend (Original: xsPlanningManager.cs:1423-1535). Die Zahl ist der summierte Bedarf des Abschnitts,
// keine Spitzenlast; 0 bleibt leer wie im Original.
//
// Eigenes Raster statt `Table`: Zeilenkopf und Spaltenkopf haften beim Rollen in beide Richtungen.

const personsKey = 'persons'
const vehiclesKey = 'vehicles'

interface OverviewColumn {
  key: string
  title: string
  kind: 'persons' | 'function' | 'vehicles'
}

export interface PlanningOverviewProps {
  days: PlanningDayParts[]
  /** Zeilen «Ressource»: liefern Namen und Reihenfolge der Funktionsspalten. */
  functions: PlanningFunctionRow[]
}

export function PlanningOverview({ days, functions }: PlanningOverviewProps) {
  // Reihenfolge wie im Original: Personen, die Funktionen (Personen vor Fahrzeugtypen), zuletzt Fahrzeuge.
  const columns = useMemo<OverviewColumn[]>(() => {
    const keys = new Set((days[0]?.columns ?? []).map((column) => column.key))
    const order = new Map(functions.map((row, index) => [row.functionId, index]))
    const names = new Map(functions.map((row) => [row.functionId, row.name]))
    const functionColumns = [...keys]
      .filter((key) => key !== personsKey && key !== vehiclesKey)
      .sort((a, b) => (order.get(a) ?? Number.MAX_SAFE_INTEGER) - (order.get(b) ?? Number.MAX_SAFE_INTEGER))
      .map((key): OverviewColumn => ({ key, title: names.get(key) ?? 'Funktion', kind: 'function' }))
    return [{ key: personsKey, title: 'Personen', kind: 'persons' }, ...functionColumns, { key: vehiclesKey, title: 'Fahrzeuge', kind: 'vehicles' }]
  }, [days, functions])

  // Zeilenkopf 240 px (`w-60`), je Spalte vier Abschnitte zu 40 px (`w-10`).
  const width = 240 + columns.length * 160

  return (
    <section aria-label="Ressourcen-Übersicht" className="flex min-h-0 flex-1 flex-col bg-surface">
      <Bar>
        <SectionTitle level={3} rule={false} className="mb-0" addon={<Badge>{days.length}</Badge>}>
          Ressourcen-Übersicht
        </SectionTitle>
        <span className="ml-auto truncate text-xs text-ink-subtle">Summierter Bedarf je Tagesabschnitt</span>
      </Bar>
      <div className="min-h-0 flex-1 overflow-auto">
        <div role="table" aria-label="Ressourcen-Übersicht" className="min-w-full" style={{ width }}>
          <div role="row" className="sticky top-0 z-20 flex h-12 border-b border-line-strong bg-surface-muted">
            <div role="columnheader" className="sticky left-0 z-30 flex w-60 shrink-0 items-center border-r border-line-strong bg-surface-muted px-4 text-xs font-medium text-ink-muted">
              Tag
            </div>
            {columns.map((column) => (
              <div key={column.key} role="columnheader" className={cx('flex w-40 shrink-0 flex-col border-r border-line', overviewColumnClass(column.kind))}>
                <span className="flex h-6 items-center justify-center px-2">
                  <span className={cx('truncate text-xs', column.kind === 'function' ? 'font-medium text-ink-muted' : 'font-semibold text-ink')}>{column.title}</span>
                </span>
                <span className="flex h-6">
                  {dayParts.map((part) => (
                    <abbr key={part.key} title={part.caption} className="flex w-10 items-center justify-center text-xs text-ink-subtle no-underline">
                      {part.abbreviation}
                    </abbr>
                  ))}
                </span>
              </div>
            ))}
          </div>
          {days.map((day) => {
            const byKey = new Map<string, PlanningColumn>(day.columns.map((column) => [column.key, column]))
            return (
              <div key={day.date} role="row" className="group flex h-7 border-b border-line">
                <div
                  role="rowheader"
                  className={cx(
                    'sticky left-0 z-10 flex w-60 shrink-0 items-center border-r border-line-strong bg-surface px-4 text-sm group-hover:bg-surface-hover',
                    isWeekend(day.date) ? 'text-ink-subtle' : 'text-ink',
                  )}
                >
                  <span className="truncate">{formatDayLong(day.date)}</span>
                </div>
                {columns.map((column) => {
                  const values = byKey.get(column.key)
                  return (
                    <div key={column.key} role="presentation" className="flex w-40 shrink-0 border-r border-line group-hover:bg-surface-hover">
                      {dayParts.map((part) => {
                        const value = values?.[part.key] ?? 0
                        return (
                          <span
                            key={part.key}
                            role="cell"
                            title={value === 0 ? undefined : `${column.title}, ${part.caption}: ${formatQuantity(value)}`}
                            className="flex w-10 items-center justify-center text-sm tabular-nums text-ink"
                          >
                            {value === 0 ? '' : formatQuantity(Math.round(value))}
                          </span>
                        )
                      })}
                    </div>
                  )
                })}
              </div>
            )
          })}
        </div>
        {days.length === 0 && <ListMessage dense>Kein Tag im gewählten Zeitraum.</ListMessage>}
      </div>
    </section>
  )
}
