import assert from 'node:assert/strict'
import test from 'node:test'
import { barcodeRuleActionAllowed, barcodeRulesOutdated } from '../barcodeRuleVersion.ts'

// Versionsmarken der Barcode-Regeln in der Maske «Handscanner» (Abgleich T3, S5 P5; Nachprüfung BRV, Punkt 2). Aufruf
// im Ordner `web/` mit dem Lader des Kundenlagers (ergänzt die Endung `.ts`):
//
//   node --import ./src/features/warehouse/customer-storage/tests/register.mjs --test "src/features/warehouse/wms/scanner/admin/tests/*.test.mjs"
//
// Alle Werte sind erfunden.

const loadedAt = 1_000
const savedAt = 2_000

test('ohne Schreiben gilt die geladene Liste als frisch', () => {
  assert.equal(barcodeRulesOutdated(null, loadedAt, false), false)
  assert.equal(barcodeRulesOutdated(null, 0, false), false)
})

test('nach dem Speichern trägt die Liste alte Marken, bis eine danach geladene Liste da ist', () => {
  // Speichern liefert 204 ohne neue Marke: die alte Liste darf den Dialog nicht mit der alten Marke öffnen.
  assert.equal(barcodeRulesOutdated(savedAt, loadedAt, false), true)
  assert.equal(barcodeRulesOutdated(savedAt, savedAt, false), false)
  assert.equal(barcodeRulesOutdated(savedAt, savedAt + 150, false), false)
})

test('solange eine Liste geladen wird, bleibt die Maske gesperrt', () => {
  assert.equal(barcodeRulesOutdated(null, loadedAt, true), true)
  assert.equal(barcodeRulesOutdated(savedAt, savedAt + 150, true), true)
})

test('schlägt das Neuladen fehl, bleibt die Sperre bis zu einer frischen Liste', () => {
  // Die Abfrage ist fertig (fetching false), die Liste aber noch die von vor dem Speichern.
  assert.equal(barcodeRulesOutdated(savedAt, loadedAt, false), true)
})

test('Ändern und Löschen nur mit Recht, gewählter Regel, ohne laufende Aktion und mit frischer Liste', () => {
  const ready = { allowed: true, selected: true, busy: false, outdated: false }
  assert.equal(barcodeRuleActionAllowed(ready), true)
  assert.equal(barcodeRuleActionAllowed({ ...ready, allowed: false }), false)
  assert.equal(barcodeRuleActionAllowed({ ...ready, selected: false }), false)
  assert.equal(barcodeRuleActionAllowed({ ...ready, busy: true }), false)
  assert.equal(barcodeRuleActionAllowed({ ...ready, outdated: true }), false)
})
