import type { QueryClient } from '@tanstack/react-query'
import { ordersQueryKey } from '../orders/orderApi'
import { paperListsQueryKey } from './paperListApi'

/** Abfragen der Maske «Auftrag» zu den Etappen dieser Aufträge (`orderTasksQueryKey` und darunter). */
const isTaskQueryOf = (queryKey: readonly unknown[], orderIds: ReadonlySet<string>) =>
  queryKey[0] === ordersQueryKey[0] && queryKey[1] === ordersQueryKey[1] && queryKey[2] === 'tasks' && typeof queryKey[3] === 'string' && orderIds.has(queryKey[3])

/**
 * Nach einem Vermerk (Druck mit Status, Bereitstellen, Standort): Die Listen der Materialschein-Masken
 * laden neu, ebenso die offenen Etappen der betroffenen Aufträge in der Maske «Auftrag». Die Tafel
 * erkennt den neuen Stand an der Versionsmarke der Etappe (Entwurf «Materialschein» 5). Die
 * Fähigkeiten (`paperListCapabilitiesQueryKey`) liegen nicht unter dem Präfix und bleiben stehen.
 */
export function refreshAfterPaperChange(queryClient: QueryClient, orderIds: ReadonlySet<string>): void {
  void queryClient.invalidateQueries({ queryKey: paperListsQueryKey })
  if (orderIds.size > 0) {
    void queryClient.invalidateQueries({ predicate: (query) => isTaskQueryOf(query.queryKey, orderIds) })
  }
}
