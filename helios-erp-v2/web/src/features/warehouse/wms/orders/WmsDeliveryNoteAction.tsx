import { useQuery } from '@tanstack/react-query'
import { type JSX, useEffect, useRef, useState } from 'react'
import { Banner, Button, Checkbox, Dialog, DialogActions, FieldHint, ToolbarButton } from '../../../../components/ui'
import { useAuth } from '../../../auth/authContext'
import type { OrderActionProps } from '../../../order/orders/extensions'
import { getDeskCapabilities, printDeliveryNote, wmsDeskCapabilitiesQueryKey, type WmsPrintResult } from '../shared/wmsPrintApi'
import { wmsOrderApi, wmsTaskQueryKey } from './wmsOrderApi'
import { wmsTaskLabel } from './wmsOrderRules'

// Aktion «Lieferschein WMS» in der Werkzeugleiste der Maske «Auftrag» (Entwurf Teil 2 2.7, 4.6 WR-M47,
// 5.6; Original `BLW/clsOrder.cs:1790-1898`): Lieferschein der gewählten Etappe mit ihren
// Kundenartikel-Zeilen als PDF, auf Wunsch an der Etappe abgelegt (Dokumentablage). Nur sichtbar, wenn
// die Etappe zu einem Lagerauftrag gehört; ohne Etappe gesperrt.

/** Recht der Route (`WmsPrintController`: Lesen des Auftrags). */
const viewPermission = 'order.orders.view'

/** So lange bleibt ein erzeugtes PDF erreichbar (der neue Reiter lädt es noch). */
const revokeDelayMs = 60_000

const messageOf = (failure: unknown) => (failure instanceof Error ? failure.message : 'Der Aufruf ist gescheitert.')

interface Created extends WmsPrintResult {
  url: string
  shown: boolean
}

export function WmsDeliveryNoteAction({ orderId, taskId }: OrderActionProps): JSX.Element {
  const { hasPermission } = useAuth()
  // Etappe, die zu einem Lagerauftrag gehört (geprüft); eine andere Etappe zeigt die Aktion erst nach der Prüfung.
  const [wmsTaskId, setWmsTaskId] = useState<string | null>(null)
  const [open, setOpen] = useState(false)

  useEffect(() => {
    let cancelled = false
    if (taskId === null) {
      return undefined
    }
    void wmsOrderApi.isWmsTask(taskId).then((value) => {
      if (!cancelled) {
        setWmsTaskId(value ? taskId : null)
      }
    })
    return () => {
      cancelled = true
    }
  }, [taskId])

  if (!hasPermission(viewPermission) || taskId === null || wmsTaskId !== taskId) {
    return <></>
  }
  return (
    <>
      <ToolbarButton icon="print" title="Lieferschein der gewählten Etappe mit den Kundenartikeln (PDF)" onClick={() => setOpen(true)}>
        Lieferschein WMS
      </ToolbarButton>
      {open && <DeliveryNoteDialog orderId={orderId} taskId={taskId} onClose={() => setOpen(false)} />}
    </>
  )
}

function DeliveryNoteDialog({ orderId, taskId, onClose }: { orderId: string; taskId: string; onClose: () => void }) {
  const capabilities = useQuery({ queryKey: wmsDeskCapabilitiesQueryKey, queryFn: getDeskCapabilities, staleTime: 5 * 60_000, retry: false })
  const task = useQuery({ queryKey: wmsTaskQueryKey(taskId), queryFn: () => wmsOrderApi.task(taskId) })
  const [store, setStore] = useState<boolean | null>(null)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const [created, setCreated] = useState<Created | null>(null)
  const urls = useRef<string[]>([])

  useEffect(
    () => () => {
      const pending = urls.current
      window.setTimeout(() => pending.forEach((url) => URL.revokeObjectURL(url)), revokeDelayMs)
    },
    [],
  )

  const facts = capabilities.data
  const archive = facts?.documentArchive === true
  // Vorgabe des Servers (`StoreDeliveryNoteByDefault`); fehlt sie, wird abgelegt wie im Original.
  const storeDefault = facts !== undefined && 'storeDeliveryNoteByDefault' in facts && typeof facts.storeDeliveryNoteByDefault === 'boolean' ? facts.storeDeliveryNoteByDefault : true
  const storeAtTask = archive && (store ?? storeDefault)
  const view = task.data?.task
  const label = view === undefined || view === null ? '' : wmsTaskLabel(view)

  const create = async () => {
    if (busy) {
      return
    }
    setBusy(true)
    setFailure(null)
    setCreated(null)
    // Den Reiter jetzt öffnen, solange der Klick gilt; danach blockiert der Browser ein neues Fenster.
    const opened = window.open('', '_blank')
    if (opened !== null) {
      opened.document.title = 'Lieferschein WMS'
      opened.document.body.textContent = 'PDF wird erstellt …'
    }
    try {
      const pdf = await printDeliveryNote(orderId, taskId, storeAtTask)
      const url = URL.createObjectURL(pdf.blob)
      urls.current.push(url)
      const shown = opened !== null && !opened.closed
      if (shown) {
        opened.location.href = url
      }
      setCreated({ ...pdf, url, shown })
    } catch (error) {
      opened?.close()
      setFailure(messageOf(error))
    } finally {
      setBusy(false)
    }
  }

  return (
    <Dialog title="Lieferschein WMS" size="md" dismissible={!busy} onClose={onClose}>
      <p className="text-sm">
        Etappe <span className="font-medium">{label || '…'}</span>
        {view?.clientName ? ` · Lagerkunde ${view.clientName}` : ''}
      </p>
      {archive ? (
        <Checkbox label="an der Etappe ablegen" checked={storeAtTask} disabled={busy} onChange={(checked) => setStore(checked)} />
      ) : (
        facts !== undefined && <FieldHint>Die Dokumentablage ist nicht angeschlossen; der Lieferschein wird nur als PDF erstellt.</FieldHint>
      )}
      {failure !== null && <Banner tone="error">{failure}</Banner>}
      {created !== null && (
        <Banner tone={created.warnings.length > 0 ? 'warning' : 'success'}>
          <p className="font-medium">
            {`Lieferschein erstellt${created.documentId !== null ? ' und an der Etappe abgelegt' : ''}.`}
            {created.shown ? '' : ' Der Browser hat das neue Fenster gesperrt; «PDF öffnen» zeigt ihn.'}
          </p>
          {created.warnings.length > 0 && (
            <ul className="mt-1 list-disc pl-5 text-sm">
              {created.warnings.map((warning) => (
                <li key={warning}>{warning}</li>
              ))}
            </ul>
          )}
        </Banner>
      )}
      <DialogActions>
        {created !== null && (
          <Button icon="preview" onClick={() => window.open(created.url, '_blank')}>
            PDF öffnen
          </Button>
        )}
        <Button variant="ghost" disabled={busy} onClick={onClose}>
          Schliessen
        </Button>
        <Button variant="primary" icon="print" disabled={busy} onClick={() => void create()}>
          {busy ? 'Erstellt …' : 'PDF erstellen'}
        </Button>
      </DialogActions>
    </Dialog>
  )
}
