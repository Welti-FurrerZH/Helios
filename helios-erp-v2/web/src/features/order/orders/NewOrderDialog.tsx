import { useMutation, useQuery } from '@tanstack/react-query'
import { useId, useMemo, useState } from 'react'
import {
  Banner,
  Button,
  Chip,
  Dialog,
  DialogActions,
  Field,
  FieldHint,
  FormGrid,
  Label,
  ResultItem,
  ResultList,
  ResultMessage,
  SearchInput,
  Select,
  TextInput,
} from '../../../components/ui'
import { api, type ApiError } from '../../../lib/api'
import { formatOrderNumber } from '../../../lib/orderNumber'
import { useAuth } from '../../auth/authContext'
import { type CustomerOption, customerApi, customerOptionQueryKey } from '../../customer/customers/customerApi'
import { projectChecklistApi, projectChecklistsQueryKey } from '../../project/checklists/projectChecklistApi'
import {
  dossierApi,
  dossierDetailQueryKey,
  type DossierOption,
  dossiersQueryKey,
  dossierStates,
  formatDossierNumber,
  formatIsoDate,
  stateOf,
} from '../../project/dossiers/dossierApi'
import { useOfferDepartments } from '../../quotation/offers/OfferHeaderForm'
import { toApiError } from '../../quotation/offers/offerDrafts'
import { customerLabel, OrderCustomerPicker } from './OrderCustomerPicker'
import { orderApi, ordersQueryKey } from './orderApi'

// «Neu» der Maske «Auftrag» (Vertrag 2.8, Entwurf 5.1). Mit Dossier-Modul entsteht der Auftrag im
// Dossier: Dossier und Auftrags-Checkliste wählen, dann der Befehl des Dossiers
// (`POST project/dossiers/{id}/orders`) – es gibt nur einen Weg zu einem Auftrag im Dossier. Ohne
// Dossier-Modul entsteht er mit Kunde und Bereich (`POST order/orders`). Benutzer ohne eigenen
// Bereich wählen ihn hier (wie «Neue Offerte», `OfferDepartmentDialog`).
//
// Verbund (Paket V3-A): Der Dialog nennt vor dem Anlegen, ob der Auftrag eine Abschrift der Offerte
// des Dossiers wird, und lehnt ein gesperrtes Dossier ab (Vertrag 2.9). Er fragt die Fähigkeiten des
// Auftrags (`GET order/orders/capabilities`, P-1 und P-2): Ist nur eine Seite der Verbindung Dossier ↔
// Auftrag angeschlossen, führt keiner der beiden Wege zum Ziel, und der Dialog sagt das, statt einen
// Fehler des Servers abzuwarten. Scheitert der Befehl des Dossiers, nachdem der Auftrag schon
// entstanden ist (Vertrag 1.2, S-6: der Auftrag liegt dann «ohne Checkliste» im Dossier), erkennt der
// Dialog den neuen Auftrag in der Auftragsliste des Dossiers und bietet ihn zum Öffnen an, damit er
// nicht ein zweites Mal angelegt wird.

export interface NewOrderPreset {
  dossierId?: string | null
  customerId?: string | null
  departmentId?: string | null
  branchId?: string | null
}

interface Props {
  /** `dossier`: über das Dossier (Dossier-Modul angeschlossen); `direct`: mit Kunde und Bereich. */
  mode: 'dossier' | 'direct'
  preset: NewOrderPreset
  onCancel: () => void
  onCreated: (orderId: string) => void
}

export function NewOrderDialog({ mode, preset, onCancel, onCreated }: Props) {
  const [failure, setFailure] = useState<ApiError | null>(null)
  const [incomplete, setIncomplete] = useState<OrderCreatedWithFailure | null>(null)
  const capabilitiesQuery = useQuery({ queryKey: orderCapabilitiesQueryKey, queryFn: loadOrderCapabilities, staleTime: 5 * 60_000, retry: false })
  const capabilities = capabilitiesQuery.data
  const create = useMutation({
    mutationFn: (run: () => Promise<string>) => run(),
    onSuccess: (orderId) => onCreated(orderId),
    onError: (reason) => (reason instanceof OrderCreatedWithFailure ? setIncomplete(reason) : setFailure(toApiError(reason))),
  })
  const busy = create.isPending
  const submit = (run: () => Promise<string>) => {
    setFailure(null)
    create.mutate(run)
  }

  // P-2 (Auftrag liest das Dossier) und P-3 (Dossier legt Aufträge an) gehören zusammen: Mit P-2 allein
  // verlangt der Auftrag ein Dossier, das ihn nicht anlegen kann; mit P-3 allein kann der Auftrag das
  // Dossier nicht lesen. Ohne Antwort des Servers gilt, was der Rahmen übergibt.
  const halfConnected = capabilities !== undefined && capabilities.dossiers !== (mode === 'dossier')

  return (
    <Dialog title="Neuer Auftrag" size="md" dismissible={!busy} onClose={onCancel}>
      {incomplete !== null ? (
        <IncompleteNotice incomplete={incomplete} onCancel={onCancel} onOpen={() => onCreated(incomplete.orderId)} />
      ) : halfConnected ? (
        <HalfConnectedNotice mode={mode} onCancel={onCancel} />
      ) : mode === 'dossier' ? (
        <DossierForm preset={preset} busy={busy} capabilities={capabilities} onCancel={onCancel} onSubmit={submit} />
      ) : (
        <DirectForm preset={preset} busy={busy} onCancel={onCancel} onSubmit={submit} />
      )}
      {failure !== null && incomplete === null && (
        <Banner tone="error" role="alert" card>
          <p className="font-medium">{failure.message}</p>
          {failure.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {failure.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
        </Banner>
      )}
    </Dialog>
  )
}

interface FormProps {
  preset: NewOrderPreset
  busy: boolean
  onCancel: () => void
  onSubmit: (run: () => Promise<string>) => void
}

interface DossierFormProps extends FormProps {
  /** Fähigkeiten des Auftrags; `undefined`, solange sie nicht geladen sind. */
  capabilities: OrderCapabilities | undefined
}

/** Mit Dossier-Modul: Dossier (nur offene) und Auftrags-Checkliste (ohne «Projekt», Sparte des Dossiers). */
function DossierForm({ preset, busy, capabilities, onCancel, onSubmit }: DossierFormProps) {
  const baseId = useId()
  const [chosen, setChosen] = useState<DossierOption | null>(null)
  const [presetDismissed, setPresetDismissed] = useState(false)
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const [checklistId, setChecklistId] = useState('')
  const [missing, setMissing] = useState(false)

  const presetDossierId = presetDismissed || typeof preset.dossierId !== 'string' || preset.dossierId === '' ? null : preset.dossierId
  const presetQuery = useQuery({
    queryKey: [...ordersQueryKey, 'dossier-option', presetDossierId ?? ''],
    queryFn: () => orderApi.dossierOption(presetDossierId ?? ''),
    enabled: presetDossierId !== null,
  })
  const dossier = chosen ?? (presetDossierId !== null ? (presetQuery.data ?? null) : null)

  const search = useMemo(() => ({ search: term, onlyOpen: true, pageSize: 20 }), [term])
  const results = useQuery({
    queryKey: [...dossiersQueryKey, 'options', search],
    queryFn: () => dossierApi.options(search),
    enabled: term !== '',
  })

  const checklistParams = useMemo(
    () => ({ isProject: false, departmentId: dossier?.departmentId, branchId: dossier?.branchId ?? undefined }),
    [dossier?.departmentId, dossier?.branchId],
  )
  const checklists = useQuery({
    queryKey: [...projectChecklistsQueryKey, 'options', checklistParams],
    queryFn: () => projectChecklistApi.options(checklistParams),
    enabled: dossier !== null,
  })
  const selectable = (checklists.data ?? []).filter((checklist) => !checklist.isDeleted && !checklist.isProject)

  // Offerte des Dossiers: Jeder Auftrag in einem Dossier mit Offerte ist eine Abschrift dieser Offerte
  // (Vertrag 2.9). Ohne Leserecht auf das Dossier bleibt der Hinweis weg; der Server entscheidet ohnehin.
  const detail = useQuery({
    queryKey: dossierDetailQueryKey(dossier?.id ?? ''),
    queryFn: () => dossierApi.get(dossier?.id ?? ''),
    enabled: dossier !== null,
    retry: false,
    staleTime: 60_000,
  })
  const dossierDetail = dossier !== null && detail.data?.id === dossier.id ? detail.data : undefined
  const quotationNumber = dossierDetail?.quotationId != null ? dossierDetail.quotationNumber || '(ohne Nummer)' : null
  const quotationBlocked = quotationNumber !== null && capabilities?.quotations === false
  const lockReason = dossier === null ? null : lockReasonOf(dossier)
  const blocked = lockReason !== null || quotationBlocked

  const pick = (option: DossierOption) => {
    setChosen(option)
    setChecklistId('')
    setText('')
    setTerm('')
  }

  return (
    <form
      noValidate
      className="flex flex-col gap-3.5"
      onSubmit={(event) => {
        event.preventDefault()
        if (dossier === null || checklistId === '') {
          setMissing(true)
          return
        }
        if (blocked) {
          return
        }
        onSubmit(() => createInDossier(dossier.id, checklistId))
      }}
    >
      <p className="text-sm text-ink-muted">Ein Auftrag gehört zu einem Dossier. Trägt das Dossier eine Offerte, wird der Auftrag aus ihr übernommen.</p>
      <FormGrid className="grid-cols-[8rem_minmax(0,1fr)]">
        <Label htmlFor={`${baseId}-dossier`} required>
          Dossier
        </Label>
        <Field error={missing && dossier === null ? 'Bitte das Dossier wählen.' : undefined}>
          {dossier === null ? (
            <div>
              <div className="flex gap-2">
                <SearchInput
                  id={`${baseId}-dossier`}
                  type="search"
                  autoFocus
                  placeholder="Dossier-Nr. oder Bezeichnung"
                  disabled={busy}
                  value={text}
                  onChange={(event) => setText(event.target.value)}
                  onKeyDown={(event) => {
                    if (event.key === 'Enter') {
                      event.preventDefault()
                      setTerm(text.trim())
                    }
                  }}
                />
                <Button disabled={busy || text.trim() === ''} onClick={() => setTerm(text.trim())}>
                  Suchen
                </Button>
              </div>
              {term !== '' && (
                <ResultList>
                  {results.isFetching && <ResultMessage>Sucht …</ResultMessage>}
                  {results.error && <ResultMessage tone="error">{(results.error as Error).message}</ResultMessage>}
                  {!results.isFetching && !results.error && (results.data?.items.length ?? 0) === 0 && <ResultMessage>Kein offenes Dossier gefunden.</ResultMessage>}
                  {(results.data?.items ?? []).map((option) => (
                    <ResultItem key={option.id} detail={option.customerName} onClick={() => pick(option)}>
                      {formatDossierNumber(option.number)} {option.name1 || '(ohne Bezeichnung)'}
                    </ResultItem>
                  ))}
                </ResultList>
              )}
              {presetQuery.isFetching && <FieldHint>Lädt das Dossier …</FieldHint>}
            </div>
          ) : (
            <div className="py-1">
              <Chip
                removeLabel="Anderes Dossier wählen"
                disabled={busy}
                onRemove={() => {
                  setChosen(null)
                  setPresetDismissed(true)
                  setChecklistId('')
                }}
              >
                {formatDossierNumber(dossier.number)} {dossier.name1}
                {dossier.customerName !== '' ? ` – ${dossier.customerName}` : ''}
              </Chip>
              {lockReason !== null && <FieldHint tone="error">{lockReason}</FieldHint>}
              {lockReason === null && quotationNumber !== null && (
                <FieldHint tone={quotationBlocked ? 'error' : 'subtle'}>
                  {quotationBlocked
                    ? `Das Dossier führt die Offerte ${quotationNumber}; sie lässt sich noch nicht übernehmen, weil die Offerte nicht angeschlossen ist.`
                    : `Der Auftrag wird eine Abschrift der Offerte ${quotationNumber}.`}
                </FieldHint>
              )}
              {lockReason === null && dossierDetail !== undefined && quotationNumber === null && (
                <FieldHint>Das Dossier führt keine Offerte; der Auftrag entsteht leer mit den Vorgaben des Dossiers.</FieldHint>
              )}
            </div>
          )}
        </Field>

        <Label htmlFor={`${baseId}-checklist`} required>
          Auftrags-Checkliste
        </Label>
        <Field
          error={
            checklists.isError ? 'Die Checklisten konnten nicht geladen werden.' : missing && checklistId === '' && dossier !== null ? 'Bitte die Checkliste wählen.' : undefined
          }
        >
          <Select
            id={`${baseId}-checklist`}
            disabled={busy || dossier === null}
            invalid={missing && checklistId === '' && dossier !== null}
            value={checklistId}
            onChange={(event) => setChecklistId(event.target.value)}
          >
            <option value="">{dossier === null ? '(zuerst das Dossier wählen)' : '(Checkliste wählen)'}</option>
            {selectable.map((checklist) => (
              <option key={checklist.id} value={checklist.id}>
                {checklist.name}
              </option>
            ))}
          </Select>
        </Field>
      </FormGrid>
      <DialogActions>
        <Button onClick={onCancel} disabled={busy}>
          Abbrechen
        </Button>
        <Button type="submit" variant="primary" disabled={busy || blocked}>
          {busy ? 'Legt an …' : 'Anlegen'}
        </Button>
      </DialogActions>
    </form>
  )
}

/**
 * Warum in diesem Dossier kein Auftrag entsteht (Vertrag 2.9: gesperrt = nicht aktiv oder nicht
 * offen); `null`, wenn es offen ist. Ein Abschluss in der Zukunft sperrt noch nicht.
 */
function lockReasonOf(dossier: DossierOption): string | null {
  const state = stateOf(dossier.state)
  if (dossier.isDeleted) {
    return 'Das Dossier ist gelöscht; darin entsteht kein Auftrag.'
  }
  if (!dossier.isActive || state === dossierStates.inactive) {
    return 'Das Dossier ist nicht aktiv; darin entsteht kein Auftrag.'
  }
  if (state === dossierStates.closed) {
    const closed = formatIsoDate(dossier.closingDate)
    return closed === '' ? 'Das Dossier ist abgeschlossen; darin entsteht kein Auftrag.' : `Das Dossier ist seit dem ${closed} abgeschlossen; darin entsteht kein Auftrag.`
  }
  return null
}

/** Ist nur eine Seite der Verbindung Dossier ↔ Auftrag angeschlossen, führt keiner der beiden Wege zu einem Auftrag. */
function HalfConnectedNotice({ mode, onCancel }: { mode: 'dossier' | 'direct'; onCancel: () => void }) {
  return (
    <div className="flex flex-col gap-3.5">
      <Banner tone="warning" role="status" card>
        <p className="font-medium">
          {mode === 'dossier'
            ? 'Der Auftrag kann die Vorgaben des Dossiers noch nicht lesen.'
            : 'Ein Auftrag entsteht nur noch in einem Dossier, das Dossier kann aber noch keine Aufträge anlegen.'}
        </p>
        <p className="mt-1 text-xs">Dossier und Auftrag sind erst teilweise verbunden. «Neu» ist möglich, sobald beide Seiten angeschlossen sind.</p>
      </Banner>
      <DialogActions>
        <Button onClick={onCancel}>Schliessen</Button>
      </DialogActions>
    </div>
  )
}

/** Der Befehl des Dossiers ist gescheitert, der Auftrag aber entstanden (Vertrag 1.2, S-6). */
function IncompleteNotice({ incomplete, onCancel, onOpen }: { incomplete: OrderCreatedWithFailure; onCancel: () => void; onOpen: () => void }) {
  return (
    <div className="flex flex-col gap-3.5">
      <Banner tone="warning" role="alert" card>
        <p className="font-medium">Der Auftrag {formatOrderNumber(incomplete.orderNumber)} ist entstanden, das Dossier hat ihn aber nicht vollständig übernommen.</p>
        <p className="mt-1 text-xs">{incomplete.failure.message}</p>
        <p className="mt-1 text-xs">
          Im Dossier steht er «ohne Checkliste»; die Checkliste lässt sich dort nachtragen. Bitte den Auftrag nicht noch einmal anlegen.
        </p>
      </Banner>
      <DialogActions>
        <Button onClick={onCancel}>Schliessen</Button>
        <Button variant="primary" onClick={onOpen}>
          Auftrag öffnen
        </Button>
      </DialogActions>
    </div>
  )
}

// ---- Server: Fähigkeiten und Aufträge des Dossiers ----------------------------------------------

/** Was der Auftrag auf dem Server angeschlossen hat (`GetOrderCapabilities`): Dossier (P-2) und Offerte (P-1). */
interface OrderCapabilities {
  dossiers: boolean
  quotations: boolean
}

const orderCapabilitiesQueryKey = [...ordersQueryKey, 'capabilities'] as const

async function loadOrderCapabilities(): Promise<OrderCapabilities> {
  const raw = await api<Partial<OrderCapabilities> | null>('/order/orders/capabilities')
  return { dossiers: raw?.dossiers === true, quotations: raw?.quotations === true }
}

/** Ein Auftrag des Dossiers (`OrderSummaryDto` aus `GET order/orders/by-dossier/{id}`), soweit der Dialog ihn braucht. */
interface DossierOrderRow {
  id: string
  number: number
  parentOrderId: string | null
}

function rowOf(value: unknown): DossierOrderRow[] {
  if (typeof value !== 'object' || value === null) {
    return []
  }
  const row = value as Record<string, unknown>
  if (typeof row.id !== 'string' || row.id === '') {
    return []
  }
  return [
    {
      id: row.id,
      number: typeof row.number === 'number' ? row.number : 0,
      parentOrderId: typeof row.parentOrderId === 'string' && row.parentOrderId !== '' ? row.parentOrderId : null,
    },
  ]
}

/** Die Aufträge des Dossiers aus der Wahrheit des Auftrags (Vertrag 1.4); `null`, wenn die Liste nicht zu haben ist. */
async function ordersOfDossier(dossierId: string): Promise<DossierOrderRow[] | null> {
  try {
    const rows = await api<unknown>(`/order/orders/by-dossier/${dossierId}`)
    return Array.isArray(rows) ? rows.flatMap(rowOf) : null
  } catch {
    return null
  }
}

/** Fehler des Dossiers, nachdem der Auftrag schon entstanden ist (S-6). */
class OrderCreatedWithFailure extends Error {
  readonly orderId: string
  readonly orderNumber: number
  readonly failure: ApiError

  constructor(orderId: string, orderNumber: number, failure: ApiError) {
    super(failure.message)
    this.name = 'OrderCreatedWithFailure'
    this.orderId = orderId
    this.orderNumber = orderNumber
    this.failure = failure
  }
}

/**
 * «Anlegen» über den Befehl des Dossiers. Scheitert er, sieht der Dialog in der Auftragsliste des
 * Dossiers nach: Steht dort ein neuer Auftrag (oberste Ebene), ist er trotz der Meldung entstanden.
 */
async function createInDossier(dossierId: string, checklistId: string): Promise<string> {
  const before = await ordersOfDossier(dossierId)
  try {
    return await orderApi.createInDossier(dossierId, checklistId)
  } catch (reason) {
    const after = before === null ? null : await ordersOfDossier(dossierId)
    const known = new Set((before ?? []).map((row) => row.id))
    const created = after?.find((row) => !known.has(row.id) && row.parentOrderId === null)
    if (created !== undefined) {
      throw new OrderCreatedWithFailure(created.id, created.number, toApiError(reason))
    }
    throw reason
  }
}

/** Ohne Dossier-Modul: Kunde (Debitor) und Bereich mit Sparte. */
function DirectForm({ preset, busy, onCancel, onSubmit }: FormProps) {
  const baseId = useId()
  const { session } = useAuth()
  const { departments, failed } = useOfferDepartments()
  const ownDepartmentId = session?.department?.id ?? null
  const mayChooseDepartment = session?.isAdministrator === true || ownDepartmentId === null

  const [chosenCustomer, setChosenCustomer] = useState<CustomerOption | null>(null)
  const [presetDismissed, setPresetDismissed] = useState(false)
  const [departmentId, setDepartmentId] = useState(preset.departmentId ?? ownDepartmentId ?? '')
  const [branchId, setBranchId] = useState(preset.branchId ?? '')
  const [missing, setMissing] = useState(false)

  const presetCustomerId = presetDismissed ? null : (preset.customerId ?? null)
  const presetQuery = useQuery({
    queryKey: customerOptionQueryKey(presetCustomerId ?? ''),
    queryFn: () => customerApi.option(presetCustomerId ?? ''),
    enabled: presetCustomerId !== null,
  })
  const customer = chosenCustomer ?? (presetCustomerId !== null ? (presetQuery.data ?? null) : null)

  const selectable = departments.filter((department) => !department.isDeleted)
  const department = departments.find((entry) => entry.id === departmentId)
  const branches = (department?.branches ?? []).filter((branch) => !branch.isDeleted)

  return (
    <form
      noValidate
      className="flex flex-col gap-3.5"
      onSubmit={(event) => {
        event.preventDefault()
        if (customer === null || departmentId === '') {
          setMissing(true)
          return
        }
        onSubmit(() => orderApi.create({ dossierId: null, quotationId: null, customerId: customer.id, departmentId, branchId: branchId === '' ? null : branchId }))
      }}
    >
      <p className="text-sm text-ink-muted">
        Das Dossier-Modul ist noch nicht angeschlossen. Der Auftrag entsteht mit Kunde und Bereich und einer ersten Bestellung.
        {ownDepartmentId === null && ' Ihr Benutzer ist keinem Bereich zugeordnet; bitte den Bereich wählen.'}
      </p>
      <FormGrid className="grid-cols-[6rem_minmax(0,1fr)]">
        <Label htmlFor={`${baseId}-customer`} required>
          Kunde
        </Label>
        <Field error={missing && customer === null ? 'Bitte den Kunden wählen.' : undefined}>
          {customer === null ? (
            <OrderCustomerPicker inputId={`${baseId}-customer`} label="Kunde (Debitor) suchen" disabled={busy} onPick={setChosenCustomer} />
          ) : (
            <div className="py-1">
              <Chip
                removeLabel="Anderen Kunden wählen"
                disabled={busy}
                onRemove={() => {
                  setChosenCustomer(null)
                  setPresetDismissed(true)
                }}
              >
                {customerLabel(customer)}
              </Chip>
            </div>
          )}
        </Field>

        <Label htmlFor={`${baseId}-department`} required>
          Bereich
        </Label>
        <Field error={failed ? 'Die Bereiche konnten nicht geladen werden.' : missing && departmentId === '' ? 'Bitte den Bereich wählen.' : undefined}>
          {mayChooseDepartment ? (
            <Select
              id={`${baseId}-department`}
              disabled={busy}
              invalid={missing && departmentId === ''}
              value={departmentId}
              onChange={(event) => {
                setDepartmentId(event.target.value)
                setBranchId('')
              }}
            >
              <option value="">(Bereich wählen)</option>
              {selectable.map((entry) => (
                <option key={entry.id} value={entry.id}>
                  {entry.number} {entry.name}
                </option>
              ))}
            </Select>
          ) : (
            <TextInput id={`${baseId}-department`} readOnly value={department ? `${department.number} ${department.name}` : (session?.department?.name ?? '')} />
          )}
        </Field>

        <Label htmlFor={`${baseId}-branch`}>Sparte</Label>
        <Field>
          <Select id={`${baseId}-branch`} disabled={busy || branches.length === 0} value={branchId} onChange={(event) => setBranchId(event.target.value)}>
            <option value="">(keine Sparte)</option>
            {branches.map((branch) => (
              <option key={branch.id} value={branch.id}>
                {branch.name}
              </option>
            ))}
          </Select>
        </Field>
      </FormGrid>
      <DialogActions>
        <Button onClick={onCancel} disabled={busy}>
          Abbrechen
        </Button>
        <Button type="submit" variant="primary" disabled={busy}>
          {busy ? 'Legt an …' : 'Anlegen'}
        </Button>
      </DialogActions>
    </form>
  )
}
