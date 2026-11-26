import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Bar,
  Button,
  Field,
  FormGrid,
  Label,
  ListMessage,
  MainPane,
  NumberInput,
  Panel,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
  SearchInput,
  SectionTitle,
  SidePane,
  Split,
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
  TreeItem,
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import {
  type FilterTerm,
  type FilterTermGroup,
  filterTermGroupsQueryKey,
  filterTermNameTakenRule,
  filterTermOptionsQueryPrefix,
  filterTermsApi,
  standardGroupNumbers,
} from './filterTermsApi'

// Maske «Adressen Filterbegriffe» (Original: Context «TextFilter»).
// Links die Gruppen, rechts das Formular des gewählten Eintrags und darunter die Begriffe der
// gewählten Gruppe mit einem Filter. Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S).
// Wie im Original werden Gruppen weder frei angelegt noch gelöscht: Die Maske «Adresse» kennt
// genau die Gruppen 1 («Kategorie») und 2 («Branche»). Fehlen sie, lassen sie sich hier anlegen.
// Die Adresse speichert die Id eines Begriffs; sein Text lässt sich deshalb jederzeit ändern.

/** Was der Benutzer gewählt hat – nur Schlüssel; die Datensätze dazu stehen in der geladenen Liste. */
type Selection =
  | { kind: 'none' }
  | { kind: 'group'; groupId: string }
  | { kind: 'term'; groupId: string; id: string }
  | { kind: 'new-term'; groupId: string }

/**
 * Die Auswahl zusammen mit ihren Datensätzen aus der geladenen Liste. Ohne eigene Wahl gilt die
 * erste Gruppe. Fehlt ein gewählter Begriff (inzwischen von jemand anderem gelöscht), gilt seine
 * Gruppe als gewählt. Damit kann nirgends auf einen Datensatz zugegriffen werden, den es nicht
 * mehr gibt.
 */
type Selected =
  | { kind: 'none' }
  | { kind: 'group'; group: FilterTermGroup }
  | { kind: 'new-term'; group: FilterTermGroup }
  | { kind: 'term'; group: FilterTermGroup; term: FilterTerm }

interface Draft {
  name: string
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

const noGroups: FilterTermGroup[] = []

function firstGroup(groups: readonly FilterTermGroup[]): Selected {
  const group = groups[0]
  return group ? { kind: 'group', group } : { kind: 'none' }
}

function resolve(selection: Selection, groups: readonly FilterTermGroup[]): Selected {
  if (selection.kind === 'none') {
    return firstGroup(groups)
  }
  const group = groups.find((entry) => entry.id === selection.groupId)
  if (!group) {
    return firstGroup(groups)
  }
  if (selection.kind === 'group' || selection.kind === 'new-term') {
    return { kind: selection.kind, group }
  }
  const term = group.terms.find((entry) => entry.id === selection.id)
  return term ? { kind: 'term', group, term } : { kind: 'group', group }
}

const keyOfSelection = (selection: Selection): string =>
  selection.kind === 'group' ? `group:${selection.groupId}`
  : selection.kind === 'term' ? `term:${selection.groupId}:${selection.id}`
  : selection.kind === 'new-term' ? `new-term:${selection.groupId}`
  : 'none'

const keyOf = (selected: Selected): string =>
  selected.kind === 'group' ? `group:${selected.group.id}`
  : selected.kind === 'term' ? `term:${selected.group.id}:${selected.term.id}`
  : selected.kind === 'new-term' ? `new-term:${selected.group.id}`
  : 'none'

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number =>
  selected.kind === 'group' ? selected.group.version
  : selected.kind === 'term' ? selected.term.version
  : 0

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft: Draft =
    selected.kind === 'group' ? { name: selected.group.name }
    : selected.kind === 'term' ? { name: selected.term.name }
    : { name: '' }
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const hasChanges = (editing: Editing): boolean => editing.draft.name !== editing.original.name

/** Höchstlängen wie in der API. */
const groupNameMaxLength = 100
const termNameMaxLength = 200

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  selected: Exclude<Selected, { kind: 'none' }>
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  name: string
}

interface RemoveJob {
  selected: Extract<Selected, { kind: 'term' }>
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const lower = (text: string): string => text.toLocaleLowerCase('de-CH')

const byNumber = (a: FilterTermGroup, b: FilterTermGroup): number => a.number - b.number

const discardQuestion = 'Die Änderungen sind noch nicht gespeichert. Verwerfen?'

const nameInputId = 'filter-term-name'

export function FilterTermsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('address.filterterms.edit')
  const canRemove = hasPermission('address.filterterms.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: filterTermGroupsQueryKey,
    queryFn: filterTermsApi.list,
  })
  const groups = data ?? noGroups

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [nameError, setNameError] = useState<string | undefined>(undefined)
  const [filter, setFilter] = useState('')

  const selected = useMemo(() => resolve(selection, groups), [selection, groups])
  const selectedGroup = selected.kind === 'none' ? null : selected.group
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind !== 'none' && keyOfSelection(selection) !== keyOf(selected)

  // Das Formular folgt der Auswahl und dem geladenen Stand – ausser es enthält Änderungen: Die
  // überschreibt ein neu geladener Stand nie; stattdessen erscheint ein Hinweis. Das wird beim
  // Rendern selbst nachgeführt, damit Formular und Auswahl keinen Durchgang lang auseinanderfallen.
  const loadedVersion = versionOf(selected)
  let editing = storedEditing
  if (editing.key !== keyOf(selected) || (editing.version !== loadedVersion && !hasChanges(editing))) {
    editing = startEditing(selected)
    setEditing(editing)
  }
  const draft = editing.draft

  const isEditing = selected.kind !== 'none'
  const isGroup = selected.kind === 'group'
  const isNew = selected.kind === 'new-term'
  const isDirty = isEditing && (isNew || hasChanges(editing))
  /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = editing.version !== loadedVersion

  /** Gruppen der Maske «Adresse», die es im Mandanten noch nicht gibt. */
  const missingStandardGroups = data === undefined ? [] : standardGroupNumbers.filter((number) => !groups.some((group) => group.number === number))

  const needle = lower(filter.trim())
  const visibleTerms = useMemo(() => {
    const terms = selectedGroup?.terms ?? []
    return needle === '' ? terms : terms.filter((term) => lower(term.name).includes(needle))
  }, [selectedGroup, needle])

  /** Verwirft die Eingaben: Das Formular zeigt wieder, womit es gefüllt wurde. */
  const discardChanges = useCallback(() => setEditing((current) => ({ ...current, draft: current.original })), [])

  const select = useCallback(
    (next: Selection) => {
      if (isDirty && !window.confirm(discardQuestion)) {
        return
      }
      setError(null)
      setNameError(undefined)
      // Auch wenn derselbe Eintrag erneut gewählt wird, sind die Eingaben damit verworfen.
      discardChanges()
      setSelection(next)
    },
    [isDirty, discardChanges],
  )

  const putInCache = (group: FilterTermGroup) =>
    queryClient.setQueryData<FilterTermGroup[]>(filterTermGroupsQueryKey, (list = []) =>
      [...list.filter((entry) => entry.id !== group.id), group].sort(byNumber),
    )

  /** Die Auswahllisten anderer Masken lesen dieselben Begriffe: Sie gelten nach jeder Änderung als veraltet. */
  const invalidateOptions = () => void queryClient.invalidateQueries({ queryKey: filterTermOptionsQueryPrefix })

  const save = useMutation({
    mutationFn: async ({ selected: target, version, name }: SaveJob): Promise<{ group: FilterTermGroup; next: Selection }> => {
      switch (target.kind) {
        case 'group': {
          const group = await filterTermsApi.updateGroup(target.group.id, version, name)
          return { group, next: { kind: 'group', groupId: group.id } }
        }
        case 'new-term': {
          const before = new Set(target.group.terms.map((entry) => entry.id))
          const group = await filterTermsApi.addTerm(target.group.id, name)
          const added = group.terms.find((entry) => !before.has(entry.id))
          return { group, next: added ? { kind: 'term', groupId: group.id, id: added.id } : { kind: 'group', groupId: group.id } }
        }
        case 'term': {
          const group = await filterTermsApi.updateTerm(target.group.id, target.term.id, version, name)
          return { group, next: { kind: 'term', groupId: group.id, id: target.term.id } }
        }
      }
    },
    onSuccess: ({ group, next }) => {
      putInCache(group)
      invalidateOptions()
      setError(null)
      setNameError(undefined)
      setSelection(next)
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing(resolve(next, [group])))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: ({ selected: target, version }: RemoveJob) => filterTermsApi.removeTerm(target.group.id, target.term.id, version),
    onSuccess: (group) => {
      putInCache(group)
      invalidateOptions()
      setError(null)
      setNameError(undefined)
      setSelection({ kind: 'group', groupId: group.id })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const createStandardGroups = useMutation({
    mutationFn: filterTermsApi.createStandardGroups,
    onSuccess: (list) => {
      queryClient.setQueryData<FilterTermGroup[]>(filterTermGroupsQueryKey, [...list].sort(byNumber))
      invalidateOptions()
      setError(null)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending || createStandardGroups.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'term' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Eintrag gewählt ist.
    if (!canSave) {
      return
    }
    // Nichts senden, was die API sicher ablehnt; alle übrigen Regeln prüft die API.
    if (editing.draft.name.trim() === '') {
      setNameError(selected.kind === 'group' ? 'Bitte einen Namen eingeben.' : 'Bitte einen Filterbegriff eingeben.')
      setError(null)
      document.getElementById(nameInputId)?.focus()
      return
    }
    setNameError(undefined)
    startSave({ selected, version: editing.version, name: editing.draft.name })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'term') {
      return
    }
    const question =
      `Soll der Filterbegriff «${selected.term.name}» der Gruppe «${selected.group.name}» gelöscht werden?\n\n` +
      'Er steht danach nicht mehr zur Auswahl. Adressen, die ihn bereits tragen, behalten ihn.'
    if (window.confirm(question)) {
      remove.mutate({ selected, version: editing.version })
    }
  }

  /**
   * Lädt den aktuellen Stand und verwirft die Eingaben. Die Eingaben werden zuerst verworfen; ein
   * Formular ohne Änderungen übernimmt den neu geladenen Stand von selbst (siehe oben).
   */
  const reload = () => {
    setError(null)
    setNameError(undefined)
    discardChanges()
    void refetch()
  }

  const onRefresh = () => {
    if (isDirty && !window.confirm(discardQuestion)) {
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

  // Das Original speichert beim Schliessen der Maske (Aktion «Closing»). Im Browser übernimmt
  // die Rückfrage beim Verlassen oder Schliessen der Seite den Schutz der Eingaben.
  useEffect(() => {
    if (!isDirty) {
      return
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [isDirty])

  const setName = (name: string) => {
    setEditing((current) => ({ ...current, draft: { name } }))
    // Die eigene Meldung zu diesem Feld gilt für die alte Eingabe.
    if (nameError !== undefined) {
      setNameError(undefined)
    }
  }

  /** Meldung der API, den Begriff gebe es bereits; sie gehört zum Feld. */
  const nameTaken = error?.details.find((detail) => detail.rule === filterTermNameTakenRule)?.message
  const shownNameError = nameError ?? error?.messageFor('Name') ?? nameTaken

  const title =
    selected.kind === 'new-term' ? `Neuer Filterbegriff für ${selected.group.name}`
    : selected.kind === 'term' ? `${selected.group.name}: ${selected.term.name}`
    : selected.kind === 'group' ? `Gruppe ${selected.group.name}`
    : 'Keine Gruppe gewählt'

  // Ein Konflikt oder ein inzwischen gelöschter Datensatz: der Anwender holt sich den aktuellen Stand.
  const offerReload = error !== null && (error.isConflict || error.status === 404) && !outdated

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Adressen Filterbegriffe</ScreenTitle>
        <ToolbarButton
          icon="plus"
          onClick={() => selectedGroup && select({ kind: 'new-term', groupId: selectedGroup.id })}
          disabled={busy || !selectedGroup || !canEdit}
          title={selectedGroup ? `Neuer Filterbegriff in der Gruppe ${selectedGroup.name}` : 'Zuerst eine Gruppe wählen'}
        >
          Neu
        </ToolbarButton>
        <ToolbarButton icon="save" onClick={onSave} disabled={!canSave} primary title="Speichern (Ctrl+S)">
          {save.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarButton icon="trash" danger onClick={onDelete} disabled={!canDelete} title={isGroup ? 'Gruppen lassen sich nicht löschen' : undefined}>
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
          {offerReload && (
            <BannerAction onClick={reload}>
              Aktuellen Stand laden (Eingaben verwerfen)
            </BannerAction>
          )}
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
        <Banner
          tone="warning"
          role="status"
          action={
            <BannerAction onClick={() => setSelection(selectedGroup ? { kind: 'group', groupId: selectedGroup.id } : { kind: 'none' })}>
              Schliessen
            </BannerAction>
          }
        >
          <p className="font-medium">Der gewählte Datensatz ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      {missingStandardGroups.length > 0 && !loadError && (
        <Banner
          tone="info"
          role="status"
          action={
            <Button onClick={() => createStandardGroups.mutate()} disabled={busy || !canEdit}>
              {createStandardGroups.isPending ? 'Legt an …' : 'Fehlende Gruppen anlegen'}
            </Button>
          }
        >
          <p>
            Die Maske «Adresse» verwendet die Gruppen 1 («Kategorie») und 2 («Branche»). Es fehlt: Gruppe {missingStandardGroups.join(' und ')}.
          </p>
        </Banner>
      )}

      <Split>
        <SidePane as="nav" aria-label="Gruppen" className="w-72">
          <Bar>
            <SectionTitle level={2} rule={false} className="mb-0">
              Gruppe
            </SectionTitle>
          </Bar>
          <ScrollArea className="py-1">
            {isLoading && <ListMessage loading>Lädt …</ListMessage>}
            {groups.map((group) => (
              <TreeItem
                key={group.id}
                leading={group.number}
                label={group.name}
                hint={group.terms.length}
                selected={selectedGroup?.id === group.id}
                onClick={() => select({ kind: 'group', groupId: group.id })}
              />
            ))}
            {!isLoading && !loadError && groups.length === 0 && <ListMessage>Noch keine Gruppe vorhanden.</ListMessage>}
          </ScrollArea>
        </SidePane>

        <MainPane as="section">
          <Panel
            as="form"
            onSubmit={(event) => {
              event.preventDefault()
              onSave()
            }}
          >
            <PaneTitle>{title}</PaneTitle>
            <FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit} className="max-w-3xl">
              {isGroup ? (
                <>
                  <Label htmlFor="filter-term-group-number">Nummer</Label>
                  <Field>
                    <NumberInput
                      id="filter-term-group-number"
                      className="max-w-24"
                      readOnly
                      disabled
                      value={String(selected.group.number)}
                    />
                  </Field>
                </>
              ) : (
                <>
                  <Label htmlFor="filter-term-group">Gruppe</Label>
                  <Field>
                    <TextInput id="filter-term-group" className="max-w-md" readOnly disabled value={selectedGroup?.name ?? ''} />
                  </Field>
                </>
              )}
              <Label htmlFor={nameInputId}>{isGroup ? 'Name' : 'Beschreibung'}</Label>
              <Field error={shownNameError}>
                <TextInput
                  id={nameInputId}
                  className="max-w-md"
                  maxLength={isGroup ? groupNameMaxLength : termNameMaxLength}
                  autoComplete="off"
                  value={draft.name}
                  onChange={(event) => setName(event.target.value)}
                />
              </Field>
            </FormGrid>
          </Panel>

          <Bar>
            <SectionTitle level={2} rule={false} className="mb-0">
              Filterbegriffe
            </SectionTitle>
            <Label htmlFor="filter-term-filter" srOnly>
              Filterbegriffe durchsuchen
            </Label>
            <SearchInput
              id="filter-term-filter"
              type="search"
              className="max-w-xs"
              placeholder="Suchen"
              autoComplete="off"
              value={filter}
              onChange={(event) => setFilter(event.target.value)}
            />
            {selectedGroup && (
              <span className="text-xs tabular-nums text-ink-subtle">
                {needle === '' ? selectedGroup.terms.length : `${visibleTerms.length} von ${selectedGroup.terms.length}`}
              </span>
            )}
          </Bar>

          <ScrollArea>
            <Table singleLine>
              <TableHead>
                <tr>
                  <Th>Beschreibung</Th>
                </tr>
              </TableHead>
              <tbody>
                {selectedGroup &&
                  visibleTerms.map((term) => {
                    const isSelected = selected.kind === 'term' && selected.term.id === term.id
                    return (
                      <Tr
                        key={term.id}
                        focusable
                        onClick={() => select({ kind: 'term', groupId: selectedGroup.id, id: term.id })}
                        aria-selected={isSelected}
                        selected={isSelected}
                      >
                        <Td>{term.name}</Td>
                      </Tr>
                    )
                  })}
              </tbody>
            </Table>
            {selectedGroup && selectedGroup.terms.length === 0 && <ListMessage>Diese Gruppe hat noch keinen Filterbegriff.</ListMessage>}
            {selectedGroup && selectedGroup.terms.length > 0 && visibleTerms.length === 0 && (
              <ListMessage>Kein Filterbegriff passt zur Suche.</ListMessage>
            )}
          </ScrollArea>
        </MainPane>
      </Split>
    </Screen>
  )
}
