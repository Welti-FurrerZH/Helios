import { useEffect, useRef, useState } from 'react'
import { Banner, BannerAction, Button } from '../../../../components/ui'
import { ApiError, type ApiErrorDetail } from '../../../../lib/api'
import { messageOf } from './storageFormat'

// Listen des Kundenlagers als PDF (Entwurf Kundenlager 5.7, 5.8): Der Server erzeugt das PDF, die Maske
// öffnet es in einem neuen Reiter. Blockiert der Browser den Reiter, bietet sie «PDF öffnen» und
// «Herunterladen» an (Muster: `features/warehouse/print/WarehousePrintDialog.tsx`). Drucken ändert nichts.

/** Ein PDF zu erzeugen dauert länger als ein gewöhnlicher Aufruf. */
const pdfTimeoutMs = 60_000

/** So lange bleibt ein erzeugtes PDF nach dem Schliessen erreichbar (der neue Reiter lädt es noch). */
const revokeDelayMs = 60_000

export interface StoragePdf {
  blob: Blob
  fileName: string
  pageCount: number
}

export interface CreatedPdf {
  url: string
  fileName: string
  pageCount: number
  title: string
  /** Der neue Reiter zeigt das PDF; sonst hat der Browser ihn blockiert. */
  shown: boolean
}

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value)

const textOf = (value: unknown): string | undefined => (typeof value === 'string' && value !== '' ? value : undefined)

function fileNameOf(response: Response, fallback: string): string {
  const disposition = response.headers.get('Content-Disposition') ?? ''
  const encoded = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1]
  if (encoded !== undefined) {
    try {
      return decodeURIComponent(encoded.trim())
    } catch {
      // Unlesbar kodiert: weiter mit der einfachen Form.
    }
  }
  const plain = /filename="?([^";]+)"?/i.exec(disposition)?.[1]
  return plain?.trim() || fallback
}

function detailsOf(errors: unknown): ApiErrorDetail[] {
  if (!Array.isArray(errors)) {
    return []
  }
  return errors.flatMap((entry: unknown): ApiErrorDetail[] => {
    const message = isRecord(entry) ? textOf(entry.message) : undefined
    return isRecord(entry) && message !== undefined
      ? [{ code: textOf(entry.code) ?? 'helios.technical.unexpected', message, property: textOf(entry.property), rule: textOf(entry.rule) }]
      : []
  })
}

/**
 * Liest ein PDF des Servers (`GET`, Pfad unter `/api/v1`). Wirft bei jeder Fehlerantwort einen
 * {@link ApiError}, auch wenn der Server nicht erreichbar ist.
 */
export async function fetchStoragePdf(path: string, fallbackName: string): Promise<StoragePdf> {
  let response: Response
  try {
    response = await fetch(`/api/v1${path}`, {
      method: 'GET',
      // «X-Helios-Request» wie bei allen Aufrufen der Oberfläche (Schutz gegen untergeschobene Anfragen).
      headers: { Accept: 'application/pdf, application/problem+json', 'X-Helios-Request': '1' },
      credentials: 'same-origin',
      signal: typeof AbortSignal !== 'undefined' && typeof AbortSignal.timeout === 'function' ? AbortSignal.timeout(pdfTimeoutMs) : undefined,
    })
  } catch (failure) {
    const timedOut = isRecord(failure) && failure.name === 'TimeoutError'
    throw timedOut
      ? new ApiError(0, 'helios.technical.timeout', 'Der Server antwortet nicht.', [])
      : new ApiError(0, 'helios.technical.unreachable', 'Der Server ist nicht erreichbar.', [])
  }

  if (!response.ok) {
    let body: unknown
    try {
      body = await response.json()
    } catch {
      body = undefined
    }
    const problem = isRecord(body) ? body : {}
    const fallback = response.status === 401 ? 'Die Sitzung ist abgelaufen. Bitte neu anmelden.' : `Unerwarteter Fehler (HTTP ${response.status}).`
    throw new ApiError(
      response.status,
      textOf(problem.code) ?? 'helios.technical.unexpected',
      textOf(problem.detail) ?? textOf(problem.title) ?? fallback,
      detailsOf(problem.errors),
    )
  }

  const blob = await response.blob()
  const pages = Number.parseInt(response.headers.get('X-Helios-Page-Count') ?? '', 10)
  return {
    blob: blob.type === 'application/pdf' ? blob : new Blob([blob], { type: 'application/pdf' }),
    fileName: fileNameOf(response, fallbackName),
    pageCount: Number.isFinite(pages) ? pages : 0,
  }
}

export interface PdfJob {
  busy: boolean
  failure: unknown
  created: CreatedPdf | null
  /** Startet die Erzeugung; muss im Klick laufen, damit der Browser den neuen Reiter zulässt. */
  start: (title: string, path: string, fallbackName: string) => void
  /** Zeigt das zuletzt erzeugte PDF in einem neuen Reiter. */
  open: () => void
  download: () => void
  reset: () => void
}

/** Erzeugt ein PDF und zeigt es in einem neuen Reiter; hält Fehler und das Ergebnis für die Anzeige. */
export function usePdfJob(): PdfJob {
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<unknown>(null)
  const [created, setCreated] = useState<CreatedPdf | null>(null)
  const urls = useRef<string[]>([])

  useEffect(
    () => () => {
      const pending = urls.current
      window.setTimeout(() => pending.forEach((url) => URL.revokeObjectURL(url)), revokeDelayMs)
    },
    [],
  )

  const start = (title: string, path: string, fallbackName: string) => {
    if (busy) {
      return
    }
    setFailure(null)
    setCreated(null)
    const tab = window.open('', '_blank')
    if (tab !== null) {
      tab.document.title = title
      tab.document.body.textContent = 'PDF wird erstellt …'
    }
    setBusy(true)
    fetchStoragePdf(path, fallbackName)
      .then((pdf) => {
        const url = URL.createObjectURL(pdf.blob)
        urls.current.push(url)
        const shown = tab !== null && !tab.closed
        if (shown) {
          tab.location.href = url
        }
        setCreated({ url, fileName: pdf.fileName, pageCount: pdf.pageCount, title, shown })
      })
      .catch((reason: unknown) => {
        tab?.close()
        setFailure(reason)
      })
      .finally(() => setBusy(false))
  }

  const open = () => {
    if (created !== null) {
      window.open(created.url, '_blank')
    }
  }

  const download = () => {
    if (created === null) {
      return
    }
    const link = document.createElement('a')
    link.href = created.url
    link.download = created.fileName
    document.body.append(link)
    link.click()
    link.remove()
  }

  const reset = () => {
    setFailure(null)
    setCreated(null)
  }

  return { busy, failure, created, start, open, download, reset }
}

/** Meldungen eines Drucks in einem Dialog: Fehler, erzeugtes PDF und der Hinweis bei blockiertem Reiter. */
export function PdfResult({ job }: { job: PdfJob }) {
  return (
    <>
      {job.failure !== null && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{messageOf(job.failure)}</p>
        </Banner>
      )}
      {job.created !== null && (
        <Banner tone="success" role="status" card>
          <p className="font-medium">
            {job.created.title}: {job.created.fileName}
            {job.created.pageCount > 0 && ` (${job.created.pageCount} ${job.created.pageCount === 1 ? 'Seite' : 'Seiten'})`}
          </p>
          {!job.created.shown && <p className="mt-1 text-xs">Der Browser hat den neuen Reiter blockiert: «PDF öffnen» zeigt das PDF.</p>}
        </Banner>
      )}
    </>
  )
}

/** Schaltflächen «PDF öffnen» und «Herunterladen» zum erzeugten PDF (in `DialogActions`). */
export function PdfButtons({ job }: { job: PdfJob }) {
  if (job.created === null) {
    return null
  }
  return (
    <>
      <Button onClick={job.open}>PDF öffnen</Button>
      <Button onClick={job.download}>Herunterladen</Button>
    </>
  )
}

/** Dieselben Meldungen als Streifen einer Maske (Druck ohne Dialog). */
export function PdfBanners({ job }: { job: PdfJob }) {
  return (
    <>
      {job.failure !== null && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={job.reset}>Schliessen</BannerAction>}>
          <p className="font-medium">{messageOf(job.failure)}</p>
        </Banner>
      )}
      {job.created !== null && !job.created.shown && (
        <Banner
          tone="info"
          action={
            <span className="flex items-center gap-2">
              <BannerAction onClick={job.open}>PDF öffnen</BannerAction>
              <BannerAction onClick={job.download}>Herunterladen</BannerAction>
              <BannerAction onClick={job.reset}>Schliessen</BannerAction>
            </span>
          }
        >
          <p>{`Der Browser hat den neuen Reiter blockiert. ${job.created.title} ist erstellt (${job.created.fileName}).`}</p>
        </Banner>
      )}
    </>
  )
}
