import { useMemo } from 'react'
import { cx } from '../../../components/ui'
import { formatDate } from '../../../lib/format'
import { addDays, dayWidthOf, formatDayShort, formatMinutes, minutesPerDay, minutesToX, tickMinutesFor, type TimeScale, weekdayOf } from './timeMath'

export interface TimeAxisProps {
  /** Erster Tag der Achse (ISO-Datum). */
  date: string
  scale: TimeScale
  /** Anzahl Tage nebeneinander (Vorgabe 1). Ab zwei Tagen trägt jeder Tag sein Datum statt der Uhrzeiten. */
  days?: number
  /** Heutiges Datum; dieser Tag ist in der Wochenachse hervorgehoben. */
  today?: string
  className?: string
}

/**
 * Kopf der Zeitachse: beim einzelnen Tag die Uhrzeiten im Abstand, der zur Zoomstufe passt, bei
 * mehreren Tagen je Tag Wochentag und Datum. Die Breite ist die der Zeitspalte darunter.
 */
export function TimeAxis({ date, scale, days = 1, today, className }: TimeAxisProps) {
  const dayWidth = dayWidthOf(scale)
  const ticks = useMemo(() => {
    if (days !== 1) {
      return []
    }
    const step = tickMinutesFor(scale)
    const result: { minutes: number; label: string }[] = []
    for (let minutes = 0; minutes < minutesPerDay; minutes += step) {
      result.push({ minutes, label: formatMinutes(minutes) })
    }
    return result
  }, [days, scale])

  if (days === 1) {
    return (
      <div role="presentation" aria-label={`Zeitachse ${formatDate(date)}`} className={cx('relative h-full shrink-0 text-xs text-ink-muted', className)} style={{ width: dayWidth }}>
        {ticks.map((tick) => (
          <span
            key={tick.minutes}
            className="absolute inset-y-0 flex items-center border-l border-line-strong pl-1 tabular-nums"
            style={{ left: minutesToX(tick.minutes, scale) }}
          >
            {tick.label}
          </span>
        ))}
      </div>
    )
  }

  return (
    <div role="presentation" className={cx('relative flex h-full shrink-0 text-xs text-ink-muted', className)} style={{ width: dayWidth * days }}>
      {Array.from({ length: days }, (_, index) => {
        const day = addDays(date, index)
        const weekday = weekdayOf(day)
        const isToday = day === today
        return (
          <span
            key={day}
            className={cx(
              'flex h-full shrink-0 items-center gap-1 truncate border-l border-line-strong px-1.5 tabular-nums',
              isToday ? 'bg-brand-50 font-semibold text-brand-900' : (weekday === 0 || weekday === 6) && 'text-ink-subtle',
            )}
            style={{ width: dayWidth }}
          >
            {formatDayShort(day)}
            {isToday && <span className="sr-only">(heute)</span>}
          </span>
        )
      })}
    </div>
  )
}
