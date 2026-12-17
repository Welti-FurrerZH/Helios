import assert from 'node:assert/strict'
import test from 'node:test'
import { dossierOptionsPath, orderAddDossierPageSize, orderAddDossierSearch, searchOrderAddDossiers } from '../orderAddApi.ts'

// Dossierauswahl der «Auftrag Schnellerfassung» (Nachzug OWN zur WMS-Welle W6, Befund P4 OA, WR-M31): die Route
// `project/dossiers/options` sucht nach der Kunden-Id des Lagerkunden und liefert sie je Dossier mit. Aufruf im
// Ordner `web/` mit `npm run -s test:wms`. Alle Werte sind erfunden.

const customerId = '30000000-0000-0000-0000-000000000001'

test('Pfad der Auswahl: Kunde, offene Dossiers und Seitengrösse immer, Suchtext und Bereich nur mit Wert', () => {
  const full = new URL(`http://h${dossierOptionsPath({ search: '2261104', customerId, departmentId: 'dep-1', pageSize: 50 })}`)
  assert.equal(full.pathname, '/project/dossiers/options')
  assert.equal(full.searchParams.get('search'), '2261104')
  assert.equal(full.searchParams.get('departmentId'), 'dep-1')
  assert.equal(full.searchParams.get('customerId'), customerId)
  assert.equal(full.searchParams.get('onlyOpen'), 'true')
  assert.equal(full.searchParams.get('pageSize'), '50')

  const bare = new URL(`http://h${dossierOptionsPath({ search: '', customerId, pageSize: 50 })}`)
  assert.equal(bare.searchParams.has('search'), false)
  assert.equal(bare.searchParams.has('departmentId'), false)
  assert.equal(bare.searchParams.has('branchId'), false)
  assert.equal(bare.searchParams.get('customerId'), customerId)

  const withBranch = new URL(`http://h${dossierOptionsPath({ search: '', customerId, departmentId: 'dep-1', branchId: 'br-1', pageSize: 50 })}`)
  assert.equal(withBranch.searchParams.get('branchId'), 'br-1')
})

test('Suche der Auswahl: schon mit der Wahl des Lagerkunden, ohne Suchtext (Original WCTX/OrderAdd:84-96, Nachzug OWN)', () => {
  // Ohne Kunde keine Suche.
  assert.equal(orderAddDossierSearch({ term: '', customerId: '', departmentId: 'dep-1', branchId: 'br-1' }), null)
  assert.equal(orderAddDossierSearch({ term: 'Lagerung', customerId: '', departmentId: '', branchId: '' }), null)

  // Mit Kunde: alle offenen Dossiers in Bereich und Sparte, auch ohne Suchtext.
  const all = orderAddDossierSearch({ term: '', customerId, departmentId: 'dep-1', branchId: 'br-1' })
  assert.deepEqual(all, { search: '', customerId, departmentId: 'dep-1', branchId: 'br-1', pageSize: orderAddDossierPageSize })
  const path = new URL(`http://h${dossierOptionsPath(all)}`)
  assert.equal(path.searchParams.has('search'), false)
  assert.equal(path.searchParams.get('customerId'), customerId)
  assert.equal(path.searchParams.get('branchId'), 'br-1')
  assert.equal(path.searchParams.get('onlyOpen'), 'true')

  // Der Suchtext grenzt nur ein (Nummer auch mit Punkten); leere Auswahl von Bereich und Sparte fällt weg.
  assert.deepEqual(orderAddDossierSearch({ term: '226.11.04.003', customerId, departmentId: '', branchId: '' }), {
    search: '2261104003',
    customerId,
    departmentId: undefined,
    branchId: undefined,
    pageSize: orderAddDossierPageSize,
  })
})

test('Antwort der Auswahl: Zustand als Zahl, fehlende Kunden-Id als null', async (t) => {
  const seen = []
  t.mock.method(globalThis, 'fetch', async (url) => {
    seen.push(String(url))
    const body = {
      items: [
        { id: 'd-1', number: 2261104003, name1: 'Lagerung', customerName: 'Muster AG', departmentId: 'dep-1', branchId: null, state: 'Open', closingDate: null, isActive: true, isDeleted: false, legacyId: null, customerId },
        { id: 'd-2', number: 2261104004, name1: 'Alt', customerName: '', departmentId: 'dep-1', branchId: null, state: 50, closingDate: null, isActive: true, isDeleted: false, legacyId: 7 },
      ],
      page: 1,
      pageSize: 50,
      totalCount: 2,
      totalPages: 1,
    }
    return new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } })
  })

  const page = await searchOrderAddDossiers({ search: 'lagerung', customerId, pageSize: 50 })

  assert.equal(seen.length, 1)
  assert.match(seen[0], /^\/api\/v1\/project\/dossiers\/options\?/)
  assert.match(seen[0], new RegExp(`customerId=${customerId}`))
  assert.deepEqual(
    page.items.map((item) => [item.id, item.state, item.customerId]),
    [
      ['d-1', 10, customerId],
      ['d-2', 50, null],
    ],
  )
  assert.equal(page.totalCount, 2)
})
