import assert from 'node:assert/strict'
import test from 'node:test'
import {
  cleanScanText,
  isSourceQuestion,
  matchSource,
  sourceChoiceRule,
  sourceNotListedText,
  sourceQuestionText,
  sourceQuestionTitle,
} from '../scannerLogic.ts'

// Fachwahl am Gerät (W6b): «Aus welchem Fach?» mit den Fächern des Mengenartikels; Wahl durch Tippen oder durch den
// Scan des Fachetiketts. Erfundene Werte.

const sources = [
  { locationId: 'a', code: 'L1-1-A-01', quantity: 3 },
  { locationId: 'b', code: 'L1-1-B-02', quantity: 4 },
]

test('Rückfrage «Aus welchem Fach?» erkennt die App an Regel und Fächern', () => {
  assert.equal(isSourceQuestion({ rule: sourceChoiceRule, sources }), true)
  assert.equal(isSourceQuestion({ rule: sourceChoiceRule, sources: [] }), false, 'ohne Fächer keine Wahl')
  assert.equal(isSourceQuestion({ rule: null, sources }), false, 'eine Bestätigung «Überbuchen» bleibt Ja/Nein')
  assert.equal(isSourceQuestion({ rule: 'wms.scanner.foreign', sources: undefined }), false)
})

test('Text der Rückfrage ohne die Frage selbst (sie steht im Titel)', () => {
  assert.equal(sourceQuestionTitle, 'Aus welchem Fach?')
  assert.equal(sourceQuestionText('A-200 Sockel: Aus welchem Fach?'), 'A-200 Sockel')
  assert.equal(sourceQuestionText('Andere Meldung'), 'Andere Meldung')
})

test('Gescannter Text wie auf dem Server: Steuerzeichen, Rand und AIM-Kennung weg (WR-S10, WR-S11)', () => {
  assert.equal(cleanScanText(' L1-1-A-01\r\n'), 'L1-1-A-01')
  assert.equal(cleanScanText(']C0L1-1-A-01'), 'L1-1-A-01')
  assert.equal(cleanScanText('\u001dL1-1-B-02\u0085'), 'L1-1-B-02')
  assert.equal(cleanScanText(']'), ']', 'zu kurz für eine Kennung')
})

test('Fachetikett wählt das Fach der Liste, ohne Gross- und Kleinschreibung', () => {
  assert.equal(matchSource(sources, 'l1-1-b-02')?.locationId, 'b')
  assert.equal(matchSource(sources, ']C0L1-1-A-01\n')?.locationId, 'a')
  assert.equal(matchSource(sources, 'L9-9-Z-99'), null, 'ein fremdes Fach steht nicht in der Liste')
  assert.equal(matchSource(sources, '   '), null)
  assert.equal(matchSource([{ locationId: 'c', code: '', quantity: 1 }], ''), null, 'ein Fach ohne Platzcode lässt sich nur antippen')
})

test('Meldung bei einem Etikett, das nicht in der Liste steht', () => {
  assert.equal(sourceNotListedText(' L9-9-Z-99 '), 'Das Fach «L9-9-Z-99» steht nicht in der Liste.')
  assert.equal(sourceNotListedText('\r'), 'Bitte ein Fach aus der Liste wählen.')
})
