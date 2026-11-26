import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { type ChangeEvent, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { RichTextEditor } from '../../../components/richtext/RichTextEditor'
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
  FormGrid,
  Label,
  ListMessage,
  MainPane,
  NumberInput,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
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
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { isRichTextEmpty, richTextToPlain, sanitizeRichText } from '../../../lib/richText'
import { useAuth } from '../../auth/authContext'
import { type DepartmentOption, departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { type PdfPreview, PdfPreviewDialog, previewFileName } from './PdfPreviewDialog'
import {
  type AddressWindow,
  addressWindows,
  fontNames,
  fontSizes,
  type LogoPosition,
  logoPositions,
  type PrintLayout,
  type PrintLayoutInput,
  printLayoutApi,
  printLayoutLimits,
  printLayoutOptionsQueryPrefix,
  printLayoutsQueryKey,
  readFileAsBase64,
} from './printLayoutApi'

// Maske «Drucklayout» (neu, ersetzt die Word-Vorlagen mit ihrem Briefkopf; C-029).
// Links die Liste der Layouts mit dem Filter nach Bereich, rechts das Formular: Bereich, Bezeichnung,
// Vorgabe, Logo, Absenderzeile, Kopftext, Fusstext, Seitenzahlen, Ränder, Adressfenster, Schrift.
// Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S). Das Logo wird für sich hochgeladen und
// entfernt; «Vorschau» zeigt den Stand des Formulars als PDF, ohne zu speichern. Kopf- und Fusstext
// sind formatierter Text (docs/druck/formatierte-texte.md) und werden nie unmittelbar als HTML ausgegeben.

type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'layout'; id: string }

/** Die Auswahl mit ihrem Datensatz aus der geladenen Liste; fehlt er (gelöscht), gilt nichts als gewählt. */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'layout'; layout: PrintLayout }

/** Inhalt des Formulars. Zahlen stehen als Text, wie sie eingegeben werden; '' = keine Auswahl. */
interface Draft {
  departmentId: string
  name: string
  isDefault: boolean
  logoPosition: LogoPosition
  logoWidthMm: string
  senderLine: string
  headerText: string
  footerText: string
  marginTopMm: string
  marginRightMm: string
  marginBottomMm: string
  marginLeftMm: string
  addressWindow: AddressWindow
  fontName: string
  fontSizePt: string
  showPageNumbers: boolean
}

interface Editing {
  /** Auswahl, zu der das Formular gehört (`keyOf`). */
  key: string
  /** Versionsmarke des Datensatzes, aus dem das Formular gefüllt wurde; 0 ohne Datensatz. */
  version: number
  original: Draft
  draft: Draft
}

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API (z. B. «MarginTopMm»). */
type FieldErrors = Partial<Record<string, string>>

const departmentOptionsParams = { includeDeleted: true } as const
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', departmentOptionsParams] as const

const noLayouts: PrintLayout[] = []
const noDepartments: DepartmentOption[] = []
const noFieldErrors: FieldErrors = {}

const logoPositionLabels: Record<LogoPosition, string> = { left: 'Links (Kopftext rechts daneben)', center: 'Mitte (Kopftext darunter)', right: 'Rechts (Kopftext links daneben)' }
const addressWindowLabels: Record<AddressWindow, string> = { left: 'Links', right: 'Rechts (Schweizer Brief)' }

/** Masse in Schweizer Schreibweise: ganze Zahl oder eine Nachkommastelle mit Punkt. */
const formatMeasure = (value: number): string => (Number.isInteger(value) ? String(value) : value.toFixed(1))

/** Liest eine Masszahl («12», «12.5», «12,5»); `null`, wenn sie keine Zahl mit höchstens einer Nachkommastelle ist. */
function parseMeasure(text: string): number | null {
  const normalized = text.trim().replace(',', '.')
  return /^\d{1,3}(\.\d)?$/.test(normalized) ? Number(normalized) : null
}

/** Formatierter Text in der Form, die das Formular führt: geprüft, ohne sichtbares Zeichen ''. */
function formRichText(value: string | null | undefined): string {
  const checked = sanitizeRichText(value ?? '')
  return isRichTextEmpty(checked) ? '' : checked
}

/** Sichtbare Zeichen und Zeilen wie auf dem Server (`PrintLayout.MeasureText`). */
function measureText(richText: string): { characters: number; lines: number } {
  const plain = richTextToPlain(formRichText(richText))
  if (plain === '') {
    return { characters: 0, lines: 0 }
  }
  const breaks = plain.split('\n').length - 1
  return { characters: plain.length - breaks, lines: breaks + 1 }
}

const emptyDraft = (): Draft => ({
  departmentId: '',
  name: '',
  isDefault: false,
  logoPosition: 'left',
  logoWidthMm: '45',
  senderLine: '',
  headerText: '',
  footerText: '',
  marginTopMm: '20',
  marginRightMm: '20',
  marginBottomMm: '20',
  marginLeftMm: '25',
  addressWindow: 'left',
  fontName: 'Arial',
  fontSizePt: '10',
  showPageNumbers: true,
})

const draftOf = (layout: PrintLayout): Draft => ({
  departmentId: layout.departmentId ?? '',
  name: layout.name,
  isDefault: layout.isDefault,
  logoPosition: layout.logoPosition,
  logoWidthMm: formatMeasure(layout.logoWidthMm),
  senderLine: layout.senderLine,
  headerText: formRichText(layout.headerText),
  footerText: formRichText(layout.footerText),
  marginTopMm: formatMeasure(layout.marginTopMm),
  marginRightMm: formatMeasure(layout.marginRightMm),
  marginBottomMm: formatMeasure(layout.marginBottomMm),
  marginLeftMm: formatMeasure(layout.marginLeftMm),
  addressWindow: layout.addressWindow,
  fontName: layout.fontName,
  fontSizePt: String(layout.fontSizePt),
  showPageNumbers: layout.showPageNumbers,
})

/** Der Inhalt des Formulars für die API. Vorher geprüft (`checkDraft`); ungültige Zahlen gingen als 0. */
const inputOf = (draft: Draft): PrintLayoutInput => ({
  departmentId: draft.departmentId === '' ? null : draft.departmentId,
  name: draft.name.trim(),
  isDefault: draft.isDefault,
  logoPosition: draft.logoPosition,
  logoWidthMm: parseMeasure(draft.logoWidthMm) ?? 0,
  senderLine: draft.senderLine.trim(),
  headerText: formRichText(draft.headerText),
  footerText: formRichText(draft.footerText),
  marginTopMm: parseMeasure(draft.marginTopMm) ?? 0,
  marginRightMm: parseMeasure(draft.marginRightMm) ?? 0,
  marginBottomMm: parseMeasure(draft.marginBottomMm) ?? 0,
  marginLeftMm: parseMeasure(draft.marginLeftMm) ?? 0,
  addressWindow: draft.addressWindow,
  fontName: draft.fontName,
  fontSizePt: Number(draft.fontSizePt),
  showPageNumbers: draft.showPageNumbers,
})

function resolve(selection: Selection, layouts: readonly PrintLayout[]): Selected {
  if (selection.kind !== 'layout') {
    return selection
  }
  const layout = layouts.find((entry) => entry.id === selection.id)
  return layout ? { kind: 'layout', layout } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'layout' ? `layout:${selected.layout.id}` : selected.kind)

const versionOf = (selected: Selected): number => (selected.kind === 'layout' ? selected.layout.version : 0)

function startEditing(selected: Selected): Editing {
  const draft = selected.kind === 'layout' ? draftOf(selected.layout) : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const hasChanges = (editing: Editing): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

const marginFields = [
  { key: 'marginTopMm', property: 'MarginTopMm', label: 'oben' },
  { key: 'marginRightMm', property: 'MarginRightMm', label: 'rechts' },
  { key: 'marginBottomMm', property: 'MarginBottomMm', label: 'unten' },
  { key: 'marginLeftMm', property: 'MarginLeftMm', label: 'links' },
] as const

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Bezeichnung (nur beim Speichern),
 * Zahlen und ihre Grenzen, Schrift, Länge von Absenderzeile, Kopf- und Fusstext. Eindeutigkeit von
 * Bezeichnung und Vorgabe prüft die API.
 */
function checkDraft(draft: Draft, requireName: boolean): FieldErrors {
  const errors: FieldErrors = {}
  const limits = printLayoutLimits
  if (requireName && draft.name.trim() === '') {
    errors.Name = 'Bitte eine Bezeichnung eingeben.'
  }
  const logoWidth = parseMeasure(draft.logoWidthMm)
  if (logoWidth === null || logoWidth < limits.logoWidth.min || logoWidth > limits.logoWidth.max) {
    errors.LogoWidthMm = `Bitte eine Breite von ${limits.logoWidth.min} bis ${limits.logoWidth.max} mm eingeben (höchstens eine Nachkommastelle).`
  }
  for (const field of marginFields) {
    const value = parseMeasure(draft[field.key])
    if (value === null || value < limits.margin.min || value > limits.margin.max) {
      errors[field.property] = `Bitte einen Rand von ${limits.margin.min} bis ${limits.margin.max} mm eingeben (höchstens eine Nachkommastelle).`
    }
  }
  if (draft.fontName.trim() === '') {
    errors.FontName = 'Bitte eine Schrift wählen.'
  }
  if (draft.senderLine.trim().length > limits.senderLine) {
    errors.SenderLine = `Die Absenderzeile darf höchstens ${limits.senderLine} Zeichen lang sein.`
  }
  const header = measureText(draft.headerText)
  if (header.lines > limits.headerText.lines || header.characters > limits.headerText.characters || formRichText(draft.headerText).length > limits.headerText.length) {
    errors.HeaderText = `Der Kopftext ist zu lang: höchstens ${limits.headerText.lines} Zeilen und ${limits.headerText.characters} Zeichen.`
  }
  const footer = measureText(draft.footerText)
  if (footer.lines > limits.footerText.lines || footer.characters > limits.footerText.characters || formRichText(draft.footerText).length > limits.footerText.length) {
    errors.FooterText = `Der Fusstext ist zu lang: höchstens ${limits.footerText.lines} Zeilen und ${limits.footerText.characters} Zeichen.`
  }
  return errors
}

/** Feldname der API zu einem Feld des Formulars. */
const propertyOf: Record<keyof Draft, string> = {
  departmentId: 'DepartmentId',
  name: 'Name',
  isDefault: 'IsDefault',
  logoPosition: 'LogoPosition',
  logoWidthMm: 'LogoWidthMm',
  senderLine: 'SenderLine',
  headerText: 'HeaderText',
  footerText: 'FooterText',
  marginTopMm: 'MarginTopMm',
  marginRightMm: 'MarginRightMm',
  marginBottomMm: 'MarginBottomMm',
  marginLeftMm: 'MarginLeftMm',
  addressWindow: 'AddressWindow',
  fontName: 'FontName',
  fontSizePt: 'FontSizePt',
  showPageNumbers: 'ShowPageNumbers',
}

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = {
  Name: 'print-layout-name',
  LogoWidthMm: 'print-layout-logo-width',
  MarginTopMm: 'print-layout-marginTopMm',
  MarginRightMm: 'print-layout-marginRightMm',
  MarginBottomMm: 'print-layout-marginBottomMm',
  MarginLeftMm: 'print-layout-marginLeftMm',
  FontName: 'print-layout-font',
  SenderLine: 'print-layout-sender',
}

const byName = (a: PrintLayout, b: PrintLayout): number => a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'accent' })

interface SaveJob {
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  draft: Draft
}

interface RemoveJob {
  id: string
  version: number
}

type LogoJob = { kind: 'set'; id: string; version: number; content: string } | { kind: 'remove'; id: string; version: number }

interface PreviewJob {
  id: string | null
  draft: Draft
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

/** Grösse einer Datei für die Anzeige: «35 KB», «0.8 MB». */
const formatBytes = (bytes: number): string => (bytes < 1024 * 1024 ? `${Math.max(1, Math.round(bytes / 1024))} KB` : `${(bytes / (1024 * 1024)).toFixed(1)} MB`)

export function PrintLayoutsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt. Die API
  // prüft dieselben Rechte noch einmal.
  const { hasPermission, refreshSession } = useAuth()
  const canEdit = hasPermission('document.printlayouts.edit')
  const canRemove = hasPermission('document.printlayouts.delete')

  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({ queryKey: printLayoutsQueryKey, queryFn: printLayoutApi.list })
  const layouts = data ?? noLayouts

  const departmentQuery = useQuery({ queryKey: departmentOptionsQueryKey, queryFn: () => departmentsApi.options(departmentOptionsParams) })
  const departments = departmentQuery.data ?? noDepartments
  const activeDepartments = useMemo(() => departments.filter((department) => !department.isDeleted), [departments])

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)
  const [departmentFilter, setDepartmentFilter] = useState('')
  const [preview, setPreview] = useState<PdfPreview | null>(null)
  const fileInput = useRef<HTMLInputElement>(null)

  const selected = useMemo(() => resolve(selection, layouts), [selection, layouts])
  const recordGone = data !== undefined && selection.kind === 'layout' && selected.kind === 'none'

  // Das Formular folgt der Auswahl und dem geladenen Stand – ausser es enthält Änderungen: Die
  // überschreibt ein neu geladener Stand nie; stattdessen erscheint ein Hinweis.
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
  const outdated = editing.version !== loadedVersion

  const discardChanges = useCallback(() => setEditing((current) => ({ ...current, draft: current.original })), [])

  const select = useCallback(
    (next: Selection) => {
      if (isDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
        return
      }
      setError(null)
      setFieldErrors(noFieldErrors)
      discardChanges()
      setSelection(next)
    },
    [isDirty, discardChanges],
  )

  /** Übernimmt ein Layout im Stand der API in Liste und Formular. */
  const adopt = useCallback(
    (layout: PrintLayout) => {
      queryClient.setQueryData<PrintLayout[]>(printLayoutsQueryKey, (list = []) => [...list.filter((entry) => entry.id !== layout.id), layout].sort(byName))
      // Die Auswahl in der Druckvorlage zeigt das Layout mit seinem neuen Stand.
      void queryClient.invalidateQueries({ queryKey: printLayoutOptionsQueryPrefix })
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'layout', id: layout.id })
      setEditing(startEditing({ kind: 'layout', layout }))
    },
    [queryClient],
  )

  const save = useMutation({
    mutationFn: ({ id, version, draft: values }: SaveJob): Promise<PrintLayout> => {
      const input = inputOf(values)
      return id === null ? printLayoutApi.create(input) : printLayoutApi.update(id, version, input)
    },
    onSuccess: adopt,
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await printLayoutApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<PrintLayout[]>(printLayoutsQueryKey, (list = []) => list.filter((entry) => entry.id !== id))
      void queryClient.invalidateQueries({ queryKey: printLayoutOptionsQueryPrefix })
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const logo = useMutation({
    mutationFn: (job: LogoJob): Promise<PrintLayout> =>
      job.kind === 'set' ? printLayoutApi.setLogo(job.id, job.version, job.content) : printLayoutApi.removeLogo(job.id, job.version),
    onSuccess: adopt,
    onError: (failure) => setError(toApiError(failure)),
  })

  const showPreview = useMutation({
    mutationFn: ({ id, draft: values }: PreviewJob): Promise<Blob> => printLayoutApi.previewDraft(id, inputOf(values)),
    onSuccess: (pdf, { draft: values }) => {
      setError(null)
      const name = values.name.trim()
      setPreview({ title: `Vorschau: ${name === '' ? 'neues Drucklayout' : name}`, pdf, fileName: previewFileName(name) })
    },
    onError: (failure) => {
      const apiError = toApiError(failure)
      if (apiError.status === 401) {
        // Die Sitzung ist abgelaufen: Der Rahmen soll das wie bei jedem anderen Aufruf erfahren.
        void refreshSession()
      }
      setError(apiError)
    },
  })

  const busy = save.isPending || remove.isPending || logo.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'layout' && !busy && canRemove
  /** Das Logo wird für sich gespeichert: nur an einem gespeicherten Layout ohne offene Änderungen. */
  const canChangeLogo = selected.kind === 'layout' && !isDirty && !busy && canEdit

  /** Prüft das Formular; bei einem Mangel steht die Meldung beim Feld und das Feld erhält den Fokus. */
  const validate = useCallback((values: Draft, requireName: boolean): boolean => {
    const errors = checkDraft(values, requireName)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid === undefined) {
      return true
    }
    setError(null)
    document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
    return false
  }, [])

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    if (!canSave || !validate(editing.draft, true)) {
      return
    }
    startSave({ id: selected.kind === 'layout' ? selected.layout.id : null, version: editing.version, draft: editing.draft })
  }, [canSave, validate, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'layout' || !canDelete) {
      return
    }
    const label = selected.layout.name || '(ohne Bezeichnung)'
    if (window.confirm(`Soll das Drucklayout «${label}» gelöscht werden?`)) {
      remove.mutate({ id: selected.layout.id, version: editing.version })
    }
  }

  const onPreview = () => {
    if (!isEditing || showPreview.isPending || !validate(editing.draft, false)) {
      return
    }
    showPreview.mutate({ id: selected.kind === 'layout' ? selected.layout.id : null, draft: editing.draft })
  }

  const onChooseLogo = async (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0]
    // Dieselbe Datei soll sich gleich noch einmal wählen lassen.
    event.target.value = ''
    if (file === undefined || selected.kind !== 'layout' || !canChangeLogo) {
      return
    }
    if (file.type !== 'image/png' && file.type !== 'image/jpeg') {
      setFieldErrors({ Logo: 'Bitte eine Bilddatei im Format PNG oder JPEG wählen.' })
      return
    }
    if (file.size > printLayoutLimits.logoBytes) {
      setFieldErrors({ Logo: `Die Datei ist ${formatBytes(file.size)} gross; erlaubt ist höchstens 1 MB.` })
      return
    }
    setFieldErrors(noFieldErrors)
    try {
      const content = await readFileAsBase64(file)
      // Art und Grösse prüft der Server an den Bytes; hier zählt nur, was gewählt wurde.
      logo.mutate({ kind: 'set', id: selected.layout.id, version: editing.version, content })
    } catch (failure) {
      setError(toApiError(failure))
    }
  }

  const onRemoveLogo = () => {
    if (selected.kind !== 'layout' || !canChangeLogo) {
      return
    }
    if (window.confirm('Soll das Logo entfernt werden?')) {
      logo.mutate({ kind: 'remove', id: selected.layout.id, version: editing.version })
    }
  }

  const reload = () => {
    setError(null)
    setFieldErrors(noFieldErrors)
    discardChanges()
    if (selection.kind === 'new') {
      setSelection({ kind: 'none' })
    }
    void refetch()
    void departmentQuery.refetch()
  }

  const onRefresh = () => {
    if (isDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
      return
    }
    reload()
  }

  // Ctrl+S speichert – nur in der sichtbaren Maske.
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

  useEffect(() => {
    onDirtyChange?.(isDirty)
  }, [isDirty, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])

  useEffect(() => {
    if (!isDirty) {
      return
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [isDirty])

  /** Ändert Felder des Formulars; die eigene Meldung zu einem geänderten Feld gilt für die alte Eingabe. */
  const change = (patch: Partial<Draft>) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, ...patch } }))
    const stale = (Object.keys(patch) as (keyof Draft)[]).map((key) => propertyOf[key]).filter((property) => fieldErrors[property] !== undefined)
    if (stale.length > 0) {
      setFieldErrors((current) => {
        const next = { ...current }
        for (const property of stale) {
          next[property] = undefined
        }
        return next
      })
    }
  }

  /** Übernimmt einen Text aus dem Editor; meldet er, was das Formular schon führt, ändert sich nichts. */
  const changeText = (field: 'headerText' | 'footerText', value: string) => {
    const next = isRichTextEmpty(value) ? '' : value
    setEditing((current) => (current.draft[field] === next ? current : { ...current, draft: { ...current.draft, [field]: next } }))
    const property = propertyOf[field]
    if (fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }

  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(property)

  const departmentLabel = (departmentId: string | null): string => {
    if (departmentId === null || departmentId === '') {
      return 'Alle Bereiche'
    }
    const department = departments.find((entry) => entry.id === departmentId)
    if (department === undefined) {
      return departmentQuery.data === undefined ? '…' : '(unbekannter Bereich)'
    }
    return department.isDeleted ? `${department.name} (gelöscht)` : department.name
  }

  const visibleLayouts = layouts.filter((layout) => departmentFilter === '' || layout.departmentId === null || layout.departmentId === departmentFilter)

  /** Die bisherige Vorgabe im Bereich des Formulars (ohne Bereich: der Firma), wenn es nicht dieses Layout ist. */
  const otherDefault = draft.isDefault
    ? layouts.find(
        (layout) =>
          layout.isDefault &&
          (layout.departmentId ?? '') === draft.departmentId &&
          (selected.kind !== 'layout' || layout.id !== selected.layout.id),
      )
    : undefined

  const title =
    selected.kind === 'new' ? 'Neues Drucklayout'
    : selected.kind === 'layout' ? selected.layout.name || '(ohne Bezeichnung)'
    : 'Kein Drucklayout gewählt'

  const formDisabled = !isEditing || busy || !canEdit
  const header = measureText(draft.headerText)
  const footer = measureText(draft.footerText)
  const fontChoices = fontNames.some((font) => font === draft.fontName) || draft.fontName === '' ? [...fontNames] : [...fontNames, draft.fontName]
  const savedLayout = selected.kind === 'layout' ? selected.layout : null

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Drucklayout</ScreenTitle>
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
        <ToolbarSeparator />
        <ToolbarButton icon="preview" onClick={onPreview} disabled={!isEditing || showPreview.isPending} title="Vorschau als PDF mit Musteradresse, Mustertext und Mustertabelle">
          {showPreview.isPending ? 'Erstellt …' : 'Vorschau'}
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
          {error?.isConflict && !outdated && selected.kind === 'layout' && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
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

      {departmentQuery.error && (
        <Banner tone="warning" role="status">
          <p className="text-xs">Die Auswahlliste der Bereiche konnte nicht geladen werden. Die gespeicherte Auswahl bleibt erhalten; «Aktualisieren» lädt sie erneut.</p>
        </Banner>
      )}

      <Split>
        <SidePane as="aside">
          <Bar>
            <Field label="Bereich Filter" htmlFor="print-layout-department-filter" layout="stacked" className="min-w-0 flex-1">
              <Select id="print-layout-department-filter" value={departmentFilter} onChange={(event) => setDepartmentFilter(event.target.value)}>
                <option value="">Alle Bereiche</option>
                {activeDepartments.map((department) => (
                  <option key={department.id} value={department.id}>
                    {department.name}
                  </option>
                ))}
              </Select>
            </Field>
          </Bar>
          <ScrollArea>
            <Table>
              <TableHead>
                <tr>
                  <Th>Bezeichnung</Th>
                  <Th className="w-24">Vorgabe</Th>
                </tr>
              </TableHead>
              <tbody>
                {visibleLayouts.map((layout) => {
                  const isSelected = selected.kind === 'layout' && selected.layout.id === layout.id
                  return (
                    <Tr key={layout.id} selected={isSelected}>
                      <Td flush>
                        <CellButton selected={isSelected} onClick={() => select({ kind: 'layout', id: layout.id })}>
                          <span className="block">{layout.name || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}</span>
                          <span className="block text-xs text-ink-subtle">{departmentLabel(layout.departmentId)}</span>
                        </CellButton>
                      </Td>
                      <Td className="align-top">{layout.isDefault && <Badge tone="brand">{layout.departmentId === null ? 'Firma' : 'Bereich'}</Badge>}</Td>
                    </Tr>
                  )
                })}
              </tbody>
            </Table>
            {isLoading && <ListMessage loading>Lädt …</ListMessage>}
            {!isLoading && !loadError && layouts.length === 0 && (
              <ListMessage>Noch kein Drucklayout erfasst. Ohne Layout gilt die eingebaute Vorgabe (A4, Arial 10 Punkt, ohne Briefkopf).</ListMessage>
            )}
            {!isLoading && layouts.length > 0 && visibleLayouts.length === 0 && <ListMessage>Kein Drucklayout für diesen Bereich.</ListMessage>}
          </ScrollArea>
        </SidePane>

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
          <FormGrid as="fieldset" disabled={formDisabled} className="max-w-3xl">
            <SectionTitle>Allgemein</SectionTitle>

            <Label htmlFor="print-layout-department">Bereich</Label>
            <Field error={fieldError('DepartmentId')}>
              <Select id="print-layout-department" className="max-w-md" value={draft.departmentId} onChange={(event) => change({ departmentId: event.target.value })}>
                <option value="">Alle Bereiche</option>
                {activeDepartments.map((department) => (
                  <option key={department.id} value={department.id}>
                    {department.name}
                  </option>
                ))}
                {draft.departmentId !== '' && !activeDepartments.some((department) => department.id === draft.departmentId) && (
                  <option value={draft.departmentId}>{departmentLabel(draft.departmentId)}</option>
                )}
              </Select>
            </Field>

            <Label htmlFor="print-layout-name" required>
              Bezeichnung
            </Label>
            <Field error={fieldError('Name')}>
              <TextInput
                id="print-layout-name"
                maxLength={printLayoutLimits.name}
                aria-required="true"
                aria-invalid={fieldError('Name') !== undefined}
                value={draft.name}
                onChange={(event) => change({ name: event.target.value })}
              />
            </Field>

            <span />
            <Field error={fieldError('IsDefault')}>
              <Checkbox
                checked={draft.isDefault}
                onChange={(checked) => change({ isDefault: checked })}
                hint={
                  draft.departmentId === ''
                    ? 'Vorgabe der Firma: gilt, wenn weder die Druckvorlage noch der Bereich ein Layout bestimmt.'
                    : 'Vorgabe des Bereichs: gilt für seine Druckvorlagen, die kein eigenes Layout wählen.'
                }
              >
                Vorgabe
              </Checkbox>
              {otherDefault !== undefined && (
                <FieldHint tone="warning">
                  «{otherDefault.name}» ist bereits die Vorgabe {draft.departmentId === '' ? 'der Firma' : 'dieses Bereichs'}. Dort zuerst «Vorgabe» ausschalten, sonst wird
                  das Speichern abgelehnt.
                </FieldHint>
              )}
            </Field>

            <SectionTitle className="mt-3">Logo</SectionTitle>

            <Label>Logo</Label>
            <Field error={fieldErrors.Logo}>
              <div className="flex flex-wrap items-center gap-3">
                {savedLayout?.hasLogo ? (
                  <img
                    src={printLayoutApi.logoUrl(savedLayout.id, savedLayout.version)}
                    alt={`Logo des Drucklayouts «${savedLayout.name}»`}
                    className="max-h-20 max-w-60 rounded-control border border-line bg-surface object-contain p-1.5"
                  />
                ) : (
                  <span className="text-ink-subtle">Kein Logo</span>
                )}
                <div className="flex flex-wrap gap-2">
                  <Button icon="upload" size="sm" onClick={() => fileInput.current?.click()} disabled={!canChangeLogo}>
                    {logo.isPending && logo.variables?.kind === 'set' ? 'Lädt hoch …' : savedLayout?.hasLogo ? 'Anderes Logo hochladen' : 'Logo hochladen'}
                  </Button>
                  {savedLayout?.hasLogo && (
                    <Button variant="ghost-danger" icon="trash" size="sm" onClick={onRemoveLogo} disabled={!canChangeLogo}>
                      {logo.isPending && logo.variables?.kind === 'remove' ? 'Entfernt …' : 'Logo entfernen'}
                    </Button>
                  )}
                </div>
                <input ref={fileInput} type="file" accept="image/png,image/jpeg" hidden aria-label="Bilddatei des Logos" onChange={(event) => void onChooseLogo(event)} />
              </div>
              <FieldHint>
                {savedLayout?.hasLogo
                  ? `${savedLayout.logoContentType === 'image/png' ? 'PNG' : 'JPEG'}, ${savedLayout.logoPixelWidth} × ${savedLayout.logoPixelHeight} Bildpunkte, ${formatBytes(savedLayout.logoByteCount)}. `
                  : ''}
                PNG oder JPEG, höchstens 1 MB und {printLayoutLimits.logoPixelSide} Bildpunkte je Seite.
                {selected.kind === 'new' ? ' Das Logo lässt sich nach dem ersten Speichern hochladen.' : isDirty ? ' Zuerst die Änderungen speichern; danach lässt sich das Logo ändern.' : ''}
              </FieldHint>
            </Field>

            <Label htmlFor="print-layout-logo-position">Lage</Label>
            <Field error={fieldError('LogoPosition')}>
              <Select
                id="print-layout-logo-position"
                className="max-w-md"
                value={draft.logoPosition}
                onChange={(event) => {
                  const position = logoPositions.find((entry) => entry === event.target.value)
                  if (position !== undefined) {
                    change({ logoPosition: position })
                  }
                }}
              >
                {logoPositions.map((position) => (
                  <option key={position} value={position}>
                    {logoPositionLabels[position]}
                  </option>
                ))}
              </Select>
            </Field>

            <Label htmlFor="print-layout-logo-width">Breite (mm)</Label>
            <Field error={fieldError('LogoWidthMm')} hint="Die Höhe folgt aus dem Seitenverhältnis; über dem Adressfenster wird ein hohes Logo kleiner.">
              <NumberInput
                id="print-layout-logo-width"
                className="w-24"
                aria-invalid={fieldError('LogoWidthMm') !== undefined}
                value={draft.logoWidthMm}
                onChange={(event) => change({ logoWidthMm: event.target.value })}
              />
            </Field>

            <SectionTitle className="mt-3">Briefkopf</SectionTitle>

            <Label htmlFor="print-layout-sender">Absenderzeile</Label>
            <Field error={fieldError('SenderLine')} hint="Kleine Zeile über der Adresse im Fenster, z. B. «Beispiel AG · Beispielweg 1 · 8000 Zürich».">
              <TextInput
                id="print-layout-sender"
                maxLength={printLayoutLimits.senderLine}
                aria-invalid={fieldError('SenderLine') !== undefined}
                value={draft.senderLine}
                onChange={(event) => change({ senderLine: event.target.value })}
              />
            </Field>

            <Label>Kopftext</Label>
            <Field>
              <RichTextEditor
                key={`${editing.key}:header`}
                id="print-layout-header"
                ariaLabel="Kopftext"
                value={draft.headerText}
                onChange={(value: string) => changeText('headerText', value)}
                disabled={formDisabled}
                invalid={fieldError('HeaderText') !== undefined}
                minHeightPx={112}
              />
              <FieldHint tone={header.lines > printLayoutLimits.headerText.lines || header.characters > printLayoutLimits.headerText.characters ? 'error' : 'subtle'}>
                Neben oder unter dem Logo, nur auf der ersten Seite. {header.lines} von {printLayoutLimits.headerText.lines} Zeilen, {header.characters} von{' '}
                {printLayoutLimits.headerText.characters} Zeichen.
              </FieldHint>
              {fieldError('HeaderText') && <FieldError>{fieldError('HeaderText')}</FieldError>}
            </Field>

            <SectionTitle className="mt-3">Fusszeile</SectionTitle>

            <Label>Fusstext</Label>
            <Field>
              <RichTextEditor
                key={`${editing.key}:footer`}
                id="print-layout-footer"
                ariaLabel="Fusstext"
                value={draft.footerText}
                onChange={(value: string) => changeText('footerText', value)}
                disabled={formDisabled}
                invalid={fieldError('FooterText') !== undefined}
                minHeightPx={96}
              />
              <FieldHint tone={footer.lines > printLayoutLimits.footerText.lines || footer.characters > printLayoutLimits.footerText.characters ? 'error' : 'subtle'}>
                Auf jeder Seite unten, z. B. Adresse, Telefon, Bankverbindung. {footer.lines} von {printLayoutLimits.footerText.lines} Zeilen, {footer.characters} von{' '}
                {printLayoutLimits.footerText.characters} Zeichen.
              </FieldHint>
              {fieldError('FooterText') && <FieldError>{fieldError('FooterText')}</FieldError>}
            </Field>

            <span />
            <Field error={fieldError('ShowPageNumbers')}>
              <Checkbox fieldHeight checked={draft.showPageNumbers} onChange={(checked) => change({ showPageNumbers: checked })}>
                Seitenzahlen («Seite 1 von 3»)
              </Checkbox>
            </Field>

            <SectionTitle className="mt-3">Seite und Schrift</SectionTitle>

            <Label>Ränder (mm)</Label>
            <Field hint={`A4 hoch; je Rand ${printLayoutLimits.margin.min} bis ${printLayoutLimits.margin.max} mm. Der Fusstext steht im unteren Rand, der wenn nötig wächst.`}>
              <div className="flex flex-wrap items-start gap-3">
                {marginFields.map((field) => (
                  <Field key={field.key} label={field.label} htmlFor={`print-layout-${field.key}`} layout="stacked" error={fieldError(field.property)} className="w-24">
                    <NumberInput
                      id={`print-layout-${field.key}`}
                      aria-invalid={fieldError(field.property) !== undefined}
                      value={draft[field.key]}
                      onChange={(event) => {
                        const patch: Partial<Draft> = {}
                        patch[field.key] = event.target.value
                        change(patch)
                      }}
                    />
                  </Field>
                ))}
              </div>
            </Field>

            <Label htmlFor="print-layout-address-window">Adressfenster</Label>
            <Field error={fieldError('AddressWindow')} hint="Lage der Adresse für das Fenstercouvert C5/C6; die Angaben wie Datum und Nummer stehen auf der anderen Seite.">
              <Select
                id="print-layout-address-window"
                className="max-w-md"
                value={draft.addressWindow}
                onChange={(event) => {
                  const side = addressWindows.find((entry) => entry === event.target.value)
                  if (side !== undefined) {
                    change({ addressWindow: side })
                  }
                }}
              >
                {addressWindows.map((side) => (
                  <option key={side} value={side}>
                    {addressWindowLabels[side]}
                  </option>
                ))}
              </Select>
            </Field>

            <Label htmlFor="print-layout-font" required>
              Schrift
            </Label>
            <Field error={fieldError('FontName')} hint="Eine Schrift, die der Server nicht kennt, ersetzt der Druck durch Arial.">
              <Select id="print-layout-font" className="max-w-md" value={draft.fontName} onChange={(event) => change({ fontName: event.target.value })}>
                {fontChoices.map((font) => (
                  <option key={font} value={font}>
                    {font}
                  </option>
                ))}
              </Select>
            </Field>

            <Label htmlFor="print-layout-font-size">Schriftgrösse</Label>
            <Field error={fieldError('FontSizePt')} hint="Grundschrift in Punkt; Kopf- und Fusstext sind etwas kleiner, Überschriften grösser.">
              <Select id="print-layout-font-size" className="w-28" value={draft.fontSizePt} onChange={(event) => change({ fontSizePt: event.target.value })}>
                {fontSizes.map((size) => (
                  <option key={size} value={String(size)}>
                    {formatMeasure(size)} pt
                  </option>
                ))}
              </Select>
            </Field>
          </FormGrid>
          {/* Enter in einem Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
          <button type="submit" hidden disabled={!canSave} />
        </MainPane>
      </Split>

      {preview && <PdfPreviewDialog preview={preview} onClose={() => setPreview(null)} />}
    </Screen>
  )
}
