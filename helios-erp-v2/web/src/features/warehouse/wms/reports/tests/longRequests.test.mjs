import assert from 'node:assert/strict'
import test from 'node:test'
import { api, ApiError, defaultApiTimeoutMs, maxApiTimeoutMs, requestTimeoutMs } from '../../../../../lib/api.ts'
import { wmsReportsApi, wmsReportTimeoutMs } from '../wmsReportsApi.ts'

// Lange Aufrufe der «Lager-Auswertungen» (Nachzug OWN zur WMS-Welle W6, Abgleich T2, OW 11): `api` nimmt eine Frist je
// Aufruf an (Vorgabe unverändert 30 s); Seiten und Excel-Export der Auswertungen warten zehn Minuten, weil der Server
// je Seite die ganze Tabelle bis `MaxExportRows` rechnet. Aufruf im Ordner `web/` mit `npm run -s test:wms`.

const excelType = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'

/** Merkt sich die Fristen, mit denen `AbortSignal.timeout` gerufen wird, und die Pfade der Abrufe. */
function watch(t, respond) {
  const timeouts = []
  const paths = []
  const original = AbortSignal.timeout.bind(AbortSignal)
  t.mock.method(AbortSignal, 'timeout', (ms) => {
    timeouts.push(ms)
    return original(ms)
  })
  t.mock.method(globalThis, 'fetch', async (url) => {
    paths.push(String(url))
    return respond(String(url))
  })
  return { timeouts, paths }
}

const json = (body) => new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } })

const filter = { clientId: 'c-1', allClients: false, date: '2026-12-16', from: null, to: null, orderNumber: null, serialOrder: null, distanceId: null }

test('Frist eines Aufrufs: Vorgabe 30 s, eigene Frist aufgerundet und höchstens eine Stunde', () => {
  assert.equal(defaultApiTimeoutMs, 30_000)
  assert.equal(requestTimeoutMs(), 30_000)
  assert.equal(requestTimeoutMs(600_000), 600_000)
  assert.equal(requestTimeoutMs(1.2), 2)
  assert.equal(requestTimeoutMs(10 ** 10), maxApiTimeoutMs)
  for (const unusable of [0, -1, Number.NaN, Number.POSITIVE_INFINITY]) {
    assert.equal(requestTimeoutMs(unusable), 30_000, String(unusable))
  }
  assert.equal(wmsReportTimeoutMs, 600_000)
})

test('api: ohne Angabe 30 s, mit timeoutMs die eigene Frist', async (t) => {
  const { timeouts } = watch(t, () => json({ ok: true }))

  await api('/irgendwo')
  await api('/lang', { method: 'POST', body: {}, timeoutMs: 120_000 })

  assert.deepEqual(timeouts, [30_000, 120_000])
})

test('Lager-Auswertungen: Seite und Excel mit der langen Frist, Definitionen und Lagerkunden mit der Vorgabe', async (t) => {
  const { timeouts, paths } = watch(t, (url) => {
    if (url.endsWith('/excel')) {
      return new Response(new Uint8Array([80, 75, 3, 4]), {
        status: 200,
        headers: { 'Content-Type': excelType, 'Content-Disposition': "attachment; filename*=UTF-8''L01%20Test.xlsx" },
      })
    }
    if (url.endsWith('/page')) {
      return json({ kind: 1, columns: [], rows: [], totalCount: 0, totals: null, notes: [] })
    }
    return json([])
  })

  await wmsReportsApi.definitions()
  await wmsReportsApi.clients()
  await wmsReportsApi.page(1, filter, 1)
  const file = await wmsReportsApi.excel(1, filter)

  assert.deepEqual(paths, [
    '/api/v1/warehouse/wms/reports',
    '/api/v1/warehouse/wms/reports/clients',
    '/api/v1/warehouse/wms/reports/1/page',
    '/api/v1/warehouse/wms/reports/1/excel',
  ])
  assert.deepEqual(timeouts, [30_000, 30_000, 600_000, 600_000])
  assert.equal(file.fileName, 'L01 Test.xlsx')
  assert.equal(file.blob.type, excelType)
})

test('Excel: abgelaufene Frist und fehlende Verbindung als Fehler der API', async (t) => {
  let failure = new DOMException('Frist abgelaufen', 'TimeoutError')
  watch(t, () => {
    throw failure
  })

  await assert.rejects(wmsReportsApi.excel(1, filter), (error) => error instanceof ApiError && error.code === 'helios.technical.timeout')
  failure = new TypeError('fetch failed')
  await assert.rejects(wmsReportsApi.excel(1, filter), (error) => error instanceof ApiError && error.code === 'helios.technical.unreachable')
})
