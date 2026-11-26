import { useCallback, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { scrollTopToReveal, visibleRange } from './overlap'

/**
 * Eigene Fenstertechnik für lange Listen gleich hoher Zeilen (Entwurf Disposition 8.4): Gezeichnet
 * wird nur der sichtbare Ausschnitt samt Vorlauf. Der rollende Behälter erhält `ref` (oder, wenn er
 * während der Lebenszeit der Maske aus- und wieder eingehängt wird, `attach`) und `onScroll`; die
 * Zeilen stehen darin in einem Block der Höhe `totalHeight`, jede an `index * rowHeight`.
 * `stickyTop` ist die Höhe eines haftenden Kopfs im Behälter.
 */
export function useVirtualRows(count: number, rowHeight: number, stickyTop = 0, overscan = 6) {
  const element = useRef<HTMLDivElement | null>(null)
  /** Der Behälter ist über `attach` angemeldet und wird dort verfolgt. */
  const attached = useRef(false)
  const [view, setView] = useState({ top: 0, height: 0 })

  const measure = useCallback(() => {
    const container = element.current
    if (container === null) {
      return
    }
    // Auf ganze Zeilen gerundet: Rollen innerhalb einer Zeile zeichnet nichts neu.
    const top = Math.floor(container.scrollTop / rowHeight) * rowHeight
    const height = container.clientHeight
    setView((current) => (current.top === top && current.height === height ? current : { top, height }))
  }, [rowHeight])

  /** `ref` des rollenden Behälters: misst ihn und verfolgt seine Grösse; liefert die Abmeldung. */
  const attach = useCallback(
    (container: HTMLDivElement | null) => {
      element.current = container
      if (container === null) {
        return undefined
      }
      attached.current = true
      measure()
      const observer = typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(measure)
      observer?.observe(container)
      return () => {
        observer?.disconnect()
        if (element.current === container) {
          element.current = null
        }
      }
    },
    [measure],
  )

  // Für Behälter, die `ref` unmittelbar erhalten: einmal beim Einhängen messen und die Grösse verfolgen.
  useLayoutEffect(() => {
    const container = element.current
    if (attached.current || container === null) {
      return undefined
    }
    measure()
    if (typeof ResizeObserver === 'undefined') {
      return undefined
    }
    const observer = new ResizeObserver(measure)
    observer.observe(container)
    return () => observer.disconnect()
  }, [measure])

  const range = useMemo(() => visibleRange(view.top, view.height, rowHeight, count, overscan), [view.top, view.height, rowHeight, count, overscan])

  /** Rollt so, dass die Zeile sichtbar ist. */
  const reveal = useCallback(
    (index: number) => {
      const container = element.current
      if (container !== null && index >= 0) {
        container.scrollTop = scrollTopToReveal(index, container.scrollTop, container.clientHeight, rowHeight, stickyTop)
      }
    },
    [rowHeight, stickyTop],
  )

  return { ref: element, attach, onScroll: measure, first: range.first, last: range.last, totalHeight: count * rowHeight, reveal }
}
