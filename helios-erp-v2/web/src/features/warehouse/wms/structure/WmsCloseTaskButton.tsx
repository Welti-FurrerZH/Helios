import { type JSX, useState } from 'react'
import { Button } from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { useAuth } from '../../../auth/authContext'
import { closeTaskQuestion, wmsStructureApi, wmsStructurePermissions } from './wmsStructureApi'

// Knopf «Auftrag schliessen» in der Knopfleiste des Dialogs «aus Auftrag übernehmen» (Original
// `WCTX/Warehouse:735`; Entwurf Teil 2 4.8 WR-M74, A-WM-07): anders als das Original nur auf Knopf,
// mit Rückfrage und Anzahl, nie beim Speichern einer Auslagerung. Ohne das Zusatzrecht
// `warehouse.stock.wmsclosetask` erscheint der Knopf nicht.

export interface WmsCloseTaskButtonProps {
  /** Die gewählte Etappe; `null` = keine gewählt (Knopf gesperrt). */
  taskId: string | null
  /** Nach dem Abschluss (Liste der Etappen neu lesen). */
  onClosed: () => void
}

// Der Server schliesst nur Etappen eines Lagerauftrags (WR-59); im Dialog von LB stehen auch andere Etappen.
const messageOf = (failure: unknown) =>
  failure instanceof ApiError && failure.status === 404
    ? 'Die Etappe gehört zu keinem Lagerauftrag; hier gibt es nichts abzuschliessen.'
    : failure instanceof Error
      ? failure.message
      : 'Der Aufruf ist gescheitert.'

export function WmsCloseTaskButton({ taskId, onClosed }: WmsCloseTaskButtonProps): JSX.Element {
  const { hasPermission } = useAuth()
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState<{ tone: 'error' | 'done'; text: string } | null>(null)

  if (!hasPermission(wmsStructurePermissions.closeTask)) {
    return <></>
  }

  const close = async () => {
    if (taskId === null || busy) {
      return
    }
    setBusy(true)
    setMessage(null)
    try {
      const open = await wmsStructureApi.closeTask(taskId, true)
      if (!window.confirm(closeTaskQuestion(open))) {
        return
      }
      const closed = await wmsStructureApi.closeTask(taskId, false)
      setMessage({ tone: 'done', text: `Abgeschlossen: ${closed} Position${closed === 1 ? '' : 'en'}.` })
      onClosed()
    } catch (error) {
      setMessage({ tone: 'error', text: messageOf(error) })
    } finally {
      setBusy(false)
    }
  }

  return (
    <span className="mr-auto inline-flex min-w-0 items-center gap-2">
      <Button disabled={taskId === null || busy} title="Positionen der gewählten Etappe abschliessen" onClick={() => void close()}>
        {busy ? 'Schliesst …' : 'Auftrag schliessen'}
      </Button>
      {message !== null && (
        <span className={message.tone === 'error' ? 'truncate text-xs text-danger-text' : 'truncate text-xs text-success-text'} title={message.text}>
          {message.text}
        </span>
      )}
    </span>
  )
}
