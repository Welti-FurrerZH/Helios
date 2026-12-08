import { goodCaption, type StoragePage } from '../shared/storageFormat'
import type { SelectableGood } from './customerStorageApi'

// Güter der «Auswahl» nach einem Konflikt auffrischen (Entwurf Kundenlager 5.4). Die Maske hält die gewählten
// Güter als Kopie samt Versionsmarke, bis «Speichern» sie einlagert. Ändert jemand ein solches Gut inzwischen
// (z. B. in der Maske «Güter»), lehnt der Server das Speichern mit 409 ab. «Neu laden» liest die Güter darum
// noch einmal aus der «Auswahl» des Auftrags: Versionsmarke und Felder werden nachgeführt; was nicht mehr
// wählbar ist (eingelagert, transferiert, gelöscht, Menge 0), fällt aus der Tabelle und wird gemeldet.

/** Liest eine Seite der «Auswahl»; `search` leer = alle wählbaren Güter des Kunden. */
export type SelectablePageReader = (search: string, page: number) => Promise<StoragePage<SelectableGood>>

/** So viele Abfragen über die Nr. laufen gleichzeitig. */
const parallelReads = 4

/**
 * Liest die genannten Güter neu, soweit sie noch wählbar sind. Zuerst die erste Seite der ganzen «Auswahl»;
 * reicht sie nicht, der kürzere Weg: jedes fehlende Gut über seine Nr. (die Suche trifft die Nr. genau) oder
 * die übrigen Seiten der Reihe nach. Die Antwort enthält nur Güter, die die «Auswahl» noch führt.
 */
export async function readSelectableAgain(read: SelectablePageReader, goods: readonly SelectableGood[]): Promise<Map<string, SelectableGood>> {
  const wanted = new Set(goods.map((good) => good.id))
  const found = new Map<string, SelectableGood>()
  const take = (items: readonly SelectableGood[]) => {
    for (const item of items) {
      if (wanted.has(item.id)) {
        found.set(item.id, item)
      }
    }
  }
  const missing = () => goods.filter((good) => !found.has(good.id))
  if (wanted.size === 0) {
    return found
  }

  const first = await read('', 1)
  take(first.items)
  const furtherPages = first.totalPages - 1
  if (missing().length === 0 || furtherPages <= 0) {
    return found
  }

  if (missing().length < furtherPages) {
    const open = missing()
    for (let start = 0; start < open.length; start += parallelReads) {
      await Promise.all(open.slice(start, start + parallelReads).map((good) => readByNumber(read, good, take, found)))
    }
    return found
  }

  for (let page = 2; page <= first.totalPages && missing().length > 0; page += 1) {
    take((await read('', page)).items)
  }
  return found
}

/** Sucht ein Gut über seine Nr.; die Suche liefert auch Güter, deren Texte die Zahl enthalten, darum notfalls weitere Seiten. */
async function readByNumber(
  read: SelectablePageReader,
  good: SelectableGood,
  take: (items: readonly SelectableGood[]) => void,
  found: ReadonlyMap<string, SelectableGood>,
): Promise<void> {
  for (let page = 1; ; page += 1) {
    const result = await read(String(good.uniqueNumber), page)
    take(result.items)
    if (found.has(good.id) || page >= result.totalPages) {
      return
    }
  }
}

/** Ergebnis des Auffrischens. */
export interface SelectionRefresh {
  /** Güter der «Auswahl» mit dem neu gelesenen Stand, in der bisherigen Reihenfolge. */
  kept: SelectableGood[]
  /** Nicht mehr wählbar: fallen aus der Tabelle. */
  dropped: SelectableGood[]
  /** Anzahl Güter, deren Versionsmarke sich geändert hat. */
  changed: number
}

/** Gleicht die Güter der «Auswahl» mit dem neu gelesenen Stand ab. */
export function reconcileSelection(added: readonly SelectableGood[], fresh: ReadonlyMap<string, SelectableGood>): SelectionRefresh {
  const kept: SelectableGood[] = []
  const dropped: SelectableGood[] = []
  let changed = 0
  for (const good of added) {
    const current = fresh.get(good.id)
    if (current === undefined) {
      dropped.push(good)
      continue
    }
    if (current.version !== good.version) {
      changed += 1
    }
    kept.push(current)
  }
  return { kept, dropped, changed }
}

/** So viele entfallene Güter nennt die Meldung beim Namen. */
const namedDropped = 8

/** Meldung zu den entfallenen Gütern; `null`, wenn keines entfallen ist. */
export function droppedSelectionText(dropped: readonly SelectableGood[]): string | null {
  if (dropped.length === 0) {
    return null
  }
  const names = dropped.slice(0, namedDropped).map(goodCaption).join(' · ')
  const more = dropped.length > namedDropped ? ` · und ${dropped.length - namedDropped} weitere` : ''
  const lead =
    dropped.length === 1
      ? '1 Gut der «Auswahl» ist nicht mehr wählbar (inzwischen eingelagert, transferiert, gelöscht oder ohne Menge) und wurde aus der Tabelle genommen'
      : `${dropped.length} Güter der «Auswahl» sind nicht mehr wählbar (inzwischen eingelagert, transferiert, gelöscht oder ohne Menge) und wurden aus der Tabelle genommen`
  return `${lead}: ${names}${more}`
}
