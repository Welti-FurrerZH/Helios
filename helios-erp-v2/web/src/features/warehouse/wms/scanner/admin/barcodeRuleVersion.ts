// Versionsmarken der Barcode-Regeln in der Maske «Handscanner» (Abgleich T3, S5 P5). Ohne Abhängigkeiten, damit der
// Testläufer von Node die Datei laden kann (tests/barcodeRuleVersion.test.mjs).

/**
 * Trägt die geladene Liste noch Versionsmarken von vor dem letzten Schreiben? Speichern liefert keine neue Marke
 * (204), und nach dem Löschen oder einem Konflikt ist der Stand ohnehin alt: bis eine Liste da ist, die nach dem
 * Schreiben geladen wurde, sperrt die Maske «Ändern» und «Löschen». Sonst meldete der Server dem Benutzer einen
 * Konflikt gegen seine eigene Änderung (Nachprüfung BRV, Punkt 2). Schlägt das Neuladen fehl, bleibt die Sperre, bis
 * «Aktualisieren» eine frische Liste bringt.
 *
 * @param writtenAt Zeitpunkt (ms) des letzten Schreibens aus der Maske; `null` = seit dem Öffnen nichts geschrieben.
 * @param listLoadedAt Zeitpunkt (ms), zu dem die angezeigte Liste geladen wurde (`dataUpdatedAt`; 0 = noch keine).
 * @param fetching Eine Liste wird gerade geladen. Eine Abfrage, die schon vor dem Schreiben lief, bricht das Neuladen
 *   ab; solange eine läuft, bleibt die Maske gesperrt.
 */
export const barcodeRulesOutdated = (writtenAt: number | null, listLoadedAt: number, fetching: boolean): boolean =>
  fetching || (writtenAt !== null && listLoadedAt < writtenAt)

/** Dürfen «Ändern» und «Löschen» die gewählte Regel mit ihrer Marke verwenden? */
export const barcodeRuleActionAllowed = (state: {
  allowed: boolean
  selected: boolean
  busy: boolean
  outdated: boolean
}): boolean => state.allowed && state.selected && !state.busy && !state.outdated
