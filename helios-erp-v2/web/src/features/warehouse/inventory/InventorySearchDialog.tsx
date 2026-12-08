import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import {
  Banner,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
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
import { formatDate, todayIso } from '../../../lib/format'
import {
  inventoryApi,
  inventoryLimits,
  inventoryMessageOf,
  inventorySearchPageSize,
  inventorySearchQueryKey,
  inventoryStatusOptions,
  type InventoryOptions,
  type InventoryRunRow,
  type InventorySearchParams,
} from './inventoryApi'

// Dialog «Inventur suchen» (Entwurf «Lager» 2.2, R-L46): oben die Kriterien Bereich, Inventarlauf Bezeichnung,
// Datum (nur mit Häkchen) und Inventarstatus, darunter die Treffer mit Inventar ID, Datum, Bezeichnung und
// Status; «Ok» lädt den gewählten Lauf. Berichtigt gegenüber dem Original: Der Titel hiess «Kundenlager», die
// Suche ohne Bereich fand nichts und brach bei einem Apostroph ab (F-L21), das Datum filterte auch ohne
// Häkchen und «Zurücksetzen» tat nichts (F-L30). Den Bereich wählt nur, wer alle Bereiche sieht.

/** Kriterien, wie die Maske sie zwischen zwei Aufrufen des Dialogs behält. */
export interface InventorySearchForm {
  /** Leer: alle Bereiche. */
  departmentId: string
  name: string
  /** Häkchen vor dem Datum: Nur dann filtert das Datum. */
  useDate: boolean
  date: string
  /** Leer: jeder Status. */
  status: string
}

export function emptyInventorySearchForm(options: InventoryOptions | undefined): InventorySearchForm {
  return { departmentId: options?.departmentId ?? '', name: '', useDate: false, date: todayIso(), status: '' }
}

const paramsOf = (form: InventorySearchForm, page: number): InventorySearchParams => ({
  departmentId: form.departmentId || undefined,
  name: form.name.trim() || undefined,
  date: form.useDate && form.date !== '' ? form.date : undefined,
  status: form.status === '' ? undefined : Number(form.status),
  page,
  pageSize: inventorySearchPageSize,
})

interface Props {
  options: InventoryOptions
  initial: InventorySearchForm
  onCancel: () => void
  onConfirm: (run: InventoryRunRow, form: InventorySearchForm) => void
}

export function InventorySearchDialog({ options, initial, onCancel, onConfirm }: Props) {
  const [form, setForm] = useState<InventorySearchForm>(initial)
  const [params, setParams] = useState<InventorySearchParams>(() => paramsOf(initial, 1))
  const [selectedId, setSelectedId] = useState<string | null>(null)

  const result = useQuery({
    queryKey: inventorySearchQueryKey(params),
    queryFn: () => inventoryApi.search(params),
    placeholderData: keepPreviousData,
  })

  const update = (patch: Partial<InventorySearchForm>) => setForm((current) => ({ ...current, ...patch }))

  const search = (event?: FormEvent) => {
    event?.preventDefault()
    setSelectedId(null)
    setParams(paramsOf(form, 1))
  }

  const reset = () => {
    const empty = emptyInventorySearchForm(options)
    setForm(empty)
    setSelectedId(null)
    setParams(paramsOf(empty, 1))
  }

  const goTo = (page: number) => {
    setSelectedId(null)
    setParams((current) => ({ ...current, page }))
  }

  const page = result.data
  const rows = page?.items ?? []
  const selected = rows.find((row) => row.id === selectedId)
  const ownDepartmentListed = options.departments.some((department) => department.id === form.departmentId)

  return (
    <Dialog title="Inventur suchen" size="lg" onClose={onCancel}>
      <form onSubmit={search} className="flex flex-col gap-3" noValidate>
        <SectionTitle>nach Daten suchen</SectionTitle>
        <FormGrid className="grid-cols-[11rem_minmax(0,1fr)] items-center gap-x-3 gap-y-1.5">
          <Label htmlFor="inventory-search-department">Bereich</Label>
          <Select
            id="inventory-search-department"
            className="max-w-80"
            value={form.departmentId}
            disabled={!options.canChooseDepartment}
            title={options.canChooseDepartment ? undefined : 'Den Bereich wählt nur ein Administrator.'}
            onChange={(event) => update({ departmentId: event.target.value })}
          >
            {options.canChooseDepartment && <option value="">(alle Bereiche)</option>}
            {!options.canChooseDepartment && !ownDepartmentListed && <option value={form.departmentId}>(eigener Bereich)</option>}
            {options.departments.map((department) => (
              <option key={department.id} value={department.id}>
                {department.name}
              </option>
            ))}
          </Select>
          <Label htmlFor="inventory-search-name">Inventarlauf Bezeichnung</Label>
          <TextInput
            id="inventory-search-name"
            autoFocus
            maxLength={inventoryLimits.name}
            value={form.name}
            onChange={(event) => update({ name: event.target.value })}
          />
          <Label htmlFor="inventory-search-date">Datum</Label>
          <div className="flex min-w-0 items-center gap-2">
            <Checkbox aria-label="Nach dem Datum suchen" checked={form.useDate} onChange={(checked) => update({ useDate: checked })} />
            <TextInput
              id="inventory-search-date"
              type="date"
              className="w-40"
              disabled={!form.useDate}
              value={form.date}
              onChange={(event) => update({ date: event.target.value })}
            />
          </div>
          <Label htmlFor="inventory-search-status">Inventarstatus</Label>
          <div className="flex min-w-0 flex-wrap items-center gap-2">
            <Select id="inventory-search-status" className="min-w-0 max-w-80 flex-1" value={form.status} onChange={(event) => update({ status: event.target.value })}>
              <option value="">(alle)</option>
              {inventoryStatusOptions.map((option) => (
                <option key={option.status} value={option.status}>
                  {option.name}
                </option>
              ))}
            </Select>
            <Button type="submit" icon="search" className="ml-auto" disabled={result.isFetching}>
              Suchen
            </Button>
          </div>
        </FormGrid>
      </form>

      {result.error && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{inventoryMessageOf(result.error)}</p>
        </Banner>
      )}

      <div className="flex flex-col gap-1.5">
        <div className="flex min-h-7 flex-wrap items-center gap-3 text-sm">
          <span className="text-ink-muted">{page ? `${page.totalCount} Treffer` : ''}</span>
          {page !== undefined && page.totalPages > 1 && (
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
        <div className="max-h-[40vh] min-h-40 overflow-auto rounded-control border border-line">
          <Table dense singleLine className="min-w-[36rem]">
            <TableHead>
              <tr>
                <Th numeric className="w-24">
                  Inventar ID
                </Th>
                <Th className="w-28">Datum</Th>
                <Th>Inventarlauf Bezeichnung</Th>
                <Th className="w-56">Inventarstatus</Th>
              </tr>
            </TableHead>
            <tbody>
              {rows.map((row) => (
                <Tr
                  key={row.id}
                  selected={row.id === selectedId}
                  focusable
                  aria-selected={row.id === selectedId}
                  onClick={() => setSelectedId(row.id)}
                  onDoubleClick={() => onConfirm(row, form)}
                >
                  <Td numeric>{row.number}</Td>
                  <Td className="tabular-nums">{formatDate(row.date)}</Td>
                  <Td>{row.name}</Td>
                  <Td>{row.statusText}</Td>
                </Tr>
              ))}
            </tbody>
          </Table>
          {result.isLoading && (
            <ListMessage dense loading>
              Sucht …
            </ListMessage>
          )}
          {!result.isLoading && !result.error && rows.length === 0 && <ListMessage dense>Keine Inventur gefunden.</ListMessage>}
        </div>
      </div>

      <DialogActions>
        <Button variant="ghost" onClick={reset}>
          Zurücksetzen
        </Button>
        <Button onClick={onCancel}>Abbrechen</Button>
        <Button variant="primary" disabled={selected === undefined} onClick={() => selected !== undefined && onConfirm(selected, form)}>
          Ok
        </Button>
      </DialogActions>
    </Dialog>
  )
}
