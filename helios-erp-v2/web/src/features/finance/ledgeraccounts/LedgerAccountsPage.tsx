import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { Banner, BannerAction, CellButton, Field, FormGrid, Label, ListMessage, Panel, PaneTitle, Screen, ScreenTitle, ScrollArea, Select, Table,
  TableHead, Td, TextInput, Th, Toolbar, ToolbarButton, ToolbarSeparator, ToolbarStatus, Tr } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import { type DepartmentOption, departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { type TypeValueItem, typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import {
  type LedgerAccount,
  type LedgerAccountInput,
  ledgerAccountApi,
  ledgerAccountLimits,
  ledgerAccountsQueryKey,
  ledgerAccountTypeKey,
} from './ledgerAccountApi'

// Maske «Buchungskonto» (Original: Context «LedgerAccount»).
// Oben das Formular des gewählten Kontos (Bereich, Typ, Konto Nr., Beschreibung), darunter die
// Liste aller Konten, wie im Original. Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S).
// Der Typ kommt aus der Maske «Typen» (Kontoart, Schlüssel 1152); gespeichert wird seine Nummer.
// Der Bereich kommt aus der Maske «Bereich»; gespeichert wird seine Id.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'account'; id: string }

/**
 * Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. Fehlt der Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt nichts als gewählt. Damit kann nirgends
 * auf einen Datensatz zugegriffen werden, den es nicht mehr gibt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'account'; account: LedgerAccount }

interface Draft {
  /** Id des Bereichs; leer = kein Bereich. */
  departmentId: string
  typeNumber: number
  accountNumber: string
  description: string
}

/** Stand des Formulars: worauf er beruht und was der Benutzer daraus gemacht hat. */
interface Editing {
  /** Auswahl, zu der das Formular gehört (`keyOf`). */
  key: string
  /** Versionsmarke des Datensatzes, aus dem das Formular gefüllt wurde; 0 ohne Datensatz. */
  version: number
  /** Inhalt beim Füllen; weicht `draft` davon ab, gibt es nicht gespeicherte Änderungen. */
  original: Draft
  draft: Draft
}

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API (z. B. «AccountNumber»). */
type FieldErrors = Partial<Record<string, string>>

const noAccounts: LedgerAccount[] = []
const noTypes: TypeValueItem[] = []
const noDepartments: DepartmentOption[] = []
const noFieldErrors: FieldErrors = {}

/** Auch gelöschte Werte, damit die Nummer in einem bestehenden Konto beschriftet werden kann. */
const typeLookupOptions = { includeDeleted: true } as const

/** Auch gelöschte Bereiche, damit der Bereich eines bestehenden Kontos beschriftet werden kann. */
const departmentOptionsParams = { includeDeleted: true } as const

/** Schlüssel der Bereichsauswahl im Abfrage-Cache; beginnt wie der Schlüssel der Maske «Bereich», die ihn damit für veraltet erklären kann. */
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', 'includeDeleted'] as const

const emptyDraft = (): Draft => ({ departmentId: '', typeNumber: 0, accountNumber: '', description: '' })

const draftOf = (account: LedgerAccount): Draft => ({
  departmentId: account.departmentId ?? '',
  typeNumber: account.typeNumber,
  accountNumber: account.accountNumber,
  description: account.description,
})

function resolve(selection: Selection, accounts: readonly LedgerAccount[]): Selected {
  if (selection.kind !== 'account') {
    return selection
  }
  const account = accounts.find((entry) => entry.id === selection.id)
  return account ? { kind: 'account', account } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'account' ? `account:${selected.account.id}` : selected.kind)

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'account' ? selected.account.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft = selected.kind === 'account' ? draftOf(selected.account) : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const draftKeys = ['departmentId', 'typeNumber', 'accountNumber', 'description'] as const satisfies readonly (keyof Draft)[]

const hasChanges = (editing: Editing): boolean => draftKeys.some((key) => editing.draft[key] !== editing.original[key])

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Die Kontonummer ist Pflicht.
 * Die Längen begrenzen die Eingabefelder; alle übrigen Regeln (eindeutige Kontonummer je
 * Bereich und Typ) prüft die API.
 */
function checkDraft(draft: Draft): FieldErrors {
  const errors: FieldErrors = {}
  if (draft.accountNumber.trim() === '') {
    errors.AccountNumber = 'Bitte eine Kontonummer eingeben.'
  }
  return errors
}

/** Feldname der API zu einem Feld des Formulars. */
const propertyOf: Record<keyof Draft, string> = {
  departmentId: 'DepartmentId',
  typeNumber: 'TypeNumber',
  accountNumber: 'AccountNumber',
  description: 'Description',
}

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = {
  DepartmentId: 'ledger-department',
  TypeNumber: 'ledger-type',
  AccountNumber: 'ledger-number',
  Description: 'ledger-description',
}

const compareText = (a: string, b: string): number => (a < b ? -1 : a > b ? 1 : 0)

/** Reihenfolge der Liste wie in der API: nach Kontonummer, dann Beschreibung. */
const inListOrder = (a: LedgerAccount, b: LedgerAccount): number =>
  compareText(a.accountNumber, b.accountNumber) || a.description.localeCompare(b.description, 'de-CH', { sensitivity: 'accent' }) || compareText(a.id, b.id)

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Das Konto, das geändert wird; `null` für ein neues. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: LedgerAccountInput
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

export function LedgerAccountsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('finance.ledgeraccounts.edit')
  const canRemove = hasPermission('finance.ledgeraccounts.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: ledgerAccountsQueryKey,
    queryFn: ledgerAccountApi.list,
  })
  const accounts = data ?? noAccounts

  // Werte des Typs «Kontoart» aus der Maske «Typen»; verlangt nur eine Anmeldung.
  const {
    data: typeData,
    error: typeError,
    refetch: refetchTypes,
  } = useQuery({
    queryKey: typeLookupQueryKey(ledgerAccountTypeKey, typeLookupOptions),
    queryFn: () => typesApi.lookup(ledgerAccountTypeKey, typeLookupOptions),
  })
  const types = typeData ?? noTypes
  const typeNames = useMemo(() => new Map(types.map((type) => [type.number, type])), [types])

  // Bereiche aus der Maske «Bereich»; verlangt nur eine Anmeldung.
  const {
    data: departmentData,
    error: departmentError,
    refetch: refetchDepartments,
  } = useQuery({
    queryKey: departmentOptionsQueryKey,
    queryFn: () => departmentsApi.options(departmentOptionsParams),
  })
  const departments = departmentData ?? noDepartments
  const departmentNames = useMemo(() => new Map(departments.map((department) => [department.id, department])), [departments])

  /** Beschriftung einer Typnummer; eine Nummer ohne Wert in der Maske «Typen» bleibt als Nummer sichtbar. */
  const typeLabel = (typeNumber: number): string => {
    if (typeNumber === 0) {
      return ''
    }
    const type = typeNames.get(typeNumber)
    if (!type) {
      return `Typ ${typeNumber}`
    }
    return type.isDeleted ? `${type.name} (gelöscht)` : type.name
  }

  /** Beschriftung eines Bereichs; ein Bereich, den die Auswahl nicht kennt, bleibt als Hinweis sichtbar. */
  const departmentLabel = (departmentId: string | null): string => {
    if (departmentId === null || departmentId === '') {
      return ''
    }
    const department = departmentNames.get(departmentId)
    if (!department) {
      return departmentData === undefined ? '…' : '(unbekannter Bereich)'
    }
    return department.isDeleted ? `${department.name} (gelöscht)` : department.name
  }

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, accounts), [selection, accounts])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'account' && selected.kind === 'none'

  // Das Formular folgt der Auswahl und dem geladenen Stand – ausser es enthält Änderungen: Die
  // überschreibt ein neu geladener Stand nie; stattdessen erscheint unten ein Hinweis. Das wird
  // beim Rendern selbst nachgeführt, damit Formular und Auswahl keinen Durchgang lang auseinanderfallen.
  const loadedVersion = versionOf(selected)
  let editing = storedEditing
  if (editing.key !== keyOf(selected) || (editing.version !== loadedVersion && !hasChanges(editing))) {
    editing = startEditing(selected)
    setEditing(editing)
  }
  const draft = editing.draft

  const isEditing = selected.kind !== 'none'
  const isNew = selected.kind === 'new'
  const isDirty = isEditing && (isNew || hasChanges(editing))
  /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = editing.version !== loadedVersion

  /** Verwirft die Eingaben: Das Formular zeigt wieder, womit es gefüllt wurde. */
  const discardChanges = useCallback(() => setEditing((current) => ({ ...current, draft: current.original })), [])

  const select = useCallback(
    (next: Selection) => {
      if (isDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
        return
      }
      setError(null)
      setFieldErrors(noFieldErrors)
      // Auch wenn derselbe Eintrag erneut gewählt wird, sind die Eingaben damit verworfen.
      discardChanges()
      setSelection(next)
    },
    [isDirty, discardChanges],
  )

  /** Die Auswahllisten anderer Masken beruhen auf denselben Konten und gelten nach einer Änderung als veraltet. */
  const invalidateOptions = () => void queryClient.invalidateQueries({ queryKey: [...ledgerAccountsQueryKey, 'options'] })

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob): Promise<LedgerAccount> =>
      id === null ? ledgerAccountApi.create(input) : ledgerAccountApi.update(id, version, input),
    onSuccess: (account) => {
      queryClient.setQueryData<LedgerAccount[]>(ledgerAccountsQueryKey, (list = []) =>
        [...list.filter((entry) => entry.id !== account.id), account].sort(inListOrder),
      )
      invalidateOptions()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'account', id: account.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'account', account }))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await ledgerAccountApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<LedgerAccount[]>(ledgerAccountsQueryKey, (list = []) => list.filter((entry) => entry.id !== id))
      invalidateOptions()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'account' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Konto gewählt oder neu ist.
    if (!canSave) {
      return
    }
    const values = editing.draft
    const errors = checkDraft(values)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
      return
    }
    startSave({
      id: selected.kind === 'account' ? selected.account.id : null,
      version: editing.version,
      input: {
        accountNumber: values.accountNumber.trim(),
        description: values.description.trim(),
        typeNumber: values.typeNumber,
        departmentId: values.departmentId === '' ? null : values.departmentId,
      },
    })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'account' || !canDelete) {
      return
    }
    const label = selected.account.accountNumber || selected.account.description || '(ohne Kontonummer)'
    if (window.confirm(`Soll das Buchungskonto «${label}» gelöscht werden?`)) {
      remove.mutate({ id: selected.account.id, version: editing.version })
    }
  }

  /**
   * Lädt den aktuellen Stand und verwirft die Eingaben. Die Eingaben werden zuerst verworfen; ein
   * Formular ohne Änderungen übernimmt den neu geladenen Stand von selbst (siehe oben). Nach dem
   * Laden muss darum nichts mehr gesetzt werden – und nichts kann dabei veraltet sein.
   */
  const reload = () => {
    setError(null)
    setFieldErrors(noFieldErrors)
    discardChanges()
    if (selection.kind === 'new') {
      // Ein neues, noch nicht gespeichertes Konto besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetch()
    void refetchTypes()
    void refetchDepartments()
  }

  const onRefresh = () => {
    if (isDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
      return
    }
    reload()
  }

  // Ctrl+S speichert wie im Original – nur in der sichtbaren Maske, nicht in ausgeblendeten Registerkarten.
  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
        event.preventDefault()
        onSave()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active, onSave])

  // Dem Rahmen melden, ob es nicht gespeicherte Änderungen gibt: Er fragt damit vor dem
  // Schliessen der Registerkarte und vor dem Abmelden nach.
  useEffect(() => {
    onDirtyChange?.(isDirty)
  }, [isDirty, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])

  // Das Original speichert beim Schliessen der Maske (Aktion «Closing»). Hier fragt der Rahmen
  // nach; beim Verlassen oder Schliessen der Seite übernimmt das die Rückfrage des Browsers.
  useEffect(() => {
    if (!isDirty) {
      return
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [isDirty])

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, [key]: value } }))
    // Die eigene Meldung zu diesem Feld gilt für die alte Eingabe.
    const property = propertyOf[key]
    if (fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }
  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(property)

  // Auswahl des Typs: die aktiven Werte. Trägt das Konto eine Nummer, die es dort nicht (mehr)
  // gibt, bleibt sie als eigener Eintrag wählbar – sonst ginge sie beim Speichern still verloren.
  // Dasselbe gilt für einen gelöschten oder unbekannten Bereich.
  const activeTypes = types.filter((type) => !type.isDeleted)
  const draftTypeListed = draft.typeNumber === 0 || activeTypes.some((type) => type.number === draft.typeNumber)
  const activeDepartments = departments.filter((department) => !department.isDeleted)
  const draftDepartmentListed = draft.departmentId === '' || activeDepartments.some((department) => department.id === draft.departmentId)

  const title =
    selected.kind === 'new' ? 'Neues Buchungskonto'
    : selected.kind === 'account' ? selected.account.accountNumber || '(ohne Kontonummer)'
    : 'Kein Buchungskonto gewählt'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Buchungskonto</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => select({ kind: 'new' })} disabled={busy || !canEdit}>
          Neu
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="save" onClick={onSave} disabled={!canSave} primary title="Speichern (Ctrl+S)">
          {save.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarButton icon="trash" danger onClick={onDelete} disabled={!canDelete}>
          {remove.isPending ? 'Löscht …' : 'Löschen'}
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || isFetching}>
          {isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      {(error ?? loadError) && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(error ?? (loadError as Error)).message}</p>
          {error && error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {error?.isConflict && !outdated && selected.kind === 'account' && (
            <BannerAction onClick={reload}>
              Aktuellen Stand laden (Eingaben verwerfen)
            </BannerAction>
          )}
        </Banner>
      )}

      {typeError && (
        <Banner tone="warning" role="alert" action={<BannerAction onClick={() => void refetchTypes()}>Erneut laden</BannerAction>}>
          <p>
            <span className="font-medium">Die Typen der Buchungskonten konnten nicht geladen werden.</span> Typen erscheinen als Nummer; die Auswahl ist
            unvollständig.
          </p>
        </Banner>
      )}

      {departmentError && (
        <Banner tone="warning" role="alert" action={<BannerAction onClick={() => void refetchDepartments()}>Erneut laden</BannerAction>}>
          <p>
            <span className="font-medium">Die Bereiche konnten nicht geladen werden.</span> Die Auswahl des Bereichs ist unvollständig.
          </p>
        </Banner>
      )}

      {outdated && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Der Datensatz wurde inzwischen geändert.</p>
          <p className="text-xs">Die eigenen Eingaben beruhen auf dem früheren Stand und sind nicht überschrieben worden.</p>
          <BannerAction onClick={reload} disabled={busy}>
            Aktuellen Stand laden (Eingaben verwerfen)
          </BannerAction>
        </Banner>
      )}

      {recordGone && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => setSelection({ kind: 'none' })}>Schliessen</BannerAction>}>
          <p className="font-medium">Der gewählte Datensatz ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      <Panel
        as="form"
        onSubmit={(event) => {
          event.preventDefault()
          onSave()
        }}
      >
        <PaneTitle>{title}</PaneTitle>
        <FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit} className="max-w-3xl">
          <Label htmlFor="ledger-department">Bereich</Label>
          <Field error={fieldError('DepartmentId')}>
            <Select
              id="ledger-department"
              className="max-w-64"
              value={draft.departmentId}
              onChange={(event) => set('departmentId', event.target.value)}
            >
              <option value="">(kein Bereich)</option>
              {!draftDepartmentListed && <option value={draft.departmentId}>{departmentLabel(draft.departmentId)}</option>}
              {activeDepartments.map((department) => (
                <option key={department.id} value={department.id}>
                  {department.name}
                </option>
              ))}
            </Select>
          </Field>
          <Label htmlFor="ledger-type">Typ</Label>
          <Field error={fieldError('TypeNumber')}>
            <Select
              id="ledger-type"
              className="max-w-64"
              value={draft.typeNumber}
              onChange={(event) => set('typeNumber', Number(event.target.value))}
            >
              <option value={0}>(kein Typ)</option>
              {!draftTypeListed && <option value={draft.typeNumber}>{typeLabel(draft.typeNumber)}</option>}
              {activeTypes.map((type) => (
                <option key={type.id} value={type.number}>
                  {type.name}
                </option>
              ))}
            </Select>
          </Field>
          <Label htmlFor="ledger-number" required>Konto Nr.</Label>
          <Field error={fieldError('AccountNumber')}>
            <TextInput
              id="ledger-number"
              className="max-w-48"
              maxLength={ledgerAccountLimits.accountNumber}
              aria-required="true"
              aria-invalid={fieldError('AccountNumber') !== undefined}
              value={draft.accountNumber}
              onChange={(event) => set('accountNumber', event.target.value)}
            />
          </Field>
          <Label htmlFor="ledger-description">Beschreibung</Label>
          <Field error={fieldError('Description')}>
            <TextInput
              id="ledger-description"
              maxLength={ledgerAccountLimits.description}
              aria-invalid={fieldError('Description') !== undefined}
              value={draft.description}
              onChange={(event) => set('description', event.target.value)}
            />
          </Field>
        </FormGrid>
        {/* Enter in einem Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
        <button type="submit" hidden disabled={!canSave} />
      </Panel>

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th className="w-48">Typ</Th>
              <Th className="w-40">Konto Nr.</Th>
              <Th className="w-56">Bereich</Th>
              <Th>Beschreibung</Th>
            </tr>
          </TableHead>
          <tbody>
            {accounts.map((account) => {
              const isSelected = selected.kind === 'account' && selected.account.id === account.id
              return (
                <Tr key={account.id} selected={isSelected}>
                  <Td>{typeLabel(account.typeNumber)}</Td>
                  <Td flush>
                    {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                    <CellButton selected={isSelected} className="tabular-nums" onClick={() => select({ kind: 'account', id: account.id })}>
                      {account.accountNumber || <span className="text-ink-subtle">(ohne Kontonummer)</span>}
                    </CellButton>
                  </Td>
                  <Td>{departmentLabel(account.departmentId)}</Td>
                  <Td>{account.description}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && !loadError && accounts.length === 0 && <ListMessage>Noch kein Buchungskonto erfasst.</ListMessage>}
      </ScrollArea>
    </Screen>
  )
}
