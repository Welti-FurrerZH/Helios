import { keepPreviousData, type QueryClient, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useId, useMemo, useState } from 'react'
import {
  Banner,
  BannerAction,
  Button,
  Dialog,
  DialogActions,
  Field,
  FieldHint,
  FormGrid,
  Label,
  ListMessage,
  Pager,
  SearchInput,
  Select,
  Table,
  TableHead,
  Td,
  TextInput,
  Th,
  Tr,
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { todayIso } from '../../../lib/format'
import { type CustomerOption, customerApi, customerOptionQueryKey, customerOptionsQueryKey } from '../../customer/customers/customerApi'
import type { DepartmentOption } from '../../systemadmin/departments/departmentsApi'
import { type TypeLookupOptions, typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import type { UserOption } from '../../systemadmin/users/usersApi'
import { type DossierDraft, UserSelect } from './DossierHeaderForm'
import {
  type Dossier,
  dossierApi,
  dossierClosingQueryKey,
  dossierDetailQueryKey,
  dossierLimits,
  dossierListQueryKey,
  dossierQuotationApi,
  dossiersByQuotationQueryKey,
  defaultQuotationStatus,
  formatIsoDate,
  isNotFound,
  type QuotationDossierProposal,
  type QuotationOption,
  type QuotationOptionSearch,
  quotationInDossiersHint,
  quotationOptionsPageSize,
  quotationOptionsQueryKey,
  quotationStatusTypeKey,
  selectableQuotationStatuses,
} from './dossierApi'

// Dialoge der Maske «Dossier»: «Zuständigkeit ändern» (Original `dlgChangeResponsibility`),
// «Projekt schliessen» (Original `dlgCloseProject`) und «Offerte wählen» (Original
// `dlgSelectQuotation`, Paket V3-D). Die Dialoge der Auftragsliste stehen in `orders/OrderDialogs`;
// «Rechnung öffnen» und «Aufträge schliessen» folgen mit der Rechnung.

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

function ErrorBanner({ error, onReload }: { error: ApiError; onReload?: () => void }) {
  return (
    <Banner tone="error" role="alert" card>
      <p className="font-medium">{error.message}</p>
      {error.details.length > 1 && (
        <ul className="mt-1 list-inside list-disc text-xs">
          {error.details.map((detail) => (
            <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
          ))}
        </ul>
      )}
      {error.isConflict && onReload && <BannerAction onClick={onReload}>Aktuellen Stand laden</BannerAction>}
    </Banner>
  )
}

// ---------------------------------------------------------------------------------------------
// Zuständigkeit ändern
// ---------------------------------------------------------------------------------------------

export interface ResponsibilityDialogProps {
  dossier: Dossier
  users: readonly UserOption[]
  onClose: () => void
  /** Gespeichert; das Dossier ist neu zu laden. */
  onSaved: () => void
  /** Bei einem Konflikt: den aktuellen Stand des Dossiers laden. */
  onReload: () => void
}

/** Drei Zuständige neu setzen; nur der Administrator, nur nach dem Aktivieren, alle drei Pflicht (R-08, R-03). */
export function ResponsibilityDialog({ dossier, users, onClose, onSaved, onReload }: ResponsibilityDialogProps) {
  const queryClient = useQueryClient()
  const [responsibleUserId, setResponsible] = useState(dossier.responsibleUserId ?? '')
  const [consultantUserId, setConsultant] = useState(dossier.consultantUserId ?? '')
  const [salesUserId, setSales] = useState(dossier.salesUserId ?? '')
  const [missing, setMissing] = useState(false)
  const [error, setError] = useState<ApiError | null>(null)

  const save = useMutation({
    mutationFn: () => dossierApi.changeResponsibility(dossier.id, dossier.version, { responsibleUserId, consultantUserId, salesUserId }),
    onSuccess: async () => {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: dossierDetailQueryKey(dossier.id) }),
        queryClient.invalidateQueries({ queryKey: dossierListQueryKey }),
      ])
      onSaved()
    },
    onError: (failure) => setError(toApiError(failure)),
  })
  const busy = save.isPending

  const onOk = () => {
    if (responsibleUserId === '' || consultantUserId === '' || salesUserId === '') {
      setMissing(true)
      return
    }
    setMissing(false)
    setError(null)
    save.mutate()
  }

  return (
    <Dialog title="Zuständigkeit ändern" dismissible={!busy} onClose={onClose} size="md">
      <form
        noValidate
        className="flex flex-col gap-3.5"
        onSubmit={(event) => {
          event.preventDefault()
          onOk()
        }}
      >
        {error && (
          <ErrorBanner
            error={error}
            onReload={() => {
              onReload()
              onClose()
            }}
          />
        )}
        <FormGrid className="grid-cols-[9.5rem_minmax(0,1fr)]">
          <Label htmlFor="dossier-resp-responsible" required>
            Sachbearbeiter
          </Label>
          <Field error={missing && responsibleUserId === '' ? 'Bitte den Sachbearbeiter wählen.' : error?.messageFor('ResponsibleUserId')}>
            <UserSelect
              id="dossier-resp-responsible"
              role="responsible"
              users={users}
              disabled={busy}
              invalid={missing && responsibleUserId === ''}
              value={responsibleUserId}
              onChange={setResponsible}
            />
          </Field>
          <Label htmlFor="dossier-resp-consultant" required>
            Berater/Vermittler
          </Label>
          <Field error={missing && consultantUserId === '' ? 'Bitte den Berater/Vermittler wählen.' : error?.messageFor('ConsultantUserId')}>
            <UserSelect
              id="dossier-resp-consultant"
              role="consultant"
              users={users}
              disabled={busy}
              invalid={missing && consultantUserId === ''}
              value={consultantUserId}
              onChange={setConsultant}
            />
          </Field>
          <Label htmlFor="dossier-resp-sales" required>
            Verkäufer
          </Label>
          <Field error={missing && salesUserId === '' ? 'Bitte den Verkäufer wählen.' : error?.messageFor('SalesUserId')}>
            <UserSelect
              id="dossier-resp-sales"
              role="sales"
              users={users}
              disabled={busy}
              invalid={missing && salesUserId === ''}
              value={salesUserId}
              onChange={setSales}
            />
          </Field>
        </FormGrid>
        <DialogActions>
          <Button onClick={onClose} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={busy}>
            {busy ? 'Speichert …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}

// ---------------------------------------------------------------------------------------------
// Abschlussdatum («Projekt schliessen»)
// ---------------------------------------------------------------------------------------------

export interface ClosingDialogProps {
  dossier: Dossier
  onClose: () => void
  onSaved: () => void
  onReload: () => void
}

/**
 * Abschlussdatum setzen, ändern oder entfernen (R-26 bis R-29). Die Prüfung macht der Server
 * (A-Dos-07); der Dialog zeigt vorher das früheste Datum und ein offenes Mietartikelkonto.
 * Ein leeres Datum öffnet das Dossier wieder.
 */
export function ClosingDialog({ dossier, onClose, onSaved, onReload }: ClosingDialogProps) {
  const queryClient = useQueryClient()
  const [date, setDate] = useState(dossier.closingDate ?? todayIso())
  const [checkError, setCheckError] = useState<string | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const closing = useQuery({
    queryKey: dossierClosingQueryKey(dossier.id),
    queryFn: () => dossierApi.closing(dossier.id),
    // Fehlt die Route noch (Paket 4), hilft auch ein zweiter Versuch nicht.
    retry: (count, failure) => !isNotFound(failure) && count < 2,
  })
  const facts = closing.data
  const hasClosingDate = (facts?.closingDate ?? dossier.closingDate) !== null
  const allowed = facts !== undefined && (hasClosingDate ? facts.canChange : facts.canSet)

  const save = useMutation({
    mutationFn: (next: string | null) => dossierApi.setClosingDate(dossier.id, facts?.version ?? dossier.version, next),
    onSuccess: async () => {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: dossierDetailQueryKey(dossier.id) }),
        queryClient.invalidateQueries({ queryKey: dossierClosingQueryKey(dossier.id) }),
        queryClient.invalidateQueries({ queryKey: dossierListQueryKey }),
      ])
      onSaved()
    },
    onError: (failure) => setError(toApiError(failure)),
  })
  const busy = save.isPending

  const onOk = () => {
    if (facts === undefined || !allowed) {
      return
    }
    const next = date === '' ? null : date
    if (next === dossier.closingDate) {
      onClose()
      return
    }
    if (next === null && !hasClosingDate) {
      setCheckError('Bitte ein Abschlussdatum eingeben.')
      return
    }
    // Dieselbe Prüfung wie auf dem Server (R-27, R-28), damit der Benutzer die Meldung des Originals sieht.
    if (next !== null && facts.hasOpenRentItems) {
      setCheckError('Das Dossier kann aktuell nicht geschlossen werden: Offenes Mietartikelkonto.')
      return
    }
    if (next !== null && facts.earliestClosingDate !== null && next < facts.earliestClosingDate) {
      setCheckError(
        `Das Dossier kann aktuell nicht auf dieses Datum geschlossen werden. Mögliche Gründe sind offene Bestellungen und offene Rechnungen. Frühestes Abschlussdatum ist: ${formatIsoDate(facts.earliestClosingDate)}.`,
      )
      return
    }
    setCheckError(null)
    setError(null)
    save.mutate(next)
  }

  return (
    <Dialog title="Projekt schliessen" dismissible={!busy} onClose={onClose} size="md">
      <form
        noValidate
        className="flex flex-col gap-3.5"
        onSubmit={(event) => {
          event.preventDefault()
          onOk()
        }}
      >
        {error && (
          <ErrorBanner
            error={error}
            onReload={() => {
              onReload()
              onClose()
            }}
          />
        )}
        {closing.isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {closing.error && isNotFound(closing.error) && (
          <Banner tone="info" role="status" card>
            <p className="font-medium">Das Abschliessen folgt.</p>
            <p className="text-xs">Die Prüfung des Abschlussdatums ist noch nicht angeschlossen.</p>
          </Banner>
        )}
        {closing.error && !isNotFound(closing.error) && (
          <Banner tone="error" role="alert" card action={<BannerAction onClick={() => void closing.refetch()}>Erneut laden</BannerAction>}>
            <p className="font-medium">Die Abschlussprüfung konnte nicht geladen werden: {(closing.error as Error).message}</p>
          </Banner>
        )}
        {facts?.hasOpenRentItems && (
          <Banner tone="warning" role="status" card>
            <p className="font-medium">Offenes Mietartikelkonto</p>
            <p className="text-xs">Solange ein Mietartikel offen ist, lässt sich das Dossier nicht schliessen.</p>
          </Banner>
        )}
        {facts !== undefined && !facts.factsComplete && (
          <Banner tone="neutral" role="status" card>
            <p className="text-xs">Aufträge, Rechnungen und Mietkonto sind noch nicht angeschlossen: Abschliessen lässt sich nur ein Dossier ohne Aufträge.</p>
          </Banner>
        )}
        {facts !== undefined && !allowed && (
          <Banner tone="warning" role="status" card>
            <p className="font-medium">
              {hasClosingDate ? 'Sie dürfen das bestehende Abschlussdatum nicht ändern.' : 'Sie dürfen kein Abschlussdatum setzen.'}
            </p>
          </Banner>
        )}
        <FormGrid className="grid-cols-[9.5rem_minmax(0,1fr)] items-center">
          <Label htmlFor="dossier-closing-choice">Abschlussdatum</Label>
          <Field error={checkError ?? error?.messageFor('ClosingDate')}>
            <TextInput
              id="dossier-closing-choice"
              type="date"
              className="w-44"
              autoFocus
              invalid={checkError !== null}
              disabled={busy || !allowed}
              value={date}
              onChange={(event) => {
                setDate(event.target.value)
                setCheckError(null)
              }}
            />
          </Field>
        </FormGrid>
        {facts?.earliestClosingDate && <FieldHint className="mt-0">Frühestes Abschlussdatum: {formatIsoDate(facts.earliestClosingDate)}</FieldHint>}
        {hasClosingDate && allowed && <FieldHint className="mt-0">Ein leeres Datum öffnet das Dossier wieder.</FieldHint>}
        <DialogActions>
          <Button onClick={onClose} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={busy || !allowed}>
            {busy ? 'Speichert …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}

// ---------------------------------------------------------------------------------------------
// Offerte wählen (Original `dlgSelectQuotation`, `Project.resolved.xml:995-1072`; R-05, Vertrag 2.8, 2.9)
// ---------------------------------------------------------------------------------------------

/** Was die Wahl einer Offerte am Entwurf ändert (R-05) und ob andere Dossiers sie schon führen (Vertrag 2.9). */
export interface QuotationChoice {
  patch: Partial<DossierDraft>
  /** «Die Offerte steht bereits in Dossier …»; `null`, wenn kein Dossier sie führt. */
  hint: string | null
}

const statusLookupOptions: TypeLookupOptions = { order: 'Number' }

/**
 * Kunde des Vorschlags (R-05): der Kunde der Offerte; fehlt er, der Kunde zur Rechnungsadresse der
 * Offerte; fehlt auch der, der Kunde zur Adresse der Offerte (Vertrag 2.8). `null`, wenn keiner passt.
 */
async function customerOfProposal(queryClient: QueryClient, proposal: QuotationDossierProposal): Promise<CustomerOption | null> {
  const customerId = proposal.customerId
  if (customerId !== null) {
    try {
      return await queryClient.fetchQuery({ queryKey: customerOptionQueryKey(customerId), queryFn: () => customerApi.option(customerId) })
    } catch (failure) {
      // Ein gelöschter Kunde der Offerte zählt wie keiner: Dann gilt die Adresse.
      if (!isNotFound(failure)) {
        throw failure
      }
    }
  }
  for (const addressId of [proposal.invoiceAddressId, proposal.addressId]) {
    if (addressId === null) {
      continue
    }
    const search = { addressId, pageSize: 1 }
    const found = await queryClient.fetchQuery({ queryKey: customerOptionsQueryKey(search), queryFn: () => customerApi.options(search) })
    const first = found.items[0]
    if (first !== undefined) {
      return first
    }
  }
  return null
}

/**
 * Liest Vorschlag, Kunde und Dossiers der Offerte und bildet daraus die Änderung am Entwurf (R-05):
 * Bereich und Sparte, Kunde, Titel als Bezeichnung (auf 40 Zeichen gekürzt), die drei Zuständigen,
 * die Offerte und als Bestelldatum das Datum ihrer ersten Etappe. Was der Vorschlag nicht trägt,
 * bleibt, wie es im Entwurf steht. Für den Dialog und für «Dossier anlegen» aus der Offerte.
 */
export async function loadQuotationChoice(queryClient: QueryClient, quotationId: string): Promise<QuotationChoice> {
  const [proposal, dossiers] = await Promise.all([
    dossierQuotationApi.proposal(quotationId),
    queryClient.fetchQuery({ queryKey: dossiersByQuotationQueryKey(quotationId), queryFn: () => dossierQuotationApi.dossiersOf(quotationId), staleTime: 0 }),
  ])
  const customer = await customerOfProposal(queryClient, proposal)

  const patch: Partial<DossierDraft> = {
    departmentId: proposal.departmentId,
    quotationId: proposal.offerId,
    quotationNumber: proposal.number,
  }
  if (proposal.branchId !== null) {
    patch.branchId = proposal.branchId
  }
  const title = proposal.title.trim().slice(0, dossierLimits.name).trim()
  if (title !== '') {
    patch.name1 = title
  }
  if (proposal.firstStageDate !== null && proposal.firstStageDate !== '') {
    patch.orderDate = proposal.firstStageDate.slice(0, 10)
  }
  const responsibles = proposal.responsibles
  if (responsibles?.responsibleUserId) {
    patch.responsibleUserId = responsibles.responsibleUserId
  }
  if (responsibles?.consultantUserId) {
    patch.consultantUserId = responsibles.consultantUserId
  }
  if (responsibles?.salesUserId) {
    patch.salesUserId = responsibles.salesUserId
  }
  if (customer !== null) {
    patch.customerId = customer.id
    patch.customerName = customer.name
    patch.customerNumber = customer.number
  }
  return { patch, hint: quotationInDossiersHint(dossiers) }
}

export interface QuotationSelectDialogProps {
  /** Bereich des Entwurfs: Offerten nur aus diesem Bereich (im Original ein verstecktes Feld). */
  departmentId: string
  /** Sparte des Entwurfs: Vorgabe der Suche. */
  branchId: string
  departments: readonly DepartmentOption[]
  onClose: () => void
  /** Die Offerte ist gewählt; der Aufrufer übernimmt die Änderung in den Entwurf. */
  onSelected: (choice: QuotationChoice) => void
}

/**
 * «Offerte wählen» (nur vor dem Aktivieren, R-05): Sparte und Status wie im Original, dazu eine
 * Suche über Nummer, Titel und Namen, die der Server ausführt; Treffer mit Offertennr., Offertendatum
 * und Kunde, nach Datum absteigend und seitenweise. Ein Klick wählt die Zeile, ein Doppelklick oder
 * «Ok» übernimmt sie. Führt ein anderes Dossier die gewählte Offerte schon, steht das als Hinweis da;
 * wählbar bleibt sie (Vertrag 2.9).
 */
export function QuotationSelectDialog({ departmentId, branchId, departments, onClose, onSelected }: QuotationSelectDialogProps) {
  const queryClient = useQueryClient()
  const branchFieldId = useId()
  const statusFieldId = useId()
  const searchFieldId = useId()
  const initial = useMemo(() => ({ branchId, statusNumber: defaultQuotationStatus, search: '' }), [branchId])
  const [criteria, setCriteria] = useState(initial)
  const [text, setText] = useState('')
  const [page, setPage] = useState(1)
  const [chosen, setChosen] = useState<QuotationOption | null>(null)
  const [error, setError] = useState<ApiError | null>(null)

  const department = departments.find((entry) => entry.id === departmentId)
  const branches = (department?.branches ?? []).filter((entry) => !entry.isDeleted || entry.id === criteria.branchId)

  const statusQuery = useQuery({
    queryKey: typeLookupQueryKey(quotationStatusTypeKey, statusLookupOptions),
    queryFn: () => typesApi.lookup(quotationStatusTypeKey, statusLookupOptions),
    staleTime: 5 * 60_000,
  })
  const statusName = (number: number): string => statusQuery.data?.find((entry) => entry.number === number)?.name ?? `Status ${number}`

  const search = useMemo(
    (): QuotationOptionSearch => ({
      search: criteria.search === '' ? undefined : criteria.search,
      statusNumber: criteria.statusNumber,
      departmentId: departmentId === '' ? undefined : departmentId,
      branchId: criteria.branchId === '' ? undefined : criteria.branchId,
      page,
      pageSize: quotationOptionsPageSize,
    }),
    [criteria, departmentId, page],
  )
  const list = useQuery({
    queryKey: quotationOptionsQueryKey(search),
    queryFn: () => dossierQuotationApi.options(search),
    // Beim Blättern bleibt die bisherige Seite stehen, bis die nächste da ist.
    placeholderData: keepPreviousData,
  })
  const rows = list.data?.items ?? []
  const totalPages = Math.max(1, list.data?.totalPages ?? 1)

  // Hinweis nach Vertrag 2.9 zur gewählten Zeile.
  const chosenId = chosen?.id ?? ''
  const inDossiers = useQuery({
    queryKey: dossiersByQuotationQueryKey(chosenId),
    queryFn: () => dossierQuotationApi.dossiersOf(chosenId),
    enabled: chosenId !== '',
  })
  const hint = chosenId !== '' && inDossiers.data !== undefined ? quotationInDossiersHint(inDossiers.data) : null

  const take = useMutation({
    mutationFn: (quotationId: string) => loadQuotationChoice(queryClient, quotationId),
    onSuccess: onSelected,
    onError: (failure) => setError(toApiError(failure)),
  })
  const busy = take.isPending

  const apply = (patch: Partial<typeof initial>) => {
    setCriteria((current) => ({ ...current, ...patch }))
    setPage(1)
    setChosen(null)
  }

  const reset = () => {
    setCriteria(initial)
    setText('')
    setPage(1)
    setChosen(null)
    setError(null)
  }

  const takeOver = (row: QuotationOption) => {
    if (busy) {
      return
    }
    setError(null)
    take.mutate(row.id)
  }

  return (
    <Dialog title="Offerte wählen" dismissible={!busy} onClose={onClose} size="md">
      <form
        noValidate
        className="flex flex-col gap-3.5"
        onSubmit={(event) => {
          event.preventDefault()
          if (chosen !== null) {
            takeOver(chosen)
          }
        }}
      >
        {error && <ErrorBanner error={error} />}
        <FormGrid className="grid-cols-[6rem_minmax(0,1fr)] items-center">
          <Label htmlFor={branchFieldId}>Sparte</Label>
          <Select id={branchFieldId} disabled={busy} value={criteria.branchId} onChange={(event) => apply({ branchId: event.target.value })}>
            <option value="">(alle Sparten)</option>
            {branches.map((entry) => (
              <option key={entry.id} value={entry.id}>
                {entry.isDeleted ? `${entry.name} (gelöscht)` : entry.name}
              </option>
            ))}
          </Select>
          <Label htmlFor={statusFieldId}>Status</Label>
          <Select
            id={statusFieldId}
            disabled={busy}
            value={String(criteria.statusNumber)}
            onChange={(event) => apply({ statusNumber: Number(event.target.value) })}
          >
            {selectableQuotationStatuses.map((number) => (
              <option key={number} value={number}>
                {statusName(number)}
              </option>
            ))}
          </Select>
        </FormGrid>

        <div className="flex min-w-0 gap-2">
          <SearchInput
            id={searchFieldId}
            type="search"
            aria-label="Suche nach Offertennr., Titel oder Name"
            placeholder="Offertennr., Titel oder Name"
            disabled={busy}
            value={text}
            onChange={(event) => setText(event.target.value)}
            onKeyDown={(event) => {
              if (event.key === 'Enter') {
                event.preventDefault()
                apply({ search: text.trim() })
              }
            }}
          />
          <Button icon="search" disabled={busy} onClick={() => apply({ search: text.trim() })}>
            Suchen
          </Button>
        </div>

        {list.error && (
          <Banner tone="error" role="alert" card action={<BannerAction onClick={() => void list.refetch()}>Erneut laden</BannerAction>}>
            <p className="font-medium">Die Offerten konnten nicht geladen werden: {(list.error as Error).message}</p>
          </Banner>
        )}

        <div className="max-h-72 min-h-32 overflow-auto rounded-md border border-line">
          <Table dense singleLine aria-label="Offerten">
            <TableHead>
              <tr>
                <Th className="w-32">Offertennr.</Th>
                <Th className="w-28">Offertendatum</Th>
                <Th>Kunde</Th>
              </tr>
            </TableHead>
            <tbody>
              {rows.map((row) => {
                const isChosen = row.id === chosenId
                return (
                  <Tr
                    key={row.id}
                    selected={isChosen}
                    focusable
                    aria-selected={isChosen}
                    title={row.title === '' ? undefined : row.title}
                    onClick={() => setChosen(row)}
                    onDoubleClick={() => {
                      setChosen(row)
                      takeOver(row)
                    }}
                  >
                    <Td className="tabular-nums">
                      {row.number}
                      {row.editionNumber > 1 && <span className="ml-1 text-xs text-ink-subtle">V{row.editionNumber}</span>}
                    </Td>
                    <Td className="tabular-nums">{formatIsoDate(row.offerDate)}</Td>
                    <Td>{row.addresseeName || <span className="text-ink-subtle">(ohne Kunde)</span>}</Td>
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
          {!list.isLoading && !list.error && rows.length === 0 && <ListMessage dense>Keine Offerte gefunden.</ListMessage>}
        </div>

        <div className="flex items-center gap-2">
          <span className="text-xs text-ink-muted tabular-nums">{list.data?.totalCount ?? 0} Offerten</span>
          <Pager
            className="ml-auto"
            page={page}
            totalPages={totalPages}
            busy={list.isFetching || busy}
            onPrevious={() => setPage((current) => Math.max(1, current - 1))}
            onNext={() => setPage((current) => Math.min(totalPages, current + 1))}
          />
        </div>

        {hint !== null && (
          <Banner tone="warning" role="status" card>
            <p className="font-medium">{hint}</p>
            <p className="text-xs">Sie lässt sich trotzdem für dieses Dossier wählen.</p>
          </Banner>
        )}

        <DialogActions>
          <Button onClick={onClose} disabled={busy}>
            Abbrechen
          </Button>
          <Button icon="undo" onClick={reset} disabled={busy}>
            Zurücksetzen
          </Button>
          <Button type="submit" variant="primary" disabled={busy || chosen === null}>
            {busy ? 'Übernimmt …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
