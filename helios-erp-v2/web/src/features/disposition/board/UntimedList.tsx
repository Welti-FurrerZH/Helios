import { Bar, Button, ListMessage, ScrollArea, Table, TableHead, Td, Th, Tr } from '../../../components/ui'
import { formatDate } from '../../../lib/format'
import { taskStatus } from '../api/boardApi'
import type { ViewTask } from './boardModel'

// Reiter «Überlappender Auftrag» (Scheduling.resolved.xml:570-591): Etappen ohne Uhrzeit, älteste
// zuerst (Regel R-03), mit dem Knopf «Zeit festlegen und disponieren». Spalten wie im Original:
// Bezeichnung, Datum (Von), Datum (Bis), Info, Text.

export interface UntimedListProps {
  views: readonly ViewTask[]
  /** Der Server hat die Liste bei der Höchstzahl abgeschnitten. */
  truncated: boolean
  selectedId: string | null
  canEdit: boolean
  loading: boolean
  onSelect: (taskId: string) => void
  onSetTime: (view: ViewTask) => void
}

export function UntimedList({ views, truncated, selectedId, canEdit, loading, onSelect, onSetTime }: UntimedListProps) {
  const selected = views.find((view) => view.task.taskId === selectedId)
  const canSetTime = canEdit && selected !== undefined && selected.state !== 'beyond' && selected.task.status < taskStatus.scheduled
  return (
    <>
      <Bar>
        <Button size="sm" disabled={!canSetTime} onClick={() => selected !== undefined && onSetTime(selected)}>
          Zeit festlegen und disponieren
        </Button>
        <span className="truncate text-xs text-ink-subtle">
          {truncated ? 'Es sind mehr Bestellungen ohne Zeit vorhanden, als die Liste zeigt (älteste zuerst).' : `${views.length} Bestellung${views.length === 1 ? '' : 'en'} ohne Zeit`}
        </span>
      </Bar>
      <ScrollArea>
        <Table dense singleLine>
          <TableHead>
            <tr>
              <Th>Bezeichnung</Th>
              <Th className="w-28">Datum (Von)</Th>
              <Th className="w-28">Datum (Bis)</Th>
              <Th>Info</Th>
              <Th>Text</Th>
            </tr>
          </TableHead>
          <tbody>
            {views.map((view) => {
              const isSelected = view.task.taskId === selectedId
              return (
                <Tr
                  key={view.task.taskId}
                  focusable
                  selected={isSelected}
                  aria-current={isSelected ? 'true' : undefined}
                  onClick={() => onSelect(view.task.taskId)}
                  onDoubleClick={() => canEdit && view.task.status < taskStatus.scheduled && onSetTime(view)}
                >
                  <Td>{view.label}</Td>
                  <Td className="tabular-nums">{formatDate(view.draft.dateFrom)}</Td>
                  <Td className="tabular-nums">{view.draft.dateTo === null ? '' : formatDate(view.draft.dateTo)}</Td>
                  <Td muted>{view.task.dateTimeText}</Td>
                  <Td muted>{view.task.name !== '' ? view.task.name : view.task.orderTitle}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {loading && <ListMessage loading dense>Lädt …</ListMessage>}
        {!loading && views.length === 0 && <ListMessage dense>Keine Bestellung ohne Zeit.</ListMessage>}
      </ScrollArea>
    </>
  )
}
