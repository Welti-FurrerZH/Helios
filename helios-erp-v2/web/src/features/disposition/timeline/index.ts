// Zeitachse für Tafel (Paket D3) und Planung (Paket D4): Entwurf Disposition 8.4.
// Reine Funktionen stehen in `timeMath.ts` und `overlap.ts` (ohne React, für spätere Tests).

export {
  addDays,
  clamp,
  dateRangesOverlap,
  datesFrom,
  dayWidthOf,
  diffDays,
  formatDayShort,
  formatMinutes,
  formatWindow,
  gridStepMinutes,
  inputToApiTime,
  isIsoDate,
  isTimeUnit,
  minutesPerDay,
  minutesToApiTime,
  minutesToX,
  moveWindow,
  nearestTimeUnit,
  parseTime,
  resizeWindow,
  scaleFor,
  shiftApiTime,
  shortTime,
  snapMinutes,
  startOfWeek,
  tickMinutesFor,
  timeUnits,
  weekdayOf,
  wholeDay,
  windowOf,
  xToMinutes,
  zoomedUnit,
} from './timeMath'
export type { MinuteWindow, TimeScale, TimeUnit } from './timeMath'
export { assignLanes, hasOverlap, scrollTopToReveal, visibleRange, windowsOverlap } from './overlap'
export type { Laned } from './overlap'
export { beginPointerDrag, dropValueAt } from './pointerDrag'
export type { PointerDragHandlers, PointerStart } from './pointerDrag'
export { useTimeScale } from './useTimeScale'
export { useVirtualRows } from './useVirtualRows'
export { useSyncedScrollLeft } from './useSyncedScrollLeft'
export type { SyncedScrollLeft } from './useSyncedScrollLeft'
export { TimeAxis } from './TimeAxis'
export type { TimeAxisProps } from './TimeAxis'
export { hatchClass, TimeBar } from './TimeBar'
export type { TimeBarProps } from './TimeBar'
