import { useCallback, useMemo, useState } from 'react'
import { nearestTimeUnit, scaleFor, type TimeScale, type TimeUnit, timeUnits, zoomedUnit } from './timeMath'

/**
 * Massstab der Zeitachse mit Zoom (Entwurf Disposition 8.4). `initialUnit` ist die Zoomstufe beim
 * Öffnen (Original: 30 Minuten); `minDayWidth` die Breite der sichtbaren Zeitspalte, die ein Tag
 * mindestens füllen soll (0 = nur die Vorgabebreiten).
 */
export function useTimeScale(
  initialUnit: number,
  minDayWidth = 0,
): { scale: TimeScale; zoomIn(): void; zoomOut(): void; setUnit(unit: TimeUnit): void; canZoomIn: boolean; canZoomOut: boolean } {
  const [unit, setUnit] = useState<TimeUnit>(() => nearestTimeUnit(initialUnit))
  const scale = useMemo(() => scaleFor(unit, minDayWidth), [unit, minDayWidth])
  const zoomIn = useCallback(() => setUnit((current) => zoomedUnit(current, 'in')), [])
  const zoomOut = useCallback(() => setUnit((current) => zoomedUnit(current, 'out')), [])
  return { scale, zoomIn, zoomOut, setUnit, canZoomIn: unit !== timeUnits[0], canZoomOut: unit !== timeUnits[timeUnits.length - 1] }
}
