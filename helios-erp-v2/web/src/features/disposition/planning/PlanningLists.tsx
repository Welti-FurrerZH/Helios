import type { KeyboardEvent } from 'react'
import { Badge, Bar, CellButton, cx, ListMessage, ScrollArea, SectionTitle, Table, TableHead, Td, Th, Tr } from '../../../components/ui'
import { formatDate } from '../../../lib/format'
import type { PlanningDeduction, PlanningTask } from '../api/planningApi'
import { shortTime } from '../timeline'
import { formatQuantity, taskDemandText, taskLastDay, taskRowHeader, taskTooltip } from './planningModel'

// Reiter «Allgemein», oben: links «Überlappender Auftrag» (Etappen ohne Zeit), rechts
// «Ausfälle/Temporär» (Abzüge je Funktion). Beide Listen lassen sich über «Ansicht» ausblenden.

export interface UntimedTaskListProps {
  tasks: PlanningTask[]
  functionName: (id: string | null) => string
  /** Doppelklick (oder Eingabetaste) auf den Zeilenkopf öffnet den Auftrag. */
  onOpenOrder: (orderId: string) => void
}

/** «Überlappender Auftrag»: Etappen des Zeitraums ohne Uhrzeit (Status unter 25). */
export function UntimedTaskList({ tasks, functionName, onOpenOrder }: UntimedTaskListProps) {
  const openOnEnter = (event: KeyboardEvent<HTMLButtonElement>, orderId: string) => {
    if (event.key === 'Enter') {
      event.preventDefault()
      onOpenOrder(orderId)
    }
  }
  return (
    <section aria-label="Überlappender Auftrag" className="flex min-w-0 flex-1 flex-col">
      <Bar>
        <SectionTitle level={3} rule={false} className="mb-0" addon={<Badge>{tasks.length}</Badge>}>
          Überlappender Auftrag
        </SectionTitle>
      </Bar>
      <ScrollArea>
        <Table dense singleLine>
          <TableHead>
            <tr>
              <Th>Auftrag</Th>
              <Th className="w-28">Datum (Von)</Th>
              <Th className="w-28">Datum (Bis)</Th>
              <Th>Bezeichnung</Th>
              <Th>Info</Th>
            </tr>
          </TableHead>
          <tbody>
            {tasks.map((task) => (
              <Tr key={task.taskId}>
                <Td flush>
                  <CellButton
                    title={taskTooltip(task, functionName)}
                    onDoubleClick={() => onOpenOrder(task.orderId)}
                    onKeyDown={(event) => openOnEnter(event, task.orderId)}
                  >
                    {taskRowHeader(task)}
                  </CellButton>
                </Td>
                <Td>{formatDate(task.dateFrom)}</Td>
                <Td>{formatDate(taskLastDay(task))}</Td>
                <Td>{task.name}</Td>
                <Td muted>{taskDemandText(task, functionName)}</Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {tasks.length === 0 && <ListMessage dense>Keine Etappen ohne Zeit im gewählten Zeitraum.</ListMessage>}
      </ScrollArea>
    </section>
  )
}

export interface DeductionListProps {
  deductions: PlanningDeduction[]
  functionName: (id: string | null) => string
  /** Neben der Liste «Überlappender Auftrag»: feste Breite; allein: die ganze Breite. */
  beside: boolean
}

/** «Ausfälle/Temporär»: Absenzen und disponierte Einsätze (positiv), Agentur-Ressourcen (negativ) je Funktion und Tag. */
export function DeductionList({ deductions, functionName, beside }: DeductionListProps) {
  return (
    <section aria-label="Ausfälle/Temporär" className={cx('flex min-w-0 flex-col', beside ? 'w-[30rem] shrink-0 border-l border-line' : 'flex-1')}>
      <Bar>
        <SectionTitle level={3} rule={false} className="mb-0" addon={<Badge>{deductions.length}</Badge>}>
          Ausfälle/Temporär
        </SectionTitle>
      </Bar>
      <ScrollArea>
        <Table dense singleLine>
          <TableHead>
            <tr>
              <Th>Funktion</Th>
              <Th className="w-24">Datum</Th>
              <Th className="w-20">Zeit von</Th>
              <Th className="w-20">Zeit bis</Th>
              <Th className="w-20" numeric>
                Menge
              </Th>
            </tr>
          </TableHead>
          <tbody>
            {deductions.map((entry, index) => {
              const wholeDay = entry.timeFrom === null && entry.timeTo === null
              return (
                <Tr key={`${entry.functionId}-${entry.date}-${entry.timeFrom ?? ''}-${entry.timeTo ?? ''}-${index}`}>
                  <Td>{functionName(entry.functionId)}</Td>
                  <Td>{formatDate(entry.date)}</Td>
                  <Td muted={wholeDay}>{wholeDay ? 'ganztags' : shortTime(entry.timeFrom)}</Td>
                  <Td>{shortTime(entry.timeTo)}</Td>
                  <Td numeric>{formatQuantity(entry.quantity)}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {deductions.length === 0 && <ListMessage dense>Keine Ausfälle und keine temporären Ressourcen im Zeitraum.</ListMessage>}
      </ScrollArea>
    </section>
  )
}
