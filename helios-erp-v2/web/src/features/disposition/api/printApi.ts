import { ApiError, type ApiErrorDetail } from '../../../lib/api'

// Drucklisten der Disposition als PDF (Entwurf Disposition 5.6, 8.5, Paket D6; Server:
// `DispositionPrintController`, `GET api/v1/disposition/print/{kind}`). Die Nummern der Listen sind
// die des Auswahldialogs im Original (`dlgDispoSelectPrintlist`); Drucken ändert keinen Status.

/** Nummer einer Liste (Server: `DispositionListKind`). */
export type DispositionListKind = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9

/** Reihenfolge der Auftragsliste (Server: `DispositionListSort`). */
export type DispositionListSort = 1 | 2

export interface DispositionListInfo {
  kind: DispositionListKind
  /** Bezeichnung in der Auswahl, Wortlaut des Originals. */
  title: string
  /** Die Liste fragt in einem zweiten Dialog nach «Datum von … bis». */
  usesDateRange: boolean
  /** Die Liste fragt zusätzlich nach einem Mitarbeiter (leer = alle). */
  usesStaffMember: boolean
  /** Die Liste fragt zusätzlich nach der Sortierung. */
  usesSort: boolean
  /** Titel des zweiten Dialogs im Original. */
  rangeTitle: string
}

const day = { usesDateRange: false, usesStaffMember: false, usesSort: false, rangeTitle: '' }

/** Die Listen in der Reihenfolge des Originals: 1, 5, 4, 2, 8, 9, 6, 7, 3. */
export const dispositionLists: DispositionListInfo[] = [
  { kind: 1, title: 'Disposition Vorschlag (Alles)', ...day },
  { kind: 5, title: 'Disposition Vorschlag (nur mit Zeitangaben)', ...day },
  { kind: 4, title: 'Disposition Vorschlag (nur ohne Zeitangaben)', ...day },
  { kind: 2, title: 'Disposition definitiv', ...day },
  { kind: 8, title: 'Disposition definitiv pro Mitarbeiter', usesDateRange: true, usesStaffMember: true, usesSort: false, rangeTitle: 'Mitarbeiter Einsatz' },
  { kind: 9, title: 'Disposition definitiv Mitarbeiter/Fahrzeug Einsatz pro Tag', ...day },
  { kind: 6, title: 'Wunschpersonen und Wunschfahrzeuge', ...day },
  { kind: 7, title: 'Lade- Abladeliste', usesDateRange: true, usesStaffMember: false, usesSort: false, rangeTitle: 'Datum wählen' },
  { kind: 3, title: 'Auftragsliste', usesDateRange: true, usesStaffMember: false, usesSort: true, rangeTitle: 'Auftragsliste drucken' },
]

/** Längster Zeitraum einer Liste in Tagen (Server: `DispositionLists.MaxRangeDays`). */
export const dispositionListMaxRangeDays = 92

export interface DispositionListRequest {
  kind: DispositionListKind
  /** Tag der Liste bzw. «Datum von» als «JJJJ-MM-TT». */
  date: string
  /** «Datum bis» der Listen mit Zeitraum. */
  dateTo?: string
  departmentId: string
  /** Mitarbeiter der Mitarbeitereinsatzliste; ohne Angabe alle. */
  staffMemberId?: string
  sort?: DispositionListSort
}

/** Eine erzeugte Liste. */
export interface DispositionListPdf {
  blob: Blob
  fileName: string
  pageCount: number
}

/** Ein PDF zu erzeugen dauert länger als ein gewöhnlicher Aufruf. */
const pdfTimeoutMs = 60_000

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

/** Adresse der Liste; Datum und Schlüssel stehen als Abfrageteil dahinter. */
export function dispositionListPath(request: DispositionListRequest): string {
  const query = new URLSearchParams({ date: request.date, departmentId: request.departmentId })
  if (request.dateTo !== undefined && request.dateTo !== '') {
    query.set('dateTo', request.dateTo)
  }
  if (request.staffMemberId !== undefined && request.staffMemberId !== '') {
    query.set('staffMemberId', request.staffMemberId)
  }
  if (request.sort !== undefined) {
    query.set('sort', String(request.sort))
  }
  return `/api/v1/disposition/print/${request.kind}?${query.toString()}`
}

/**
 * Erzeugt eine Liste als PDF. Wirft bei jeder Fehlerantwort einen {@link ApiError}, auch wenn der
 * Server nicht erreichbar ist.
 */
export async function fetchDispositionList(request: DispositionListRequest): Promise<DispositionListPdf> {
  let response: Response
  try {
    response = await fetch(dispositionListPath(request), {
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
    fileName: fileNameOf(response, 'Dispositionsliste.pdf'),
    pageCount: Number.isFinite(pages) ? pages : 0,
  }
}
