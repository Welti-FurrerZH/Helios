import { rentAccountsQueryKey } from '../../rentaccounts/rentAccountApi'
import { structureQueryKey } from '../../structure/structureApi'
import { goodsCorrectionsQueryKey } from '../corrections/correctionApi'
import { customerGoodsQueryKey } from '../goods/goodsApi'
import { customerStorageQueryKey } from '../storage/customerStorageApi'

// Was eine Änderung im Kundenlager in den gleichzeitig offenen Nachbarmasken veraltet. Die Masken bleiben
// geöffnet, wenn der Benutzer wechselt; ohne das Verwerfen zeigten sie alte Salden und alte Versionsmarken,
// und die nächste Änderung dort endete im Konflikt (409). Verworfen wird nur nach einer gelungenen Änderung,
// nicht beim blossen Neuladen. Vorbild: `bookings/ItemStorageTab.tsx`, `inventory/WarehouseInventoryPage.tsx`.

type QueryKey = readonly unknown[]

/** Nur was die Helfer vom `QueryClient` brauchen. */
export interface QueryInvalidator {
  invalidateQueries: (filters: { queryKey: QueryKey }) => Promise<void>
}

/**
 * Nach Buchung Artikel, Konto eröffnen, schliessen oder öffnen, Speichern, Buchung Gut und Teilauslagerung in
 * «Kundenlager»: «Mietkonto» (Menge, Rücknahme, Saldo, geschlossen), «Güter» (Saldo, Lagerort, Versionsmarke),
 * «Korrektur» (Journal) und «Lager» (Belegung, R-KL-19). Den eigenen Auftrag lädt die Maske selbst neu.
 */
export const staleAfterStorageChange: readonly QueryKey[] = [rentAccountsQueryKey, customerGoodsQueryKey, goodsCorrectionsQueryKey, structureQueryKey]

/**
 * Nach Neu, Speichern, Löschen und Transfer in «Güter»: «Kundenlager» (dieselben Güter), «Korrektur» (Güter
 * und die Journalzeile der Auslagerung beim Löschen und beim Transfer) und «Lager» (Belegung).
 */
export const staleAfterGoodsChange: readonly QueryKey[] = [customerStorageQueryKey, goodsCorrectionsQueryKey, structureQueryKey]

/** Verwirft die genannten Abfragen; offene Masken laden sie von selbst neu. Wartet nicht darauf. */
export function invalidateAll(queryClient: QueryInvalidator, keys: readonly QueryKey[]): void {
  for (const queryKey of keys) {
    void queryClient.invalidateQueries({ queryKey })
  }
}
