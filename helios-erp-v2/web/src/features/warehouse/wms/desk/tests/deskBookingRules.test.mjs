import assert from 'node:assert/strict'
import test from 'node:test'
import {
  bookedText,
  chosenByItem,
  deskGroupOptions,
  duplicateSerials,
  duplicatesIn,
  lineProblem,
  listProblem,
  mergeLine,
  openByItem,
  parseDeskQuantity,
  shortTaskLines,
  splitSerialText,
  toInput,
  uniqueSerials,
} from '../deskBookingRules.ts'

// Reine Regeln der Handbuchung der Kundenartikel (WMS-Welle W6, Paket OA; Entwurf Teil 2 4.8). Aufruf im Ordner `web/`
// mit dem Lader des Kundenlagers (ergänzt die Endung `.ts`):
//
//   node --import ./src/features/warehouse/customer-storage/tests/register.mjs --test "src/features/warehouse/wms/desk/tests/*.test.mjs"
//
// Alle Werte sind erfunden.

const sofa = { itemId: 'i-sofa', clientId: 'c-1', number: 'K-100', name: 'Sofa', groupId: null, groupName: '', hasSerialNumbers: false, hasAssetNumber: false, stock: 5, reserved: 0 }
const lamp = { ...sofa, itemId: 'i-lamp', number: 'K-200', name: 'Lampe', hasSerialNumbers: true }
const binA = { id: 'b-a', label: 'A-01-01' }
const binB = { id: 'b-b', label: 'A-01-02' }

const line = (key, item, change = {}) => ({
  key,
  item,
  quantity: item.hasSerialNumbers ? '0' : '1',
  serialNumbers: [],
  source: null,
  target: binA,
  description: 'Handbuchung Test',
  taskLineId: null,
  ...change,
})

test('Seriennummern: Trennung an Zeilenende, Tabulator, Strichpunkt und Komma', () => {
  assert.deepEqual(splitSerialText(' SN-1\r\nSN-2\t SN-3;SN-4,,\n'), ['SN-1', 'SN-2', 'SN-3', 'SN-4'])
})

test('doppelte Seriennummern ohne Gross/Klein, auch über Zeilen', () => {
  assert.deepEqual([...duplicatesIn(['ab-1', 'AB-1', 'ab-2'])], ['AB-1'])
  const twice = duplicateSerials([line('1', lamp, { serialNumbers: ['x-9'] }), line('2', lamp, { serialNumbers: ['X-9', 'x-10'], target: binB })])
  assert.deepEqual([...twice.entries()], [['X-9', [0, 1]]])
})

test('Menge: grösser als 0, höchstens zwei Nachkommastellen, Hochkomma und Komma erlaubt', () => {
  assert.equal(parseDeskQuantity("1'250,5"), 1250.5)
  assert.equal(parseDeskQuantity('2.25'), 2.25)
  assert.equal(parseDeskQuantity('0'), null)
  assert.equal(parseDeskQuantity('1.234'), null)
  assert.equal(parseDeskQuantity('-1'), null)
  assert.equal(parseDeskQuantity('abc'), null)
})

test('gleicher Artikel am gleichen Fach wird zusammengeführt (WR-M76), sonst neue Zeile', () => {
  const first = mergeLine([], line('1', sofa, { quantity: '1.5' }))
  const merged = mergeLine(first, line('2', sofa, { quantity: '2' }))
  assert.equal(merged.length, 1)
  assert.equal(merged[0].quantity, '3.5')
  const other = mergeLine(merged, line('3', sofa, { target: binB }))
  assert.equal(other.length, 2)

  const serials = mergeLine([line('4', lamp, { serialNumbers: ['s-1', 's-2'], quantity: '2' })], line('5', lamp, { serialNumbers: ['S-2', 's-3'], quantity: '2' }))
  assert.deepEqual(serials[0].serialNumbers, ['s-1', 's-2', 's-3'])
  assert.equal(serials[0].quantity, '3')
})

test('Prüfung der Zeile je Buchungsart', () => {
  assert.equal(lineProblem(line('1', sofa), 1, false), null)
  assert.equal(lineProblem(line('1', sofa, { quantity: '0' }), 1, false), 'Die Menge muss grösser als 0 sein, mit höchstens zwei Nachkommastellen.')
  assert.equal(lineProblem(line('1', sofa, { target: null }), 1, false), 'Das Ziel fehlt.')
  assert.equal(lineProblem(line('1', sofa, { target: null }), 2, false), 'Die Quelle fehlt.')
  assert.equal(lineProblem(line('1', sofa, { source: binA, target: null }), 2, false), null)
  assert.equal(lineProblem(line('1', sofa, { source: binA, target: binA }), 3, false), 'Quelle und Ziel müssen verschieden sein.')
  assert.equal(lineProblem(line('1', lamp), 1, true), 'Wählen Sie die Seriennummern (Spalte «Seriennr.»).')
  assert.equal(lineProblem(line('1', lamp), 1, false), 'Die Seriennummern fehlen.')
  assert.equal(lineProblem(line('1', sofa, { description: '  ' }), 1, false), 'Die Beschreibung fehlt.')
  assert.equal(lineProblem(line('1', sofa, { description: 'x'.repeat(1001) }), 1, false), "Die Beschreibung hat höchstens 1'000 Zeichen.")
})

test('Etappe: gewählt gegen offen, Zeilen ohne oder mit kleinerer Lieferung', () => {
  const proposals = [
    { lineId: 'l-1', itemId: 'i-sofa', itemNumber: 'K-100', itemName: 'Sofa', hasSerialNumbers: false, openQuantity: 2, sourceLocationId: null, sourceCode: null },
    { lineId: 'l-2', itemId: 'i-sofa', itemNumber: 'K-100', itemName: 'Sofa', hasSerialNumbers: false, openQuantity: 3, sourceLocationId: null, sourceCode: null },
    { lineId: 'l-3', itemId: 'i-lamp', itemNumber: 'K-200', itemName: 'Lampe', hasSerialNumbers: true, openQuantity: 1, sourceLocationId: null, sourceCode: null },
  ]
  assert.deepEqual([...openByItem(proposals)], [['i-sofa', 5], ['i-lamp', 1]])
  const chosen = chosenByItem([line('1', sofa, { quantity: '4' }), line('2', lamp, { serialNumbers: ['s-1'] })])
  assert.deepEqual([...chosen], [['i-sofa', 4], ['i-lamp', 1]])
  // Sofa: 4 füllen Zeile 1 (2) und Zeile 2 nur mit 2 von 3 → eine Zeile mit kleinerer Lieferung.
  assert.equal(shortTaskLines(proposals, chosen), 1)
  assert.equal(shortTaskLines(proposals, new Map()), 3)
})

test('Eingabe des Servers: Zeilennummer ab 1, Seriennummern nur bei SN-Artikeln, Beschreibung getrimmt', () => {
  const input = toInput([line('1', sofa, { quantity: '2', description: ' Text ' }), line('2', lamp, { serialNumbers: ['s-1', 's-2'], source: binB })])
  assert.deepEqual(input, [
    { lineNumber: 1, itemId: 'i-sofa', quantity: 2, serialNumbers: null, sourceLocationId: null, targetLocationId: 'b-a', description: 'Text' },
    { lineNumber: 2, itemId: 'i-lamp', quantity: 2, serialNumbers: ['s-1', 's-2'], sourceLocationId: 'b-b', targetLocationId: 'b-a', description: 'Handbuchung Test' },
  ])
  // Das Tausendertrennzeichen hängt von den ICU-Daten ab (Hochkomma gerade oder typografisch).
  assert.match(bookedText(2, 1250.5), /^2 Seriennummern, Menge 1['’]250\.5 gebucht\.$/)
})

test('P-07: doppelte Nummern im Dialog zählen einmal (erste Schreibweise gilt)', () => {
  const entered = splitSerialText('SN-1\nsn-1\nSN-2\nSN-1')
  assert.deepEqual([...duplicatesIn(entered)], ['SN-1'])
  assert.deepEqual(uniqueSerials(entered), ['SN-1', 'SN-2'])
})

test('P-21: 201 Zeilen bzw. 2001 Seriennummern sperren das Buchen, ebenso eine Nummer in zwei Zeilen', () => {
  const many = Array.from({ length: 200 }, (_, index) => line(String(index), sofa, { target: { id: `b-${index}`, label: `F-${index}` } }))
  assert.equal(listProblem(many), null)
  assert.equal(listProblem([...many, line('x', sofa, { target: binB })]), 'Eine Buchung hat höchstens 200 Zeilen.')

  const serials = (from, count) => Array.from({ length: count }, (_, index) => `S-${from + index}`)
  const full = [line('1', lamp, { serialNumbers: serials(0, 1500) }), line('2', lamp, { serialNumbers: serials(1500, 500), target: binB })]
  assert.equal(listProblem(full), null)
  assert.equal(listProblem([...full, line('3', lamp, { serialNumbers: ['S-9999'], target: { id: 'b-c', label: 'A-01-03' } })]), "Eine Buchung hat höchstens 2'000 Seriennummern.")

  // Über den Dialog einer Zeile kommt eine Nummer, die schon in einer anderen Zeile steht.
  const twice = [line('1', lamp, { serialNumbers: ['s-1', 's-2'] }), line('2', lamp, { serialNumbers: ['S-2'], target: binB })]
  assert.equal(listProblem(twice), 'Seriennummer S-2 steht in mehreren Zeilen (1, 2).')
  assert.equal(listProblem([line('1', lamp, { serialNumbers: ['s-1', 'S-1'] })]), 'Seriennummer S-1 steht in Zeile 1 doppelt.')
})

test('Gruppen der Auswahl in der Reihenfolge des Servers, ohne Namen die Nummer (Nachzug W6)', () => {
  const groups = [
    { groupId: 'g-2', number: '20', name: 'Vitrinen' },
    { groupId: 'g-1', number: '10', name: ' ' },
    { groupId: 'g-3', number: '', name: '' },
  ]
  assert.deepEqual(deskGroupOptions(groups), [
    { id: 'g-2', name: 'Vitrinen' },
    { id: 'g-1', name: '10' },
    { id: 'g-3', name: '(ohne Namen)' },
  ])
  assert.deepEqual(deskGroupOptions([]), [])
})
