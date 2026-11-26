import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Badge,
  Banner,
  BannerAction,
  Bar,
  Button,
  CellButton,
  Checkbox,
  Field,
  FieldError,
  FieldHint,
  Fieldset,
  FormGrid,
  Icon,
  Label,
  ListMessage,
  MainPane,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
  Section,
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
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import { type TextDocumentGroupOption, textDocumentOptionsQueryKey, textDocumentsApi } from '../../document/textdocuments/textDocumentsApi'
import { type DepartmentOption, departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { type TypeValueItem, typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import {
  type ProjectChecklist,
  type ProjectChecklistInput,
  checklistContextTypes,
  orderStatusTypeKey,
  projectChecklistApi,
  projectChecklistLimits,
  projectChecklistsQueryKey,
} from './projectChecklistApi'

// Maske «Projektcheckliste» (Original: Context «ProjectChecklist», Stammdaten).
// Links die Liste der Checklisten mit dem Filter nach Bereich, rechts die Angaben der gewählten
// Checkliste und ihre Punkte (Liste «Details» im Original). Gespeichert wird ausdrücklich
// (Schaltfläche oder Ctrl+S), die Checkliste samt allen Punkten in einem Schritt.
//
// Das Dossier kopiert die Punkte nicht, es verweist darauf: Eine Änderung hier wirkt auf alle
// Dossiers, die die Checkliste verwenden. Ein entfernter Punkt bleibt in bestehenden Dossiers
// beschriftet, erzeugt aber keine neuen Schritte mehr.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'checklist'; id: string }

/** Die Auswahl zusammen mit ihrem Datensatz. Fehlt er (inzwischen gelöscht), gilt nichts als gewählt. */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'checklist'; checklist: ProjectChecklist }

interface StepDraft {
  /** Schlüssel in der Maske; bei neuen Punkten ein vorläufiger. */
  key: string
  /** Id des gespeicherten Punktes; `null` für einen neuen. */
  id: string | null
  sortOrder: string
  name: string
  /** Auftragsstatus als Nummer; «0» = keiner. */
  orderStatus: string
  /** Anwendung als Nummer; leer oder «0» = keine. */
  contextType: string
  /** Referenz als Nummer; leer oder «0» = keine. */
  referenceContextType: string
  /** Dokument der Maske «Dokumente»; leer = keines. */
  textDocumentId: string
  isUserInput: boolean
  isRequired: boolean
  /**
   * Alte Nummer des Dokuments aus der Datenübernahme. Sie wird unverändert zurückgesendet und
   * geleert, sobald der Benutzer das Dokument ändert: Sie beschreibt dann nicht mehr, was gilt, und
   * ein späterer Lauf der Übernahme soll die Wahl des Benutzers nicht überschreiben.
   */
  textDocumentLegacyId: number | null
  // In der Maske nicht sichtbar; wird unverändert zurückgesendet.
  isMultipleUse: boolean
}

interface Draft {
  name: string
  /** Bereich; leer = kein Bereich. */
  departmentId: string
  /** Sparte; leer = keine Sparte. */
  branchId: string
  isProject: boolean
  isSerialInvoice: boolean
  isPreliminaryPayment: boolean
  steps: StepDraft[]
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

/** Ergebnis der Prüfung vor dem Senden. */
interface Check {
  errors: FieldErrors
  /** Eingabefeld, das den Fokus erhält. */
  focusId?: string
}

/** Auch gelöschte Bereiche und Sparten, damit ein alter Verweis beschriftet werden kann. */
const departmentOptionsParams = { includeDeleted: true } as const
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', departmentOptionsParams] as const

/** Auch gelöschte Werte, damit die Nummer in einem bestehenden Punkt beschriftet werden kann. */
const typeLookupOptions = { includeDeleted: true } as const

const noChecklists: ProjectChecklist[] = []
const noDepartments: DepartmentOption[] = []
const noTypes: TypeValueItem[] = []
const noDocumentGroups: TextDocumentGroupOption[] = []
const noFieldErrors: FieldErrors = {}

// Alle Gruppen aller Bereiche und Sprachen; nach dem Bereich der Checkliste wird hier gefiltert.
// Der Schlüssel beginnt wie alle Auswahllisten der Dokumente: Die Maske «Dokumente» erklärt ihn
// nach jeder Änderung für veraltet.
const textDocumentOptionsKey = textDocumentOptionsQueryKey()

interface DocumentChoice {
  id: string
  label: string
  /** Bereich der Gruppe; `null` = alle Bereiche. */
  departmentId: string | null
}

/** Die Dokumente aller Gruppen in der Reihenfolge der Auswahlliste, beschriftet mit Gruppe, Beschreibung und Sprache. */
const documentChoicesOf = (groups: readonly TextDocumentGroupOption[]): DocumentChoice[] =>
  groups.flatMap((group) =>
    group.documents.map((entry) => ({
      id: entry.id,
      label: `${group.name || '(ohne Namen)'} – ${entry.description || entry.fileName}${entry.language === null ? '' : ` (${entry.language.toUpperCase()})`}`,
      departmentId: group.departmentId,
    })),
  )

let nextStepKey = 1

const newStep = (sortOrder: number): StepDraft => ({
  key: `new-${nextStepKey++}`,
  id: null,
  sortOrder: String(sortOrder),
  name: '',
  orderStatus: '0',
  contextType: '',
  referenceContextType: '',
  textDocumentId: '',
  isUserInput: false,
  isRequired: false,
  textDocumentLegacyId: null,
  isMultipleUse: false,
})

const emptyDraft = (): Draft => ({
  name: '',
  departmentId: '',
  branchId: '',
  isProject: false,
  isSerialInvoice: false,
  isPreliminaryPayment: false,
  steps: [],
})

/** Nummer als Eingabe: 0 («keine») bleibt leer. */
const numberText = (value: number): string => (value === 0 ? '' : String(value))

function draftOf(checklist: ProjectChecklist): Draft {
  return {
    name: checklist.name,
    departmentId: checklist.departmentId ?? '',
    branchId: checklist.branchId ?? '',
    isProject: checklist.isProject,
    isSerialInvoice: checklist.isSerialInvoice,
    isPreliminaryPayment: checklist.isPreliminaryPayment,
    steps: checklist.steps.map((step) => ({
      key: step.id,
      id: step.id,
      sortOrder: String(step.sortOrder),
      name: step.name,
      orderStatus: String(step.orderStatus),
      contextType: numberText(step.contextType),
      referenceContextType: numberText(step.referenceContextType),
      textDocumentId: step.textDocumentId ?? '',
      isUserInput: step.isUserInput,
      isRequired: step.isRequired,
      textDocumentLegacyId: step.textDocumentLegacyId,
      isMultipleUse: step.isMultipleUse,
    })),
  }
}

function resolve(selection: Selection, checklists: readonly ProjectChecklist[]): Selected {
  if (selection.kind !== 'checklist') {
    return selection
  }
  const checklist = checklists.find((entry) => entry.id === selection.id)
  return checklist ? { kind: 'checklist', checklist } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'checklist' ? `checklist:${selected.checklist.id}` : selected.kind)

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'checklist' ? selected.checklist.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft = selected.kind === 'checklist' ? draftOf(selected.checklist) : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

/** Die Entwürfe sind klein; der Vergleich über ihre Textform genügt. */
const hasChanges = (editing: Editing): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/** Ganze Zahl ab 0 aus einer Eingabe; `null`, wenn die Eingabe keine ist. */
function wholeNumber(text: string): number | null {
  const trimmed = text.trim()
  return /^\d{1,9}$/.test(trimmed) ? Number(trimmed) : null
}

/** Wie `wholeNumber`, aber eine leere Eingabe gilt als 0 («keine»). */
const optionalNumber = (text: string): number | null => (text.trim() === '' ? 0 : wholeNumber(text))

const stepLabel = (step: StepDraft): string => step.name.trim() || '(ohne Bezeichnung)'

const stepInputId = (key: string, field: 'sort' | 'name' | 'context' | 'reference'): string => `checklist-step-${field}-${key}`

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt (dieselben Regeln wie die
 * Validatoren der API). Die eindeutige Bezeichnung prüft die API.
 */
function checkDraft(draft: Draft): Check {
  const errors: FieldErrors = {}
  let focusId: string | undefined

  if (draft.name.trim() === '') {
    errors.Name = 'Bitte eine Bezeichnung eingeben.'
    focusId = 'checklist-name'
  }
  if (draft.branchId !== '' && draft.departmentId === '') {
    errors.BranchId = 'Eine Sparte setzt einen Bereich voraus.'
    focusId ??= 'checklist-department'
  }

  for (const step of draft.steps) {
    let field: 'sort' | 'name' | 'context' | 'reference' | undefined
    if (wholeNumber(step.sortOrder) === null) {
      errors.Steps = `Punkt «${stepLabel(step)}»: Bitte als Sortierung eine ganze Zahl ab 0 eingeben.`
      field = 'sort'
    } else if (step.name.trim() === '') {
      errors.Steps = 'Jeder Punkt braucht eine Bezeichnung.'
      field = 'name'
    } else if (optionalNumber(step.contextType) === null) {
      errors.Steps = `Punkt «${stepLabel(step)}»: Bitte als Anwendung eine ganze Zahl eingeben oder das Feld leer lassen.`
      field = 'context'
    } else if (optionalNumber(step.referenceContextType) === null) {
      errors.Steps = `Punkt «${stepLabel(step)}»: Bitte als Referenz eine ganze Zahl eingeben oder das Feld leer lassen.`
      field = 'reference'
    }
    if (field !== undefined) {
      focusId ??= stepInputId(step.key, field)
      break
    }
  }

  return { errors, focusId }
}

/** Was gesendet wird. Nur aufrufen, wenn `checkDraft` nichts beanstandet hat. */
function inputOf(draft: Draft): ProjectChecklistInput {
  return {
    name: draft.name.trim(),
    departmentId: draft.departmentId === '' ? null : draft.departmentId,
    branchId: draft.branchId === '' ? null : draft.branchId,
    isProject: draft.isProject,
    isSerialInvoice: draft.isSerialInvoice,
    isPreliminaryPayment: draft.isPreliminaryPayment,
    steps: draft.steps.map((step) => ({
      id: step.id,
      sortOrder: wholeNumber(step.sortOrder) ?? 0,
      name: step.name.trim(),
      orderStatus: wholeNumber(step.orderStatus) ?? 0,
      contextType: optionalNumber(step.contextType) ?? 0,
      referenceContextType: optionalNumber(step.referenceContextType) ?? 0,
      textDocumentId: step.textDocumentId === '' ? null : step.textDocumentId,
      textDocumentLegacyId: step.textDocumentLegacyId,
      isUserInput: step.isUserInput,
      isRequired: step.isRequired,
      isMultipleUse: step.isMultipleUse,
    })),
  }
}

/** Feldname der API zu einem Feld des Kopfs. */
const propertyOf: Record<Exclude<keyof Draft, 'steps'>, string> = {
  name: 'Name',
  departmentId: 'DepartmentId',
  branchId: 'BranchId',
  isProject: 'IsProject',
  isSerialInvoice: 'IsSerialInvoice',
  isPreliminaryPayment: 'IsPreliminaryPayment',
}

/** Reihenfolge der Liste wie in der API: zuerst die Checklisten des Dossiers, dann nach Bezeichnung. */
const byOrder = (a: ProjectChecklist, b: ProjectChecklist): number =>
  Number(b.isProject) - Number(a.isProject) || a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'accent' }) || a.id.localeCompare(b.id)

/**
 * Aktionen, die nur als «Anwendung» vorkommen (Entwurf Dossier 4.3, Reg. C-027): Die «Referenz»
 * nimmt im Original nur Nummern unter 1000 an.
 */
const applicationOnlyLabels: Partial<Record<number, string>> = {
  1000: 'Dokument aus Vorlage zum Auftrag',
  1001: 'Arbeitspapier zum Auftrag',
  1002: 'Dokument aus Vorlage für eine Etappe',
}

/** Bekannte Nummern für Anwendung und Referenz; alle übrigen bleiben als Nummer sichtbar. */
function contextLabel(text: string, field: 'context' | 'reference'): string {
  const value = optionalNumber(text)
  if (value === null || value === 0) {
    return ''
  }
  if (value === checklistContextTypes.quotation) {
    return 'Offerte'
  }
  if (field === 'context') {
    const label = applicationOnlyLabels[value]
    if (label !== undefined) {
      return label
    }
  }
  return value === checklistContextTypes.order ? 'Auftrag' : ''
}

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Die Checkliste, die geändert wird; `null` für eine neue. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: ProjectChecklistInput
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

export function ProjectChecklistsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('project.checklists.edit')
  const canRemove = hasPermission('project.checklists.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({ queryKey: projectChecklistsQueryKey, queryFn: projectChecklistApi.list })
  const checklists = data ?? noChecklists
  // Bereiche und Sparten aus der Maske «Bereich»; verlangt nur eine Anmeldung.
  const departmentQuery = useQuery({ queryKey: departmentOptionsQueryKey, queryFn: () => departmentsApi.options(departmentOptionsParams) })
  const departments = departmentQuery.data ?? noDepartments
  const departmentsById = useMemo(() => new Map(departments.map((department) => [department.id, department])), [departments])
  // Auftragsstatus aus der Maske «Typen» (Typ 1092); verlangt nur eine Anmeldung.
  const statusQuery = useQuery({
    queryKey: typeLookupQueryKey(orderStatusTypeKey, typeLookupOptions),
    queryFn: () => typesApi.lookup(orderStatusTypeKey, typeLookupOptions),
  })
  const statuses = statusQuery.data ?? noTypes
  // Dokumente aus der Maske «Dokumente» (Modul Dokumente), nur die nicht gelöschten; verlangt nur eine Anmeldung.
  const documentQuery = useQuery({ queryKey: textDocumentOptionsKey, queryFn: () => textDocumentsApi.options() })
  const documentChoices = useMemo(() => documentChoicesOf(documentQuery.data ?? noDocumentGroups), [documentQuery.data])

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)
  /** «Bereich Filter» des Originals: leer = alle Bereiche. */
  const [departmentFilter, setDepartmentFilter] = useState('')

  const selected = useMemo(() => resolve(selection, checklists), [selection, checklists])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'checklist' && selected.kind === 'none'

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

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob): Promise<ProjectChecklist> =>
      id === null ? projectChecklistApi.create(input) : projectChecklistApi.update(id, version, input),
    onSuccess: (checklist) => {
      queryClient.setQueryData<ProjectChecklist[]>(projectChecklistsQueryKey, (list = []) =>
        [...list.filter((entry) => entry.id !== checklist.id), checklist].sort(byOrder),
      )
      // Auswahllisten anderer Masken (Dossier) beruhen auf denselben Daten.
      void queryClient.invalidateQueries({ queryKey: [...projectChecklistsQueryKey, 'options'] })
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'checklist', id: checklist.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'checklist', checklist }))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await projectChecklistApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<ProjectChecklist[]>(projectChecklistsQueryKey, (list = []) => list.filter((entry) => entry.id !== id))
      void queryClient.invalidateQueries({ queryKey: [...projectChecklistsQueryKey, 'options'] })
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'checklist' && !busy && canRemove
  const readOnly = !isEditing || busy || !canEdit

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass eine Checkliste gewählt oder neu ist.
    if (!canSave) {
      return
    }
    const check = checkDraft(editing.draft)
    setFieldErrors(check.errors)
    if (Object.keys(check.errors).length > 0) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      const focusId = check.focusId
      if (focusId !== undefined) {
        window.setTimeout(() => document.getElementById(focusId)?.focus(), 0)
      }
      return
    }
    startSave({ id: selected.kind === 'checklist' ? selected.checklist.id : null, version: editing.version, input: inputOf(editing.draft) })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'checklist' || !canDelete) {
      return
    }
    const label = selected.checklist.name || '(ohne Bezeichnung)'
    if (
      window.confirm(
        `Soll die Checkliste «${label}» mit ihren Punkten gelöscht werden? Dossiers, die sie verwenden, behalten ihre Schritte; die Checkliste steht nur nicht mehr zur Auswahl.`,
      )
    ) {
      remove.mutate({ id: selected.checklist.id, version: editing.version })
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
      // Eine neue, noch nicht gespeicherte Checkliste besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetch()
    void departmentQuery.refetch()
    void statusQuery.refetch()
    void documentQuery.refetch()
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

  const clearFieldError = (property: string) => {
    // Die eigene Meldung zu diesem Feld gilt für die alte Eingabe.
    if (fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }

  const set = <K extends Exclude<keyof Draft, 'steps'>>(key: K, value: Draft[K]) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, [key]: value } }))
    clearFieldError(propertyOf[key])
  }

  /** Ein anderer Bereich hat andere Sparten: Die gewählte Sparte gilt nicht mehr. */
  const setDepartment = (departmentId: string) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, departmentId, branchId: '' } }))
    clearFieldError('DepartmentId')
    clearFieldError('BranchId')
  }

  const changeStep = (key: string, change: Partial<StepDraft>) => {
    setEditing((current) => ({
      ...current,
      draft: { ...current.draft, steps: current.draft.steps.map((entry) => (entry.key === key ? { ...entry, ...change } : entry)) },
    }))
    clearFieldError('Steps')
  }

  const addStep = () => {
    // Vorgabe der Sortierung wie im Original: die nächste Nummer.
    const highest = draft.steps.reduce((max, entry) => Math.max(max, wholeNumber(entry.sortOrder) ?? 0), 0)
    const added = newStep(highest + 1)
    setEditing((current) => ({ ...current, draft: { ...current.draft, steps: [...current.draft.steps, added] } }))
    clearFieldError('Steps')
    // Das Feld steht erst nach dem nächsten Rendern bereit.
    window.setTimeout(() => document.getElementById(stepInputId(added.key, 'name'))?.focus(), 0)
  }

  const removeStep = (step: StepDraft) => {
    const hasContent = step.id !== null || step.name.trim() !== ''
    if (
      hasContent &&
      !window.confirm(
        `Soll der Punkt «${stepLabel(step)}» entfernt werden? Gelöscht wird er erst beim Speichern; in bestehenden Dossiers bleibt sein Schritt erhalten.`,
      )
    ) {
      return
    }
    setEditing((current) => ({ ...current, draft: { ...current.draft, steps: current.draft.steps.filter((entry) => entry.key !== step.key) } }))
    clearFieldError('Steps')
  }

  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(property)

  const departmentName = (id: string | null): string => {
    if (id === null || id === '') {
      return ''
    }
    const department = departmentsById.get(id)
    if (!department) {
      return departmentQuery.data === undefined ? '…' : '(unbekannter Bereich)'
    }
    return department.name + (department.isDeleted ? ' (gelöscht)' : '')
  }

  const branchName = (departmentId: string | null, branchId: string | null): string => {
    if (branchId === null || branchId === '') {
      return ''
    }
    // Die Sparte gehört in der Regel zum Bereich der Checkliste; bei Altdaten kann sie zu einem anderen gehören.
    const own = departmentId === null ? undefined : departmentsById.get(departmentId)?.branches.find((entry) => entry.id === branchId)
    const branch = own ?? departments.flatMap((department) => department.branches).find((entry) => entry.id === branchId)
    if (!branch) {
      return departmentQuery.data === undefined ? '…' : '(unbekannte Sparte)'
    }
    return branch.name + (branch.isDeleted ? ' (gelöscht)' : '')
  }

  // Auswahl des Bereichs: die nicht gelöschten, dazu der zugeordnete, falls er gelöscht oder unbekannt ist.
  const departmentChoices = departments.filter((entry) => !entry.isDeleted || entry.id === draft.departmentId)
  const departmentMissing = draft.departmentId !== '' && !departmentsById.has(draft.departmentId)
  // Auswahl der Sparte: die nicht gelöschten Sparten des gewählten Bereichs, dazu die zugeordnete.
  const branchChoices = (departmentsById.get(draft.departmentId)?.branches ?? []).filter((entry) => !entry.isDeleted || entry.id === draft.branchId)
  const branchMissing = draft.branchId !== '' && !branchChoices.some((entry) => entry.id === draft.branchId)

  // Auswahl des Auftragsstatus: die nicht gelöschten Werte; ein gelöschter oder unbekannter Wert
  // eines Punktes bleibt bei diesem Punkt wählbar.
  const statusChoices = statuses.filter((entry) => !entry.isDeleted)
  const statusOf = (value: string): TypeValueItem | undefined => statuses.find((entry) => String(entry.number) === value)

  // Auswahl des Dokuments: die Dokumente des Bereichs der Checkliste und jene ohne Bereich; ohne
  // Bereich alle. Das Dokument eines Punktes bleibt bei diesem Punkt wählbar, auch wenn es zu
  // einem anderen Bereich gehört; ein gelöschtes oder unbekanntes erscheint als «(nicht verfügbar)».
  const departmentDocuments = documentChoices.filter(
    (entry) => draft.departmentId === '' || entry.departmentId === null || entry.departmentId === draft.departmentId,
  )
  const missingDocumentLabel = documentQuery.data === undefined && !documentQuery.error ? '…' : '(nicht verfügbar)'

  // «Bereich Filter» des Originals: Checklisten des Bereichs und solche ohne Bereich.
  const visibleChecklists =
    departmentFilter === '' ? checklists : checklists.filter((entry) => entry.departmentId === null || entry.departmentId === departmentFilter)
  const filterChoices = departments.filter((entry) => !entry.isDeleted || entry.id === departmentFilter)

  const title =
    selected.kind === 'new' ? 'Neue Checkliste'
    : selected.kind === 'checklist' ? selected.checklist.name || '(ohne Bezeichnung)'
    : 'Keine Checkliste gewählt'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Projektcheckliste</ScreenTitle>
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
          {error?.isConflict && !outdated && selected.kind === 'checklist' && (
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
        {/* Liste der Checklisten mit dem Filter nach Bereich */}
        <SidePane className="w-96 2xl:w-1/3">
          <Bar>
            <Label htmlFor="checklist-filter">Bereich Filter</Label>
            <Select id="checklist-filter" value={departmentFilter} onChange={(event) => setDepartmentFilter(event.target.value)}>
              <option value="">(alle Bereiche)</option>
              {filterChoices.map((department) => (
                <option key={department.id} value={department.id}>
                  {department.name}
                  {department.isDeleted ? ' (gelöscht)' : ''}
                </option>
              ))}
            </Select>
          </Bar>
          <ScrollArea>
            <Table singleLine>
              <TableHead>
                <tr>
                  <Th className="w-16">Projekt</Th>
                  <Th>Bezeichnung</Th>
                  <Th className="w-20">Bereich</Th>
                  <Th className="w-20">Sparte</Th>
                </tr>
              </TableHead>
              <tbody>
                {visibleChecklists.map((checklist) => {
                  const isSelected = selected.kind === 'checklist' && selected.checklist.id === checklist.id
                  return (
                    <Tr key={checklist.id} selected={isSelected}>
                      <Td aria-label={checklist.isProject ? 'Projekt' : undefined}>{checklist.isProject && <Icon name="check" className="mx-auto" />}</Td>
                      <Td flush>
                        {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                        <CellButton selected={isSelected} onClick={() => select({ kind: 'checklist', id: checklist.id })}>
                          {/* Einzeilig: Nur die Bezeichnung endet mit «…», die Marke bleibt sichtbar. */}
                          <span className="flex items-center">
                            <span className="truncate">{checklist.name || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}</span>
                            {checklist.isSerialInvoice && <Badge className="ml-2">Serienrechnung</Badge>}
                          </span>
                        </CellButton>
                      </Td>
                      <Td>{departmentName(checklist.departmentId)}</Td>
                      <Td>{branchName(checklist.departmentId, checklist.branchId)}</Td>
                    </Tr>
                  )
                })}
              </tbody>
            </Table>
            {isLoading && <ListMessage loading>Lädt …</ListMessage>}
            {!isLoading && !loadError && checklists.length === 0 && <ListMessage>Noch keine Checkliste erfasst.</ListMessage>}
            {!isLoading && !loadError && checklists.length > 0 && visibleChecklists.length === 0 && (
              <ListMessage>Keine Checkliste in diesem Bereich.</ListMessage>
            )}
          </ScrollArea>
        </SidePane>

        {/* Formular der gewählten Checkliste mit ihren Punkten */}
        <MainPane
          as="form"
          scroll
          padded
          onSubmit={(event) => {
            event.preventDefault()
            onSave()
          }}
        >
          <PaneTitle>{title}</PaneTitle>
          <FormGrid as="fieldset" disabled={readOnly} className="max-w-3xl">
            <Label htmlFor="checklist-department">Bereich</Label>
            <Field error={fieldError('DepartmentId')}>
              <Select
                id="checklist-department"
                className="max-w-md"
                value={draft.departmentId}
                aria-invalid={fieldError('DepartmentId') !== undefined}
                onChange={(event) => setDepartment(event.target.value)}
              >
                <option value="">(kein Bereich)</option>
                {departmentMissing && <option value={draft.departmentId}>(unbekannter Bereich)</option>}
                {departmentChoices.map((department) => (
                  <option key={department.id} value={department.id}>
                    {department.name}
                    {department.isDeleted ? ' (gelöscht)' : ''}
                  </option>
                ))}
              </Select>
              {departmentQuery.error && <FieldError>Die Bereiche konnten nicht geladen werden.</FieldError>}
            </Field>

            <Label htmlFor="checklist-branch">Sparte</Label>
            <Field error={fieldError('BranchId')}>
              <Select
                id="checklist-branch"
                className="max-w-md"
                value={draft.branchId}
                disabled={draft.departmentId === '' && draft.branchId === ''}
                aria-invalid={fieldError('BranchId') !== undefined}
                onChange={(event) => set('branchId', event.target.value)}
              >
                <option value="">(keine Sparte)</option>
                {branchMissing && <option value={draft.branchId}>{branchName(null, draft.branchId)} – nicht in diesem Bereich</option>}
                {branchChoices.map((branch) => (
                  <option key={branch.id} value={branch.id}>
                    {branch.name}
                    {branch.isDeleted ? ' (gelöscht)' : ''}
                  </option>
                ))}
              </Select>
            </Field>

            <Label htmlFor="checklist-name" required>
              Bezeichnung
            </Label>
            <Field error={fieldError('Name')}>
              <TextInput
                id="checklist-name"
                maxLength={projectChecklistLimits.name}
                aria-required="true"
                aria-invalid={fieldError('Name') !== undefined}
                value={draft.name}
                onChange={(event) => set('name', event.target.value)}
              />
            </Field>

            <span />
            <div className="flex flex-col gap-1">
              <Checkbox checked={draft.isProject} onChange={(checked) => set('isProject', checked)}>
                Projekt
                <span className="text-xs text-ink-subtle">– Checkliste des Dossiers selbst; sonst eine für Offerte oder Auftrag</span>
              </Checkbox>
              <Checkbox checked={draft.isSerialInvoice} onChange={(checked) => set('isSerialInvoice', checked)}>
                Serienrechnung
                <span className="text-xs text-ink-subtle">– Aufträge mit dieser Checkliste nehmen an der Serienrechnung teil</span>
              </Checkbox>
              <Checkbox checked={draft.isPreliminaryPayment} onChange={(checked) => set('isPreliminaryPayment', checked)}>
                Vorauszahlung
                <span className="text-xs text-ink-subtle">– Serienrechnung im Lauf «Vorauszahlung»</span>
              </Checkbox>
            </div>
          </FormGrid>

          <Section title="Details" className="mt-4">
            {fieldError('Steps') && (
              <FieldError role="alert" className="mb-1">
                {fieldError('Steps')}
              </FieldError>
            )}
            {statusQuery.error && <FieldError className="mb-1">Die Werte des Auftragsstatus konnten nicht geladen werden.</FieldError>}
            {documentQuery.error && (
              <FieldError className="mb-1">Die Dokumente konnten nicht geladen werden. Das gespeicherte Dokument eines Punktes bleibt erhalten.</FieldError>
            )}
            <Fieldset disabled={readOnly}>
              <Table dense>
                <TableHead sticky={false}>
                  <tr>
                    <Th className="w-20">Sortierung</Th>
                    <Th>Bezeichnung</Th>
                    <Th className="w-36">Auftragsstatus</Th>
                    <Th
                      className="w-24"
                      title="Was der Schritt im Dossier tut: Maske öffnen (10 = Offerte, 15 = Auftrag) oder drucken (1000 = Dokument aus Vorlage zum Auftrag, 1001 = Arbeitspapier zum Auftrag, 1002 = Dokument aus Vorlage für eine Etappe)"
                    >
                      Anwendung
                    </Th>
                    <Th className="w-20" title="Wessen Datensatz der Anwendung übergeben wird (10 = Offerte, 15 = Auftrag)">
                      Referenz
                    </Th>
                    <Th className="w-40" title="Word-Vorlage aus der Maske «Dokumente», aus der der Schritt im Dossier ein Schriftstück erzeugt">
                      Dokument
                    </Th>
                    <Th className="w-16 text-center" title="Benutzereingabe">
                      Eingabe
                    </Th>
                    <Th className="w-[4.5rem] text-center">Zwingend</Th>
                    <Th className="w-10" />
                  </tr>
                </TableHead>
                <tbody>
                  {draft.steps.map((step) => {
                    const status = statusOf(step.orderStatus)
                    const statusListed = statusChoices.some((entry) => String(entry.number) === step.orderStatus)
                    // Das gewählte Dokument eines anderen Bereichs steht nur bei diesem Punkt zusätzlich zur Wahl.
                    const ownDocument =
                      step.textDocumentId === '' || departmentDocuments.some((entry) => entry.id === step.textDocumentId)
                        ? undefined
                        : documentChoices.find((entry) => entry.id === step.textDocumentId)
                    const documentMissing =
                      step.textDocumentId !== '' && ownDocument === undefined && !departmentDocuments.some((entry) => entry.id === step.textDocumentId)
                    return (
                      <Tr key={step.key} plain className="align-top">
                        <Td>
                          <TextInput
                            id={stepInputId(step.key, 'sort')}
                            inputMode="numeric"
                            maxLength={9}
                            aria-label="Sortierung"
                            value={step.sortOrder}
                            onChange={(event) => changeStep(step.key, { sortOrder: event.target.value })}
                          />
                        </Td>
                        <Td>
                          <TextInput
                            id={stepInputId(step.key, 'name')}
                            maxLength={projectChecklistLimits.stepName}
                            aria-label="Bezeichnung"
                            aria-required="true"
                            value={step.name}
                            onChange={(event) => changeStep(step.key, { name: event.target.value })}
                          />
                        </Td>
                        <Td>
                          <Select
                            aria-label="Auftragsstatus"
                            value={step.orderStatus}
                            onChange={(event) => changeStep(step.key, { orderStatus: event.target.value })}
                          >
                            <option value="0">(keiner)</option>
                            {step.orderStatus !== '0' && !statusListed && (
                              <option value={step.orderStatus}>{status ? `${status.name} (gelöscht)` : `(unbekannt: ${step.orderStatus})`}</option>
                            )}
                            {statusChoices.map((entry) => (
                              <option key={entry.id} value={String(entry.number)}>
                                {entry.name}
                              </option>
                            ))}
                          </Select>
                        </Td>
                        <Td>
                          <TextInput
                            id={stepInputId(step.key, 'context')}
                            inputMode="numeric"
                            maxLength={9}
                            aria-label="Anwendung (Nummer)"
                            value={step.contextType}
                            onChange={(event) => changeStep(step.key, { contextType: event.target.value })}
                          />
                          <span className="text-xs text-ink-subtle">{contextLabel(step.contextType, 'context')}</span>
                        </Td>
                        <Td>
                          <TextInput
                            id={stepInputId(step.key, 'reference')}
                            inputMode="numeric"
                            maxLength={9}
                            aria-label="Referenz (Nummer)"
                            value={step.referenceContextType}
                            onChange={(event) => changeStep(step.key, { referenceContextType: event.target.value })}
                          />
                          <span className="text-xs text-ink-subtle">{contextLabel(step.referenceContextType, 'reference')}</span>
                        </Td>
                        <Td>
                          <Select
                            aria-label="Dokument"
                            value={step.textDocumentId}
                            // Mit der Wahl des Benutzers gilt die alte Nummer aus der Datenübernahme nicht mehr.
                            onChange={(event) => changeStep(step.key, { textDocumentId: event.target.value, textDocumentLegacyId: null })}
                          >
                            <option value="">(keines)</option>
                            {documentMissing && <option value={step.textDocumentId}>{missingDocumentLabel}</option>}
                            {ownDocument !== undefined && <option value={ownDocument.id}>{ownDocument.label} – anderer Bereich</option>}
                            {departmentDocuments.map((entry) => (
                              <option key={entry.id} value={entry.id}>
                                {entry.label}
                              </option>
                            ))}
                          </Select>
                          {step.textDocumentId === '' && step.textDocumentLegacyId !== null && (
                            <span className="text-xs text-ink-subtle">Altsystem: Dokument Nr. {step.textDocumentLegacyId}, nicht verknüpft</span>
                          )}
                        </Td>
                        <Td className="text-center">
                          {/* So hoch wie die Eingabefelder der Zeile, damit das Kästchen auf deren Mitte steht. */}
                          <Checkbox
                            fieldHeight
                            aria-label="Benutzereingabe"
                            checked={step.isUserInput}
                            onChange={(checked) => changeStep(step.key, { isUserInput: checked })}
                          />
                        </Td>
                        <Td className="text-center">
                          <Checkbox fieldHeight aria-label="Zwingend" checked={step.isRequired} onChange={(checked) => changeStep(step.key, { isRequired: checked })} />
                        </Td>
                        <Td>
                          {/* Die Schaltfläche (28 px) steht auf der Mitte der Eingabefelder der Zeile (32 px). */}
                          <span className="flex h-8 items-center justify-center">
                            <Button
                              variant="ghost-danger"
                              size="sm"
                              icon="close"
                              title="Punkt entfernen"
                              aria-label={`Punkt «${stepLabel(step)}» entfernen`}
                              onClick={() => removeStep(step)}
                            />
                          </span>
                        </Td>
                      </Tr>
                    )
                  })}
                </tbody>
              </Table>
              {isEditing && draft.steps.length === 0 && <ListMessage dense>Diese Checkliste hat noch keinen Punkt.</ListMessage>}
              <Button icon="plus" className="mt-2" onClick={addStep}>
                Punkt
              </Button>
            </Fieldset>
          </Section>
          {isEditing && (
            <FieldHint className="mt-3 max-w-3xl">
              Dossiers verweisen auf die Punkte und kopieren sie nicht: Eine Änderung gilt sofort für alle Dossiers mit dieser Checkliste. Anwendung und
              Referenz sind Nummern (10 = Offerte, 15 = Auftrag; als Anwendung zudem 1000 = Dokument aus Vorlage zum Auftrag, 1001 = Arbeitspapier zum
              Auftrag, 1002 = Dokument aus Vorlage für eine Etappe). Zur Wahl stehen die Dokumente des Bereichs der Checkliste und jene ohne Bereich.
            </FieldHint>
          )}
          {/* Enter in einem einzeiligen Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
          <button type="submit" hidden disabled={!canSave} />
        </MainPane>
      </Split>
    </Screen>
  )
}
