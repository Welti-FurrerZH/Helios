import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { type ReactNode, useEffect, useMemo, useRef, useState } from 'react'
import {
  Badge,
  Banner,
  Bar,
  Button,
  Card,
  CellButton,
  Chip,
  Dialog,
  DialogActions,
  Field,
  FormGrid,
  Label,
  ListMessage,
  NumberInput,
  Pager,
  ResultItem,
  ResultList,
  ResultMessage,
  SearchInput,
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
import { customerApi, customerOptionsQueryKey } from '../../customer/customers/customerApi'
import { UserSelect } from '../../project/dossiers/DossierHeaderForm'
import type { DepartmentOption } from '../../systemadmin/departments/departmentsApi'
import type { UserOption } from '../../systemadmin/users/usersApi'
import { invoiceApi, invoiceSearchQueryKey } from './invoiceApi'
import { formatMoney, parseDecimal } from './invoiceDrafts'
import { DossierChoice, type DossierPick } from './InvoiceHeaderForm'
import { invoiceStatusLabel, kindLabel, statusTone, useInvoiceLabels, useInvoiceTypeValues } from './invoiceOptions'
import { type InvoiceListItem, invoicePageSize, type InvoiceSearchParams, invoiceStatus, invoiceTypeGroups } from './invoiceTypes'

// Dialog «nach Daten suchen» (Original `dlgSearch`, F3; XI:741-847). Kriterien in der Anordnung des
// Originals: links Bereich (nur Administratoren), Sparte, Rechnungs-Nr. von/bis, Rechnungsdatum
// von/bis, Status, Dossier (Original `tbxProjectNo1` ohne Beschriftung in Zeile 5, XI:842, als
// `@intrProjectNo` an die Suche, XI:363), Sachbearbeiter; rechts die Angaben des Auftrags (Referenz, Volumen,
// Verkehrsträger, ETS/ETA Ort, Lade-/Abladeadresse – nur wenn der Auftrag angeschlossen ist) und
// Betrag von/bis; darunter die Kunden. «Abgangs-/Ankunftshafen» entfällt (Entwurf 5.1). Gesucht und
// geblättert wird auf dem Server; die Treffer zeigt der Dialog wie im Original («Re.-Nr.»,
// «Re.-Datum», «Kunden-Nr.», «Kunde», «Rechnungsart», «Betrag», «Währung», «Sachbearbeiter»).

/** Kriterien, wie der Dialog sie bearbeitet (Texte, damit Eingaben erhalten bleiben). */
export interface InvoiceCriteria {
  departmentId: string
  branchId: string
  numberFrom: string
  numberTo: string
  dateFrom: string
  dateTo: string
  /** '' = alle, sonst 35, 40 oder 45. */
  status: string
  /** Gutschrifts-Dossier der Rechnung; `null` = alle. */
  dossier: DossierPick | null
  responsibleUserId: string
  customerReference: string
  volume: string
  carrierType: number
  etsCity: string
  etaCity: string
  loadingCity: string
  unloadingCity: string
  amountFrom: string
  amountTo: string
  customers: { id: string; name: string }[]
}

/** Eine Suche, aus der eine Rechnung geöffnet wurde: Durch ihre Treffer blättert die Maske. */
export interface InvoiceHit {
  id: string
  params: InvoiceSearchParams
  /** Stelle in den Treffern (ab 0). */
  index: number
  total: number
}

export const defaultInvoiceCriteria = (departmentId: string): InvoiceCriteria => ({
  departmentId,
  branchId: '',
  numberFrom: '',
  numberTo: '',
  dateFrom: '',
  dateTo: '',
  status: '',
  dossier: null,
  responsibleUserId: '',
  customerReference: '',
  volume: '',
  carrierType: 0,
  etsCity: '',
  etaCity: '',
  loadingCity: '',
  unloadingCity: '',
  amountFrom: '',
  amountTo: '',
  customers: [],
})

const wholeNumber = (text: string): number | undefined => {
  const trimmed = text.trim()
  return /^\d{1,18}$/.test(trimmed) ? Number(trimmed) : undefined
}

const decimal = (text: string): number | undefined => parseDecimal(text) ?? undefined

const textOrUndefined = (text: string): string | undefined => (text.trim() === '' ? undefined : text.trim())

/** Prüft die Kriterien; liefert die erste Meldung oder `null`. */
export function checkInvoiceCriteria(criteria: InvoiceCriteria): string | null {
  for (const [text, label] of [
    [criteria.numberFrom, 'Rechnungs-Nr. von'],
    [criteria.numberTo, 'Rechnungs-Nr. bis'],
  ] as const) {
    if (text.trim() !== '' && wholeNumber(text) === undefined) {
      return `«${label}» muss eine ganze Zahl sein.`
    }
  }
  for (const [text, label] of [
    [criteria.amountFrom, 'Betrag von'],
    [criteria.amountTo, 'Betrag bis'],
    [criteria.volume, 'Volumen'],
  ] as const) {
    if (text.trim() !== '' && parseDecimal(text) === null) {
      return `«${label}» muss eine Zahl sein.`
    }
  }
  if (criteria.dateFrom !== '' && criteria.dateTo !== '' && criteria.dateTo < criteria.dateFrom) {
    return 'Das Rechnungsdatum bis darf nicht vor dem Datum von liegen.'
  }
  return null
}

/** Kriterien in der Form der API; die Angaben des Auftrags nur, wenn der Auftrag angeschlossen ist. */
export function invoiceSearchParamsOf(criteria: InvoiceCriteria, page: number, withOrders: boolean): InvoiceSearchParams {
  return {
    departmentId: textOrUndefined(criteria.departmentId),
    branchId: textOrUndefined(criteria.branchId),
    numberFrom: wholeNumber(criteria.numberFrom),
    numberTo: wholeNumber(criteria.numberTo),
    invoiceDateFrom: textOrUndefined(criteria.dateFrom),
    invoiceDateTo: textOrUndefined(criteria.dateTo),
    status: criteria.status === '' ? undefined : Number(criteria.status),
    responsibleUserId: textOrUndefined(criteria.responsibleUserId),
    amountFrom: decimal(criteria.amountFrom),
    amountTo: decimal(criteria.amountTo),
    customerIds: criteria.customers.length === 0 ? undefined : criteria.customers.map((customer) => customer.id),
    dossierId: criteria.dossier?.id,
    customerReference: withOrders ? textOrUndefined(criteria.customerReference) : undefined,
    volumeM3: withOrders ? decimal(criteria.volume) : undefined,
    carrierType: withOrders && criteria.carrierType > 0 ? criteria.carrierType : undefined,
    etsCity: withOrders ? textOrUndefined(criteria.etsCity) : undefined,
    etaCity: withOrders ? textOrUndefined(criteria.etaCity) : undefined,
    loadingCity: withOrders ? textOrUndefined(criteria.loadingCity) : undefined,
    unloadingCity: withOrders ? textOrUndefined(criteria.unloadingCity) : undefined,
    page,
    pageSize: invoicePageSize,
  }
}

/** Abfrage einer Seite der Suche (für Dialog, Schnellsuche und Blättern dieselbe). */
export const invoiceHitsQuery = (params: InvoiceSearchParams) => ({
  queryKey: invoiceSearchQueryKey(params),
  queryFn: () => invoiceApi.search(params),
})

const statusChoices = [invoiceStatus.draft, invoiceStatus.legacyClosed, invoiceStatus.final] as const

interface Props {
  criteria: InvoiceCriteria
  defaults: InvoiceCriteria
  departments: readonly DepartmentOption[]
  users: readonly UserOption[]
  isAdministrator: boolean
  /** Der Auftrag ist angeschlossen: seine Kriterien stehen zur Wahl. */
  withOrders: boolean
  onClose: () => void
  /** «Suchen»: Die Maske merkt sich die Kriterien. */
  onSearch: (criteria: InvoiceCriteria) => void
  /** Treffer öffnen; `false`, wenn die Maske nicht gewechselt hat (Rückfrage abgelehnt). */
  onOpen: (hit: InvoiceHit) => boolean
}

export function InvoiceSearchDialog({ criteria, defaults, departments, users, isAdministrator, withOrders, onClose, onSearch, onOpen }: Props) {
  const [draft, setDraft] = useState<InvoiceCriteria>(criteria)
  const [problem, setProblem] = useState<string | null>(null)
  const [applied, setApplied] = useState<InvoiceCriteria | null>(null)
  const statuses = useInvoiceTypeValues(invoiceTypeGroups.status)
  const carriers = useInvoiceTypeValues(invoiceTypeGroups.carrierType)
  const set = <K extends keyof InvoiceCriteria>(key: K, value: InvoiceCriteria[K]) => setDraft((current) => ({ ...current, [key]: value }))
  const department = departments.find((entry) => entry.id === draft.departmentId)
  const branches = (department?.branches ?? []).filter((entry) => !entry.isDeleted || entry.id === draft.branchId)

  const submit = () => {
    const failure = checkInvoiceCriteria(draft)
    setProblem(failure)
    if (failure === null) {
      onSearch(draft)
      setApplied(draft)
    }
  }

  const row = (left: ReactNode, right: ReactNode) => (
    <>
      {left ?? (
        <>
          <span />
          <span />
        </>
      )}
      {right ?? (
        <>
          <span />
          <span />
        </>
      )}
    </>
  )

  const range = (inputId: string, label: string, from: string, to: string, onFrom: (value: string) => void, onTo: (value: string) => void, type: 'number' | 'date') => (
    <>
      <Label htmlFor={inputId}>{label}</Label>
      <div className="flex items-center gap-1.5">
        {type === 'date' ? (
          <TextInput id={inputId} type="date" className="min-w-0 flex-1" value={from} onChange={(event) => onFrom(event.target.value)} />
        ) : (
          <NumberInput id={inputId} className="min-w-0 flex-1" value={from} onChange={(event) => onFrom(event.target.value)} />
        )}
        <span aria-hidden="true" className="text-ink-subtle">
          ..
        </span>
        {type === 'date' ? (
          <TextInput aria-label={`${label} bis`} type="date" className="min-w-0 flex-1" value={to} onChange={(event) => onTo(event.target.value)} />
        ) : (
          <NumberInput aria-label={`${label} bis`} className="min-w-0 flex-1" value={to} onChange={(event) => onTo(event.target.value)} />
        )}
      </div>
    </>
  )

  const pair = (inputId: string, label: string, first: string, second: string, onFirst: (value: string) => void, onSecond: (value: string) => void, secondLabel: string) => (
    <>
      <Label htmlFor={inputId}>{label}</Label>
      <div className="flex items-center gap-1.5">
        <TextInput id={inputId} className="min-w-0 flex-1" value={first} onChange={(event) => onFirst(event.target.value)} />
        <span aria-hidden="true" className="text-ink-subtle">
          /
        </span>
        <TextInput aria-label={secondLabel} className="min-w-0 flex-1" value={second} onChange={(event) => onSecond(event.target.value)} />
      </div>
    </>
  )

  if (applied !== null) {
    return (
      <Dialog title="Rechnung suchen" onClose={onClose} size="xl">
        <InvoiceHitList criteria={applied} withOrders={withOrders} onBack={() => setApplied(null)} onClose={onClose} onOpen={onOpen} />
      </Dialog>
    )
  }

  return (
    <Dialog title="Rechnung suchen" onClose={onClose} size="xl">
      <form
        noValidate
        className="flex flex-col gap-3.5"
        onSubmit={(event) => {
          event.preventDefault()
          submit()
        }}
      >
        {problem && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{problem}</p>
          </Banner>
        )}
        <SectionTitle level={3} className="mb-0">
          nach Daten suchen
        </SectionTitle>
        <FormGrid className="grid-cols-[8.5rem_minmax(0,1fr)_10rem_minmax(0,1fr)] items-center">
          {row(
            <>
              <Label htmlFor="invoice-search-department">Bereich</Label>
              <Select
                id="invoice-search-department"
                // Bereich nur für Administratoren wählbar (XI:197); der Server erzwingt den eigenen.
                disabled={!isAdministrator}
                value={draft.departmentId}
                onChange={(event) => setDraft((current) => ({ ...current, departmentId: event.target.value, branchId: '' }))}
              >
                <option value="">(alle Bereiche)</option>
                {departments
                  .filter((entry) => !entry.isDeleted || entry.id === draft.departmentId)
                  .map((entry) => (
                    <option key={entry.id} value={entry.id}>
                      {entry.name}
                    </option>
                  ))}
              </Select>
            </>,
            withOrders ? (
              <>
                <Label htmlFor="invoice-search-reference">Referenz</Label>
                <TextInput id="invoice-search-reference" value={draft.customerReference} onChange={(event) => set('customerReference', event.target.value)} />
              </>
            ) : null,
          )}
          {row(
            <>
              <Label htmlFor="invoice-search-branch">Sparte</Label>
              <Select id="invoice-search-branch" disabled={department === undefined} value={draft.branchId} onChange={(event) => set('branchId', event.target.value)}>
                <option value="">(alle Sparten)</option>
                {branches.map((entry) => (
                  <option key={entry.id} value={entry.id}>
                    {entry.name}
                  </option>
                ))}
              </Select>
            </>,
            withOrders ? (
              <>
                <Label htmlFor="invoice-search-volume">Volumen</Label>
                <NumberInput id="invoice-search-volume" className="w-32" value={draft.volume} onChange={(event) => set('volume', event.target.value)} />
              </>
            ) : null,
          )}
          {row(
            range('invoice-search-number', 'Rechnungs-Nr.', draft.numberFrom, draft.numberTo, (value) => set('numberFrom', value), (value) => set('numberTo', value), 'number'),
            withOrders ? (
              <>
                <Label htmlFor="invoice-search-carrier">Verkehrsträger</Label>
                <Select id="invoice-search-carrier" value={String(draft.carrierType)} onChange={(event) => set('carrierType', Number(event.target.value))}>
                  <option value="0">(alle)</option>
                  {carriers
                    .filter((entry) => !entry.isDeleted)
                    .map((entry) => (
                      <option key={entry.id} value={String(entry.number)}>
                        {entry.name}
                      </option>
                    ))}
                </Select>
              </>
            ) : null,
          )}
          {row(
            range('invoice-search-date', 'Rechnungsdatum', draft.dateFrom, draft.dateTo, (value) => set('dateFrom', value), (value) => set('dateTo', value), 'date'),
            withOrders ? pair('invoice-search-ets', 'ETS/ETA Ort', draft.etsCity, draft.etaCity, (value) => set('etsCity', value), (value) => set('etaCity', value), 'ETA Ort') : null,
          )}
          {row(
            <>
              <Label htmlFor="invoice-search-status">Status</Label>
              <Select id="invoice-search-status" value={draft.status} onChange={(event) => set('status', event.target.value)}>
                <option value="">(alle)</option>
                {statusChoices.map((status) => (
                  <option key={status} value={String(status)}>
                    {invoiceStatusLabel(statuses, status)}
                  </option>
                ))}
              </Select>
            </>,
            // Rechts stand im Original «Abgangs-/Ankunftshafen»; entfällt (Entwurf 5.1).
            null,
          )}
          {row(
            <>
              <Label htmlFor="invoice-search-dossier">Dossier</Label>
              <DossierChoice
                inputId="invoice-search-dossier"
                label="Dossier"
                dossierId={draft.dossier?.id ?? null}
                number={draft.dossier?.number ?? null}
                name={draft.dossier?.name ?? ''}
                disabled={false}
                required={false}
                onlyOpen={false}
                onPick={(choice) => set('dossier', choice)}
              />
            </>,
            withOrders
              ? pair('invoice-search-loading', 'Lade-/Abladeadresse', draft.loadingCity, draft.unloadingCity, (value) => set('loadingCity', value), (value) => set('unloadingCity', value), 'Abladeadresse')
              : null,
          )}
          {row(
            <>
              <Label htmlFor="invoice-search-responsible">Sachbearbeiter</Label>
              <UserSelect
                id="invoice-search-responsible"
                role="responsible"
                users={users}
                required={false}
                emptyLabel="(alle)"
                value={draft.responsibleUserId}
                onChange={(value) => set('responsibleUserId', value)}
              />
            </>,
            range('invoice-search-amount', 'Betrag', draft.amountFrom, draft.amountTo, (value) => set('amountFrom', value), (value) => set('amountTo', value), 'number'),
          )}
        </FormGrid>

        <CustomerChoice customers={draft.customers} onChange={(customers) => set('customers', customers)} />

        <DialogActions>
          <Button onClick={onClose}>Abbrechen</Button>
          <Button
            icon="undo"
            onClick={() => {
              setDraft(defaults)
              setProblem(null)
            }}
          >
            Zurücksetzen
          </Button>
          <Button type="submit" variant="primary" icon="search">
            Suchen
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}

const noHits: InvoiceListItem[] = []

/** Trefferliste des Dialogs: ein Klick wählt, Doppelklick, Enter oder «Ok» öffnet die Rechnung. */
function InvoiceHitList(props: { criteria: InvoiceCriteria; withOrders: boolean; onBack: () => void; onClose: () => void; onOpen: (hit: InvoiceHit) => boolean }) {
  const { criteria, withOrders, onBack, onClose, onOpen } = props
  const [page, setPage] = useState(1)
  const [chosen, setChosen] = useState<string | null>(null)
  const listRef = useRef<HTMLDivElement>(null)
  const params = useMemo(() => invoiceSearchParamsOf(criteria, page, withOrders), [criteria, page, withOrders])
  const { data, isLoading, isFetching, isPlaceholderData, error } = useQuery({ ...invoiceHitsQuery(params), placeholderData: keepPreviousData })
  const items = data?.items ?? noHits
  const totalPages = Math.max(1, data?.totalPages ?? 1)
  const { kinds, statuses } = useInvoiceLabels()

  useEffect(() => {
    listRef.current?.focus()
  }, [])

  const open = (id: string) => {
    const index = items.findIndex((item) => item.id === id)
    if (data === undefined || isPlaceholderData || index < 0) {
      return
    }
    onOpen({ id, params: { ...params, page: 1 }, index: (page - 1) * invoicePageSize + index, total: data.totalCount })
  }

  const goTo = (next: number) => {
    setChosen(null)
    setPage(next)
  }

  return (
    <div className="flex flex-col gap-3.5">
      <SectionTitle level={3} className="mb-0">
        Treffer
      </SectionTitle>
      <Card className="overflow-hidden">
        <div ref={listRef} tabIndex={-1} role="region" aria-label="Treffer" className="max-h-[calc(100dvh-20rem)] min-h-40 overflow-y-auto">
          <Table dense singleLine>
            <TableHead>
              <tr>
                <Th className="w-24">Re.-Nr.</Th>
                <Th className="w-28">Re.-Datum</Th>
                <Th className="w-24">Kunden-Nr.</Th>
                <Th>Kunde</Th>
                <Th className="w-28">Rechnungsart</Th>
                <Th className="w-28" numeric>
                  Betrag
                </Th>
                <Th className="w-20">Währung</Th>
                <Th className="w-40">Sachbearbeiter</Th>
              </tr>
            </TableHead>
            <tbody>
              {items.map((item) => {
                const isChosen = item.id === chosen
                return (
                  <Tr key={item.id} selected={isChosen} onClick={() => setChosen(item.id)} onDoubleClick={() => open(item.id)}>
                    <Td flush>
                      <CellButton
                        selected={isChosen}
                        className="tabular-nums"
                        onKeyDown={(event) => {
                          if (event.key === 'Enter') {
                            event.preventDefault()
                            open(item.id)
                          }
                        }}
                      >
                        {item.number ?? <span className="text-ink-subtle">Entwurf</span>}
                      </CellButton>
                    </Td>
                    <Td className="tabular-nums">{item.invoiceDate === '' ? '' : formatDate(item.invoiceDate)}</Td>
                    <Td className="tabular-nums">{item.customerNumber ?? ''}</Td>
                    <Td>
                      <span className="flex items-center">
                        <span className="truncate">{item.customerName}</span>
                        {item.status < invoiceStatus.final && (
                          <Badge className="ml-2" tone={statusTone(item.status)}>
                            {invoiceStatusLabel(statuses, item.status)}
                          </Badge>
                        )}
                      </span>
                    </Td>
                    <Td>{kindLabel(kinds, item.kind)}</Td>
                    <Td numeric>{formatMoney(item.amount)}</Td>
                    <Td>{item.currencyIsoCode}</Td>
                    <Td>{item.responsibleUserName}</Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {isLoading && (
            <ListMessage loading dense>
              Lädt …
            </ListMessage>
          )}
          {error && (
            <ListMessage dense role="alert">
              {(error as Error).message}
            </ListMessage>
          )}
          {!isLoading && !error && items.length === 0 && <ListMessage dense>Keine Rechnung gefunden.</ListMessage>}
        </div>
        <Bar position="bottom">
          <span className="text-xs text-ink-muted tabular-nums">{data?.totalCount ?? 0} Rechnungen</span>
          <Pager className="ml-auto" page={page} totalPages={totalPages} busy={isFetching} onPrevious={() => goTo(Math.max(1, page - 1))} onNext={() => goTo(Math.min(totalPages, page + 1))} />
        </Bar>
      </Card>
      <DialogActions>
        <Button icon="filter" className="mr-auto" onClick={onBack}>
          Kriterien ändern
        </Button>
        <Button onClick={onClose}>Abbrechen</Button>
        <Button variant="primary" disabled={chosen === null || isPlaceholderData} onClick={() => chosen !== null && open(chosen)}>
          Ok
        </Button>
      </DialogActions>
    </div>
  )
}

/** Kunden der Suche (Mehrfachwahl, im Original Kundenliste zum Ankreuzen): gewählte Kunden als Marken, daneben die Suche. */
function CustomerChoice({ customers, onChange }: { customers: { id: string; name: string }[]; onChange: (customers: { id: string; name: string }[]) => void }) {
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const search = useMemo(() => ({ search: term, includeInactive: true, includeBlocked: true, pageSize: 20 }), [term])
  const { data, isFetching, error } = useQuery({ queryKey: customerOptionsQueryKey(search), queryFn: () => customerApi.options(search), enabled: term !== '' })
  const start = () => setTerm(text.trim())
  const hits = (data?.items ?? []).filter((hit) => !customers.some((customer) => customer.id === hit.id))

  return (
    <div>
      <SectionTitle level={3}>Kunde</SectionTitle>
      {customers.length > 0 && (
        <div className="mb-2 flex flex-wrap items-center gap-1.5">
          {customers.map((customer) => (
            <Chip key={customer.id} removeLabel={`Kunde «${customer.name}» entfernen`} onRemove={() => onChange(customers.filter((entry) => entry.id !== customer.id))}>
              {customer.name}
            </Chip>
          ))}
        </div>
      )}
      <Field hint={customers.length === 0 ? 'Ohne Kunde: Rechnungen aller Kunden.' : undefined}>
        <div className="flex gap-2">
          <SearchInput
            type="search"
            aria-label="Kunde suchen"
            placeholder="Name, Kunden-Nr., Adr.-Nr."
            value={text}
            onChange={(event) => setText(event.target.value)}
            onKeyDown={(event) => {
              if (event.key === 'Enter') {
                event.preventDefault()
                start()
              }
            }}
          />
          <Button disabled={text.trim() === ''} onClick={start}>
            Kunden laden
          </Button>
        </div>
      </Field>
      {term !== '' && (
        <ResultList>
          {isFetching && <ResultMessage>Sucht …</ResultMessage>}
          {error && <ResultMessage tone="error">{(error as Error).message}</ResultMessage>}
          {!isFetching && !error && hits.length === 0 && <ResultMessage>Kein Kunde gefunden.</ResultMessage>}
          {hits.map((hit) => (
            <ResultItem
              key={hit.id}
              detail={[`Nr. ${hit.number}`, hit.isBlocked ? 'gesperrt' : '', hit.isActive ? '' : 'inaktiv'].filter((part) => part !== '').join(' · ')}
              onClick={() => onChange([...customers, { id: hit.id, name: hit.name || `Nr. ${hit.number}` }])}
            >
              {hit.name || '(ohne Namen)'}
            </ResultItem>
          ))}
        </ResultList>
      )}
    </div>
  )
}
