import { formatDate } from '../../../../lib/format'
import type { TaskTimes } from '../boardModel'
import { TaskTimeDialog } from './TaskTimeDialog'

// Dialog «Zeit festlegen und disponieren» (Scheduling.resolved.xml:247-280): gibt einer Etappe ohne
// Uhrzeit ihre Zeiten; sie wandert als vorläufig disponierte Zeile («Tmp») an den Tag der Tafel
// (Entwurf Disposition 5.2). Vorgabe Depot 07:00–18:00 (Scheduling.resolved.xml:51-52).

/** Vorgabe des Dialogs; auf dem Server `Helios:Disposition:DefaultStartTime` und `DefaultStopTime`. */
export const defaultDepotTimes: TaskTimes = { depotTimeFrom: '07:00:00', depotTimeTo: '18:00:00', customerTimeFrom: null, customerTimeTo: null }

export interface SetTimeDialogProps {
  taskLabel: string
  /** Tag der Tafel, an den die Etappe gesetzt wird. */
  date: string
  onCancel: () => void
  onConfirm: (times: TaskTimes) => void
}

export function SetTimeDialog({ taskLabel, date, onCancel, onConfirm }: SetTimeDialogProps) {
  return (
    <TaskTimeDialog
      title="Zeit festlegen und disponieren"
      taskLabel={taskLabel}
      initial={defaultDepotTimes}
      requireTime
      hint={`Die Bestellung wird am ${formatDate(date)} vorläufig disponiert («Tmp»). Gespeichert wird sie mit «Speichern».`}
      onCancel={onCancel}
      onConfirm={onConfirm}
    />
  )
}
