import assert from 'node:assert/strict'
import test from 'node:test'
import { rentAccountsQueryKey } from '../../rentaccounts/rentAccountApi.ts'
import { structureQueryKey } from '../../structure/structureApi.ts'
import { goodsCorrectionsQueryKey } from '../corrections/correctionApi.ts'
import { customerGoodsQueryKey } from '../goods/goodsApi.ts'
import { invalidateAll, staleAfterGoodsChange, staleAfterStorageChange } from '../shared/storageInvalidation.ts'
import { customerStorageQueryKey, storageOrderScopeQueryKey } from '../storage/customerStorageApi.ts'

// Verwerfen der Nachbarmasken (Nachprüfung W4, Punkt 4): Nach einer Änderung im Kundenlager laden «Mietkonto»,
// «Güter», «Korrektur» und «Lager» neu, statt alte Salden und Versionsmarken zu zeigen.

/** Passt eine Abfrage zu einem verworfenen Schlüssel? (TanStack Query vergleicht den Anfang des Schlüssels.) */
const covers = (invalidated, queryKey) => invalidated.some((key) => key.every((part, index) => queryKey[index] === part))

function recorder() {
  const invalidated = []
  return {
    invalidated,
    client: {
      invalidateQueries: ({ queryKey }) => {
        invalidated.push(queryKey)
        return Promise.resolve()
      },
    },
  }
}

test('eine Änderung in «Kundenlager» verwirft Mietkonto, Güter, Korrektur und Lager', () => {
  const { client, invalidated } = recorder()
  invalidateAll(client, staleAfterStorageChange)
  assert.equal(invalidated.length, 4)
  assert.equal(covers(invalidated, [...rentAccountsQueryKey, 'detail', 'konto-1']), true)
  assert.equal(covers(invalidated, [...customerGoodsQueryKey, 'list', 'kunde-1', '', 1]), true)
  assert.equal(covers(invalidated, [...goodsCorrectionsQueryKey, 'load', 'gut-1']), true)
  assert.equal(covers(invalidated, [...structureQueryKey, 'tree']), true)
  // Den eigenen Auftrag lädt die Maske selbst (und wartet darauf).
  assert.equal(covers(invalidated, storageOrderScopeQueryKey('auftrag-1')), false)
})

test('eine Änderung in «Güter» verwirft Kundenlager, Korrektur und Lager', () => {
  const { client, invalidated } = recorder()
  invalidateAll(client, staleAfterGoodsChange)
  assert.equal(invalidated.length, 3)
  assert.equal(covers(invalidated, storageOrderScopeQueryKey('auftrag-1')), true)
  assert.equal(covers(invalidated, [...customerStorageQueryKey, 'search', {}]), true)
  assert.equal(covers(invalidated, [...goodsCorrectionsQueryKey, 'load', 'gut-1']), true)
  assert.equal(covers(invalidated, [...structureQueryKey, 'tree']), true)
  // Die eigenen Abfragen lädt die Maske selbst.
  assert.equal(covers(invalidated, [...customerGoodsQueryKey, 'list', 'kunde-1', '', 1]), false)
})

test('die Schlüssel der Masken überdecken einander nicht', () => {
  const keys = [rentAccountsQueryKey, customerGoodsQueryKey, goodsCorrectionsQueryKey, structureQueryKey, customerStorageQueryKey]
  for (const key of keys) {
    for (const other of keys) {
      assert.equal(covers([key], other), key === other, `${key.join('/')} gegen ${other.join('/')}`)
    }
  }
})
