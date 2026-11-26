import { useCallback, useState } from 'react'
import { nearestTimeUnit, type TimeUnit } from '../timeline'

// Ansichtseinstellungen der Tafel je Benutzer im Browser (Entwurf Disposition 9.2 N-13; im Original
// Parameter des Contexts, Scheduling.resolved.xml:173-199).

export type BoardViewMode = 'day' | 'week'
export type ResourceTab = 'employees' | 'vehicles' | 'temporary' | 'untimed'

export interface BoardSettings {
  /** «Legende» eingeblendet (Optionen). */
  legendOpen: boolean
  /** «Auftragsausführung» eingeblendet (Optionen). */
  detailOpen: boolean
  /** «Zeit-Informationstips anzeigen» (Optionen). */
  showTips: boolean
  /** Zoomstufe der Zeitachse in Minuten (Original: 30). */
  unitMinutes: TimeUnit
  view: BoardViewMode
  /** Anteil der Höhe, den der Bereich «Auftrag» einnimmt (0.2 bis 0.8). */
  split: number
  resourceTab: ResourceTab
}

const storageKey = 'helios.disposition.board.v1'

const defaults: BoardSettings = { legendOpen: true, detailOpen: true, showTips: true, unitMinutes: 30, view: 'day', split: 0.45, resourceTab: 'employees' }

const resourceTabs: readonly ResourceTab[] = ['employees', 'vehicles', 'temporary', 'untimed']

function read(): BoardSettings {
  try {
    const text = window.localStorage.getItem(storageKey)
    if (text === null) {
      return defaults
    }
    const stored: unknown = JSON.parse(text)
    if (typeof stored !== 'object' || stored === null) {
      return defaults
    }
    const s = stored as Record<string, unknown>
    return {
      legendOpen: typeof s.legendOpen === 'boolean' ? s.legendOpen : defaults.legendOpen,
      detailOpen: typeof s.detailOpen === 'boolean' ? s.detailOpen : defaults.detailOpen,
      showTips: typeof s.showTips === 'boolean' ? s.showTips : defaults.showTips,
      unitMinutes: typeof s.unitMinutes === 'number' ? nearestTimeUnit(s.unitMinutes) : defaults.unitMinutes,
      view: s.view === 'week' ? 'week' : 'day',
      split: typeof s.split === 'number' && Number.isFinite(s.split) ? Math.min(0.8, Math.max(0.2, s.split)) : defaults.split,
      resourceTab: resourceTabs.find((tab) => tab === s.resourceTab) ?? defaults.resourceTab,
    }
  } catch {
    // Kein Zugriff auf den Speicher des Browsers oder unlesbarer Inhalt: Vorgaben.
    return defaults
  }
}

export function useBoardSettings(): { settings: BoardSettings; update: (change: Partial<BoardSettings>) => void } {
  const [settings, setSettings] = useState<BoardSettings>(read)
  const update = useCallback((change: Partial<BoardSettings>) => {
    setSettings((current) => {
      const next = { ...current, ...change }
      try {
        window.localStorage.setItem(storageKey, JSON.stringify(next))
      } catch {
        // Ohne Speicher gelten die Einstellungen bis zum Schliessen der Maske.
      }
      return next
    })
  }, [])
  return { settings, update }
}
