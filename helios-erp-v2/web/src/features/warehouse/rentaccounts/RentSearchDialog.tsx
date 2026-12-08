import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useMemo, useState, type FormEvent } from 'react'
import {
  Banner,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  Field,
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
} from '../../../components/ui'
import { formatDate } from '../../../lib/format'
import { formatOrderNumber } from '../../../lib/orderNumber'
import { customerApi } from '../../customer/customers/customerApi'
import { itemApi } from '../../item/items/itemApi'
import { formatDossierNumber } from '../../project/dossiers/dossierApi'
import { departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import { formatRentQuantity, rentAccountApi, rentAccountsQueryKey, rentSearchQueryKey } from './rentAccountApi'
import {
  rentBalanceFilterLabels,
  rentBalanceFilters,
  rentSearchPageSize,
  rentTypeGroups,
  type RentalCapabilities,
  type RentBalanceFilter,
  type RentSearchParams,
  type RentSearchRow,
  type RentSelectionKey,
} from './rentAccountTypes'
import { RentOptionPicker, type RentPickedOption } from './RentOptionPicker'

// Dialog «Mietkonto suchen» (Entwurf Mietkonto 2.7, R-20 bis R-25):
// oben «nach Daten suchen» mit den Kriterien in zwei Spalten, darunter die Treffer mit Häkchen, je Konto,
// Auftrag und Artikel eine Zeile; rechts über der Liste der Saldo aller Treffer. «Ok» lädt die angehakten
// Zeilen (höchstens `maxSelection` aus den Fähigkeiten, Vorgabe 500). Neu: Blättern auf dem Server (50 je Seite) und Artikelwahl nur aus Mietartikeln
// (Gruppentyp 3, F-14). Den Bereich wählt nur ein Administrator; sonst gilt der eigene (R-21).

/** Kriterien, wie die Maske sie zwischen zwei Aufrufen des Dialogs behält. */
export interface RentSearchForm {
  /** Leer: alle Bereiche (nur Administratoren). */
  departmentId: string
  branchId: string
  customer: RentPickedOption | null
  dossierNumber: string
  orderNumber: string
  item: RentPickedOption | null
  balance: RentBalanceFilter
}

export function emptyRentSearchForm(capabilities: RentalCapabilities | undefined): RentSearchForm {
  return {
    departmentId: capabilities?.defaultDepartmentId ?? '',
    branchId: '',
    customer: null,
    dossierNumber: '',
    orderNumber: '',
    item: null,
    balance: rentBalanceFilters.open,
  }
}

/** «226.11.04.003» oder «2261104003» → Zahl; leer → undefined; unlesbar → null. */
export function parseDossierNumber(text: string): number | undefined | null {
  const digits = text.replace(/[.\s]/g, '')
  if (digits === '') {
    return undefined
  }
  return /^\d{1,18}$/.test(digits) ? Number(digits) : null
}

/** «300-00001» oder «30000001» → Zahl; leer → undefined; unlesbar → null. */
export function parseOrderNumber(text: string): number | undefined | null {
  const trimmed = text.trim()
  if (trimmed === '') {
    return undefined
  }
  const formatted = /^(\d{1,4})-(\d{1,5})$/.exec(trimmed)
  if (formatted) {
    return Number(formatted[1]) * 100_000 + Number(formatted[2])
  }
  return /^\d{1,9}$/.test(trimmed) ? Number(trimmed) : null
}

const keyOf = (row: Pick<RentSearchRow, 'accountId' | 'orderId' | 'itemId'>) => `${row.accountId}:${row.orderId}:${row.itemId}`

interface Props {
  capabilities: RentalCapabilities
  initial: RentSearchForm
  busy: boolean
  onCancel: () => void
  onConfirm: (selection: RentSelectionKey[], form: RentSearchForm) => void
}

export function RentSearchDialog({ capabilities, initial, busy, onCancel, onConfirm }: Props) {
  const [form, setForm] = useState<RentSearchForm>(initial)
  const [params, setParams] = useState<RentSearchParams | null>(null)
  const [inputError, setInputError] = useState<string | null>(null)
  const [checked, setChecked] = useState<Map<string, RentSelectionKey>>(new Map())
  const canChooseDepartment = capabilities.isAdministrator

  const departments = useQuery({
    queryKey: [...rentAccountsQueryKey, 'departments'],
    queryFn: () => departmentsApi.options({}),
    staleTime: 5 * 60_000,
  })
  const balanceTypes = useQuery({
    queryKey: typeLookupQueryKey(rentTypeGroups.balanceFilter, { order: 'Number' }),
    queryFn: () => typesApi.lookup(rentTypeGroups.balanceFilter, { order: 'Number' }),
    staleTime: 5 * 60_000,
  })
  const result = useQuery({
    queryKey: params === null ? [...rentAccountsQueryKey, 'search', 'none'] : rentSearchQueryKey(params),
    queryFn: () => rentAccountApi.search(params as RentSearchParams),
    enabled: params !== null,
    placeholderData: keepPreviousData,
  })

  const department = departments.data?.find((entry) => entry.id === form.departmentId)
  const branches = (department?.branches ?? []).filter((branch) => !branch.isDeleted || branch.id === form.branchId)
  const balanceOptions = useMemo(() => {
    const known = new Map((balanceTypes.data ?? []).map((entry) => [entry.number, entry.name]))
    return ([1, 2, 3] as const).map((number) => ({ number, name: known.get(number) || rentBalanceFilterLabels[number] }))
  }, [balanceTypes.data])

  const update = (patch: Partial<RentSearchForm>) => setForm((current) => ({ ...current, ...patch }))

  const search = (event?: FormEvent) => {
    event?.preventDefault()
    const dossierNumber = parseDossierNumber(form.dossierNumber)
    const orderNumber = parseOrderNumber(form.orderNumber)
    if (dossierNumber === null) {
      setInputError('Die Dossier-Nr. ist keine Nummer (z. B. 226.11.04.003).')
      return
    }
    if (orderNumber === null) {
      setInputError('Die Auftr.-Nr. ist keine Nummer (z. B. 300-00001).')
      return
    }
    setInputError(null)
    setChecked(new Map())
    setParams({
      departmentId: form.departmentId || undefined,
      branchId: form.branchId || undefined,
      customerId: form.customer?.id,
      dossierNumber,
      orderNumber,
      itemId: form.item?.id,
      balance: form.balance,
      page: 1,
      pageSize: rentSearchPageSize,
    })
  }

  const reset = () => {
    // «Zurücksetzen» behält den Bereich und stellt den Saldo-Status auf «Offene Konti».
    setForm((current) => ({ ...emptyRentSearchForm(capabilities), departmentId: current.departmentId }))
    setParams(null)
    setChecked(new Map())
    setInputError(null)
  }

  const page = result.data?.rows
  const rows = params === null ? [] : (page?.items ?? [])
  const pageKeys = rows.map(keyOf)
  const checkedOnPage = pageKeys.filter((key) => checked.has(key)).length
  const toggle = (row: RentSearchRow, on: boolean) =>
    setChecked((current) => {
      const next = new Map(current)
      if (on) {
        next.set(keyOf(row), { accountId: row.accountId, orderId: row.orderId, itemId: row.itemId })
      } else {
        next.delete(keyOf(row))
      }
      return next
    })
  const togglePage = (on: boolean) =>
    setChecked((current) => {
      const next = new Map(current)
      for (const row of rows) {
        if (on) {
          next.set(keyOf(row), { accountId: row.accountId, orderId: row.orderId, itemId: row.itemId })
        } else {
          next.delete(keyOf(row))
        }
      }
      return next
    })
  const goTo = (target: number) => setParams((current) => (current === null ? current : { ...current, page: target }))
  const tooMany = checked.size > capabilities.maxSelection

  return (
    <Dialog title="Mietkonto suchen" size="xl" onClose={onCancel} dismissible={!busy}>
      <form onSubmit={search} className="flex flex-col gap-3" noValidate>
        <SectionTitle>nach Daten suchen</SectionTitle>
        {/* Zwei Spalten; Beschriftung und Feld brechen gemeinsam um (2.7). */}
        <div className="flex flex-wrap gap-x-8 gap-y-1.5">
          <FormGrid className="min-w-[22rem] flex-1 grid-cols-[7rem_1fr] items-center gap-x-3 gap-y-1.5">
            <Label htmlFor="rent-search-department">Bereich</Label>
            <Select
              id="rent-search-department"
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
            <Label htmlFor="rent-search-branch">Sparte</Label>
            <Select
              id="rent-search-branch"
              value={form.branchId}
              disabled={department === undefined || branches.length === 0}
              onChange={(event) => update({ branchId: event.target.value })}
            >
              <option value="">(alle Sparten)</option>
              {branches.map((branch) => (
                <option key={branch.id} value={branch.id}>
                  {branch.name}
                </option>
              ))}
            </Select>
            <Label htmlFor="rent-search-customer">Kunde</Label>
            <RentOptionPicker
              inputId="rent-search-customer"
              label="Kunde"
              placeholder="Name oder Kunden-Nr."
              emptyText="Kein Kunde gefunden."
              queryKey={[...rentAccountsQueryKey, 'customer-options']}
              search={async (term) => {
                const found = await customerApi.options({ search: term, includeInactive: true, includeBlocked: true, pageSize: 20 })
                return found.items.map((customer) => ({
                  id: customer.id,
                  label: `${customer.number > 0 ? `${customer.number} ` : ''}${customer.name || '(ohne Namen)'}`,
                  detail: customer.isBlocked ? 'gesperrt' : !customer.isActive ? 'inaktiv' : undefined,
                }))
              }}
              value={form.customer}
              onChange={(customer) => update({ customer })}
            />
            <Label htmlFor="rent-search-balance">Saldo Status</Label>
            <Select
              id="rent-search-balance"
              value={form.balance}
              onChange={(event) => update({ balance: Number(event.target.value) as RentBalanceFilter })}
            >
              {balanceOptions.map((option) => (
                <option key={option.number} value={option.number}>
                  {option.name}
                </option>
              ))}
            </Select>
          </FormGrid>
          <FormGrid className="min-w-[22rem] flex-1 grid-cols-[7rem_1fr] items-center gap-x-3 gap-y-1.5">
            <Label htmlFor="rent-search-dossier">Dossier</Label>
            <TextInput
              id="rent-search-dossier"
              inputMode="numeric"
              placeholder="z. B. 226.11.04.003"
              value={form.dossierNumber}
              onChange={(event) => update({ dossierNumber: event.target.value })}
            />
            <Label htmlFor="rent-search-order">Auftr.-Nr.</Label>
            <TextInput
              id="rent-search-order"
              inputMode="numeric"
              placeholder="z. B. 300-00001"
              value={form.orderNumber}
              onChange={(event) => update({ orderNumber: event.target.value })}
            />
            <Label htmlFor="rent-search-item">Artikel</Label>
            <RentOptionPicker
              inputId="rent-search-item"
              label="Artikel"
              placeholder="Artikelnr. oder Bezeichnung"
              emptyText="Kein Mietartikel gefunden."
              queryKey={[...rentAccountsQueryKey, 'item-options']}
              search={async (term) => {
                const found = await itemApi.options({ search: term, groupTypeNumber: 3, includeInactive: true, pageSize: 20 })
                return found.items.map((item) => ({ id: item.id, label: `${item.number} ${item.name}`.trim() }))
              }}
              value={form.item}
              onChange={(item) => update({ item })}
            />
            <span />
            <div className="flex justify-end">
              <Button type="submit" variant="secondary" icon="search" disabled={busy}>
                Suchen
              </Button>
            </div>
          </FormGrid>
        </div>
        {inputError !== null && <FieldHint tone="error">{inputError}</FieldHint>}
      </form>

      {result.error && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(result.error as Error).message}</p>
        </Banner>
      )}

      <div className="flex flex-col gap-1.5">
        <div className="flex items-center gap-3 text-sm">
          <span className="text-ink-muted">
            {params === null
              ? 'Noch nicht gesucht.'
              : page
                ? `${page.totalCount} Treffer, ${checked.size} angehakt`
                : ''}
          </span>
          {params !== null && page !== undefined && page.totalPages > 1 && (
            <Pager
              page={page.page}
              totalPages={page.totalPages}
              busy={result.isFetching}
              onPrevious={() => goTo(Math.max(1, page.page - 1))}
              onNext={() => goTo(Math.min(page.totalPages, page.page + 1))}
            />
          )}
          <span className="ml-auto tabular-nums">
            <span className="text-ink-muted">Saldo </span>
            <span className="font-medium">{params !== null && result.data ? formatRentQuantity(result.data.totalBalance) : ''}</span>
          </span>
        </div>
        <div className="max-h-[42vh] min-h-40 overflow-auto rounded-control border border-line">
          <Table dense singleLine>
            <TableHead>
              <tr>
                <Th className="w-8">
                  <Checkbox
                    aria-label="Alle Treffer dieser Seite anhaken"
                    checked={rows.length > 0 && checkedOnPage === rows.length}
                    indeterminate={checkedOnPage > 0 && checkedOnPage < rows.length}
                    disabled={rows.length === 0}
                    onChange={togglePage}
                  />
                </Th>
                <Th className="w-28">Dossier</Th>
                <Th className="w-24">Auftr.-Nr.</Th>
                <Th className="w-24">Auftragsdatum</Th>
                <Th>Kunde</Th>
                <Th>Artikel</Th>
                <Th numeric className="w-16">
                  Menge
                </Th>
                <Th numeric className="w-24">
                  Menge (Rücknahme)
                </Th>
                <Th numeric className="w-16">
                  Saldo
                </Th>
              </tr>
            </TableHead>
            <tbody>
              {rows.map((row) => {
                const key = keyOf(row)
                const isChecked = checked.has(key)
                return (
                  <Tr key={key} selected={isChecked} focusable onClick={() => toggle(row, !isChecked)}>
                    <Td>
                      <Checkbox
                        aria-label={`Auftrag ${formatOrderNumber(row.orderNumber)}, ${row.itemName} anhaken`}
                        checked={isChecked}
                        onClick={(event) => event.stopPropagation()}
                        onChange={(on) => toggle(row, on)}
                      />
                    </Td>
                    <Td className="tabular-nums">{formatDossierNumber(row.dossierNumber)}</Td>
                    <Td className="tabular-nums">{formatOrderNumber(row.orderNumber)}</Td>
                    <Td className="tabular-nums">{formatDate(row.orderDate)}</Td>
                    <Td title={row.customerName}>{row.customerName}</Td>
                    <Td title={`${row.itemNumber} ${row.itemName}`}>{row.itemName}</Td>
                    <Td numeric>{formatRentQuantity(row.quantity)}</Td>
                    <Td numeric>{formatRentQuantity(row.returnedQuantity)}</Td>
                    <Td numeric>{formatRentQuantity(row.balance)}</Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {params !== null && result.isLoading && (
            <ListMessage dense loading>
              Sucht …
            </ListMessage>
          )}
          {params !== null && !result.isLoading && !result.error && rows.length === 0 && <ListMessage dense>Kein Mietkonto gefunden.</ListMessage>}
        </div>
        {tooMany && (
          <Field>
            <FieldHint tone="warning">{`Höchstens ${capabilities.maxSelection} Zeilen lassen sich laden; angehakt sind ${checked.size}.`}</FieldHint>
          </Field>
        )}
      </div>

      <DialogActions>
        <Button variant="ghost" onClick={reset} disabled={busy}>
          Zurücksetzen
        </Button>
        <Button onClick={onCancel} disabled={busy}>
          Abbrechen
        </Button>
        <Button variant="primary" disabled={busy || checked.size === 0 || tooMany} onClick={() => onConfirm([...checked.values()], form)}>
          {busy ? 'Lädt …' : 'Ok'}
        </Button>
      </DialogActions>
    </Dialog>
  )
}
