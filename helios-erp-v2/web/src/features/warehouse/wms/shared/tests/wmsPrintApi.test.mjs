import assert from 'node:assert/strict'
import { afterEach, test } from 'node:test'
import * as printApi from '../wmsPrintApi.ts'

// Druckaufrufe der WMS-Masken gegen die Routen, die Paket OD baut (`Api/Wms/Printing/WmsPrintController.cs`:
// delivery-notes, serial-labels, item-info-sheets, bin-labels, desk/capabilities). Das Artikelnummer-Etikett hat
// keine Route (FW-02, C-097) und darf hier nicht wieder auftauchen. Aufruf im Ordner `web/`:
//
//   node --import ./src/features/warehouse/customer-storage/tests/register.mjs --test "src/features/warehouse/wms/*/tests/*.test.mjs"
//
// Alle Werte sind erfunden; `fetch` ist ersetzt, es geht nichts ins Netz.

const odRoutes = new Set([
  '/api/v1/warehouse/wms/print/delivery-notes',
  '/api/v1/warehouse/wms/print/serial-labels',
  '/api/v1/warehouse/wms/print/item-info-sheets',
  '/api/v1/warehouse/wms/print/bin-labels',
])

const realFetch = globalThis.fetch
const calls = []

function answerWith(response) {
  globalThis.fetch = async (url, init) => {
    calls.push({ url: String(url), init })
    return response()
  }
}

const pdf = () =>
  new Response(new Blob(['%PDF-1.7'], { type: 'application/pdf' }), {
    status: 200,
    headers: {
      'Content-Type': 'application/pdf',
      'X-Helios-Warnings': JSON.stringify(['Fach ohne Platzcode']),
      'Content-Disposition': "attachment; filename*=UTF-8''Etiketten%20A.pdf",
    },
  })

afterEach(() => {
  globalThis.fetch = realFetch
  calls.length = 0
})

test('es gibt genau die Druckaufrufe, für die OD eine Route hat; kein Artikelnummer-Etikett', () => {
  const printers = Object.keys(printApi).filter((name) => name.startsWith('print')).sort()
  assert.deepEqual(printers, ['printBinLabels', 'printDeliveryNote', 'printInfoSheets', 'printSerialLabels'])
  assert.equal('printItemLabels' in printApi, false)
})

test('jeder Druckaufruf geht als POST an eine Route von OD und liefert PDF, Dateiname und Hinweise', async () => {
  answerWith(pdf)
  const results = [
    await printApi.printDeliveryNote('o-1', 't-1', true),
    await printApi.printSerialLabels(['s-1', 's-2'], false),
    await printApi.printInfoSheets({ clientId: 'c-1', withSerialNumbers: true }),
    await printApi.printBinLabels('l-1'),
  ]
  assert.equal(calls.length, 4)
  for (const call of calls) {
    assert.ok(odRoutes.has(call.url), `${call.url} ist keine Route von OD`)
    assert.equal(call.init.method, 'POST')
    assert.equal(call.init.headers['X-Helios-Request'], '1')
  }
  assert.deepEqual(JSON.parse(calls[1].init.body), { serialNumberIds: ['s-1', 's-2'], markPrinted: false })
  assert.deepEqual(JSON.parse(calls[2].init.body), { clientId: 'c-1', groupId: null, itemId: null, withSerialNumbers: true })
  for (const result of results) {
    assert.equal(result.fileName, 'Etiketten A.pdf')
    assert.deepEqual(result.warnings, ['Fach ohne Platzcode'])
    assert.equal(result.blob.type, 'application/pdf')
  }
})

test('die Fähigkeiten tragen die Vorgabe «Lieferschein ablegen» von OD', async () => {
  answerWith(() => Response.json({ paperSource: true, documentArchive: true, orderFacts: true, storeDeliveryNoteByDefault: false }))
  const capabilities = await printApi.getDeskCapabilities()
  assert.equal(calls[0].url, '/api/v1/warehouse/wms/desk/capabilities')
  assert.equal(capabilities.storeDeliveryNoteByDefault, false)
  assert.equal(capabilities.documentArchive, true)
})

test('eine Fehlerantwort wird zum ApiError mit Code und Meldung', async () => {
  answerWith(() => Response.json({ code: 'wms.print.too_many_labels', detail: 'Zu viele Etiketten.' }, { status: 422 }))
  await assert.rejects(printApi.printSerialLabels(['s-1'], false), (error) => error.status === 422 && error.code === 'wms.print.too_many_labels' && error.message === 'Zu viele Etiketten.')
})
