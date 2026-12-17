import { createContext, type KeyboardEvent, type ReactNode, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react'
import { Dialog } from '../../../../../components/ui'
import { signal } from './feedback'
import { newSourceKeyReader, readSourceKey } from './scanExchange'
import { isCharacterKey, isScanEnd, isScanTerminator, type KeyBurst, nextBurst } from './scanGuard'
import { answerFirstText, formatQuantity, maxQuantity, parseQuantity, type SourceOption } from './scannerLogic'
import { touchInputClass, TouchButton } from './ui'

// Rückfragen der Scanner-App: «Ja»/«Nein» und «Anzahl:» wie heute (`DisplayAlert`, `DisplayPromptAsync` mit
// höchstens 4 Ziffern), dazu «Aus welchem Fach?» (Fachwahl am Gerät, W6b). Bewusst nicht `window.confirm`: Ein Scan
// während der Frage muss abgewiesen werden («Bitte zuerst die Frage beantworten», Entwurf 8.5), und das Enter des
// Scanners darf die Frage nicht beantworten. Nur die Fachwahl nimmt einen Scan an: das Etikett eines Fachs der Liste.

interface AskRequest {
  kind: 'ask'
  title: string
  text: string
  resolve: (answer: boolean) => void
}

interface QuantityRequest {
  kind: 'quantity'
  title: string
  suggestion: number
  resolve: (answer: number | null) => void
}

interface SourceRequest {
  kind: 'source'
  title: string
  text: string
  sources: readonly SourceOption[]
  resolve: (answer: string | null) => void
}

type Pending = AskRequest | QuantityRequest | SourceRequest

export interface Questions {
  /** Rückfrage mit «Ja» und «Nein»; `true` bei «Ja». */
  ask: (title: string, text: string) => Promise<boolean>
  /** «Anzahl:» mit Vorschlag; `null` bei «Abbrechen» (WR-S22: die bisherige Menge bleibt). */
  askQuantity: (title: string, suggestion: number) => Promise<number | null>
  /** «Aus welchem Fach?»: Id des gewählten Fachs (Tippen oder Scan des Fachetiketts); `null` bei «Abbrechen». */
  askSource: (title: string, text: string, sources: readonly SourceOption[]) => Promise<string | null>
}

const QuestionContext = createContext<Questions | null>(null)

export function useQuestions(): Questions {
  const questions = useContext(QuestionContext)
  if (!questions) {
    throw new Error('useQuestions braucht einen QuestionProvider.')
  }
  return questions
}

/** Eine offene Frage ohne Antwort beenden (wie «Nein» bzw. «Abbrechen»). */
const withdraw = (request: Pending) => (request.kind === 'ask' ? request.resolve(false) : request.resolve(null))

type Answer = boolean | number | string | null

export function QuestionProvider({ children }: { children: ReactNode }) {
  const [pending, setPending] = useState<Pending | null>(null)
  const current = useRef<Pending | null>(null)

  // Eine Frage zur Zeit: Kommt eine neue, gilt die alte als verneint, damit kein Ablauf ewig wartet.
  const show = useCallback((request: Pending) => {
    const previous = current.current
    current.current = request
    setPending(request)
    if (previous) {
      withdraw(previous)
    }
  }, [])

  const answer = useCallback((request: Pending, value: Answer) => {
    if (current.current !== request) {
      return
    }
    current.current = null
    setPending(null)
    if (request.kind === 'ask') {
      request.resolve(value === true)
    } else if (request.kind === 'quantity') {
      request.resolve(typeof value === 'number' ? value : null)
    } else {
      request.resolve(typeof value === 'string' ? value : null)
    }
  }, [])

  // Verschwindet der Rahmen (Abmelden), endet auch die offene Frage.
  useEffect(
    () => () => {
      if (current.current) {
        withdraw(current.current)
        current.current = null
      }
    },
    [],
  )

  const ask = useCallback((title: string, text: string) => new Promise<boolean>((resolve) => show({ kind: 'ask', title, text, resolve })), [show])
  const askQuantity = useCallback(
    (title: string, suggestion: number) => new Promise<number | null>((resolve) => show({ kind: 'quantity', title, suggestion, resolve })),
    [show],
  )
  const askSource = useCallback(
    (title: string, text: string, sources: readonly SourceOption[]) =>
      new Promise<string | null>((resolve) => show({ kind: 'source', title, text, sources, resolve })),
    [show],
  )
  const value = useMemo(() => ({ ask, askQuantity, askSource }), [ask, askQuantity, askSource])

  return (
    <QuestionContext.Provider value={value}>
      {children}
      {pending?.kind === 'ask' && <AskDialog key={pending.title + pending.text} request={pending} onAnswer={(yes) => answer(pending, yes)} />}
      {pending?.kind === 'quantity' && <QuantityDialog key={pending.title} request={pending} onAnswer={(quantity) => answer(pending, quantity)} />}
      {pending?.kind === 'source' && <SourceDialog key={pending.text} request={pending} onAnswer={(locationId) => answer(pending, locationId)} />}
    </QuestionContext.Provider>
  )
}

/** Weist Tasten des Scanners in einer Rückfrage ab und meldet einen abgeschlossenen Scan. */
function useGuard() {
  const [rejected, setRejected] = useState(false)
  const typed = useRef(0)
  const onKeyDownCapture = (event: KeyboardEvent<HTMLElement>) => {
    if (isCharacterKey(event)) {
      typed.current += 1
      event.preventDefault()
      event.stopPropagation()
    } else if (isScanTerminator(event.key)) {
      event.preventDefault()
      event.stopPropagation()
      if (typed.current > 0) {
        typed.current = 0
        setRejected(true)
        signal('error')
      }
    }
  }
  return { rejected, onKeyDownCapture }
}

function AskDialog({ request, onAnswer }: { request: AskRequest; onAnswer: (answer: boolean) => void }) {
  const guard = useGuard()
  return (
    <Dialog title={request.title} onClose={() => onAnswer(false)}>
      <div className="flex flex-col gap-4" onKeyDownCapture={guard.onKeyDownCapture}>
        <p className="text-base text-ink">{request.text}</p>
        {guard.rejected && (
          <p role="alert" className="text-sm font-medium text-danger-text">
            {answerFirstText}
          </p>
        )}
        <div className="flex gap-2">
          <TouchButton className="flex-1" onClick={() => onAnswer(false)}>
            Nein
          </TouchButton>
          <TouchButton variant="primary" className="flex-1" onClick={() => onAnswer(true)}>
            Ja
          </TouchButton>
        </div>
      </div>
    </Dialog>
  )
}

function QuantityDialog({ request, onAnswer }: { request: QuantityRequest; onAnswer: (answer: number | null) => void }) {
  const [text, setText] = useState(String(request.suggestion))
  const [problem, setProblem] = useState<string | null>(null)
  const burst = useRef<KeyBurst | null>(null)

  const submit = () => {
    const quantity = parseQuantity(text)
    if (quantity === null) {
      setProblem(`Bitte eine ganze Zahl von 1 bis ${maxQuantity} eingeben.`)
      return
    }
    onAnswer(quantity)
  }

  // Ein Scan (schnelle Tasten, dann Enter oder Tab) ist keine Mengen-Eingabe: verwerfen und melden.
  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    const now = performance.now()
    if (isCharacterKey(event)) {
      burst.current = nextBurst(burst.current, now, text)
      return
    }
    if (!isScanTerminator(event.key)) {
      return
    }
    event.preventDefault()
    if (isScanEnd(burst.current, now)) {
      setText(burst.current?.snapshot ?? String(request.suggestion))
      burst.current = null
      setProblem(answerFirstText)
      signal('error')
      return
    }
    burst.current = null
    if (event.key === 'Enter') {
      submit()
    }
  }

  return (
    <Dialog title={request.title} onClose={() => onAnswer(null)}>
      <form
        className="flex flex-col gap-4"
        onSubmit={(event) => {
          event.preventDefault()
          submit()
        }}
      >
        <div>
          <label htmlFor="scanner-quantity" className="mb-1 block text-sm font-medium text-ink-muted">
            Anzahl:
          </label>
          <input
            id="scanner-quantity"
            autoFocus
            inputMode="numeric"
            autoComplete="off"
            maxLength={4}
            className={touchInputClass}
            value={text}
            aria-invalid={problem !== null || undefined}
            onFocus={(event) => event.currentTarget.select()}
            onChange={(event) => {
              setText(event.target.value.replace(/\D/g, '').slice(0, 4))
              setProblem(null)
            }}
            onKeyDown={onKeyDown}
          />
          {problem && (
            <p role="alert" className="mt-1 text-sm font-medium text-danger-text">
              {problem}
            </p>
          )}
        </div>
        <div className="flex gap-2">
          <TouchButton className="flex-1" onClick={() => onAnswer(null)}>
            Abbrechen
          </TouchButton>
          <TouchButton type="submit" variant="primary" className="flex-1">
            Ok
          </TouchButton>
        </div>
      </form>
    </Dialog>
  )
}

/**
 * «Aus welchem Fach?» (Fachwahl am Gerät, W6b): je Fach ein Knopf mit Platzcode und Bestand. Wählen durch Tippen oder
 * durch Scannen des Fachetiketts, solange die Frage offen ist; ein Etikett, das nicht in der Liste steht, meldet die
 * Frage und bleibt offen. Die Tasten des Scanners fängt der Dialog ab, auch wenn ein Knopf den Fokus hat.
 */
function SourceDialog({ request, onAnswer }: { request: SourceRequest; onAnswer: (locationId: string | null) => void }) {
  const [problem, setProblem] = useState<string | null>(null)
  const reader = useRef(newSourceKeyReader())
  const handlers = useRef({ onAnswer, sources: request.sources })

  useEffect(() => {
    handlers.current = { onAnswer, sources: request.sources }
  })

  useEffect(() => {
    const onKeyDown = (event: globalThis.KeyboardEvent) => {
      const outcome = readSourceKey(reader.current, event, performance.now(), handlers.current.sources)
      if (outcome.kind === 'pass') {
        // Enter von Hand auf einem Knopf wählt diesen (Standard des Browsers).
        return
      }
      event.preventDefault()
      event.stopPropagation()
      if (outcome.kind === 'chosen') {
        signal('ok')
        handlers.current.onAnswer(outcome.source.locationId)
      } else if (outcome.kind === 'notListed') {
        signal('error')
        setProblem(outcome.text)
      }
    }
    document.addEventListener('keydown', onKeyDown, true)
    return () => document.removeEventListener('keydown', onKeyDown, true)
  }, [])

  return (
    <Dialog title={request.title} onClose={() => onAnswer(null)}>
      <div className="flex min-w-0 flex-col gap-3">
        <p className="text-base text-ink">{request.text}</p>
        <p className="text-sm text-ink-muted">Fach antippen oder Fachetikett scannen.</p>
        {problem && (
          <p role="alert" className="text-sm font-medium text-danger-text">
            {problem}
          </p>
        )}
        <ul className="flex max-h-[50vh] flex-col gap-2 overflow-y-auto" aria-label="Fächer mit Bestand">
          {request.sources.map((source) => (
            <li key={source.locationId}>
              <button
                type="button"
                className="grid min-h-12 w-full grid-cols-[minmax(0,1fr)_auto] items-center gap-3 rounded-control border border-line bg-surface px-3 py-2 text-left transition-colors hover:bg-surface-hover focus-visible:outline-2 focus-visible:outline-offset-[-2px] focus-visible:outline-focus active:bg-line"
                onClick={() => onAnswer(source.locationId)}
              >
                <span className="break-all font-medium text-ink">{source.code || '–'}</span>
                <span className="text-sm whitespace-nowrap text-ink-muted">Bestand {formatQuantity(source.quantity)}</span>
              </button>
            </li>
          ))}
        </ul>
        <TouchButton className="w-full" onClick={() => onAnswer(null)}>
          Abbrechen
        </TouchButton>
      </div>
    </Dialog>
  )
}
