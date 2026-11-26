import { useMutation, useQuery } from '@tanstack/react-query'
import { useEffect, useId, useRef, useState } from 'react'
import { Banner, Button, Checkbox, Dialog, DialogActions, Field, FieldHint, Select, ToolbarButton } from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import { useAuth } from '../../../auth/authContext'
import type { OrderActionProps } from '../extensions'
import { orderPermissions } from '../orderApi'
import { orderTaskApi, orderTaskQueryKey } from '../tasks/orderTaskApi'
import { fetchOrderPaper, type OrderPaperKind, type OrderPaperPdf, orderPapers } from './orderPaperApi'

// «Papiere» in der Werkzeugleiste der Maske «Auftrag» (Register `orderActions`, Schlüssel `papers`;
// Entwurf Auftrag 5.9, Paket 7). Das Original druckt aus der Auftragsmaske nichts (Print
// abgeschaltet); die Papiere entstehen dort im Dossier und in eigenen Druckmasken. Der Nachbau bietet
// sie hier zusätzlich an: Auftragsschein, Rüst- und Lieferschein der gewählten Bestellung und die
// Auftragsbestätigung des ganzen Auftrags, als PDF ohne Word mit dem Drucklayout des Bereichs.
// «Vorschau» ändert nichts; «Drucken» mit dem Haken «als gedruckt vermerken» setzt den Status wie
// das Original (Entwurf 3.9, N-13) und verlangt das Änderungsrecht.

/** So lange bleibt ein erzeugtes PDF nach dem Schliessen des Dialogs erreichbar (der neue Reiter lädt es noch). */
const revokeDelayMs = 60_000

export function PaperMenu(props: OrderActionProps) {
  const [open, setOpen] = useState(false)
  return (
    <>
      <ToolbarButton icon="print" onClick={() => setOpen(true)} title="Auftragspapiere als PDF">
        Papiere
      </ToolbarButton>
      {open && <PaperDialog {...props} onClose={() => setOpen(false)} />}
    </>
  )
}

interface CreatedPdf extends OrderPaperPdf {
  url: string
  /** Der neue Reiter zeigt das PDF; sonst blockierte der Browser ihn und der Dialog bietet «PDF öffnen». */
  shown: boolean
  marked: boolean
}

function PaperDialog(props: OrderActionProps & { onClose: () => void }) {
  const kindId = useId()
  const { hasPermission } = useAuth()
  const canMark = !props.readOnly && hasPermission(orderPermissions.edit)
  const [kind, setKind] = useState<OrderPaperKind>('order-slip')
  const [mark, setMark] = useState(false)
  const paper = orderPapers.find((entry) => entry.kind === kind) ?? { kind, title: 'Auftragspapier', perTask: true, marks: null }
  const taskId = paper.perTask ? props.taskId : null

  const taskQuery = useQuery({
    queryKey: orderTaskQueryKey(props.orderId, props.taskId ?? ''),
    queryFn: () => orderTaskApi.get(props.orderId, props.taskId ?? ''),
    enabled: props.taskId !== null,
  })
  const task = props.taskId !== null && taskQuery.data?.id === props.taskId ? taskQuery.data : undefined
  const taskLabel = task === undefined ? '' : `Bestellung ${task.number}${task.data.name.trim() !== '' ? `: ${task.data.name.trim()}` : ''}`

  const [created, setCreated] = useState<CreatedPdf | null>(null)
  const urls = useRef<string[]>([])
  const target = useRef<Window | null>(null)

  useEffect(
    () => () => {
      const pending = urls.current
      window.setTimeout(() => pending.forEach((url) => URL.revokeObjectURL(url)), revokeDelayMs)
    },
    [],
  )

  const markPrinted = mark && canMark && paper.marks !== null

  const build = useMutation<OrderPaperPdf, ApiError, { kind: OrderPaperKind; taskId: string | null; markPrinted: boolean }>({
    mutationFn: (job) => fetchOrderPaper(props.orderId, job.taskId, job.kind, job.markPrinted),
    onSuccess: (pdf, job) => {
      const url = URL.createObjectURL(pdf.blob)
      urls.current.push(url)
      const tab = target.current
      const shown = tab !== null && !tab.closed
      if (shown) {
        tab.location.href = url
      }
      target.current = null
      setCreated({ ...pdf, url, shown, marked: job.markPrinted })
      if (job.markPrinted) {
        props.onChanged()
      }
    },
    onError: () => {
      target.current?.close()
      target.current = null
    },
  })

  const missingTask = paper.perTask && props.taskId === null
  const busy = build.isPending

  const onBuild = () => {
    if (missingTask || busy) {
      return
    }
    setCreated(null)
    // Den Reiter jetzt öffnen, solange der Klick gilt; danach blockiert der Browser ein neues Fenster.
    const opened = window.open('', '_blank')
    if (opened !== null) {
      opened.document.title = paper.title
      opened.document.body.textContent = 'PDF wird erstellt …'
    }
    target.current = opened
    build.mutate({ kind, taskId, markPrinted })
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

  return (
    <Dialog title="Auftragspapiere" size="md" dismissible={!busy} onClose={props.onClose}>
      <div className="flex flex-col gap-3.5">
        <Field label="Papier" htmlFor={kindId} layout="stacked" hint={paper.perTask ? (taskLabel || undefined) : 'Ganzer Auftrag mit allen Bestellungen.'}>
          <Select
            id={kindId}
            value={kind}
            disabled={busy}
            onChange={(event) => {
              setKind(event.target.value as OrderPaperKind)
              setCreated(null)
              build.reset()
            }}
          >
            {orderPapers.map((entry) => (
              <option key={entry.kind} value={entry.kind}>
                {entry.title}
              </option>
            ))}
          </Select>
        </Field>

        {missingTask && (
          <Banner tone="warning" role="status" card>
            <p className="font-medium">Bitte zuerst im Reiter «Allgemein» eine Bestellung wählen.</p>
          </Banner>
        )}

        {paper.marks !== null && (
          <Checkbox
            checked={markPrinted}
            disabled={!canMark || busy}
            onChange={(checked) => setMark(checked)}
            label="Als gedruckt vermerken"
            hint={canMark ? paper.marks : 'Vermerken verlangt das Änderungsrecht; die Vorschau ändert nichts.'}
          />
        )}

        <FieldHint>Gedruckt wird der gespeicherte Stand des Auftrags. Das PDF öffnet sich in einem neuen Reiter des Browsers.</FieldHint>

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
          <Banner tone={created.warnings.length > 0 ? 'warning' : 'success'} role="status" card>
            <p className="font-medium">
              {created.fileName} ({created.pageCount} {created.pageCount === 1 ? 'Seite' : 'Seiten'}){created.marked ? ' – als gedruckt vermerkt' : ''}
            </p>
            {created.warnings.length > 0 && (
              <ul className="mt-1 list-inside list-disc text-xs">
                {created.warnings.map((warning) => (
                  <li key={warning}>{warning}</li>
                ))}
              </ul>
            )}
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
        <Button onClick={props.onClose} disabled={busy}>
          Schliessen
        </Button>
        <Button variant="primary" icon="print" onClick={onBuild} disabled={missingTask || busy}>
          {busy ? 'Erstellt …' : markPrinted ? 'Drucken' : 'Vorschau'}
        </Button>
      </DialogActions>
    </Dialog>
  )
}
