import assert from 'node:assert/strict'
import test from 'node:test'
import { appliedLocationNotice, goodTargetsOf, hiddenMarkedHint, namedGoodsLimit, removalQuestion } from '../storage/goodsTargets.ts'

// Ziele von «Buchung», «Übernehmen» und «Teilauslagerung» (Nachprüfung W4, Punkt 1): getroffen wird nur,
// was die Schnellsuche zeigt; die Rückfrage nennt die Güter und die ausgeblendeten Häkchen.

const row = (id, labelNumber, description, state = 'stored') => ({ id, labelNumber, description, isNew: state === 'new', isStored: state === 'stored' })

const a = row('a', 1, 'Sofa')
const b = row('b', 2, 'Tisch')
const c = row('c', 3, 'Kiste Bücher')
const fresh = row('n', 4, 'Lampe', 'new')
const removed = row('r', 5, 'Schrank', 'removed')
const ids = (rows) => rows.map((entry) => entry.id)

test('ohne Suche gelten die angehakten Zeilen, ohne Häkchen die gewählte', () => {
  const all = [a, b, c]
  const marked = goodTargetsOf(all, all, new Set(['a', 'b']), 'c')
  assert.deepEqual(ids(marked.targets), ['a', 'b'])
  assert.deepEqual(ids(marked.storedTargets), ['a', 'b'])
  assert.equal(marked.current, c)
  assert.equal(marked.hiddenMarked, 0)

  const single = goodTargetsOf(all, all, new Set(), 'c')
  assert.deepEqual(ids(single.targets), ['c'])
  assert.equal(single.hiddenMarked, 0)
})

test('angehakte Zeilen, die die Suche ausblendet, sind kein Ziel: A und B angehakt, C gesucht und gewählt', () => {
  const found = goodTargetsOf([a, b, c], [c], new Set(['a', 'b']), 'c')
  assert.deepEqual(ids(found.targets), ['c'])
  assert.deepEqual(ids(found.storedTargets), ['c'])
  assert.equal(found.hiddenMarked, 2)
})

test('von den angehakten Zeilen zählen nur die sichtbaren', () => {
  const found = goodTargetsOf([a, b, c], [b, c], new Set(['a', 'b']), 'c')
  assert.deepEqual(ids(found.targets), ['b'])
  assert.equal(found.hiddenMarked, 1)
})

test('eine ausgeblendete gewählte Zeile ist weder Ziel noch Gut der «Buchung»', () => {
  const found = goodTargetsOf([a, b, c], [c], new Set(), 'a')
  assert.equal(found.current, null)
  assert.deepEqual(found.targets, [])
  assert.deepEqual(found.storedTargets, [])
})

test('«Teilauslagerung» trifft nur Güter an Lager, «Übernehmen» auch neue und ausgelagerte', () => {
  const all = [fresh, removed, a]
  const found = goodTargetsOf(all, all, new Set(['n', 'r', 'a']), null)
  assert.deepEqual(ids(found.targets), ['n', 'r', 'a'])
  assert.deepEqual(ids(found.storedTargets), ['a'])
})

test('Häkchen an Zeilen, die es nicht mehr gibt, zählen nicht als ausgeblendet', () => {
  const found = goodTargetsOf([a], [a], new Set(['a', 'weg']), null)
  assert.equal(found.hiddenMarked, 0)
})

test('die Rückfrage nennt die Güter und die ausgeblendeten Häkchen', () => {
  assert.equal(removalQuestion([c], 0), '1 Gut auslagern?\n\n3 – Kiste Bücher')
  assert.equal(
    removalQuestion([a, b], 1),
    '2 Güter auslagern?\n\n1 – Sofa\n2 – Tisch\n\n1 weiteres angehaktes Gut ist durch die Suche ausgeblendet und wird nicht ausgelagert.',
  )
  assert.match(removalQuestion([c], 2), /2 weitere angehakte Güter sind durch die Suche ausgeblendet und werden nicht ausgelagert\.$/)
})

test('die Rückfrage kürzt eine lange Liste', () => {
  const many = Array.from({ length: namedGoodsLimit + 3 }, (_, index) => row(`g${index}`, index + 1, `Gut ${index + 1}`))
  const lines = removalQuestion(many, 0).split('\n')
  assert.equal(lines[0], `${namedGoodsLimit + 3} Güter auslagern?`)
  assert.equal(lines.length, 2 + namedGoodsLimit + 1)
  assert.equal(lines.at(-1), '… und 3 weitere')
})

test('Meldung nach «Übernehmen» und Hinweis über der Tabelle', () => {
  assert.equal(appliedLocationNotice(1, 0), 'Lagerort für 1 Zeile gesetzt; gespeichert wird mit «Speichern».')
  assert.equal(
    appliedLocationNotice(2, 3),
    'Lagerort für 2 Zeilen gesetzt; gespeichert wird mit «Speichern». 3 weitere angehakte Güter sind durch die Suche ausgeblendet und bleiben unverändert.',
  )
  assert.equal(hiddenMarkedHint(1), '1 angehakte Zeile ist durch die Suche ausgeblendet. «Übernehmen» und «Teilauslagerung» gelten nur für die sichtbaren Zeilen.')
  assert.match(hiddenMarkedHint(4), /^4 angehakte Zeilen sind durch die Suche ausgeblendet\./)
})
