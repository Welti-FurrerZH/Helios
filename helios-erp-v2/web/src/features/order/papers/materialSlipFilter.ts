import { type MaterialSlipMode, materialSlipModes, type MaterialSlipSearch, paperListLimits } from './paperListApi'
import { inclusiveDays, isIsoDate } from './paperListFormat'

// Reine Regeln der Filterzeile von «Materialschein bearbeiten» (Entwurf «Materialschein» L-01 bis L-03,
// A-Ms-05): was an der Auswahl nicht stimmt, welche Abfrage daraus entsteht und was die Maske nach
// «Aktualisieren» bzw. nach dem Wechsel der Ansicht tut. Ohne Zustand, damit sich die Regeln einzeln
// prüfen lassen.

/** Die Filterzeile, wie sie in den Feldern steht. */
export interface MaterialSlipFilter {
  /** Gewählter Dispositionsbereich; leer = «(alle)». */
  departmentId: string
  /** «Datum (Von)» als «JJJJ-MM-TT»; leer, solange das Feld keinen ganzen Tag trägt. */
  from: string
  /** «bis»; leer = derselbe Tag wie `from`. */
  to: string
}

/** Was an der Filterzeile für die Ansicht `mode` nicht stimmt; `null`, wenn sie gilt. */
export function materialSlipFilterProblem(filter: MaterialSlipFilter, mode: MaterialSlipMode): string | null {
  const { departmentId, from, to } = filter
  if (!isIsoDate(from)) {
    return 'Bitte das Datum (Von) eingeben.'
  }
  if (to !== '' && !isIsoDate(to)) {
    return 'Das Datum «bis» ist ungültig.'
  }
  if (to !== '' && to < from) {
    return 'Das Datum «bis» darf nicht vor dem Datum (Von) liegen.'
  }
  if (to !== '' && inclusiveDays(from, to) > paperListLimits.maxRangeDays) {
    return `Der Zeitraum umfasst höchstens ${paperListLimits.maxRangeDays} Tage.`
  }
  // Die Ansicht Standort liest die Bestellungen eines Bereichs; ohne Bereich zeigte das Original nichts (F-Ms-07).
  if (mode === materialSlipModes.location && departmentId === '') {
    return 'Bitte einen Dispositionsbereich wählen.'
  }
  return null
}

/** Die Abfrage der ersten Seite zu einer gültigen Filterzeile. */
export function materialSlipSearchOf(filter: MaterialSlipFilter, mode: MaterialSlipMode): MaterialSlipSearch {
  return {
    mode,
    departmentId: filter.departmentId === '' ? null : filter.departmentId,
    from: filter.from,
    to: filter.to === '' || filter.to === filter.from ? null : filter.to,
    page: 1,
  }
}

const sameList = (left: MaterialSlipSearch, right: MaterialSlipSearch) =>
  left.mode === right.mode && left.departmentId === right.departmentId && left.from === right.from && left.to === right.to

/** Dieselbe Abfrage: gleiche Liste und gleiche Seite. */
export const sameMaterialSlipSearch = (left: MaterialSlipSearch, right: MaterialSlipSearch): boolean => sameList(left, right) && left.page === right.page

/**
 * Dieselbe Liste (Ansicht, Bereich, Zeitraum), nur eine andere Seite: Beim Blättern bleibt die vorige
 * Seite stehen, bis die neue da ist. Eine andere Auswahl oder Ansicht beginnt dagegen leer.
 */
export function isOtherPageOfSameList(previous: MaterialSlipSearch | null | undefined, next: MaterialSlipSearch | null): boolean {
  return previous !== null && previous !== undefined && next !== null && sameList(previous, next) && previous.page !== next.page
}

/** Auslöser: «Aktualisieren» (auch Enter in der Filterzeile) oder der Wechsel der Ansicht. */
export type MaterialSlipListTrigger = 'refresh' | 'view'

/** Was die Maske mit der Liste tut. */
export type MaterialSlipListPlan =
  /** Die Filterzeile gilt: diese Abfrage laden. */
  | { kind: 'load'; search: MaterialSlipSearch }
  /** Nach dem Wechsel der Ansicht passt die Filterzeile noch nicht: leere Liste mit dem neutralen Hinweis, keine Fehlermeldung. */
  | { kind: 'wait' }
  /** «Aktualisieren» mit ungültiger Filterzeile: Meldung zeigen, nichts laden; die gezeigte Liste und ihre Änderungen bleiben. */
  | { kind: 'reject'; message: string }

/**
 * Entscheidet aus Filterzeile, Ansicht und Auslöser. Ein Wechsel der Ansicht ist keine Fehlbedienung:
 * Fehlt dann z. B. der Bereich für «Standort», wartet die Maske mit dem Hinweis; den Fehler meldet
 * erst «Aktualisieren». Die Rückfrage «Änderungen verwerfen?» stellt die Maske nur vor `load` und
 * `wait` – bei `reject` wird nichts verworfen.
 */
export function planMaterialSlipList(filter: MaterialSlipFilter, mode: MaterialSlipMode, trigger: MaterialSlipListTrigger): MaterialSlipListPlan {
  const problem = materialSlipFilterProblem(filter, mode)
  if (problem === null) {
    return { kind: 'load', search: materialSlipSearchOf(filter, mode) }
  }
  return trigger === 'view' ? { kind: 'wait' } : { kind: 'reject', message: problem }
}
