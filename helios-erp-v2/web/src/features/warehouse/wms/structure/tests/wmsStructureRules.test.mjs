import assert from 'node:assert/strict'
import test from 'node:test'
import { closeTaskQuestion } from '../wmsStructureApi.ts'

// WMS-Zusätze der Maske «Lager» (WMS-Welle W6, Paket OA; Entwurf Teil 2 4.8 WR-M74). Aufruf im Ordner `web/` mit
// dem Lader des Kundenlagers (ergänzt die Endung `.ts`):
//
//   node --import ./src/features/warehouse/customer-storage/tests/register.mjs --test "src/features/warehouse/wms/structure/tests/*.test.mjs"

test('Rückfrage «Auftrag schliessen» nennt Positionen, Kundenartikel-Zeilen und die Sperre am Scanner', () => {
  assert.equal(
    closeTaskQuestion(0),
    '0 offene Positionen dieser Etappe abschliessen? Die Kundenartikel-Zeilen der Etappe werden abgeschlossen, eine Sperre am Scanner wird aufgehoben.',
  )
  assert.match(closeTaskQuestion(1), /^1 offene Position dieser Etappe abschliessen\?/)
})
