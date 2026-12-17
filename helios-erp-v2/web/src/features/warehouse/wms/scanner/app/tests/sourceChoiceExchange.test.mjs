import assert from 'node:assert/strict'
import test from 'node:test'
import { exchangeScan, maxScanRounds, newSourceKeyReader, readSourceKey } from '../scanExchange.ts'
import { burstGapMs } from '../scanGuard.ts'
import { scanConfirmations, scanVerdicts, sourceChoiceRule } from '../scannerLogic.ts'

// Fachwahl am Gerät (W6b), Ablauf in der App: derselbe Scan geht mit dem gewählten Fach, der Menge und der Bestätigung
// erneut an den Server (gleiche `scanId`), und der Dialog «Aus welchem Fach?» wählt das Fach durch Tippen oder durch
// den Scan des Fachetiketts. Erfundene Werte.

const sources = [
  { locationId: 'a', code: 'L1-1-A-01', quantity: 3 },
  { locationId: 'b', code: 'L1-1-B-02', quantity: 4 },
]

const draft = { id: 'd' }

const answer = (verdict, extra = {}) => ({
  verdict,
  rule: null,
  message: '',
  confirmation: scanConfirmations.none,
  suggestedQuantity: null,
  draft,
  sources: [],
  ...extra,
})

const sourceQuestion = answer(scanVerdicts.confirmationRequired, {
  rule: sourceChoiceRule,
  message: 'A-200 Sockel: Aus welchem Fach?',
  sources,
})

/** Server, der die Antworten der Reihe nach gibt und die Anfragen festhält. */
const server = (...answers) => {
  const requests = []
  const send = async (request) => {
    requests.push(request)
    const next = answers.shift()
    if (next instanceof Error) {
      throw next
    }
    return next
  }
  return { requests, send }
}

/** Fragen mit festen Antworten; hält fest, was gefragt wurde. */
const askedWith = ({ source = null, quantity = null, yes = false } = {}) => {
  const asked = []
  return {
    asked,
    questions: {
      askSource: async (title, text, offered) => {
        asked.push(['source', title, text, offered.map((option) => option.code)])
        return source
      },
      askQuantity: async (title, suggestion) => {
        asked.push(['quantity', title, suggestion])
        return quantity
      },
      ask: async (title, text) => {
        asked.push(['ask', title, text])
        return yes
      },
    },
  }
}

const scan = { scanId: 's-1', text: 'Q-1', symbology: null }

test('Fach, dann Menge, dann Bestätigung: derselbe Scan dreimal mit dem gewählten Fach', async () => {
  const { requests, send } = server(
    sourceQuestion,
    answer(scanVerdicts.quantityRequired, { message: 'A-200 Sockel', suggestedQuantity: 1 }),
    answer(scanVerdicts.confirmationRequired, { confirmation: scanConfirmations.overbooking, message: 'Mehr als bestellt?', suggestedQuantity: 4 }),
    answer(scanVerdicts.added),
  )
  const { asked, questions } = askedWith({ source: 'b', quantity: 4, yes: true })
  const seen = []

  const end = await exchangeScan(scan, send, questions, (result) => seen.push(result.verdict))

  assert.equal(end.kind, 'done')
  assert.equal(end.result.verdict, scanVerdicts.added)
  assert.deepEqual(asked, [
    ['source', 'Aus welchem Fach?', 'A-200 Sockel', ['L1-1-A-01', 'L1-1-B-02']],
    ['quantity', 'A-200 Sockel', 1],
    ['ask', 'Warnung', 'Mehr als bestellt?'],
  ])
  assert.deepEqual(
    requests.map((request) => [request.scanId, request.sourceLocationId, request.quantity, request.confirm]),
    [
      ['s-1', null, null, scanConfirmations.none],
      ['s-1', 'b', null, scanConfirmations.none],
      ['s-1', 'b', 4, scanConfirmations.none],
      ['s-1', 'b', 4, scanConfirmations.overbooking],
    ],
  )
  assert.deepEqual(seen, [scanVerdicts.confirmationRequired, scanVerdicts.quantityRequired, scanVerdicts.confirmationRequired, scanVerdicts.added])
})

test('«Abbrechen» in «Aus welchem Fach?» beendet den Scan ohne weitere Anfrage', async () => {
  const { requests, send } = server(sourceQuestion)
  const { asked, questions } = askedWith({ source: null })

  const end = await exchangeScan(scan, send, questions, () => {})

  assert.equal(end.kind, 'cancelled')
  assert.equal(requests.length, 1)
  assert.equal(asked.length, 1)
})

test('Ein Fach ohne Rückfrage: Menge und aufgenommen, keine Quelle gesendet', async () => {
  const { requests, send } = server(answer(scanVerdicts.quantityRequired, { suggestedQuantity: 2 }), answer(scanVerdicts.added))
  const { asked, questions } = askedWith({ quantity: 2 })

  const end = await exchangeScan(scan, send, questions, () => {})

  assert.equal(end.kind, 'done')
  assert.deepEqual(asked, [['quantity', 'Anzahl', 2]])
  assert.deepEqual(requests.map((request) => request.sourceLocationId), [null, null])
})

test('Eine Bestätigung ohne Fächer bleibt eine Ja/Nein-Frage; die vorgeschlagene Menge geht mit', async () => {
  const { requests, send } = server(
    answer(scanVerdicts.confirmationRequired, { rule: sourceChoiceRule, confirmation: scanConfirmations.foreignItem, message: 'Fremd?', suggestedQuantity: 3, sources: [] }),
    answer(scanVerdicts.added),
  )
  const { asked, questions } = askedWith({ yes: true })

  const end = await exchangeScan(scan, send, questions, () => {})

  assert.equal(end.kind, 'done')
  assert.deepEqual(asked, [['ask', 'Artikel Hinzufügen', 'Fremd?']])
  assert.deepEqual([requests[1].quantity, requests[1].confirm, requests[1].sourceLocationId], [3, scanConfirmations.foreignItem, null])
})

test('Abweisung des gewählten Fachs endet mit der Meldung des Servers', async () => {
  const refused = answer(scanVerdicts.rejected, { rule: 'wms.scanner.source_without_stock', message: 'Das gewählte Fach führt keinen Bestand.' })
  const { send } = server(sourceQuestion, refused)
  const { questions } = askedWith({ source: 'a' })

  const end = await exchangeScan(scan, send, questions, () => {})

  assert.deepEqual(end, { kind: 'done', result: refused })
})

test('Scheitert das Senden, endet der Scan mit dem Fehler; nach zu vielen Runden bleibt er offen', async () => {
  const failure = new Error('weg')
  const failed = await exchangeScan(scan, server(sourceQuestion, failure).send, askedWith({ source: 'a' }).questions, () => {})
  const endless = server(...Array.from({ length: maxScanRounds + 1 }, () => sourceQuestion))
  const open = await exchangeScan(scan, endless.send, askedWith({ source: 'a' }).questions, () => {})

  assert.deepEqual(failed, { kind: 'failed', failure })
  assert.equal(open.kind, 'open')
  assert.equal(endless.requests.length, maxScanRounds)
})

// ---- Dialog «Aus welchem Fach?»: Tasten ----------------------------------------------------------

const key = (value, extra = {}) => ({ key: value, ctrlKey: false, altKey: false, metaKey: false, ...extra })

/** Tippt die Zeichen im Abstand `gap` ab `start` und schliesst mit `end` ab; liefert die Ergebnisse je Taste. */
const typeInto = (reader, text, { start = 1000, gap = 10, end = 'Enter', list = sources } = {}) => {
  const outcomes = Array.from(text, (character, index) => readSourceKey(reader, key(character), start + index * gap, list))
  outcomes.push(readSourceKey(reader, key(end), start + text.length * gap, list))
  return outcomes
}

test('Scan des Fachetiketts wählt das Fach; die Zeichen fängt der Dialog ab', () => {
  const reader = newSourceKeyReader()

  const outcomes = typeInto(reader, 'l1-1-b-02')

  assert.ok(outcomes.slice(0, -1).every((outcome) => outcome.kind === 'swallow'))
  assert.deepEqual(outcomes.at(-1), { kind: 'chosen', source: sources[1] })
  assert.deepEqual(reader, { typed: '', burst: null }, 'der nächste Scan beginnt leer')
})

test('Tab schliesst einen Scan ebenfalls ab', () => {
  assert.deepEqual(typeInto(newSourceKeyReader(), 'L1-1-A-01', { end: 'Tab' }).at(-1), { kind: 'chosen', source: sources[0] })
})

test('Etikett eines Fachs, das nicht in der Liste steht: Meldung, der Dialog bleibt', () => {
  assert.deepEqual(typeInto(newSourceKeyReader(), 'L9-9-Z-99').at(-1), {
    kind: 'notListed',
    text: 'Das Fach «L9-9-Z-99» steht nicht in der Liste.',
  })
})

test('Enter nach langsam getippten Zeichen ist kein Scan: der Knopf mit dem Fokus gilt', () => {
  const slow = typeInto(newSourceKeyReader(), 'L1-1-A-01', { gap: burstGapMs * 3 })
  const enterOnly = readSourceKey(newSourceKeyReader(), key('Enter'), 1000, sources)

  assert.deepEqual(slow.at(-1), { kind: 'pass' })
  assert.deepEqual(enterOnly, { kind: 'pass' })
})

test('Nach einer Pause beginnt ein neuer Scan; Tasten mit Strg und Pfeile gehen an den Browser', () => {
  const reader = newSourceKeyReader()
  readSourceKey(reader, key('X'), 0, sources)
  readSourceKey(reader, key('Y'), 5, sources)

  const outcomes = typeInto(reader, 'L1-1-A-01', { start: 1000 })

  assert.deepEqual(outcomes.at(-1), { kind: 'chosen', source: sources[0] }, '«XY» vor der Pause gehört nicht zum Etikett')
  assert.deepEqual(readSourceKey(reader, key('c', { ctrlKey: true }), 2000, sources), { kind: 'pass' })
  assert.deepEqual(readSourceKey(reader, key('ArrowDown'), 2001, sources), { kind: 'pass' })
})

test('Ein Fach ohne Platzcode lässt sich nicht scannen, nur antippen', () => {
  const withoutCode = [{ locationId: 'c', code: '', quantity: 1 }]

  assert.deepEqual(typeInto(newSourceKeyReader(), 'L1-1-A-01', { list: withoutCode }).at(-1), {
    kind: 'notListed',
    text: 'Das Fach «L1-1-A-01» steht nicht in der Liste.',
  })
})
