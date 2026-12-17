import { useCallback, useEffect, useState } from 'react'
import { Banner, BannerAction } from '../../../../../../components/ui'
import { type AddChange, clientChangeOf, groupChangeOf, keptAfterAdd } from '../addSelection'
import { ScannerScreen } from '../frame'
import { useQuestions } from '../questions'
import { ScanField } from '../ScanField'
import { failureText, type ScanDraft, scannerApi, scannerKeys, type ScannerOption } from '../scannerApi'
import { completionMessage, formatDateTime, formatQuantity, questions as texts, scanFunctions, scanVerdicts } from '../scannerLogic'
import { LabelValue, Loading, MessageLine, TouchButton } from '../ui'
import { useDraftScanner } from '../useDraftScanner'
import { SearchPicker } from './SearchPicker'

// «Hinzufügen» (Entwurf «Scanner-App» 5.6, WR-S12 bis WR-S15, WR-S40; `AddPage`, `AddViewModel`): «Lagerkunde»
// (heute «Mandant»), «Gruppe», «Artikel» wählen oder eine Artikelnummer scannen; Seriennummern scannen;
// «Hinzufügen» legt sie an (alles oder nichts), «Löschen» setzt die Seite zurück. Ein Wechsel von Lagerkunde oder
// Gruppe nimmt Artikel und Seriennummern weg (`addSelection.ts`).

export function AddPage() {
  const questions = useQuestions()
  const [lastSerial, setLastSerial] = useState('')
  const [client, setClient] = useState<ScannerOption | null>(null)
  const [group, setGroup] = useState<ScannerOption | null>(null)
  const scanner = useDraftScanner({
    onAccepted: (scan, result) => {
      if (result.verdict === scanVerdicts.itemSelected) {
        setClient(result.draft.clientId ? { id: result.draft.clientId, label: result.draft.clientName } : null)
        setGroup(null)
        setLastSerial('')
      } else if (result.verdict === scanVerdicts.added) {
        // Die Liste kommt neueste Zeile zuerst; der Server hat den Code bereinigt (WR-S10, AIM-Kennung).
        const newest = result.draft.items.find((item) => item.itemId === result.draft.itemId)?.lines[0]?.code
        setLastSerial(newest ?? scan.text.replace(/\s+/g, ''))
      }
    },
  })
  const { draft, setDraft, message, setMessage, busy, submit, run, complete } = scanner
  const [loadProblem, setLoadProblem] = useState<string | null>(null)
  const [resumed, setResumed] = useState<string | null>(null)

  const open = useCallback(async (): Promise<ScanDraft | null> => {
    setLoadProblem(null)
    try {
      const opened = await scannerApi.openDraft(scanFunctions.addSerials)
      setDraft(opened)
      setClient(opened.clientId ? { id: opened.clientId, label: opened.clientName } : null)
      setGroup(null)
      return opened
    } catch (failure) {
      setLoadProblem(failureText(failure))
      return null
    }
  }, [setDraft])

  // Läuft der Effekt doppelt (StrictMode in der Entwicklung), teilen sich beide dieselbe Anfrage (`openDraft`).
  useEffect(() => {
    void open().then((opened) => {
      const lines = opened?.items.reduce((sum, item) => sum + item.lines.length, 0) ?? 0
      setResumed(opened && lines > 0 ? `Offene Liste vom ${formatDateTime(opened.updatedAt)}` : null)
    })
  }, [open])

  const lines = draft?.items.flatMap((item) => item.lines) ?? []
  const shownSerial = lastSerial || lines[0]?.code || ''

  /** Liste verwerfen und eine neue, leere öffnen; scheitert das Öffnen, bleibt die Seite ohne Liste (Banner). */
  const discardAndReopen = async (): Promise<ScanDraft | null> => {
    if (!draft || !(await run(() => scannerApi.discard(draft.id)))) {
      return null
    }
    const next = await open()
    if (!next) {
      setDraft(null)
    }
    return next
  }

  /**
   * Folge eines Wechsels ausführen: bei `select` den Lagerkunden ohne Artikel an den Server melden (Artikel und
   * Seriennummern fallen dort weg); `false`, wenn nichts zu tun ist, die Rückfrage verneint wurde oder der Server ablehnt.
   */
  const applyChange = async (change: AddChange, clientId: string): Promise<boolean> => {
    if (change === 'none') {
      return false
    }
    if (change === 'confirmSelect' && !(await questions.ask(texts.changeItem.title, texts.changeItem.text))) {
      return false
    }
    if (change === 'select' || change === 'confirmSelect') {
      if (!draft || !(await run(() => scannerApi.selectItem(draft.id, clientId, null)))) {
        return false
      }
      setLastSerial('')
      setResumed(null)
      setMessage(null)
    }
    return true
  }

  const draftState = draft ? { itemId: draft.itemId, clientId: draft.clientId, lineCount: lines.length } : null

  const chooseClient = async (option: ScannerOption) => {
    if (await applyChange(clientChangeOf(client?.id ?? null, option.id, draftState), option.id)) {
      setClient(option)
      setGroup(null)
    }
  }

  const chooseGroup = async (option: ScannerOption) => {
    if (client && (await applyChange(groupChangeOf(group?.id ?? null, option.id, draftState), client.id))) {
      setGroup(option)
    }
  }

  const chooseItem = async (option: ScannerOption) => {
    if (!draft || !client || option.id === draft.itemId) {
      return
    }
    if (lines.length > 0 && !(await questions.ask(texts.changeItem.title, texts.changeItem.text))) {
      return
    }
    if (await run(() => scannerApi.selectItem(draft.id, client.id, option.id))) {
      setLastSerial('')
      setResumed(null)
      setMessage(null)
    }
  }

  const finish = async () => {
    if (!draft || !(await questions.ask(texts.addSerials.title, texts.addSerials.text))) {
      return
    }
    const kept = keptAfterAdd(client)
    const outcome = await complete()
    if (!outcome) {
      return
    }
    setLastSerial('')
    setResumed(null)
    // Wie heute bleibt nur der Lagerkunde; Gruppe und Artikel werden leer (`keptAfterAdd`).
    const next = await open()
    if (!next) {
      // Die abgeschlossene Liste gibt es nicht mehr; ohne neue Liste nimmt die Seite keine Scans an (Banner).
      setDraft(null)
    } else if (kept.client) {
      const clientId = kept.client.id
      await run(() => scannerApi.selectItem(next.id, clientId, null))
    }
    setClient(kept.client)
    setGroup(kept.group)
    setMessage(
      completionMessage(`Daten konnten erfolgreich übermittelt werden (${formatQuantity(outcome.created)} Seriennummern erfasst).`, outcome.issues),
    )
  }

  const reset = async () => {
    if (!draft) {
      return
    }
    if (lines.length > 0 && !(await questions.ask(texts.deleteSerials.title, texts.deleteSerials.text))) {
      return
    }
    if (await discardAndReopen()) {
      setClient(null)
      setGroup(null)
      setLastSerial('')
      setResumed(null)
      setMessage(null)
    }
  }

  return (
    <ScannerScreen
      title="Hinzufügen"
      actions={
        <>
          <TouchButton variant="primary" className="flex-1" disabled={!draft?.canComplete || busy} onClick={() => void finish()}>
            Hinzufügen
          </TouchButton>
          <TouchButton className="flex-1" disabled={!draft || busy} onClick={() => void reset()}>
            Löschen
          </TouchButton>
        </>
      }
    >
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
      {!draft && !loadProblem ? (
        <Loading />
      ) : (
        <div className="flex flex-col gap-3 p-3">
          <SearchPicker
            id="scanner-add-client"
            label="Lagerkunde"
            value={client?.label ?? ''}
            disabled={!draft || busy}
            queryKey={() => scannerKeys.clients}
            load={() => scannerApi.clients()}
            onSelect={(option) => void chooseClient(option)}
          />
          <SearchPicker
            id="scanner-add-group"
            label="Gruppe"
            value={group?.label ?? ''}
            disabled={!draft || !client || busy}
            queryKey={() => scannerKeys.groups(client?.id ?? '')}
            load={() => (client ? scannerApi.groups(client.id) : Promise.resolve([]))}
            onSelect={(option) => void chooseGroup(option)}
          />
          <SearchPicker
            id="scanner-add-item"
            label="Artikel"
            value={draft?.itemName ?? ''}
            disabled={!draft || !client || !group || busy}
            serverSearch
            queryKey={(search) => scannerKeys.items(group?.id ?? '', search)}
            load={(search) => (group ? scannerApi.items(group.id, search) : Promise.resolve([]))}
            onSelect={(option) => void chooseItem(option)}
          />
          <dl className="rounded-card border border-line bg-surface px-3 py-2 text-base">
            <LabelValue label="Seriennummer">
              <span className="break-all">{shownSerial}</span>
            </LabelValue>
            <LabelValue label="Anzahl">{String(lines.length)}</LabelValue>
          </dl>
        </div>
      )}
    </ScannerScreen>
  )
}
