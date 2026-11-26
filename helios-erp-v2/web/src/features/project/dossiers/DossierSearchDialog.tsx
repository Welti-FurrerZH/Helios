import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { type ReactNode, useEffect, useMemo, useRef, useState } from 'react'
import {
  Badge,
  Banner,
  Bar,
  Button,
  Card,
  CellButton,
  Checkbox,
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
import type { BadgeTone } from '../../../components/ui'
import { customerApi, customerOptionsQueryKey } from '../../customer/customers/customerApi'
import type { DepartmentOption } from '../../systemadmin/departments/departmentsApi'
import { typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import type { UserOption } from '../../systemadmin/users/usersApi'
import { UserSelect } from './DossierHeaderForm'
import {
  dossierApi,
  type DossierCapabilities,
  type DossierListItem,
  dossierListQueryKey,
  dossierPageSize,
  type DossierRelatedCriteria,
  type DossierSearchParams,
  type DossierState,
  dossierStates,
  formatDossierNumber,
  stateShortText,
  userLabel,
} from './dossierApi'

// Dialog «Dossier» der Suche (Original `dlgSearch`, F3; `Project.resolved.xml:864-994`). Kriterien in
// der Anordnung des Originals: links Bereich bis «nur offene Dossiers anzeigen», rechts die
// Zuständigen und die Angaben der Aufträge, darunter die Kunden. Die Maske selbst führt wie das
// Original keine Liste: «Suchen» zeigt die Treffer im Dialog (gesucht und geblättert wird auf dem
// Server, A-Dos-11); Doppelklick, Enter oder «Ok» öffnet das Dossier. Angaben zu Auftrag und Rechnung
// erscheinen erst, wenn der Auftrag sie durchsuchen kann (`capabilities.relatedSearch`);
// «Abgangs-/Ankunftshafen» entfällt (D-Dos-14).

/** Kriterien, wie der Dialog sie bearbeitet (Texte, damit Eingaben erhalten bleiben). */
export interface DossierCriteria {
  departmentId: string
  branchId: string
  numberFrom: string
  numberTo: string
  /** «Dossier-Bezeichnung». */
  name: string
  /** Text der Suchzeile: Dossier-Nr. in jeder Schreibweise, Bezeichnung oder Kunde (Server: `search`). */
  quickText: string
  customers: { id: string; name: string }[]
  responsibleUserId: string
  consultantUserId: string
  isActive: boolean
  onlyOpen: boolean
  orderNumberFrom: string
  orderNumberTo: string
  invoiceNumberFrom: string
  invoiceNumberTo: string
  orderTitle: string
  taskDateFrom: string
  taskDateTo: string
  customerReference: string
  volume: string
  /** Verkehrsträger als Nummer eines Werts des Typs 1240; 0 = alle. */
  carrierType: number
  etsCity: string
  etaCity: string
  loadingCity: string
  unloadingCity: string
}

/** Typ «Verkehrsträger» in der Maske «Typen». */
const carrierTypeKey = 1240

/** Vorgaben wie im Original: «Aktiv» und «nur offene Dossiers anzeigen» angekreuzt, Bereich des Benutzers. */
export const defaultDossierCriteria = (departmentId: string): DossierCriteria => ({
  departmentId,
  branchId: '',
  numberFrom: '',
  numberTo: '',
  name: '',
  quickText: '',
  customers: [],
  responsibleUserId: '',
  consultantUserId: '',
  isActive: true,
  onlyOpen: true,
  orderNumberFrom: '',
  orderNumberTo: '',
  invoiceNumberFrom: '',
  invoiceNumberTo: '',
  orderTitle: '',
  taskDateFrom: '',
  taskDateTo: '',
  customerReference: '',
  volume: '',
  carrierType: 0,
  etsCity: '',
  etaCity: '',
  loadingCity: '',
  unloadingCity: '',
})

const wholeNumber = (text: string): number | undefined => {
  const trimmed = text.trim()
  return /^\d{1,15}$/.test(trimmed) ? Number(trimmed) : undefined
}

const decimalNumber = (text: string): number | undefined => {
  const trimmed = text.trim().replace(',', '.')
  return /^\d{1,9}(\.\d{1,3})?$/.test(trimmed) ? Number(trimmed) : undefined
}

/** Meldet die erste ungültige Zahl; `null` = alles in Ordnung. */
export function checkDossierCriteria(criteria: DossierCriteria): string | null {
  const numbers: [string, string][] = [
    [criteria.numberFrom, 'Dossier-Nr.'],
    [criteria.numberTo, 'Dossier-Nr.'],
    [criteria.orderNumberFrom, 'Auftr.-Nr.'],
    [criteria.orderNumberTo, 'Auftr.-Nr.'],
    [criteria.invoiceNumberFrom, 'Re.-Nr.'],
    [criteria.invoiceNumberTo, 'Re.-Nr.'],
  ]
  for (const [text, label] of numbers) {
    if (text.trim() !== '' && wholeNumber(text) === undefined) {
      return `${label}: Bitte eine ganze Zahl eingeben.`
    }
  }
  if (criteria.volume.trim() !== '' && decimalNumber(criteria.volume) === undefined) {
    return 'Volumen: Bitte eine Zahl eingeben.'
  }
  return null
}

const textOrUndefined = (text: string): string | undefined => (text.trim() === '' ? undefined : text.trim())

/** Kriterien für die Anfrage; Angaben zu Auftrag und Rechnung nur, wenn der Server sie annimmt. */
export function dossierSearchParamsOf(criteria: DossierCriteria, page: number, capabilities: DossierCapabilities): DossierSearchParams {
  let related: DossierRelatedCriteria | undefined
  if (capabilities.relatedSearch) {
    const candidate: DossierRelatedCriteria = {
      orderNumberFrom: wholeNumber(criteria.orderNumberFrom),
      orderNumberTo: wholeNumber(criteria.orderNumberTo),
      invoiceNumberFrom: capabilities.invoices ? wholeNumber(criteria.invoiceNumberFrom) : undefined,
      invoiceNumberTo: capabilities.invoices ? wholeNumber(criteria.invoiceNumberTo) : undefined,
      orderTitle: textOrUndefined(criteria.orderTitle),
      taskDateFrom: textOrUndefined(criteria.taskDateFrom),
      taskDateTo: textOrUndefined(criteria.taskDateTo),
      customerReference: textOrUndefined(criteria.customerReference),
      volumeM3: decimalNumber(criteria.volume),
      carrierType: criteria.carrierType > 0 ? criteria.carrierType : undefined,
      etsCity: textOrUndefined(criteria.etsCity),
      etaCity: textOrUndefined(criteria.etaCity),
      loadingCity: textOrUndefined(criteria.loadingCity),
      unloadingCity: textOrUndefined(criteria.unloadingCity),
    }
    related = Object.values(candidate).some((value) => value !== undefined) ? candidate : undefined
  }
  return {
    departmentId: textOrUndefined(criteria.departmentId),
    branchId: textOrUndefined(criteria.branchId),
    numberFrom: wholeNumber(criteria.numberFrom),
    numberTo: wholeNumber(criteria.numberTo),
    name: textOrUndefined(criteria.name),
    search: textOrUndefined(criteria.quickText),
    customerIds: criteria.customers.map((customer) => customer.id),
    responsibleUserId: textOrUndefined(criteria.responsibleUserId),
    consultantUserId: textOrUndefined(criteria.consultantUserId),
    isActive: criteria.isActive,
    onlyOpen: criteria.onlyOpen,
    related,
    page,
    pageSize: dossierPageSize,
  }
}

/**
 * Ein Treffer, den der Benutzer öffnet: mit der Suche, aus der er stammt, und seiner Stelle darin.
 * Damit blättert die Werkzeugleiste der Maske durch die Treffer der letzten Suche.
 */
export interface DossierHit {
  id: string
  criteria: DossierCriteria
  /** Stelle unter allen Treffern der Suche, ab 0. */
  index: number
  /** Anzahl aller Treffer der Suche. */
  total: number
}

/** Abfrage einer Seite der Treffer; derselbe Schlüssel in Schnellsuche, Dialog und beim Blättern. */
export const dossierHitsQuery = (params: DossierSearchParams) => ({
  queryKey: [...dossierListQueryKey, params] as const,
  queryFn: () => dossierApi.search(params),
})

/**
 * Suchzeile: Der Text sucht auf dem Server die Dossier-Nr. in jeder Schreibweise («226.11.03.002»,
 * «2261103002», auch nur der Anfang wie «226.» oder «22611»), die Bezeichnung und den Kundennamen;
 * die übrigen Kriterien bleiben.
 */
export function withQuickText(criteria: DossierCriteria, text: string): DossierCriteria {
  return { ...criteria, quickText: text.trim() }
}

/** Farbe der Marke «Zustand» in den Trefferlisten. */
export const dossierStateTones: Record<DossierState, BadgeTone> = {
  [dossierStates.open]: 'success',
  [dossierStates.closingScheduled]: 'warning',
  [dossierStates.closed]: 'neutral',
  [dossierStates.inactive]: 'neutral',
}

export interface DossierSearchDialogProps {
  criteria: DossierCriteria
  /** Vorgaben für «Zurücksetzen». */
  defaults: DossierCriteria
  departments: readonly DepartmentOption[]
  users: readonly UserOption[]
  /** Nur der Administrator sucht in anderen Bereichen; sonst ist der Bereich fest (der Server setzt ihn ebenso). */
  isAdministrator: boolean
  capabilities: DossierCapabilities
  onClose: () => void
  /** «Suchen»: Die Maske merkt sich die Kriterien (Suchzeile, nächstes Öffnen); die Treffer zeigt der Dialog. */
  onSearch: (criteria: DossierCriteria) => void
  /** Doppelklick, Enter oder «Ok» auf einem Treffer. `false`: Die Maske hat das Dossier nicht gewechselt (Rückfrage abgelehnt). */
  onOpen: (hit: DossierHit) => boolean
}

export function DossierSearchDialog({ criteria, defaults, departments, users, isAdministrator, capabilities, onClose, onSearch, onOpen }: DossierSearchDialogProps) {
  const [draft, setDraft] = useState<DossierCriteria>(criteria)
  const [problem, setProblem] = useState<string | null>(null)
  // Kriterien der laufenden Suche: Solange sie gesetzt sind, zeigt der Dialog die Treffer statt der Kriterien.
  const [applied, setApplied] = useState<DossierCriteria | null>(null)
  const related = capabilities.relatedSearch
  const carrierQuery = useQuery({
    queryKey: typeLookupQueryKey(carrierTypeKey),
    queryFn: () => typesApi.lookup(carrierTypeKey),
    enabled: related,
  })

  const set = <K extends keyof DossierCriteria>(key: K, value: DossierCriteria[K]) => setDraft((current) => ({ ...current, [key]: value }))
  const department = departments.find((entry) => entry.id === draft.departmentId)
  const branches = (department?.branches ?? []).filter((entry) => !entry.isDeleted || entry.id === draft.branchId)

  const submit = () => {
    const failure = checkDossierCriteria(draft)
    setProblem(failure)
    if (failure === null) {
      onSearch(draft)
      setApplied(draft)
    }
  }

  /** Eine Zeile mit zwei Paaren aus Beschriftung und Feld, wie im Raster des Originals. */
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

  const range = (idFrom: string, label: string, from: string, to: string, onFrom: (value: string) => void, onTo: (value: string) => void) => (
    <>
      <Label htmlFor={idFrom}>{label}</Label>
      <div className="flex items-center gap-1.5">
        <NumberInput id={idFrom} inputMode="numeric" className="min-w-0 flex-1" value={from} onChange={(event) => onFrom(event.target.value)} />
        <span aria-hidden="true" className="text-ink-subtle">
          ..
        </span>
        <NumberInput aria-label={`${label} bis`} inputMode="numeric" className="min-w-0 flex-1" value={to} onChange={(event) => onTo(event.target.value)} />
      </div>
    </>
  )

  if (applied !== null) {
    return (
      <Dialog title="Dossier" onClose={onClose} size="xl">
        <DossierHitList criteria={applied} capabilities={capabilities} users={users} onBack={() => setApplied(null)} onClose={onClose} onOpen={onOpen} />
      </Dialog>
    )
  }

  return (
    <Dialog title="Dossier" onClose={onClose} size="lg">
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
        <FormGrid className="grid-cols-[8.5rem_minmax(0,1fr)_8.5rem_minmax(0,1fr)] items-center">
          {row(
            <>
              <Label htmlFor="dossier-search-department">Bereich</Label>
              <Select
                id="dossier-search-department"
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
            <>
              <Label htmlFor="dossier-search-responsible">Sachbearbeiter</Label>
              <UserSelect
                id="dossier-search-responsible"
                role="responsible"
                users={users}
                required={false}
                emptyLabel="(alle)"
                value={draft.responsibleUserId}
                onChange={(value) => set('responsibleUserId', value)}
              />
            </>,
          )}
          {row(
            <>
              <Label htmlFor="dossier-search-branch">Sparte</Label>
              <Select id="dossier-search-branch" disabled={department === undefined} value={draft.branchId} onChange={(event) => set('branchId', event.target.value)}>
                <option value="">(alle Sparten)</option>
                {branches.map((entry) => (
                  <option key={entry.id} value={entry.id}>
                    {entry.name}
                  </option>
                ))}
              </Select>
            </>,
            <>
              <Label htmlFor="dossier-search-consultant">Berater/Vermittler</Label>
              <UserSelect
                id="dossier-search-consultant"
                role="consultant"
                users={users}
                required={false}
                emptyLabel="(alle)"
                value={draft.consultantUserId}
                onChange={(value) => set('consultantUserId', value)}
              />
            </>,
          )}
          {row(
            range(
              'dossier-search-number',
              'Dossier-Nr.',
              draft.numberFrom,
              draft.numberTo,
              (value) => set('numberFrom', value),
              (value) => set('numberTo', value),
            ),
            related ? (
              <>
                <Label htmlFor="dossier-search-reference">Referenz</Label>
                <TextInput id="dossier-search-reference" value={draft.customerReference} onChange={(event) => set('customerReference', event.target.value)} />
              </>
            ) : null,
          )}
          {related &&
            row(
              range(
                'dossier-search-order',
                'Auftr.-Nr.',
                draft.orderNumberFrom,
                draft.orderNumberTo,
                (value) => set('orderNumberFrom', value),
                (value) => set('orderNumberTo', value),
              ),
              <>
                <Label htmlFor="dossier-search-volume">Volumen</Label>
                <NumberInput id="dossier-search-volume" className="w-32" value={draft.volume} onChange={(event) => set('volume', event.target.value)} />
              </>,
            )}
          {related &&
            row(
              capabilities.invoices
                ? range(
                    'dossier-search-invoice',
                    'Re.-Nr.',
                    draft.invoiceNumberFrom,
                    draft.invoiceNumberTo,
                    (value) => set('invoiceNumberFrom', value),
                    (value) => set('invoiceNumberTo', value),
                  )
                : null,
              <>
                <Label htmlFor="dossier-search-carrier">Verkehrsträger</Label>
                <Select id="dossier-search-carrier" value={String(draft.carrierType)} onChange={(event) => set('carrierType', Number(event.target.value))}>
                  <option value="0">(alle)</option>
                  {(carrierQuery.data ?? [])
                    .filter((entry) => !entry.isDeleted)
                    .map((entry) => (
                      <option key={entry.id} value={String(entry.number)}>
                        {entry.name}
                      </option>
                    ))}
                </Select>
              </>,
            )}
          {row(
            <>
              <Label htmlFor="dossier-search-name">Dossier-Bezeichnung</Label>
              <TextInput id="dossier-search-name" autoFocus value={draft.name} onChange={(event) => set('name', event.target.value)} />
            </>,
            related ? (
              <>
                <Label htmlFor="dossier-search-ets">ETS/ETA Ort</Label>
                <div className="flex items-center gap-1.5">
                  <TextInput id="dossier-search-ets" className="min-w-0 flex-1" value={draft.etsCity} onChange={(event) => set('etsCity', event.target.value)} />
                  <span aria-hidden="true" className="text-ink-subtle">
                    /
                  </span>
                  <TextInput aria-label="ETA Ort" className="min-w-0 flex-1" value={draft.etaCity} onChange={(event) => set('etaCity', event.target.value)} />
                </div>
              </>
            ) : null,
          )}
          {related &&
            row(
              <>
                <Label htmlFor="dossier-search-order-title">Auftragstitel</Label>
                <TextInput id="dossier-search-order-title" value={draft.orderTitle} onChange={(event) => set('orderTitle', event.target.value)} />
              </>,
              null,
            )}
          {related &&
            row(
              <>
                <Label htmlFor="dossier-search-task-from">Ausführungsdatum</Label>
                <div className="flex items-center gap-1.5">
                  <TextInput id="dossier-search-task-from" type="date" className="min-w-0 flex-1" value={draft.taskDateFrom} onChange={(event) => set('taskDateFrom', event.target.value)} />
                  <span aria-hidden="true" className="text-ink-subtle">
                    ..
                  </span>
                  <TextInput aria-label="Ausführungsdatum bis" type="date" className="min-w-0 flex-1" value={draft.taskDateTo} onChange={(event) => set('taskDateTo', event.target.value)} />
                </div>
              </>,
              <>
                <Label htmlFor="dossier-search-loading">Lade-/Abladeadresse</Label>
                <div className="flex items-center gap-1.5">
                  <TextInput id="dossier-search-loading" className="min-w-0 flex-1" value={draft.loadingCity} onChange={(event) => set('loadingCity', event.target.value)} />
                  <span aria-hidden="true" className="text-ink-subtle">
                    /
                  </span>
                  <TextInput aria-label="Abladeadresse" className="min-w-0 flex-1" value={draft.unloadingCity} onChange={(event) => set('unloadingCity', event.target.value)} />
                </div>
              </>,
            )}
          {row(
            <>
              <span />
              <Checkbox checked={draft.isActive} onChange={(checked) => set('isActive', checked)}>
                Aktiv
              </Checkbox>
            </>,
            null,
          )}
          {row(
            <>
              <span />
              <Checkbox checked={draft.onlyOpen} onChange={(checked) => set('onlyOpen', checked)}>
                nur offene Dossiers anzeigen
              </Checkbox>
            </>,
            null,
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

const noHits: DossierListItem[] = []

/**
 * Trefferliste des Dialogs: dieselben Spalten wie die frühere Liste der Maske, mit Zähler und
 * Blättern auf dem Server. Ein Klick wählt, Doppelklick, Enter oder «Ok» öffnet das Dossier.
 */
function DossierHitList(props: {
  criteria: DossierCriteria
  capabilities: DossierCapabilities
  users: readonly UserOption[]
  /** Zurück zu den Kriterien. */
  onBack: () => void
  onClose: () => void
  onOpen: (hit: DossierHit) => boolean
}) {
  const { criteria, capabilities, users, onBack, onClose, onOpen } = props
  const [page, setPage] = useState(1)
  const [chosen, setChosen] = useState<string | null>(null)
  const listRef = useRef<HTMLDivElement>(null)
  const params = useMemo(() => dossierSearchParamsOf(criteria, page, capabilities), [criteria, page, capabilities])
  // Beim Blättern bleibt die bisherige Seite stehen, bis die nächste da ist.
  const { data, isLoading, isFetching, isPlaceholderData, error } = useQuery({ ...dossierHitsQuery(params), placeholderData: keepPreviousData })
  const items = data?.items ?? noHits
  const totalPages = Math.max(1, data?.totalPages ?? 1)
  const userById = useMemo(() => new Map(users.map((user) => [user.id, user])), [users])

  // Nach «Suchen» steht der Fokus in der Liste: Pfeiltasten rollen sie, Tab erreicht die Treffer.
  useEffect(() => {
    listRef.current?.focus()
  }, [])

  const open = (id: string) => {
    const row = items.findIndex((item) => item.id === id)
    // Während die nächste Seite lädt, stehen noch die Zeilen der vorigen da; ihre Stelle wäre falsch.
    if (data === undefined || isPlaceholderData || row < 0) {
      return
    }
    onOpen({ id, criteria, index: (page - 1) * dossierPageSize + row, total: data.totalCount })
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
                <Th className="w-[7.5rem]">Dossier-Nr.</Th>
                <Th>Bezeichnung</Th>
                <Th className="w-40">Sachbearbeiter</Th>
                <Th>Kunde</Th>
                <Th className="w-44">Zustand</Th>
              </tr>
            </TableHead>
            <tbody>
              {items.map((item) => {
                const isChosen = item.id === chosen
                const responsible = item.responsibleUserId === null ? undefined : userById.get(item.responsibleUserId)
                return (
                  <Tr key={item.id} selected={isChosen} muted={!item.isActive} onClick={() => setChosen(item.id)} onDoubleClick={() => open(item.id)}>
                    <Td className="tabular-nums">{formatDossierNumber(item.number)}</Td>
                    <Td flush>
                      <CellButton
                        selected={isChosen}
                        title={[item.name1, item.name2].filter((part) => part !== '').join(' ')}
                        onKeyDown={(event) => {
                          if (event.key === 'Enter') {
                            // Enter öffnet den Treffer gleich; der Klick wählt ihn nur.
                            event.preventDefault()
                            open(item.id)
                          }
                        }}
                      >
                        {item.name1 || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}
                      </CellButton>
                    </Td>
                    <Td>{userLabel(responsible)}</Td>
                    <Td>{item.customerName}</Td>
                    <Td>
                      <Badge tone={dossierStateTones[item.state]}>{stateShortText(item.state, item.closingDate)}</Badge>
                    </Td>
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
          {!isLoading && !error && items.length === 0 && <ListMessage dense>Kein Dossier gefunden.</ListMessage>}
        </div>
        <Bar position="bottom">
          <span className="text-xs text-ink-muted tabular-nums">{data?.totalCount ?? 0} Dossiers</span>
          <Pager
            className="ml-auto"
            page={page}
            totalPages={totalPages}
            busy={isFetching}
            onPrevious={() => goTo(Math.max(1, page - 1))}
            onNext={() => goTo(Math.min(totalPages, page + 1))}
          />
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

/**
 * Kunden der Suche (Mehrfachwahl): gewählte Kunden als Marken, daneben die Suche auf dem Server.
 * Auch gesperrte und inaktive Kunden, denn auch deren Dossiers sollen sich finden lassen.
 */
function CustomerChoice({ customers, onChange }: { customers: { id: string; name: string }[]; onChange: (customers: { id: string; name: string }[]) => void }) {
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const search = useMemo(() => ({ search: term, includeInactive: true, includeBlocked: true, pageSize: 20 }), [term])
  const { data, isFetching, error } = useQuery({
    queryKey: customerOptionsQueryKey(search),
    queryFn: () => customerApi.options(search),
    enabled: term !== '',
  })
  const start = () => setTerm(text.trim())
  const hits = (data?.items ?? []).filter((hit) => !customers.some((customer) => customer.id === hit.id))

  return (
    <div>
      <SectionTitle level={3}>Kunde</SectionTitle>
      {customers.length > 0 && (
        <div className="mb-2 flex flex-wrap items-center gap-1.5">
          {customers.map((customer) => (
            <Chip
              key={customer.id}
              removeLabel={`Kunde «${customer.name}» entfernen`}
              onRemove={() => onChange(customers.filter((entry) => entry.id !== customer.id))}
            >
              {customer.name}
            </Chip>
          ))}
        </div>
      )}
      <Field hint={customers.length === 0 ? 'Ohne Kunde: Dossiers aller Kunden.' : undefined}>
        <div className="flex gap-2">
          <SearchInput
            type="search"
            aria-label="Kunde suchen"
            placeholder="Name, Kunden-Nr., Adr.-Nr."
            value={text}
            onChange={(event) => setText(event.target.value)}
            onKeyDown={(event) => {
              if (event.key === 'Enter') {
                // Enter sucht den Kunden; die Dossiersuche startet erst mit «Suchen».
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
