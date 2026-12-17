import assert from 'node:assert/strict'
import test from 'node:test'
import { clientChangeOf, groupChangeOf, keptAfterAdd } from '../addSelection.ts'

const clientA = { id: 'a', label: 'Lagerkunde A' }
const clientB = { id: 'b', label: 'Lagerkunde B' }
const group = { id: 'g1', label: 'Stühle' }

test('Wechsel des Lagerkunden meldet ihn dem Server, auch ohne Artikel (WR-S40, Abgleich W6)', () => {
  // Heute genügt der Mandant für das Artikel-Etikett (AddViewModel.cs:328-341). Vorher hielt nur die Seite den
  // Lagerkunden, und der Server wies das erste Etikett mit «Bitte zuerst Lagerkunde, Gruppe und Artikel wählen» ab.
  assert.equal(clientChangeOf(null, clientA.id, { clientId: null, itemId: null, lineCount: 0 }), 'select')
  assert.equal(clientChangeOf(clientA.id, clientB.id, { clientId: clientA.id, itemId: null, lineCount: 0 }), 'select')
  // Ablauf der Nachprüfung: A, Gruppe und Artikel X gewählt, noch kein Scan, dann B: X fällt auf dem Server weg.
  assert.equal(clientChangeOf(clientA.id, clientB.id, { clientId: clientA.id, itemId: 'x', lineCount: 0 }), 'select')
})

test('Mit Seriennummern erst nach Rückfrage; derselbe Lagerkunde ändert nichts', () => {
  assert.equal(clientChangeOf(clientA.id, clientB.id, { clientId: clientA.id, itemId: 'x', lineCount: 2 }), 'confirmSelect')
  assert.equal(clientChangeOf(clientA.id, clientA.id, { clientId: clientA.id, itemId: 'x', lineCount: 5 }), 'none')
  // Die Seite zeigt A, der Server kennt ihn nicht (z. B. neue Liste): erneut melden.
  assert.equal(clientChangeOf(clientA.id, clientA.id, { clientId: null, itemId: null, lineCount: 0 }), 'select')
})

test('Wechsel der Gruppe nimmt einen gewählten Artikel weg; ohne Artikel nur die Anzeige', () => {
  assert.equal(groupChangeOf(group.id, 'g2', { clientId: clientA.id, itemId: 'x', lineCount: 0 }), 'select')
  // Artikel per Etikett gewählt: Die Seite kennt die Gruppe nicht (Feld «Auswahl»).
  assert.equal(groupChangeOf(null, group.id, { clientId: clientA.id, itemId: 'x', lineCount: 0 }), 'select')
  assert.equal(groupChangeOf(group.id, 'g2', { clientId: clientA.id, itemId: 'x', lineCount: 1 }), 'confirmSelect')
  assert.equal(groupChangeOf(null, group.id, { clientId: clientA.id, itemId: null, lineCount: 0 }), 'show')
  assert.equal(groupChangeOf(null, group.id, null), 'show')
  assert.equal(groupChangeOf(group.id, group.id, { clientId: clientA.id, itemId: 'x', lineCount: 0 }), 'none')
})

test('Nach «Hinzufügen» bleibt wie heute nur der Lagerkunde (AddViewModel.cs:227-236, Abgleich W6)', () => {
  assert.deepEqual(keptAfterAdd(clientA), { client: clientA, group: null })
  assert.deepEqual(keptAfterAdd(null), { client: null, group: null })
})
