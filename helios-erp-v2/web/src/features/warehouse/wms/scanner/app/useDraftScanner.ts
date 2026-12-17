import { useCallback, useEffect, useRef, useState } from 'react'
import { ApiError } from '../../../../../lib/api'
import { signal } from './feedback'
import { useQuestions } from './questions'
import type { ScanEvent } from './ScanField'
import { exchangeScan } from './scanExchange'
import { failureText, isNetworkFailure, type ScanCompletion, type ScanDraft, scannerApi, type ScanResult, withOneRetry } from './scannerApi'
import { newId, noConnectionScanText, noConnectionText, scanVerdicts } from './scannerLogic'
import type { PageMessage } from './ui'

// Ablauf eines Scans auf einer Scanliste (Entwurf «Scanner-App» 5.4 bis 5.9): senden → je nach Antwort das Fach
// erfragen («Aus welchem Fach?», Fachwahl W6b), die Menge erfragen, die Bestätigung erfragen und denselben Scan erneut
// senden (gleiche `scanId`, Fach, Menge und Bestätigung bleiben; `exchangeScan`) → Ton und Meldung. Scans werden der
// Reihe nach verarbeitet. Abschluss mit `bookingId`, die bis zu einer eindeutigen Antwort bleibt (WR-S27).

const sessionExpiredScanText = 'Die Sitzung ist abgelaufen – bitte nach der Anmeldung erneut scannen.'

export interface DraftScanner {
  draft: ScanDraft | null
  setDraft: (draft: ScanDraft | null) => void
  message: PageMessage | null
  setMessage: (message: PageMessage | null) => void
  /** Ein Scan oder eine Aktion läuft. */
  busy: boolean
  submit: (scan: ScanEvent) => void
  /** Führt eine Aktion aus (Löschen einer Zeile, Zwischenspeichern …) und übernimmt die neue Liste. */
  run: (action: () => Promise<ScanDraft | void>) => Promise<boolean>
  /** Abschluss; `null` bei Netzfehler oder Fehlermeldung (die Meldung steht dann schon da). */
  complete: () => Promise<ScanCompletion | null>
  /** Liste neu laden (nach abgewiesenem Abschluss). */
  reload: () => Promise<void>
}

export interface DraftScannerOptions {
  /** Nach einem aufgenommenen Scan (z. B. «Seriennummer» in «Hinzufügen»). */
  onAccepted?: (scan: ScanEvent, result: ScanResult) => void
}

export function useDraftScanner(options: DraftScannerOptions = {}): DraftScanner {
  const questions = useQuestions()
  const [draft, setDraftState] = useState<ScanDraft | null>(null)
  const [message, setMessage] = useState<PageMessage | null>(null)
  const [busyCount, setBusyCount] = useState(0)
  const draftRef = useRef<ScanDraft | null>(null)
  const queue = useRef<Promise<void>>(Promise.resolve())
  const booking = useRef<{ draftId: string; bookingId: string } | null>(null)
  const optionsRef = useRef(options)

  useEffect(() => {
    optionsRef.current = options
  })

  const setDraft = useCallback((next: ScanDraft | null) => {
    draftRef.current = next
    setDraftState(next)
  }, [])

  const track = useCallback(async <T,>(work: () => Promise<T>): Promise<T> => {
    setBusyCount((count) => count + 1)
    try {
      return await work()
    } finally {
      setBusyCount((count) => count - 1)
    }
  }, [])

  const process = useCallback(
    async (scan: ScanEvent) => {
      const current = draftRef.current
      if (!current) {
        return
      }
      const end = await exchangeScan(
        scan,
        (request) => withOneRetry(() => scannerApi.scan(current.id, request)),
        questions,
        (result) => setDraft(result.draft),
      )
      switch (end.kind) {
        case 'failed': {
          signal('error')
          const text =
            end.failure instanceof ApiError && end.failure.status === 401
              ? sessionExpiredScanText
              : failureText(end.failure, noConnectionScanText)
          setMessage({ tone: 'error', text })
          return
        }
        case 'cancelled':
          setMessage(null)
          return
        case 'open':
          return
      }
      const result = end.result
      switch (result.verdict) {
        case scanVerdicts.duplicate:
          signal('notice')
          setMessage({ tone: 'info', text: result.message })
          return
        case scanVerdicts.rejected:
          signal('error')
          setMessage({ tone: 'error', text: result.message || 'Scan abgewiesen.' })
          return
        default:
          // Aufgenommen, Lagerplatz gesetzt, Artikel gewählt; eine Warnung von Teil 1 bleibt sichtbar.
          signal('ok')
          setMessage(result.message ? { tone: result.rule ? 'warning' : 'success', text: result.message } : null)
          optionsRef.current.onAccepted?.(scan, result)
      }
    },
    [questions, setDraft],
  )

  const submit = useCallback(
    (scan: ScanEvent) => {
      queue.current = queue.current.then(() => track(() => process(scan))).catch(() => undefined)
    },
    [process, track],
  )

  const run = useCallback(
    async (action: () => Promise<ScanDraft | void>) =>
      track(async () => {
        try {
          const next = await action()
          if (next) {
            setDraft(next)
          }
          return true
        } catch (failure) {
          signal('error')
          setMessage({ tone: 'error', text: failureText(failure) })
          return false
        }
      }),
    [setDraft, track],
  )

  const reload = useCallback(async () => {
    const current = draftRef.current
    if (!current) {
      return
    }
    try {
      setDraft(await scannerApi.draft(current.id))
    } catch {
      // Die Meldung des Abschlusses bleibt stehen; die Liste zeigt den letzten Stand.
    }
  }, [setDraft])

  const complete = useCallback(
    async () =>
      track(async () => {
        const current = draftRef.current
        if (!current) {
          return null
        }
        if (booking.current?.draftId !== current.id) {
          booking.current = { draftId: current.id, bookingId: newId() }
        }
        const bookingId = booking.current.bookingId
        try {
          const outcome = await withOneRetry(() => scannerApi.complete(current.id, bookingId))
          booking.current = null
          if (outcome.booked) {
            signal('ok')
            setMessage(null)
            return outcome
          }
          signal('error')
          setMessage({
            tone: 'error',
            text: 'Nicht gebucht. Bitte die folgenden Zeilen korrigieren:',
            lines: outcome.issues.length > 0 ? outcome.issues.map((issue) => issue.message) : ['Die Buchung wurde nicht ausgeführt.'],
          })
          await reload()
          return null
        } catch (failure) {
          signal('error')
          // Bei Netzfehler bleibt die `bookingId`: Der nächste Versuch liefert das Ergebnis einer schon gelungenen Buchung.
          if (!isNetworkFailure(failure)) {
            booking.current = null
          }
          setMessage({ tone: 'error', text: failureText(failure, noConnectionText) })
          return null
        }
      }),
    [reload, track],
  )

  return { draft, setDraft, message, setMessage, busy: busyCount > 0, submit, run, complete, reload }
}
