import assert from 'node:assert/strict'
import test from 'node:test'
import { todayIso } from '../../../../../lib/format.ts'
import { formatReportCell, isIdentifierColumn, isNumericColumn, reportClientOptions } from '../reportFormat.ts'
import { defaultForm, previousDay, toFilter } from '../reportSelections.ts'
import { wmsReportFilterFields, wmsReportValueKinds, wmsSerialOrderFilters, wmsStockHistoryReportKind } from '../wmsReportsApi.ts'

// Nachprüfung W6 (Paket OW): Punkt 1 Dossier- und Auftragsnummern in ihrer Schreibweise, Punkt 2 Auftrags-Nr. wie
// überall in Helios, Hinweis zu L04 (Vorgabe-Stichtag gestern).

const integer = (key) => ({ key, kind: wmsReportValueKinds.integer })

test('Dossier- und Auftragsnummer erscheinen in ihrer Schreibweise, nicht als Zahl mit Trennzeichen', () => {
  assert.equal(formatReportCell(2261104003, integer('dossierNumber')), '226.11.04.003')
  assert.equal(formatReportCell(30000001, integer('orderNumber')), '300-00001')
  assert.equal(formatReportCell(15000123, integer('orderNumber')), '150-00123')
  assert.equal(formatReportCell(null, integer('orderNumber')), '')
  assert.equal(formatReportCell('–', integer('orderNumber')), '–', 'Text des Servers bleibt')
})

test('Mengen bleiben Zahlen mit Tausender-Trennzeichen und rechtsbündig, Nummern links', () => {
  const quantity = integer('quantity')
  assert.equal(formatReportCell(2261104003, quantity), new Intl.NumberFormat('de-CH', { maximumFractionDigits: 0 }).format(2261104003))
  assert.equal(isNumericColumn(quantity), true)
  assert.equal(isIdentifierColumn(quantity), false)
  assert.equal(isNumericColumn(integer('dossierNumber')), false)
  assert.equal(isNumericColumn(integer('orderNumber')), false)
  assert.equal(isIdentifierColumn(integer('orderNumber')), true)
  assert.equal(isIdentifierColumn(integer('constructor')), false, 'nur die zwei Schlüssel')
  assert.equal(formatReportCell('2026-12-15', { key: 'date', kind: wmsReportValueKinds.date }), '15.12.2026')
})

const definition = (filters) => ({ kind: 16, code: 'L16', title: '', legacyWorkbook: '', filters, columns: [], hasDynamicColumns: false, description: '' })

const form = (orderNumber) => ({
  clientId: 'c1',
  date: todayIso(),
  from: '2026-12-01',
  to: '2026-12-15',
  orderNumber,
  serialOrder: wmsSerialOrderFilters.all,
  distanceId: null,
})

test('Auftrags-Nr. nimmt «300-00001», «300-1» und «30000001» an', () => {
  const l16 = definition([wmsReportFilterFields.client, wmsReportFilterFields.period, wmsReportFilterFields.orderNumber])
  for (const text of ['300-00001', '300-1', ' 300 - 00001 ', '30000001']) {
    const { filter, problems } = toFilter(l16, form(text))
    assert.deepEqual(problems, [], text)
    assert.equal(filter.orderNumber, 30000001, text)
  }
  assert.equal(toFilter(l16, form('')).filter.orderNumber, null, 'leer = alle Aufträge')
  for (const text of ['abc', '300-', '0', '300-123456']) {
    const { filter, problems } = toFilter(l16, form(text))
    assert.equal(filter.orderNumber, null, text)
    assert.equal(problems.length, 1, text)
    assert.match(problems[0], /Auftrags-Nr\./)
  }
})

test('Auftrags-Nr. zählt nur in Auswertungen mit diesem Feld', () => {
  const l12 = definition([wmsReportFilterFields.client, wmsReportFilterFields.period])
  const { filter, problems } = toFilter(l12, form('abc'))
  assert.deepEqual(problems, [])
  assert.equal(filter.orderNumber, null)
})

test('L04 schlägt gestern als Stichtag vor, die übrigen heute', () => {
  const today = todayIso()
  assert.equal(defaultForm(null, wmsStockHistoryReportKind).date, previousDay(today))
  assert.equal(defaultForm(null, 5).date, today)
  assert.equal(defaultForm('c1').date, today)
  assert.equal(defaultForm('c1').clientId, 'c1')
})

test('Vortag über Monats-, Jahres- und Schaltjahresgrenzen', () => {
  assert.equal(previousDay('2026-12-16'), '2026-12-15')
  assert.equal(previousDay('2026-03-01'), '2026-02-28')
  assert.equal(previousDay('2028-03-01'), '2028-02-29')
  assert.equal(previousDay('2027-01-01'), '2026-12-31')
  assert.equal(previousDay('kein Datum'), 'kein Datum')
})

// Abgleich W6 (OL mit OW): Die Lagerkunden kommen über die Route der Listen (Recht der Listen allein), beschriftet wie
// der Baustein ClientFilter; Dossier- und Auftragsnummern liefert OL in L12, L13 und L16 schon als Text.

test('Lagerkunden der Filterzeile wie im Baustein ClientFilter beschriftet, inaktive gekennzeichnet', () => {
  const options = reportClientOptions([
    { id: 'c1', number: 4711, abbreviation: 'MUS', name: 'Museum Muster', isActive: true },
    { id: 'c2', number: 12, abbreviation: '', name: 'Galerie Beispiel', isActive: false },
  ])
  assert.deepEqual(options, [
    { id: 'c1', label: 'MUS – Museum Muster (4711)' },
    { id: 'c2', label: 'Galerie Beispiel (12) (inaktiv)' },
  ])
  assert.deepEqual(reportClientOptions([]), [])
})

test('Nummern, die der Server schon als Text schreibt, bleiben unverändert und links', () => {
  const text = (key) => ({ key, kind: wmsReportValueKinds.text })
  assert.equal(formatReportCell('202.63.03.1234', text('dossierNumber')), '202.63.03.1234')
  assert.equal(formatReportCell('150-00123', text('orderNumber')), '150-00123')
  assert.equal(isIdentifierColumn(text('orderNumber')), true)
  assert.equal(isNumericColumn(text('orderNumber')), false)
})
