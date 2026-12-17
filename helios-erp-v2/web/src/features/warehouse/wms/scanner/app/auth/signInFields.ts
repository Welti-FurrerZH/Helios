// Felder der Anmeldung am gemeinsam benutzten Handgerät (Paket S6; Entwurf «Scanner-App» 5.2, E-S3). Die PIN ist neben
// der Gerätebindung der einzige persönliche Schutz: Der Browser darf Personal-Nr. und PIN weder speichern noch
// vorschlagen, sonst böte er dem nächsten Mitarbeiter die Angaben eines Kollegen an («Touch to fill»). Chrome hält sich
// bei Passwortfeldern nicht immer an `autocomplete`; verbindlich ist die Richtlinie der Geräteverwaltung
// (`PasswordManagerEnabled = false`, docs/betrieb/handscanner.md, Abschnitt 2). Ohne React, damit die Tests sie laden.

/** Personal-Nr.: Ziffern, kein Vorschlag, keine Korrektur. */
export const personnelNumberField = {
  inputMode: 'numeric',
  autoComplete: 'off',
  autoCorrect: 'off',
  spellCheck: false,
} as const

/**
 * PIN (Anmelden, «Sitzung abgelaufen», «PIN ändern»): verdeckt (die Tastatur lernt nichts), Ziffern; `one-time-code`
 * statt `current-password` bzw. `new-password`, damit der Browser das Feld nicht als Passwort speichert oder anbietet.
 */
export const pinField = {
  type: 'password',
  inputMode: 'numeric',
  autoComplete: 'one-time-code',
} as const

/** Formular der Anmeldung: kein Ausfüllen durch den Browser. */
export const signInForm = { autoComplete: 'off' } as const
