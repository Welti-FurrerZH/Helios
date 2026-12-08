import assert from 'node:assert/strict'
import test from 'node:test'
import { droppedSelectionText, readSelectableAgain, reconcileSelection } from '../storage/selectionRefresh.ts'

// Güter der «Auswahl» nach einem Konflikt auffrischen (Nachprüfung W4, Punkt 2): Versionsmarke und Felder
// kommen neu vom Server; was nicht mehr wählbar ist, fällt weg und wird gemeldet.

const good = (number, version = 1, extra = {}) => ({
  id: `good-${number}`,
  uniqueNumber: number,
  labelNumber: number,
  description: `Gut ${number}`,
  owner: '',
  quantity: 1,
  netWeight: 0,
  version,
  ...extra,
})

/** «Auswahl» des Servers: sortiert nach Etiketten-Nr.; die Suche trifft Nr. und Etiketten-Nr. genau und Texte als Teilwort. */
function server(goods, pageSize) {
  const calls = []
  const read = async (search, page) => {
    calls.push([search, page])
    const hits = search === '' ? goods : goods.filter((entry) => String(entry.uniqueNumber) === search || String(entry.labelNumber) === search || entry.description.includes(search))
    const totalPages = Math.max(1, Math.ceil(hits.length / pageSize))
    return { items: hits.slice((page - 1) * pageSize, page * pageSize), page, pageSize, totalCount: hits.length, totalPages }
  }
  return { read, calls }
}

test('ohne Güter keine Abfrage', async () => {
  const { read, calls } = server([good(1)], 200)
  assert.equal((await readSelectableAgain(read, [])).size, 0)
  assert.deepEqual(calls, [])
})

test('passt die «Auswahl» auf eine Seite, genügt eine Abfrage; die neue Versionsmarke kommt mit', async () => {
  const { read, calls } = server([good(1, 5), good(2, 1), good(3, 1)], 200)
  const fresh = await readSelectableAgain(read, [good(1, 4), good(3, 1), good(9, 1)])
  assert.deepEqual(calls, [['', 1]])
  assert.equal(fresh.get('good-1')?.version, 5)
  assert.equal(fresh.has('good-3'), true)
  assert.equal(fresh.has('good-9'), false)
})

test('wenige Güter in einer langen «Auswahl» werden über ihre Nr. gesucht', async () => {
  const all = Array.from({ length: 50 }, (_, index) => good(index + 1, 2))
  const { read, calls } = server(all, 10)
  const fresh = await readSelectableAgain(read, [good(3, 1), good(47, 1), good(99, 1)])
  assert.equal(fresh.get('good-3')?.version, 2)
  assert.equal(fresh.get('good-47')?.version, 2)
  assert.equal(fresh.has('good-99'), false)
  assert.deepEqual(calls[0], ['', 1])
  assert.deepEqual(new Set(calls.slice(1).map(([search]) => search)), new Set(['47', '99']))
  assert.equal(calls.length, 3)
})

test('trifft die Suche über die Nr. viele Texte, liest sie weitere Seiten, bis das Gut gefunden ist', async () => {
  // 30 Güter tragen «777» in der Beschreibung und stehen vor dem gesuchten Gut Nr. 777.
  const noise = Array.from({ length: 30 }, (_, index) => good(index + 1, 1, { description: `Karton 777/${index}` }))
  const target = good(777, 3)
  const { read, calls } = server([...noise, target], 10)
  const fresh = await readSelectableAgain(read, [good(777, 1)])
  assert.equal(fresh.get('good-777')?.version, 3)
  assert.deepEqual(calls, [['', 1], ['777', 1], ['777', 2], ['777', 3], ['777', 4]])
})

test('viele Güter in einer kurzen «Auswahl» werden seitenweise gelesen, nur so weit wie nötig', async () => {
  const all = Array.from({ length: 35 }, (_, index) => good(index + 1, 7))
  const { read, calls } = server(all, 10)
  const chosen = Array.from({ length: 18 }, (_, index) => good(index + 1, 1))
  const fresh = await readSelectableAgain(read, chosen)
  assert.equal(fresh.size, 18)
  assert.deepEqual(calls, [['', 1], ['', 2]])
})

test('der Abgleich führt Versionsmarke und Felder nach, behält die Reihenfolge und nennt Entfallene', () => {
  const added = [good(3, 1), good(1, 4), good(2, 1)]
  const fresh = new Map([
    ['good-1', good(1, 5, { description: 'Sofa, drei Plätze', netWeight: 42.5 })],
    ['good-3', good(3, 1)],
  ])
  const result = reconcileSelection(added, fresh)
  assert.deepEqual(result.kept.map((entry) => entry.id), ['good-3', 'good-1'])
  assert.equal(result.kept[1].version, 5)
  assert.equal(result.kept[1].description, 'Sofa, drei Plätze')
  assert.equal(result.kept[1].netWeight, 42.5)
  assert.deepEqual(result.dropped.map((entry) => entry.id), ['good-2'])
  assert.equal(result.changed, 1)
})

test('nach dem Auffrischen trägt die «neu»-Zeile die Versionsmarke, die der Server erwartet', async () => {
  // Ablauf des Befunds: Gut gewählt (Version 1), danach in «Güter» geändert (Version 2) – Speichern meldet 409.
  const { read } = server([good(8, 2, { description: 'ergänzt' })], 200)
  const added = [good(8, 1)]
  const refreshed = reconcileSelection(added, await readSelectableAgain(read, added))
  assert.equal(refreshed.kept[0].version, 2)
  assert.deepEqual(refreshed.dropped, [])
})

test('Meldung zu entfallenen Gütern', () => {
  assert.equal(droppedSelectionText([]), null)
  assert.equal(
    droppedSelectionText([good(7)]),
    '1 Gut der «Auswahl» ist nicht mehr wählbar (inzwischen eingelagert, transferiert, gelöscht oder ohne Menge) und wurde aus der Tabelle genommen: 7 – Gut 7',
  )
  const many = Array.from({ length: 10 }, (_, index) => good(index + 1))
  const text = droppedSelectionText(many)
  assert.match(text, /^10 Güter der «Auswahl» sind nicht mehr wählbar/)
  assert.match(text, / · und 2 weitere$/)
})
