import assert from 'node:assert/strict'
import test from 'node:test'
import { sharedWhileRunning } from '../sharedRequest.ts'

/** Anfrage, die erst auf Zuruf antwortet. */
function deferred() {
  let resolve
  let reject
  const promise = new Promise((ok, fail) => {
    resolve = ok
    reject = fail
  })
  return { promise, resolve, reject }
}

test('Zwei gleichzeitige Aufrufe (doppelter Effekt im StrictMode) senden eine Anfrage und erhalten dieselbe Liste (Nachprüfung 8)', async () => {
  const calls = []
  const pending = deferred()
  const open = sharedWhileRunning((scanFunction) => {
    calls.push(scanFunction)
    return pending.promise
  })
  const first = open(2)
  const second = open(2)
  assert.equal(first, second)
  pending.resolve({ id: 'liste-1' })
  assert.deepEqual(await Promise.all([first, second]), [{ id: 'liste-1' }, { id: 'liste-1' }])
  assert.deepEqual(calls, [2])
})

test('Andere Funktion: eigene Anfrage; nach der Antwort startet der nächste Aufruf neu', async () => {
  const calls = []
  const open = sharedWhileRunning(async (scanFunction) => {
    calls.push(scanFunction)
    return { scanFunction, call: calls.length }
  })
  const [store, dispose] = await Promise.all([open(2), open(3)])
  assert.deepEqual([store.scanFunction, dispose.scanFunction], [2, 3])
  const again = await open(2)
  assert.equal(again.call, 3)
  assert.deepEqual(calls, [2, 3, 2])
})

test('Ein Fehler geht an alle Wartenden und hält keinen Platz besetzt', async () => {
  let count = 0
  const pending = deferred()
  const open = sharedWhileRunning(() => {
    count += 1
    return count === 1 ? pending.promise : Promise.resolve('zweiter Versuch')
  })
  const first = open(1)
  const second = open(1)
  pending.reject(new Error('Keine Verbindung'))
  await assert.rejects(first, /Keine Verbindung/)
  await assert.rejects(second, /Keine Verbindung/)
  assert.equal(await open(1), 'zweiter Versuch')
  assert.equal(count, 2)
})
