import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Banner, Button, Checkbox, Dialog, DialogActions, FieldHint, FormGrid, Label, ListMessage, Pager, SectionTitle, Select, Table, TableHead, Td, TextInput, Th, Tr } from '../../../../components/ui'
import { useAuth } from '../../../auth/authContext'
import { customerApi } from '../../../customer/customers/customerApi'
import { departmentsApi } from '../../../systemadmin/departments/departmentsApi'
import { RentOptionPicker, type RentPickedOption } from '../../rentaccounts/RentOptionPicker'
import { formatQuantity, goodCaption, labelText, messageOf, parseOrderNumber, storagePermissions } from '../shared/storageFormat'
import { customerStorageQueryKey } from '../storage/customerStorageApi'
import { correctionApi, correctionLimits, correctionSearchQueryKey, goodsCorrectionsQueryKey, type CorrectionGoodRow, type CorrectionSearchParams } from './correctionApi'

// Suchdialog «Suche Güter Journal» der Maske «Kunden-Güter Buchungen korrigieren» (Original `dlgSearch`,
// «nach Daten suchen»; Entwurf Kundenlager 5.9, R-KL-40): Bereich, Sparte, Kunde, Auftr.-Nr., «Suchen»;
// darunter die Treffer mit Häkchen (Etiketten-Nr., Beschreibung, Saldo – A-KL-19), auf dem Server geblättert.
// «Ok» lädt die angehakten Güter, höchstens 200. Bereich und Sparte wirken (im Original nicht, F-KL-16); den
// Bereich wählt nur ein Administrator, sonst gilt der eigene. Die Kundenauswahl bietet wie das Original alle
// Kunden, auch inaktive und gesperrte (gekennzeichnet; `CustomerGoodsCorrBooking.resolved.xml:29-34` ohne `@IsActive`).

export interface CorrectionSearchForm {
  departmentId: string
  branchId: string
  customer: RentPickedOption | null
  orderNumber: string
}

export const emptyCorrectionSearchForm = (departmentId: string): CorrectionSearchForm => ({ departmentId, branchId: '', customer: null, orderNumber: '' })

/** Kriterien der Suche aus den Eingaben; ein Text meldet die Eingabe, die nicht stimmt. */
function paramsOf(form: CorrectionSearchForm, canChooseDepartment: boolean): CorrectionSearchParams | string {
  const orderNumber = parseOrderNumber(form.orderNumber)
  if (orderNumber === null) {
    return 'Die Auftr.-Nr. ist ungültig (z. B. 300-00001).'
  }
  if (canChooseDepartment && form.departmentId === '' && form.customer === null && orderNumber === undefined) {
    return 'Bitte einen Kunden, eine Auftrags-Nr. oder einen Bereich angeben.'
  }
  return {
    departmentId: form.departmentId || undefined,
    branchId: form.branchId || undefined,
    customerId: form.customer?.id,
    orderNumber,
    page: 1,
  }
}

interface Props {
  initial: CorrectionSearchForm
  onCancel: () => void
  onConfirm: (goodIds: string[], form: CorrectionSearchForm) => void
}

export function CorrectionSearchDialog({ initial, onCancel, onConfirm }: Props) {
  const { hasPermission, session } = useAuth()
  const canChooseDepartment = hasPermission(storagePermissions.administrator)
  const [form, setForm] = useState<CorrectionSearchForm>(initial)
  const [params, setParams] = useState<CorrectionSearchParams | null>(null)
  const [inputError, setInputError] = useState<string | null>(null)
  const [checked, setChecked] = useState<ReadonlySet<string>>(new Set())

  const departments = useQuery({
    queryKey: [...customerStorageQueryKey, 'departments'],
    queryFn: () => departmentsApi.options({}),
    staleTime: 5 * 60_000,
  })
  const result = useQuery({
    queryKey: params === null ? [...goodsCorrectionsQueryKey, 'search', 'none'] : correctionSearchQueryKey(params),
    queryFn: () => correctionApi.search(params as CorrectionSearchParams),
    enabled: params !== null,
    placeholderData: keepPreviousData,
  })

  const department = departments.data?.find((entry) => entry.id === form.departmentId)
  const branches = (department?.branches ?? []).filter((branch) => !branch.isDeleted || branch.id === form.branchId)
  const update = (patch: Partial<CorrectionSearchForm>) => setForm((current) => ({ ...current, ...patch }))

  const search = (event?: FormEvent) => {
    event?.preventDefault()
    const next = paramsOf(form, canChooseDepartment)
    if (typeof next === 'string') {
      setInputError(next)
      return
    }
    setInputError(null)
    setChecked(new Set())
    setParams(next)
  }

  const reset = () => {
    // «Zurücksetzen» behält den Bereich.
    setForm((current) => emptyCorrectionSearchForm(canChooseDepartment ? current.departmentId : (session?.department?.id ?? '')))
    setParams(null)
    setChecked(new Set())
    setInputError(null)
  }

  const page = result.data
  const rows: CorrectionGoodRow[] = params === null ? [] : (page?.items ?? [])
  const checkedOnPage = rows.filter((row) => checked.has(row.id)).length
  const tooMany = checked.size > correctionLimits.maxGoods

  const toggle = (id: string, on: boolean) =>
    setChecked((current) => {
      const next = new Set(current)
      if (on) {
        next.add(id)
      } else {
        next.delete(id)
      }
      return next
    })
  const togglePage = (on: boolean) =>
    setChecked((current) => {
      const next = new Set(current)
      for (const row of rows) {
        if (on) {
          next.add(row.id)
        } else {
          next.delete(row.id)
        }
      }
      return next
    })
  const goTo = (target: number) => setParams((current) => (current === null ? current : { ...current, page: target }))

  return (
    <Dialog title="Suche Güter Journal" size="lg" onClose={onCancel}>
      <form onSubmit={search} className="flex flex-col gap-3" noValidate>
        <SectionTitle>nach Daten suchen</SectionTitle>
        {/* Zwei Spalten; schmaler stehen sie untereinander. */}
        <div className="flex flex-wrap gap-x-8 gap-y-1.5">
          <FormGrid className="min-w-[19rem] flex-1 grid-cols-[5.5rem_minmax(0,1fr)] items-center gap-x-3 gap-y-1.5">
            <Label htmlFor="correction-search-department">Bereich</Label>
            <Select
              id="correction-search-department"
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
            <Label htmlFor="correction-search-branch">Sparte</Label>
            <Select id="correction-search-branch" value={form.branchId} disabled={department === undefined || branches.length === 0} onChange={(event) => update({ branchId: event.target.value })}>
              <option value="">(alle Sparten)</option>
              {branches.map((branch) => (
                <option key={branch.id} value={branch.id}>
                  {branch.name}
                </option>
              ))}
            </Select>
          </FormGrid>
          <FormGrid className="min-w-[19rem] flex-1 grid-cols-[5.5rem_minmax(0,1fr)] items-start gap-x-3 gap-y-1.5">
            <Label htmlFor="correction-search-customer">Kunde</Label>
            <RentOptionPicker
              inputId="correction-search-customer"
              label="Kunde"
              placeholder="Name oder Nr."
              emptyText="Kein Kunde gefunden."
              queryKey={[...goodsCorrectionsQueryKey, 'customer-options']}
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
            <Label htmlFor="correction-search-order">Auftr.-Nr.</Label>
            <TextInput
              id="correction-search-order"
              className="w-40"
              inputMode="numeric"
              placeholder="z. B. 300-00001"
              maxLength={12}
              value={form.orderNumber}
              onChange={(event) => update({ orderNumber: event.target.value })}
            />
          </FormGrid>
        </div>
        <div className="flex items-center gap-3">
          {inputError !== null && (
            <FieldHint tone="error" role="alert" className="mt-0">
              {inputError}
            </FieldHint>
          )}
          <Button type="submit" variant="secondary" icon="search" className="ml-auto">
            Suchen
          </Button>
        </div>
      </form>

      {result.error && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{messageOf(result.error)}</p>
        </Banner>
      )}

      <div className="flex flex-col gap-1.5">
        <div className="flex min-h-7 items-center gap-3 text-sm">
          <span className="text-ink-muted tabular-nums" role="status">
            {params === null ? 'Noch nicht gesucht.' : page ? `${page.totalCount} ${page.totalCount === 1 ? 'Gut' : 'Güter'}, ${checked.size} angehakt` : ''}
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
        <div className="max-h-[36vh] min-h-32 overflow-auto rounded-control border border-line">
          <Table dense singleLine>
            <TableHead>
              <tr>
                <Th className="w-9">
                  <Checkbox
                    aria-label="Alle Güter dieser Seite anhaken"
                    checked={rows.length > 0 && checkedOnPage === rows.length}
                    indeterminate={checkedOnPage > 0 && checkedOnPage < rows.length}
                    disabled={rows.length === 0}
                    onChange={togglePage}
                  />
                </Th>
                <Th numeric className="w-28">
                  Etiketten-Nr.
                </Th>
                <Th>Beschreibung</Th>
                <Th numeric className="w-24">
                  Saldo
                </Th>
              </tr>
            </TableHead>
            <tbody>
              {rows.map((row) => {
                const isChecked = checked.has(row.id)
                return (
                  <Tr key={row.id} selected={isChecked} focusable onClick={() => toggle(row.id, !isChecked)}>
                    <Td>
                      <Checkbox aria-label={`${goodCaption(row)} anhaken`} checked={isChecked} onClick={(event) => event.stopPropagation()} onChange={(on) => toggle(row.id, on)} />
                    </Td>
                    <Td numeric>{labelText(row.labelNumber)}</Td>
                    <Td>{row.description}</Td>
                    <Td numeric>{formatQuantity(row.balance)}</Td>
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
          {params !== null && !result.isLoading && !result.error && rows.length === 0 && <ListMessage dense>Kein Gut mit Lagermiete gefunden.</ListMessage>}
        </div>
      </div>
      {tooMany && (
        <Banner tone="warning" role="status" card>
          <p className="font-medium">{`Höchstens ${correctionLimits.maxGoods} Güter auf einmal; angehakt sind ${checked.size}.`}</p>
        </Banner>
      )}

      <DialogActions>
        <Button variant="ghost" onClick={reset}>
          Zurücksetzen
        </Button>
        <Button onClick={onCancel}>Abbrechen</Button>
        <Button variant="primary" disabled={checked.size === 0 || tooMany} title={checked.size === 0 ? 'Bitte zuerst Güter anhaken.' : undefined} onClick={() => onConfirm([...checked], form)}>
          Ok
        </Button>
      </DialogActions>
    </Dialog>
  )
}
