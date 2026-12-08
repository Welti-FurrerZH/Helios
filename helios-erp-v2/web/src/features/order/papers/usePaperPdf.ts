import { useMutation } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import type { ApiError } from '../../../lib/api'
import type { PaperPdf } from './pdfFetch'

// Erzeugen eines PDF in den Materialschein-Masken (Entwurf «Materialschein» 2.5): Das PDF öffnet sich
// in einem neuen Reiter des Browsers. Der Reiter entsteht sofort beim Klick – nach dem Warten auf den
// Server liesse der Browser kein neues Fenster mehr zu – und erhält das PDF, sobald es da ist.
// Blockiert der Browser den Reiter trotzdem, bietet `PaperPdfBanner` «PDF öffnen» und «Herunterladen».
// Gleiches Vorgehen wie `PaperMenu` der Maske «Auftrag» und `WarehousePrintDialog`.

/** So lange bleibt ein erzeugtes PDF erreichbar, nachdem es ersetzt oder die Maske geschlossen wurde (der Reiter lädt es noch). */
const revokeDelayMs = 60_000

/** Ein erzeugtes PDF mit seiner Adresse im Browser. */
export interface CreatedPaperPdf extends PaperPdf {
  url: string
  /** Der neue Reiter zeigt das PDF; sonst hat der Browser ihn blockiert. */
  shown: boolean
  /** Mit Vermerk gedruckt (nicht nur Vorschau). */
  marked: boolean
}

export interface PaperPdfJob {
  /** Titel des neuen Reiters, solange das PDF entsteht. */
  title: string
  /** Der Aufruf druckt mit Vermerk. */
  marked: boolean
  fetch: () => Promise<PaperPdf>
  /** Läuft nach dem Erzeugen, z. B. um die Liste neu zu laden. */
  onCreated?: (pdf: PaperPdf) => void
}

export interface PaperPdfState {
  /** Startet die Erzeugung; muss im Klick (oder Tastendruck) laufen, damit der Browser den neuen Reiter zulässt. */
  start: (job: PaperPdfJob) => void
  /** Nimmt Ergebnis und Fehler weg. */
  reset: () => void
  created: CreatedPaperPdf | null
  error: ApiError | null
  busy: boolean
  /** Der laufende Aufruf druckt mit Vermerk (für «Druckt …» an der richtigen Schaltfläche). */
  busyMarked: boolean
}

export function usePaperPdf(): PaperPdfState {
  const [created, setCreated] = useState<CreatedPaperPdf | null>(null)
  const urls = useRef<string[]>([])
  const target = useRef<Window | null>(null)
  /** Die Maske ist geschlossen: Ein PDF, das danach noch eintrifft, wird nur noch gezeigt und dann freigegeben. */
  const closed = useRef(false)

  /** Gibt die bisherigen PDF nach einer Frist frei; ein Reiter, der eines zeigt, hat es bis dahin geladen. */
  const releaseUrls = () => {
    const pending = urls.current
    urls.current = []
    if (pending.length > 0) {
      window.setTimeout(() => pending.forEach((url) => URL.revokeObjectURL(url)), revokeDelayMs)
    }
  }

  useEffect(() => {
    closed.current = false
    return () => {
      closed.current = true
      releaseUrls()
    }
  }, [])

  const build = useMutation<PaperPdf, ApiError, PaperPdfJob>({
    mutationFn: (job) => job.fetch(),
    onSuccess: (pdf, job) => {
      releaseUrls()
      const url = URL.createObjectURL(pdf.blob)
      urls.current.push(url)
      const tab = target.current
      const shown = tab !== null && !tab.closed
      if (shown) {
        tab.location.href = url
      }
      target.current = null
      if (closed.current) {
        releaseUrls()
        return
      }
      setCreated({ ...pdf, url, shown, marked: job.marked })
      job.onCreated?.(pdf)
    },
    onError: () => {
      target.current?.close()
      target.current = null
    },
  })

  const start = (job: PaperPdfJob) => {
    if (build.isPending) {
      return
    }
    setCreated(null)
    const opened = window.open('', '_blank')
    if (opened !== null) {
      opened.document.title = job.title
      opened.document.body.textContent = 'PDF wird erstellt …'
    }
    target.current = opened
    build.mutate(job)
  }

  const reset = () => {
    setCreated(null)
    build.reset()
  }

  return {
    start,
    reset,
    created,
    error: build.error,
    busy: build.isPending,
    busyMarked: build.isPending && build.variables?.marked === true,
  }
}
