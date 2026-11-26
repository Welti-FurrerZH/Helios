import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { memo, useCallback, useDeferredValue, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Bar,
  Checkbox,
  Field,
  FieldHint,
  FormGrid,
  Label,
  ListMessage,
  Panel,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
  SearchInput,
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
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import { type DepartmentOption, departmentsApi } from '../departments/departmentsApi'
import { type Membership, membershipsApi, type RoleOption } from './membershipsApi'

// Maske «Firmenbenutzer» (Original: Context «UserCompany»).
// Oben das Formular des gewählten Firmenbenutzers, darunter die Liste aller Firmenbenutzer
// der Firma mit Suche. Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S) und immer
// der gewählte Datensatz. Das Feld «Bereich» ist wie im Original eine Auswahl aus den Bereichen
// der Firma; anders als dort darf es leer bleiben (die Sitzung hat dann keinen Bereich).

type Selection = { kind: 'none' } | { kind: 'existing'; id: string } | { kind: 'new' }

interface Draft {
  userId: string
  roleId: string
  /** Leer bedeutet «kein Bereich». */
  departmentId: string
  isAdministrator: boolean
  printer1: string
  printer2: string
  printer3: string
}

const listKey = ['systemadmin', 'memberships', 'list'] as const
const lookupsKey = ['systemadmin', 'memberships', 'lookups'] as const
// Eigener Schlüssel: die Auswahl der Bereiche wird hier nach jedem Speichern der Maske «Bereich»
// neu gebraucht und beim Aktualisieren dieser Maske neu geladen.
const departmentsKey = ['systemadmin', 'memberships', 'departments'] as const

const noMemberships: Membership[] = []
const noRoles: RoleOption[] = []
const noDepartments: DepartmentOption[] = []

/** Beschriftung eines Bereichs in Auswahl und Liste: «Nummer – Name». */
const departmentLabel = (department: { number: number | null; abbreviation: string; name: string }) => {
  const name = department.name || department.abbreviation
  return department.number === null ? name : name ? `${department.number} – ${name}` : String(department.number)
}

const emptyDraft = (): Draft => ({
  userId: '',
  roleId: '',
  departmentId: '',
  isAdministrator: false,
  printer1: '',
  printer2: '',
  printer3: '',
})

const draftOf = (membership: Membership): Draft => ({
  userId: membership.userId,
  roleId: membership.roleId,
  departmentId: membership.departmentId ?? '',
  isAdministrator: membership.isAdministrator,
  printer1: membership.printer1,
  printer2: membership.printer2,
  printer3: membership.printer3,
})

/** Reihenfolge der Liste wie im Original: nach Rolle, dann nach Anmeldename. */
const byRoleAndUser = (a: Membership, b: Membership) =>
  a.roleName.localeCompare(b.roleName, 'de-CH') || a.userName.localeCompare(b.userName, 'de-CH')

const nameOf = (entry: { userName: string; displayName: string }) =>
  entry.displayName && entry.displayName !== entry.userName ? `${entry.userName} – ${entry.displayName}` : entry.userName

/** Eingabefehler, den schon die Maske erkennt; gleiche Form wie ein Fehler der API. */
const missingInput = (property: string, message: string) =>
  new ApiError(400, 'helios.validation.failed', message, [{ code: 'helios.validation.required', message, property }])

const asApiError = (failure: unknown) => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const rowDomId = (id: string) => `membership-row-${id}`

export function MembershipsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Das Kennzeichen «Administrator» setzt und entfernt nur, wer es selbst trägt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('systemadmin.memberships.edit')
  const canRemove = hasPermission('systemadmin.memberships.delete')
  const isAdministrator = hasPermission('system.administrator')

  const {
    data: memberships = noMemberships,
    isLoading,
    isFetching,
    error: loadError,
    refetch,
  } = useQuery({ queryKey: listKey, queryFn: membershipsApi.list })
  const {
    data: lookups,
    isFetching: isFetchingLookups,
    error: lookupsError,
    refetch: refetchLookups,
  } = useQuery({ queryKey: lookupsKey, queryFn: membershipsApi.lookups })
  const {
    data: departments,
    isFetching: isFetchingDepartments,
    error: departmentsError,
    refetch: refetchDepartments,
  } = useQuery({ queryKey: departmentsKey, queryFn: () => departmentsApi.options() })

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [draft, setDraft] = useState<Draft>(emptyDraft)
  const [original, setOriginal] = useState<Draft>(emptyDraft)
  const [error, setError] = useState<ApiError | null>(null)
  const [search, setSearch] = useState('')
  // Die Liste folgt der Eingabe mit niedriger Priorität; das Suchfeld bleibt flüssig.
  const deferredSearch = useDeferredValue(search)

  const selectedId = selection.kind === 'existing' ? selection.id : null
  const selected = useMemo(
    () => (selectedId ? (memberships.find((entry) => entry.id === selectedId) ?? null) : null),
    [memberships, selectedId],
  )

  // Formular füllen, sobald sich die Auswahl oder der geladene Stand ändert.
  const selectionKey = selectedId ?? selection.kind
  const loadedVersion = selected?.version ?? 0
  useEffect(() => {
    const next = selected ? draftOf(selected) : emptyDraft()
    setDraft(next)
    setOriginal(next)
    // eslint-disable-next-line react-hooks/exhaustive-deps -- bewusst nur bei Auswahl- oder Versionswechsel
  }, [selectionKey, loadedVersion])

  const isNew = selection.kind === 'new'
  const isEditing = isNew || selected !== null
  const isDirty = isEditing && (isNew || JSON.stringify(draft) !== JSON.stringify(original))

  // Die Zuordnung eines Administrators ändert und löscht nur ein Administrator.
  const lockedForNonAdministrator = selected?.isAdministrator === true && !isAdministrator
  // Die eigene Zuordnung: Rolle, Bereich und «Administrator» bleiben, wie sie sind; Löschen geht nicht.
  const isOwn = selected?.isOwn === true

  const assignableUsers = lookups?.assignableUsers
  // Ein gewählter Benutzer, der inzwischen zugeordnet wurde, gilt als nicht gewählt.
  const chosenUserId = assignableUsers?.some((user) => user.id === draft.userId) ? draft.userId : ''

  // Die Rolle des gewählten Datensatzes steht immer zur Auswahl, auch wenn sie gelöscht ist
  // oder die Auswahlliste noch lädt.
  const roleOptions = useMemo(() => {
    const roles = lookups?.roles ?? noRoles
    if (!selected || roles.some((role) => role.id === selected.roleId)) {
      return roles
    }
    return [...roles, { id: selected.roleId, name: lookups ? `${selected.roleName} (gelöscht)` : selected.roleName }]
  }, [lookups, selected])

  // Der Bereich des gewählten Datensatzes steht immer zur Auswahl, auch wenn er gelöscht ist
  // oder die Auswahlliste noch lädt.
  const departmentOptions = useMemo(() => {
    const options = (departments ?? noDepartments).map((department) => ({ id: department.id, label: departmentLabel(department) }))
    if (!selected?.departmentId || options.some((option) => option.id === selected.departmentId)) {
      return options
    }
    const label = departmentLabel({
      number: selected.departmentNumber,
      abbreviation: selected.departmentAbbreviation,
      name: selected.departmentName,
    })
    return [...options, { id: selected.departmentId, label: selected.isDepartmentDeleted ? `${label} (gelöscht)` : label }]
  }, [departments, selected])

  const select = useCallback(
    (next: Selection) => {
      if (isDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
        return
      }
      setError(null)
      setSelection(next)
    },
    [isDirty],
  )
  const selectExisting = useCallback((id: string) => select({ kind: 'existing', id }), [select])

  const save = useMutation({
    mutationFn: async (): Promise<Membership> => {
      const input = {
        roleId: draft.roleId,
        departmentId: draft.departmentId === '' ? null : draft.departmentId,
        isAdministrator: draft.isAdministrator,
        printer1: draft.printer1,
        printer2: draft.printer2,
        printer3: draft.printer3,
      }
      return selected ? membershipsApi.update(selected.id, selected.version, input) : membershipsApi.create({ userId: chosenUserId, ...input })
    },
    onSuccess: (membership) => {
      queryClient.setQueryData<Membership[]>(listKey, (list = []) =>
        [...list.filter((entry) => entry.id !== membership.id), membership].sort(byRoleAndUser),
      )
      // Wer zugeordnet ist, steht nicht mehr zur Auswahl.
      void queryClient.invalidateQueries({ queryKey: lookupsKey })
      setError(null)
      setSelection({ kind: 'existing', id: membership.id })
      // Das Formular zeigt den gespeicherten Stand, auch wenn sich die Versionsmarke nicht
      // geändert hat (z. B. wenn nur Leerraum am Rand eines Druckernamens entfiel).
      const stored = draftOf(membership)
      setDraft(stored)
      setOriginal(stored)
    },
    onError: (failure) => setError(asApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async (target: Membership): Promise<string> => {
      await membershipsApi.remove(target.id, target.version)
      return target.id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<Membership[]>(listKey, (list = []) => list.filter((entry) => entry.id !== id))
      // Der Benutzer lässt sich danach wieder zuordnen.
      void queryClient.invalidateQueries({ queryKey: lookupsKey })
      setError(null)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(asApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const formReadOnly = !isEditing || busy || !canEdit || lockedForNonAdministrator
  const canSave = isDirty && !busy && canEdit && !lockedForNonAdministrator
  const canDelete = selected !== null && !busy && canRemove && !lockedForNonAdministrator && !isOwn

  const saveNow = save.mutate
  const onSave = useCallback(() => {
    if (!canSave) {
      return
    }
    if (isNew && !chosenUserId) {
      setError(missingInput('UserId', 'Bitte einen Benutzer wählen.'))
      return
    }
    if (!draft.roleId) {
      setError(missingInput('RoleId', 'Bitte eine Rolle wählen.'))
      return
    }
    saveNow()
  }, [canSave, isNew, chosenUserId, draft.roleId, saveNow])

  const onDelete = () => {
    if (!selected) {
      return
    }
    const question =
      `Soll die Zuordnung von «${selected.userName}» zur Firma gelöscht werden? ` +
      'Der Benutzer selbst bleibt bestehen, kann in dieser Firma aber sofort nicht mehr arbeiten.'
    if (window.confirm(question)) {
      remove.mutate(selected)
    }
  }

  const reload = () => Promise.all([refetch(), refetchLookups(), refetchDepartments()])

  const onRefresh = async () => {
    if (isDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
      return
    }
    setError(null)
    // Zuerst die Eingaben verwerfen; bringt das Laden einen neueren Stand, füllt er das Formular danach neu.
    setDraft(original)
    await reload()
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

  // Rückfrage des Browsers beim Verlassen oder Schliessen der Seite (Original: Aktion «Closing»).
  useEffect(() => {
    if (!isDirty) {
      return
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [isDirty])

  // Den gewählten Datensatz in der Liste sichtbar halten, z. B. nach dem Zuordnen.
  useEffect(() => {
    if (selectedId) {
      document.getElementById(rowDomId(selectedId))?.scrollIntoView({ block: 'nearest' })
    }
  }, [selectedId])

  // Suche über Anmeldename, Name, Rolle und Bereich; mehrere Wörter müssen alle vorkommen.
  const searchable = useMemo(
    () =>
      memberships.map((entry) => ({
        entry,
        text: `${entry.userName}\n${entry.displayName}\n${entry.roleName}\n${entry.departmentName}\n${entry.departmentAbbreviation}`.toLocaleLowerCase('de-CH'),
      })),
    [memberships],
  )
  const visible = useMemo(() => {
    const terms = deferredSearch.toLocaleLowerCase('de-CH').split(/\s+/).filter(Boolean)
    return terms.length === 0
      ? memberships
      : searchable.filter(({ text }) => terms.every((term) => text.includes(term))).map(({ entry }) => entry)
  }, [deferredSearch, memberships, searchable])

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) => setDraft((current) => ({ ...current, [key]: value }))
  const fieldError = (property: string) => error?.messageFor(property)
  const shownError = error ?? loadError ?? lookupsError ?? departmentsError

  const title = isNew ? 'Neuer Firmenbenutzer' : selected ? nameOf(selected) : 'Kein Firmenbenutzer gewählt'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Firmenbenutzer</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => select({ kind: 'new' })} disabled={busy || !canEdit || isNew}>
          Neu
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="save" onClick={onSave} disabled={!canSave} primary title="Speichern (Ctrl+S)">
          {save.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarButton
          icon="trash"
          danger
          onClick={onDelete}
          disabled={!canDelete}
          title={isOwn ? 'Die eigene Zuordnung lässt sich nicht löschen' : undefined}
        >
          Löschen
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="refresh" onClick={() => void onRefresh()} disabled={busy || isFetching || isFetchingLookups || isFetchingDepartments}>
          {isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      {shownError && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{shownError.message}</p>
          {error && error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {error?.isConflict && (
            <BannerAction onClick={() => void reload().then(() => setError(null))}>
              Aktuellen Stand laden
            </BannerAction>
          )}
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
        <FormGrid as="fieldset" disabled={formReadOnly} className="max-w-4xl grid-cols-[auto_1fr_auto_1fr]">
          <Label htmlFor="mem-user">Benutzer</Label>
          <Field error={fieldError('UserId')}>
            {isNew ? (
              <Select id="mem-user" value={chosenUserId} onChange={(event) => set('userId', event.target.value)}>
                <option value="">– bitte wählen –</option>
                {assignableUsers?.map((user) => (
                  <option key={user.id} value={user.id}>
                    {nameOf(user)}
                    {user.isLocked ? ' (gesperrt)' : ''}
                  </option>
                ))}
              </Select>
            ) : (
              <TextInput id="mem-user" readOnly value={selected ? nameOf(selected) : ''} />
            )}
            {isNew && assignableUsers?.length === 0 && (
              <FieldHint>
                Alle Benutzer sind bereits einer Firma zugeordnet. Neue Benutzer werden in der Maske «Benutzer» angelegt.
              </FieldHint>
            )}
            {selected?.isUserDeleted && <FieldHint tone="warning">Dieser Benutzer ist gelöscht.</FieldHint>}
            {selected?.isUserLocked && !selected.isUserDeleted && <FieldHint tone="warning">Dieser Benutzer ist gesperrt.</FieldHint>}
          </Field>
          <Label htmlFor="mem-role">Rolle</Label>
          <Field error={fieldError('RoleId')}>
            <Select id="mem-role" disabled={isOwn} value={draft.roleId} onChange={(event) => set('roleId', event.target.value)}>
              <option value="">– bitte wählen –</option>
              {roleOptions.map((role) => (
                <option key={role.id} value={role.id}>
                  {role.name}
                </option>
              ))}
            </Select>
          </Field>

          <Label htmlFor="mem-department">Bereich</Label>
          <Field error={fieldError('DepartmentId')}>
            <Select
              id="mem-department"
              disabled={isOwn}
              value={draft.departmentId}
              onChange={(event) => set('departmentId', event.target.value)}
            >
              <option value="">– kein Bereich –</option>
              {departmentOptions.map((department) => (
                <option key={department.id} value={department.id}>
                  {department.label}
                </option>
              ))}
            </Select>
            {selected?.isDepartmentDeleted && draft.departmentId === selected.departmentId && (
              <FieldHint tone="warning">Dieser Bereich ist gelöscht; der Benutzer arbeitet ohne Bereich.</FieldHint>
            )}
          </Field>
          <span />
          <span />

          <Label htmlFor="mem-printer1">1. Drucker</Label>
          <Field error={fieldError('Printer1')}>
            <TextInput
              id="mem-printer1"
              maxLength={printerMaxLength}
              placeholder={printerPlaceholder}
              value={draft.printer1}
              onChange={(event) => set('printer1', event.target.value)}
            />
          </Field>
          <Label htmlFor="mem-printer2">2. Drucker</Label>
          <Field error={fieldError('Printer2')}>
            <TextInput
              id="mem-printer2"
              maxLength={printerMaxLength}
              placeholder={printerPlaceholder}
              value={draft.printer2}
              onChange={(event) => set('printer2', event.target.value)}
            />
          </Field>

          <Label htmlFor="mem-printer3">3. Drucker</Label>
          <Field error={fieldError('Printer3')}>
            <TextInput
              id="mem-printer3"
              maxLength={printerMaxLength}
              placeholder={printerPlaceholder}
              value={draft.printer3}
              onChange={(event) => set('printer3', event.target.value)}
            />
          </Field>
          <span />
          <Field error={fieldError('IsAdministrator')}>
            <Checkbox
              className="mt-1.5"
              title={isAdministrator ? undefined : 'Nur ein Administrator setzt oder entfernt dieses Kennzeichen'}
              disabled={isOwn || !isAdministrator}
              checked={draft.isAdministrator}
              onChange={(checked) => set('isAdministrator', checked)}
            >
              Administrator
            </Checkbox>
          </Field>
        </FormGrid>
        {lockedForNonAdministrator && (
          <FieldHint className="mt-2">Die Zuordnung eines Administrators kann nur ein Administrator ändern oder löschen.</FieldHint>
        )}
        {isOwn && !lockedForNonAdministrator && (
          <FieldHint className="mt-2">
            Das ist Ihre eigene Zuordnung: Rolle, Bereich und «Administrator» lassen sich nicht ändern, und sie lässt sich nicht löschen.
          </FieldHint>
        )}
      </Panel>

      <Bar>
        <Label htmlFor="mem-search">Suche</Label>
        <SearchInput
          id="mem-search"
          type="search"
          className="max-w-sm"
          placeholder="Benutzer, Name, Rolle oder Bereich"
          value={search}
          onChange={(event) => setSearch(event.target.value)}
        />
        <span className="text-xs tabular-nums text-ink-subtle">
          {visible.length === memberships.length ? `${memberships.length} Firmenbenutzer` : `${visible.length} von ${memberships.length} Firmenbenutzern`}
        </span>
      </Bar>

      <ScrollArea>
        <MembershipTable rows={visible} selectedId={selectedId} onSelect={selectExisting} />
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && !loadError && memberships.length === 0 && <ListMessage>Dieser Firma ist noch kein Benutzer zugeordnet.</ListMessage>}
        {memberships.length > 0 && visible.length === 0 && <ListMessage>Kein Firmenbenutzer passt zur Suche.</ListMessage>}
      </ScrollArea>
    </Screen>
  )
}

// Länge wie in der API (Altsystem: nvarchar(100)).
const printerMaxLength = 100
const printerPlaceholder = 'Drucker der Firma'

// Die Liste hat mehrere hundert Zeilen. Tabelle und Zeilen sind deshalb eigene, gemerkte
// Komponenten: Tippen im Formular zeichnet die Liste nicht neu, und ein Wechsel der Auswahl
// zeichnet nur die beiden betroffenen Zeilen.
const MembershipTable = memo(function MembershipTable(props: {
  rows: Membership[]
  selectedId: string | null
  onSelect: (id: string) => void
}) {
  return (
    <Table singleLine>
      <TableHead>
        <tr>
          <Th className="w-40">Benutzer</Th>
          <Th>Name</Th>
          <Th className="w-36">Rolle</Th>
          <Th>Bereich</Th>
          <Th className="w-28">Administrator</Th>
          <Th>1. Drucker</Th>
          <Th>2. Drucker</Th>
          <Th>3. Drucker</Th>
        </tr>
      </TableHead>
      <tbody>
        {props.rows.map((entry) => (
          <MembershipRowView key={entry.id} entry={entry} selected={entry.id === props.selectedId} onSelect={props.onSelect} />
        ))}
      </tbody>
    </Table>
  )
})

const MembershipRowView = memo(function MembershipRowView(props: { entry: Membership; selected: boolean; onSelect: (id: string) => void }) {
  const { entry, selected, onSelect } = props
  const state = entry.isUserDeleted ? 'gelöscht' : entry.isUserLocked ? 'gesperrt' : null
  return (
    <Tr id={rowDomId(entry.id)} aria-selected={selected} selected={selected} focusable onClick={() => onSelect(entry.id)}>
      <Td>
        {entry.userName}
        {state && <span className="ml-2 text-xs text-ink-subtle">({state})</span>}
      </Td>
      <Td>{entry.displayName === entry.userName ? '' : entry.displayName}</Td>
      <Td>{entry.roleName}</Td>
      <Td>
        {entry.departmentId ? departmentLabel({ number: entry.departmentNumber, abbreviation: entry.departmentAbbreviation, name: entry.departmentName }) : ''}
        {entry.isDepartmentDeleted && <span className="ml-2 text-xs text-ink-subtle">(gelöscht)</span>}
      </Td>
      <Td>{entry.isAdministrator ? 'Ja' : ''}</Td>
      <Td>{entry.printer1}</Td>
      <Td>{entry.printer2}</Td>
      <Td>{entry.printer3}</Td>
    </Tr>
  )
})
