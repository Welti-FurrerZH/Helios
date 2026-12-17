import assert from 'node:assert/strict'
import test from 'node:test'
import { availableCell, furnitureCommit, furnitureDraftOf, hasMoreDossiers, offeredDossiers, orderArea, wmsTaskLabel } from '../wmsOrderRules.ts'

// Reine Regeln des Reiters «Möbel» und der «Auftrag Schnellerfassung» (WMS-Welle W6, Paket OA; Entwurf Teil 2 4.5,
// 4.6). Aufruf im Ordner `web/` mit dem Lader des Kundenlagers (ergänzt die Endung `.ts`):
//
//   node --import ./src/features/warehouse/customer-storage/tests/register.mjs --test "src/features/warehouse/wms/orders/tests/*.test.mjs"
//
// Alle Werte sind erfunden.

const line = (change = {}) => ({
  lineId: 'l-1',
  taskId: 't-1',
  itemId: 'i-1',
  itemNumber: 'K-100',
  itemName: 'Sofa',
  hasSerialNumbers: false,
  hasAssetNumber: false,
  lineTypeNumber: 1,
  quantity: 2,
  deliveredQuantity: 0,
  unitPrice: 10,
  room: 'Salon',
  state: 15,
  isAdditional: false,
  hints: [],
  ...change,
})

test('Möbel: unverändert speichert nichts, Ungültiges wird genannt', () => {
  const sofa = line()
  assert.deepEqual(furnitureCommit(sofa, furnitureDraftOf(sofa)), { kind: 'unchanged' })
  assert.deepEqual(furnitureCommit(sofa, { ...furnitureDraftOf(sofa), room: ' Salon ' }), { kind: 'unchanged' })
  assert.equal(furnitureCommit(sofa, { ...furnitureDraftOf(sofa), quantity: '0' }).kind, 'invalid')
  assert.equal(furnitureCommit(sofa, { ...furnitureDraftOf(sofa), unitPrice: '1.234' }).kind, 'invalid')
})

test('Möbel: die Dauer des Portals geht beim Ändern einer Zeile unverändert zurück', () => {
  const withDuration = line({ duration: 6 })
  const result = furnitureCommit(withDuration, { ...furnitureDraftOf(withDuration), quantity: '3' })
  assert.equal(result.kind, 'save')
  assert.deepEqual(result.input, { itemId: 'i-1', quantity: 3, lineTypeNumber: 1, room: 'Salon', unitPrice: 10, duration: 6 })
  // Ohne Dauer (oder solange der Server sie nicht mitgibt) bleibt sie leer.
  assert.equal(furnitureCommit(line(), { ...furnitureDraftOf(line()), quantity: '3' }).input.duration, null)
})

test('Möbel: Wechsel der Auswahl und danach Verlassen der Zeile speichern nur einmal', () => {
  const sofa = line()
  const draft = { ...furnitureDraftOf(sofa), lineTypeNumber: 2 }
  const first = furnitureCommit(sofa, draft)
  assert.equal(first.kind, 'save')
  // Die Zeile ist noch nicht neu gelesen; dieselbe Eingabe ist unterwegs.
  assert.deepEqual(furnitureCommit(sofa, draft, first.input), { kind: 'unchanged' })
  // Eine weitere Änderung geht trotzdem.
  assert.equal(furnitureCommit(sofa, { ...draft, room: 'Küche' }, first.input).kind, 'save')
})

test('Verfügbar: Wert des Servers, sonst ein Strich (nie die Summe der Fachhinweise)', () => {
  assert.equal(availableCell({ available: 1250.5 }).text.replace(/['’]/g, "'"), "1'250.5")
  assert.equal(availableCell({ available: 0 }).text, '0')
  assert.equal(availableCell({}).text, '–')
  assert.equal(availableCell({ available: null }).text, '–')
  assert.doesNotMatch(availableCell({}).title, /noch nicht/)
})

const dossier = (change = {}) => ({
  id: 'd-1',
  number: 2261104003,
  name1: 'Umzug',
  customerName: 'Muster AG',
  departmentId: 'dep-1',
  branchId: 'br-1',
  state: 0,
  closingDate: null,
  isActive: true,
  isDeleted: false,
  legacyId: null,
  customerId: 'c-1',
  ...change,
})

test('Dossiers: nur nach Kunden-Id, nie nach Name; Sparte grenzt ein (WR-M31, Nachzug OWN)', () => {
  const customer = { customerId: 'c-1' }
  // Umbenannter Kunde: mit Id gefunden; gleichnamiger fremder Kunde und Dossier ohne Kunde ausgeschlossen.
  const byId = offeredDossiers(
    [dossier({ customerName: 'Muster AG (alt)' }), dossier({ id: 'd-2', customerId: 'c-9' }), dossier({ id: 'd-6', customerId: null })],
    customer,
    'br-1',
  )
  assert.deepEqual(byId.offered.map((entry) => entry.id), ['d-1'])
  assert.equal(byId.hidden, 2)
  // Sparte: andere Sparte ausgeblendet, Dossier ohne Sparte und Maske ohne Sparte zeigen.
  const byBranch = offeredDossiers([dossier(), dossier({ id: 'd-4', branchId: 'br-2' }), dossier({ id: 'd-5', branchId: null })], customer, 'br-1')
  assert.deepEqual(byBranch.offered.map((entry) => entry.id), ['d-1', 'd-5'])
  assert.equal(byBranch.hidden, 1)
  assert.equal(offeredDossiers([dossier({ id: 'd-4', branchId: 'br-2' })], customer, '').hidden, 0)
})

test('Dossiers: Hinweis auf weitere Treffer nur, wenn die Route mehr kennt als die Seite zeigt (Nachzug OWN)', () => {
  assert.equal(hasMoreDossiers(undefined), false)
  assert.equal(hasMoreDossiers({ items: [dossier()], totalCount: 1 }), false)
  assert.equal(hasMoreDossiers({ items: [], totalCount: 0 }), false)
  assert.equal(hasMoreDossiers({ items: [dossier(), dossier({ id: 'd-2' })], totalCount: 51 }), true)
})

test('Bereich des Auftrags: ohne Dossier der des Lagerkunden (Monatsdossier), sonst der des Dossiers', () => {
  const client = { departmentId: 'dep-7', branchId: 'br-7' }
  assert.deepEqual(orderArea(null, client), { departmentId: 'dep-7', branchId: 'br-7', isMonthDossier: true })
  assert.deepEqual(orderArea(dossier(), client), { departmentId: 'dep-1', branchId: 'br-1', isMonthDossier: false })
})

test('Lieferschein WMS: Etappe mit Auftragsnummer wie überall in Helios (Abgleich W6)', () => {
  assert.equal(wmsTaskLabel({ orderNumber: 30000001, taskNumber: 2, taskName: 'Rücknahme' }), '300-00001-M2 Rücknahme')
  assert.equal(wmsTaskLabel({ orderNumber: 15000123, taskNumber: 1, taskName: '  ' }), '150-00123-M1')
  assert.equal(wmsTaskLabel({ orderNumber: 0, taskNumber: 1, taskName: '' }), '0-M1', 'ohne gültige Nummer die Zahl')
})
