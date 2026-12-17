import assert from 'node:assert/strict'
import { readdirSync, readFileSync, statSync } from 'node:fs'
import { join } from 'node:path'
import test from 'node:test'
import { fileURLToPath } from 'node:url'
import { personnelNumberField, pinField, signInForm } from '../auth/signInFields.ts'

const appFolder = fileURLToPath(new URL('..', import.meta.url))

/** Alle Seiten der Scanner-App (`.tsx`), ohne die Tests. */
function pageFiles(folder) {
  return readdirSync(folder).flatMap((name) => {
    const path = join(folder, name)
    if (statSync(path).isDirectory()) {
      return name === 'tests' ? [] : pageFiles(path)
    }
    return name.endsWith('.tsx') ? [path] : []
  })
}

test('Personal-Nr. und PIN: kein Speichern und kein Vorschlag des Browsers (Nachprüfung 2, E-S3)', () => {
  assert.equal(personnelNumberField.autoComplete, 'off')
  assert.equal(personnelNumberField.inputMode, 'numeric')
  assert.equal(pinField.type, 'password')
  assert.equal(pinField.autoComplete, 'one-time-code')
  assert.equal(signInForm.autoComplete, 'off')
})

test('Keine Seite fragt den Browser nach gespeicherten Anmeldedaten; jedes PIN-Feld nutzt die Vorgabe', () => {
  const files = pageFiles(appFolder)
  assert.ok(files.some((file) => file.endsWith('AuthPages.tsx')))
  for (const file of files) {
    const text = readFileSync(file, 'utf8')
    assert.doesNotMatch(text, /autoComplete="(username|current-password|new-password)"/, file)
    // Ein verdecktes Feld nur über `pinField` (sonst fehlte `one-time-code`).
    assert.doesNotMatch(text, /type="password"/, file)
  }
  const auth = readFileSync(join(appFolder, 'auth', 'AuthPages.tsx'), 'utf8')
  const dialogs = readFileSync(join(appFolder, 'auth', 'PinDialogs.tsx'), 'utf8')
  assert.match(auth, /\{\.\.\.pinField\}/)
  assert.match(auth, /\{\.\.\.personnelNumberField\}/)
  assert.match(dialogs, /\{\.\.\.pinField\}/)
  assert.match(dialogs, /\{\.\.\.personnelNumberField\}/)
})
