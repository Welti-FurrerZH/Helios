import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { memo, useCallback, useDeferredValue, useEffect, useMemo, useRef, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  Bar,
  Button,
  FieldHint,
  Label,
  ListMessage,
  MainPane,
  Panel,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
  SearchInput,
  Select,
  SidePane,
  Split,
  Table,
  TableHead,
  Td,
  Th,
  Toolbar,
  ToolbarButton,
  ToolbarStatus,
  Tr,
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import { type Replacement, type ReplacementUser, replacementsApi, type UserReplacements } from './replacementsApi'

// Maske «Benutzer Stellvertreter / Gruppenleiter» (Original: Context «UserReplacement»).
// Links die Benutzer der Firma mit Suche, rechts die Benutzer, die der gewählte Benutzer
// vertritt: er sieht im Dashboard zusätzlich deren Offerten und Aufgaben. Hinzufügen und
// Entfernen speichern sofort; die Maske hat deshalb nie ungespeicherte Eingaben.

const usersKey = ['systemadmin', 'replacements', 'users'] as const
const userKey = (userId: string) => ['systemadmin', 'replacements', 'user', userId] as const

const noUsers: ReplacementUser[] = []
const noReplacements: Replacement[] = []

/** So viele Treffer zeigt die Auswahl «Hinzufügen» höchstens; die Suche grenzt weiter ein. */
const maxCandidates = 200

const nameOf = (entry: { userName: string; displayName: string }) =>
  entry.displayName && entry.displayName !== entry.userName ? `${entry.userName} – ${entry.displayName}` : entry.userName

const byUserName = (a: { userName: string }, b: { userName: string }) => a.userName.localeCompare(b.userName, 'de-CH')

/** Zustand eines Benutzers als Zusatz zum Namen; `null`, wenn es nichts zu sagen gibt. */
const stateOf = (entry: { isDeleted: boolean; isLocked: boolean; isFormerUser: boolean }) =>
  entry.isDeleted ? 'gelöscht' : entry.isFormerUser ? 'früherer Benutzer' : entry.isLocked ? 'gesperrt' : null

const asApiError = (failure: unknown) => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const termsOf = (search: string) => search.toLocaleLowerCase('de-CH').split(/\s+/).filter(Boolean)

const searchTextOf = (entry: { userName: string; displayName: string }) =>
  `${entry.userName}\n${entry.displayName}`.toLocaleLowerCase('de-CH')

const rowDomId = (id: string) => `replacement-user-row-${id}`

export function ReplacementsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht lässt sich niemand hinzufügen, ohne Löschrecht niemand entfernen.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canAdd = hasPermission('systemadmin.replacements.edit')
  const canRemove = hasPermission('systemadmin.replacements.delete')

  const {
    data: users = noUsers,
    isLoading,
    isFetching,
    error: loadError,
    refetch: refetchUsers,
  } = useQuery({ queryKey: usersKey, queryFn: replacementsApi.listUsers })

  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const [search, setSearch] = useState('')
  const [candidateSearch, setCandidateSearch] = useState('')
  const [candidateId, setCandidateId] = useState('')
  // Die Listen folgen der Eingabe mit niedriger Priorität; die Suchfelder bleiben flüssig.
  const deferredSearch = useDeferredValue(search)
  const deferredCandidateSearch = useDeferredValue(candidateSearch)

  const selectedUser = useMemo(() => (selectedId ? (users.find((user) => user.id === selectedId) ?? null) : null), [users, selectedId])

  const {
    data: detail,
    isLoading: isLoadingDetail,
    isFetching: isFetchingDetail,
    error: detailError,
    refetch: refetchDetail,
  } = useQuery({
    queryKey: userKey(selectedId ?? ''),
    queryFn: () => replacementsApi.forUser(selectedId ?? ''),
    enabled: selectedId !== null,
  })
  const replacements = detail?.replacements ?? noReplacements

  const select = useCallback((id: string) => {
    setError(null)
    setCandidateSearch('')
    setCandidateId('')
    setSelectedId(id)
  }, [])

  const add = useMutation({
    mutationFn: (input: { userId: string; representedUserId: string }) => replacementsApi.add(input.userId, input.representedUserId),
    onSuccess: (replacement) => {
      queryClient.setQueryData<UserReplacements>(userKey(replacement.userId), (current) =>
        current
          ? {
              user: { ...current.user, representedCount: current.user.representedCount + 1 },
              replacements: [...current.replacements.filter((entry) => entry.id !== replacement.id), replacement].sort(byUserName),
            }
          : current,
      )
      queryClient.setQueryData<ReplacementUser[]>(usersKey, (list) =>
        list?.map((user) => (user.id === replacement.userId ? { ...user, representedCount: user.representedCount + 1 } : user)),
      )
      setError(null)
      setCandidateId('')
      setCandidateSearch('')
    },
    onError: (failure) => {
      setError(asApiError(failure))
      // Bei einem Konflikt hat jemand anderes dasselbe Paar eingetragen: den Stand neu lesen.
      void queryClient.invalidateQueries({ queryKey: ['systemadmin', 'replacements'] })
    },
  })

  const remove = useMutation({
    mutationFn: async (target: Replacement): Promise<Replacement> => {
      await replacementsApi.remove(target.id)
      return target
    },
    onSuccess: (target) => {
      queryClient.setQueryData<UserReplacements>(userKey(target.userId), (current) =>
        current
          ? {
              user: { ...current.user, representedCount: Math.max(0, current.user.representedCount - 1) },
              replacements: current.replacements.filter((entry) => entry.id !== target.id),
            }
          : current,
      )
      setError(null)
      // Ein gelöschter oder nicht mehr zugeordneter Benutzer verschwindet mit seinem letzten
      // Eintrag aus der Liste; deshalb wird sie neu gelesen statt nur der Zähler angepasst.
      void queryClient.invalidateQueries({ queryKey: usersKey })
    },
    onError: (failure) => {
      setError(asApiError(failure))
      void queryClient.invalidateQueries({ queryKey: ['systemadmin', 'replacements'] })
    },
  })

  const busy = add.isPending || remove.isPending

  // Die Maske speichert sofort und meldet dem Rahmen deshalb nie ungespeicherte Eingaben.
  useEffect(() => {
    onDirtyChange?.(false)
  }, [onDirtyChange])

  // Wird die Registerkarte wieder sichtbar, kann sich der Kreis der Benutzer in den Masken
  // «Benutzer» und «Firmenbenutzer» geändert haben.
  const wasActive = useRef(active)
  useEffect(() => {
    if (active && !wasActive.current) {
      void queryClient.invalidateQueries({ queryKey: ['systemadmin', 'replacements'] })
    }
    wasActive.current = active
  }, [active, queryClient])

  // Verschwindet der gewählte Benutzer aus der Liste, ist nichts mehr gewählt.
  useEffect(() => {
    if (selectedId && !isLoading && !isFetching && !users.some((user) => user.id === selectedId)) {
      setSelectedId(null)
    }
  }, [selectedId, isLoading, isFetching, users])

  // Den gewählten Benutzer in der Liste sichtbar halten.
  useEffect(() => {
    if (selectedId) {
      document.getElementById(rowDomId(selectedId))?.scrollIntoView({ block: 'nearest' })
    }
  }, [selectedId])

  // Suche über Anmeldename und Name; mehrere Wörter müssen alle vorkommen.
  const searchable = useMemo(() => users.map((entry) => ({ entry, text: searchTextOf(entry) })), [users])
  const visible = useMemo(() => {
    const terms = termsOf(deferredSearch)
    return terms.length === 0 ? users : searchable.filter(({ text }) => terms.every((term) => text.includes(term))).map(({ entry }) => entry)
  }, [deferredSearch, users, searchable])

  // Zur Auswahl stehen die Benutzer der Firma, die sich hinzufügen lassen: ohne den gewählten
  // Benutzer selbst und ohne die, die er bereits vertritt.
  const candidates = useMemo(() => {
    if (!selectedId || !detail) {
      return []
    }
    const taken = new Set(replacements.map((entry) => entry.representedUserId))
    const terms = termsOf(deferredCandidateSearch)
    return searchable
      .filter(({ entry, text }) => entry.canBeAdded && entry.id !== selectedId && !taken.has(entry.id) && terms.every((term) => text.includes(term)))
      .map(({ entry }) => entry)
  }, [selectedId, detail, replacements, deferredCandidateSearch, searchable])
  const shownCandidates = candidates.length > maxCandidates ? candidates.slice(0, maxCandidates) : candidates
  // Ein gewählter Benutzer, der nicht mehr zur Auswahl steht, gilt als nicht gewählt. Passt
  // genau ein Benutzer zur Suche, ist er gewählt.
  const onlyCandidate = shownCandidates.length === 1 ? shownCandidates[0] : undefined
  const chosenCandidateId = shownCandidates.some((user) => user.id === candidateId) ? candidateId : (onlyCandidate?.id ?? '')

  // Ein gelöschter oder nicht mehr zugeordneter Benutzer erhält keine neuen Einträge.
  const selectedCanReceive = selectedUser !== null && selectedUser.isMember && !selectedUser.isDeleted
  const canAddNow = canAdd && selectedCanReceive && detail !== undefined && chosenCandidateId !== '' && !busy

  const onAdd = () => {
    if (canAddNow && selectedId) {
      add.mutate({ userId: selectedId, representedUserId: chosenCandidateId })
    }
  }

  const removeNow = remove.mutate
  const onRemove = useCallback(
    (target: Replacement) => {
      if (window.confirm(`Soll «${target.userName}» aus der Liste entfernt werden?`)) {
        removeNow(target)
      }
    },
    [removeNow],
  )

  const onRefresh = () => {
    setError(null)
    void refetchUsers()
    if (selectedId) {
      void refetchDetail()
    }
  }

  const shownError = error ?? loadError ?? (selectedId ? detailError : null)
  const selectedState = selectedUser ? stateOf(selectedUser) : null

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Benutzer Stellvertreter / Gruppenleiter</ScreenTitle>
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || isFetching || isFetchingDetail}>
          {isFetching || isFetchingDetail ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canAdd && !canRemove && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
      </Toolbar>

      {shownError && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{shownError.message}</p>
        </Banner>
      )}

      <Split>
        <SidePane as="section" className="w-2/5 min-w-72" aria-label="Benutzer der Firma">
          <Bar>
            <Label htmlFor="rep-search">Suche</Label>
            <SearchInput
              id="rep-search"
              type="search"
              placeholder="Benutzer oder Name"
              value={search}
              onChange={(event) => setSearch(event.target.value)}
            />
            <span className="whitespace-nowrap text-xs tabular-nums text-ink-subtle">
              {visible.length === users.length ? `${users.length} Benutzer` : `${visible.length} von ${users.length}`}
            </span>
          </Bar>
          <ScrollArea>
            <UserTable rows={visible} selectedId={selectedId} onSelect={select} />
            {isLoading && <ListMessage loading>Lädt …</ListMessage>}
            {!isLoading && !loadError && users.length === 0 && <ListMessage>Dieser Firma ist noch kein Benutzer zugeordnet.</ListMessage>}
            {users.length > 0 && visible.length === 0 && <ListMessage>Kein Benutzer passt zur Suche.</ListMessage>}
          </ScrollArea>
        </SidePane>

        <MainPane as="section" aria-label="Vertretene Benutzer">
          {selectedUser === null ? (
            <ListMessage>Bitte links einen Benutzer wählen.</ListMessage>
          ) : (
            <>
              <Panel>
                <PaneTitle className="mb-0">
                  {nameOf(selectedUser)}
                  {selectedState && <span className="ml-2 font-normal text-warning-text">({selectedState})</span>}
                </PaneTitle>
                <FieldHint>
                  Als Stellvertreter oder Gruppenleiter sieht dieser Benutzer im Dashboard zusätzlich zu den eigenen die Offerten und Aufgaben
                  der folgenden Benutzer.
                </FieldHint>

                {canAdd && selectedCanReceive && (
                  <form
                    className="mt-3 flex flex-wrap items-center gap-2"
                    onSubmit={(event) => {
                      event.preventDefault()
                      onAdd()
                    }}
                  >
                    <Label htmlFor="rep-candidate-search">Hinzufügen</Label>
                    <SearchInput
                      id="rep-candidate-search"
                      type="search"
                      className="max-w-48"
                      placeholder="Benutzer suchen"
                      value={candidateSearch}
                      disabled={busy}
                      onChange={(event) => setCandidateSearch(event.target.value)}
                    />
                    <Select
                      aria-label="Benutzer, der vertreten werden soll"
                      className="max-w-sm"
                      value={chosenCandidateId}
                      disabled={busy || shownCandidates.length === 0}
                      onChange={(event) => setCandidateId(event.target.value)}
                    >
                      <option value="">{shownCandidates.length === 0 ? '– kein Benutzer verfügbar –' : '– bitte wählen –'}</option>
                      {shownCandidates.map((user) => (
                        <option key={user.id} value={user.id}>
                          {nameOf(user)}
                        </option>
                      ))}
                    </Select>
                    <Button type="submit" variant="primary" icon="plus" disabled={!canAddNow}>
                      {add.isPending ? 'Speichert …' : 'Hinzufügen'}
                    </Button>
                    {candidates.length > maxCandidates && (
                      <span className="text-xs text-ink-subtle">
                        {maxCandidates} von {candidates.length} Benutzern – bitte die Suche eingrenzen.
                      </span>
                    )}
                  </form>
                )}
                {canAdd && !selectedCanReceive && (
                  <FieldHint tone="warning" className="mt-2">
                    {selectedUser.isFormerUser
                      ? 'Früherer Benutzer: er ist der Firma nicht mehr zugeordnet. Seine Einträge bleiben lesbar und lassen sich entfernen; neue erhält er nicht.'
                      : 'Dieser Benutzer ist gelöscht. Seine Einträge lassen sich nur noch entfernen.'}
                  </FieldHint>
                )}
              </Panel>

              <ScrollArea>
                <ReplacementTable rows={replacements} canRemove={canRemove} busy={busy} onRemove={onRemove} />
                {isLoadingDetail && <ListMessage loading>Lädt …</ListMessage>}
                {detail && replacements.length === 0 && <ListMessage>Dieser Benutzer vertritt niemanden.</ListMessage>}
              </ScrollArea>
            </>
          )}
        </MainPane>
      </Split>
    </Screen>
  )
}

// Die Liste hat mehrere hundert Zeilen. Tabelle und Zeilen sind deshalb eigene, gemerkte
// Komponenten: Tippen in einem Suchfeld der rechten Seite zeichnet die Liste nicht neu, und
// ein Wechsel der Auswahl zeichnet nur die beiden betroffenen Zeilen.
const UserTable = memo(function UserTable(props: { rows: ReplacementUser[]; selectedId: string | null; onSelect: (id: string) => void }) {
  return (
    <Table singleLine>
      <TableHead>
        <tr>
          <Th>Benutzer</Th>
          <Th>Name</Th>
          <Th className="w-20" numeric title="Anzahl der Benutzer, die er vertritt">
            Vertritt
          </Th>
        </tr>
      </TableHead>
      <tbody>
        {props.rows.map((entry) => (
          <UserRowView key={entry.id} entry={entry} selected={entry.id === props.selectedId} onSelect={props.onSelect} />
        ))}
      </tbody>
    </Table>
  )
})

const UserRowView = memo(function UserRowView(props: { entry: ReplacementUser; selected: boolean; onSelect: (id: string) => void }) {
  const { entry, selected, onSelect } = props
  const state = stateOf(entry)
  return (
    <Tr id={rowDomId(entry.id)} aria-selected={selected} focusable onClick={() => onSelect(entry.id)} selected={selected}>
      <Td>
        {entry.userName}
        {state && <span className="ml-2 text-xs text-ink-subtle">({state})</span>}
      </Td>
      <Td>{entry.displayName === entry.userName ? '' : entry.displayName}</Td>
      <Td numeric>{entry.representedCount > 0 ? entry.representedCount : ''}</Td>
    </Tr>
  )
})

const ReplacementTable = memo(function ReplacementTable(props: {
  rows: Replacement[]
  canRemove: boolean
  busy: boolean
  onRemove: (target: Replacement) => void
}) {
  if (props.rows.length === 0) {
    return null
  }
  return (
    <Table singleLine>
      <TableHead>
        <tr>
          <Th>Benutzer</Th>
          <Th>Name</Th>
          <Th className="w-32">
            <span className="sr-only">Aktion</span>
          </Th>
        </tr>
      </TableHead>
      <tbody>
        {props.rows.map((entry) => {
          const state = stateOf(entry)
          return (
            <Tr key={entry.id} plain>
              <Td>
                {entry.userName}
                {state && <span className="ml-2 text-xs text-warning-text">({state})</span>}
              </Td>
              <Td>{entry.displayName === entry.userName ? '' : entry.displayName}</Td>
              <Td className="text-right">
                {props.canRemove && (
                  <Button size="sm" disabled={props.busy} onClick={() => props.onRemove(entry)}>
                    Entfernen
                  </Button>
                )}
              </Td>
            </Tr>
          )
        })}
      </tbody>
    </Table>
  )
})
