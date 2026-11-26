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
  SectionTitle,
  Select,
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
import { type DepartmentOption, departmentsApi } from '../../systemadmin/departments/departmentsApi'
import {
  type TextDocument,
  type TextDocumentGroup,
  type TextDocumentLanguage,
  textDocumentGroupsQueryKey,
  textDocumentLanguages,
  textDocumentLimits,
  textDocumentOptionsQueryPrefix,
  textDocumentsApi,
} from './textDocumentsApi'

// Maske «Dokumente» (Original: Context «TextDocument», Titel «Dokumentenverwaltung»).
// Ein Dokument ist der Verweis auf eine Word-Vorlage: Beschreibung, Sprache, Teilpfad unter dem
// Vorlagenpfad des Bereichs, Dateiname und die Papierschächte für den Druck.
// Links die Gruppen, rechts das Formular des gewählten Eintrags und darunter die Dokumente der
// gewählten Gruppe. Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S), je Eintrag.
// Alle Texte sind reiner Text und werden nie als HTML ausgegeben.

/** Was der Benutzer gewählt hat – nur Schlüssel; die Datensätze dazu stehen in der geladenen Liste. */
type Selection =
  | { kind: 'none' }
  | { kind: 'new-group' }
  | { kind: 'group'; groupId: string }
  | { kind: 'document'; groupId: string; id: string }
  | { kind: 'new-document'; groupId: string }

/**
 * Die Auswahl zusammen mit ihren Datensätzen aus der geladenen Liste. Ohne eigene Wahl gilt die
 * erste Gruppe. Fehlt ein gewähltes Dokument (inzwischen von jemand anderem gelöscht), gilt
 * seine Gruppe als gewählt; fehlt die Gruppe, die erste. Damit kann nirgends auf einen Datensatz
 * zugegriffen werden, den es nicht mehr gibt.
 */
type Selected =
  | { kind: 'none' }
  | { kind: 'new-group' }
  | { kind: 'group'; group: TextDocumentGroup }
  | { kind: 'new-document'; group: TextDocumentGroup }
  | { kind: 'document'; group: TextDocumentGroup; entry: TextDocument }

interface Draft {
  /** Bereich der Gruppe; leer heisst «alle Bereiche». Nur für Gruppen. */
  departmentId: string
  /** Sortierung als Eingabe; geprüft wird vor dem Senden. */
  sortOrder: string
  /** Name der Gruppe oder Beschreibung des Dokuments. */
  name: string
  /** Sprache der Vorlage; leer heisst «alle Sprachen». Nur für Dokumente, wie alle folgenden Felder. */
  language: string
  pathPart: string
  fileName: string
  sourceDirectory: string
  firstPageTray: string
  otherPagesTray: string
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

interface FieldErrors {
  sortOrder?: string
  name?: string
  pathPart?: string
  fileName?: string
}

const noGroups: TextDocumentGroup[] = []
const noDepartments: DepartmentOption[] = []
const noFieldErrors: FieldErrors = {}
const emptyDraft: Draft = {
  departmentId: '',
  sortOrder: '',
  name: '',
  language: '',
  pathPart: '',
  fileName: '',
  sourceDirectory: '',
  firstPageTray: '',
  otherPagesTray: '',
}
const draftFields = Object.keys(emptyDraft) as (keyof Draft)[]

// Auch gelöschte Bereiche, damit eine Gruppe mit einem gelöschten Bereich beschriftet bleibt.
const departmentOptionsParams = { includeDeleted: true } as const
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', departmentOptionsParams] as const

const languageLabels: Record<TextDocumentLanguage, string> = { de: 'Deutsch', fr: 'Französisch', it: 'Italienisch', en: 'Englisch' }

const languageLabel = (language: string | null): string =>
  language === null || language === '' ? 'Alle' : (languageLabels[language as TextDocumentLanguage] ?? language)

const isLanguage = (value: string): value is TextDocumentLanguage => (textDocumentLanguages as readonly string[]).includes(value)

function firstGroup(groups: readonly TextDocumentGroup[]): Selected {
  const group = groups[0]
  return group ? { kind: 'group', group } : { kind: 'none' }
}

function resolve(selection: Selection, groups: readonly TextDocumentGroup[]): Selected {
  if (selection.kind === 'none') {
    return firstGroup(groups)
  }
  if (selection.kind === 'new-group') {
    return { kind: 'new-group' }
  }
  const group = groups.find((entry) => entry.id === selection.groupId)
  if (!group) {
    return firstGroup(groups)
  }
  if (selection.kind === 'group' || selection.kind === 'new-document') {
    return { kind: selection.kind, group }
  }
  const entry = group.documents.find((candidate) => candidate.id === selection.id)
  return entry ? { kind: 'document', group, entry } : { kind: 'group', group }
}

const keyOfSelection = (selection: Selection): string =>
  selection.kind === 'group' ? `group:${selection.groupId}`
  : selection.kind === 'document' ? `document:${selection.groupId}:${selection.id}`
  : selection.kind === 'new-document' ? `new-document:${selection.groupId}`
  : selection.kind

const keyOf = (selected: Selected): string =>
  selected.kind === 'group' ? `group:${selected.group.id}`
  : selected.kind === 'document' ? `document:${selected.group.id}:${selected.entry.id}`
  : selected.kind === 'new-document' ? `new-document:${selected.group.id}`
  : selected.kind

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number =>
  selected.kind === 'group' ? selected.group.version
  : selected.kind === 'document' ? selected.entry.version
  : 0

/** Die Gruppe, zu der die Auswahl gehört; ohne Auswahl und bei einer neuen Gruppe keine. */
const groupOf = (selected: Selected): TextDocumentGroup | null => (selected.kind === 'none' || selected.kind === 'new-group' ? null : selected.group)

/** Vorschlag für die Sortierung eines neuen Eintrags: zehn mehr als die bisher grösste. */
function nextSortOrder(used: readonly number[]): string {
  const highest = used.reduce((max, value) => Math.max(max, value), 0)
  return String(Math.min(used.length === 0 ? 10 : highest + 10, textDocumentLimits.sortOrderMax))
}

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected, groups: readonly TextDocumentGroup[]): Editing {
  const draft: Draft =
    selected.kind === 'group' ?
      { ...emptyDraft, departmentId: selected.group.departmentId ?? '', sortOrder: String(selected.group.sortOrder), name: selected.group.name }
    : selected.kind === 'document' ?
      {
        ...emptyDraft,
        sortOrder: String(selected.entry.sortOrder),
        name: selected.entry.description,
        language: selected.entry.language ?? '',
        pathPart: selected.entry.pathPart,
        fileName: selected.entry.fileName,
        sourceDirectory: selected.entry.sourceDirectory,
        firstPageTray: selected.entry.firstPageTray,
        otherPagesTray: selected.entry.otherPagesTray,
      }
    : selected.kind === 'new-document' ? { ...emptyDraft, sortOrder: nextSortOrder(selected.group.documents.map((entry) => entry.sortOrder)) }
    : selected.kind === 'new-group' ? { ...emptyDraft, sortOrder: nextSortOrder(groups.map((group) => group.sortOrder)) }
    : emptyDraft
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const hasChanges = (editing: Editing): boolean => draftFields.some((field) => editing.draft[field] !== editing.original[field])

/** Die Sortierung als Zahl; `null`, wenn die Eingabe keine ganze Zahl im erlaubten Bereich ist. */
function parseSortOrder(input: string): number | null {
  const text = input.trim()
  if (!/^\d{1,6}$/.test(text)) {
    return null
  }
  const value = Number(text)
  return value <= textDocumentLimits.sortOrderMax ? value : null
}

/** Zeichen, die in einem Datei- oder Ordnernamen nicht vorkommen dürfen (ohne die Trennzeichen). */
const forbiddenInName = /[:*?"<>|]/

/** Der Dateiname ist ein Name ohne Verzeichnis. */
const isFileName = (text: string): boolean => !forbiddenInName.test(text) && !/[\\/]/.test(text) && !/^\.+$/.test(text)

/** Der Teilpfad ist ein Unterordner des Vorlagenpfads: ohne Laufwerk und ohne Schritt nach oben. */
const isPathPart = (text: string): boolean =>
  text
    .split(/[\\/]/)
    .map((segment) => segment.trim())
    .filter((segment) => segment !== '')
    .every((segment) => !forbiddenInName.test(segment) && !/^\.+$/.test(segment))

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  selected: Exclude<Selected, { kind: 'none' }>
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  sortOrder: number
  draft: Draft
}

interface RemoveJob {
  selected: Extract<Selected, { kind: 'group' | 'document' }>
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const lower = (text: string): string => text.toLocaleLowerCase('de-CH')

const bySortOrder = (a: TextDocumentGroup, b: TextDocumentGroup): number =>
  a.sortOrder - b.sortOrder || a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'base' }) || a.id.localeCompare(b.id)

const discardQuestion = 'Die Änderungen sind noch nicht gespeichert. Verwerfen?'

const nameInputId = 'text-document-name'
const sortInputId = 'text-document-sort'
const pathPartInputId = 'text-document-path-part'
const fileNameInputId = 'text-document-file-name'

export function TextDocumentsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('document.textdocuments.edit')
  const canRemove = hasPermission('document.textdocuments.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: textDocumentGroupsQueryKey,
    queryFn: textDocumentsApi.list,
  })
  const groups = data ?? noGroups

  // Bereiche für die Auswahlliste der Gruppe.
  const {
    data: departmentData,
    error: departmentError,
    refetch: refetchDepartments,
  } = useQuery({
    queryKey: departmentOptionsQueryKey,
    queryFn: () => departmentsApi.options(departmentOptionsParams),
  })
  const departments = departmentData ?? noDepartments
  const departmentsById = useMemo(() => new Map(departments.map((department) => [department.id, department])), [departments])
  const departmentLabel = (departmentId: string | null): string => {
    if (departmentId === null || departmentId === '') {
      return 'Alle Bereiche'
    }
    const department = departmentsById.get(departmentId)
    if (!department) {
      return departmentData === undefined ? '…' : '(unbekannter Bereich)'
    }
    return department.isDeleted ? `${department.name} (gelöscht)` : department.name
  }

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }, noGroups))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)
  const [filter, setFilter] = useState('')

  const selected = useMemo(() => resolve(selection, groups), [selection, groups])
  const selectedGroup = groupOf(selected)
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone =
    data !== undefined && selection.kind !== 'none' && selection.kind !== 'new-group' && keyOfSelection(selection) !== keyOf(selected)

  // Das Formular folgt der Auswahl und dem geladenen Stand – ausser es enthält Änderungen: Die
  // überschreibt ein neu geladener Stand nie; stattdessen erscheint ein Hinweis. Das wird beim
  // Rendern selbst nachgeführt, damit Formular und Auswahl keinen Durchgang lang auseinanderfallen.
  const loadedVersion = versionOf(selected)
  let editing = storedEditing
  if (editing.key !== keyOf(selected) || (editing.version !== loadedVersion && !hasChanges(editing))) {
    editing = startEditing(selected, groups)
    setEditing(editing)
  }
  const draft = editing.draft

  const isEditing = selected.kind !== 'none'
  const isGroupForm = selected.kind === 'group' || selected.kind === 'new-group'
  const isNew = selected.kind === 'new-group' || selected.kind === 'new-document'
  const isDirty = isEditing && (isNew || hasChanges(editing))
  /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = editing.version !== loadedVersion

  const needle = lower(filter.trim())
  const visibleDocuments = useMemo(() => {
    const entries = selectedGroup?.documents ?? []
    return needle === '' ? entries : (
        entries.filter((entry) => [entry.description, entry.pathPart, entry.fileName, entry.sourceDirectory].some((text) => lower(text).includes(needle)))
      )
  }, [selectedGroup, needle])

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

  const putInCache = (group: TextDocumentGroup) =>
    queryClient.setQueryData<TextDocumentGroup[]>(textDocumentGroupsQueryKey, (list = []) =>
      [...list.filter((entry) => entry.id !== group.id), group].sort(bySortOrder),
    )

  const dropFromCache = (groupId: string) =>
    queryClient.setQueryData<TextDocumentGroup[]>(textDocumentGroupsQueryKey, (list = []) => list.filter((entry) => entry.id !== groupId))

  /** Die Auswahllisten anderer Masken lesen dieselben Dokumente: Sie gelten nach jeder Änderung als veraltet. */
  const invalidateOptions = () => void queryClient.invalidateQueries({ queryKey: textDocumentOptionsQueryPrefix })

  const save = useMutation({
    mutationFn: async (job: SaveJob): Promise<{ group: TextDocumentGroup; next: Selection }> => {
      const target = job.selected
      const groupInput = {
        departmentId: job.draft.departmentId !== '' ? job.draft.departmentId : null,
        sortOrder: job.sortOrder,
        name: job.draft.name,
      }
      const documentInput = {
        sortOrder: job.sortOrder,
        language: isLanguage(job.draft.language) ? job.draft.language : null,
        description: job.draft.name,
        pathPart: job.draft.pathPart,
        fileName: job.draft.fileName,
        sourceDirectory: job.draft.sourceDirectory,
        firstPageTray: job.draft.firstPageTray,
        otherPagesTray: job.draft.otherPagesTray,
      }
      switch (target.kind) {
        case 'new-group': {
          const group = await textDocumentsApi.createGroup(groupInput)
          return { group, next: { kind: 'group', groupId: group.id } }
        }
        case 'group': {
          const group = await textDocumentsApi.updateGroup(target.group.id, job.version, groupInput)
          return { group, next: { kind: 'group', groupId: group.id } }
        }
        case 'new-document': {
          const before = new Set(target.group.documents.map((entry) => entry.id))
          const group = await textDocumentsApi.addDocument(target.group.id, documentInput)
          const added = group.documents.find((entry) => !before.has(entry.id))
          return { group, next: added ? { kind: 'document', groupId: group.id, id: added.id } : { kind: 'group', groupId: group.id } }
        }
        case 'document': {
          const group = await textDocumentsApi.updateDocument(target.group.id, target.entry.id, job.version, documentInput)
          return { group, next: { kind: 'document', groupId: group.id, id: target.entry.id } }
        }
      }
    },
    onSuccess: ({ group, next }) => {
      putInCache(group)
      invalidateOptions()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection(next)
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing(resolve(next, [group]), [group]))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ selected: target, version }: RemoveJob): Promise<{ removedGroupId: string } | { group: TextDocumentGroup }> => {
      if (target.kind === 'group') {
        await textDocumentsApi.removeGroup(target.group.id, version)
        return { removedGroupId: target.group.id }
      }
      return { group: await textDocumentsApi.removeDocument(target.group.id, target.entry.id, version) }
    },
    onSuccess: (result) => {
      if ('group' in result) {
        putInCache(result.group)
        setSelection({ kind: 'group', groupId: result.group.id })
      } else {
        dropFromCache(result.removedGroupId)
        setSelection({ kind: 'none' })
      }
      invalidateOptions()
      setError(null)
      setFieldErrors(noFieldErrors)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = (selected.kind === 'group' || selected.kind === 'document') && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Eintrag gewählt ist.
    if (!canSave) {
      return
    }
    // Nichts senden, was die API sicher ablehnt; alle übrigen Regeln prüft die API.
    const current = editing.draft
    const forGroup = selected.kind === 'group' || selected.kind === 'new-group'
    const problems: FieldErrors = {}
    const sortOrder = parseSortOrder(current.sortOrder)
    if (sortOrder === null) {
      problems.sortOrder = `Bitte eine ganze Zahl von 0 bis ${textDocumentLimits.sortOrderMax} eingeben.`
    }
    if (current.name.trim() === '') {
      problems.name = forGroup ? 'Bitte den Namen der Gruppe eingeben.' : 'Bitte die Beschreibung eingeben.'
    }
    if (!forGroup) {
      if (!isPathPart(current.pathPart)) {
        problems.pathPart = 'Der Teilpfad ist ein Unterordner des Vorlagenpfads: ohne Laufwerk, ohne «..» und ohne die Zeichen : * ? " < > |.'
      }
      if (current.fileName.trim() === '') {
        problems.fileName = 'Bitte den Dateinamen eingeben.'
      } else if (!isFileName(current.fileName.trim())) {
        problems.fileName = 'Der Dateiname darf kein Verzeichnis und keines der Zeichen \\ / : * ? " < > | enthalten.'
      }
    }
    const firstProblem =
      problems.sortOrder !== undefined ? sortInputId
      : problems.name !== undefined ? nameInputId
      : problems.pathPart !== undefined ? pathPartInputId
      : problems.fileName !== undefined ? fileNameInputId
      : null
    if (sortOrder === null || firstProblem !== null) {
      setFieldErrors(problems)
      setError(null)
      if (firstProblem !== null) {
        document.getElementById(firstProblem)?.focus()
      }
      return
    }
    setFieldErrors(noFieldErrors)
    startSave({ selected, version: editing.version, sortOrder, draft: current })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'group' && selected.kind !== 'document') {
      return
    }
    const question =
      selected.kind === 'group' ?
        `Soll die Gruppe «${selected.group.name}» gelöscht werden?\n\n` +
        (selected.group.documents.length === 0 ?
          'Sie enthält kein Dokument.'
        : `Ihre ${selected.group.documents.length} Dokumente stehen danach nicht mehr zur Auswahl.`) +
        ' Die Vorlagendateien selbst bleiben unverändert.'
      : `Soll das Dokument «${selected.entry.description}» der Gruppe «${selected.group.name}» gelöscht werden?\n\n` +
        'Es steht danach nicht mehr zur Auswahl. Die Vorlagendatei selbst bleibt unverändert.'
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
    setFieldErrors(noFieldErrors)
    discardChanges()
    void refetch()
    void refetchDepartments()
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

  const change = (patch: Partial<Draft>, field: keyof FieldErrors | null) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, ...patch } }))
    // Die eigene Meldung zu diesem Feld gilt für die alte Eingabe.
    if (field !== null && fieldErrors[field] !== undefined) {
      setFieldErrors((current) => ({ ...current, [field]: undefined }))
    }
  }

  const title =
    selected.kind === 'new-group' ? 'Neue Gruppe'
    : selected.kind === 'new-document' ? `Neues Dokument für ${selected.group.name}`
    : selected.kind === 'document' ? `${selected.group.name}: ${selected.entry.description}`
    : selected.kind === 'group' ? `Gruppe ${selected.group.name}`
    : 'Keine Gruppe gewählt'

  // Ein Konflikt oder ein inzwischen gelöschter Datensatz: der Anwender holt sich den aktuellen Stand.
  const offerReload = error !== null && (error.isConflict || error.status === 404) && !outdated

  // Ein Bereich, der nicht mehr zur Auswahl steht (gelöscht oder unbekannt), bleibt an der Gruppe sichtbar.
  const activeDepartments = departments.filter((department) => !department.isDeleted)
  const draftDepartmentListed = draft.departmentId === '' || activeDepartments.some((department) => department.id === draft.departmentId)

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Dokumente</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => select({ kind: 'new-group' })} disabled={busy || !canEdit} title="Neue Gruppe">
          Neue Gruppe
        </ToolbarButton>
        <ToolbarButton
          icon="plus"
          onClick={() => selectedGroup && select({ kind: 'new-document', groupId: selectedGroup.id })}
          disabled={busy || !selectedGroup || !canEdit}
          title={selectedGroup ? `Neues Dokument in der Gruppe ${selectedGroup.name}` : 'Zuerst eine Gruppe wählen'}
        >
          Neues Dokument
        </ToolbarButton>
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
          {offerReload && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
        </Banner>
      )}

      {departmentError && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={() => void refetchDepartments()}>Erneut versuchen</BannerAction>}>
          <p>Die Bereiche konnten nicht geladen werden: {(departmentError as Error).message}</p>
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
            <BannerAction onClick={() => setSelection(selectedGroup ? { kind: 'group', groupId: selectedGroup.id } : { kind: 'none' })}>Schliessen</BannerAction>
          }
        >
          <p className="font-medium">Der gewählte Datensatz ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      <Split>
        <SidePane as="nav" aria-label="Gruppen">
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
                onClick={() => select({ kind: 'group', groupId: group.id })}
                selected={selectedGroup?.id === group.id}
                leading={group.sortOrder}
                label={
                  <>
                    <span className="block truncate">{group.name}</span>
                    <span className="block truncate text-xs text-ink-subtle">{departmentLabel(group.departmentId)}</span>
                  </>
                }
                hint={group.documents.length}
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
            <FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit} className="max-w-4xl">
              {isGroupForm ? (
                <>
                  <Label htmlFor="text-document-department">Bereich</Label>
                  <Field>
                    <Select
                      id="text-document-department"
                      className="max-w-md"
                      value={draft.departmentId}
                      onChange={(event) => change({ departmentId: event.target.value }, null)}
                    >
                      <option value="">Alle Bereiche</option>
                      {activeDepartments.map((department) => (
                        <option key={department.id} value={department.id}>
                          {department.name}
                        </option>
                      ))}
                      {!draftDepartmentListed && <option value={draft.departmentId}>{departmentLabel(draft.departmentId)}</option>}
                    </Select>
                  </Field>
                </>
              ) : (
                <>
                  <Label htmlFor="text-document-group">Gruppe</Label>
                  <Field>
                    <TextInput id="text-document-group" className="max-w-md" readOnly disabled value={selectedGroup?.name ?? ''} />
                  </Field>
                </>
              )}

              <Label htmlFor={sortInputId}>Sortierung</Label>
              <Field error={fieldErrors.sortOrder ?? error?.messageFor('SortOrder')}>
                <NumberInput
                  id={sortInputId}
                  className="max-w-24"
                  inputMode="numeric"
                  maxLength={6}
                  autoComplete="off"
                  value={draft.sortOrder}
                  onChange={(event) => change({ sortOrder: event.target.value }, 'sortOrder')}
                />
              </Field>

              {!isGroupForm && (
                <>
                  <Label htmlFor="text-document-language">Sprache</Label>
                  <Field>
                    <Select
                      id="text-document-language"
                      className="max-w-48"
                      value={draft.language}
                      onChange={(event) => change({ language: event.target.value }, null)}
                    >
                      <option value="">Alle Sprachen</option>
                      {textDocumentLanguages.map((entry) => (
                        <option key={entry} value={entry}>
                          {languageLabels[entry]}
                        </option>
                      ))}
                    </Select>
                  </Field>
                </>
              )}

              <Label htmlFor={nameInputId}>{isGroupForm ? 'Name' : 'Beschreibung'}</Label>
              <Field error={fieldErrors.name}>
                <TextInput
                  id={nameInputId}
                  className="max-w-xl"
                  maxLength={isGroupForm ? textDocumentLimits.groupName : textDocumentLimits.description}
                  autoComplete="off"
                  value={draft.name}
                  onChange={(event) => change({ name: event.target.value }, 'name')}
                />
              </Field>

              {!isGroupForm && (
                <>
                  <Label htmlFor={pathPartInputId}>Teilpfad</Label>
                  <Field error={fieldErrors.pathPart}>
                    <TextInput
                      id={pathPartInputId}
                      className="max-w-xl"
                      maxLength={textDocumentLimits.pathPart}
                      autoComplete="off"
                      spellCheck={false}
                      value={draft.pathPart}
                      onChange={(event) => change({ pathPart: event.target.value }, 'pathPart')}
                    />
                    <FieldHint>Unterordner unter dem Vorlagenpfad des Bereichs; leer für den Vorlagenpfad selbst.</FieldHint>
                  </Field>

                  <Label htmlFor={fileNameInputId}>Dateiname</Label>
                  <Field error={fieldErrors.fileName}>
                    <TextInput
                      id={fileNameInputId}
                      className="max-w-xl"
                      maxLength={textDocumentLimits.fileName}
                      autoComplete="off"
                      spellCheck={false}
                      value={draft.fileName}
                      onChange={(event) => change({ fileName: event.target.value }, 'fileName')}
                    />
                  </Field>

                  <Label htmlFor="text-document-source-directory">Verzeichnis</Label>
                  <Field>
                    <TextInput
                      id="text-document-source-directory"
                      className="max-w-xl"
                      maxLength={textDocumentLimits.sourceDirectory}
                      autoComplete="off"
                      spellCheck={false}
                      value={draft.sourceDirectory}
                      onChange={(event) => change({ sourceDirectory: event.target.value }, null)}
                    />
                    <FieldHint>Nur zur Auskunft: wo die Vorlage bei der Erfassung lag.</FieldHint>
                  </Field>

                  <Label htmlFor="text-document-first-tray">Schacht erste Seite</Label>
                  <Field>
                    <TextInput
                      id="text-document-first-tray"
                      className="max-w-md"
                      maxLength={textDocumentLimits.tray}
                      autoComplete="off"
                      value={draft.firstPageTray}
                      onChange={(event) => change({ firstPageTray: event.target.value }, null)}
                    />
                  </Field>

                  <Label htmlFor="text-document-other-tray">Schacht Folgeseiten</Label>
                  <Field>
                    <TextInput
                      id="text-document-other-tray"
                      className="max-w-md"
                      maxLength={textDocumentLimits.tray}
                      autoComplete="off"
                      value={draft.otherPagesTray}
                      onChange={(event) => change({ otherPagesTray: event.target.value }, null)}
                    />
                    <FieldHint>Papierschächte beim Druck von Word-Dokumenten aus dieser Vorlage.</FieldHint>
                  </Field>
                </>
              )}
            </FormGrid>
          </Panel>

          <Bar>
            <SectionTitle level={2} rule={false} className="mb-0 mr-1">
              Dokumente
            </SectionTitle>
            <Label htmlFor="text-document-filter" srOnly>
              Dokumente durchsuchen
            </Label>
            <SearchInput
              id="text-document-filter"
              className="max-w-xs"
              placeholder="Suchen"
              autoComplete="off"
              value={filter}
              onChange={(event) => setFilter(event.target.value)}
            />
            {selectedGroup && (
              <span className="text-xs tabular-nums text-ink-subtle">
                {needle === '' ? selectedGroup.documents.length : `${visibleDocuments.length} von ${selectedGroup.documents.length}`}
              </span>
            )}
          </Bar>

          <ScrollArea>
            <Table singleLine>
              <TableHead>
                <tr>
                  <Th className="w-24" numeric>
                    Sortierung
                  </Th>
                  <Th className="w-28">Sprache</Th>
                  <Th>Beschreibung</Th>
                  <Th>Teilpfad</Th>
                  <Th>Dateiname</Th>
                  <Th className="w-40">Schächte</Th>
                </tr>
              </TableHead>
              <tbody>
                {selectedGroup &&
                  visibleDocuments.map((entry) => {
                    const isSelected = selected.kind === 'document' && selected.entry.id === entry.id
                    const trays = [entry.firstPageTray, entry.otherPagesTray].filter((tray) => tray !== '').join(' / ')
                    return (
                      <Tr
                        key={entry.id}
                        onClick={() => select({ kind: 'document', groupId: selectedGroup.id, id: entry.id })}
                        aria-selected={isSelected}
                        selected={isSelected}
                        focusable
                      >
                        <Td numeric>{entry.sortOrder}</Td>
                        <Td>{languageLabel(entry.language)}</Td>
                        <Td>{entry.description}</Td>
                        <Td muted>{entry.pathPart}</Td>
                        <Td>{entry.fileName}</Td>
                        <Td muted small>
                          {trays}
                        </Td>
                      </Tr>
                    )
                  })}
              </tbody>
            </Table>
            {selectedGroup && selectedGroup.documents.length === 0 && <ListMessage>Diese Gruppe hat noch kein Dokument.</ListMessage>}
            {selectedGroup && selectedGroup.documents.length > 0 && visibleDocuments.length === 0 && <ListMessage>Kein Dokument passt zur Suche.</ListMessage>}
          </ScrollArea>
        </MainPane>
      </Split>
    </Screen>
  )
}
