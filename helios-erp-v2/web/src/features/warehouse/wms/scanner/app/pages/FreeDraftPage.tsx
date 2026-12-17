import { type ReactNode, useCallback, useEffect, useState } from 'react'
import { Banner, BannerAction } from '../../../../../../components/ui'
import { EmptyHint, FreeItemList, LinesView } from '../DraftLists'
import { ScannerScreen } from '../frame'
import { useQuestions } from '../questions'
import { ScanField } from '../ScanField'
import { failureText, scannerApi } from '../scannerApi'
import { completionMessage, type FreeFunction, formatDateTime, freeFunctionTexts, scanFunctions } from '../scannerLogic'
import { MessageLine, TouchButton, Loading } from '../ui'
import { useDraftScanner } from '../useDraftScanner'

// Einlagern, Entsorgen, Umlagern Ausgang und Eingang (Entwurf «Scanner-App» 5.7 bis 5.9; WR-S41 bis WR-S43):
// Liste öffnen oder fortsetzen (`POST drafts`, «Offene Liste vom …», WR-S20) → Scans → bei Einlagern und Umlagern
// Eingang Platz scannen → Abschluss mit Rückfrage → Meldung → neue, leere Liste.

export interface FreeDraftPageProps {
  scanFunction: FreeFunction
  title: string
  /** Reiter «Auslagern» | «Einlagern» der Seite «Umlagern». */
  tabs?: ReactNode
}

/** «Einlagern» im Seitenregister (`pages.ts`). */
export function StoreInPage({ title }: { title: string }) {
  return <FreeDraftPage scanFunction={scanFunctions.storeIn} title={title} />
}

/** «Entsorgen» im Seitenregister (`pages.ts`). */
export function DisposePage({ title }: { title: string }) {
  return <FreeDraftPage scanFunction={scanFunctions.dispose} title={title} />
}

export function FreeDraftPage({ scanFunction, title, tabs }: FreeDraftPageProps) {
  const texts = freeFunctionTexts[scanFunction]
  const questions = useQuestions()
  const scanner = useDraftScanner()
  const { draft, setDraft, message, setMessage, busy, submit, run, complete } = scanner
  const [loadProblem, setLoadProblem] = useState<string | null>(null)
  const [resumed, setResumed] = useState<string | null>(null)
  const [expandedId, setExpandedId] = useState<string | null>(null)
  const [linesOf, setLinesOf] = useState<string | null>(null)

  const open = useCallback(async () => {
    setLoadProblem(null)
    try {
      const opened = await scannerApi.openDraft(scanFunction)
      setDraft(opened)
      setResumed(opened.items.length > 0 ? `Offene Liste vom ${formatDateTime(opened.updatedAt)}` : null)
    } catch (failure) {
      setLoadProblem(failureText(failure))
    }
  }, [scanFunction, setDraft])

  // Läuft der Effekt doppelt (StrictMode in der Entwicklung), teilen sich beide dieselbe Anfrage (`openDraft`).
  useEffect(() => {
    void open()
  }, [open])

  const finish = async () => {
    if (!draft || !(await questions.ask('Bestätigen', texts.completeQuestion))) {
      return
    }
    const outcome = await complete()
    if (outcome) {
      setExpandedId(null)
      setResumed(null)
      await open()
      setMessage(completionMessage(texts.success, outcome.issues))
    }
  }

  const discard = async () => {
    if (!draft || !(await questions.ask('Bestätigen', texts.deleteQuestion))) {
      return
    }
    if (await run(() => scannerApi.discard(draft.id))) {
      setExpandedId(null)
      setResumed(null)
      setMessage(null)
      await open()
    }
  }

  const shownItem = linesOf ? draft?.items.find((item) => item.itemId === linesOf) : undefined
  if (draft && shownItem) {
    return (
      <LinesView
        item={shownItem}
        busy={busy}
        onBack={() => setLinesOf(null)}
        onRemoveLine={(line) => void run(() => scannerApi.removeLine(draft.id, line.id))}
        onRemoveItem={() => {
          void run(() => scannerApi.removeItem(draft.id, shownItem.itemId)).then(() => setLinesOf(null))
        }}
      />
    )
  }

  const lineCount = draft?.items.reduce((sum, item) => sum + item.lines.length, 0) ?? 0
  return (
    <ScannerScreen
      title={title}
      actions={
        <>
          <TouchButton variant="primary" className="flex-1" disabled={!draft?.canComplete || busy} onClick={() => void finish()}>
            {texts.complete}
          </TouchButton>
          <TouchButton className="flex-1" disabled={!draft || lineCount === 0 || busy} onClick={() => void discard()}>
            Löschen
          </TouchButton>
        </>
      }
    >
      {tabs}
      <ScanField onScan={submit} disabled={!draft} disabledText="Wird geladen …" />
      <MessageLine message={message} onClose={() => setMessage(null)} />
      {loadProblem && (
        <Banner tone="error" action={<BannerAction onClick={() => void open()}>Erneut versuchen</BannerAction>}>
          <p className="font-medium">{loadProblem}</p>
        </Banner>
      )}
      {resumed && (
        <Banner tone="neutral" role="status">
          <p>{resumed}</p>
        </Banner>
      )}
      {texts.needsTarget && draft && (
        <dl className="border-b border-line bg-surface px-3 py-2 text-base">
          <div className="flex gap-2">
            <dt className="text-ink-muted">Lagerplatz:</dt>
            <dd className="min-w-0 flex-1 break-all font-semibold text-ink">{draft.targetCode || '–'}</dd>
          </div>
        </dl>
      )}
      {!draft && !loadProblem ? (
        <Loading />
      ) : draft && draft.items.length === 0 ? (
        <EmptyHint>Seriennummern scannen</EmptyHint>
      ) : (
        draft && (
          <FreeItemList
            items={draft.items}
            expandedId={expandedId}
            onToggle={(itemId) => setExpandedId((current) => (current === itemId ? null : itemId))}
            showsPicture={texts.showsPicture}
            onShowLines={setLinesOf}
            onRemoveItem={(itemId) => void run(() => scannerApi.removeItem(draft.id, itemId))}
            busy={busy}
          />
        )
      )}
    </ScannerScreen>
  )
}
