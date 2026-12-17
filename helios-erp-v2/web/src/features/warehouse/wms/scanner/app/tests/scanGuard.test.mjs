import assert from 'node:assert/strict'
import test from 'node:test'
import { burstGapMs, isCharacterKey, isScanEnd, isScanTerminator, nextBurst } from '../scanGuard.ts'

// Während einer Rückfrage wird ein Scan abgewiesen (Entwurf 8.5): Der Scanner tippt schnell und schliesst mit Enter;
// ein Mensch tippt die Menge langsam.

const typeKeys = (start, times, value) => {
  let burst = null
  for (const at of times) {
    burst = nextBurst(burst, start + at, value)
  }
  return burst
}

test('schnelle Tasten und Enter sind ein Scan; die Eingabe davor bleibt erhalten', () => {
  const burst = typeKeys(1000, [0, 8, 16, 24, 32], '12')
  assert.equal(burst.count, 5)
  assert.equal(burst.snapshot, '12')
  assert.equal(isScanEnd(burst, 1000 + 40), true)
})

test('langsam getippte Menge ist kein Scan', () => {
  const burst = typeKeys(1000, [0, 180, 420], '')
  assert.equal(burst.count, 1)
  assert.equal(isScanEnd(burst, 1000 + 500), false)
})

test('zwei schnelle Tasten genügen nicht', () => {
  const burst = typeKeys(1000, [0, 10], '')
  assert.equal(isScanEnd(burst, 1000 + 20), false)
})

test('Enter lange nach der Folge gehört nicht zum Scan', () => {
  const burst = typeKeys(1000, [0, 10, 20, 30], '')
  assert.equal(isScanEnd(burst, 1000 + 30 + burstGapMs * 2 + 1), false)
  assert.equal(isScanEnd(null, 1000), false)
})

test('Enter und Tab schliessen einen Scan ab; Zeichentasten ohne Zusatztaste', () => {
  assert.equal(isScanTerminator('Enter'), true)
  assert.equal(isScanTerminator('Tab'), true)
  assert.equal(isScanTerminator('Escape'), false)
  assert.equal(isCharacterKey({ key: 'A', ctrlKey: false, altKey: false, metaKey: false }), true)
  assert.equal(isCharacterKey({ key: 'v', ctrlKey: true, altKey: false, metaKey: false }), false)
  assert.equal(isCharacterKey({ key: 'Shift', ctrlKey: false, altKey: false, metaKey: false }), false)
})
