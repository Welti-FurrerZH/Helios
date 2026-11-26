import { useEffect, useEffectEvent, useRef } from 'react'
import type { ScreenRequest } from './screenProps'

/**
 * Führt eine Anfrage des Rahmens (`ScreenProps.request`; Geschäftskern-Vertrag 5, V-04) genau
 * einmal aus.
 *
 * `handler` läuft nach dem Darstellen der Maske, einmal je `nonce`: gleich beim Einhängen, wenn die
 * Maske mit einer Anfrage geöffnet wird, und danach bei jeder neuen Anfrage. Neurendern, dieselbe
 * Anfrage noch einmal und der doppelte Effekt im StrictMode lösen ihn nicht erneut aus. Er sieht
 * immer den aktuellen Zustand der Maske und muss nicht stabil sein.
 *
 * Pflichten des Handlers:
 * - Hält die Maske nicht gespeicherte Änderungen, fragt er nach, bevor er den Datensatz wechselt,
 *   am einfachsten über die Auswahl, die die Maske ohnehin hat (z. B. `select(...)` mit
 *   `confirmDiscard`). Lehnt der Benutzer ab, bleibt die Maske, wie sie ist; die Anfrage ist damit
 *   erledigt und kommt nicht wieder.
 * - Eine `action`, die die Maske nicht kennt, übergeht er.
 *
 * Je Maske einmal und auf ihrer obersten Ebene benutzen: Der Hook merkt sich die ausgeführte
 * Anfrage, solange die Komponente eingehängt ist. Einer neu aufgebauten Maske (nach Schliessen,
 * Absturz oder entzogenem Zugriff) stellt der Rahmen keine alte Anfrage mehr zu.
 *
 * @example
 * export function OffersPage({ active, onDirtyChange, request }: ScreenProps) {
 *   // …
 *   useScreenRequest(request, (next) => {
 *     if (next.action === 'new') startNew(next.payload)
 *     else if (next.recordId !== undefined) select({ kind: 'offer', id: next.recordId })
 *   })
 */
export function useScreenRequest(request: ScreenRequest | undefined, handler: (request: ScreenRequest) => void): void {
  const handledNonce = useRef<number | null>(null)
  const onRequest = useEffectEvent(handler)
  useEffect(() => {
    if (request === undefined || request.nonce === handledNonce.current) {
      return
    }
    // Vor dem Aufruf vermerkt: Auch ein Fehler im Handler wiederholt die Anfrage nicht.
    handledNonce.current = request.nonce
    onRequest(request)
  }, [request])
}
