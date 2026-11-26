import { useQuery } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { Badge, Banner, Bar, Button, Card, CellButton, Dialog, DialogActions, FormGrid, Label, ListMessage, NumberInput, Table, TableHead, Td, TextInput, Th, Tr } from '../../../../components/ui'
import { formatDate } from '../../../../lib/format'
import { customerApi, customerOptionsByIdsQueryKey } from '../../../customer/customers/customerApi'
import { invoiceApi, invoiceFailure, invoicesOfDossierQueryKey } from '../../../invoice/invoices/invoiceApi'
import { invoiceStatusLabel, statusTone, useInvoiceLabels } from '../../../invoice/invoices/invoiceOptions'
import { invoiceStatus, type InvoiceSummary } from '../../../invoice/invoices/invoiceTypes'

// Dialog «Rechnung öffnen» der Leiste «Rechnung» im Dossier (Original `dlgOpenInvoice`,
// Project.resolved.xml:1172-1201; Entwurf Rechnung 5.11): Kriterien «Rechnungs-Nr.» von/bis und
// «Rechnungsdatum» von/bis, «Suchen» über der Liste, «Zurücksetzen» unten. Die Liste zeigt wie im
// Original «Re.-Nr.», «Re.-Datum», «Kunden-Nr.» und «Kunde» (ein Entwurf trägt seinen Status als Marke,
// wie im Dialog «nach Daten suchen» der Rechnung). Gelesen werden die Rechnungen des Dossiers
// (`GET invoice/invoices/by-dossier/{id}`), gefiltert im Browser; Kunden-Nr. und Name kommen aus den
// Kunden (`options/by-ids`). Ein Klick wählt, Doppelklick, Enter oder «Ok» öffnet die Rechnung.

interface Props {
  dossierId: string
  onClose: () => void
  onOpen: (invoiceId: string) => void
}

interface Criteria {
  numberFrom: string
  numberTo: string
  dateFrom: string
  dateTo: string
}

const noCriteria: Criteria = { numberFrom: '', numberTo: '', dateFrom: '', dateTo: '' }

const noInvoices: InvoiceSummary[] = []

/** Neueste zuerst; Entwürfe ohne Nummer stehen nach Datum dabei. */
const byDateDescending = (left: InvoiceSummary, right: InvoiceSummary) => right.invoiceDate.localeCompare(left.invoiceDate) || (right.number ?? 0) - (left.number ?? 0)

const wholeNumber = (text: string): number | null | undefined => {
  const trimmed = text.trim()
  if (trimmed === '') {
    return null
  }
  return /^\d{1,18}$/.test(trimmed) ? Number(trimmed) : undefined
}

/** Prüft die Kriterien; liefert die erste Meldung oder `null`. */
function checkCriteria(criteria: Criteria): string | null {
  if (wholeNumber(criteria.numberFrom) === undefined || wholeNumber(criteria.numberTo) === undefined) {
    return '«Rechnungs-Nr.» muss eine ganze Zahl sein.'
  }
  if (criteria.dateFrom !== '' && criteria.dateTo !== '' && criteria.dateTo < criteria.dateFrom) {
    return 'Das Rechnungsdatum bis darf nicht vor dem Datum von liegen.'
  }
  return null
}

/** Ohne Angabe gilt eine Grenze nicht; mit einer Grenze fällt eine Rechnung ohne Nummer bzw. Datum heraus. */
function matches(invoice: InvoiceSummary, criteria: Criteria): boolean {
  const from = wholeNumber(criteria.numberFrom) ?? null
  const to = wholeNumber(criteria.numberTo) ?? null
  if ((from !== null || to !== null) && (invoice.number === null || (from !== null && invoice.number < from) || (to !== null && invoice.number > to))) {
    return false
  }
  if ((criteria.dateFrom !== '' || criteria.dateTo !== '') && invoice.invoiceDate === '') {
    return false
  }
  return (criteria.dateFrom === '' || invoice.invoiceDate >= criteria.dateFrom) && (criteria.dateTo === '' || invoice.invoiceDate <= criteria.dateTo)
}

export function OpenInvoiceDialog({ dossierId, onClose, onOpen }: Props) {
  const query = useQuery({ queryKey: invoicesOfDossierQueryKey(dossierId), queryFn: () => invoiceApi.byDossier(dossierId) })
  const all = query.data ?? noInvoices
  const [draft, setDraft] = useState<Criteria>(noCriteria)
  const [applied, setApplied] = useState<Criteria>(noCriteria)
  const [problem, setProblem] = useState<string | null>(null)
  const [chosen, setChosen] = useState<string | null>(null)
  const { statuses } = useInvoiceLabels()
  const invoices = useMemo(() => all.filter((invoice) => matches(invoice, applied)).sort(byDateDescending), [all, applied])

  // Kunden-Nr. und Name: jeder Kunde einmal (meist einer je Dossier).
  const customerIds = useMemo(() => [...new Set(all.flatMap((invoice) => (invoice.customerId === null ? [] : [invoice.customerId])))].sort(), [all])
  const customersQuery = useQuery({
    queryKey: customerOptionsByIdsQueryKey(customerIds),
    queryFn: () => customerApi.optionsByIds(customerIds),
    enabled: customerIds.length > 0,
    staleTime: 5 * 60_000,
  })
  const customers = useMemo(() => new Map((customersQuery.data ?? []).map((customer) => [customer.id, customer])), [customersQuery.data])

  const set = (key: keyof Criteria, value: string) => setDraft((current) => ({ ...current, [key]: value }))

  const search = () => {
    const failure = checkCriteria(draft)
    setProblem(failure)
    if (failure === null) {
      setApplied(draft)
      setChosen(null)
    }
  }

  const reset = () => {
    setDraft(noCriteria)
    setApplied(noCriteria)
    setProblem(null)
    setChosen(null)
  }

  const range = (inputId: string, label: string, fromKey: keyof Criteria, toKey: keyof Criteria, type: 'number' | 'date') => (
    <>
      <Label htmlFor={inputId}>{label}</Label>
      <div className="flex items-center gap-1.5">
        {type === 'date' ? (
          <TextInput id={inputId} type="date" className="min-w-0 flex-1" value={draft[fromKey]} onChange={(event) => set(fromKey, event.target.value)} />
        ) : (
          <NumberInput id={inputId} className="min-w-0 flex-1" value={draft[fromKey]} onChange={(event) => set(fromKey, event.target.value)} />
        )}
        <span aria-hidden="true" className="text-ink-subtle">
          ..
        </span>
        {type === 'date' ? (
          <TextInput aria-label={`${label} bis`} type="date" className="min-w-0 flex-1" value={draft[toKey]} onChange={(event) => set(toKey, event.target.value)} />
        ) : (
          <NumberInput aria-label={`${label} bis`} className="min-w-0 flex-1" value={draft[toKey]} onChange={(event) => set(toKey, event.target.value)} />
        )}
      </div>
    </>
  )

  return (
    <Dialog title="Rechnung öffnen" onClose={onClose} size="lg">
      <form
        noValidate
        className="flex flex-col gap-3.5"
        onSubmit={(event) => {
          event.preventDefault()
          search()
        }}
      >
        {(problem ?? query.error) && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{problem ?? invoiceFailure(query.error).message}</p>
          </Banner>
        )}
        <FormGrid className="max-w-xl grid-cols-[8.5rem_minmax(0,1fr)] items-center">
          {range('dossier-open-invoice-number', 'Rechnungs-Nr.', 'numberFrom', 'numberTo', 'number')}
          {range('dossier-open-invoice-date', 'Rechnungsdatum', 'dateFrom', 'dateTo', 'date')}
        </FormGrid>
        <Card className="overflow-hidden">
          <Bar>
            <Button type="submit" size="sm" icon="search">
              Suchen
            </Button>
            <span className="text-xs text-ink-muted tabular-nums" role="status">
              {invoices.length === 1 ? '1 Rechnung' : `${invoices.length} Rechnungen`}
            </span>
          </Bar>
          <div className="max-h-[calc(100dvh-24rem)] min-h-32 overflow-y-auto">
            <Table dense singleLine>
              <TableHead>
                <tr>
                  <Th className="w-24">Re.-Nr.</Th>
                  <Th className="w-28">Re.-Datum</Th>
                  <Th className="w-24">Kunden-Nr.</Th>
                  <Th>Kunde</Th>
                </tr>
              </TableHead>
              <tbody>
                {invoices.map((invoice) => {
                  const isChosen = invoice.id === chosen
                  const customer = invoice.customerId === null ? undefined : customers.get(invoice.customerId)
                  return (
                    <Tr key={invoice.id} selected={isChosen} onClick={() => setChosen(invoice.id)} onDoubleClick={() => onOpen(invoice.id)}>
                      <Td flush>
                        <CellButton
                          selected={isChosen}
                          className="tabular-nums"
                          onKeyDown={(event) => {
                            if (event.key === 'Enter') {
                              event.preventDefault()
                              onOpen(invoice.id)
                            }
                          }}
                        >
                          {invoice.number ?? <span className="text-ink-subtle">Entwurf</span>}
                        </CellButton>
                      </Td>
                      <Td className="tabular-nums">{invoice.invoiceDate === '' ? '' : formatDate(invoice.invoiceDate)}</Td>
                      <Td className="tabular-nums">{customer?.number ?? ''}</Td>
                      <Td>
                        <span className="flex items-center">
                          <span className="truncate">{customer?.name ?? (customersQuery.isLoading ? '…' : '')}</span>
                          {invoice.status < invoiceStatus.final && (
                            <Badge className="ml-2" tone={statusTone(invoice.status)}>
                              {invoiceStatusLabel(statuses, invoice.status)}
                            </Badge>
                          )}
                        </span>
                      </Td>
                    </Tr>
                  )
                })}
              </tbody>
            </Table>
            {query.isLoading && (
              <ListMessage loading dense>
                Lädt …
              </ListMessage>
            )}
            {!query.isLoading && !query.error && all.length === 0 && <ListMessage dense>Das Dossier hat noch keine Rechnung.</ListMessage>}
            {!query.isLoading && !query.error && all.length > 0 && invoices.length === 0 && <ListMessage dense>Keine Rechnung zu diesen Kriterien.</ListMessage>}
          </div>
        </Card>
        <DialogActions>
          <Button onClick={onClose}>Abbrechen</Button>
          <Button icon="undo" onClick={reset}>
            Zurücksetzen
          </Button>
          <Button variant="primary" disabled={chosen === null} onClick={() => chosen !== null && onOpen(chosen)}>
            Ok
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
