import assert from 'node:assert/strict'
import test from 'node:test'
import { buildPriceModelInput, cellPrice, emptyPriceModelDraft, groupKey, priceKey, priceModelDraftOf, withGroup, withoutDistance, withoutStep } from '../priceModelDraft.ts'

// Reine Regeln der Maske «Artikel-Preismodell» (WMS-Welle W6, Paket OM; Entwurf Teil 2 4.4, WR-M25 bis WR-M29).
// Aufruf im Ordner `web/`:
//
//   node --import ./src/features/warehouse/customer-storage/tests/register.mjs --test "src/features/warehouse/wms/*/tests/*.test.mjs"
//
// Alle Werte sind erfunden.

const model = {
  clientId: 'c-1',
  modelId: 'm-1',
  version: 3,
  description: 'Preise 2027',
  defaultDistanceId: null,
  steps: [
    { id: 's-b', lineTypeNumber: 1, description: 'Ausliefern', sortOrder: 2 },
    { id: 's-a', lineTypeNumber: 1, description: 'Kommissionieren', sortOrder: 1 },
  ],
  stepGroups: [
    { id: 'sg-1', lineTypeNumber: 1, stepId: 's-a', description: '' },
    { id: 'sg-2', lineTypeNumber: 2, stepId: 's-b', description: 'Rücknahme' },
  ],
  distances: [
    { id: 'd-2', description: 'Region', kmFrom: 20, kmTo: 50, showInPortal: true },
    { id: 'd-1', description: 'Stadt', kmFrom: 0, kmTo: 20, showInPortal: true },
  ],
  prices: [
    { categoryId: 'k-1', distanceId: 'd-1', stepId: 's-a', price: 12.5 },
    { categoryId: 'k-1', distanceId: 'd-2', stepId: 's-b', price: 0 },
  ],
  categories: [{ id: 'k-1', number: '1', name: 'Klein' }],
  lineTypes: [],
}

const stepsOf = (input) => input.steps.map((step) => step.key)

test('Preis einer Zelle: leer = kein Preis, ungültig = undefined, sonst die Zahl (WR-M28)', () => {
  assert.equal(cellPrice(undefined), null)
  assert.equal(cellPrice(''), null)
  assert.equal(cellPrice('   '), null)
  assert.equal(cellPrice('abc'), undefined)
  assert.equal(cellPrice('1.234'), undefined)
  assert.equal(cellPrice('-1'), undefined)
  assert.equal(cellPrice('10000000000000'), undefined)
  assert.equal(cellPrice('0'), 0)
  assert.equal(cellPrice('12,5'), 12.5)
  assert.equal(cellPrice('1’250.50'), 1250.5)
})

test('der geladene Stand: Schritte nach Sortierung, Distanzen nach Km, leere Bezeichnung der Zuordnung = null', () => {
  const draft = priceModelDraftOf(model)
  assert.equal(draft.exists, true)
  assert.deepEqual(draft.steps.map((step) => step.key), ['s-a', 's-b'])
  assert.deepEqual(draft.distances.map((distance) => distance.key), ['d-1', 'd-2'])
  assert.equal(draft.groups[groupKey(1, 's-a')], null)
  assert.equal(draft.groups[groupKey(2, 's-b')], 'Rücknahme')
  assert.equal(draft.prices[priceKey('k-1', 'd-1', 's-a')], '12.5')
  assert.equal(emptyPriceModelDraft().exists, false)
})

test('ein gespeicherter Preis 0 bleibt beim nächsten Speichern erhalten', () => {
  const draft = priceModelDraftOf(model)
  assert.equal(draft.prices[priceKey('k-1', 'd-2', 's-b')], '0')
  const { input, invalid } = buildPriceModelInput(draft)
  assert.deepEqual(invalid, [])
  assert.deepEqual(
    input.prices.map((entry) => [entry.categoryId, entry.distanceKey, entry.stepKey, entry.price]),
    [
      ['k-1', 'd-1', 's-a', 12.5],
      ['k-1', 'd-2', 's-b', 0],
    ],
  )
})

test('leere Zellen fallen weg, ungültige werden mit ihrem Schlüssel gemeldet', () => {
  const draft = priceModelDraftOf(model)
  const empty = priceKey('k-1', 'd-1', 's-b')
  const wrong = priceKey('k-1', 'd-2', 's-a')
  const { input, invalid } = buildPriceModelInput({ ...draft, prices: { ...draft.prices, [empty]: ' ', [wrong]: '3.333' } })
  assert.deepEqual(invalid, [wrong])
  assert.equal(input.prices.length, 2)
})

test('Schritte und Distanzen: Reihenfolge als Sortierung, neue mit erzeugtem Schlüssel', () => {
  const draft = priceModelDraftOf(model)
  const added = {
    ...draft,
    description: '  Preise 2027  ',
    steps: [...draft.steps, { key: 'neu-1', id: null, lineTypeNumber: 2, description: 'Einlagern' }],
    distances: [...draft.distances, { key: 'neu-2', id: null, description: 'Land', kmFrom: 50, kmTo: 200, showInPortal: false }],
    prices: { ...draft.prices, [priceKey('k-1', 'neu-2', 'neu-1')]: '40' },
  }
  const { input } = buildPriceModelInput(added)
  assert.equal(input.description, 'Preise 2027')
  assert.deepEqual(
    input.steps.map((step) => [step.key, step.id, step.sortOrder]),
    [
      ['s-a', 's-a', 1],
      ['s-b', 's-b', 2],
      ['neu-1', null, 3],
    ],
  )
  assert.deepEqual(input.distances.map((distance) => [distance.key, distance.id]), [
    ['d-1', 'd-1'],
    ['d-2', 'd-2'],
    ['neu-2', null],
  ])
  assert.ok(input.prices.some((entry) => entry.distanceKey === 'neu-2' && entry.stepKey === 'neu-1' && entry.price === 40))
})

test('einen Schritt löschen entfernt seine Zuordnungen und Preise, sonst nichts (WR-M26)', () => {
  const draft = withoutStep(priceModelDraftOf(model), 's-a')
  assert.deepEqual(draft.steps.map((step) => step.key), ['s-b'])
  assert.deepEqual(Object.keys(draft.groups), [groupKey(2, 's-b')])
  assert.deepEqual(Object.keys(draft.prices), [priceKey('k-1', 'd-2', 's-b')])
  const { input } = buildPriceModelInput(draft)
  assert.deepEqual(stepsOf(input), ['s-b'])
  assert.ok(input.prices.every((entry) => entry.stepKey !== 's-a'))
  assert.ok(input.stepGroups.every((entry) => entry.stepKey !== 's-a'))
})

test('eine Distanz löschen entfernt ihre Preise, Schritte und Zuordnungen bleiben (WR-M27)', () => {
  const draft = withoutDistance(priceModelDraftOf(model), 'd-1')
  assert.deepEqual(draft.distances.map((distance) => distance.key), ['d-2'])
  assert.deepEqual(Object.keys(draft.prices), [priceKey('k-1', 'd-2', 's-b')])
  assert.equal(draft.steps.length, 2)
  assert.equal(Object.keys(draft.groups).length, 2)
})

test('Preise und Zuordnungen ohne Schritt oder Distanz gehen nicht mit', () => {
  const draft = priceModelDraftOf(model)
  const stale = {
    ...draft,
    groups: { ...draft.groups, [groupKey(1, 's-weg')]: null },
    prices: { ...draft.prices, [priceKey('k-1', 'd-weg', 's-a')]: '5', [priceKey('k-1', 'd-1', 's-weg')]: '6' },
  }
  const { input, invalid } = buildPriceModelInput(stale)
  assert.deepEqual(invalid, [])
  assert.equal(input.prices.length, 2)
  assert.ok(input.stepGroups.every((entry) => entry.stepKey !== 's-weg'))
})

test('Zuordnung «Schritte je Auftragstyp»: setzen, Bezeichnung behalten, aufheben (WR-M29)', () => {
  const draft = priceModelDraftOf(model)
  const on = withGroup(draft, 2, 's-a', true)
  assert.equal(on.groups[groupKey(2, 's-a')], null)
  const again = withGroup(on, 2, 's-b', true)
  assert.equal(again.groups[groupKey(2, 's-b')], 'Rücknahme')
  const off = withGroup(again, 1, 's-a', false)
  assert.equal(groupKey(1, 's-a') in off.groups, false)
  const { input } = buildPriceModelInput(off)
  assert.deepEqual(
    input.stepGroups.map((entry) => [entry.lineTypeNumber, entry.stepKey, entry.description]).sort(),
    [
      [2, 's-a', null],
      [2, 's-b', 'Rücknahme'],
    ],
  )
  assert.equal(groupKey(1, 's-a') in draft.groups, true, 'der alte Stand bleibt unverändert')
})
