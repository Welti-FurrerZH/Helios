import assert from 'node:assert/strict'
import test from 'node:test'
import {
  completionMessage,
  confirmationTitle,
  formatDateTime,
  freeFunctionTexts,
  newId,
  orderLineStates,
  orderNumberParts,
  parseQuantity,
  rowTone,
  scanConfirmations,
  scanFunctions,
  scannerPermissions,
  sortOrders,
  startPageOf,
  symbologyOfFormat,
  uncommittedHint,
  visibleMenu,
} from '../scannerLogic.ts'
import { pageOf, scannerPages } from '../pages.ts'

const { view, edit, delete: remove } = scannerPermissions

test('Menü zeigt nur Einträge mit Recht, in der heutigen Reihenfolge (WR-S06)', () => {
  assert.deepEqual(
    visibleMenu([view, edit, remove], scannerPages).map((entry) => entry.title),
    ['Aufträge', 'Hinzufügen', 'Einlagern', 'Entsorgen', 'Umlagern', 'Lagerinformation'],
  )
  assert.deepEqual(
    visibleMenu([view], scannerPages).map((entry) => entry.title),
    ['Aufträge', 'Lagerinformation'],
  )
  // Entsorgen verlangt das Recht «delete», die übrigen Buchungen «edit».
  assert.deepEqual(
    visibleMenu([view, remove], scannerPages).map((entry) => entry.key),
    ['orders', 'dispose', 'info'],
  )
  // Rechte anderer Masken zählen nicht.
  assert.deepEqual(visibleMenu(['warehouse.wms.tracking.view', 'warehouse.wms.scannersetup.edit'], scannerPages), [])
})

test('Startseite ist «Hinzufügen» wie heute, sonst der erste erlaubte Eintrag', () => {
  assert.equal(startPageOf([view, edit], scannerPages), 'add')
  assert.equal(startPageOf([view], scannerPages), 'orders')
  assert.equal(startPageOf([], scannerPages), null)
})

test('Seitenregister (Entwurf 6.2): jede Seite einmal, mit Komponente; eine weitere Seite ist eine Zeile', () => {
  assert.deepEqual(
    scannerPages.map((page) => [page.key, page.component.name]),
    [
      ['orders', 'OrdersPage'],
      ['add', 'AddPage'],
      ['storeIn', 'StoreInPage'],
      ['dispose', 'DisposePage'],
      ['transfer', 'TransferPage'],
      ['info', 'InfoPage'],
    ],
  )
  assert.equal(new Set(scannerPages.map((page) => page.key)).size, scannerPages.length)
  assert.equal(pageOf('dispose')?.title, 'Entsorgen')
  assert.equal(pageOf('unbekannt'), undefined)
  // Eine Seite von Teil 5 (TRO, Präfix warehouse.wms.tracking.) erscheint allein durch ihren Eintrag.
  const tracking = { key: 'tracking', title: 'Tracking', permission: 'warehouse.wms.tracking.edit', component: () => null }
  const withTracking = [...scannerPages, tracking]
  assert.deepEqual(
    visibleMenu([view, 'warehouse.wms.tracking.edit'], withTracking).map((entry) => entry.key),
    ['orders', 'info', 'tracking'],
  )
  assert.equal(startPageOf(['warehouse.wms.tracking.edit'], withTracking), 'tracking')
})

test('Aufträge nach Datum, dann Auftrags-Nr. und Etappe (WR-S30; heute wirkungslos, VF-S09)', () => {
  // Schreibweise des Servers «‹Block›-‹Nr›-M‹Etappe›» (`BookingFormat.OrderTask`), absichtlich ungeordnet: Die App
  // sortiert selbst und verlässt sich nicht auf die Reihenfolge des Servers.
  const orders = [
    { date: '2026-12-17', orderNumber: '150-00123-M1' },
    { date: '2026-12-16', orderNumber: '150-00123-M10' },
    { date: '2026-12-16', orderNumber: '151-00001-M1' },
    { date: '2026-12-16', orderNumber: '150-09001-M1' },
    { date: '2026-12-16', orderNumber: '150-00123-M2' },
  ]
  assert.deepEqual(
    sortOrders(orders).map((order) => `${order.date} ${order.orderNumber}`),
    [
      '2026-12-16 150-00123-M2',
      '2026-12-16 150-00123-M10',
      '2026-12-16 150-09001-M1',
      '2026-12-16 151-00001-M1',
      '2026-12-17 150-00123-M1',
    ],
  )
  // Die Eingabe bleibt unverändert.
  assert.equal(orders[0].orderNumber, '150-00123-M1')
  // Die Etappe zählt: Vorher las die App «150-00123-M2» als [150, 123] und liess sie weg.
  assert.deepEqual(orderNumberParts('150-00123-M2'), [150, 123, 2])
  assert.deepEqual(orderNumberParts('150-00123-m12'), [150, 123, 12])
  assert.deepEqual(orderNumberParts('150-00123'), [150, 123, 0])
  assert.equal(orderNumberParts('ohne Nummer'), null)
  assert.equal(orderNumberParts('20012-M10'), null)
})

test('Auftrag Einlagern: Hinweis auf Zeilen ohne Lagerplatz (WR-S37)', () => {
  assert.equal(uncommittedHint(0), null)
  assert.equal(uncommittedHint(-1), null)
  assert.equal(uncommittedHint(1), '1 Zeile ohne Lagerplatz – bitte Platz scannen und zwischenspeichern oder löschen')
  assert.equal(uncommittedHint(3), '3 Zeilen ohne Lagerplatz – bitte Platz scannen und zwischenspeichern oder löschen')
})

test('Farbe der Artikelzeile (WR-S32, WR-S37)', () => {
  assert.equal(rowTone(orderLineStates.open), 'open')
  assert.equal(rowTone(orderLineStates.complete), 'complete')
  assert.equal(rowTone(orderLineStates.committed), 'complete')
  assert.equal(rowTone(orderLineStates.over), 'over')
  assert.equal(rowTone(orderLineStates.foreign), 'over')
})

test('Menge: ganze Zahl 1 bis 9999, höchstens vier Ziffern (WR-S22)', () => {
  assert.equal(parseQuantity('1'), 1)
  assert.equal(parseQuantity(' 9999 '), 9999)
  assert.equal(parseQuantity('0'), null)
  assert.equal(parseQuantity('10000'), null)
  assert.equal(parseQuantity('2.5'), null)
  assert.equal(parseQuantity('-3'), null)
  assert.equal(parseQuantity(''), null)
  // Heute wurde «.» still zur bisherigen Menge und «2.7» auf 3 gerundet (`MoveInViewModel.cs:140-146`).
  assert.equal(parseQuantity('.'), null)
})

test('Kamera liefert die Symbologie mit (WR-S16; heute ohne Format, VF-S04)', () => {
  assert.equal(symbologyOfFormat('code_128'), 'CODE128')
  assert.equal(symbologyOfFormat('code_39'), 'CODE39')
  assert.equal(symbologyOfFormat('qr_code'), 'QRCODE')
  assert.equal(symbologyOfFormat('data_matrix'), 'DATAMATRIX')
  assert.equal(symbologyOfFormat('ean_13'), null)
})

test('Titel der Bestätigung wie heute (`OrderMoveOutViewModel.cs:342`, `:361`)', () => {
  assert.equal(confirmationTitle(scanConfirmations.overbooking), 'Warnung')
  assert.equal(confirmationTitle(scanConfirmations.foreignItem), 'Artikel Hinzufügen')
})

test('Texte der freien Funktionen: Platz nur bei Einlagern und Umlagern Eingang, Bild bei Entsorgen und Umlagern Ausgang', () => {
  assert.equal(freeFunctionTexts[scanFunctions.storeIn].needsTarget, true)
  assert.equal(freeFunctionTexts[scanFunctions.transferIn].needsTarget, true)
  assert.equal(freeFunctionTexts[scanFunctions.dispose].needsTarget, false)
  assert.equal(freeFunctionTexts[scanFunctions.dispose].showsPicture, true)
  assert.equal(freeFunctionTexts[scanFunctions.transferOut].showsPicture, true)
  assert.equal(freeFunctionTexts[scanFunctions.dispose].success, 'Entsorgung erfolgreich übermittelt')
  assert.equal(freeFunctionTexts[scanFunctions.transferOut].complete, 'Auslagern')
})

test('Kennung ohne randomUUID (unsicherer Kontext) ist eine UUID v4', () => {
  const fallback = { getRandomValues: (bytes) => bytes.fill(0xab) }
  const id = newId(fallback)
  assert.match(id, /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/)
  assert.equal(newId({ getRandomValues: () => new Uint8Array(16), randomUUID: () => 'fest' }), 'fest')
  assert.notEqual(newId(), newId())
})

test('Zeitpunkt als TT.MM.JJJJ HH:MM in Ortszeit («Offene Liste vom …»)', () => {
  const local = new Date(2026, 11, 16, 7, 5)
  assert.equal(formatDateTime(local.toISOString()), '16.12.2026 07:05')
  assert.equal(formatDateTime('kein Datum'), 'kein Datum')
})

test('Gebucht mit Warnungen von Teil 1: Erfolgstext, gelb, Warnungen als Zeilen (Abgleich W6)', () => {
  assert.deepEqual(completionMessage('Entsorgung erfolgreich übermittelt', []), { tone: 'success', text: 'Entsorgung erfolgreich übermittelt' })
  assert.deepEqual(
    completionMessage('Auftrag wurde erfolgreich ausgelagert', [{ message: 'Die Seriennummer S-1 hat kein Fach; der Bestand bleibt unverändert.' }, { message: ' ' }]),
    {
      tone: 'warning',
      text: 'Auftrag wurde erfolgreich ausgelagert',
      lines: ['Die Seriennummer S-1 hat kein Fach; der Bestand bleibt unverändert.'],
    },
  )
})
