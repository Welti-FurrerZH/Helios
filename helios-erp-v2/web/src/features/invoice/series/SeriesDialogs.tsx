import { keepPreviousData, useMutation, useQuery } from '@tanstack/react-query'
import { type FormEvent, useMemo, useState } from 'react'
import {
  Badge,
  Banner,
  Bar,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  Field,
  FieldHint,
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
import { formatDate, todayIso } from '../../../lib/format'
import { customerApi, customerOptionsQueryKey } from '../../customer/customers/customerApi'
import { vatApi } from '../../finance/vat/vatApi'
import { itemApi, itemOptionsQueryPrefix, type ItemOption } from '../../item/items/itemApi'
import { dossierApi, dossierListQueryKey, type DossierListItem } from '../../project/dossiers/dossierApi'
import { type UserOption, userOptionName } from '../../systemadmin/users/usersApi'
import { type AdvanceConfirmation, withAdvanceConfirmation } from '../invoices/advanceBilling'
import {
  formatAmount,
  formatDossierNo,
  parseDecimal,
  quarterEndIso,
  seriesApi,
  type SeriesInvoiceListItem,
  type SeriesMailResult,
  seriesPageSize,
  type SeriesPdf,
  seriesPrintChangedCode,
  seriesPrintKinds,
  type SeriesPrintKind,
  seriesPrintSorts,
  type SeriesPrintSort,
  type SeriesProposalParams,
  seriesSearchQueryKey,
  type SeriesSearchParams,
  seriesStatus,
  toApiError,
} from './seriesApi'

// Dialoge der Maske «Serienfakturierung» (Original `InvoiceSeries.resolved.xml`: «Neue Serie
// erstellen» ab Zeile 664, «nach Daten suchen» ab 480, «Neue Rechnungsposition erstellen» ab 711).

const validVatQueryKey = (date: string) => ['finance', 'vat', 'valid', date] as const

// ---- Dossier suchen (Auswahl im Dialog und in der Spalte «Belastungs-Dossier») ---------------

export interface DossierPickProps {
  inputId: string
  /** Name des Feldes für Vorlesehilfen. */
  label: string
  disabled?: boolean
  /** Auch abgeschlossene und inaktive Dossiers (Suche nach alten Serienrechnungen). */
  includeClosed?: boolean
  onPick: (dossier: DossierListItem) => void
}

/** Sucht Dossiers auf dem Server (Nummer oder Bezeichnung) und bietet die ersten Treffer an; ohne `includeClosed` nur aktive, offene. */
export function DossierPick({ inputId, label, disabled = false, includeClosed = false, onPick }: DossierPickProps) {
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const params = useMemo(() => {
    // Auch die übliche Schreibweise mit Punkten («226.11.04.003») ist eine Nummer.
    const digits = term.replace(/[.\s]/g, '')
    const isNumber = /^\d{1,15}$/.test(digits)
    return {
      ...(isNumber ? { numberFrom: Number(digits), numberTo: Number(digits) } : { name: term }),
      isActive: !includeClosed,
      onlyOpen: !includeClosed,
      page: 1,
      pageSize: 20,
    }
  }, [term, includeClosed])
  const { data, isFetching, error } = useQuery({
    queryKey: [...dossierListQueryKey, 'series-pick', params],
    queryFn: () => dossierApi.search(params),
    enabled: term !== '',
  })
  return (
    <div>
      <div className="flex gap-2">
        <SearchInput
          id={inputId}
          type="text"
          aria-label={label}
          placeholder="Dossier-Nr. oder Bezeichnung"
          disabled={disabled}
          value={text}
          onChange={(event) => setText(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
              event.preventDefault()
              setTerm(text.trim())
            }
          }}
        />
        <Button icon="search" disabled={disabled || text.trim() === ''} onClick={() => setTerm(text.trim())}>
          Suchen
        </Button>
      </div>
      {term !== '' && (
        <ResultList className="mt-1">
          {isFetching && <ResultMessage>Sucht …</ResultMessage>}
          {error && <ResultMessage tone="error">{toApiError(error).message}</ResultMessage>}
          {!isFetching && !error && (data?.items.length ?? 0) === 0 && <ResultMessage>Kein Dossier gefunden.</ResultMessage>}
          {(data?.items ?? []).map((dossier) => (
            <ResultItem
              key={dossier.id}
              detail={dossier.customerName}
              onClick={() => {
                onPick(dossier)
                setTerm('')
                setText('')
              }}
            >
              {formatDossierNo(dossier.number)} {dossier.name1}
            </ResultItem>
          ))}
        </ResultList>
      )}
    </div>
  )
}

// ---- «Neue Serie erstellen» ---------------------------------------------------------------------

export interface NewSeriesDialogProps {
  users: readonly UserOption[]
  ownUserId: string
  /** Dossier, mit dem die Maske geöffnet wurde. */
  presetDossier: { id: string; label: string } | null
  busy: boolean
  error: string | null
  onClose: () => void
  onConfirm: (params: SeriesProposalParams, dossierLabel: string) => void
}

export function NewSeriesDialog({ users, ownUserId, presetDossier, busy, error, onClose, onConfirm }: NewSeriesDialogProps) {
  const today = todayIso()
  const year = Number(today.slice(0, 4))
  const [dossier, setDossier] = useState<{ id: string; label: string } | null>(presetDossier)
  const [vatCodeId, setVatCodeId] = useState('')
  const [responsibleUserId, setResponsibleUserId] = useState(ownUserId)
  const [quarter, setQuarter] = useState('')
  const [periodEndDate, setPeriodEndDate] = useState(today)
  // «MwSt.»: die Codes mit dem heute gültigen Satz (Original: `usp_COMM_GetVATList` zum Tagesdatum).
  const vatQuery = useQuery({ queryKey: validVatQueryKey(today), queryFn: () => vatApi.listValid(today, true) })
  const selectableUsers = useMemo(() => users.filter((user) => !user.isLocked && !user.isMiddleman), [users])

  const canConfirm = dossier !== null && vatCodeId !== '' && periodEndDate !== '' && !busy
  const submit = (event: FormEvent) => {
    event.preventDefault()
    if (dossier !== null && canConfirm) {
      onConfirm({ dossierId: dossier.id, periodEndDate, vatCodeId, responsibleUserId: responsibleUserId === '' ? null : responsibleUserId }, dossier.label)
    }
  }

  return (
    <Dialog title="Serienfakturierung" size="md" dismissible={!busy} onClose={onClose}>
      <form onSubmit={submit} noValidate className="flex flex-col gap-3.5">
        <SectionTitle level={3}>Neue Serie erstellen</SectionTitle>
        {error !== null && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{error}</p>
          </Banner>
        )}
        <FormGrid className="grid-cols-[8rem_minmax(0,1fr)] items-start">
          <Label htmlFor="series-new-dossier" required>
            Dossier
          </Label>
          <Field>
            {dossier !== null ? (
              <div className="flex min-h-8 items-center gap-2">
                <span className="truncate">{dossier.label}</span>
                <Button size="sm" variant="ghost" disabled={busy} onClick={() => setDossier(null)}>
                  Ändern
                </Button>
              </div>
            ) : (
              <DossierPick
                inputId="series-new-dossier"
                label="Dossier"
                disabled={busy}
                onPick={(picked) => setDossier({ id: picked.id, label: `${formatDossierNo(picked.number)} ${picked.name1}`.trim() })}
              />
            )}
          </Field>

          <Label htmlFor="series-new-vat" required>
            MwSt.
          </Label>
          <Field error={vatQuery.error ? toApiError(vatQuery.error).message : undefined}>
            <Select id="series-new-vat" aria-required="true" disabled={busy} value={vatCodeId} onChange={(event) => setVatCodeId(event.target.value)}>
              <option value="">(bitte wählen)</option>
              {(vatQuery.data ?? []).map((code) => (
                <option key={code.vatCodeId} value={code.vatCodeId}>
                  {code.name}
                  {code.percentage !== null ? ` (${code.percentage} %)` : ''}
                </option>
              ))}
            </Select>
          </Field>

          <Label htmlFor="series-new-user">Sachbearbeiter</Label>
          <Field>
            <Select id="series-new-user" disabled={busy} value={responsibleUserId} onChange={(event) => setResponsibleUserId(event.target.value)}>
              <option value="">(angemeldeter Benutzer)</option>
              {selectableUsers.map((user) => (
                <option key={user.id} value={user.id}>
                  {userOptionName(user)}
                </option>
              ))}
            </Select>
          </Field>

          <Label htmlFor="series-new-quarter">Quartal</Label>
          <Field hint="Setzt das Periodenende auf den letzten Tag des Quartals.">
            <Select
              id="series-new-quarter"
              className="w-40"
              disabled={busy}
              value={quarter}
              onChange={(event) => {
                setQuarter(event.target.value)
                if (event.target.value !== '') {
                  setPeriodEndDate(quarterEndIso(year, Number(event.target.value)))
                }
              }}
            >
              <option value="">(kein Quartal)</option>
              {[1, 2, 3, 4].map((entry) => (
                <option key={entry} value={entry}>
                  {entry}. Quartal {year}
                </option>
              ))}
            </Select>
          </Field>

          <Label htmlFor="series-new-period" required>
            Periodenende
          </Label>
          <Field>
            <TextInput
              id="series-new-period"
              type="date"
              className="w-40"
              aria-required="true"
              disabled={busy}
              value={periodEndDate}
              onChange={(event) => {
                setPeriodEndDate(event.target.value)
                setQuarter('')
              }}
            />
          </Field>
        </FormGrid>
        <DialogActions>
          <Button onClick={onClose} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={!canConfirm}>
            {busy ? 'Lädt …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}

// ---- «nach Daten suchen» ------------------------------------------------------------------------

interface SearchForm {
  dossier: { id: string; label: string } | null
  invoiceNumberFrom: string
  invoiceNumberTo: string
  dateFrom: string
  dateTo: string
  customer: { id: string; label: string } | null
  responsibleUserId: string
  customerReference: string
  loadingCity: string
  unloadingCity: string
}

const emptySearchForm: SearchForm = {
  dossier: null,
  invoiceNumberFrom: '',
  invoiceNumberTo: '',
  dateFrom: '',
  dateTo: '',
  customer: null,
  responsibleUserId: '',
  customerReference: '',
  loadingCity: '',
  unloadingCity: '',
}

const numberOf = (text: string): number | undefined => (/^\d{1,15}$/.test(text.trim()) ? Number(text.trim()) : undefined)

function paramsOf(form: SearchForm, page: number): SeriesSearchParams {
  const text = (value: string) => (value.trim() === '' ? undefined : value.trim())
  return {
    dossierId: form.dossier?.id,
    invoiceNumberFrom: numberOf(form.invoiceNumberFrom),
    invoiceNumberTo: numberOf(form.invoiceNumberTo),
    dateFrom: text(form.dateFrom),
    dateTo: text(form.dateTo),
    customerId: form.customer?.id,
    responsibleUserId: text(form.responsibleUserId),
    customerReference: text(form.customerReference),
    loadingCity: text(form.loadingCity),
    unloadingCity: text(form.unloadingCity),
    page,
    pageSize: seriesPageSize,
  }
}

export interface SeriesSearchDialogProps {
  users: readonly UserOption[]
  /** Der Auftrag ist angeschlossen: «Referenz» und «Lade-/Abladeadresse» sind suchbar. */
  ordersAvailable: boolean
  onClose: () => void
  /** Öffnet den Lauf in der Maske. */
  onOpenRun: (runId: string) => void
  /** Öffnet die Rechnung in der Maske «Rechnung». */
  onOpenInvoice: (invoiceId: string) => void
}

export function SeriesSearchDialog({ users, ordersAvailable, onClose, onOpenRun, onOpenInvoice }: SeriesSearchDialogProps) {
  const [form, setForm] = useState<SearchForm>(emptySearchForm)
  const [applied, setApplied] = useState<SearchForm | null>(null)
  const [page, setPage] = useState(1)
  const [customerText, setCustomerText] = useState('')
  const [customerTerm, setCustomerTerm] = useState('')
  const set = <K extends keyof SearchForm>(key: K, value: SearchForm[K]) => setForm((current) => ({ ...current, [key]: value }))

  const params = useMemo(() => (applied === null ? null : paramsOf(applied, page)), [applied, page])
  // Gesucht und geblättert wird auf dem Server; es werden nie alle Serienrechnungen geladen.
  const list = useQuery({
    queryKey: seriesSearchQueryKey(params ?? { page: 0, pageSize: 0 }),
    queryFn: () => seriesApi.search(params as SeriesSearchParams),
    enabled: params !== null,
    placeholderData: keepPreviousData,
  })
  const customerSearch = useMemo(() => ({ search: customerTerm, includeInactive: true, includeBlocked: true, pageSize: 20 }), [customerTerm])
  const customers = useQuery({
    queryKey: customerOptionsQueryKey(customerSearch),
    queryFn: () => customerApi.options(customerSearch),
    enabled: customerTerm !== '',
  })

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setApplied(form)
    setPage(1)
  }
  const items = list.data?.items ?? []
  const totalPages = Math.max(1, list.data?.totalPages ?? 1)

  return (
    <Dialog title="Serienfakturierung" size="xl" onClose={onClose}>
      <form onSubmit={submit} noValidate className="flex flex-col gap-3">
        <SectionTitle level={3}>nach Daten suchen</SectionTitle>
        <div className="@container">
          <FormGrid className="grid-cols-[9rem_minmax(0,1fr)] items-center @3xl:grid-cols-[9rem_minmax(0,1fr)_9rem_minmax(0,1fr)]">
            <Label htmlFor="series-search-dossier">Dossier</Label>
            <div className="min-w-0">
              {form.dossier !== null ? (
                <div className="flex min-h-8 items-center gap-2">
                  <span className="truncate">{form.dossier.label}</span>
                  <Button size="sm" variant="ghost" onClick={() => set('dossier', null)}>
                    Entfernen
                  </Button>
                </div>
              ) : (
                <DossierPick
                  inputId="series-search-dossier"
                  label="Dossier"
                  includeClosed
                  onPick={(picked) => set('dossier', { id: picked.id, label: `${formatDossierNo(picked.number)} ${picked.name1}`.trim() })}
                />
              )}
            </div>

            <Label htmlFor="series-search-invoice-from">Re.-Nr.</Label>
            <div className="flex items-center gap-1.5">
              <NumberInput id="series-search-invoice-from" className="w-32" value={form.invoiceNumberFrom} onChange={(event) => set('invoiceNumberFrom', event.target.value)} />
              <span aria-hidden="true">..</span>
              <NumberInput aria-label="Re.-Nr. bis" className="w-32" value={form.invoiceNumberTo} onChange={(event) => set('invoiceNumberTo', event.target.value)} />
            </div>

            <Label htmlFor="series-search-date-from">Rechnungsdatum</Label>
            <div className="flex items-center gap-1.5">
              <TextInput id="series-search-date-from" type="date" className="w-36" value={form.dateFrom} onChange={(event) => set('dateFrom', event.target.value)} />
              <span aria-hidden="true">..</span>
              <TextInput aria-label="Rechnungsdatum bis" type="date" className="w-36" value={form.dateTo} onChange={(event) => set('dateTo', event.target.value)} />
            </div>

            <Label htmlFor="series-search-user">Sachbearbeiter</Label>
            <Select id="series-search-user" className="max-w-72" value={form.responsibleUserId} onChange={(event) => set('responsibleUserId', event.target.value)}>
              <option value="">(alle)</option>
              {users
                .filter((user) => !user.isMiddleman)
                .map((user) => (
                  <option key={user.id} value={user.id}>
                    {userOptionName(user)}
                  </option>
                ))}
            </Select>

            <Label htmlFor="series-search-reference">Referenz</Label>
            <TextInput
              id="series-search-reference"
              className="max-w-72"
              disabled={!ordersAvailable}
              value={form.customerReference}
              onChange={(event) => set('customerReference', event.target.value)}
            />

            <Label htmlFor="series-search-loading">Lade-/Abladeadresse</Label>
            <div className="flex items-center gap-1.5">
              <TextInput id="series-search-loading" className="w-36" placeholder="Ladeort" disabled={!ordersAvailable} value={form.loadingCity} onChange={(event) => set('loadingCity', event.target.value)} />
              <span aria-hidden="true">/</span>
              <TextInput aria-label="Abladeort" className="w-36" placeholder="Abladeort" disabled={!ordersAvailable} value={form.unloadingCity} onChange={(event) => set('unloadingCity', event.target.value)} />
            </div>

            <Label htmlFor="series-search-customer">Kunde</Label>
            <div>
              {form.customer !== null ? (
                <div className="flex min-h-8 items-center gap-2">
                  <span className="truncate">{form.customer.label}</span>
                  <Button size="sm" variant="ghost" onClick={() => set('customer', null)}>
                    Entfernen
                  </Button>
                </div>
              ) : (
                <SearchInput
                  id="series-search-customer"
                  type="text"
                  className="max-w-72"
                  placeholder="Name oder Kunden-Nr., Enter sucht"
                  value={customerText}
                  onChange={(event) => setCustomerText(event.target.value)}
                  onKeyDown={(event) => {
                    if (event.key === 'Enter') {
                      event.preventDefault()
                      setCustomerTerm(customerText.trim())
                    }
                  }}
                />
              )}
              {form.customer === null && customerTerm !== '' && (
                <ResultList className="mt-1 max-w-xl">
                  {customers.isFetching && <ResultMessage>Sucht …</ResultMessage>}
                  {customers.error && <ResultMessage tone="error">{toApiError(customers.error).message}</ResultMessage>}
                  {!customers.isFetching && !customers.error && (customers.data?.items.length ?? 0) === 0 && <ResultMessage>Kein Kunde gefunden.</ResultMessage>}
                  {(customers.data?.items ?? []).map((customer) => (
                    <ResultItem
                      key={customer.id}
                      detail={String(customer.number)}
                      onClick={() => {
                        set('customer', { id: customer.id, label: `${customer.number} ${customer.name}` })
                        setCustomerTerm('')
                        setCustomerText('')
                      }}
                    >
                      {customer.name}
                    </ResultItem>
                  ))}
                </ResultList>
              )}
            </div>
          </FormGrid>
        </div>
        <div className="flex justify-end gap-2">
          <Button
            icon="undo"
            onClick={() => {
              setForm(emptySearchForm)
              setCustomerText('')
              setCustomerTerm('')
            }}
          >
            Zurücksetzen
          </Button>
          <Button type="submit" variant="primary" icon="search">
            Suchen
          </Button>
        </div>
      </form>

      <div className="mt-3 flex max-h-[22rem] min-h-40 flex-col overflow-hidden rounded-card border border-line">
        <div className="min-h-0 flex-1 overflow-auto">
          <Table dense singleLine className="min-w-[56rem]">
            <TableHead>
              <tr>
                <Th className="w-24" numeric>
                  Re.-Nr.
                </Th>
                <Th className="w-28">Re.-Datum</Th>
                <Th className="w-28" numeric>
                  Dossier-Nr.
                </Th>
                <Th className="w-24" numeric>
                  Kunden-Nr.
                </Th>
                <Th>Kunde</Th>
                <Th className="w-28" numeric>
                  Betrag
                </Th>
                <Th className="w-16">Währ.</Th>
                <Th className="w-32">Status</Th>
                <Th className="w-44">Öffnen</Th>
              </tr>
            </TableHead>
            <tbody>
              {items.map((item) => (
                <SearchRow key={item.invoiceId} item={item} onOpenRun={onOpenRun} onOpenInvoice={onOpenInvoice} />
              ))}
            </tbody>
          </Table>
          {applied === null && <ListMessage dense>Kriterien eingeben und «Suchen» wählen. Gefunden werden Serienrechnungen, auch die aus dem Altsystem übernommenen.</ListMessage>}
          {list.isFetching && items.length === 0 && (
            <ListMessage dense loading>
              Lädt …
            </ListMessage>
          )}
          {list.error && <ListMessage dense>{toApiError(list.error).message}</ListMessage>}
          {applied !== null && !list.isFetching && !list.error && items.length === 0 && <ListMessage dense>Keine Serienrechnung gefunden.</ListMessage>}
        </div>
        <Bar position="bottom">
          <span>{list.data?.totalCount ?? 0} Serienrechnungen</span>
          <Pager className="ml-auto" page={page} totalPages={totalPages} busy={list.isFetching} onPrevious={() => setPage((current) => Math.max(1, current - 1))} onNext={() => setPage((current) => Math.min(totalPages, current + 1))} />
        </Bar>
      </div>
      <DialogActions>
        <Button onClick={onClose}>Schliessen</Button>
      </DialogActions>
    </Dialog>
  )
}

function SearchRow({ item, onOpenRun, onOpenInvoice }: { item: SeriesInvoiceListItem; onOpenRun: (runId: string) => void; onOpenInvoice: (invoiceId: string) => void }) {
  const status = item.status === seriesStatus.final ? 'definitiv' : item.status === seriesStatus.draft ? 'erfasst' : `Status ${item.status}`
  return (
    <Tr>
      <Td numeric>{item.number ?? ''}</Td>
      <Td>{formatDate(item.invoiceDate)}</Td>
      <Td numeric>{formatDossierNo(item.dossierNumber)}</Td>
      <Td numeric>{item.customerNumber === 0 ? '' : item.customerNumber}</Td>
      <Td>{item.customerName}</Td>
      <Td numeric>{formatAmount(item.grossAmount)}</Td>
      <Td>{item.currencyIsoCode}</Td>
      <Td>
        <span className="flex items-center">
          <span className="truncate">{status}</span>
          {item.isLegacy && (
            <Badge className="ml-2" tone="neutral">
              Alt
            </Badge>
          )}
        </span>
      </Td>
      <Td>
        <span className="flex items-center gap-1.5">
          <Button size="sm" onClick={() => onOpenInvoice(item.invoiceId)}>
            Rechnung
          </Button>
          {item.runId !== null && (
            <Button size="sm" onClick={() => onOpenRun(item.runId as string)}>
              Lauf
            </Button>
          )}
        </span>
      </Td>
    </Tr>
  )
}

// ---- «Drucken»: Vorschlag, Sammeldruck, Sammelmail ----------------------------------------------

export interface SeriesPrintDialogProps {
  /** Gespeicherter Lauf; `null`, solange nur ein Vorschlag besteht. */
  runId: string | null
  /** Angaben des Vorschlags für die Liste «Vorschlag Serienfakturierung»; `null` ohne Mietkonto. */
  proposalParams: SeriesProposalParams | null
  /** Reg. C-093: Bestätigung der Vorausfakturierung der Maske; die Liste fragt bei Bedarf nach. */
  advanceConfirmation?: AdvanceConfirmation
  finalCount: number
  /** Sammelmail: Recht der Serie und der Rechnung («Rechnung bearbeiten», wie der Dialog «Mailen» der Rechnung). */
  canEdit: boolean
  /** Sammeldruck: Recht «Rechnung lesen», wie der Druck einer einzelnen Rechnung. */
  canViewInvoices: boolean
  mailAvailable: boolean
  onClose: () => void
  /** Nach einer Sammelmail: Der Stand der Rechnungen hat sich geändert. */
  onMailed: () => void
}

const mailOutcomeText = ['gesendet', 'keine E-Mail-Adresse', 'Versandart nicht «Mail»', 'bereits gemailt', 'Fehler']

function openPdf(pdf: SeriesPdf) {
  const url = URL.createObjectURL(pdf.blob)
  const opened = window.open(url, '_blank')
  if (opened === null) {
    const link = document.createElement('a')
    link.href = url
    link.download = pdf.fileName
    link.click()
  }
  window.setTimeout(() => URL.revokeObjectURL(url), 120_000)
}

/** Die Teile eines Sammeldrucks, aus einer Auswahl mit demselben Stand; `opened` = schon geöffnete Teile. */
export interface SeriesPrintParts {
  kind: SeriesPrintKind
  sort: SeriesPrintSort
  stamp: string
  count: number
  invoiceCount: number
  opened: number[]
}

type SeriesPrintRequest = { what: 'proposal' } | { what: 'invoices'; kind: SeriesPrintKind; sort: SeriesPrintSort; part: number; stamp?: string }

/**
 * Stand der Teile nach einer Antwort: Häkchen bleiben nur, solange Ausgabe, Reihenfolge, Stand und Anzahl
 * gleich sind. Sonst haben sich die Grenzen der Teile verschoben, und die alten Häkchen gelten nicht mehr.
 */
export function nextPrintParts(
  current: SeriesPrintParts | null,
  request: { kind: SeriesPrintKind; sort: SeriesPrintSort },
  pdf: SeriesPdf,
): SeriesPrintParts | null {
  if (pdf.partCount <= 1) {
    return null
  }
  const kept =
    current !== null &&
    current.kind === request.kind &&
    current.sort === request.sort &&
    current.stamp === pdf.stamp &&
    current.count === pdf.partCount &&
    current.invoiceCount === pdf.invoiceCount
      ? current.opened.filter((part) => part !== pdf.part)
      : []
  return { kind: request.kind, sort: request.sort, stamp: pdf.stamp, count: pdf.partCount, invoiceCount: pdf.invoiceCount, opened: [...kept, pdf.part] }
}

export function SeriesPrintDialog({ runId, proposalParams, advanceConfirmation, finalCount, canEdit, canViewInvoices, mailAvailable, onClose, onMailed }: SeriesPrintDialogProps) {
  const [kind, setKind] = useState<SeriesPrintKind>(seriesPrintKinds.invoices)
  const [sort, setSort] = useState<SeriesPrintSort>(seriesPrintSorts.number)
  const [force, setForce] = useState(false)
  const [mailResult, setMailResult] = useState<SeriesMailResult | null>(null)
  const [warnings, setWarnings] = useState<string[]>([])
  // Ein PDF fasst höchstens 200 Rechnungen: Ein grösserer Lauf kommt in Teilen, jeder Teil einzeln geöffnet.
  // Die weiteren Teile senden den Stand des ersten mit; hat sich die Auswahl geändert (etwa nach einer
  // Sammelmail bei «Nur Papier»), lehnt der Server ab, und die Häkchen werden verworfen (Befund serie/B6).
  const [parts, setParts] = useState<SeriesPrintParts | null>(null)

  const print = useMutation({
    mutationFn: (request: SeriesPrintRequest) =>
      request.what === 'proposal'
        ? withAdvanceConfirmation(
            (confirmAdvanceBilling) => seriesApi.proposalPdf({ ...(proposalParams as SeriesProposalParams), confirmAdvanceBilling }),
            advanceConfirmation,
          )
        : seriesApi.pdf(runId as string, request.kind, request.sort, request.part, request.stamp),
    onSuccess: (pdf, request) => {
      setWarnings(pdf.warnings)
      if (request.what === 'invoices') {
        setParts((current) => nextPrintParts(current, request, pdf))
      }
      openPdf(pdf)
    },
    onError: (error, request) => {
      if (request.what === 'invoices' && toApiError(error).code === seriesPrintChangedCode) {
        // Die Grenzen der Teile haben sich verschoben: Die bisher gedruckten Teile gelten nicht mehr, neu ab Teil 1.
        setParts(null)
      }
    },
  })
  // Neue Auswahl: wieder mit Teil 1 beginnen.
  const printInvoices = () => print.mutate({ what: 'invoices', kind, sort, part: 1 })
  const mail = useMutation({
    mutationFn: () => seriesApi.mail(runId as string, force),
    onSuccess: (result) => {
      setMailResult(result)
      onMailed()
    },
  })
  const busy = print.isPending || mail.isPending
  const failure = print.error ?? mail.error
  const hasFinalInvoices = runId !== null && finalCount > 0
  const canPrintInvoices = hasFinalInvoices && canViewInvoices

  return (
    <Dialog title="Drucken" size="lg" dismissible={!busy} onClose={onClose}>
      <div className="flex flex-col gap-3.5">
        {failure && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{toApiError(failure).message}</p>
          </Banner>
        )}
        {warnings.length > 0 && (
          <Banner tone="warning" role="status" card>
            <ul className="list-inside list-disc text-xs">
              {warnings.map((warning) => (
                <li key={warning}>{warning}</li>
              ))}
            </ul>
          </Banner>
        )}

        <SectionTitle level={3}>Vorschlag</SectionTitle>
        <div className="flex flex-wrap items-center gap-3">
          <Button icon="preview" disabled={busy || proposalParams === null} onClick={() => print.mutate({ what: 'proposal' })}>
            Liste «Vorschlag Serienfakturierung»
          </Button>
          {proposalParams === null && <FieldHint className="mt-0">Kein Vorschlag geladen.</FieldHint>}
        </div>

        <SectionTitle level={3}>Sammeldruck der definitiven Rechnungen</SectionTitle>
        <FormGrid className="grid-cols-[8rem_minmax(0,1fr)] items-center">
          <Label htmlFor="series-print-kind">Ausgabe</Label>
          <Select id="series-print-kind" className="max-w-80" disabled={busy} value={kind} onChange={(event) => setKind(Number(event.target.value) as SeriesPrintKind)}>
            <option value={seriesPrintKinds.invoices}>Rechnungen</option>
            <option value={seriesPrintKinds.copies}>Kopien</option>
            <option value={seriesPrintKinds.paperOnly}>Nur Papierversand (ohne die gemailten)</option>
          </Select>
          <Label htmlFor="series-print-sort">Reihenfolge</Label>
          <Select id="series-print-sort" className="max-w-80" disabled={busy} value={sort} onChange={(event) => setSort(Number(event.target.value) as SeriesPrintSort)}>
            <option value={seriesPrintSorts.number}>nach Rechnungs-Nr.</option>
            <option value={seriesPrintSorts.customer}>nach Kunde</option>
          </Select>
        </FormGrid>
        <div className="flex flex-wrap items-center gap-3">
          <Button variant="primary" icon="print" disabled={busy || !canPrintInvoices} onClick={printInvoices}>
            {print.isPending ? 'Erstellt PDF …' : 'PDF öffnen'}
          </Button>
          <FieldHint className="mt-0">
            {!hasFinalInvoices
              ? 'Der Lauf hat noch keine definitive Rechnung.'
              : canViewInvoices
                ? `${finalCount} definitive Rechnung(en) im Lauf; jede auf neuer Seite mit eigenem Zahlteil. Ein PDF fasst höchstens 200 Rechnungen.`
                : 'Der Sammeldruck verlangt das Recht «Rechnung lesen».'}
          </FieldHint>
        </div>
        {parts !== null && (
          <div className="flex flex-wrap items-center gap-2" role="group" aria-label="Teile des Sammeldrucks">
            <FieldHint className="mt-0">
              {`${parts.invoiceCount > 0 ? `${parts.invoiceCount} Rechnungen in ` : ''}${parts.count} Teilen:`}
            </FieldHint>
            {Array.from({ length: parts.count }, (_, index) => index + 1).map((part) => (
              <Button
                key={part}
                size="sm"
                icon={parts.opened.includes(part) ? 'check' : 'print'}
                disabled={busy || !canPrintInvoices}
                onClick={() => print.mutate({ what: 'invoices', kind: parts.kind, sort: parts.sort, part, stamp: parts.stamp })}
              >
                {`Teil ${part} von ${parts.count}`}
              </Button>
            ))}
          </div>
        )}

        <SectionTitle level={3}>Sammelmail</SectionTitle>
        <div className="flex flex-wrap items-center gap-3">
          <Button icon="mail" disabled={busy || !hasFinalInvoices || !canEdit || !mailAvailable} onClick={() => mail.mutate()}>
            {mail.isPending ? 'Sendet …' : 'Rechnungen mailen'}
          </Button>
          <Checkbox checked={force} disabled={busy || !hasFinalInvoices || !canEdit || !mailAvailable} onChange={setForce}>
            Bereits gemailte erneut senden
          </Checkbox>
        </div>
        <FieldHint className="mt-0">
          {mailAvailable
            ? 'Gemailt wird jede definitive Rechnung, deren Auftrag die Versandart «Mail» trägt und deren Empfänger eine E-Mail-Adresse hat, einzeln mit ihrem PDF.'
            : 'Keine Versandart ist als «Mail» eingerichtet (Einstellung der Rechnung): Es wird nichts gemailt.'}
        </FieldHint>
        {mailResult !== null && (
          <div className="max-h-56 overflow-auto rounded-card border border-line">
            <Table dense singleLine>
              <TableHead sticky={false}>
                <tr>
                  <Th className="w-28" numeric>
                    Rechnungs-Nr.
                  </Th>
                  <Th>Kunde</Th>
                  <Th className="w-44">Ergebnis</Th>
                  <Th>Empfänger / Meldung</Th>
                </tr>
              </TableHead>
              <tbody>
                {mailResult.items.map((item) => (
                  <Tr key={item.invoiceId} tone={item.outcome === 4 ? 'invalid' : undefined}>
                    <Td numeric>{item.invoiceNumber ?? ''}</Td>
                    <Td>{item.customerName}</Td>
                    <Td>{mailOutcomeText[item.outcome] ?? ''}</Td>
                    <Td>{item.outcome === 0 ? item.recipients.join(', ') : item.message}</Td>
                  </Tr>
                ))}
              </tbody>
            </Table>
            <Bar position="bottom">
              <span>
                {mailResult.sent} gesendet · {mailResult.skipped} übersprungen · {mailResult.failed} fehlgeschlagen
              </span>
            </Bar>
          </div>
        )}
        <DialogActions>
          <Button onClick={onClose} disabled={busy}>
            Schliessen
          </Button>
        </DialogActions>
      </div>
    </Dialog>
  )
}

// ---- «Neue Rechnungsposition erstellen» ---------------------------------------------------------

export interface NewSeriesLine {
  item: ItemOption
  unitPrice: number
  discountPercent: number
  vatCodeId: string
  itemName: string
}

export interface SeriesLineDialogProps {
  orderNumberText: string
  /** Rechnungsdatum: Stichtag der angebotenen MwSt.-Codes (Original `XS:86-92`). */
  invoiceDate: string
  defaultVatCodeId: string
  onClose: () => void
  onConfirm: (line: NewSeriesLine) => void
}

const itemKindText: Record<number, string> = { 1: 'Verkauf', 2: 'Dienstleistung', 3: 'Miete', 4: 'Gebühr', 6: 'Pauschal national', 7: 'Pauschal international' }

export function SeriesLineDialog({ orderNumberText, invoiceDate, defaultVatCodeId, onClose, onConfirm }: SeriesLineDialogProps) {
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const [item, setItem] = useState<ItemOption | null>(null)
  const [price, setPrice] = useState('0.00')
  const [discount, setDiscount] = useState('0')
  const [vatCodeId, setVatCodeId] = useState(defaultVatCodeId)
  const [itemName, setItemName] = useState('')
  const filter = useMemo(() => ({ search: term, pageSize: 20 }), [term])
  const itemsQuery = useQuery({ queryKey: [...itemOptionsQueryPrefix, 'series', filter], queryFn: () => itemApi.options(filter), enabled: term !== '' })
  const vatQuery = useQuery({ queryKey: validVatQueryKey(invoiceDate), queryFn: () => vatApi.listValid(invoiceDate) })
  const vatPercent = (vatQuery.data ?? []).find((code) => code.vatCodeId === vatCodeId)?.percentage ?? null

  const priceValue = parseDecimal(price)
  const discountValue = parseDecimal(discount)
  const priceError = priceValue === null || priceValue < 0 ? 'Bitte einen Preis ab 0 eingeben.' : undefined
  const discountError = discountValue === null || discountValue < 0 || discountValue > 100 ? 'Rabatt zwischen 0 und 100.' : undefined
  const canConfirm = item !== null && vatCodeId !== '' && priceError === undefined && discountError === undefined

  const submit = (event: FormEvent) => {
    event.preventDefault()
    if (item !== null && canConfirm) {
      onConfirm({ item, unitPrice: priceValue ?? 0, discountPercent: discountValue ?? 0, vatCodeId, itemName: item.isOverwritable ? itemName.trim() : '' })
    }
  }

  return (
    <Dialog title="Rechnung" size="md" onClose={onClose}>
      <form onSubmit={submit} noValidate className="flex flex-col gap-3.5">
        <SectionTitle level={3}>Neue Rechnungsposition erstellen</SectionTitle>
        <FormGrid className="grid-cols-[10rem_minmax(0,1fr)] items-start">
          <Label htmlFor="series-line-order">Auftr.-Nr.</Label>
          <TextInput id="series-line-order" className="w-40" readOnly value={orderNumberText} />

          <Label htmlFor="series-line-item" required>
            Artikel
          </Label>
          <Field>
            {item !== null ? (
              <div className="flex min-h-8 items-center gap-2">
                <span className="truncate">
                  {item.number} {item.name}
                </span>
                <Button size="sm" variant="ghost" onClick={() => setItem(null)}>
                  Ändern
                </Button>
              </div>
            ) : (
              <>
                <SearchInput
                  id="series-line-item"
                  type="text"
                  placeholder="Nummer oder Bezeichnung, Enter sucht"
                  value={text}
                  onChange={(event) => setText(event.target.value)}
                  onKeyDown={(event) => {
                    if (event.key === 'Enter') {
                      event.preventDefault()
                      setTerm(text.trim())
                    }
                  }}
                />
                {term !== '' && (
                  <ResultList className="mt-1">
                    {itemsQuery.isFetching && <ResultMessage>Sucht …</ResultMessage>}
                    {itemsQuery.error && <ResultMessage tone="error">{toApiError(itemsQuery.error).message}</ResultMessage>}
                    {!itemsQuery.isFetching && !itemsQuery.error && (itemsQuery.data?.items.length ?? 0) === 0 && <ResultMessage>Kein Artikel gefunden.</ResultMessage>}
                    {(itemsQuery.data?.items ?? []).map((option) => (
                      <ResultItem
                        key={option.id}
                        detail={option.number}
                        onClick={() => {
                          setItem(option)
                          setItemName('')
                          setTerm('')
                          setText('')
                        }}
                      >
                        {option.name}
                      </ResultItem>
                    ))}
                  </ResultList>
                )}
              </>
            )}
          </Field>

          <Label htmlFor="series-line-kind">Typ</Label>
          <TextInput id="series-line-kind" className="w-56" readOnly value={item === null ? '' : (itemKindText[item.groupTypeNumber] ?? '')} />

          <Label htmlFor="series-line-price">Preis</Label>
          <Field error={priceError}>
            <NumberInput id="series-line-price" className="w-32" invalid={priceError !== undefined} value={price} onChange={(event) => setPrice(event.target.value)} />
          </Field>

          <Label htmlFor="series-line-discount">Rabatt</Label>
          <Field error={discountError}>
            <NumberInput id="series-line-discount" className="w-32" invalid={discountError !== undefined} value={discount} onChange={(event) => setDiscount(event.target.value)} />
          </Field>

          <Label htmlFor="series-line-vat" required>
            MwSt.
          </Label>
          <div className="flex items-center gap-2">
            <Select id="series-line-vat" className="max-w-64" aria-required="true" value={vatCodeId} onChange={(event) => setVatCodeId(event.target.value)}>
              <option value="">(bitte wählen)</option>
              {(vatQuery.data ?? []).map((code) => (
                <option key={code.vatCodeId} value={code.vatCodeId}>
                  {code.name}
                </option>
              ))}
            </Select>
            <span className="tabular-nums text-ink-muted">{vatPercent === null ? '' : `${vatPercent.toFixed(2)} %`}</span>
          </div>

          <Label htmlFor="series-line-text">überschreibbarer Text</Label>
          <TextInput id="series-line-text" maxLength={500} disabled={item === null || !item.isOverwritable} value={itemName} onChange={(event) => setItemName(event.target.value)} />
        </FormGrid>
        <DialogActions>
          <Button onClick={onClose}>Abbrechen</Button>
          <Button type="submit" variant="primary" disabled={!canConfirm}>
            Ok
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
