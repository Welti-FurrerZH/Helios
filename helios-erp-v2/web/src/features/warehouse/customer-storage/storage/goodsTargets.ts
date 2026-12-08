import { goodCaption } from '../shared/storageFormat'

// Ziele der Schaltflächen des Reiters «Güter» der Maske «Kundenlager» (Entwurf Kundenlager 5.4 bis 5.6):
// «Buchung» gilt für die gewählte Zeile, «Übernehmen» und «Teilauslagerung» für die angehakten Zeilen, ohne
// Häkchen für die gewählte. Getroffen wird nur, was die Schnellsuche gerade zeigt: Häkchen bleiben beim
// Suchen bestehen, aber eine ausgeblendete Zeile wird weder umgestellt noch ausgelagert. Die Rückfrage der
// Teilauslagerung nennt die Güter, weil die Auslagerung sofort gebucht wird (Journalzeilen bleiben, 5.10).

/** Was die Auswahl von einer Zeile der Gütertabelle braucht. */
export interface TargetRow {
  id: string
  labelNumber: number | null
  description: string
  /** Aus der «Auswahl», noch nicht eingelagert. */
  isNew: boolean
  /** Laut Server an Lager. */
  isStored: boolean
}

export interface GoodTargets<Row> {
  /** Gewählte Zeile, sofern die Schnellsuche sie zeigt. */
  current: Row | null
  /** Ziel von «Übernehmen»: die sichtbaren angehakten Zeilen, sonst die sichtbare gewählte. */
  targets: Row[]
  /** Davon an Lager: Ziel der «Teilauslagerung». */
  storedTargets: Row[]
  /** Angehakte Zeilen, die die Schnellsuche ausblendet; sie bleiben unberührt. */
  hiddenMarked: number
}

/** Bestimmt die Ziele aus allen Zeilen, den sichtbaren Zeilen, den Häkchen und der gewählten Zeile. */
export function goodTargetsOf<Row extends TargetRow>(rows: readonly Row[], visibleRows: readonly Row[], marked: ReadonlySet<string>, currentId: string | null): GoodTargets<Row> {
  const current = visibleRows.find((row) => row.id === currentId) ?? null
  const visibleMarked = visibleRows.filter((row) => marked.has(row.id))
  const visibleIds = new Set(visibleRows.map((row) => row.id))
  const targets = visibleMarked.length > 0 ? visibleMarked : current !== null ? [current] : []
  return {
    current,
    targets,
    storedTargets: targets.filter((row) => !row.isNew && row.isStored),
    hiddenMarked: rows.filter((row) => marked.has(row.id) && !visibleIds.has(row.id)).length,
  }
}

const goodsText = (count: number) => `${count} ${count === 1 ? 'Gut' : 'Güter'}`

/** So viele Güter nennt eine Rückfrage beim Namen. */
export const namedGoodsLimit = 12

/** Hinweis auf angehakte, aber ausgeblendete Zeilen; leer ohne solche. `effect` sagt, was ihnen erspart bleibt. */
export function hiddenMarkedText(hiddenMarked: number, effect: { one: string; many: string }): string {
  if (hiddenMarked <= 0) {
    return ''
  }
  return hiddenMarked === 1
    ? `1 weiteres angehaktes Gut ist durch die Suche ausgeblendet und ${effect.one}.`
    : `${hiddenMarked} weitere angehakte Güter sind durch die Suche ausgeblendet und ${effect.many}.`
}

/** Hinweis über der Gütertabelle, solange die Schnellsuche angehakte Zeilen ausblendet. */
export function hiddenMarkedHint(hiddenMarked: number): string {
  const lead = hiddenMarked === 1 ? '1 angehakte Zeile ist durch die Suche ausgeblendet.' : `${hiddenMarked} angehakte Zeilen sind durch die Suche ausgeblendet.`
  return `${lead} «Übernehmen» und «Teilauslagerung» gelten nur für die sichtbaren Zeilen.`
}

/** Rückfrage der «Teilauslagerung» (5.6): Anzahl, die Güter beim Namen und die ausgeblendeten Häkchen. */
export function removalQuestion(goods: readonly Pick<TargetRow, 'labelNumber' | 'description'>[], hiddenMarked: number): string {
  const lines = [`${goodsText(goods.length)} auslagern?`, '', ...goods.slice(0, namedGoodsLimit).map(goodCaption)]
  if (goods.length > namedGoodsLimit) {
    lines.push(`… und ${goods.length - namedGoodsLimit} weitere`)
  }
  const hidden = hiddenMarkedText(hiddenMarked, { one: 'wird nicht ausgelagert', many: 'werden nicht ausgelagert' })
  if (hidden !== '') {
    lines.push('', hidden)
  }
  return lines.join('\n')
}

/** Meldung nach «Übernehmen» (5.4): gesetzt wird nur bei den sichtbaren Zeilen. */
export function appliedLocationNotice(count: number, hiddenMarked: number): string {
  const hidden = hiddenMarkedText(hiddenMarked, { one: 'bleibt unverändert', many: 'bleiben unverändert' })
  return `Lagerort für ${count} ${count === 1 ? 'Zeile' : 'Zeilen'} gesetzt; gespeichert wird mit «Speichern».${hidden === '' ? '' : ` ${hidden}`}`
}
