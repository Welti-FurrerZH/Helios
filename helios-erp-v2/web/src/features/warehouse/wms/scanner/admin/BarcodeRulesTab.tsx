import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { type FormEvent, type ReactNode, useId, useMemo, useState } from 'react'
import {
  Badge,
  Banner,
  Bar,
  Button,
  CellButton,
  Checkbox,
  Dialog,
  DialogActions,
  Field,
  FormGrid,
  ListMessage,
  NumberInput,
  ScreenTitle,
  ScrollArea,
  Select,
  Table,
  TableHead,
  Td,
  TextInput,
  Th,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  ToolbarStatus,
  Tr,
} from '../../../../../components/ui'
import { ApiError } from '../../../../../lib/api'
import { barcodeRuleActionAllowed, barcodeRulesOutdated } from './barcodeRuleVersion'
import { clientLabel, toApiError } from './scannerSetupFormat'
import {
  type BarcodeMatchKind,
  type BarcodeRule,
  type BarcodeRuleInput,
  type BarcodeTransform,
  type ScannerClientOption,
  barcodeRuleChangedMessage,
  barcodeRulesQueryKey,
  matchKindLabels,
  scannerClientsQueryKey,
  scannerSetupApi,
  transformLabels,
} from './scannerSetupApi'

const noRules: BarcodeRule[] = []
const noClients: ScannerClientOption[] = []

/** Höchstlängen wie auf dem Server (Entwurf 3.3). */
const patternMaxLength = 50
const noteMaxLength = 200
const codeMaxLength = 200

type Editing = { kind: 'new' } | { kind: 'rule'; rule: BarcodeRule }

/**
 * Ändern oder Löschen traf auf einen veralteten Stand: die Regel wurde inzwischen geändert (409, Versionsmarke) oder
 * gelöscht (404). Liefert die Meldung für die Maske, sonst `null`.
 */
const outdatedError = (failure: ApiError): ApiError | null => {
  if (failure.isConflict) {
    return new ApiError(failure.status, failure.code, barcodeRuleChangedMessage, failure.details)
  }
  if (failure.status === 404) {
    return new ApiError(failure.status, failure.code, 'Die Regel wurde inzwischen gelöscht.', failure.details)
  }
  return null
}

/** Registerkarte «Barcode-Regeln»: Liste, Anlegen, Ändern, Löschen und Probe mit einem Code. */
export function BarcodeRulesTab(props: { tabs: ReactNode; canEdit: boolean; canDelete: boolean }) {
  const { tabs, canEdit, canDelete } = props
  const queryClient = useQueryClient()
  const { data, dataUpdatedAt, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: barcodeRulesQueryKey,
    queryFn: scannerSetupApi.rules,
  })
  const clientsQuery = useQuery({ queryKey: scannerClientsQueryKey, queryFn: scannerSetupApi.clients, staleTime: 5 * 60_000 })
  const rules = data ?? noRules
  const clients = clientsQuery.data ?? noClients

  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [editing, setEditing] = useState<Editing | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  /** Zeitpunkt des letzten Schreibens oder Konflikts: bis danach eine Liste geladen ist, sind ihre Marken alt. */
  const [writtenAt, setWrittenAt] = useState<number | null>(null)
  const selected = useMemo(() => rules.find((rule) => rule.id === selectedId) ?? null, [rules, selectedId])

  /** Nach Speichern, Löschen oder Konflikt: die Marken der Liste gelten als alt, die Liste lädt neu. */
  const reload = () => {
    setWrittenAt(Date.now())
    void queryClient.invalidateQueries({ queryKey: barcodeRulesQueryKey })
  }

  /** Veralteter Stand beim Ändern oder Löschen: Meldung zeigen und die Liste neu laden. */
  const onOutdated = (notice: ApiError) => {
    setEditing(null)
    setError(notice)
    reload()
  }

  const remove = useMutation({
    mutationFn: (rule: BarcodeRule) => scannerSetupApi.deleteRule(rule.id, rule.version),
    onSuccess: () => {
      setError(null)
      setSelectedId(null)
      reload()
    },
    onError: (failure) => {
      const apiError = toApiError(failure)
      const notice = outdatedError(apiError)
      if (notice) {
        onOutdated(notice)
      } else {
        setError(apiError)
      }
    },
  })

  const busy = remove.isPending
  const outdated = barcodeRulesOutdated(writtenAt, dataUpdatedAt, isFetching)
  const canChange = barcodeRuleActionAllowed({ allowed: canEdit, selected: selected !== null, busy, outdated })
  const canRemove = barcodeRuleActionAllowed({ allowed: canDelete, selected: selected !== null, busy, outdated })

  const onDelete = () => {
    if (selected && canRemove && window.confirm(`Soll die Regel «${matchKindLabels[selected.matchKind]} ${selected.pattern}» gelöscht werden?`)) {
      remove.mutate(selected)
    }
  }

  const onSaved = (id: string) => {
    setEditing(null)
    setError(null)
    setSelectedId(id)
    reload()
  }

  return (
    <>
      <Toolbar>
        <ScreenTitle>Handscanner</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => setEditing({ kind: 'new' })} disabled={busy || !canEdit}>
          Neu
        </ToolbarButton>
        <ToolbarButton icon="edit" onClick={() => selected && canChange && setEditing({ kind: 'rule', rule: selected })} disabled={!canChange}>
          Ändern
        </ToolbarButton>
        <ToolbarButton icon="trash" danger onClick={onDelete} disabled={!canRemove}>
          Löschen
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton
          icon="refresh"
          onClick={() => {
            setError(null)
            void refetch()
          }}
          disabled={busy || isFetching}
        >
          {isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
      </Toolbar>
      {tabs}

      {(error ?? loadError) && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(error ?? (loadError as Error)).message}</p>
        </Banner>
      )}

      <RuleProbe clients={clients} />

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th className="w-24">Reihenfolge</Th>
              <Th>Lagerkunde</Th>
              <Th className="w-48">Art</Th>
              <Th className="w-28">Kennung</Th>
              <Th>Umformung</Th>
              <Th className="w-20">Aktiv</Th>
              <Th>Bemerkung</Th>
            </tr>
          </TableHead>
          <tbody>
            {rules.map((rule) => (
              <Tr
                key={rule.id}
                onClick={() => setSelectedId(rule.id)}
                onDoubleClick={() =>
                  barcodeRuleActionAllowed({ allowed: canEdit, selected: true, busy, outdated }) && setEditing({ kind: 'rule', rule })
                }
                selected={rule.id === selectedId}
                aria-current={rule.id === selectedId ? 'true' : undefined}
                muted={!rule.isActive}
              >
                <Td flush>
                  <CellButton className="tabular-nums">{rule.sortOrder}</CellButton>
                </Td>
                <Td>{rule.clientId ? rule.clientName : <span className="text-ink-muted">alle Lagerkunden</span>}</Td>
                <Td>{matchKindLabels[rule.matchKind]}</Td>
                <Td mono>{rule.pattern}</Td>
                <Td>{transformLabels[rule.transform]}</Td>
                <Td>{rule.isActive ? 'ja' : <Badge tone="neutral">inaktiv</Badge>}</Td>
                <Td>{rule.note}</Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && rules.length === 0 && !loadError && (
          <ListMessage>Noch keine Barcode-Regel. Ohne Regel nimmt «Hinzufügen» jeden Code als Seriennummer.</ListMessage>
        )}
      </ScrollArea>

      {editing && <RuleDialog editing={editing} clients={clients} onSaved={onSaved} onOutdated={onOutdated} onClose={() => setEditing(null)} />}
    </>
  )
}

/** Probe: wendet die aktiven Regeln auf einen Code an, wie das Gerät es täte. */
function RuleProbe(props: { clients: readonly ScannerClientOption[] }) {
  const { clients } = props
  const id = useId()
  const [code, setCode] = useState('')
  const [clientId, setClientId] = useState('')
  const probe = useMutation({ mutationFn: () => scannerSetupApi.testRules(code.trim(), clientId === '' ? null : clientId) })

  const onSubmit = (event: FormEvent) => {
    event.preventDefault()
    if (code.trim() !== '' && !probe.isPending) {
      probe.mutate()
    }
  }

  return (
    <Bar>
      <form onSubmit={onSubmit} className="flex flex-wrap items-center gap-2" aria-label="Regeln prüfen">
        <label htmlFor={`${id}-code`} className="text-sm text-ink-muted">
          Code prüfen
        </label>
        <TextInput
          id={`${id}-code`}
          className="w-64"
          mono
          maxLength={codeMaxLength}
          value={code}
          onChange={(event) => {
            setCode(event.target.value)
            probe.reset()
          }}
          placeholder="z. B. ABC.1234.875"
        />
        <Select
          aria-label="Lagerkunde der Probe"
          className="w-56"
          value={clientId}
          onChange={(event) => {
            setClientId(event.target.value)
            probe.reset()
          }}
        >
          <option value="">ohne Lagerkunde</option>
          {clients.map((client) => (
            <option key={client.id} value={client.id}>
              {clientLabel(client)}
            </option>
          ))}
        </Select>
        <Button type="submit" size="sm" disabled={code.trim() === '' || probe.isPending}>
          {probe.isPending ? 'Prüft …' : 'Prüfen'}
        </Button>
        <span role="status" className="text-sm">
          {probe.isSuccess &&
            (probe.data.itemNumber === null ? (
              <span className="text-ink-muted">Keine Regel greift: «Hinzufügen» nimmt den Code als Seriennummer.</span>
            ) : (
              <>
                Artikelnummer: <span className="font-mono font-medium">{probe.data.itemNumber}</span>
              </>
            ))}
          {probe.isError && <span className="text-danger-text">{toApiError(probe.error).message}</span>}
        </span>
      </form>
    </Bar>
  )
}

const inputOf = (rule: BarcodeRule | null): BarcodeRuleInput => ({
  clientId: rule?.clientId ?? null,
  sortOrder: rule?.sortOrder ?? 10,
  matchKind: rule?.matchKind ?? 1,
  pattern: rule?.pattern ?? '',
  transform: rule?.transform ?? 1,
  isActive: rule?.isActive ?? true,
  note: rule?.note ?? '',
})

function RuleDialog(props: {
  editing: Editing
  clients: readonly ScannerClientOption[]
  onSaved: (id: string) => void
  /** Die Regel wurde inzwischen geändert oder gelöscht: der Dialog schliesst, die Maske meldet es und lädt neu. */
  onOutdated: (notice: ApiError) => void
  onClose: () => void
}) {
  const { editing, clients, onSaved, onOutdated, onClose } = props
  const existing = editing.kind === 'rule' ? editing.rule : null
  const [input, setInput] = useState<BarcodeRuleInput>(() => inputOf(existing))
  const [sortText, setSortText] = useState(() => String(inputOf(existing).sortOrder))
  const [error, setError] = useState<ApiError | null>(null)
  const id = useId()

  const save = useMutation({
    mutationFn: async (values: BarcodeRuleInput): Promise<string> => {
      if (existing) {
        // Die Marke des Stands, mit dem der Dialog geöffnet wurde, nicht die einer inzwischen neu geladenen Liste.
        await scannerSetupApi.updateRule(existing.id, values, existing.version)
        return existing.id
      }
      return (await scannerSetupApi.createRule(values)).id
    },
    onSuccess: onSaved,
    onError: (failure) => {
      const apiError = toApiError(failure)
      const notice = existing ? outdatedError(apiError) : null
      if (notice) {
        onOutdated(notice)
      } else {
        setError(apiError)
      }
    },
  })

  const fieldError = (property: string) => error?.messageFor(property)
  const sortOrder = Number.parseInt(sortText, 10)
  const sortInvalid = !/^\d{1,4}$/.test(sortText.trim())
  // Ein Lagerkunde, der nicht mehr zur Auswahl steht (gelöscht oder ohne Kürzel), bleibt sichtbar.
  const missingClient = input.clientId !== null && !clients.some((client) => client.id === input.clientId)

  const onSubmit = (event: FormEvent) => {
    event.preventDefault()
    if (!save.isPending && !sortInvalid) {
      save.mutate({ ...input, sortOrder, pattern: input.pattern.trim(), note: input.note.trim() })
    }
  }

  return (
    <Dialog title={existing ? 'Barcode-Regel ändern' : 'Neue Barcode-Regel'} size="md" dismissible={!save.isPending} onClose={onClose}>
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-3.5">
        {error && !fieldError('Pattern') && !fieldError('SortOrder') && !fieldError('Note') && (
          <Banner tone="error" role="alert" card>
            {error.message}
          </Banner>
        )}
        <FormGrid className="grid-cols-[8rem_minmax(0,1fr)] items-center">
          <Field label="Lagerkunde" htmlFor={`${id}-client`} error={fieldError('ClientId')}>
            <Select
              id={`${id}-client`}
              value={input.clientId ?? ''}
              onChange={(event) => setInput((current) => ({ ...current, clientId: event.target.value === '' ? null : event.target.value }))}
            >
              <option value="">alle Lagerkunden</option>
              {missingClient && <option value={input.clientId ?? ''}>{existing?.clientName || 'nicht mehr verfügbar'}</option>}
              {clients.map((client) => (
                <option key={client.id} value={client.id}>
                  {clientLabel(client)}
                </option>
              ))}
            </Select>
          </Field>
          <Field label="Reihenfolge" htmlFor={`${id}-sort`} required error={fieldError('SortOrder') ?? (sortInvalid ? 'Eine ganze Zahl von 0 bis 9999.' : undefined)}>
            <NumberInput id={`${id}-sort`} inputMode="numeric" className="w-24" maxLength={4} value={sortText} onChange={(event) => setSortText(event.target.value)} />
          </Field>
          <Field label="Art" htmlFor={`${id}-kind`} error={fieldError('MatchKind')}>
            <Select
              id={`${id}-kind`}
              value={input.matchKind}
              onChange={(event) => setInput((current) => ({ ...current, matchKind: Number(event.target.value) as BarcodeMatchKind }))}
            >
              <option value={1}>{matchKindLabels[1]}</option>
              <option value={2}>{matchKindLabels[2]}</option>
            </Select>
          </Field>
          <Field label="Kennung" htmlFor={`${id}-pattern`} required error={fieldError('Pattern')}>
            <TextInput
              id={`${id}-pattern`}
              mono
              autoFocus
              maxLength={patternMaxLength}
              value={input.pattern}
              onChange={(event) => setInput((current) => ({ ...current, pattern: event.target.value }))}
            />
          </Field>
          <Field label="Umformung" htmlFor={`${id}-transform`} error={fieldError('Transform')}>
            <Select
              id={`${id}-transform`}
              value={input.transform}
              onChange={(event) => setInput((current) => ({ ...current, transform: Number(event.target.value) as BarcodeTransform }))}
            >
              <option value={0}>{transformLabels[0]}</option>
              <option value={1}>{transformLabels[1]}</option>
            </Select>
          </Field>
          <Field label="Bemerkung" htmlFor={`${id}-note`} error={fieldError('Note')}>
            <TextInput
              id={`${id}-note`}
              maxLength={noteMaxLength}
              value={input.note}
              onChange={(event) => setInput((current) => ({ ...current, note: event.target.value }))}
            />
          </Field>
          <span />
          <Checkbox checked={input.isActive} onChange={(checked) => setInput((current) => ({ ...current, isActive: checked }))} label="Aktiv" />
        </FormGrid>
        <DialogActions>
          <Button onClick={onClose} disabled={save.isPending}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={save.isPending || input.pattern.trim() === '' || sortInvalid}>
            {save.isPending ? 'Speichert …' : 'Speichern'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
