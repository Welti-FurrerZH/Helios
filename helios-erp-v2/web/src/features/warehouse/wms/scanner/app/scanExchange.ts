// Ablauf eines Scans auf einer Scanliste ohne React und ohne Netz (Entwurf «Scanner-App» 5.4 bis 5.9, Fachwahl W6b),
// damit die Tests der App ihn direkt laden: senden → je nach Antwort das Fach erfragen («Aus welchem Fach?»), die Menge
// erfragen, die Bestätigung erfragen und denselben Scan erneut senden (gleiche `scanId`; Fach, Menge und Bestätigung
// bleiben). Dazu das Lesen der Tasten im Dialog «Aus welchem Fach?»: Ein Scan des Fachetiketts wählt das Fach.
import type { Questions } from './questions'
import type { ScanRequest, ScanResult } from './scannerApi'
import { isCharacterKey, isScanEnd, isScanTerminator, type KeyBurst, nextBurst } from './scanGuard'
import {
  confirmationTitle,
  isSourceQuestion,
  matchSource,
  scanConfirmations,
  type ScanConfirmation,
  scanVerdicts,
  type SourceOption,
  sourceNotListedText,
  sourceQuestionText,
  sourceQuestionTitle,
} from './scannerLogic'

/** Höchstens Fach, Menge und eine Bestätigung je Art: fünf Runden genügen. */
export const maxScanRounds = 5

/** Der Scan, wie ihn das Scanfeld meldet. */
export interface ScanInput {
  scanId: string
  text: string
  symbology: string | null
}

/**
 * Ende eines Scans: `done` mit der letzten Antwort des Servers (aufgenommen, Doppel, abgewiesen …), `cancelled` nach
 * «Abbrechen» bzw. «Nein» in einer Rückfrage, `failed` wenn das Senden scheiterte, `open` nach zu vielen Runden.
 */
export type ScanExchangeEnd =
  | { kind: 'done'; result: ScanResult }
  | { kind: 'cancelled' }
  | { kind: 'failed'; failure: unknown }
  | { kind: 'open' }

/**
 * Führt einen Scan bis zu einer endgültigen Antwort: `send` schickt die Anfrage (mit Wiederholung bei Netzfehler),
 * `onAnswer` erhält jede Antwort (die Liste des Servers). Die Fragen stellt `questions` (eigene Dialoge der App).
 */
export async function exchangeScan(
  scan: ScanInput,
  send: (request: ScanRequest) => Promise<ScanResult>,
  questions: Pick<Questions, 'ask' | 'askQuantity' | 'askSource'>,
  onAnswer: (result: ScanResult) => void,
): Promise<ScanExchangeEnd> {
  let quantity: number | null = null
  let confirm: ScanConfirmation = scanConfirmations.none
  let sourceLocationId: string | null = null
  for (let round = 0; round < maxScanRounds; round += 1) {
    let result: ScanResult
    try {
      result = await send({ scanId: scan.scanId, text: scan.text, symbology: scan.symbology, quantity, confirm, sourceLocationId })
    } catch (failure) {
      return { kind: 'failed', failure }
    }
    onAnswer(result)

    if (result.verdict === scanVerdicts.quantityRequired) {
      const answer = await questions.askQuantity(result.message || 'Anzahl', result.suggestedQuantity ?? 1)
      if (answer === null) {
        return { kind: 'cancelled' }
      }
      quantity = answer
      continue
    }
    if (result.verdict === scanVerdicts.confirmationRequired) {
      if (isSourceQuestion(result)) {
        const chosen = await questions.askSource(sourceQuestionTitle, sourceQuestionText(result.message), result.sources)
        if (chosen === null) {
          return { kind: 'cancelled' }
        }
        sourceLocationId = chosen
        continue
      }
      const yes = await questions.ask(confirmationTitle(result.confirmation), result.message)
      if (!yes) {
        return { kind: 'cancelled' }
      }
      confirm = result.confirmation
      quantity ??= result.suggestedQuantity
      continue
    }
    return { kind: 'done', result }
  }
  return { kind: 'open' }
}

// ---------------------------------------------------------------------------------------------
// Tasten im Dialog «Aus welchem Fach?»
// ---------------------------------------------------------------------------------------------

/** Was der Dialog bisher gelesen hat: die Zeichen und die laufende Folge schneller Tasten. */
export interface SourceKeyReader {
  typed: string
  burst: KeyBurst | null
}

/** Neuer, leerer Leser (je geöffnetem Dialog). */
export const newSourceKeyReader = (): SourceKeyReader => ({ typed: '', burst: null })

/**
 * Was der Dialog mit einer Taste tut: `pass` = dem Browser lassen (Enter von Hand auf einem Knopf wählt diesen, andere
 * Tasten), `swallow` = Zeichen eines Scans abfangen, `chosen` = das Fach zum gescannten Etikett, `notListed` = Etikett
 * eines Fachs, das nicht in der Liste steht (Meldung; der Dialog bleibt offen).
 */
export type SourceKeyOutcome<T extends SourceOption> =
  | { kind: 'pass' }
  | { kind: 'swallow' }
  | { kind: 'chosen'; source: T }
  | { kind: 'notListed'; text: string }

/**
 * Liest eine Taste im Dialog «Aus welchem Fach?» (ändert `reader`). Der Scanner tippt schnell und schliesst mit Enter
 * oder Tab ab (`scanGuard`); ein Enter nach langsam getippten Zeichen ist kein Scan.
 */
export function readSourceKey<T extends SourceOption>(
  reader: SourceKeyReader,
  event: Pick<KeyboardEvent, 'key' | 'ctrlKey' | 'altKey' | 'metaKey'>,
  now: number,
  sources: readonly T[],
): SourceKeyOutcome<T> {
  if (isCharacterKey(event)) {
    // Neue Folge nach einer Pause: was vorher getippt wurde, gehört nicht zum Scan.
    const next = nextBurst(reader.burst, now, '')
    if (next.count === 1) {
      reader.typed = ''
    }
    reader.burst = next
    reader.typed += event.key
    return { kind: 'swallow' }
  }
  if (!isScanTerminator(event.key)) {
    return { kind: 'pass' }
  }
  const scanned = reader.typed
  const wasScan = isScanEnd(reader.burst, now)
  reader.typed = ''
  reader.burst = null
  if (!wasScan || scanned.length === 0) {
    return { kind: 'pass' }
  }
  const source = matchSource(sources, scanned)
  return source ? { kind: 'chosen', source } : { kind: 'notListed', text: sourceNotListedText(scanned) }
}
