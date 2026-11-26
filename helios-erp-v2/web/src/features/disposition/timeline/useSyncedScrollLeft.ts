import { useCallback, useMemo, useRef } from 'react'

/** Gemeinsames waagrechtes Rollen mehrerer Raster mit derselben Zeitachse (Etappen oben, Ressourcen unten). */
export interface SyncedScrollLeft {
  /** Meldet einen rollenden Behälter an; liefert die Abmeldung (als Aufräumfunktion eines `ref`). */
  register: (element: HTMLElement | null) => (() => void) | undefined
  /** Aus `onScroll` des Behälters: überträgt seine waagrechte Position auf die übrigen. */
  sync: (source: HTMLElement) => void
  /** Setzt die waagrechte Position aller Behälter. */
  scrollTo: (left: number) => void
}

export function useSyncedScrollLeft(): SyncedScrollLeft {
  const elements = useRef(new Set<HTMLElement>())
  const left = useRef(0)

  const apply = useCallback((value: number, except: HTMLElement | null) => {
    left.current = value
    for (const element of elements.current) {
      if (element !== except && Math.abs(element.scrollLeft - value) > 0.5) {
        element.scrollLeft = value
      }
    }
  }, [])

  const register = useCallback((element: HTMLElement | null) => {
    if (element === null) {
      return undefined
    }
    elements.current.add(element)
    if (Math.abs(element.scrollLeft - left.current) > 0.5) {
      element.scrollLeft = left.current
    }
    return () => {
      elements.current.delete(element)
    }
  }, [])

  const sync = useCallback(
    (source: HTMLElement) => {
      if (Math.abs(source.scrollLeft - left.current) > 0.5) {
        apply(source.scrollLeft, source)
      }
    },
    [apply],
  )

  const scrollTo = useCallback((value: number) => apply(Math.max(0, value), null), [apply])

  return useMemo(() => ({ register, sync, scrollTo }), [register, sync, scrollTo])
}
