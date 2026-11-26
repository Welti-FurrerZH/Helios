import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { RichTextEditor } from '../../../components/richtext/RichTextEditor'
import {
  Badge,
  Banner,
  BannerAction,
  Bar,
  Button,
  CellButton,
  Field,
  FieldError,
  FieldHint,
  FormGrid,
  Label,
  ListMessage,
  MainPane,
  Panel,
  PaneTitle,
  Screen,
  ScreenTitle,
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
import { richTextToPlain, sanitizeRichText } from '../../../lib/richText'
import { useAuth } from '../../auth/authContext'
import { type DepartmentOption, departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { type Contract, type ContractInput, type ContractLanguage, contractApi, contractLanguages, contractLimits } from './contractApi'

// Maske «Vertrag» (Original: Context «Contract», Stammdaten › Offerte Einstellungen).
// Links die Verträge (im Original «Gruppe»), rechts der gewählte Vertrag mit seinen Textblöcken:
// je Textblock ein Titel und ein Vertragstext in den vier Sprachen. Vertrag und Textblöcke
// werden wie im Original in einem Zug gespeichert (Schaltfläche oder Ctrl+S).
//
// Name und Titel sind reiner Text. Der Vertragstext ist formatierter Text (fett, kursiv,
// unterstrichen, Aufzählung, Nummerierung; siehe docs/druck/formatierte-texte.md): Er wird nur im
// gemeinsamen Editor gezeigt und bearbeitet, nie von dieser Maske selbst als HTML ausgegeben.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'contract'; id: string }

/**
 * Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. Fehlt der Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt nichts als gewählt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'contract'; contract: Contract }

interface TextDraft {
  /** Titel, reiner Text. */
  title: string
  /** Vertragstext, formatierter Text in geprüfter Form (so, wie ihn auch der Editor liefert). */
  text: string
}

interface BlockDraft {
  /** Schlüssel in der Maske: die Id des Textblocks oder ein vorläufiger Schlüssel für einen neuen. */
  key: string
  /** Id des gespeicherten Textblocks; `null` für einen neuen. */
  id: string | null
  sortOrder: string
  texts: Record<ContractLanguage, TextDraft>
}

interface Draft {
  sortOrder: string
  name: string
  /** Id des Bereichs; leer für «alle Bereiche». */
  departmentId: string
  blocks: BlockDraft[]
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
  /** Der Textblock, der rechts bearbeitet wird (`BlockDraft.key`). */
  blockKey: string | null
}

/** Meldungen zu einzelnen Feldern: «Name», «SortOrder» oder `block:<Schlüssel>` für einen Textblock. */
type FieldErrors = Partial<Record<string, string>>

/** Ergebnis der Prüfung vor dem Senden. */
interface Check {
  errors: FieldErrors
  /** Sprache, in der der erste beanstandete Textblock den Fehler enthält. */
  language: ContractLanguage
}

const queryKey = ['quotation', 'contracts'] as const
const departmentsQueryKey = ['quotation', 'contracts', 'departments'] as const

const noContracts: Contract[] = []
const noDepartments: DepartmentOption[] = []
const noFieldErrors: FieldErrors = {}

const languageLabels: Record<ContractLanguage, string> = { de: 'Deutsch', fr: 'Französisch', it: 'Italienisch', en: 'Englisch' }

const emptyTexts = (): Record<ContractLanguage, TextDraft> => ({
  de: { title: '', text: '' },
  fr: { title: '', text: '' },
  it: { title: '', text: '' },
  en: { title: '', text: '' },
})

let newBlockCounter = 0
const newBlockKey = (): string => `new:${++newBlockCounter}`

function draftOf(contract: Contract): Draft {
  return {
    sortOrder: String(contract.sortOrder),
    name: contract.name,
    departmentId: contract.departmentId ?? '',
    blocks: contract.blocks.map((block) => {
      const texts = emptyTexts()
      for (const language of contractLanguages) {
        const entry = block.texts.find((text) => text.language === language)
        if (entry) {
          // Der Vertragstext kommt in geprüfter Form ins Formular – in derselben, in der ihn der
          // Editor zurückgibt. So gilt blosses Laden und Anzeigen nie als Änderung, auch wenn der
          // gespeicherte Text (noch) nicht in dieser Form vorliegt.
          texts[language] = { title: entry.title, text: sanitizeRichText(entry.text) }
        }
      }
      return { key: block.id, id: block.id, sortOrder: String(block.sortOrder), texts }
    }),
  }
}

function resolve(selection: Selection, contracts: readonly Contract[]): Selected {
  if (selection.kind !== 'contract') {
    return selection
  }
  const contract = contracts.find((entry) => entry.id === selection.id)
  return contract ? { kind: 'contract', contract } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'contract' ? `contract:${selected.contract.id}` : selected.kind)

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'contract' ? selected.contract.version : 0)

/**
 * Füllt das Formular aus dem gewählten Eintrag. Ein neuer Vertrag erhält die nächste freie
 * Sortierung (im Original: Anzahl der Gruppen + 1). `preferredBlock` bleibt gewählt, wenn es
 * den Textblock noch gibt.
 */
function startEditing(selected: Selected, nextSortOrder: number, preferredBlock: string | null = null): Editing {
  const draft: Draft =
    selected.kind === 'contract' ? draftOf(selected.contract) : { sortOrder: String(nextSortOrder), name: '', departmentId: '', blocks: [] }
  const blockKey = draft.blocks.some((block) => block.key === preferredBlock) ? preferredBlock : (draft.blocks[0]?.key ?? null)
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft, blockKey }
}

const sameBlock = (a: BlockDraft, b: BlockDraft | undefined): boolean =>
  a === b ||
  (b !== undefined &&
    a.key === b.key &&
    a.sortOrder === b.sortOrder &&
    contractLanguages.every((language) => a.texts[language].title === b.texts[language].title && a.texts[language].text === b.texts[language].text))

const hasChanges = (editing: Editing): boolean => {
  const { draft, original } = editing
  return !(
    draft === original ||
    (draft.sortOrder === original.sortOrder &&
      draft.name === original.name &&
      draft.departmentId === original.departmentId &&
      draft.blocks.length === original.blocks.length &&
      draft.blocks.every((block, index) => sameBlock(block, original.blocks[index])))
  )
}

/** Sortierung als ganze Zahl von 0 bis 999999; sonst `null`. */
function parseSortOrder(value: string): number | null {
  const text = value.trim()
  return /^\d{1,6}$/.test(text) ? Number(text) : null
}

const blockErrorKey = (key: string): string => `block:${key}`

const sortOrderMessage = `Bitte eine ganze Zahl von 0 bis ${contractLimits.sortOrder} eingeben.`

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Name und Sortierung des
 * Vertrags, je Textblock die Sortierung, der deutsche Titel und die Länge der Vertragstexte.
 * Die Längen von Name und Titel begrenzen die Eingabefelder; der Vertragstext ist formatierter
 * Text, begrenzt ist seine gespeicherte Zeichenkette samt den Elementen der Formatierung.
 */
function checkDraft(draft: Draft): Check {
  const errors: FieldErrors = {}
  let language: ContractLanguage | undefined
  if (parseSortOrder(draft.sortOrder) === null) {
    errors.SortOrder = sortOrderMessage
  }
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte einen Namen eingeben.'
  }
  for (const block of draft.blocks) {
    const tooLong = contractLanguages.find((entry) => block.texts[entry].text.length > contractLimits.text)
    let message: string | undefined
    let shown: ContractLanguage = 'de'
    if (parseSortOrder(block.sortOrder) === null) {
      message = `Sortierung des Textblocks: ${sortOrderMessage}`
    } else if (block.texts.de.title.trim() === '') {
      message = 'Bitte einen Titel auf Deutsch eingeben.'
    } else if (tooLong !== undefined) {
      message = `Der Vertragstext (${languageLabels[tooLong]}) ist samt Formatierung zu lang: höchstens ${contractLimits.text} Zeichen.`
      shown = tooLong
    }
    if (message !== undefined) {
      errors[blockErrorKey(block.key)] = message
      language ??= shown
    }
  }
  return { errors, language: language ?? 'de' }
}

/** Inhalt der Maske, wie ihn die API erwartet. Vorher `checkDraft` aufrufen. */
function toInput(draft: Draft): ContractInput {
  return {
    sortOrder: parseSortOrder(draft.sortOrder) ?? 0,
    name: draft.name.trim(),
    departmentId: draft.departmentId === '' ? null : draft.departmentId,
    blocks: draft.blocks.map((block) => ({
      id: block.id,
      sortOrder: parseSortOrder(block.sortOrder) ?? 0,
      texts: contractLanguages.map((language) => ({
        language,
        title: block.texts[language].title.trim(),
        // Der formatierte Text wird vor dem Senden noch einmal geprüft; massgebend ist die Prüfung der API.
        text: sanitizeRichText(block.texts[language].text),
      })),
    })),
  }
}

/** Reihenfolge der Liste wie in der API: nach Sortierung, dann nach Name. */
const byOrder = (a: Contract, b: Contract): number =>
  a.sortOrder - b.sortOrder || a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'accent' }) || a.id.localeCompare(b.id)

/**
 * Der Textblock, der nach dem Speichern gewählt bleibt: derselbe (über die Id), bei einem neu
 * angelegten jener mit gleichem deutschem Titel und gleicher Sortierung, den es vorher nicht gab.
 */
function blockAfterSave(sent: Draft, selectedKey: string | null, saved: Contract): string | null {
  const block = sent.blocks.find((entry) => entry.key === selectedKey)
  if (!block) {
    return null
  }
  if (block.id !== null) {
    return block.id
  }
  const known = new Set(sent.blocks.map((entry) => entry.id))
  const title = block.texts.de.title.trim()
  const match = saved.blocks.find(
    (entry) => !known.has(entry.id) && String(entry.sortOrder) === block.sortOrder.trim() && entry.texts.find((text) => text.language === 'de')?.title === title,
  )
  return match?.id ?? null
}

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Der Vertrag, der geändert wird; `null` für einen neuen. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  draft: Draft
  blockKey: string | null
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const departmentLabel = (department: DepartmentOption): string =>
  `${department.number} ${department.name}${department.isDeleted ? ' (gelöscht)' : ''}`.trim()

export function ContractsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht sind «Löschen» und das
  // Entfernen gespeicherter Textblöcke gesperrt. Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('quotation.contracts.edit')
  const canRemove = hasPermission('quotation.contracts.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey,
    queryFn: contractApi.list,
  })
  const contracts = data ?? noContracts

  // Bereiche für die Auswahlliste; auch gelöschte, damit ein alter Vertrag beschriftet bleibt.
  const departmentsQuery = useQuery({
    queryKey: departmentsQueryKey,
    queryFn: () => departmentsApi.options({ includeDeleted: true }),
  })
  const departments = departmentsQuery.data ?? noDepartments
  const departmentNames = useMemo(() => new Map(departments.map((department) => [department.id, departmentLabel(department)])), [departments])

  const nextSortOrder = useMemo(
    () => Math.min(contractLimits.sortOrder, contracts.reduce((highest, contract) => Math.max(highest, contract.sortOrder), 0) + 1),
    [contracts],
  )

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }, 1))
  const [language, setLanguage] = useState<ContractLanguage>('de')
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, contracts), [selection, contracts])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'contract' && selected.kind === 'none'

  // Das Formular folgt der Auswahl und dem geladenen Stand – ausser es enthält Änderungen: Die
  // überschreibt ein neu geladener Stand nie; stattdessen erscheint unten ein Hinweis. Das wird
  // beim Rendern selbst nachgeführt, damit Formular und Auswahl keinen Durchgang lang auseinanderfallen.
  const loadedVersion = versionOf(selected)
  let editing = storedEditing
  if (editing.key !== keyOf(selected) || (editing.version !== loadedVersion && !hasChanges(editing))) {
    editing = startEditing(selected, nextSortOrder, editing.key === keyOf(selected) ? editing.blockKey : null)
    setEditing(editing)
  }
  const draft = editing.draft
  const block = draft.blocks.find((entry) => entry.key === editing.blockKey) ?? null

  // Der Vertragstext, der rechts gezeigt wird (formatierter Text). Gezählt werden die Zeichen
  // des reinen Textes; begrenzt ist die gespeicherte Zeichenkette samt Formatierung.
  const currentText = block?.texts[language].text ?? ''
  const plainLength = useMemo(() => richTextToPlain(currentText).length, [currentText])
  const textTooLong = currentText.length > contractLimits.text

  const isEditing = selected.kind !== 'none'
  const isNew = selected.kind === 'new'
  const isDirty = isEditing && (isNew || hasChanges(editing))
  /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = editing.version !== loadedVersion

  /** Verwirft die Eingaben: Das Formular zeigt wieder, womit es gefüllt wurde. */
  const discardChanges = useCallback(
    () =>
      setEditing((current) => ({
        ...current,
        draft: current.original,
        blockKey: current.original.blocks.some((entry) => entry.key === current.blockKey) ? current.blockKey : (current.original.blocks[0]?.key ?? null),
      })),
    [],
  )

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

  const save = useMutation({
    mutationFn: ({ id, version, draft: values }: SaveJob): Promise<Contract> => {
      const input = toInput(values)
      return id === null ? contractApi.create(input) : contractApi.update(id, version, input)
    },
    onSuccess: (contract, job) => {
      queryClient.setQueryData<Contract[]>(queryKey, (list = []) => [...list.filter((entry) => entry.id !== contract.id), contract].sort(byOrder))
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'contract', id: contract.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'contract', contract }, 1, blockAfterSave(job.draft, job.blockKey, contract)))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await contractApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<Contract[]>(queryKey, (list = []) => list.filter((entry) => entry.id !== id))
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  /** Eingaben sind gesperrt: nichts gewählt, ein Aufruf läuft oder das Änderungsrecht fehlt. */
  const locked = !isEditing || busy || !canEdit
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'contract' && !busy && canRemove
  // Ein gespeicherter Textblock wird beim Speichern gelöscht; dafür verlangt die API das Löschrecht.
  const canRemoveBlock = block !== null && !locked && (block.id === null || canRemove)

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Vertrag gewählt oder neu ist.
    if (!canSave) {
      return
    }
    const check = checkDraft(editing.draft)
    setFieldErrors(check.errors)
    const firstInvalid = Object.keys(check.errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      if (firstInvalid.startsWith('block:')) {
        // Den Textblock mit der Meldung zeigen, in der Sprache, die sie betrifft (der deutsche
        // Titel steht auf dem Register «Deutsch»).
        setEditing((current) => ({ ...current, blockKey: firstInvalid.slice('block:'.length) }))
        setLanguage(check.language)
      } else {
        document.getElementById(firstInvalid === 'Name' ? 'contract-name' : 'contract-sort')?.focus()
      }
      return
    }
    startSave({
      id: selected.kind === 'contract' ? selected.contract.id : null,
      version: editing.version,
      draft: editing.draft,
      blockKey: editing.blockKey,
    })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'contract' || !canDelete) {
      return
    }
    const label = selected.contract.name || '(ohne Namen)'
    const count = selected.contract.blocks.length
    const blocksNote = count === 0 ? '' : count === 1 ? ' Sein Textblock wird mitgelöscht.' : ` Seine ${count} Textblöcke werden mitgelöscht.`
    if (window.confirm(`Soll der Vertrag «${label}» gelöscht werden?${blocksNote}`)) {
      remove.mutate({ id: selected.contract.id, version: editing.version })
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
    if (selection.kind === 'new') {
      // Ein neuer, noch nicht gespeicherter Vertrag besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetch()
    void departmentsQuery.refetch()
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

  // Das Original fragt beim Schliessen der Maske, ob gespeichert werden soll (Aktion «Closing»).
  // Hier fragt der Rahmen nach; beim Verlassen der Seite übernimmt das die Rückfrage des Browsers.
  useEffect(() => {
    if (!isDirty) {
      return
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [isDirty])

  /** Die eigene Meldung zu einem Feld gilt für die alte Eingabe. */
  const clearFieldError = (key: string) => {
    if (fieldErrors[key] !== undefined) {
      setFieldErrors((current) => ({ ...current, [key]: undefined }))
    }
  }

  const setField = (key: 'sortOrder' | 'name' | 'departmentId', value: string) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, [key]: value } }))
    clearFieldError(key === 'name' ? 'Name' : key === 'sortOrder' ? 'SortOrder' : 'DepartmentId')
  }

  /** Ändert den Textblock, der rechts bearbeitet wird. */
  const changeBlock = (change: (current: BlockDraft) => BlockDraft) => {
    const key = editing.blockKey
    if (key === null) {
      return
    }
    setEditing((current) => ({
      ...current,
      draft: { ...current.draft, blocks: current.draft.blocks.map((entry) => (entry.key === key ? change(entry) : entry)) },
    }))
    clearFieldError(blockErrorKey(key))
  }

  /**
   * Setzt den Titel oder den Vertragstext eines bestimmten Textblocks in einer bestimmten Sprache.
   * Textblock und Sprache stehen fest, wenn das Feld gezeichnet wird: Eine Meldung des Editors
   * landet so immer bei dem Text, den er zeigt. Meldet er denselben Text noch einmal (etwa beim
   * Einhängen), bleibt der Stand des Formulars derselbe – das gilt nicht als Änderung.
   */
  const setBlockText = (key: string, target: ContractLanguage, field: keyof TextDraft, value: string) => {
    setEditing((current) => {
      const entry = current.draft.blocks.find((candidate) => candidate.key === key)
      if (entry === undefined || entry.texts[target][field] === value) {
        return current
      }
      const changed: BlockDraft = { ...entry, texts: { ...entry.texts, [target]: { ...entry.texts[target], [field]: value } } }
      return { ...current, draft: { ...current.draft, blocks: current.draft.blocks.map((candidate) => (candidate.key === key ? changed : candidate)) } }
    })
    // Die eigene Meldung zum Textblock gilt für die alte Eingabe – aber nur, wenn sich etwas geändert hat.
    const shown = draft.blocks.find((candidate) => candidate.key === key)
    if (shown !== undefined && shown.texts[target][field] !== value) {
      clearFieldError(blockErrorKey(key))
    }
  }

  const addBlock = () => {
    if (locked) {
      return
    }
    const highest = draft.blocks.reduce((value, entry) => Math.max(value, parseSortOrder(entry.sortOrder) ?? 0), 0)
    const added: BlockDraft = {
      key: newBlockKey(),
      id: null,
      sortOrder: String(Math.min(contractLimits.sortOrder, highest + 1)),
      texts: emptyTexts(),
    }
    setEditing((current) => ({ ...current, draft: { ...current.draft, blocks: [...current.draft.blocks, added] }, blockKey: added.key }))
    setLanguage('de')
  }

  const removeBlock = () => {
    if (block === null || !canRemoveBlock) {
      return
    }
    const key = block.key
    setEditing((current) => {
      const index = current.draft.blocks.findIndex((entry) => entry.key === key)
      const blocks = current.draft.blocks.filter((entry) => entry.key !== key)
      return { ...current, draft: { ...current.draft, blocks }, blockKey: (blocks[index] ?? blocks[index - 1])?.key ?? null }
    })
    clearFieldError(blockErrorKey(key))
  }

  const selectBlock = (key: string) => setEditing((current) => ({ ...current, blockKey: key }))

  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(`Data.${property}`)
  const blockError = block === null ? undefined : fieldErrors[blockErrorKey(block.key)]

  const title =
    selected.kind === 'new' ? 'Neuer Vertrag'
    : selected.kind === 'contract' ? selected.contract.name || '(ohne Namen)'
    : 'Kein Vertrag gewählt'

  // Ein Bereich, den die Auswahlliste nicht kennt (z. B. weil sie nicht geladen werden konnte),
  // bleibt als eigener Eintrag wählbar, damit das Speichern ihn nicht stillschweigend entfernt.
  const unknownDepartment = draft.departmentId !== '' && !departmentNames.has(draft.departmentId)

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Vertrag</ScreenTitle>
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
          {error?.isConflict && !outdated && selected.kind === 'contract' && (
            <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>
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
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => setSelection({ kind: 'none' })}>Schliessen</BannerAction>}>
          <p className="font-medium">Der gewählte Datensatz ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      <Split>
        {/* Links: die Verträge (Original: Gruppe «Gruppe» mit Liste). */}
        <SidePane scroll>
          <Table singleLine>
            <TableHead>
              <tr>
                <Th className="w-16">Sort.</Th>
                <Th>Name</Th>
              </tr>
            </TableHead>
            <tbody>
              {contracts.map((contract) => {
                const isSelected = selected.kind === 'contract' && selected.contract.id === contract.id
                const department = contract.departmentId === null ? undefined : departmentNames.get(contract.departmentId)
                return (
                  <Tr key={contract.id} selected={isSelected}>
                    <Td className="align-top tabular-nums">{contract.sortOrder}</Td>
                    <Td flush>
                      {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                      <CellButton selected={isSelected} onClick={() => select({ kind: 'contract', id: contract.id })}>
                        {contract.name || <span className="text-ink-subtle">(ohne Namen)</span>}
                        {department !== undefined && <span className="ml-2 text-xs text-ink-subtle">{department}</span>}
                      </CellButton>
                    </Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {isLoading && <ListMessage loading>Lädt …</ListMessage>}
          {!isLoading && !loadError && contracts.length === 0 && <ListMessage>Noch kein Vertrag erfasst.</ListMessage>}
        </SidePane>

        {/* Rechts: der gewählte Vertrag mit seinen Textblöcken. */}
        <MainPane
          as="form"
          onSubmit={(event) => {
            event.preventDefault()
            onSave()
          }}
        >
          <Panel>
            <PaneTitle>{title}</PaneTitle>
            <FormGrid className="max-w-3xl">
              <Label htmlFor="contract-department">Bereich</Label>
              <Field error={fieldError('DepartmentId') ?? (departmentsQuery.error ? 'Die Bereiche konnten nicht geladen werden.' : undefined)}>
                <Select
                  id="contract-department"
                  className="max-w-md"
                  disabled={locked}
                  value={draft.departmentId}
                  onChange={(event) => setField('departmentId', event.target.value)}
                >
                  <option value="">(alle Bereiche)</option>
                  {unknownDepartment && <option value={draft.departmentId}>(unbekannter Bereich)</option>}
                  {departments
                    .filter((department) => !department.isDeleted || department.id === draft.departmentId)
                    .map((department) => (
                      <option key={department.id} value={department.id}>
                        {departmentLabel(department)}
                      </option>
                    ))}
                </Select>
              </Field>
              <Label htmlFor="contract-sort">Sortierung</Label>
              <Field error={fieldError('SortOrder')}>
                <TextInput
                  id="contract-sort"
                  className="max-w-24 tabular-nums"
                  inputMode="numeric"
                  maxLength={6}
                  disabled={locked}
                  aria-invalid={fieldError('SortOrder') !== undefined}
                  value={draft.sortOrder}
                  onChange={(event) => setField('sortOrder', event.target.value)}
                />
              </Field>
              <Label htmlFor="contract-name" required>
                Name
              </Label>
              <Field error={fieldError('Name')}>
                <TextInput
                  id="contract-name"
                  maxLength={contractLimits.name}
                  disabled={locked}
                  aria-required="true"
                  aria-invalid={fieldError('Name') !== undefined}
                  value={draft.name}
                  onChange={(event) => setField('name', event.target.value)}
                />
              </Field>
            </FormGrid>
          </Panel>

          <Split>
            {/* Die Textblöcke des Vertrags (Original: Liste unter «Vertrag»). */}
            <SidePane className="w-72">
              <Bar>
                <PaneTitle level={3} className="mb-0 mr-auto">
                  Textblöcke
                </PaneTitle>
                <Button size="sm" onClick={addBlock} disabled={locked}>
                  Hinzufügen
                </Button>
                <Button
                  size="sm"
                  onClick={removeBlock}
                  disabled={!canRemoveBlock}
                  title={block !== null && block.id !== null && !canRemove ? 'Dafür fehlt das Löschrecht.' : undefined}
                >
                  Entfernen
                </Button>
              </Bar>
              <ul className="min-h-0 flex-1 overflow-auto">
                {draft.blocks.map((entry) => {
                  const isCurrent = entry.key === editing.blockKey
                  const invalid = fieldErrors[blockErrorKey(entry.key)] !== undefined
                  return (
                    <li key={entry.key} className="border-b border-line">
                      <TreeItem
                        selected={isCurrent}
                        onClick={() => selectBlock(entry.key)}
                        leading={entry.sortOrder}
                        label={
                          <span className={invalid ? 'text-danger-text' : undefined}>
                            {entry.texts.de.title || <span className="text-ink-subtle">(ohne Titel)</span>}
                          </span>
                        }
                        trailing={entry.id === null ? <Badge tone="warning">neu</Badge> : undefined}
                      />
                    </li>
                  )
                })}
              </ul>
              {isEditing && draft.blocks.length === 0 && <ListMessage>Noch kein Textblock erfasst.</ListMessage>}
            </SidePane>

            {/* Der gewählte Textblock: Sortierung, dann Titel und Text je Sprache. */}
            <MainPane padded>
              {block === null ? (
                <p className="text-ink-subtle">{isEditing ? 'Kein Textblock gewählt.' : ''}</p>
              ) : (
                <>
                  {blockError && (
                    <FieldError role="alert" className="mb-2">
                      {blockError}
                    </FieldError>
                  )}
                  <div className="mb-2 flex flex-wrap items-end gap-4">
                    <div>
                      <Label htmlFor="contract-block-sort" stacked>
                        Sortierung
                      </Label>
                      <TextInput
                        id="contract-block-sort"
                        className="w-24 tabular-nums"
                        inputMode="numeric"
                        maxLength={6}
                        disabled={locked}
                        value={block.sortOrder}
                        onChange={(event) => changeBlock((current) => ({ ...current, sortOrder: event.target.value }))}
                      />
                    </div>
                    <SegmentedControl
                      aria-label="Sprache"
                      value={language}
                      onChange={setLanguage}
                      items={contractLanguages.map((entry) => {
                        // Der Vertragstext liegt im Formular in geprüfter Form vor: Ohne sichtbares Zeichen ist er leer.
                        const filled = block.texts[entry].title !== '' || block.texts[entry].text !== ''
                        return {
                          value: entry,
                          label: languageLabels[entry],
                          title: filled ? `${languageLabels[entry]}: erfasst` : `${languageLabels[entry]}: leer`,
                          mark: filled ? 'filled' : 'empty',
                        }
                      })}
                    />
                  </div>
                  <Label htmlFor="contract-block-title" stacked required={language === 'de'}>
                    Titel ({languageLabels[language]})
                  </Label>
                  <TextInput
                    id="contract-block-title"
                    className="mb-2"
                    maxLength={contractLimits.title}
                    disabled={locked}
                    aria-required={language === 'de'}
                    value={block.texts[language].title}
                    onChange={(event) => setBlockText(block.key, language, 'title', event.target.value)}
                  />
                  <Label htmlFor="contract-block-text" stacked>
                    Vertragstext ({languageLabels[language]})
                  </Label>
                  {/* Der Rand von 2 px lässt dem Fokusring des Editors Platz; sonst schnitte ihn der rollende Bereich ab. */}
                  <div className="-m-0.5 min-h-40 flex-1 overflow-auto p-0.5">
                    <RichTextEditor
                      // Je Textblock und Sprache ein eigener Editor: Nach einem Wechsel zeigt er den
                      // Text des gewählten Felds, ohne Schreibmarke und Rückgängig-Schritte des vorigen.
                      key={`${block.key}:${language}`}
                      id="contract-block-text"
                      ariaLabel={`Vertragstext (${languageLabels[language]})`}
                      value={currentText}
                      onChange={(value: string) => setBlockText(block.key, language, 'text', value)}
                      // Ohne Änderungsrecht (oder während ein Aufruf läuft) nur lesen: keine Werkzeugleiste, kein Eingeben.
                      disabled={locked}
                      invalid={textTooLong}
                      minHeightPx={240}
                    />
                  </div>
                  <FieldHint tone={textTooLong ? 'error' : 'subtle'}>
                    Fehlt der Titel oder der Text in einer Sprache, gilt dort der deutsche. {plainLength} Zeichen; gespeichert werden samt
                    Formatierung {currentText.length} von höchstens {contractLimits.text}.
                  </FieldHint>
                </>
              )}
            </MainPane>
          </Split>
          {/* Enter in einem einzeiligen Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
          <button type="submit" hidden disabled={!canSave} />
        </MainPane>
      </Split>
    </Screen>
  )
}
