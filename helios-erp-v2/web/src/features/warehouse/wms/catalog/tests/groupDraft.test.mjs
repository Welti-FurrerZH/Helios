import assert from 'node:assert/strict'
import test from 'node:test'
import { buildGroupInput, emptyGroupDraft, groupDraftOf } from '../groupDraft.ts'

// Reine Regeln der Maske «Kundenartikel-Gruppe» (WMS-Welle W6, Paket OM; Entwurf Teil 2 4.3, WR-M21). Aufruf im
// Ordner `web/`:
//
//   node --import ./src/features/warehouse/customer-storage/tests/register.mjs --test "src/features/warehouse/wms/*/tests/*.test.mjs"
//
// Alle Werte sind erfunden.

const stored = {
  id: 'g-1',
  number: 'G-7',
  name: { de: 'Stühle', en: 'Chairs', fr: 'Chaises', it: 'Sedie' },
  typeNumber: 1,
  isAccessories: false,
  isOrderable: false,
  sortOrder: 4,
}

test('eine neue Gruppe ist bestellbar wie im Original und in Teil 1', () => {
  const draft = emptyGroupDraft()
  assert.equal(draft.isOrderable, true)
  assert.equal(draft.isAccessories, false)
  assert.equal(draft.typeNumber, '1')

  const { errors, input } = buildGroupInput({ ...draft, name: 'Tische' }, null)
  assert.deepEqual(errors, {})
  assert.equal(input.isOrderable, true)
  assert.equal(input.typeNumber, 1)
  assert.equal(input.sortOrder, 0)
  assert.deepEqual(input.name, { de: 'Tische', en: '', fr: '', it: null })
})

test('Typ, Beschreibung Pflicht; Sortierung ganzzahlig (WR-M21)', () => {
  const { errors, input } = buildGroupInput({ ...emptyGroupDraft(), typeNumber: '', sortOrder: '1.5', name: '  ' }, null)
  assert.equal(input, null)
  assert.deepEqual(Object.keys(errors), ['TypeNumber', 'SortOrder', 'Name'])
})

test('eine gespeicherte Gruppe behält ihre Kennzeichen und die übrigen Sprachen', () => {
  const draft = groupDraftOf(stored)
  assert.equal(draft.isOrderable, false)
  assert.equal(draft.sortOrder, '4')
  const { errors, input } = buildGroupInput({ ...draft, name: 'Stühle aus Holz' }, stored)
  assert.deepEqual(errors, {})
  assert.equal(input.isOrderable, false)
  assert.equal(input.sortOrder, 4)
  assert.deepEqual(input.name, { de: 'Stühle aus Holz', en: 'Chairs', fr: 'Chaises', it: 'Sedie' })
})
