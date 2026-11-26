import { useId, useState } from 'react'
import { Bar, Button, Checkbox, Label, ListMessage, ScrollArea, SearchInput, SectionTitle, Table, TableHead, Td, TextInput, Th, Tr } from '../../../components/ui'
import { formatOrderNumber } from '../../../lib/orderNumber'
import type { TaskDraft } from './invoiceDrafts'

// Gruppe «Auftrag» links unter «Betrag» (Original `gbxOrder`, XI:1023-1036, `dock="fill"`: Im
// Original dockt `gbxAmount` mit `dock="top"` zuerst und nimmt den oberen Rand, «Auftrag» füllt den
// Rest darunter). Die fakturierbaren Etappen der Aufträge des Dossiers (R-10). Ankreuzen lädt die
// Positionen der Etappe, Abwählen entfernt sie (R-15); «Datum (Von)» ist änderbar und gilt als
// Stichtag der Positionen dieser Etappe (R-14). Darüber wie im Original die Leiste mit Zähler,
// Suchfeld und «Finde Nächstes» (`InvoiceOrderStrip`).
//
// Breiten bei 320 px Spalte (Table dense): Kästchen 40, «Auftr.-Nr.» 84, «Dok.» 56, «Datum (Von)» der
// Rest (139 px; Datumsfeld 115 px).

interface Props {
  tasks: readonly TaskDraft[]
  /** Kästchen und Datum gesperrt (Rechnung gesperrt, kein Recht, lädt). */
  disabled: boolean
  /** Die Etappen werden gerade geladen (Vorschlag). */
  loading: boolean
  /** Text der leeren Liste. */
  emptyText: string
  /** Etappen, deren Positionen gerade geladen werden. */
  pendingTaskIds: ReadonlySet<string>
  onToggle: (task: TaskDraft, checked: boolean) => void
  onDateChange: (task: TaskDraft, date: string) => void
  /** Sprung zum Auftrag (Doppelklick auf die Zeile). */
  onOpenOrder: (orderId: string) => void
}

export function InvoiceTaskList({ tasks, disabled, loading, emptyText, pendingTaskIds, onToggle, onDateChange, onOpenOrder }: Props) {
  const searchId = useId()
  const [search, setSearch] = useState('')
  const [found, setFound] = useState<string | null>(null)
  const rowId = (taskId: string) => `${searchId}-row-${taskId}`
  const checkedCount = tasks.filter((task) => task.isSelected).length

  /** «Finde Nächstes»: nächste Etappe nach der gefundenen, deren Nummer oder Dokument den Text enthält. */
  const findNext = () => {
    const term = search.trim().toLowerCase()
    if (term === '' || tasks.length === 0) {
      return
    }
    const start = found === null ? -1 : tasks.findIndex((task) => task.taskId === found)
    for (let step = 1; step <= tasks.length; step += 1) {
      const task = tasks[(start + step) % tasks.length]
      if (task !== undefined && `${formatOrderNumber(task.orderNumber)} ${task.documentLabel}`.toLowerCase().includes(term)) {
        setFound(task.taskId)
        document.getElementById(rowId(task.taskId))?.scrollIntoView({ block: 'nearest' })
        return
      }
    }
    setFound(null)
  }

  return (
    <section aria-label="Auftrag" className="flex min-h-0 flex-1 flex-col">
      <Bar>
        <SectionTitle level={2} rule={false} className="mb-0 shrink-0">
          Auftrag
        </SectionTitle>
        <span className="shrink-0 text-xs text-ink-muted tabular-nums" role="status">
          {tasks.length === 0 ? '0 Etappen' : `${checkedCount} von ${tasks.length}`}
        </span>
        <Label htmlFor={searchId} srOnly>
          Etappe finden
        </Label>
        <SearchInput
          id={searchId}
          type="text"
          className="min-w-0 flex-1"
          placeholder="Finde Nächstes"
          value={search}
          onChange={(event) => {
            setSearch(event.target.value)
            setFound(null)
          }}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
              event.preventDefault()
              findNext()
            }
          }}
        />
        <Button size="sm" icon="search" aria-label="Finde Nächstes" title="Finde Nächstes" onClick={findNext} />
      </Bar>
      <ScrollArea>
        <Table dense className="table-fixed">
          <TableHead>
            <tr>
              <Th className="w-10">
                <span className="sr-only">Auf der Rechnung</span>
              </Th>
              <Th className="w-[5.25rem]">Auftr.-Nr.</Th>
              <Th className="w-14" title="Dokumentennr.">
                Dok.
              </Th>
              <Th>Datum (Von)</Th>
            </tr>
          </TableHead>
          <tbody>
            {tasks.map((task) => {
              const pending = pendingTaskIds.has(task.taskId)
              const orderText = formatOrderNumber(task.orderNumber)
              return (
                <Tr
                  key={task.taskId}
                  id={rowId(task.taskId)}
                  plain
                  selected={found === task.taskId}
                  onDoubleClick={() => task.orderId !== '' && onOpenOrder(task.orderId)}
                  title="Doppelklick öffnet den Auftrag"
                >
                  <Td>
                    <Checkbox
                      fieldHeight
                      aria-label={`Etappe ${task.documentLabel || task.taskNumber} von Auftrag ${orderText} auf die Rechnung`}
                      checked={task.isSelected}
                      disabled={disabled || pending}
                      onChange={(checked) => onToggle(task, checked)}
                    />
                  </Td>
                  <Td className="tabular-nums">
                    <span className="block truncate">{orderText}</span>
                  </Td>
                  <Td>
                    <span className="block truncate">{pending ? '…' : task.documentLabel || String(task.taskNumber)}</span>
                  </Td>
                  <Td>
                    <TextInput
                      type="date"
                      aria-label={`Datum (Von) der Etappe ${task.documentLabel || task.taskNumber}`}
                      disabled={disabled}
                      value={task.dateFrom}
                      onChange={(event) => event.target.value !== '' && onDateChange(task, event.target.value)}
                    />
                  </Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {loading && (
          <ListMessage loading dense>
            Lädt …
          </ListMessage>
        )}
        {!loading && tasks.length === 0 && <ListMessage dense>{emptyText}</ListMessage>}
      </ScrollArea>
    </section>
  )
}
