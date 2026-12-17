import assert from 'node:assert/strict'
import { readdirSync, readFileSync, statSync } from 'node:fs'
import test from 'node:test'
import { fileURLToPath } from 'node:url'
import { scannerSetupApi } from '../../admin/scannerSetupApi.ts'
import { scannerApi } from '../scannerApi.ts'

// Abgleich der Welle W6 (Teil 3): Jeder Aufruf der Scanner-App (S6) und der Maske «Handscanner» (S5) trifft eine Route,
// die ein Controller des Servers anbietet (S1 bis S5, dazu die Benutzer-Einstellungen von Teil 1). Gefunden hat der
// Abgleich so die Anzeige «Offene Umlagerungen» (`GET transfers/open-count`), deren Route S4 nach C-097 gestrichen hatte
// (404). Die Routen liest der Test aus den Attributen `[Route]` und `[Http…]` der Controller.

const root = new URL('../../../../../../../../', import.meta.url)
const deviceControllers = 'src/Modules/Helios.Modules.Warehouse/Helios.Modules.Warehouse.Api/Wms/Devices/'
const userSettingsController = 'src/Modules/Helios.Modules.Warehouse/Helios.Modules.Warehouse.Api/Wms/Clients/WmsClientsController.cs'

function csFiles(folder) {
  return readdirSync(folder).flatMap((name) => {
    const path = `${folder}/${name}`
    return statSync(path).isDirectory() ? csFiles(path) : name.endsWith('.cs') ? [path] : []
  })
}

const guid = '[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}'

/** Routen eines Controllers als { method, template, pattern } (Präfix der Klasse + Vorlage der Methode). */
function routesOf(file) {
  const text = readFileSync(file, 'utf8')
  const attribute = /\[Route\("([^"]*)"\)\]|\[Http(Get|Post|Put|Delete|Patch)(?:\("([^"]*)")?/g
  const routes = []
  let prefix = ''
  for (const match of text.matchAll(attribute)) {
    if (match[1] !== undefined) {
      prefix = match[1]
      continue
    }
    const template = [prefix, match[3] ?? ''].filter((part) => part.length > 0).join('/')
    const segments = template.split('/').map((segment) => {
      if (/^\{[^}]+:guid\}$/.test(segment)) {
        return guid
      }
      return /^\{[^}]+\}$/.test(segment) ? '[^/]+' : segment.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')
    })
    routes.push({ method: match[2].toUpperCase(), template, pattern: new RegExp(`^/${segments.join('/')}$`) })
  }
  return routes
}

const serverRoutes = [...csFiles(fileURLToPath(new URL(deviceControllers, root))), fileURLToPath(new URL(userSettingsController, root))].flatMap(
  routesOf,
)

/** Ruft jede Funktion eines Aufruf-Objekts mit Platzhaltern auf und sammelt Methode und Adresse der Anfragen. */
async function requestsOf(client) {
  const sent = []
  const original = globalThis.fetch
  globalThis.fetch = async (url, init) => {
    sent.push({ method: init?.method ?? 'GET', path: String(url).split('?')[0] })
    return new Response('{}', { status: 200, headers: { 'Content-Type': 'application/json' } })
  }
  try {
    const id = '5ca00000-0000-4000-8000-000000000001'
    for (const [name, call] of Object.entries(client)) {
      if (typeof call === 'function') {
        await call(id, id, id)
        sent.at(-1).name = name
      }
    }
  } finally {
    globalThis.fetch = original
  }
  return sent
}

test('Server hat Routen für alle Pakete der Scanner-App gelesen (S1 bis S5)', () => {
  const templates = serverRoutes.map((route) => `${route.method} ${route.template}`)
  for (const expected of [
    'GET api/v1/warehouse/wms/scanner/context',
    'POST api/v1/warehouse/wms/scanner/drafts/{draftId:guid}/scans',
    'GET api/v1/warehouse/wms/scanner/orders',
    'PUT api/v1/warehouse/wms/scanner/drafts/{draftId:guid}/item',
    'GET api/v1/warehouse/wms/scanner/info',
    'DELETE api/v1/warehouse/wms/scanner/setup/locks/{taskId:guid}/{direction}',
    'GET api/v1/warehouse/wms/users/order-groups',
  ]) {
    assert.ok(templates.includes(expected), `fehlt: ${expected}`)
  }
})

test('Jeder Aufruf der Scanner-App trifft eine Route des Servers (Abgleich W6, «Offene Umlagerungen» entfernt)', async () => {
  const requests = (await requestsOf(scannerApi)).filter((request) => request.path.startsWith('/api/v1/warehouse/'))
  assert.ok(requests.length >= 19, `nur ${requests.length} Aufrufe gesammelt`)
  const missing = requests.filter((request) => !serverRoutes.some((route) => route.method === request.method && route.pattern.test(request.path)))
  assert.deepEqual(
    missing.map((request) => `${request.name}: ${request.method} ${request.path}`),
    [],
  )
  assert.ok(!('openTransfers' in scannerApi), 'GET transfers/open-count ist nach C-097 gestrichen (S4)')
})

test('Jeder Aufruf der Maske «Handscanner» trifft eine Route des Servers', async () => {
  const requests = await requestsOf(scannerSetupApi)
  const missing = requests.filter((request) => !serverRoutes.some((route) => route.method === request.method && route.pattern.test(request.path)))
  assert.deepEqual(
    missing.map((request) => `${request.name}: ${request.method} ${request.path}`),
    [],
  )
})
