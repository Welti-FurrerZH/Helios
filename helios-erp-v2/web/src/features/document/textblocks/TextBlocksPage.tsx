import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { RichTextEditor, type RichTextEditorHandle } from '../../../components/richtext/RichTextEditor'
import {
  Banner,
  BannerAction,
  Bar,
  Field,
  FieldError,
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
  SegmentedControl,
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
import { isRichTextEmpty, richTextToPlain, sanitizeRichText } from '../../../lib/richText'
import { useAuth } from '../../auth/authContext'
import { type DepartmentOption, departmentsApi } from '../../systemadmin/departments/departmentsApi'
import {
  type TextBlock,
  type TextBlockGroup,
  type TextBlockLanguage,
  type TextBlockTexts,
  textBlockGroupsQueryKey,
  textBlockLanguages,
  textBlockLimits,
  textBlockOptionsQueryPrefix,
  textBlocksApi,
} from './textBlocksApi'

// Maske «Textblock» (Original: Context «TextBlock», Titel «Textblockverwaltung»).
// Links die Gruppen, rechts das Formular des gewählten Eintrags und darunter die Textblöcke der
// gewählten Gruppe. Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S), je Eintrag.
// Name, Titel und Text werden je Sprache geführt (de, fr, it, en); Deutsch ist Pflicht.
// Name und Titel sind reiner Text. Der Text ist formatierter Text (docs/druck/formatierte-texte.md):
// Er wird im gemeinsamen Editor bearbeitet, in Liste und Suche als reiner Text verwendet und nie
// unmittelbar als HTML ausgegeben.

/** Was der Benutzer gewählt hat – nur Schlüssel; die Datensätze dazu stehen in der geladenen Liste. */
type Selection =
  | { kind: 'none' }
  | { kind: 'new-group' }
  | { kind: 'group'; groupId: string }
  | { kind: 'block'; groupId: string; id: string }
  | { kind: 'new-block'; groupId: string }

/**
 * Die Auswahl zusammen mit ihren Datensätzen aus der geladenen Liste. Ohne eigene Wahl gilt die
 * erste Gruppe. Fehlt ein gewählter Textblock (inzwischen von jemand anderem gelöscht), gilt
 * seine Gruppe als gewählt; fehlt die Gruppe, die erste. Damit kann nirgends auf einen Datensatz
 * zugegriffen werden, den es nicht mehr gibt.
 */
type Selected =
  | { kind: 'none' }
  | { kind: 'new-group' }
  | { kind: 'group'; group: TextBlockGroup }
  | { kind: 'new-block'; group: TextBlockGroup }
  | { kind: 'block'; group: TextBlockGroup; block: TextBlock }

interface Draft {
  /** Bereich der Gruppe; leer heisst «alle Bereiche». Nur für Gruppen. */
  departmentId: string
  /** Sortierung als Eingabe; geprüft wird vor dem Senden. */
  sortOrder: string
  /** Name der Gruppe oder Titel des Textblocks je Sprache. */
  name: TextBlockTexts
  /** Text des Textblocks je Sprache: geprüfter formatierter Text, leer ist ''. Nur für Textblöcke. */
  text: TextBlockTexts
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
  text?: string
}

const noGroups: TextBlockGroup[] = []
const noDepartments: DepartmentOption[] = []
const noFieldErrors: FieldErrors = {}
const emptyTexts: TextBlockTexts = { de: '', fr: '', it: '', en: '' }

// Auch gelöschte Bereiche, damit eine Gruppe mit einem gelöschten Bereich beschriftet bleibt.
const departmentOptionsParams = { includeDeleted: true } as const
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', departmentOptionsParams] as const

const languageLabels: Record<TextBlockLanguage, string> = { de: 'Deutsch', fr: 'Französisch', it: 'Italienisch', en: 'Englisch' }

function firstGroup(groups: readonly TextBlockGroup[]): Selected {
  const group = groups[0]
  return group ? { kind: 'group', group } : { kind: 'none' }
}

function resolve(selection: Selection, groups: readonly TextBlockGroup[]): Selected {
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
  if (selection.kind === 'group' || selection.kind === 'new-block') {
    return { kind: selection.kind, group }
  }
  const block = group.blocks.find((entry) => entry.id === selection.id)
  return block ? { kind: 'block', group, block } : { kind: 'group', group }
}

const keyOfSelection = (selection: Selection): string =>
  selection.kind === 'group' ? `group:${selection.groupId}`
  : selection.kind === 'block' ? `block:${selection.groupId}:${selection.id}`
  : selection.kind === 'new-block' ? `new-block:${selection.groupId}`
  : selection.kind

const keyOf = (selected: Selected): string =>
  selected.kind === 'group' ? `group:${selected.group.id}`
  : selected.kind === 'block' ? `block:${selected.group.id}:${selected.block.id}`
  : selected.kind === 'new-block' ? `new-block:${selected.group.id}`
  : selected.kind

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number =>
  selected.kind === 'group' ? selected.group.version
  : selected.kind === 'block' ? selected.block.version
  : 0

/** Die Gruppe, zu der die Auswahl gehört; ohne Auswahl und bei einer neuen Gruppe keine. */
const groupOf = (selected: Selected): TextBlockGroup | null => (selected.kind === 'none' || selected.kind === 'new-group' ? null : selected.group)

/** Vorschlag für die Sortierung eines neuen Eintrags: zehn mehr als die bisher grösste. */
function nextSortOrder(used: readonly number[]): string {
  const highest = used.reduce((max, value) => Math.max(max, value), 0)
  return String(Math.min(used.length === 0 ? 10 : highest + 10, textBlockLimits.sortOrderMax))
}

/**
 * Ein formatierter Text in der Form, die das Formular führt: geprüft (`sanitizeRichText`), ohne
 * sichtbares Zeichen ''. Auch der Editor liefert geprüften Text; weil die Prüfung für geprüften
 * Text nichts mehr ändert, weicht ein bloss geladener und angezeigter Text nie von seinem
 * Ausgangsstand ab.
 */
function formRichText(value: string | null | undefined): string {
  const checked = sanitizeRichText(value ?? '')
  return isRichTextEmpty(checked) ? '' : checked
}

const formRichTexts = (texts: TextBlockTexts): TextBlockTexts => ({
  de: formRichText(texts.de),
  fr: formRichText(texts.fr),
  it: formRichText(texts.it),
  en: formRichText(texts.en),
})

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected, groups: readonly TextBlockGroup[]): Editing {
  const draft: Draft =
    selected.kind === 'group' ?
      { departmentId: selected.group.departmentId ?? '', sortOrder: String(selected.group.sortOrder), name: selected.group.name, text: emptyTexts }
    : selected.kind === 'block' ?
      // Der Text wird vor dem Anzeigen geprüft; derselbe geprüfte Stand gilt als Ausgangsstand.
      { departmentId: '', sortOrder: String(selected.block.sortOrder), name: selected.block.title, text: formRichTexts(selected.block.text) }
    : selected.kind === 'new-block' ?
      { departmentId: '', sortOrder: nextSortOrder(selected.group.blocks.map((block) => block.sortOrder)), name: emptyTexts, text: emptyTexts }
    : selected.kind === 'new-group' ?
      { departmentId: '', sortOrder: nextSortOrder(groups.map((group) => group.sortOrder)), name: emptyTexts, text: emptyTexts }
    : { departmentId: '', sortOrder: '', name: emptyTexts, text: emptyTexts }
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const sameTexts = (a: TextBlockTexts, b: TextBlockTexts): boolean => textBlockLanguages.every((language) => a[language] === b[language])

const hasChanges = (editing: Editing): boolean =>
  editing.draft.departmentId !== editing.original.departmentId ||
  editing.draft.sortOrder !== editing.original.sortOrder ||
  !sameTexts(editing.draft.name, editing.original.name) ||
  !sameTexts(editing.draft.text, editing.original.text)

/** Die Sortierung als Zahl; `null`, wenn die Eingabe keine ganze Zahl im erlaubten Bereich ist. */
function parseSortOrder(input: string): number | null {
  const text = input.trim()
  if (!/^\d{1,6}$/.test(text)) {
    return null
  }
  const value = Number(text)
  return value <= textBlockLimits.sortOrderMax ? value : null
}

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  selected: Exclude<Selected, { kind: 'none' }>
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  departmentId: string | null
  sortOrder: number
  name: TextBlockTexts
  text: TextBlockTexts
}

interface RemoveJob {
  selected: Extract<Selected, { kind: 'group' | 'block' }>
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const lower = (text: string): string => text.toLocaleLowerCase('de-CH')

const bySortOrder = (a: TextBlockGroup, b: TextBlockGroup): number =>
  a.sortOrder - b.sortOrder || a.name.de.localeCompare(b.name.de, 'de-CH', { sensitivity: 'base' }) || a.id.localeCompare(b.id)

/** Erste nicht leere Zeile eines reinen Textes für die Liste. */
const firstLine = (text: string): string => text.split('\n').find((line) => line.trim() !== '') ?? ''

/** Die Texte eines Textblocks als reiner Text je Sprache: für die Liste und die Suche. */
const plainTextsOf = (block: TextBlock): TextBlockTexts => ({
  de: richTextToPlain(block.text.de),
  fr: richTextToPlain(block.text.fr),
  it: richTextToPlain(block.text.it),
  en: richTextToPlain(block.text.en),
})

const discardQuestion = 'Die Änderungen sind noch nicht gespeichert. Verwerfen?'

const nameInputId = 'text-block-name'
const sortInputId = 'text-block-sort'
const textInputId = 'text-block-text'

export function TextBlocksPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('document.textblocks.edit')
  const canRemove = hasPermission('document.textblocks.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: textBlockGroupsQueryKey,
    queryFn: textBlocksApi.list,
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
  const [language, setLanguage] = useState<TextBlockLanguage>('de')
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
  const isNew = selected.kind === 'new-group' || selected.kind === 'new-block'
  const isDirty = isEditing && (isNew || hasChanges(editing))
  /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = editing.version !== loadedVersion

  // Liste und Suche arbeiten mit dem reinen Text: Die Elemente der Formatierung gehören nicht zum
  // Inhalt und dürfen weder erscheinen noch gefunden werden.
  const plainTexts = useMemo(
    () => new Map((selectedGroup?.blocks ?? []).map((block) => [block.id, plainTextsOf(block)] as const)),
    [selectedGroup],
  )

  const needle = lower(filter.trim())
  const visibleBlocks = useMemo(() => {
    const blocks = selectedGroup?.blocks ?? []
    return needle === '' ? blocks : (
        blocks.filter((block) => {
          const plain = plainTexts.get(block.id) ?? emptyTexts
          return textBlockLanguages.some((entry) => lower(block.title[entry]).includes(needle) || lower(plain[entry]).includes(needle))
        })
      )
  }, [selectedGroup, plainTexts, needle])

  /** Der Editor des Textes; er erhält nach einer gescheiterten Prüfung den Fokus. */
  const textEditor = useRef<RichTextEditorHandle>(null)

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

  const putInCache = (group: TextBlockGroup) =>
    queryClient.setQueryData<TextBlockGroup[]>(textBlockGroupsQueryKey, (list = []) =>
      [...list.filter((entry) => entry.id !== group.id), group].sort(bySortOrder),
    )

  const dropFromCache = (groupId: string) =>
    queryClient.setQueryData<TextBlockGroup[]>(textBlockGroupsQueryKey, (list = []) => list.filter((entry) => entry.id !== groupId))

  /** Die Auswahllisten anderer Masken lesen dieselben Textblöcke: Sie gelten nach jeder Änderung als veraltet. */
  const invalidateOptions = () => void queryClient.invalidateQueries({ queryKey: textBlockOptionsQueryPrefix })

  const save = useMutation({
    mutationFn: async (job: SaveJob): Promise<{ group: TextBlockGroup; next: Selection }> => {
      const target = job.selected
      const groupInput = { departmentId: job.departmentId, sortOrder: job.sortOrder, name: job.name }
      const blockInput = { sortOrder: job.sortOrder, title: job.name, text: job.text }
      switch (target.kind) {
        case 'new-group': {
          const group = await textBlocksApi.createGroup(groupInput)
          return { group, next: { kind: 'group', groupId: group.id } }
        }
        case 'group': {
          const group = await textBlocksApi.updateGroup(target.group.id, job.version, groupInput)
          return { group, next: { kind: 'group', groupId: group.id } }
        }
        case 'new-block': {
          const before = new Set(target.group.blocks.map((entry) => entry.id))
          const group = await textBlocksApi.addBlock(target.group.id, blockInput)
          const added = group.blocks.find((entry) => !before.has(entry.id))
          return { group, next: added ? { kind: 'block', groupId: group.id, id: added.id } : { kind: 'group', groupId: group.id } }
        }
        case 'block': {
          const group = await textBlocksApi.updateBlock(target.group.id, target.block.id, job.version, blockInput)
          return { group, next: { kind: 'block', groupId: group.id, id: target.block.id } }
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
    mutationFn: async ({ selected: target, version }: RemoveJob): Promise<{ removedGroupId: string } | { group: TextBlockGroup }> => {
      if (target.kind === 'group') {
        await textBlocksApi.removeGroup(target.group.id, version)
        return { removedGroupId: target.group.id }
      }
      return { group: await textBlocksApi.removeBlock(target.group.id, target.block.id, version) }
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
  const canDelete = (selected.kind === 'group' || selected.kind === 'block') && !busy && canRemove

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
      problems.sortOrder = `Bitte eine ganze Zahl von 0 bis ${textBlockLimits.sortOrderMax} eingeben.`
    }
    if (current.name.de.trim() === '') {
      problems.name = forGroup ? 'Bitte den Namen auf Deutsch eingeben.' : 'Bitte den Titel auf Deutsch eingeben.'
    }
    // Gesendet wird der geprüfte formatierte Text; an ihm misst auch die API die Höchstlänge.
    const text = forGroup ? emptyTexts : formRichTexts(current.text)
    const tooLong = textBlockLanguages.find((entry) => text[entry].length > textBlockLimits.text)
    if (tooLong !== undefined) {
      problems.text = `Der Text (${languageLabels[tooLong]}) ist zu lang: Mit der Formatierung sind höchstens ${textBlockLimits.text} Zeichen möglich.`
    }
    if (sortOrder === null || problems.name !== undefined || problems.text !== undefined) {
      setFieldErrors(problems)
      setError(null)
      if (problems.sortOrder !== undefined) {
        document.getElementById(sortInputId)?.focus()
      } else if (problems.name !== undefined) {
        // Der fehlende Text ist der deutsche: die Sprache dorthin umschalten.
        setLanguage('de')
        document.getElementById(nameInputId)?.focus()
      } else {
        if (tooLong !== undefined) {
          setLanguage(tooLong)
        }
        // Erst nach dem Umschalten der Sprache: Der Editor der neuen Sprache ist dann eingesetzt.
        window.setTimeout(() => textEditor.current?.focus(), 0)
      }
      return
    }
    setFieldErrors(noFieldErrors)
    startSave({
      selected,
      version: editing.version,
      departmentId: forGroup && current.departmentId !== '' ? current.departmentId : null,
      sortOrder,
      name: current.name,
      text,
    })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'group' && selected.kind !== 'block') {
      return
    }
    const question =
      selected.kind === 'group' ?
        `Soll die Gruppe «${selected.group.name.de}» gelöscht werden?\n\n` +
        (selected.group.blocks.length === 0 ?
          'Sie enthält keinen Textblock.'
        : `Ihre ${selected.group.blocks.length} Textblöcke stehen danach nicht mehr zur Auswahl.`) +
        ' Bereits in Dokumente eingefügte Texte bleiben unverändert.'
      : `Soll der Textblock «${selected.block.title.de}» der Gruppe «${selected.group.name.de}» gelöscht werden?\n\n` +
        'Er steht danach nicht mehr zur Auswahl. Bereits in Dokumente eingefügte Texte bleiben unverändert.'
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

  /**
   * Übernimmt den Text aus dem Editor. Ein Text ohne sichtbares Zeichen ist ''; meldet der Editor,
   * was das Formular schon führt (z. B. beim blossen Anzeigen eines geladenen Textes), ändert sich
   * nichts – auch nicht die Anzeige «Nicht gespeicherte Änderungen».
   */
  const changeText = (textLanguage: TextBlockLanguage, value: string) => {
    const next = isRichTextEmpty(value) ? '' : value
    setEditing((current) =>
      current.draft.text[textLanguage] === next ? current : { ...current, draft: { ...current.draft, text: { ...current.draft.text, [textLanguage]: next } } },
    )
    if (fieldErrors.text !== undefined) {
      setFieldErrors((current) => ({ ...current, text: undefined }))
    }
  }

  const title =
    selected.kind === 'new-group' ? 'Neue Gruppe'
    : selected.kind === 'new-block' ? `Neuer Textblock für ${selected.group.name.de}`
    : selected.kind === 'block' ? `${selected.group.name.de}: ${selected.block.title.de}`
    : selected.kind === 'group' ? `Gruppe ${selected.group.name.de}`
    : 'Keine Gruppe gewählt'

  // Ein Konflikt oder ein inzwischen gelöschter Datensatz: der Anwender holt sich den aktuellen Stand.
  const offerReload = error !== null && (error.isConflict || error.status === 404) && !outdated

  // Ein Bereich, der nicht mehr zur Auswahl steht (gelöscht oder unbekannt), bleibt an der Gruppe sichtbar.
  const activeDepartments = departments.filter((department) => !department.isDeleted)
  const draftDepartmentListed = draft.departmentId === '' || activeDepartments.some((department) => department.id === draft.departmentId)

  const nameMaxLength = isGroupForm ? textBlockLimits.groupName : textBlockLimits.title
  const nameLabel = isGroupForm ? 'Name' : 'Titel'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Textblock</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => select({ kind: 'new-group' })} disabled={busy || !canEdit} title="Neue Gruppe">
          Neue Gruppe
        </ToolbarButton>
        <ToolbarButton
          icon="plus"
          onClick={() => selectedGroup && select({ kind: 'new-block', groupId: selectedGroup.id })}
          disabled={busy || !selectedGroup || !canEdit}
          title={selectedGroup ? `Neuer Textblock in der Gruppe ${selectedGroup.name.de}` : 'Zuerst eine Gruppe wählen'}
        >
          Neuer Textblock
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
                    <span className="block truncate">{group.name.de}</span>
                    <span className="block truncate text-xs text-ink-subtle">{departmentLabel(group.departmentId)}</span>
                  </>
                }
                hint={group.blocks.length}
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
                  <Label htmlFor="text-block-department">Bereich</Label>
                  <Field>
                    <Select
                      id="text-block-department"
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
                  <Label htmlFor="text-block-group">Gruppe</Label>
                  <Field>
                    <TextInput id="text-block-group" className="max-w-md" readOnly disabled value={selectedGroup?.name.de ?? ''} />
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

              <Label>Sprache</Label>
              <div className="flex min-h-8 flex-wrap items-center gap-x-3 gap-y-1">
                {/* Der Umschalter besteht nicht aus Formularfeldern: Im gesperrten Formular bleibt er bedienbar,
                    auch wer nur lesen darf, wechselt die Sprache. */}
                <SegmentedControl
                  aria-label="Sprache der Texte"
                  size="sm"
                  value={language}
                  onChange={setLanguage}
                  items={textBlockLanguages.map((entry) => {
                    // Der Text im Formular ist geprüft: Ohne sichtbares Zeichen ist er ''.
                    const filled = draft.name[entry].trim() !== '' || (!isGroupForm && draft.text[entry] !== '')
                    return {
                      value: entry,
                      label: languageLabels[entry],
                      title: filled ? `${languageLabels[entry]}: erfasst` : `${languageLabels[entry]}: nicht erfasst`,
                      mark: filled ? 'filled' : 'empty',
                      markLabel: filled ? 'erfasst' : 'nicht erfasst',
                    }
                  })}
                />
                <span className="text-xs text-ink-subtle">
                  {language === 'de' ? 'Deutsch ist Pflicht.' : 'Ohne Eingabe gilt in dieser Sprache der deutsche Text.'}
                </span>
              </div>

              <Label htmlFor={nameInputId}>
                {nameLabel} ({language})
              </Label>
              <Field error={fieldErrors.name}>
                <TextInput
                  id={nameInputId}
                  className="max-w-xl"
                  maxLength={nameMaxLength}
                  autoComplete="off"
                  lang={language}
                  value={draft.name[language]}
                  onChange={(event) => change({ name: { ...draft.name, [language]: event.target.value } }, 'name')}
                />
              </Field>

              {!isGroupForm && (
                <>
                  <Label>Text ({language})</Label>
                  <div lang={language}>
                    {/* Ein Editor je Eintrag und Sprache: Wechselt eines von beiden, beginnt er mit dem Text von dort.
                        Das umgebende, gesperrte Formular sperrt den Editor nicht von selbst; er wird ausdrücklich
                        gesperrt, auch für Benutzer ohne Änderungsrecht (sie lesen den formatierten Text). */}
                    <RichTextEditor
                      key={`${editing.key}:${language}`}
                      ref={textEditor}
                      id={textInputId}
                      ariaLabel={`Text (${languageLabels[language]})`}
                      value={draft.text[language]}
                      onChange={(value: string) => changeText(language, value)}
                      disabled={!isEditing || busy || !canEdit}
                      invalid={fieldErrors.text !== undefined}
                      placeholder={language === 'de' ? undefined : 'Ohne Eingabe gilt in dieser Sprache der deutsche Text.'}
                      minHeightPx={192}
                    />
                    <FieldHint>
                      Formatierter Text (fett, kursiv, unterstrichen, Aufzählung, Nummerierung). {draft.text[language].length} von {textBlockLimits.text}{' '}
                      Zeichen einschliesslich der Formatierung.
                    </FieldHint>
                    {fieldErrors.text && <FieldError>{fieldErrors.text}</FieldError>}
                  </div>
                </>
              )}
            </FormGrid>
          </Panel>

          <Bar>
            <SectionTitle level={2} rule={false} className="mb-0 mr-1">
              Textblöcke
            </SectionTitle>
            <Label htmlFor="text-block-filter" srOnly>
              Textblöcke durchsuchen
            </Label>
            <SearchInput
              id="text-block-filter"
              className="max-w-xs"
              placeholder="Suchen"
              autoComplete="off"
              value={filter}
              onChange={(event) => setFilter(event.target.value)}
            />
            {selectedGroup && (
              <span className="text-xs tabular-nums text-ink-subtle">
                {needle === '' ? selectedGroup.blocks.length : `${visibleBlocks.length} von ${selectedGroup.blocks.length}`}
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
                  <Th className="w-1/3">Titel</Th>
                  <Th>Text</Th>
                  <Th className="w-28">Sprachen</Th>
                </tr>
              </TableHead>
              <tbody>
                {selectedGroup &&
                  visibleBlocks.map((block) => {
                    const isSelected = selected.kind === 'block' && selected.block.id === block.id
                    // Die Liste zeigt den reinen Text; eine Sprache gilt als erfasst, wenn Titel oder Text sichtbare Zeichen haben.
                    const plain = plainTexts.get(block.id) ?? emptyTexts
                    return (
                      <Tr
                        key={block.id}
                        onClick={() => select({ kind: 'block', groupId: selectedGroup.id, id: block.id })}
                        aria-selected={isSelected}
                        selected={isSelected}
                        focusable
                      >
                        <Td numeric>{block.sortOrder}</Td>
                        <Td>{block.title.de}</Td>
                        <Td muted>{firstLine(plain.de)}</Td>
                        <Td muted small>
                          {textBlockLanguages.filter((entry) => block.title[entry] !== '' || plain[entry].trim() !== '').join(', ')}
                        </Td>
                      </Tr>
                    )
                  })}
              </tbody>
            </Table>
            {selectedGroup && selectedGroup.blocks.length === 0 && <ListMessage>Diese Gruppe hat noch keinen Textblock.</ListMessage>}
            {selectedGroup && selectedGroup.blocks.length > 0 && visibleBlocks.length === 0 && <ListMessage>Kein Textblock passt zur Suche.</ListMessage>}
          </ScrollArea>
        </MainPane>
      </Split>
    </Screen>
  )
}
