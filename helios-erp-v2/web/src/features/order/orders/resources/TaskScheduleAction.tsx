import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'
import { Banner, Button } from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import { toApiError } from '../../../quotation/offers/offerDrafts'
import type { TaskTabProps } from '../extensions'
import { orderStatus } from '../orderApi'
import { assignmentApi } from './assignmentApi'

// Knopf «Disponieren» unter den Zeiten der Bestellung (X:1692; Entwurf 5.6). Der Server prüft Recht
// (vorläufig wer den Auftrag ändern darf, Reg. C-049), «In Disposition anzeigen», Depot-Zeit, Bedarf,
// Dispositionsbereich und zugeteilte Ressourcen und meldet alle fehlenden Angaben zusammen. Danach ist
// die Bestellung gesperrt; zurück geht es nur über die Disposition.

export function TaskScheduleAction({ orderId, taskId, taskStatus, readOnly, onChanged, taskVersion, taskDirty }: TaskTabProps) {
  const [error, setError] = useState<ApiError | null>(null)
  const schedule = useMutation({
    mutationFn: (version: number) => assignmentApi.schedule(orderId, taskId, version),
    onSuccess: () => {
      setError(null)
      onChanged()
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const scheduled = taskStatus >= orderStatus.dispatched
  const disabled = readOnly || scheduled || taskDirty === true || taskVersion === undefined || schedule.isPending
  const title = scheduled
    ? 'Die Bestellung ist disponiert.'
    : taskDirty === true
      ? 'Bitte zuerst die Änderungen an der Bestellung speichern.'
      : 'Bestellung disponieren (kann nur über die Disposition rückgängig gemacht werden)'

  const onClick = () => {
    if (taskVersion === undefined) {
      return
    }
    if (window.confirm('Soll die Bestellung disponiert werden? Danach lässt sie sich nur noch über die Disposition ändern.')) {
      schedule.mutate(taskVersion)
    }
  }

  return (
    <div className="flex flex-col items-start gap-2">
      <Button size="sm" disabled={disabled} title={title} onClick={onClick}>
        {schedule.isPending ? 'Disponiert …' : 'Disponieren'}
      </Button>
      {error !== null && (
        <Banner tone="error" role="alert" card className="w-full">
          {error.details.length > 1 ? (
            <ul className="list-disc pl-5 font-medium">
              {error.details.map((detail) => (
                <li key={detail.message}>{detail.message}</li>
              ))}
            </ul>
          ) : (
            <p className="font-medium">{error.message}</p>
          )}
        </Banner>
      )}
    </div>
  )
}
