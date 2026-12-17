import assert from 'node:assert/strict'
import test from 'node:test'
import { buildItemInput, emptyItemDraft, itemDraftOf, itemInputIdOf } from '../itemDraft.ts'
import { itemSerialSearch } from '../wmsItemApi.ts'

// Reine Regeln der Maske «Kundenartikel» (WMS-Welle W6, Paket OM; Entwurf Teil 2 4.2, 5.2). Aufruf im Ordner `web/`
// mit dem Lader des Kundenlagers (ergänzt die Endung `.ts`):
//
//   node --import ./src/features/warehouse/customer-storage/tests/register.mjs --test "src/features/warehouse/wms/*/tests/*.test.mjs"
//
// Alle Werte sind erfunden.

const texts = (de) => ({ de, en: 'Chair', fr: 'Chaise', it: null })

const stored = {
  id: 'i-1',
  version: 7,
  clientId: 'c-1',
  number: 'K-100',
  number1: '',
  number2: 'N2',
  number3: '',
  number4: '',
  name: texts('Stuhl'),
  description: texts('Holzstuhl'),
  groupId: 'g-1',
  categoryId: null,
  manufacturerId: null,
  unitNumber: 3,
  price: 12.5,
  volume: 0.25,
  weight: 4.2,
  length: 0,
  width: 0,
  height: 0,
  minQuantity: 5,
  maxQuantity: 50,
  quantityInBox: 0,
  quantityOnPallet: 20,
  color: 'braun',
  material: 'Eiche',
  owner: '',
  isFifo: false,
  isLot: false,
  hasAssetNumber: false,
  hasSerialNumbers: true,
  isWarehouseBox: false,
  isActive: true,
  legacyId: null,
  inStock: 3,
  reserved: 1,
  available: 2,
  serialFlagLocked: true,
  pictures: [],
}

const filled = (change = {}) => ({ ...emptyItemDraft(), name: 'Tisch', number: 'K-200', groupId: 'g-1', ...change })

test('Gruppe ist Pflicht (Entwurf 5.2) und erhält den Fokus nach Bezeichnung und Artikelnr.', () => {
  const missing = buildItemInput(filled({ groupId: '' }), null)
  assert.equal(missing.input, null)
  assert.equal(missing.errors.GroupId, 'Bitte eine Gruppe wählen.')
  assert.equal(itemInputIdOf.GroupId, 'wms-item-group')

  const empty = buildItemInput(emptyItemDraft(), null)
  assert.deepEqual(Object.keys(empty.errors), ['Name', 'Number', 'GroupId'])

  const ok = buildItemInput(filled(), null)
  assert.deepEqual(ok.errors, {})
  assert.equal(ok.input.groupId, 'g-1')
})

test('ein neuer Artikel hat keinen Höchstbestand und kein Gewicht', () => {
  const { input } = buildItemInput(filled({ minQuantity: '8' }), null)
  assert.equal(input.maxQuantity, 0)
  assert.equal(input.minQuantity, 8)
  assert.equal(input.weight, 0)
  assert.deepEqual(input.name, { de: 'Tisch', en: '', fr: '', it: null })
})

test('der Höchstbestand aus dem Portal geht unverändert zurück', () => {
  const { errors, input } = buildItemInput({ ...itemDraftOf(stored), minQuantity: '20' }, stored)
  assert.deepEqual(errors, {})
  assert.equal(input.maxQuantity, 50)
  assert.equal(input.minQuantity, 20)
  assert.equal(input.weight, 4.2)
})

test('eine Mindestmenge über dem Höchstbestand wird gemeldet, nicht still auf «ohne Grenze» gesetzt', () => {
  const { errors, input } = buildItemInput({ ...itemDraftOf(stored), minQuantity: '80' }, stored)
  assert.equal(input, null)
  assert.match(errors.MinQuantity, /Höchstbestand 50/)
  assert.deepEqual(Object.keys(errors), ['MinQuantity'])
})

test('Höchstbestand 0 heisst ohne Grenze: jede Mindestmenge ist erlaubt', () => {
  const unlimited = { ...stored, maxQuantity: 0 }
  const { errors, input } = buildItemInput({ ...itemDraftOf(unlimited), minQuantity: '80' }, unlimited)
  assert.deepEqual(errors, {})
  assert.equal(input.maxQuantity, 0)
  assert.equal(input.minQuantity, 80)
})

test('Zahlen: ab 0, höchstens zwei Stellen, Volumen bis 10\x27000; Hochkomma und Komma werden gelesen', () => {
  const bad = buildItemInput(filled({ price: '1.234', volume: '10000.01', length: '-1' }), null)
  assert.equal(bad.input, null)
  assert.deepEqual(Object.keys(bad.errors).sort(), ['Length', 'Price', 'Volume'])

  const good = buildItemInput(filled({ quantityOnPallet: '1’250,5', volume: '10000', price: '' }), null)
  assert.deepEqual(good.errors, {})
  assert.equal(good.input.quantityOnPallet, 1250.5)
  assert.equal(good.input.volume, 10000)
  assert.equal(good.input.price, 0)
})

test('ein geladener Artikel geht unverändert zurück; andere Sprachen bleiben', () => {
  const { errors, input } = buildItemInput(itemDraftOf(stored), stored)
  assert.deepEqual(errors, {})
  assert.equal(input.number, 'K-100')
  assert.equal(input.number2, 'N2')
  assert.equal(input.unitNumber, 3)
  assert.equal(input.price, 12.5)
  assert.equal(input.volume, 0.25)
  assert.equal(input.quantityOnPallet, 20)
  assert.equal(input.hasSerialNumbers, true)
  assert.equal(input.isWarehouseBox, null)
  assert.deepEqual(input.name, texts('Stuhl'))
  assert.deepEqual(input.description, texts('Holzstuhl'))
})

test('Seriennummern des Artikels: ohne Treffer alle, mit Treffer nur die so beginnenden (Treffer auf Seite 1)', () => {
  assert.deepEqual(itemSerialSearch('i-1', 3, 50, null), { itemId: 'i-1', page: 3, pageSize: 50 })
  assert.deepEqual(itemSerialSearch('i-1', 1, 50, ' SN-0042 '), { itemId: 'i-1', number: 'SN-0042', page: 1, pageSize: 50 })
  assert.deepEqual(itemSerialSearch('i-1', 2, 50, '  '), { itemId: 'i-1', page: 2, pageSize: 50 })
})
