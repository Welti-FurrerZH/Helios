import assert from 'node:assert/strict'
import test from 'node:test'
import { newGoodsLock, viewOf } from '../goods/goodsApi.ts'
import { storageLimits } from '../shared/storageFormat.ts'

// Prüfungen der Maske «Güter» (Nachprüfung W4, Punkte 3 und 5): Ein übernommener überlanger Text sperrt das
// Speichern nicht, solange er nicht geändert wird (der Server hält es ebenso, `CustomerGood.ChangedText`);
// «Neu» ist für inaktive und gelöschte Kunden gesperrt.

const good = (extra = {}) => ({
  id: 'good-1',
  customerId: 'customer-1',
  uniqueNumber: 100,
  labelNumber: 12,
  isCrate: false,
  quantity: 1,
  returnedQuantity: 0,
  balance: 1,
  owner: 'Muster',
  netWeight: 10,
  description: 'Sofa',
  remarks: '',
  storedSince: null,
  isStored: false,
  locationPath: '',
  canChangeQuantity: true,
  version: 3,
  ...extra,
})

const text = (length) => 'x'.repeat(length)

test('übernommene überlange Texte sind kein Fehler, solange sie nicht geändert sind', () => {
  const legacy = good({ description: text(storageLimits.description + 200), remarks: text(storageLimits.remarks + 1), owner: text(storageLimits.owner + 50) })
  const untouched = viewOf(legacy, undefined)
  assert.deepEqual(untouched.errors, {})
  assert.equal(untouched.isChanged, false)

  // Ein anderes Feld ändern (Nettogewicht): Die Zeile lässt sich speichern, die Texte gehen unverändert mit.
  const view = viewOf(legacy, { netWeight: '12.5' })
  assert.deepEqual(view.errors, {})
  assert.equal(view.hasErrors, false)
  assert.notEqual(view.update, null)
  assert.equal(view.update.netWeight, 12.5)
  assert.equal(view.update.description, legacy.description)
  assert.equal(view.update.remarks, legacy.remarks)
  assert.equal(view.update.owner, legacy.owner)
  assert.equal(view.update.expectedVersion, 3)
})

test('ein geänderter Text über der Höchstlänge ist ein Fehler, je Feld', () => {
  const legacy = good({ description: text(storageLimits.description + 200) })
  const view = viewOf(legacy, { description: `${legacy.description}y` })
  assert.equal(view.errors.description, `Die Beschreibung darf höchstens ${storageLimits.description} Zeichen lang sein.`)
  assert.equal(view.update, null)

  assert.equal(viewOf(good(), { remarks: text(storageLimits.remarks + 1) }).errors.remarks, `Die Bemerkungen dürfen höchstens ${storageLimits.remarks} Zeichen lang sein.`)
  assert.equal(viewOf(good(), { owner: text(storageLimits.owner + 1) }).errors.owner, `Der Eigentümer darf höchstens ${storageLimits.owner} Zeichen lang sein.`)
})

test('ein überlanger Text lässt sich auf die Höchstlänge kürzen', () => {
  const legacy = good({ description: text(storageLimits.description + 200) })
  const view = viewOf(legacy, { description: text(storageLimits.description) })
  assert.deepEqual(view.errors, {})
  assert.equal(view.update.description.length, storageLimits.description)
})

test('gemessen wird wie auf dem Server ohne Leerraum an den Enden', () => {
  const legacy = good({ description: text(storageLimits.description + 200) })
  // Nur Leerraum angefügt: Der Server sieht den Text als unverändert an.
  assert.deepEqual(viewOf(legacy, { description: `${legacy.description}  ` }).errors, {})
  // Genau die Höchstlänge mit Leerraum darum herum ist erlaubt.
  assert.deepEqual(viewOf(good(), { owner: ` ${text(storageLimits.owner)} ` }).errors, {})
})

test('die übrigen Prüfungen bleiben', () => {
  assert.equal(viewOf(good(), { labelNumber: '0' }).errors.labelNumber, 'Die Etiketten-Nr. ist eine ganze Zahl grösser als 0.')
  assert.equal(viewOf(good(), { quantity: '1.234' }).errors.quantity, 'Die Menge ist eine Zahl ab 0 mit höchstens zwei Nachkommastellen.')
  assert.equal(viewOf(good(), { netWeight: 'schwer' }).errors.netWeight, 'Das Nettogewicht ist eine Zahl ab 0 mit höchstens zwei Nachkommastellen.')
  assert.equal(viewOf(good(), undefined).update, null)
})

test('«Neu» ist für inaktive und gelöschte Kunden gesperrt, für aktive und gesperrte nicht', () => {
  assert.equal(newGoodsLock({ isActive: true, isDeleted: false, isBlocked: false }), null)
  assert.equal(newGoodsLock({ isActive: true, isDeleted: false, isBlocked: true }), null)
  assert.equal(newGoodsLock({ isActive: false, isDeleted: false }), 'Der Kunde ist nicht aktiv; für ihn lassen sich keine Güter anlegen.')
  assert.equal(newGoodsLock({ isActive: true, isDeleted: true }), 'Der Kunde ist gelöscht; für ihn lassen sich keine Güter anlegen.')
  // Solange der Kunde nicht geladen ist, entscheidet der Server.
  assert.equal(newGoodsLock(undefined), null)
})
