import { useEffect } from 'react'
import type { FeedbackTabProps } from './feedbackApi'

/** Aktionen, die ein Reiter dem Rahmen der Maske anbietet (Werkzeugleiste, Ctrl+S, F3). */
export interface TabActions {
  save: () => Promise<boolean>
  print?: () => void
  refresh?: () => void
  search?: () => void
  discard?: () => void
}

/**
 * Meldet die Aktionen des Reiters beim Rahmen an – nach jedem Darstellen neu, damit der Rahmen immer
 * die Fassung mit dem aktuellen Zustand des Reiters ruft. Dazu den Stand «ungespeichert» und
 * «beschäftigt».
 */
export function useTabActions(props: FeedbackTabProps, actions: TabActions, state: { dirty: boolean; busy: boolean }): void {
  const { registerSave, registerPrint, registerRefresh, registerSearch, registerDiscard, onDirtyChange, onBusyChange } = props
  const { save, print, refresh, search, discard } = actions

  useEffect(() => {
    registerSave(save)
    if (print !== undefined) {
      registerPrint?.(print)
    }
    if (refresh !== undefined) {
      registerRefresh?.(refresh)
    }
    if (search !== undefined) {
      registerSearch?.(search)
    }
    if (discard !== undefined) {
      registerDiscard?.(discard)
    }
  })

  const { dirty, busy } = state
  useEffect(() => {
    onDirtyChange(dirty)
  }, [dirty, onDirtyChange])
  useEffect(() => {
    onBusyChange?.(busy)
  }, [busy, onBusyChange])
}
