// Eine laufende Anfrage je Schlüssel teilen (Paket S6). Ohne React und ohne Netz, damit die Tests sie direkt laden.

/**
 * Ruft `run` je Schlüssel höchstens einmal gleichzeitig auf: Wer fragt, während die Anfrage zum selben Schlüssel noch
 * läuft, erhält deren Ergebnis (auch deren Fehler). Danach startet der nächste Aufruf eine neue Anfrage.
 *
 * Für `POST drafts` (Liste öffnen oder fortsetzen): In der Entwicklung startet React (StrictMode) den Effekt einer
 * Seite doppelt, auf dem Gerät kann «Erneut versuchen» zweimal kommen. Zwei gleichzeitige Anfragen, solange noch keine
 * Liste besteht, legten beide eine an; eine scheiterte am eindeutigen Index, und die Seite zeigte einen Fehler, obwohl
 * die Liste geladen war.
 */
export function sharedWhileRunning<K, T>(run: (key: K) => Promise<T>): (key: K) => Promise<T> {
  const running = new Map<K, Promise<T>>()
  return (key) => {
    const current = running.get(key)
    if (current) {
      return current
    }
    const started = run(key).finally(() => {
      running.delete(key)
    })
    running.set(key, started)
    return started
  }
}
