import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Fragment, memo, type ReactNode, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { menuQueryKey } from '../../../app/navigationApi'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Badge,
  Banner,
  BannerAction,
  Bar,
  Checkbox,
  Fieldset,
  Label,
  ListMessage,
  MainPane,
  PaneTitle,
  RowHeader,
  Screen,
  ScreenTitle,
  ScrollArea,
  SearchInput,
  SegmentedControl,
  SidePane,
  Split,
  Table,
  TableHead,
  Td,
  Th,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  ToolbarStatus,
  Tr,
  TreeItem,
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import {
  accessApi,
  type AccessEntry,
  type AccessMatrix,
  accessQueryKey,
  type AccessRights,
  type AccessRole,
  type AccessScreen,
} from './accessApi'

// Maske «Zugriffsberechtigung» (Original: Context «ContextAccess»).
// Zwei Sichten auf dieselben Daten, wie im Original: «je Rolle» (links die Rollen, rechts alle
// Masken) und «je Maske» (links das Menü, rechts alle Rollen). Änderungen werden über beide
// Sichten hinweg gesammelt und ausdrücklich gespeichert (Schaltfläche oder Ctrl+S), je
// geänderte Rolle mit einem Aufruf.

type Field = keyof AccessRights
type View = 'role' | 'screen'

/** Vorgemerkte Änderungen: Zelle (Rolle und Maske) → gewünschte Schalter. Enthält nur Zellen, die vom gespeicherten Stand abweichen. */
type Edits = ReadonlyMap<string, AccessRights>

/** Weshalb eine Zeile nicht bearbeitet werden kann. */
type Lock = 'none' | 'readonly' | 'administrator'

interface Row {
  /** Schlüssel der Zelle (Rolle und Maske). */
  key: string
  label: string
  /** Zusatz hinter der Beschriftung, z. B. «eigene Rolle». */
  detail: string
  rights: AccessRights
  stored: AccessRights
  lock: Lock
  /** Eigene Rolle auf der Maske «Zugriffsberechtigung»: der Zugriff darf nicht verloren gehen. */
  guard: boolean
}

interface Failure {
  roleId: string
  roleName: string
  error: ApiError
}

const columns: readonly { field: Field; label: string }[] = [
  { field: 'isEnabled', label: 'Berechtigt' },
  { field: 'isVisible', label: 'Sichtbar' },
  { field: 'isReadOnly', label: 'Nur Lesen' },
  { field: 'canDelete', label: 'Löschen' },
]

/** Schlüssel der Maske «Zugriffsberechtigung» selbst. */
const accessScreenKey = 'ContextAccess'
const administratorPermission = 'system.administrator'
const editPermission = 'systemadmin.access.edit'

const noRights: AccessRights = { isEnabled: false, isVisible: false, isReadOnly: false, canDelete: false }
const noScreens: AccessScreen[] = []
const noRoles: AccessRole[] = []
const pathSeparator = ' › '

const cellKey = (roleId: string, screenKey: string) => `${roleId}|${screenKey}`

const splitKey = (key: string) => {
  const at = key.indexOf('|')
  return { roleId: key.slice(0, at), screenKey: key.slice(at + 1) }
}

const sameRights = (a: AccessRights, b: AccessRights) =>
  a.isEnabled === b.isEnabled && a.isVisible === b.isVisible && a.isReadOnly === b.isReadOnly && a.canDelete === b.canDelete

/** Mit diesen Schaltern lässt sich die Maske «Zugriffsberechtigung» bedienen. Dieselbe Regel prüft die API. */
const keepsAccessUsable = (rights: AccessRights) => rights.isEnabled && rights.isVisible && !rights.isReadOnly

/** Ob der Schalter in dieser Zeile auf `value` gestellt werden darf. */
const canToggle = (lock: Lock, guard: boolean, rights: AccessRights, field: Field, value: boolean) =>
  lock === 'none' && (!guard || keepsAccessUsable({ ...rights, [field]: value }))

/** Hinweis, wenn ein Schalter gesetzt werden kann, im Augenblick aber nichts bewirkt. */
const withoutEffect = (field: Field, rights: AccessRights): string | undefined => {
  if (field !== 'isEnabled' && field !== 'isVisible' && !rights.isEnabled) {
    return 'Ohne Wirkung, solange «Berechtigt» fehlt.'
  }
  if (field === 'canDelete' && rights.isReadOnly) {
    return 'Ohne Wirkung, solange «Nur Lesen» gesetzt ist.'
  }
  return undefined
}

/** Gespeicherter Stand als Nachschlagetabelle: Zelle → Schalter. */
function storedRights(roles: readonly AccessRole[]): ReadonlyMap<string, AccessRights> {
  const result = new Map<string, AccessRights>()
  for (const role of roles) {
    for (const entry of role.entries) {
      result.set(cellKey(role.id, entry.screenKey), entry)
    }
  }
  return result
}

/** Stellt einen Schalter in den genannten Zellen. Zellen, die danach dem gespeicherten Stand entsprechen, gelten nicht mehr als geändert. */
function withEdits(edits: Edits, stored: ReadonlyMap<string, AccessRights>, keys: readonly string[], field: Field, value: boolean): Edits {
  const next = new Map(edits)
  for (const key of keys) {
    const base = stored.get(key) ?? noRights
    const changed: AccessRights = { ...(next.get(key) ?? base), [field]: value }
    if (sameRights(changed, base)) {
      next.delete(key)
    } else {
      next.set(key, changed)
    }
  }
  return next
}

/** Überträgt vorgemerkte Änderungen auf einen neu geladenen Stand: was dort schon gilt oder nicht mehr vorkommt, entfällt. */
function rebase(edits: Edits, matrix: AccessMatrix): Edits {
  const stored = storedRights(matrix.roles)
  const next = new Map<string, AccessRights>()
  for (const [key, rights] of edits) {
    const base = stored.get(key)
    if (base && !sameRights(rights, base)) {
      next.set(key, rights)
    }
  }
  return next
}

const toApiError = (failure: unknown) => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

export function AccessPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar. Die Rechte der eigenen Rolle und die Rechte
  // auf den Masken der Benutzer- und Rechteverwaltung ändert nur, wer das Kennzeichen
  // «Administrator» trägt. Die API prüft beides noch einmal.
  const { hasPermission, refreshSession } = useAuth()
  const canEdit = hasPermission(editPermission)
  const isAdministrator = hasPermission(administratorPermission)

  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: accessQueryKey,
    queryFn: accessApi.matrix,
    // Beim Öffnen immer frisch laden, danach nur noch auf Wunsch: Ein stilles Nachladen tauschte
    // die Versionsmarken unter den vorgemerkten Änderungen aus, und eine zwischenzeitliche
    // Änderung durch jemand anderes bliebe beim Speichern unbemerkt.
    staleTime: Infinity,
    refetchOnMount: 'always',
    refetchOnReconnect: false,
  })

  const [view, setView] = useState<View>('role')
  const [roleId, setRoleId] = useState<string | null>(null)
  const [screenKey, setScreenKey] = useState<string | null>(null)
  const [filter, setFilter] = useState('')
  const [edits, setEdits] = useState<Edits>(() => new Map())
  const [saving, setSaving] = useState(false)
  const [failures, setFailures] = useState<Failure[]>([])
  const [notice, setNotice] = useState<string | null>(null)

  const screens = data?.screens ?? noScreens
  const roles = data?.roles ?? noRoles
  const ownRoleId = data?.ownRoleId ?? null
  const stored = useMemo(() => storedRights(roles), [roles])

  const selectedRole = roles.find((role) => role.id === roleId) ?? roles[0] ?? null
  const selectedScreen = screens.find((screen) => screen.key === screenKey) ?? screens[0] ?? null

  const isDirty = edits.size > 0

  /** Anzahl geänderter Zellen je Rolle und je Maske, für die Markierung in den Listen links. */
  const { changedByRole, changedByScreen } = useMemo(() => {
    const byRole = new Map<string, number>()
    const byScreen = new Map<string, number>()
    for (const key of edits.keys()) {
      const cell = splitKey(key)
      byRole.set(cell.roleId, (byRole.get(cell.roleId) ?? 0) + 1)
      byScreen.set(cell.screenKey, (byScreen.get(cell.screenKey) ?? 0) + 1)
    }
    return { changedByRole: byRole, changedByScreen: byScreen }
  }, [edits])

  const makeRow = useCallback(
    (role: AccessRole, screen: AccessScreen, label: string, detail: string): Row => {
      const key = cellKey(role.id, screen.key)
      const base = stored.get(key) ?? noRights
      const own = role.id === ownRoleId
      return {
        key,
        label,
        detail,
        rights: edits.get(key) ?? base,
        stored: base,
        lock: !canEdit ? 'readonly' : !isAdministrator && (own || screen.requiresAdministrator) ? 'administrator' : 'none',
        guard: own && screen.key === accessScreenKey,
      }
    },
    [stored, edits, ownRoleId, canEdit, isAdministrator],
  )

  const needle = filter.trim().toLocaleLowerCase('de-CH')

  /** Sicht «je Rolle»: die Masken der gewählten Rolle, in Menüreihenfolge und nach Menüpfad gruppiert. */
  const screenGroups = useMemo(() => {
    const groups: { title: string; rows: Row[] }[] = []
    if (view !== 'role' || !selectedRole) {
      return groups
    }
    for (const screen of screens) {
      if (needle && !screen.path.toLocaleLowerCase('de-CH').includes(needle)) {
        continue
      }
      const title = screen.menuPath.join(pathSeparator)
      let group = groups.at(-1)
      if (!group || group.title !== title) {
        group = { title, rows: [] }
        groups.push(group)
      }
      group.rows.push(makeRow(selectedRole, screen, screen.title, ''))
    }
    return groups
  }, [view, selectedRole, screens, needle, makeRow])

  /** Sicht «je Maske»: alle Rollen für die gewählte Maske. */
  const roleRows = useMemo(() => {
    if (view !== 'screen' || !selectedScreen) {
      return []
    }
    return roles
      .filter((role) => !needle || role.name.toLocaleLowerCase('de-CH').includes(needle))
      .map((role) => makeRow(role, selectedScreen, role.name, role.id === ownRoleId ? 'eigene Rolle' : ''))
  }, [view, selectedScreen, roles, needle, ownRoleId, makeRow])

  const visibleRows = useMemo(() => (view === 'role' ? screenGroups.flatMap((group) => group.rows) : roleRows), [view, screenGroups, roleRows])

  const toggle = useCallback(
    (key: string, field: Field, value: boolean) => {
      setNotice(null)
      setEdits((current) => withEdits(current, stored, [key], field, value))
    },
    [stored],
  )

  const setMany = useCallback(
    (keys: readonly string[], field: Field, value: boolean) => {
      setNotice(null)
      setEdits((current) => withEdits(current, stored, keys, field, value))
    },
    [stored],
  )

  const switchView = (next: View) => {
    setView(next)
    setFilter('')
  }

  const canSave = isDirty && !saving && canEdit && data !== undefined

  // Zwei Ctrl+S kurz nacheinander dürfen nicht zwei Speichervorgänge starten; der Zustand
  // `saving` gilt erst nach dem nächsten Zeichnen, die Marke hier sofort.
  const saveRunning = useRef(false)

  const onSave = useCallback(async () => {
    if (!canSave || !data || saveRunning.current) {
      return
    }
    saveRunning.current = true
    setSaving(true)
    setNotice(null)

    const byRole = new Map<string, AccessEntry[]>()
    for (const [key, rights] of edits) {
      const cell = splitKey(key)
      const entries = byRole.get(cell.roleId) ?? []
      entries.push({ screenKey: cell.screenKey, ...rights })
      byRole.set(cell.roleId, entries)
    }

    // Je geänderte Rolle ein Aufruf, nacheinander. Eine Rolle wird ganz oder gar nicht gespeichert;
    // scheitert eine, bleiben ihre Änderungen vorgemerkt und die übrigen Rollen werden trotzdem gespeichert.
    const saved = new Map<string, AccessRole>()
    const failed: Failure[] = []
    let stopped: ApiError | null = null
    for (const role of data.roles) {
      const entries = byRole.get(role.id)
      if (!entries) {
        continue
      }
      if (stopped) {
        failed.push({ roleId: role.id, roleName: role.name, error: stopped })
        continue
      }
      try {
        saved.set(role.id, await accessApi.updateRole(role.id, role.version, entries))
      } catch (failure) {
        const error = toApiError(failure)
        failed.push({ roleId: role.id, roleName: role.name, error })
        // Server nicht erreichbar oder Sitzung beendet: weitere Aufrufe scheiterten genauso.
        if (error.status === 0 || error.status === 401) {
          stopped = error
        }
      }
    }

    if (saved.size > 0) {
      queryClient.setQueryData<AccessMatrix>(accessQueryKey, (current) =>
        current ? { ...current, roles: current.roles.map((role) => saved.get(role.id) ?? role) } : current,
      )
      setEdits((current) => {
        const next = new Map(current)
        for (const key of current.keys()) {
          if (saved.has(splitKey(key).roleId)) {
            next.delete(key)
          }
        }
        return next
      })
      const names = [...saved.values()].map((role) => `«${role.name}»`)
      setNotice(
        `${names.length === 1 ? `Die Rechte der Rolle ${names[0]} sind` : `Die Rechte von ${names.length} Rollen sind`} gespeichert. ` +
          'Sie gelten ab der nächsten Aktion der betroffenen Benutzer.',
      )
      // Die eigene Rolle hat sich geändert: Rechte und Menü der laufenden Sitzung neu lesen.
      if (data.ownRoleId !== null && saved.has(data.ownRoleId)) {
        void refreshSession().catch(() => undefined)
        void queryClient.invalidateQueries({ queryKey: menuQueryKey })
      }
    }
    setFailures(failed)
    setSaving(false)
    saveRunning.current = false
  }, [canSave, data, edits, queryClient, refreshSession])

  const onRefresh = async () => {
    if (isDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
      return
    }
    setEdits(new Map())
    setFailures([])
    setNotice(null)
    await refetch()
  }

  /** Nach einem Konflikt: den aktuellen Stand laden und die eigenen Änderungen darauf vormerken. */
  const onReloadKeepingEdits = async () => {
    const result = await refetch()
    const fresh = result.data
    if (fresh) {
      setEdits((current) => rebase(current, fresh))
      setFailures([])
    }
  }

  // Ctrl+S speichert wie im Original – nur in der sichtbaren Maske, nicht in ausgeblendeten Registerkarten.
  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
        event.preventDefault()
        void onSave()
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

  // Das Original fragt beim Schliessen der Maske nach ungespeicherten Änderungen (Aktion «Closing»).
  // Im Browser übernimmt das die Rückfrage beim Verlassen oder Schliessen der Seite.
  useEffect(() => {
    if (!isDirty) {
      return
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [isDirty])

  const renderRow = (row: Row, indent: boolean) => (
    <AccessRow
      key={row.key}
      rowKey={row.key}
      label={row.label}
      detail={row.detail}
      rights={row.rights}
      stored={row.stored}
      lock={row.lock}
      guard={row.guard}
      indent={indent}
      onToggle={toggle}
    />
  )

  const hasConflict = failures.some((failure) => failure.error.isConflict)
  const heading = view === 'role' ? (selectedRole ? `Rolle «${selectedRole.name}»` : 'Keine Rolle') : (selectedScreen?.path ?? 'Keine Maske')

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Zugriffsberechtigung</ScreenTitle>
        <SegmentedControl
          aria-label="Sicht"
          className="shrink-0"
          value={view}
          onChange={switchView}
          items={[
            { value: 'role', label: 'je Rolle' },
            { value: 'screen', label: 'je Maske' },
          ]}
        />
        <ToolbarSeparator />
        <ToolbarButton icon="save" onClick={() => void onSave()} disabled={!canSave} primary title="Speichern (Ctrl+S)">
          {saving ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarButton icon="refresh" onClick={() => void onRefresh()} disabled={saving || isFetching}>
          {isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {isDirty && (
          <ToolbarStatus tone="warning">
            {edits.size === 1 ? '1 nicht gespeicherte Änderung' : `${edits.size} nicht gespeicherte Änderungen`} in{' '}
            {changedByRole.size === 1 ? '1 Rolle' : `${changedByRole.size} Rollen`}
          </ToolbarStatus>
        )}
      </Toolbar>

      <Legend showAdministratorHint={canEdit && !isAdministrator} />

      {loadError && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(loadError as Error).message}</p>
        </Banner>
      )}

      {failures.length > 0 && (
        <Banner tone="error" role="alert">
          <p className="font-medium">
            {failures.length === 1 ? 'Eine Rolle wurde nicht gespeichert.' : `${failures.length} Rollen wurden nicht gespeichert.`} Ihre Änderungen an
            diesen Rollen bleiben vorgemerkt.
          </p>
          <ul className="mt-1 list-inside list-disc text-xs">
            {failures.map((failure) => (
              <li key={failure.roleId}>
                <BannerAction
                  onClick={() => {
                    setRoleId(failure.roleId)
                    switchView('role')
                  }}
                >
                  {failure.roleName}
                </BannerAction>
                : {failure.error.message}
              </li>
            ))}
          </ul>
          {hasConflict && (
            <BannerAction disabled={isFetching} onClick={() => void onReloadKeepingEdits()}>
              Aktuellen Stand laden (die vorgemerkten Änderungen bleiben und lassen sich danach erneut speichern)
            </BannerAction>
          )}
        </Banner>
      )}

      {notice && (
        <Banner tone="success" role="status">
          <p>{notice}</p>
        </Banner>
      )}

      <Split>
        <SidePane as="nav" scroll aria-label={view === 'role' ? 'Rollen' : 'Masken'} className="w-72 py-2">
          {isLoading && <ListMessage loading>Lädt …</ListMessage>}
          {view === 'role' &&
            roles.map((role) => (
              <ListItem
                key={role.id}
                level={0}
                label={role.name || '(ohne Namen)'}
                hint={role.id === ownRoleId ? 'eigene Rolle' : undefined}
                changed={changedByRole.get(role.id) ?? 0}
                selected={selectedRole?.id === role.id}
                onClick={() => setRoleId(role.id)}
              />
            ))}
          {view === 'role' && !isLoading && data && roles.length === 0 && <ListMessage>Für diese Firma ist keine Rolle erfasst.</ListMessage>}
          {view === 'screen' && (
            <ScreenTree screens={screens} selectedKey={selectedScreen?.key ?? null} changedByScreen={changedByScreen} onSelect={setScreenKey} />
          )}
        </SidePane>

        <MainPane as="section">
          <Bar>
            <PaneTitle className="mb-0 min-w-0 truncate">{heading}</PaneTitle>
            <Label htmlFor="access-filter" className="ml-auto">
              Filter
            </Label>
            <SearchInput
              id="access-filter"
              className="w-56 shrink-0"
              value={filter}
              placeholder={view === 'role' ? 'Maske oder Menü' : 'Rolle'}
              onChange={(event) => setFilter(event.target.value)}
            />
          </Bar>

          <ScrollArea>
            {/* Während des Speicherns und Ladens sind alle Schalter gesperrt: so geht keine Änderung zwischen
                Senden und Antwort verloren, und niemand ändert einen Stand, der gerade ersetzt wird. */}
            <Fieldset disabled={saving || isFetching}>
              <Table dense>
                <TableHead>
                  <tr>
                    <Th scope="col">{view === 'role' ? 'Maske' : 'Rolle'}</Th>
                    {columns.map((column) => (
                      <Th key={column.field} scope="col" className="w-28 text-center">
                        <span className="block">{column.label}</span>
                        <BulkBox rows={visibleRows} field={column.field} scope="alle angezeigten Zeilen" columnLabel={column.label} onSetMany={setMany} />
                      </Th>
                    ))}
                  </tr>
                </TableHead>
                <tbody>
                  {view === 'role'
                    ? screenGroups.map((group, index) => (
                        <Fragment key={`${index}-${group.title}`}>
                          <Tr group>
                            <RowHeader group>{group.title || 'Ohne Menü'}</RowHeader>
                            {columns.map((column) => (
                              <Td key={column.field} className="text-center">
                                <BulkBox
                                  rows={group.rows}
                                  field={column.field}
                                  scope={`die Gruppe ${group.title || 'Ohne Menü'}`}
                                  columnLabel={column.label}
                                  onSetMany={setMany}
                                />
                              </Td>
                            ))}
                          </Tr>
                          {group.rows.map((row) => renderRow(row, true))}
                        </Fragment>
                      ))
                    : roleRows.map((row) => renderRow(row, false))}
                </tbody>
              </Table>
            </Fieldset>
            {data && visibleRows.length === 0 && <ListMessage>{needle ? 'Der Filter trifft auf keine Zeile zu.' : 'Keine Einträge.'}</ListMessage>}
          </ScrollArea>
        </MainPane>
      </Split>
    </Screen>
  )
}


/** Erklärt die vier Schalter. */
function Legend(props: { showAdministratorHint: boolean }) {
  return (
    <div className="border-b border-line bg-surface px-4 py-1.5 text-xs text-ink-muted">
      <dl className="flex flex-wrap gap-x-5 gap-y-0.5">
        <LegendItem term="Berechtigt">Die Maske darf geöffnet werden. Ohne Haken bei Berechtigt ist die Maske gesperrt.</LegendItem>
        <LegendItem term="Sichtbar">Der Menüpunkt wird angezeigt. Sichtbar steuert nur das Menü.</LegendItem>
        <LegendItem term="Nur Lesen">Neu, Speichern und Löschen sind gesperrt; im Dossier auch das Abschlussdatum.</LegendItem>
        <LegendItem term="Löschen">Datensätze dürfen gelöscht werden; im Dossier zusätzlich das Abschlussdatum ändern oder entfernen. Löschen wirkt nur ohne Nur Lesen.</LegendItem>
      </dl>
      <p className="mt-0.5 text-ink-subtle">
        Vier leere Schalter bedeuten: kein Zugriff. Das Kästchen unter einer Spaltenüberschrift und in einer Gruppenzeile setzt oder entfernt den
        Schalter in allen angezeigten Zeilen.
        {props.showAdministratorHint &&
          ' Die Rechte der eigenen Rolle und die Rechte auf Benutzer, Rolle, Firmenbenutzer und Zugriffsberechtigung ändert nur, wer das Kennzeichen «Administrator» trägt.'}
      </p>
    </div>
  )
}

function LegendItem(props: { term: string; children: ReactNode }) {
  return (
    <div className="flex gap-1">
      <dt className="font-semibold">{props.term}:</dt>
      <dd>{props.children}</dd>
    </div>
  )
}

/**
 * Eine Zeile mit den vier Schaltern. Die Eigenschaften sind einzeln übergeben und bleiben für
 * unveränderte Zeilen dieselben: nach einem Klick zeichnet React nur die betroffene Zeile neu.
 */
const AccessRow = memo(function AccessRow(props: {
  rowKey: string
  label: string
  detail: string
  rights: AccessRights
  stored: AccessRights
  lock: Lock
  guard: boolean
  indent?: boolean
  onToggle: (key: string, field: Field, value: boolean) => void
}) {
  const { rowKey, label, detail, rights, stored, lock, guard, indent, onToggle } = props
  const changed = !sameRights(rights, stored)
  return (
    <Tr tone={changed ? 'changed' : undefined}>
      <RowHeader>
        <div className={indent ? 'pl-3' : undefined}>
          {label}
          {detail && <span className="ml-2 text-xs text-ink-subtle">{detail}</span>}
          {lock === 'administrator' && (
            <span className="ml-2 text-xs text-ink-subtle" title="Nur mit dem Kennzeichen «Administrator» änderbar.">
              nur Administrator
            </span>
          )}
          {changed && (
            <Badge tone="warning" className="ml-2">
              geändert
            </Badge>
          )}
        </div>
      </RowHeader>
      {columns.map((column) => {
        const value = rights[column.field]
        const allowed = canToggle(lock, guard, rights, column.field, !value)
        const hint =
          lock === 'none' && !allowed
            ? 'Der eigenen Rolle lässt sich der Zugriff auf diese Maske nicht entziehen.'
            : withoutEffect(column.field, rights)
        return (
          <Td key={column.field} className="text-center" tone={value !== stored[column.field] ? 'changed' : undefined}>
            <Checkbox
              className={withoutEffect(column.field, rights) ? 'opacity-40' : undefined}
              checked={value}
              disabled={!allowed}
              title={hint}
              aria-label={`${column.label}: ${label}`}
              onChange={(checked) => onToggle(rowKey, column.field, checked)}
            />
          </Td>
        )
      })}
    </Tr>
  )
})

/**
 * Setzt oder entfernt einen Schalter in allen übergebenen Zeilen, soweit sie bearbeitet werden
 * dürfen. Zeigt an, ob der Schalter in allen (Haken), in einigen (Strich) oder in keiner Zeile gesetzt ist.
 */
function BulkBox(props: {
  rows: readonly Row[]
  field: Field
  columnLabel: string
  /** Worauf das Kästchen wirkt, z. B. «alle angezeigten Zeilen». */
  scope: string
  onSetMany: (keys: readonly string[], field: Field, value: boolean) => void
}) {
  const { rows, field, columnLabel, scope, onSetMany } = props

  const setCount = rows.filter((row) => row.rights[field]).length
  const all = rows.length > 0 && setCount === rows.length
  const some = setCount > 0 && !all

  const changeable = (value: boolean) =>
    rows.filter((row) => row.rights[field] !== value && canToggle(row.lock, row.guard, row.rights, field, value)).map((row) => row.key)
  const toSet = changeable(true)
  const toClear = changeable(false)
  // Solange sich noch etwas setzen lässt, setzt der Klick; sonst entfernt er.
  const setting = toSet.length > 0
  const keys = setting ? toSet : toClear

  const action = `«${columnLabel}» für ${scope} ${setting ? 'setzen' : 'entfernen'}`
  return (
    <Checkbox
      indeterminate={some}
      checked={all}
      disabled={keys.length === 0}
      title={action}
      aria-label={action}
      onChange={() => onSetMany(keys, field, setting)}
    />
  )
}

/** Sicht «je Maske», links: das Menü als Baum. Untermenüs sind Überschriften, Masken sind wählbar. */
function ScreenTree(props: {
  screens: readonly AccessScreen[]
  selectedKey: string | null
  changedByScreen: ReadonlyMap<string, number>
  onSelect: (key: string) => void
}) {
  const items: ReactNode[] = []
  let previous: readonly string[] = []
  for (const screen of props.screens) {
    // Überschriften für alle Stufen des Menüpfads, die sich gegenüber der vorherigen Maske geändert haben.
    let common = 0
    while (common < previous.length && common < screen.menuPath.length && previous[common] === screen.menuPath[common]) {
      common++
    }
    screen.menuPath.slice(common).forEach((title, offset) => {
      const level = common + offset
      items.push(
        <p
          key={`menu-${screen.key}-${level}`}
          className="pt-1.5 pr-3 pb-0.5 text-xs font-semibold uppercase tracking-wide text-ink-subtle"
          style={{ paddingLeft: `${1 + level}rem` }}
        >
          {title}
        </p>,
      )
    })
    previous = screen.menuPath
    items.push(
      <ListItem
        key={screen.key}
        level={screen.menuPath.length}
        label={screen.title}
        changed={props.changedByScreen.get(screen.key) ?? 0}
        selected={props.selectedKey === screen.key}
        onClick={() => props.onSelect(screen.key)}
      />,
    )
  }
  return <>{items}</>
}

function ListItem(props: { label: string; hint?: string; level: number; changed: number; selected: boolean; onClick: () => void }) {
  return (
    <TreeItem
      level={props.level}
      selected={props.selected}
      onClick={props.onClick}
      label={
        <>
          {props.label}
          {props.hint && <span className="ml-2 text-xs text-ink-subtle">{props.hint}</span>}
        </>
      }
      trailing={
        props.changed > 0 ? (
          <Badge tone="warning" title="Nicht gespeicherte Änderungen">
            {props.changed}
          </Badge>
        ) : undefined
      }
    />
  )
}
