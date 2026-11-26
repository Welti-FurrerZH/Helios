import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Button } from '../../../../components/ui'
import { useAuth } from '../../../auth/authContext'
import type { TaskTabProps } from '../extensions'
import { orderApi, orderPermissions, orderQueryKey } from '../orderApi'
import { SeriesDialog } from './SeriesDialog'

// Schaltfläche «Serie» in der Leiste der Bestellungen (X:2415-2423; Entwurf 5.7). Wie «Kopieren»
// darf die Vorlage disponiert sein: Massgebend sind das Recht und die Sperren des Auftrags (R-33,
// R-34), nicht der Status der Bestellung. Die Serie kopiert den gespeicherten Stand.

export function TaskSeriesAction({ orderId, taskId, onChanged, taskDirty }: TaskTabProps) {
  const { hasPermission } = useAuth()
  const orderQuery = useQuery({ queryKey: orderQueryKey(orderId), queryFn: () => orderApi.get(orderId) })
  const [open, setOpen] = useState(false)

  const mayEdit = hasPermission(orderPermissions.edit) && orderQuery.data?.isEditable === true
  const title = !mayEdit
    ? 'Der Auftrag lässt sich nicht ändern.'
    : taskDirty === true
      ? 'Bitte zuerst die Änderungen an der Bestellung speichern.'
      : 'Kopiert die ausgewählte Bestellung in Serie (wöchentlich oder monatlich)'

  return (
    <>
      <Button size="sm" disabled={!mayEdit || taskDirty === true} title={title} onClick={() => setOpen(true)}>
        Serie
      </Button>
      {open && <SeriesDialog orderId={orderId} taskId={taskId} onClose={() => setOpen(false)} onCreated={() => onChanged()} />}
    </>
  )
}
