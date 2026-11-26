import { useCallback, useState } from 'react'
import type { BoardTask } from '../api/boardApi'
import { type DraftEntry, draftOf, sameDraft, type TaskDraft } from './boardModel'

/**
 * Entwürfe der Tafel je Etappe (Entwurf Disposition 5): Änderungen an Zuteilungen, Zeiten, Schloss,
 * «Tmp», Standort, «GS» und Übertragung sammelt die Maske hier, bis «Speichern» je geänderter Etappe
 * einen Befehl schickt. Ein Entwurf merkt sich die Versionsmarke, auf der er beruht; wird er wieder
 * gleich dem Stand des Servers, verschwindet er (die Etappe gilt dann nicht mehr als geändert).
 */
export function useBoardDraft() {
  const [entries, setEntries] = useState<Record<string, DraftEntry>>({})

  /** Ändert den Entwurf einer Etappe; `change` erhält den bisherigen Entwurf (oder den Stand des Servers). */
  const update = useCallback((task: BoardTask, change: (draft: TaskDraft) => TaskDraft) => {
    setEntries((current) => {
      const existing = current[task.taskId]
      const base = draftOf(task)
      const before = existing?.draft ?? base
      const next = change(before)
      if (next === before) {
        return current
      }
      const version = existing?.version ?? task.version
      if (version === task.version && sameDraft(next, base)) {
        if (existing === undefined) {
          return current
        }
        const rest = { ...current }
        delete rest[task.taskId]
        return rest
      }
      return { ...current, [task.taskId]: { version, draft: next } }
    })
  }, [])

  /** Verwirft die Entwürfe der genannten Etappen; ohne Angabe alle. */
  const discard = useCallback((taskIds?: readonly string[]) => {
    setEntries((current) => {
      if (taskIds === undefined) {
        return Object.keys(current).length === 0 ? current : {}
      }
      if (!taskIds.some((id) => current[id] !== undefined)) {
        return current
      }
      const rest = { ...current }
      for (const id of taskIds) {
        delete rest[id]
      }
      return rest
    })
  }, [])

  return { entries, update, discard }
}
