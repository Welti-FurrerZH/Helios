import { useMutation } from '@tanstack/react-query'
import { useEffect, useId, useRef, useState } from 'react'
import { Banner, Button, Dialog, DialogActions, Field, FieldHint, Select } from '../../../components/ui'
import type { ApiError } from '../../../lib/api'
import { formatDate } from '../../../lib/format'
import { useAuth } from '../../auth/authContext'
import { type DispositionListKind, type DispositionListPdf, type DispositionListRequest, dispositionLists, fetchDispositionList } from '../api/printApi'
import { DateRangeDialog, type DateRangeValues } from './DateRangeDialog'

// Dialog «Disposition Liste wählen» (Original `dlgDispoSelectPrintlist`, Ctrl+P der Tafel; Entwurf
// Disposition 5.6, Paket D6): Auswahl der Liste in der Reihenfolge des Originals, «OK» und
// «Abbrechen». Listen mit Zeitraum fragen wie das Original in einem zweiten Dialog nach «Datum
// von … bis» (und Mitarbeiter bzw. Sortierung). Die Liste entsteht als PDF aus dem gespeicherten
// Stand und öffnet sich in einem neuen Reiter; Drucken ändert keinen Status.
//
// Abweichung: Die Liste «Mitarbeiter/Fahrzeug Einsatz pro Tag» fragt im Original nochmals nach
// Bereich und Datum; hier gelten Tag und Bereich der Tafel.

export interface SchedulingPrintDialogProps {
  /** Tag der Tafel als «JJJJ-MM-TT». */
  date: string
  /** Dispositionsbereich der Tafel. */
  departmentId: string
  onClose: () => void
  /** Vorgewählte Liste (Nummer des Originals), z. B. 3 aus der Planung. */
  preset?: number
}

/** Rechte, mit denen der Server die Listen erzeugt (`DispositionPermissions`). */
const boardView = 'disposition.board.view'
const planningView = 'disposition.planning.view'

/** Nummer der Auftragsliste: die einzige Liste, die auch das Leserecht der Planung druckt. */
const orderListKind: DispositionListKind = 3

/** So lange bleibt ein erzeugtes PDF nach dem Schliessen des Dialogs erreichbar (der neue Reiter lädt es noch). */
const revokeDelayMs = 60_000

interface CreatedPdf extends DispositionListPdf {
  url: string
  title: string
  /** Der neue Reiter zeigt das PDF; sonst blockierte der Browser ihn und der Dialog bietet «PDF öffnen». */
  shown: boolean
}

export function SchedulingPrintDialog({ date, departmentId, onClose, preset }: SchedulingPrintDialogProps) {
  const listId = useId()
  const { hasPermission } = useAuth()
  const lists = hasPermission(boardView) ? dispositionLists : dispositionLists.filter((entry) => entry.kind === orderListKind && hasPermission(planningView))
  const [kind, setKind] = useState<DispositionListKind>(() => lists.find((entry) => entry.kind === preset)?.kind ?? lists[0]?.kind ?? 1)
  const [askRange, setAskRange] = useState(false)
  const [created, setCreated] = useState<CreatedPdf | null>(null)
  const urls = useRef<string[]>([])
  const target = useRef<Window | null>(null)
  const list = lists.find((entry) => entry.kind === kind)

  useEffect(
    () => () => {
      const pending = urls.current
      window.setTimeout(() => pending.forEach((url) => URL.revokeObjectURL(url)), revokeDelayMs)
    },
    [],
  )

  const build = useMutation<DispositionListPdf, ApiError, { request: DispositionListRequest; title: string }>({
    mutationFn: (job) => fetchDispositionList(job.request),
    onSuccess: (pdf, job) => {
      const url = URL.createObjectURL(pdf.blob)
      urls.current.push(url)
      const tab = target.current
      const shown = tab !== null && !tab.closed
      if (shown) {
        tab.location.href = url
      }
      target.current = null
      setCreated({ ...pdf, url, shown, title: job.title })
    },
    onError: () => {
      target.current?.close()
      target.current = null
    },
  })
  const busy = build.isPending
  const missing = date === '' || departmentId === ''

  /** Startet die Erzeugung; muss im Klick laufen, damit der Browser den neuen Reiter zulässt. */
  const start = (request: DispositionListRequest, title: string) => {
    setCreated(null)
    const opened = window.open('', '_blank')
    if (opened !== null) {
      opened.document.title = title
      opened.document.body.textContent = 'PDF wird erstellt …'
    }
    target.current = opened
    build.mutate({ request, title })
  }

  const onOk = () => {
    if (list === undefined || busy || missing) {
      return
    }
    if (list.usesDateRange) {
      setAskRange(true)
      return
    }
    start({ kind: list.kind, date, departmentId }, list.title)
  }

  const onRange = (values: DateRangeValues) => {
    setAskRange(false)
    if (list === undefined) {
      return
    }
    start(
      {
        kind: list.kind,
        date: values.dateFrom,
        dateTo: values.dateTo,
        departmentId,
        staffMemberId: list.usesStaffMember && values.staffMemberId !== '' ? values.staffMemberId : undefined,
        sort: list.usesSort ? values.sort : undefined,
      },
      list.title,
    )
  }

  const onOpen = () => {
    if (created !== null) {
      window.open(created.url, '_blank')
    }
  }

  const onDownload = () => {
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

  if (askRange && list !== undefined) {
    return (
      <DateRangeDialog
        title={list.rangeTitle}
        date={date}
        departmentId={departmentId}
        withStaffMember={list.usesStaffMember}
        withSort={list.usesSort}
        onCancel={() => setAskRange(false)}
        onConfirm={onRange}
      />
    )
  }

  return (
    <Dialog title="Disposition Liste wählen" size="md" dismissible={!busy} onClose={onClose}>
      <div className="flex flex-col gap-3.5">
        <p className="text-sm">Wählen Sie eine Liste, um Dispositionsdaten auszudrucken.</p>
        {lists.length === 0 ? (
          <Banner tone="warning" role="status" card>
            <p className="font-medium">Für die Drucklisten fehlt das Leserecht der Disposition.</p>
          </Banner>
        ) : (
          <Field label="Liste" htmlFor={listId} layout="stacked" hint={date === '' ? undefined : `Tag der Tafel: ${formatDate(date)}`}>
            <Select
              id={listId}
              autoFocus
              value={kind}
              disabled={busy}
              onChange={(event) => {
                setKind(Number(event.target.value) as DispositionListKind)
                setCreated(null)
                build.reset()
              }}
            >
              {lists.map((entry) => (
                <option key={entry.kind} value={entry.kind}>
                  {entry.title}
                </option>
              ))}
            </Select>
          </Field>
        )}

        {missing && lists.length > 0 && (
          <Banner tone="warning" role="status" card>
            <p className="font-medium">Bitte zuerst in der Tafel Tag und Bereich wählen.</p>
          </Banner>
        )}

        <FieldHint className="mt-0">Gedruckt wird der gespeicherte Stand. Das PDF öffnet sich in einem neuen Reiter des Browsers.</FieldHint>

        {build.error && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{build.error.message}</p>
            {build.error.details.length > 1 && (
              <ul className="mt-1 list-inside list-disc text-xs">
                {build.error.details.map((detail) => (
                  <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
                ))}
              </ul>
            )}
          </Banner>
        )}

        {created !== null && (
          <Banner tone="success" role="status" card>
            <p className="font-medium">
              {created.title}: {created.fileName} ({created.pageCount} {created.pageCount === 1 ? 'Seite' : 'Seiten'})
            </p>
            {!created.shown && <p className="mt-1 text-xs">Der Browser hat den neuen Reiter blockiert: «PDF öffnen» zeigt das PDF.</p>}
          </Banner>
        )}
      </div>
      <DialogActions>
        {created !== null && (
          <>
            <Button onClick={onOpen}>PDF öffnen</Button>
            <Button onClick={onDownload}>Herunterladen</Button>
          </>
        )}
        <Button onClick={onClose} disabled={busy}>
          Abbrechen
        </Button>
        <Button variant="primary" icon="print" onClick={onOk} disabled={list === undefined || missing || busy}>
          {busy ? 'Erstellt …' : 'OK'}
        </Button>
      </DialogActions>
    </Dialog>
  )
}
