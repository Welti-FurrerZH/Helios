import assert from 'node:assert/strict'
import { randomUUID } from 'node:crypto'
import test from 'node:test'
import { storageLimits } from '../shared/storageFormat.ts'
import { customerLimitText, emptyStorageSearchForm, storageSearchLimits, storageSearchParamsOf, storageSearchTarget } from '../storage/storageSearchForm.ts'

// Grenzen der Suche der Maske «Kundenlager» (Nachprüfung W4, Punkt 6): Jeder Kunde steht in der Adresse des
// GET; die Anfragezeile des Servers fasst 8192 Byte. Die Maske begrenzt Kunden und Länge und meldet es selbst.

const capabilities = { invoiceSearch: true }
const customers = (count) => Array.from({ length: count }, (_, index) => ({ id: randomUUID(), label: `Kunde ${index + 1}` }))

/** Alle Kriterien gesetzt, Texte in voller Länge. */
const fullForm = (customerCount, letter = 'a') => ({
  departmentId: randomUUID(),
  branchId: randomUUID(),
  orderNumberFrom: '300-00001',
  orderNumberTo: '399-99999',
  taskDateFrom: '2020-01-01',
  taskDateTo: '2026-12-31',
  title: letter.repeat(storageLimits.searchText),
  invoiceNumberFrom: '100000000000001',
  invoiceNumberTo: '999999999999999',
  dossier: { id: randomUUID(), label: '226.11.04.003 Muster' },
  responsibleUserId: randomUUID(),
  externalUserId: randomUUID(),
  owner: letter.repeat(storageLimits.searchText),
  goodNumber: '142461',
  customers: customers(customerCount),
})

/** Anfragezeile, wie sie beim Server ankommt. */
const requestLine = (params) => `GET ${storageSearchTarget(params)} HTTP/1.1\r\n`

test('die leere Suche hat keine Kunden und bleibt kurz', () => {
  const params = storageSearchParamsOf(emptyStorageSearchForm(''), capabilities)
  assert.equal(typeof params, 'object')
  assert.equal(params.customerIds, undefined)
  assert.equal(storageSearchTarget(params), '/api/v1/warehouse/customer-storage/orders?page=1&pageSize=50')
})

test('die Höchstzahl Kunden mit allen übrigen Kriterien passt in die Anfragezeile', () => {
  assert.equal(storageSearchLimits.customers, 100)
  const params = storageSearchParamsOf(fullForm(storageSearchLimits.customers), capabilities)
  assert.equal(typeof params, 'object')
  assert.equal(params.customerIds.length, 100)
  assert.ok(requestLine(params).length <= storageSearchLimits.requestLine, `Anfragezeile ${requestLine(params).length} Byte`)
})

test('ein Kunde über der Höchstzahl wird mit eigener Meldung abgelehnt', () => {
  const message = storageSearchParamsOf(fullForm(storageSearchLimits.customers + 1), capabilities)
  assert.equal(message, `${customerLimitText} Gewählt sind 101; bitte Kunden entfernen.`)
  assert.equal(customerLimitText, 'Höchstens 100 Kunden je Suche.')
})

test('die frühere Grenze von 200 Kunden sprengte die Anfragezeile', () => {
  const params = storageSearchParamsOf({ ...emptyStorageSearchForm(''), customers: customers(100) }, capabilities)
  const withTwoHundred = { ...params, customerIds: customers(200).map((customer) => customer.id) }
  assert.ok(requestLine(withTwoHundred).length > storageSearchLimits.requestLine)
})

test('sprengen lange Texte mit Sonderzeichen die Adresse, meldet es die Maske statt des Servers', () => {
  // Ein «€» belegt in der Adresse neun Zeichen (%E2%82%AC).
  const message = storageSearchParamsOf(fullForm(storageSearchLimits.customers, '€'), capabilities)
  assert.equal(message, 'Die Suche enthält zu viele Angaben für eine Anfrage: bitte weniger Kunden wählen oder Auftragstitel und Eigentümer kürzen.')
  // Mit weniger Kunden geht dieselbe Suche.
  const params = storageSearchParamsOf(fullForm(20, '€'), capabilities)
  assert.equal(typeof params, 'object')
  assert.ok(requestLine(params).length <= storageSearchLimits.requestLine)
})

test('jede angenommene Suche passt in die Anfragezeile, auch beim Blättern', () => {
  for (const letter of ['a', 'ä', '€']) {
    for (const count of [0, 1, 40, 60, 80, 100]) {
      const params = storageSearchParamsOf(fullForm(count, letter), capabilities)
      if (typeof params === 'string') {
        continue
      }
      const lastPage = { ...params, page: 999_999 }
      assert.ok(requestLine(lastPage).length <= storageSearchLimits.requestLine, `${count} Kunden, «${letter}»: ${requestLine(lastPage).length} Byte`)
    }
  }
})

test('die übrigen Prüfungen der Eingaben bleiben', () => {
  const empty = emptyStorageSearchForm('')
  assert.equal(storageSearchParamsOf({ ...empty, orderNumberFrom: 'abc' }, capabilities), 'Die Auftr.-Nr. ist keine Nummer (z. B. 300-00001).')
  assert.equal(storageSearchParamsOf({ ...empty, invoiceNumberFrom: 'x' }, capabilities), 'Die Re.-Nr. ist keine Nummer.')
  assert.equal(storageSearchParamsOf({ ...empty, goodNumber: '-1' }, capabilities), 'Die Objekt-Nr. ist keine Nummer.')
  assert.equal(storageSearchParamsOf({ ...empty, taskDateFrom: '2026-02-01', taskDateTo: '2026-01-01' }, capabilities), 'Das Etappendatum «bis» liegt vor dem Datum «von».')
  // Ohne angeschlossene Rechnungen bleibt die Re.-Nr. unbeachtet.
  assert.equal(storageSearchParamsOf({ ...empty, invoiceNumberFrom: 'x' }, { invoiceSearch: false }).invoiceNumberFrom, undefined)
  assert.equal(storageSearchParamsOf({ ...empty, orderNumberFrom: '300-00001' }, capabilities).orderNumberFrom, 30000001)
})
