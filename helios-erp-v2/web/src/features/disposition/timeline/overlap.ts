import type { MinuteWindow } from './timeMath'

// Reine Funktionen der Zeitachse: Überlappung von Zeitfenstern, Verteilung überlappender Balken auf
// Spuren einer Zeile und der sichtbare Ausschnitt einer langen Liste. Ohne React.

/** Schneiden sich zwei Fenster? Fenster, die sich nur berühren, schneiden sich nicht (Regel R-21). */
export function windowsOverlap(a: MinuteWindow, b: MinuteWindow): boolean {
  return a.start < b.end && b.start < a.end
}

/** Ein Balken mit seiner Spur in der Zeile. */
export interface Laned<T> {
  item: T
  /** Spur ab 0. */
  lane: number
  /** Anzahl Spuren der Gruppe sich überlappender Balken, zu der dieser gehört. */
  lanes: number
}

/**
 * Verteilt Balken einer Zeile auf Spuren: Balken, die sich schneiden, stehen untereinander statt
 * übereinander. Jede Gruppe zusammenhängender Balken teilt die Zeilenhöhe nur unter sich auf; ein
 * einzelner Balken behält die ganze Höhe. Bei gleichem Beginn bleibt die Reihenfolge der Eingabe.
 */
export function assignLanes<T extends MinuteWindow>(items: readonly T[]): Laned<T>[] {
  const sorted = items.map((item, index) => ({ item, index })).sort((a, b) => a.item.start - b.item.start || a.index - b.index)
  const result: Laned<T>[] = []
  let group: Laned<T>[] = []
  let laneEnds: number[] = []
  let groupEnd = Number.NEGATIVE_INFINITY

  const closeGroup = () => {
    for (const entry of group) {
      entry.lanes = Math.max(1, laneEnds.length)
    }
    result.push(...group)
    group = []
    laneEnds = []
    groupEnd = Number.NEGATIVE_INFINITY
  }

  for (const { item } of sorted) {
    if (group.length > 0 && item.start >= groupEnd) {
      closeGroup()
    }
    let lane = laneEnds.findIndex((end) => end <= item.start)
    if (lane < 0) {
      lane = laneEnds.length
      laneEnds.push(item.end)
    } else {
      laneEnds[lane] = item.end
    }
    group.push({ item, lane, lanes: 1 })
    groupEnd = Math.max(groupEnd, item.end)
  }
  closeGroup()
  return result
}

/** Ob sich in einer Zeile mindestens zwei Balken schneiden. */
export function hasOverlap(items: readonly MinuteWindow[]): boolean {
  const sorted = [...items].sort((a, b) => a.start - b.start)
  let end = Number.NEGATIVE_INFINITY
  for (const item of sorted) {
    if (item.start < end) {
      return true
    }
    end = Math.max(end, item.end)
  }
  return false
}

/** Sichtbarer Ausschnitt einer Liste gleich hoher Zeilen: erste und letzte Zeile (eingeschlossen), mit Vorlauf. */
export function visibleRange(scrollTop: number, viewportHeight: number, rowHeight: number, count: number, overscan = 6): { first: number; last: number } {
  if (count <= 0 || rowHeight <= 0) {
    return { first: 0, last: -1 }
  }
  const first = Math.max(0, Math.floor(scrollTop / rowHeight) - overscan)
  const last = Math.min(count - 1, Math.ceil((scrollTop + Math.max(viewportHeight, rowHeight)) / rowHeight) + overscan)
  return { first, last }
}

/** Rollposition, mit der die Zeile `index` im Ausschnitt liegt; unverändert, wenn sie schon sichtbar ist. */
export function scrollTopToReveal(index: number, scrollTop: number, viewportHeight: number, rowHeight: number, stickyTop = 0): number {
  const top = index * rowHeight
  if (top < scrollTop) {
    return top
  }
  const visible = Math.max(rowHeight, viewportHeight - stickyTop)
  if (top + rowHeight > scrollTop + visible) {
    return top + rowHeight - visible
  }
  return scrollTop
}
