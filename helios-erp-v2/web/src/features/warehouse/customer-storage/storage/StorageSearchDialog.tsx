import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useMemo, useState, type FormEvent } from 'react'
import {
  Badge,
  Banner,
  Button,
  Chip,
  Dialog,
  DialogActions,
  FieldHint,
  FormGrid,
  Label,
  ListMessage,
  Pager,
  SectionTitle,
  Select,
  Table,
  TableHead,
  Td,
  TextInput,
  Th,
  Tr,
} from '../../../../components/ui'
import { formatDate } from '../../../../lib/format'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { useAuth } from '../../../auth/authContext'
import { customerApi } from '../../../customer/customers/customerApi'
import { dossierApi, fitsRole, formatDossierNumber, userLabel } from '../../../project/dossiers/dossierApi'
import { departmentsApi } from '../../../systemadmin/departments/departmentsApi'
import { userOptionsQueryKey, usersApi } from '../../../systemadmin/users/usersApi'
import { RentOptionPicker } from '../../rentaccounts/RentOptionPicker'
import { messageOf, storageLimits, storagePermissions } from '../shared/storageFormat'
import { customerStorageApi, customerStorageQueryKey, storageSearchQueryKey, type StorageCapabilities, type StorageOrderRow, type StorageOrderSearchParams } from './customerStorageApi'
import { customerLimitText, emptyStorageSearchForm, storageSearchLimits, storageSearchParamsOf, type StorageSearchForm } from './storageSearchForm'

// Suchdialog der Maske «Kundenlager» (Original `dlgSearch`; Entwurf Kundenlager 5.1, A-KL-10): oben «nach
// Daten suchen» mit den Kriterien in der Reihenfolge des Originals in zwei Spalten, darunter die Treffer
// (Auftr.-Nr., Auftragsdatum, Kunde, dazu das Dossier), auf dem Server geblättert. Derselbe Dialog dient
// «Neu» mit dem Titel «Neu – Auftrag wählen» (A-KL-21).
//
// Gegenüber dem Original: «Dossier» und «Dossier-Bezeichnung» sind ein Auswahlfeld; «Auftragsdatum» heisst
// «Etappendatum», weil es die Etappe filtert (F-KL-18); Künstler, Objekttitel und Kunden-Referenz entfallen
// (W-KL-09); Re.-Nr. nur, wenn die Rechnungen angeschlossen sind. Den Bereich wählt nur ein Administrator;
// sonst gilt auf dem Server der eigene (A-KL-12). Aufträge inaktiver Dossiers sind gekennzeichnet (A-KL-23).
// Die Kundenauswahl bietet auch inaktive und gesperrte Kunden (gekennzeichnet; das Original nur aktive,
// `CustomerWarehouse.resolved.xml:334-340`), damit Aufträge mit Gütern solcher Kunden auffindbar bleiben.
// Die Kriterien und ihre Grenzen (höchstens 100 Kunden, Länge der Anfrage) stehen in `storageSearchForm.ts`.

interface Props {
  /** `new`: «Neu – Auftrag wählen», danach eröffnet die Maske das Lagermiete-Konto. */
  mode: 'open' | 'new'
  capabilities: StorageCapabilities
  initial: StorageSearchForm
  busy: boolean
  /** Fehler der Maske beim Öffnen des gewählten Auftrags. */
  failure: unknown
  onCancel: () => void
  onConfirm: (row: StorageOrderRow, form: StorageSearchForm) => void
}

export function StorageSearchDialog({ mode, capabilities, initial, busy, failure, onCancel, onConfirm }: Props) {
  const { hasPermission, session } = useAuth()
  const canChooseDepartment = hasPermission(storagePermissions.administrator)
  const [form, setForm] = useState<StorageSearchForm>(initial)
  const [params, setParams] = useState<StorageOrderSearchParams | null>(null)
  const [inputError, setInputError] = useState<string | null>(null)
  const [picked, setPicked] = useState<StorageOrderRow | null>(null)

  const departments = useQuery({
    queryKey: [...customerStorageQueryKey, 'departments'],
    queryFn: () => departmentsApi.options({}),
    staleTime: 5 * 60_000,
  })
  const users = useQuery({ queryKey: userOptionsQueryKey(true, false), queryFn: () => usersApi.options(true, false), staleTime: 5 * 60_000 })
  const result = useQuery({
    queryKey: params === null ? [...customerStorageQueryKey, 'search', 'none'] : storageSearchQueryKey(params),
    queryFn: () => customerStorageApi.search(params as StorageOrderSearchParams),
    enabled: params !== null,
    placeholderData: keepPreviousData,
  })

  const department = departments.data?.find((entry) => entry.id === form.departmentId)
  const branches = (department?.branches ?? []).filter((branch) => !branch.isDeleted || branch.id === form.branchId)
  const responsibles = useMemo(() => (users.data ?? []).filter((user) => fitsRole(user, 'responsible')), [users.data])
  const consultants = useMemo(() => (users.data ?? []).filter((user) => fitsRole(user, 'consultant')), [users.data])

  const customerLimitReached = form.customers.length >= storageSearchLimits.customers

  const update = (patch: Partial<StorageSearchForm>) => setForm((current) => ({ ...current, ...patch }))

  const search = (event?: FormEvent) => {
    event?.preventDefault()
    const next = storageSearchParamsOf(form, capabilities)
    if (typeof next === 'string') {
      setInputError(next)
      return
    }
    setInputError(null)
    setPicked(null)
    setParams(next)
  }

  const reset = () => {
    // «Zurücksetzen» behält den Bereich.
    setForm((current) => emptyStorageSearchForm(canChooseDepartment ? current.departmentId : (session?.department?.id ?? '')))
    setParams(null)
    setPicked(null)
    setInputError(null)
  }

  const page = result.data
  const rows = params === null ? [] : (page?.items ?? [])
  const goTo = (target: number) => {
    setPicked(null)
    setParams((current) => (current === null ? current : { ...current, page: target }))
  }
  const confirm = (row: StorageOrderRow | null) => {
    if (row !== null && !busy) {
      onConfirm(row, form)
    }
  }

  return (
    <Dialog title={mode === 'new' ? 'Neu – Auftrag wählen' : 'Kundenlager suchen'} size="xl" onClose={onCancel} dismissible={!busy}>
      <form onSubmit={search} className="flex flex-col gap-3" noValidate>
        <SectionTitle>nach Daten suchen</SectionTitle>
        {/* Zwei Spalten; schmaler stehen sie untereinander. */}
        <div className="flex flex-wrap gap-x-8 gap-y-1.5">
          <FormGrid className="min-w-[27rem] flex-1 grid-cols-[8.5rem_minmax(0,1fr)] items-center gap-x-3 gap-y-1.5">
            <Label htmlFor="storage-search-department">Bereich</Label>
            <Select
              id="storage-search-department"
              value={form.departmentId}
              disabled={!canChooseDepartment || departments.isLoading}
              title={canChooseDepartment ? undefined : 'Den Bereich wählt nur ein Administrator.'}
              onChange={(event) => update({ departmentId: event.target.value, branchId: '' })}
            >
              {canChooseDepartment && <option value="">(alle Bereiche)</option>}
              {!canChooseDepartment && form.departmentId === '' && <option value="">(eigener Bereich)</option>}
              {(departments.data ?? [])
                .filter((entry) => !entry.isDeleted || entry.id === form.departmentId)
                .map((entry) => (
                  <option key={entry.id} value={entry.id}>
                    {entry.name}
                  </option>
                ))}
            </Select>
            <Label htmlFor="storage-search-branch">Sparte</Label>
            <Select id="storage-search-branch" value={form.branchId} disabled={department === undefined || branches.length === 0} onChange={(event) => update({ branchId: event.target.value })}>
              <option value="">(alle Sparten)</option>
              {branches.map((branch) => (
                <option key={branch.id} value={branch.id}>
                  {branch.name}
                </option>
              ))}
            </Select>
            <Label htmlFor="storage-search-order-from">Auftr.-Nr.</Label>
            <div className="flex min-w-0 items-center gap-2">
              <TextInput
                id="storage-search-order-from"
                className="min-w-0"
                inputMode="numeric"
                placeholder="z. B. 300-00001"
                value={form.orderNumberFrom}
                onChange={(event) => update({ orderNumberFrom: event.target.value })}
              />
              <label htmlFor="storage-search-order-to" className="shrink-0 text-ink-muted">
                bis
              </label>
              <TextInput id="storage-search-order-to" className="min-w-0" inputMode="numeric" value={form.orderNumberTo} onChange={(event) => update({ orderNumberTo: event.target.value })} />
            </div>
            <Label htmlFor="storage-search-date-from">Etappendatum</Label>
            <div className="flex min-w-0 items-center gap-2">
              <TextInput id="storage-search-date-from" className="min-w-0" type="date" value={form.taskDateFrom} onChange={(event) => update({ taskDateFrom: event.target.value })} />
              <label htmlFor="storage-search-date-to" className="shrink-0 text-ink-muted">
                bis
              </label>
              <TextInput id="storage-search-date-to" className="min-w-0" type="date" min={form.taskDateFrom || undefined} value={form.taskDateTo} onChange={(event) => update({ taskDateTo: event.target.value })} />
            </div>
            <Label htmlFor="storage-search-title">Auftragstitel</Label>
            <TextInput id="storage-search-title" maxLength={storageLimits.searchText} value={form.title} onChange={(event) => update({ title: event.target.value })} />
            {capabilities.invoiceSearch && (
              <>
                <Label htmlFor="storage-search-invoice-from">Re.-Nr.</Label>
                <div className="flex min-w-0 items-center gap-2">
                  <TextInput id="storage-search-invoice-from" className="min-w-0" inputMode="numeric" value={form.invoiceNumberFrom} onChange={(event) => update({ invoiceNumberFrom: event.target.value })} />
                  <label htmlFor="storage-search-invoice-to" className="shrink-0 text-ink-muted">
                    bis
                  </label>
                  <TextInput id="storage-search-invoice-to" className="min-w-0" inputMode="numeric" value={form.invoiceNumberTo} onChange={(event) => update({ invoiceNumberTo: event.target.value })} />
                </div>
              </>
            )}
          </FormGrid>
          <FormGrid className="min-w-[27rem] flex-1 grid-cols-[8.5rem_minmax(0,1fr)] items-center gap-x-3 gap-y-1.5">
            <Label htmlFor="storage-search-dossier">Dossier</Label>
            <RentOptionPicker
              inputId="storage-search-dossier"
              label="Dossier"
              placeholder="Dossier-Nr. oder Bezeichnung"
              emptyText="Kein Dossier gefunden."
              queryKey={[...customerStorageQueryKey, 'dossier-options']}
              search={async (term) => {
                // Die Dossier-Nr. auch mit Punkten («226.11.04.003»).
                const text = /^[\d.\s]+$/.test(term) ? term.replace(/[.\s]/g, '') : term
                const found = await dossierApi.options({ search: text, pageSize: 20 })
                return found.items.map((dossier) => ({
                  id: dossier.id,
                  label: [formatDossierNumber(dossier.number), dossier.name1].filter((part) => part !== '').join(' ') || '(ohne Nummer)',
                  detail: [dossier.customerName, dossier.isActive ? '' : 'inaktiv'].filter((part) => part !== '').join(' · ') || undefined,
                }))
              }}
              value={form.dossier}
              onChange={(dossier) => update({ dossier })}
            />
            <Label htmlFor="storage-search-responsible">Sachbearbeiter</Label>
            <Select id="storage-search-responsible" value={form.responsibleUserId} disabled={users.isLoading} onChange={(event) => update({ responsibleUserId: event.target.value })}>
              <option value="">(alle)</option>
              {responsibles.map((user) => (
                <option key={user.id} value={user.id}>
                  {userLabel(user)}
                </option>
              ))}
            </Select>
            <Label htmlFor="storage-search-external">Berater/Vermittler</Label>
            <Select id="storage-search-external" value={form.externalUserId} disabled={users.isLoading} onChange={(event) => update({ externalUserId: event.target.value })}>
              <option value="">(alle)</option>
              {consultants.map((user) => (
                <option key={user.id} value={user.id}>
                  {userLabel(user)}
                </option>
              ))}
            </Select>
            <Label htmlFor="storage-search-owner">Eigentümer</Label>
            <TextInput id="storage-search-owner" maxLength={storageLimits.searchText} value={form.owner} onChange={(event) => update({ owner: event.target.value })} />
            <Label htmlFor="storage-search-good">Objekt-Nr.</Label>
            <TextInput id="storage-search-good" inputMode="numeric" className="w-40" title="Nr. des Guts" value={form.goodNumber} onChange={(event) => update({ goodNumber: event.target.value })} />
            <Label htmlFor="storage-search-customer">Kunde</Label>
            <div className="flex min-w-0 flex-col gap-1.5">
              {form.customers.length > 0 && (
                <div className="flex max-h-20 min-w-0 flex-wrap items-center gap-1.5 overflow-y-auto">
                  {form.customers.map((customer) => (
                    <Chip
                      key={customer.id}
                      title={customer.label}
                      removeLabel={`Kunde «${customer.label}» entfernen`}
                      onRemove={() => update({ customers: form.customers.filter((entry) => entry.id !== customer.id) })}
                    >
                      {customer.label}
                    </Chip>
                  ))}
                </div>
              )}
              <RentOptionPicker
                inputId="storage-search-customer"
                label="Kunde"
                placeholder="Name oder Kunden-Nr."
                emptyText="Kein Kunde gefunden."
                queryKey={[...customerStorageQueryKey, 'customer-options']}
                disabled={customerLimitReached}
                search={async (term) => {
                  const found = await customerApi.options({ search: term, includeInactive: true, includeBlocked: true, pageSize: 20 })
                  return found.items.map((customer) => ({
                    id: customer.id,
                    label: `${customer.number > 0 ? `${customer.number} ` : ''}${customer.name || '(ohne Namen)'}`,
                    detail: customer.isBlocked ? 'gesperrt' : !customer.isActive ? 'inaktiv' : undefined,
                  }))
                }}
                value={null}
                onChange={(customer) => {
                  if (customer !== null && !form.customers.some((entry) => entry.id === customer.id)) {
                    update({ customers: [...form.customers, customer] })
                  }
                }}
              />
              {customerLimitReached && (
                <FieldHint tone="warning" role="status" className="mt-0">
                  {customerLimitText}
                </FieldHint>
              )}
            </div>
          </FormGrid>
        </div>
        <div className="flex items-center gap-3">
          {inputError !== null && (
            <FieldHint tone="error" role="alert" className="mt-0">
              {inputError}
            </FieldHint>
          )}
          <Button type="submit" variant="secondary" icon="search" className="ml-auto" disabled={busy}>
            Suchen
          </Button>
        </div>
      </form>

      {result.error && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{messageOf(result.error)}</p>
        </Banner>
      )}
      {failure !== null && failure !== undefined && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{messageOf(failure)}</p>
        </Banner>
      )}

      <div className="flex flex-col gap-1.5">
        <div className="flex min-h-7 items-center gap-3 text-sm">
          <span className="text-ink-muted" role="status">
            {params === null ? 'Noch nicht gesucht.' : page ? `${page.totalCount} ${page.totalCount === 1 ? 'Auftrag' : 'Aufträge'}` : ''}
          </span>
          {params !== null && page !== undefined && page.totalPages > 1 && (
            <Pager
              className="ml-auto"
              page={page.page}
              totalPages={page.totalPages}
              busy={result.isFetching}
              onPrevious={() => goTo(Math.max(1, page.page - 1))}
              onNext={() => goTo(Math.min(page.totalPages, page.page + 1))}
            />
          )}
        </div>
        <div className="max-h-[32vh] min-h-32 overflow-auto rounded-control border border-line">
          <Table dense singleLine>
            <TableHead>
              <tr>
                <Th className="w-28">Auftr.-Nr.</Th>
                <Th className="w-28">Auftragsdatum</Th>
                <Th>Kunde</Th>
                <Th className="w-32">Dossier</Th>
                <Th className="w-32" />
              </tr>
            </TableHead>
            <tbody>
              {rows.map((row) => (
                <Tr
                  key={row.orderId}
                  selected={picked?.orderId === row.orderId}
                  muted={row.isDossierInactive}
                  focusable
                  onClick={() => setPicked(row)}
                  onDoubleClick={() => confirm(row)}
                  title="Doppelklick öffnet den Auftrag"
                >
                  <Td className="tabular-nums">{formatOrderNumber(row.number)}</Td>
                  <Td className="tabular-nums">{formatDate(row.orderDate)}</Td>
                  <Td>{row.customerName}</Td>
                  <Td className="tabular-nums">{formatDossierNumber(row.dossierNumber)}</Td>
                  <Td>{row.isDossierInactive && <Badge>Dossier inaktiv</Badge>}</Td>
                </Tr>
              ))}
            </tbody>
          </Table>
          {params !== null && result.isLoading && (
            <ListMessage dense loading>
              Sucht …
            </ListMessage>
          )}
          {params !== null && !result.isLoading && !result.error && rows.length === 0 && <ListMessage dense>Kein Auftrag mit Lagermiete gefunden.</ListMessage>}
        </div>
      </div>

      <DialogActions>
        <Button variant="ghost" onClick={reset} disabled={busy}>
          Zurücksetzen
        </Button>
        <Button onClick={onCancel} disabled={busy}>
          Abbrechen
        </Button>
        <Button variant="primary" disabled={busy || picked === null} onClick={() => confirm(picked)}>
          {busy ? 'Lädt …' : 'Ok'}
        </Button>
      </DialogActions>
    </Dialog>
  )
}
