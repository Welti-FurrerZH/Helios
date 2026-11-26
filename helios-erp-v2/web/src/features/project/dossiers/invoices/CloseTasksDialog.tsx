import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Badge, Banner, Button, Card, Checkbox, Dialog, DialogActions, FormGrid, Label, ListMessage, SectionTitle, Select, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { formatDate } from '../../../../lib/format'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { billableTasksQueryKey, invoiceApi, invoiceFailure, invoicesOfDossierQueryKey, invoicesQueryKey } from '../../../invoice/invoices/invoiceApi'
import { kindLabel, useInvoiceLabels } from '../../../invoice/invoices/invoiceOptions'
import type { InvoiceSummary, InvoiceTask } from '../../../invoice/invoices/invoiceTypes'
import { dossierAllStepsQueryKey } from '../checklist/dossierStepApi'
import { dossierClosingQueryKey } from '../dossierApi'
import { dossierOrdersRootKey } from '../orders/dossierOrderApi'

// Dialog «Aufträge schliessen» der Leiste «Rechnung» im Dossier (Original `dlgCloseOrder`,
// Project.resolved.xml:1276-1328; Weg W-9): Rechnung des Dossiers wählen («Rechnungs-Nr.»), die
// fakturierbaren Etappen ankreuzen («Auftr.-Nr.», «Dokumentennr.», «Datum (Von)») und «Speichern»:
// Ihre Positionen ohne Rechnungsbezug erhalten Status 99 und den Bezug zur gewählten Rechnung
// (`POST invoice/invoices/{id}/close-tasks`). «Schliessen» schliesst den Dialog.

interface Props {
  dossierId: string
  onClose: () => void
}

const noInvoices: InvoiceSummary[] = []
const noTasks: InvoiceTask[] = []

export function CloseTasksDialog({ dossierId, onClose }: Props) {
  const queryClient = useQueryClient()
  const [invoiceId, setInvoiceId] = useState('')
  const [checked, setChecked] = useState<ReadonlySet<string>>(new Set())
  const [done, setDone] = useState<string | null>(null)
  const { kinds } = useInvoiceLabels()
  const invoicesQuery = useQuery({ queryKey: invoicesOfDossierQueryKey(dossierId), queryFn: () => invoiceApi.byDossier(dossierId) })
  const invoices = invoicesQuery.data ?? noInvoices
  const tasksQuery = useQuery({
    queryKey: billableTasksQueryKey(dossierId, null, invoiceId === '' ? null : invoiceId),
    queryFn: () => invoiceApi.billableTasks(dossierId, null, invoiceId),
    enabled: invoiceId !== '',
  })
  const tasks = invoiceId === '' ? noTasks : (tasksQuery.data ?? noTasks)

  const save = useMutation({
    mutationFn: (job: { invoiceId: string; taskIds: string[] }) => invoiceApi.closeTasks(job.invoiceId, job.taskIds),
    onSuccess: async (_result, job) => {
      setChecked(new Set())
      setDone(job.taskIds.length === 1 ? '1 Etappe ist geschlossen.' : `${job.taskIds.length} Etappen sind geschlossen.`)
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: [...invoicesQueryKey, 'billable-tasks', dossierId] }),
        queryClient.invalidateQueries({ queryKey: dossierOrdersRootKey }),
        queryClient.invalidateQueries({ queryKey: dossierAllStepsQueryKey(dossierId) }),
        queryClient.invalidateQueries({ queryKey: dossierClosingQueryKey(dossierId) }),
      ])
    },
  })

  const toggle = (taskId: string, value: boolean) =>
    setChecked((current) => {
      const next = new Set(current)
      if (value) {
        next.add(taskId)
      } else {
        next.delete(taskId)
      }
      return next
    })

  const invoiceText = (invoice: InvoiceSummary) =>
    `${invoice.number ?? 'Entwurf'} · ${invoice.invoiceDate === '' ? '' : formatDate(invoice.invoiceDate)} · ${kindLabel(kinds, invoice.kind)}`

  const failure = invoicesQuery.error ?? tasksQuery.error ?? save.error

  return (
    // Breite `lg`: «Datum (Von)» und die Marke «auf der Rechnung» brauchen zusammen rund 200 px.
    <Dialog title="Aufträge schliessen" onClose={onClose} dismissible={!save.isPending} size="lg">
      <div className="flex flex-col gap-3.5">
        {failure && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{invoiceFailure(failure).message}</p>
          </Banner>
        )}
        {done !== null && (
          <Banner tone="success" role="status" card>
            <p className="font-medium">{done}</p>
          </Banner>
        )}
        <SectionTitle level={3} className="mb-0">
          nach Daten suchen
        </SectionTitle>
        <FormGrid className="grid-cols-[8rem_minmax(0,1fr)] items-center">
          <Label htmlFor="dossier-close-invoice">Rechnungs-Nr.</Label>
          <Select
            id="dossier-close-invoice"
            value={invoiceId}
            onChange={(event) => {
              setInvoiceId(event.target.value)
              setChecked(new Set())
              setDone(null)
            }}
          >
            <option value="">{invoicesQuery.isLoading ? 'Lädt …' : '(bitte wählen)'}</option>
            {invoices.map((invoice) => (
              <option key={invoice.id} value={invoice.id}>
                {invoiceText(invoice)}
              </option>
            ))}
          </Select>
        </FormGrid>
        <Card className="overflow-hidden">
          <div className="max-h-[calc(100dvh-24rem)] min-h-32 overflow-y-auto">
            <Table dense singleLine>
              <TableHead>
                <tr>
                  <Th className="w-12">
                    <span className="sr-only">Schliessen</span>
                  </Th>
                  <Th className="w-28">Auftr.-Nr.</Th>
                  <Th className="w-28">Dokumentennr.</Th>
                  <Th>Datum (Von)</Th>
                </tr>
              </TableHead>
              <tbody>
                {tasks.map((task) => (
                  <Tr key={task.taskId} selected={checked.has(task.taskId)}>
                    <Td>
                      <Checkbox
                        aria-label={`Etappe ${task.documentLabel || task.taskNumber} von Auftrag ${formatOrderNumber(task.orderNumber)} schliessen`}
                        checked={checked.has(task.taskId)}
                        disabled={save.isPending}
                        onChange={(value) => toggle(task.taskId, value)}
                      />
                    </Td>
                    <Td className="tabular-nums">{formatOrderNumber(task.orderNumber)}</Td>
                    <Td>{task.documentLabel || String(task.taskNumber)}</Td>
                    <Td className="tabular-nums">
                      <span className="flex items-center">
                        <span className="truncate">{task.dateFrom === '' ? '' : formatDate(task.dateFrom)}</span>
                        {task.isSelected && (
                          <Badge className="ml-2" tone="info">
                            auf der Rechnung
                          </Badge>
                        )}
                      </span>
                    </Td>
                  </Tr>
                ))}
              </tbody>
            </Table>
            {invoiceId === '' && <ListMessage dense>Zuerst die Rechnung wählen.</ListMessage>}
            {invoiceId !== '' && tasksQuery.isLoading && (
              <ListMessage loading dense>
                Lädt …
              </ListMessage>
            )}
            {invoiceId !== '' && !tasksQuery.isLoading && !tasksQuery.error && tasks.length === 0 && <ListMessage dense>Keine offenen Etappen im Dossier.</ListMessage>}
          </div>
        </Card>
        <DialogActions>
          <Button onClick={onClose} disabled={save.isPending}>
            Schliessen
          </Button>
          <Button
            variant="primary"
            icon="save"
            disabled={invoiceId === '' || checked.size === 0 || save.isPending}
            onClick={() => save.mutate({ invoiceId, taskIds: [...checked] })}
          >
            {save.isPending ? 'Speichert …' : 'Speichern'}
          </Button>
        </DialogActions>
      </div>
    </Dialog>
  )
}
