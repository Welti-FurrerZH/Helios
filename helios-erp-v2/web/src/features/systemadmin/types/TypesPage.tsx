import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Bar,
  Field,
  FieldHint,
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
import { type TypeGroup, typeGroupsQueryKey, typeLookupQueryPrefix, type TypeValue, typeValueNumberTakenRule, typesApi } from './typesApi'

// Maske «Typen» (Original: Context «TypeMaster», Titel «Typenverwaltung»).
// Links der Baum Typen > Werte mit einem Filter, rechts das Formular des gewählten Eintrags,
// darunter die Liste der Einträge derselben Ebene. Gespeichert wird ausdrücklich
// (Schaltfläche oder Ctrl+S), wie im Original.
// Andere Masken speichern von einem Wert nur die Nummer (Feld «Wert»). Sie steht deshalb nach
// dem Anlegen fest; im Original liess sie sich nachträglich ändern.

/** Was der Benutzer gewählt hat – nur Schlüssel; die Datensätze dazu stehen in der geladenen Liste. */
type Selection =
  | { kind: 'root' }
  | { kind: 'group'; id: string }
  | { kind: 'value'; groupId: string; id: string }
  | { kind: 'new-group' }
  | { kind: 'new-value'; groupId: string }

/**
 * Die Auswahl zusammen mit ihren Datensätzen aus der geladenen Liste. Fehlt ein Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt die Wurzel als gewählt. Damit kann nirgends
 * auf einen Datensatz zugegriffen werden, den es nicht mehr gibt.
 */
type Selected =
  | { kind: 'root' }
  | { kind: 'new-group' }
  | { kind: 'group'; group: TypeGroup }
  | { kind: 'new-value'; group: TypeGroup }
  | { kind: 'value'; group: TypeGroup; value: TypeValue }

interface Draft {
  /** Nummer des Werts als Text; nur bei einem neuen Wert änderbar. */
  number: string
  name: string
  abbreviation: string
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

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API (z. B. «Name»). */
type FieldErrors = Partial<Record<string, string>>

const noGroups: TypeGroup[] = []
const noFieldErrors: FieldErrors = {}

const emptyDraft = (): Draft => ({ number: '', name: '', abbreviation: '' })

const draftOfGroup = (group: TypeGroup): Draft => ({ ...emptyDraft(), name: group.name })

const draftOfValue = (value: TypeValue): Draft => ({ number: String(value.number), name: value.name, abbreviation: value.abbreviation })

function resolve(selection: Selection, groups: readonly TypeGroup[]): Selected {
  switch (selection.kind) {
    case 'root':
    case 'new-group':
      return selection
    case 'group':
    case 'new-value': {
      const id = selection.kind === 'group' ? selection.id : selection.groupId
      const group = groups.find((entry) => entry.id === id)
      return group ? { kind: selection.kind, group } : { kind: 'root' }
    }
    case 'value': {
      const group = groups.find((entry) => entry.id === selection.groupId)
      const value = group?.values.find((entry) => entry.id === selection.id)
      return group && value ? { kind: 'value', group, value } : { kind: 'root' }
    }
  }
}

const keyOf = (selected: Selected): string =>
  selected.kind === 'group' ? `group:${selected.group.id}`
  : selected.kind === 'value' ? `value:${selected.group.id}:${selected.value.id}`
  : selected.kind === 'new-value' ? `new-value:${selected.group.id}`
  : selected.kind

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number =>
  selected.kind === 'group' ? selected.group.version
  : selected.kind === 'value' ? selected.value.version
  : 0

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft =
    selected.kind === 'group' ? draftOfGroup(selected.group)
    : selected.kind === 'value' ? draftOfValue(selected.value)
    // Vorgabe des Originals für einen neuen Wert: die höchste Nummer des Typs plus 1.
    : selected.kind === 'new-value' ? { ...emptyDraft(), number: String(selected.group.nextNumber) }
    : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const hasChanges = (editing: Editing): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/** Grösste Nummer, die die API lesen kann (32-Bit-Ganzzahl). */
const maxNumber = 2_147_483_647

/**
 * Prüft vor dem Senden, was die API nicht lesen könnte oder sicher ablehnt: die Beschreibung ist
 * Pflicht, die Nummer eines neuen Werts muss eine ganze Zahl ab 0 sein (leer: die API vergibt die
 * nächste freie). Alle übrigen Regeln prüft die API.
 */
function checkDraft(draft: Draft, isNewValue: boolean): { number: number | undefined; errors: FieldErrors } {
  const errors: FieldErrors = {}
  let number: number | undefined
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte eine Beschreibung eingeben.'
  }
  const numberText = draft.number.trim()
  if (isNewValue && numberText !== '') {
    const parsed = /^\d{1,10}$/.test(numberText) ? Number(numberText) : Number.NaN
    if (Number.isInteger(parsed) && parsed <= maxNumber) {
      number = parsed
    } else {
      errors.Number = 'Der Wert muss eine ganze Zahl ab 0 sein.'
    }
  }
  return { number, errors }
}

/** Feldname der API zu einem Feld des Formulars. */
const propertyOf: Record<keyof Draft, string> = { number: 'Number', name: 'Name', abbreviation: 'Abbreviation' }

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = { Number: 'type-number', Name: 'type-name', Abbreviation: 'type-abbreviation' }

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  selected: Exclude<Selected, { kind: 'root' }>
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  draft: Draft
  /** Nummer eines neuen Werts; `undefined`: die API vergibt die nächste freie. */
  number: number | undefined
}

interface RemoveJob {
  selected: Extract<Selected, { kind: 'group' | 'value' }>
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const lower = (text: string): string => text.toLocaleLowerCase('de-CH')

const discardQuestion = 'Die Änderungen sind noch nicht gespeichert. Verwerfen?'

export function TypesPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar (das Original sperrte dann Neu und Speichern),
  // ohne Löschrecht ist «Löschen» gesperrt. Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('systemadmin.types.edit')
  const canRemove = hasPermission('systemadmin.types.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: typeGroupsQueryKey,
    queryFn: typesApi.list,
  })
  const groups = data ?? noGroups

  const [selection, setSelection] = useState<Selection>({ kind: 'root' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'root' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)
  const [filter, setFilter] = useState('')

  const selected = useMemo(() => resolve(selection, groups), [selection, groups])
  const selectedGroup = selected.kind === 'group' || selected.kind === 'value' || selected.kind === 'new-value' ? selected.group : null
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind !== 'root' && selection.kind !== 'new-group' && selected.kind === 'root'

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

  const isEditing = selected.kind !== 'root'
  const isValue = selected.kind === 'value' || selected.kind === 'new-value'
  const isNew = selected.kind === 'new-group' || selected.kind === 'new-value'
  const isDirty = isEditing && (isNew || hasChanges(editing))
  /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = editing.version !== loadedVersion

  // Filter über Typen und Werte: Ein Typ bleibt sichtbar, wenn seine Beschreibung, sein Schlüssel
  // oder einer seiner Werte (Beschreibung, Abkürzung) passt.
  const needle = lower(filter.trim())
  const visibleGroups = useMemo(() => {
    if (needle === '') {
      return groups.map((group) => ({ group, hits: noValues }))
    }
    return groups.flatMap((group) => {
      const hits = group.values.filter((value) => lower(value.name).includes(needle) || lower(value.abbreviation).includes(needle))
      const groupMatches = lower(group.name).includes(needle) || String(group.key) === needle
      return groupMatches || hits.length > 0 ? [{ group, hits }] : []
    })
  }, [groups, needle])

  /** Verwirft die Eingaben: Das Formular zeigt wieder, womit es gefüllt wurde. */
  const discardChanges = useCallback(() => setEditing((current) => ({ ...current, draft: current.original })), [])

  const select = useCallback(
    (next: Selection) => {
      if (isDirty && !window.confirm(discardQuestion)) {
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

  const putInCache = (group: TypeGroup) =>
    queryClient.setQueryData<TypeGroup[]>(typeGroupsQueryKey, (list = []) => {
      const others = list.filter((entry) => entry.id !== group.id)
      return [...others, group].sort((a, b) => a.name.localeCompare(b.name, 'de-CH') || a.key - b.key)
    })

  /** Die Auswahllisten anderer Masken lesen dieselben Werte: Sie gelten nach jeder Änderung als veraltet. */
  const invalidateLookups = () => void queryClient.invalidateQueries({ queryKey: typeLookupQueryPrefix })

  const save = useMutation({
    mutationFn: async ({ selected: target, version, draft: values, number }: SaveJob): Promise<{ group: TypeGroup; next: Selection }> => {
      switch (target.kind) {
        case 'new-group': {
          const group = await typesApi.create({ name: values.name })
          return { group, next: { kind: 'group', id: group.id } }
        }
        case 'group': {
          const group = await typesApi.update(target.group.id, version, { name: values.name })
          return { group, next: { kind: 'group', id: group.id } }
        }
        case 'new-value': {
          const before = new Set(target.group.values.map((entry) => entry.id))
          const group = await typesApi.addValue(target.group.id, { number, name: values.name, abbreviation: values.abbreviation })
          const added = group.values.find((entry) => !before.has(entry.id))
          return { group, next: added ? { kind: 'value', groupId: group.id, id: added.id } : { kind: 'group', id: group.id } }
        }
        case 'value': {
          const group = await typesApi.updateValue(target.group.id, target.value.id, version, {
            name: values.name,
            abbreviation: values.abbreviation,
          })
          return { group, next: { kind: 'value', groupId: group.id, id: target.value.id } }
        }
      }
    },
    onSuccess: ({ group, next }) => {
      putInCache(group)
      invalidateLookups()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection(next)
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing(resolve(next, [group])))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ selected: target, version }: RemoveJob): Promise<{ next: Selection; update: (list: TypeGroup[]) => TypeGroup[] }> => {
      if (target.kind === 'value') {
        const group = await typesApi.removeValue(target.group.id, target.value.id, version)
        return { next: { kind: 'group', id: group.id }, update: (list) => list.map((entry) => (entry.id === group.id ? group : entry)) }
      }
      await typesApi.remove(target.group.id, version)
      return { next: { kind: 'root' }, update: (list) => list.filter((entry) => entry.id !== target.group.id) }
    },
    onSuccess: ({ next, update }) => {
      queryClient.setQueryData<TypeGroup[]>(typeGroupsQueryKey, (list = []) => update(list))
      invalidateLookups()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection(next)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = (selected.kind === 'group' || selected.kind === 'value') && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Eintrag gewählt ist (nicht die Wurzel).
    if (!canSave) {
      return
    }
    const { number, errors } = checkDraft(editing.draft, selected.kind === 'new-value')
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API nicht lesen könnte; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
      return
    }
    startSave({ selected, version: editing.version, draft: editing.draft, number })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'group' && selected.kind !== 'value') {
      return
    }
    const what =
      selected.kind === 'value'
        ? `der Wert ${selected.value.number} «${selected.value.name}» des Typs «${selected.group.name}»`
        : `der Typ «${selected.group.name}» mit allen seinen Werten (${selected.group.values.length})`
    const consequence =
      selected.kind === 'value'
        ? 'Datensätze, die diesen Wert verwenden, behalten seine Nummer; die Nummer wird nicht neu vergeben.'
        : 'Masken, die diesen Typ verwenden, finden danach keine Werte mehr.'
    if (window.confirm(`Soll ${what} gelöscht werden?\n\n${consequence}`)) {
      remove.mutate({ selected, version: editing.version })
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

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, [key]: value } }))
    // Die eigene Meldung zu diesem Feld gilt für die alte Eingabe.
    const property = propertyOf[key]
    if (fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }

  /** Meldung der API, die Nummer sei bereits vergeben; sie gehört zum Feld «Wert». */
  const numberTaken = error?.details.find((detail) => detail.rule === typeValueNumberTakenRule)?.message
  const fieldError = (property: string) =>
    fieldErrors[property] ?? error?.messageFor(property) ?? (property === 'Number' ? numberTaken : undefined)

  const title =
    selected.kind === 'new-group' ? 'Neuer Typ'
    : selected.kind === 'new-value' ? `Neuer Wert für ${selected.group.name}`
    : selected.kind === 'value' ? `${selected.group.name}: ${selected.value.name}`
    : selected.kind === 'group' ? selected.group.name
    : 'Alle Typen'

  const translations = selected.kind === 'value' ? Object.entries(selected.value.translations).sort(([a], [b]) => a.localeCompare(b)) : []
  // Ein Konflikt oder ein inzwischen gelöschter Datensatz: der Anwender holt sich den aktuellen Stand.
  const offerReload = error !== null && (error.isConflict || error.status === 404) && !outdated

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Typen</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => select({ kind: 'new-group' })} disabled={busy || !canEdit}>
          Neuer Typ
        </ToolbarButton>
        <ToolbarButton
          icon="plus"
          onClick={() => selectedGroup && select({ kind: 'new-value', groupId: selectedGroup.id })}
          disabled={busy || !selectedGroup || !canEdit}
          title={selectedGroup ? undefined : 'Zuerst einen Typ wählen'}
        >
          Neuer Wert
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
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => setSelection({ kind: 'root' })}>Schliessen</BannerAction>}>
          <p className="font-medium">Der gewählte Datensatz ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      <Split>
        <SidePane as="nav" aria-label="Typen" className="w-80">
          <Bar>
            <Label htmlFor="type-filter" srOnly>
              Typen und Werte filtern
            </Label>
            <SearchInput
              id="type-filter"
              type="search"
              placeholder="Filter (Typ, Wert, Abkürzung)"
              autoComplete="off"
              value={filter}
              onChange={(event) => setFilter(event.target.value)}
            />
          </Bar>
          <ScrollArea className="py-2">
            <TreeItem label="Typen" hint={String(groups.length)} level={0} selected={selected.kind === 'root'} onClick={() => select({ kind: 'root' })} bold />
            {isLoading && <ListMessage loading>Lädt …</ListMessage>}
            {visibleGroups.map(({ group, hits }) => {
              // Der gewählte Typ zeigt alle seine Werte, ein gefilterter nur die Treffer.
              const children = selectedGroup?.id === group.id ? group.values : hits
              return (
                <div key={group.id}>
                  <TreeItem
                    level={1}
                    label={group.name}
                    hint={String(group.values.length)}
                    selected={selected.kind === 'group' && selected.group.id === group.id}
                    onClick={() => select({ kind: 'group', id: group.id })}
                  />
                  {children.map((value) => (
                    <TreeItem
                      key={value.id}
                      level={2}
                      label={value.name}
                      hint={String(value.number)}
                      selected={selected.kind === 'value' && selected.value.id === value.id}
                      onClick={() => select({ kind: 'value', groupId: group.id, id: value.id })}
                    />
                  ))}
                </div>
              )
            })}
            {!isLoading && needle !== '' && visibleGroups.length === 0 && <ListMessage>Kein Typ und kein Wert passt zum Filter.</ListMessage>}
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
              {isValue ? (
                <>
                  <Label htmlFor="type-parent">Übergeordnet</Label>
                  <Field error={undefined}>
                    <TextInput id="type-parent" className="max-w-md" readOnly disabled value={selectedGroup?.name ?? ''} />
                  </Field>
                  <Label htmlFor="type-number">Wert</Label>
                  <Field error={fieldError('Number')}>
                    <NumberInput
                      id="type-number"
                      className="max-w-32"
                      inputMode="numeric"
                      maxLength={10}
                      autoComplete="off"
                      // Die Nummer steht nach dem Anlegen fest: andere Datensätze speichern sie.
                      disabled={selected.kind !== 'new-value'}
                      value={draft.number}
                      onChange={(event) => set('number', event.target.value)}
                    />
                    {selected.kind === 'new-value' && (
                      <FieldHint>
                        Die Nummer lässt sich nach dem Speichern nicht mehr ändern. Leer gelassen, vergibt das System die nächste freie.
                      </FieldHint>
                    )}
                  </Field>
                </>
              ) : (
                <>
                  <Label htmlFor="type-key">Schlüssel</Label>
                  <Field error={undefined}>
                    <NumberInput
                      id="type-key"
                      className="max-w-32"
                      readOnly
                      disabled
                      value={selected.kind === 'group' ? String(selected.group.key) : ''}
                      placeholder={selected.kind === 'new-group' ? 'wird vergeben' : undefined}
                    />
                  </Field>
                </>
              )}
              <Label htmlFor="type-name">Beschreibung</Label>
              <Field error={fieldError('Name')}>
                <TextInput
                  id="type-name"
                  className="max-w-md"
                  maxLength={200}
                  autoComplete="off"
                  value={draft.name}
                  onChange={(event) => set('name', event.target.value)}
                />
              </Field>
              {isValue && (
                <>
                  <Label htmlFor="type-abbreviation">Abk.</Label>
                  <Field error={fieldError('Abbreviation')}>
                    <TextInput
                      id="type-abbreviation"
                      className="max-w-32"
                      maxLength={20}
                      autoComplete="off"
                      value={draft.abbreviation}
                      onChange={(event) => set('abbreviation', event.target.value)}
                    />
                  </Field>
                </>
              )}
            </FormGrid>
            {translations.length > 0 && (
              <FieldHint className="mt-2 max-w-3xl">
                Weitere Sprachen (für Dokumente, hier nicht änderbar): {translations.map(([language, text]) => `${language}: «${text}»`).join(' · ')}. Sie
                ändern sich nicht mit, wenn die deutsche Beschreibung geändert wird.
              </FieldHint>
            )}
          </Panel>

          <ScrollArea>
            <Table singleLine>
              <TableHead>
                {selectedGroup ? (
                  <tr>
                    <Th>Beschreibung</Th>
                    <Th className="w-24" numeric>Wert</Th>
                    <Th className="w-32">Abk.</Th>
                  </tr>
                ) : (
                  <tr>
                    <Th>Beschreibung</Th>
                    <Th className="w-28" numeric>Schlüssel</Th>
                    <Th className="w-32" numeric>Anzahl Werte</Th>
                  </tr>
                )}
              </TableHead>
              <tbody>
                {selectedGroup
                  ? selectedGroup.values.map((value) => (
                      <Tr
                        key={value.id}
                        selected={selected.kind === 'value' && selected.value.id === value.id}
                        focusable
                        onClick={() => select({ kind: 'value', groupId: selectedGroup.id, id: value.id })}
                      >
                        <Td>{value.name}</Td>
                        <Td numeric>{String(value.number)}</Td>
                        <Td>{value.abbreviation}</Td>
                      </Tr>
                    ))
                  : visibleGroups.map(({ group }) => (
                      <Tr key={group.id} focusable onClick={() => select({ kind: 'group', id: group.id })}>
                        <Td>{group.name}</Td>
                        <Td numeric>{String(group.key)}</Td>
                        <Td numeric>{String(group.values.length)}</Td>
                      </Tr>
                    ))}
              </tbody>
            </Table>
            {selectedGroup && selectedGroup.values.length === 0 && <ListMessage>Dieser Typ hat noch keinen Wert.</ListMessage>}
            {!selectedGroup && !isLoading && !loadError && groups.length === 0 && <ListMessage>Noch kein Typ erfasst.</ListMessage>}
          </ScrollArea>
        </MainPane>
      </Split>
    </Screen>
  )
}

const noValues: TypeValue[] = []
