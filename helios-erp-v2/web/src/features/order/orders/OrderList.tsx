import { orderStatusLabel } from '../../../lib/orderStatus'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { Bar, Button, Chip, Dialog, Label, LinkButton, ListMessage, Pager, ScrollArea, SearchInput, Select, Table, TableHead, Td, TextInput, Th, Tr } from '../../../components/ui'
import { formatDate } from '../../../lib/format'
import { type CustomerOption, customerApi, customerOptionsByIdsQueryKey } from '../../customer/customers/customerApi'
import { isClerk, isConsultant, useOfferDepartments, useOfferTypeValues, useOfferUsers, userOptions } from '../../quotation/offers/OfferHeaderForm'
import { userOptionName } from '../../systemadmin/users/usersApi'
import { typeOptions } from '../../quotation/offers/offerDrafts'
import { customerLabel, OrderCustomerPicker } from './OrderCustomerPicker'
import { orderApi, type OrderSearch, orderSearchQueryKey, orderTypeGroups } from './orderApi'
import { formatOrderNumber } from '../../../lib/orderNumber'

// Liste der Aufträge mit Suche auf dem Server (Entwurf Auftrag N-02; das Original hatte keine).
// Die Maske zeigt sie, solange kein Auftrag geladen ist, und im Dialog «Suchen» (F3).

const pageSize = 50

interface Criteria {
  text: string
  departmentId: string
  statusNumber: string
  responsibleUserId: string
  externalUserId: string
  customer: CustomerOption | null
  orderDateFrom: string
  orderDateTo: string
  taskDateFrom: string
  taskDateTo: string
}

const emptyCriteria: Criteria = {
  text: '',
  departmentId: '',
  statusNumber: '',
  responsibleUserId: '',
  externalUserId: '',
  customer: null,
  orderDateFrom: '',
  orderDateTo: '',
  taskDateFrom: '',
  taskDateTo: '',
}

const searchOf = (criteria: Criteria, page: number): OrderSearch => ({
  text: criteria.text,
  departmentId: criteria.departmentId || undefined,
  statusNumbers: criteria.statusNumber === '' ? undefined : [Number(criteria.statusNumber)],
  responsibleUserId: criteria.responsibleUserId || undefined,
  externalUserId: criteria.externalUserId || undefined,
  customerId: criteria.customer?.id,
  orderDateFrom: criteria.orderDateFrom || undefined,
  orderDateTo: criteria.orderDateTo || undefined,
  taskDateFrom: criteria.taskDateFrom || undefined,
  taskDateTo: criteria.taskDateTo || undefined,
  page,
  pageSize,
})

const sameCriteria = (a: Criteria, b: Criteria) => JSON.stringify({ ...a, customer: a.customer?.id ?? null }) === JSON.stringify({ ...b, customer: b.customer?.id ?? null })

interface Props {
  /** Öffnet den Auftrag; die Maske fragt vorher nach, wenn Eingaben verloren gingen. */
  onOpen: (orderId: string) => void
  selectedId?: string | null
  /** Im Dialog: ohne Spalte «Sachbearbeiter». */
  compact?: boolean
  idPrefix: string
}

export function OrderList({ onOpen, selectedId = null, compact = false, idPrefix }: Props) {
  const [draft, setDraft] = useState<Criteria>(emptyCriteria)
  const [criteria, setCriteria] = useState<Criteria>(emptyCriteria)
  const [page, setPage] = useState(1)
  const [moreOpen, setMoreOpen] = useState(false)
  const id = (name: string) => `${idPrefix}-${name}`

  const { departments } = useOfferDepartments()
  const { users } = useOfferUsers()
  const statuses = useOfferTypeValues(orderTypeGroups.status).values

  const search = useMemo(() => searchOf(criteria, page), [criteria, page])
  const list = useQuery({ queryKey: orderSearchQueryKey(search), queryFn: () => orderApi.search(search), placeholderData: keepPreviousData })
  const items = useMemo(() => list.data?.items ?? [], [list.data])
  const totalPages = list.data?.totalPages ?? 1

  // Namen der Debitoren gebündelt nachlesen, wenn der Server sie nicht mitliefert (Vertrag 2.1).
  const missingCustomerIds = useMemo(
    () => [...new Set(items.filter((item) => item.customerName === null && item.customerId !== null).map((item) => item.customerId as string))],
    [items],
  )
  const customersQuery = useQuery({
    queryKey: customerOptionsByIdsQueryKey(missingCustomerIds),
    queryFn: () => customerApi.optionsByIds(missingCustomerIds),
    enabled: missingCustomerIds.length > 0,
    staleTime: 60_000,
  })
  const customerNames = useMemo(() => new Map((customersQuery.data ?? []).map((customer) => [customer.id, customer.name])), [customersQuery.data])
  const userNames = useMemo(() => new Map(users.map((user) => [user.id, userOptionName(user)])), [users])

  const apply = (next: Criteria) => {
    setCriteria(next)
    setDraft(next)
    setPage(1)
  }
  const set = <K extends keyof Criteria>(key: K, value: Criteria[K]) => setDraft((current) => ({ ...current, [key]: value }))
  const changed = !sameCriteria(criteria, emptyCriteria)

  return (
    <div className="flex min-h-0 flex-1 flex-col">
      <Bar
        as="form"
        className="flex-wrap"
        onSubmit={(event) => {
          event.preventDefault()
          apply(draft)
        }}
      >
        <Label htmlFor={id('text')} srOnly>
          Aufträge suchen
        </Label>
        <SearchInput
          id={id('text')}
          className="min-w-56 flex-1"
          placeholder="Auftrags-Nr., Titel oder Referenz"
          value={draft.text}
          onChange={(event) => set('text', event.target.value)}
        />
        <Button type="submit" icon="search">
          Suchen
        </Button>
        <Button icon="filter" aria-expanded={moreOpen} onClick={() => setMoreOpen((open) => !open)}>
          Weitere Kriterien
        </Button>
      </Bar>

      {moreOpen && (
        <form
          className="flex shrink-0 flex-wrap items-center gap-x-5 gap-y-2 border-b border-line px-4 py-2"
          onSubmit={(event) => {
            event.preventDefault()
            apply(draft)
          }}
        >
          <span className="flex items-center gap-2">
            <Label htmlFor={id('department')}>Bereich</Label>
            <Select id={id('department')} className="w-56" value={draft.departmentId} onChange={(event) => set('departmentId', event.target.value)}>
              <option value="">(alle)</option>
              {departments
                .filter((department) => !department.isDeleted)
                .map((department) => (
                  <option key={department.id} value={department.id}>
                    {department.name}
                  </option>
                ))}
            </Select>
          </span>
          <span className="flex items-center gap-2">
            <Label htmlFor={id('status')}>Status</Label>
            <Select id={id('status')} className="w-52" value={draft.statusNumber} onChange={(event) => set('statusNumber', event.target.value)}>
              <option value="">(alle)</option>
              {typeOptions(statuses, 0).map((option) => (
                <option key={option.value} value={option.value}>
                  {option.label}
                </option>
              ))}
            </Select>
          </span>
          <span className="flex items-center gap-2">
            <Label htmlFor={id('responsible')}>Sachbearbeiter</Label>
            <Select id={id('responsible')} className="w-56" value={draft.responsibleUserId} onChange={(event) => set('responsibleUserId', event.target.value)}>
              <option value="">(alle)</option>
              {userOptions(users, null, isClerk).map((option) => (
                <option key={option.value} value={option.value}>
                  {option.label}
                </option>
              ))}
            </Select>
          </span>
          <span className="flex items-center gap-2">
            <Label htmlFor={id('external')}>Berater/Vermittler</Label>
            <Select id={id('external')} className="w-56" value={draft.externalUserId} onChange={(event) => set('externalUserId', event.target.value)}>
              <option value="">(alle)</option>
              {userOptions(users, null, isConsultant).map((option) => (
                <option key={option.value} value={option.value}>
                  {option.label}
                </option>
              ))}
            </Select>
          </span>
          <span className="flex items-center gap-2">
            <Label htmlFor={id('orderDateFrom')}>Auftragsdatum</Label>
            <TextInput id={id('orderDateFrom')} type="date" className="w-40" value={draft.orderDateFrom} onChange={(event) => set('orderDateFrom', event.target.value)} />
            <span className="text-sm text-ink-muted">–</span>
            <TextInput aria-label="Auftragsdatum bis" type="date" className="w-40" value={draft.orderDateTo} onChange={(event) => set('orderDateTo', event.target.value)} />
          </span>
          <span className="flex items-center gap-2">
            <Label htmlFor={id('taskDateFrom')}>Etappendatum</Label>
            <TextInput id={id('taskDateFrom')} type="date" className="w-40" value={draft.taskDateFrom} onChange={(event) => set('taskDateFrom', event.target.value)} />
            <span className="text-sm text-ink-muted">–</span>
            <TextInput aria-label="Etappendatum bis" type="date" className="w-40" value={draft.taskDateTo} onChange={(event) => set('taskDateTo', event.target.value)} />
          </span>
          <span className="flex min-w-80 items-start gap-2">
            <Label htmlFor={id('customer')}>Kunde</Label>
            {draft.customer === null ? (
              <OrderCustomerPicker inputId={id('customer')} label="Kunde der Aufträge suchen" onPick={(customer) => set('customer', customer)} />
            ) : (
              <span className="py-1">
                <Chip removeLabel={`Kunde «${draft.customer.name}» entfernen`} onRemove={() => set('customer', null)}>
                  {customerLabel(draft.customer)}
                </Chip>
              </span>
            )}
          </span>
          <span className="flex items-center gap-2">
            <Button type="submit" variant="primary" size="sm" icon="search">
              Anwenden
            </Button>
            <Button size="sm" icon="undo" onClick={() => apply(emptyCriteria)} disabled={!changed && sameCriteria(draft, emptyCriteria)}>
              Zurücksetzen
            </Button>
          </span>
        </form>
      )}

      <ScrollArea>
        <Table dense singleLine>
          <TableHead>
            <tr>
              <Th className="w-28">Auftrags-Nr.</Th>
              <Th className="w-28">Datum</Th>
              <Th>Titel</Th>
              <Th>Kunde</Th>
              {!compact && <Th className="w-40">Sachbearbeiter</Th>}
              <Th className="w-40">Status</Th>
            </tr>
          </TableHead>
          <tbody>
            {items.map((item) => {
              const customerName = item.customerName ?? (item.customerId === null ? '' : (customerNames.get(item.customerId) ?? ''))
              return (
                <Tr key={item.id} selected={item.id === selectedId} focusable onClick={() => onOpen(item.id)}>
                  <Td className="tabular-nums">{formatOrderNumber(item.number)}</Td>
                  <Td className="tabular-nums">{item.orderDate === null ? '' : formatDate(item.orderDate)}</Td>
                  <Td>{item.title || <span className="text-ink-subtle">(ohne Titel)</span>}</Td>
                  <Td>{customerName}</Td>
                  {!compact && <Td>{item.responsibleUserId === null ? '' : (userNames.get(item.responsibleUserId) ?? '')}</Td>}
                  <Td>{orderStatusLabel(statuses, item.status)}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {list.isLoading && (
          <ListMessage loading dense>
            Lädt …
          </ListMessage>
        )}
        {list.error && <ListMessage dense>{(list.error as Error).message}</ListMessage>}
        {!list.isLoading && !list.error && items.length === 0 && <ListMessage dense>Kein Auftrag gefunden.</ListMessage>}
      </ScrollArea>

      <Bar position="bottom">
        <span className="text-xs text-ink-muted tabular-nums">{list.data?.totalCount === 1 ? '1 Auftrag' : `${(list.data?.totalCount ?? 0).toLocaleString('de-CH')} Aufträge`}</span>
        {changed && (
          <LinkButton onClick={() => apply(emptyCriteria)} title="Suche auf die Vorgaben zurücksetzen">
            Suche zurücksetzen
          </LinkButton>
        )}
        <Pager
          className="ml-auto"
          page={page}
          totalPages={totalPages}
          busy={list.isFetching}
          onPrevious={() => setPage((current) => Math.max(1, current - 1))}
          onNext={() => setPage((current) => Math.min(totalPages, current + 1))}
        />
      </Bar>
    </div>
  )
}

/** «Suchen» (F3): dieselbe Liste in einem Dialog. */
export function OrderSearchDialog(props: { selectedId: string | null; onClose: () => void; onOpen: (orderId: string) => void }) {
  return (
    <Dialog title="Auftrag suchen" size="lg" onClose={props.onClose}>
      <div className="-mx-6 -mb-6 flex h-[60vh] min-h-80 flex-col border-t border-line">
        <OrderList idPrefix="order-search-dialog" compact selectedId={props.selectedId} onOpen={props.onOpen} />
      </div>
    </Dialog>
  )
}
