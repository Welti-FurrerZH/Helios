import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { RichTextEditor } from '../../../components/richtext/RichTextEditor'
import {
  Banner,
  BannerAction,
  Bar,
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
  ScrollArea,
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
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { isRichTextEmpty, sanitizeRichText } from '../../../lib/richText'
import { useAuth } from '../../auth/authContext'
import { contractApi } from '../../quotation/contracts/contractApi'
import { mailTextApi } from '../../quotation/mailtexts/mailTextApi'
import { type DepartmentOption, departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { type PdfPreview, PdfPreviewDialog, previewFileName } from '../printlayouts/PdfPreviewDialog'
import { type PrintLayoutOption, printLayoutApi, printLayoutOptionsQueryKey } from '../printlayouts/printLayoutApi'
import { type TextDocumentGroupOption, textDocumentOptionsQueryKey, textDocumentsApi } from '../textdocuments/textDocumentsApi'
import {
  forbiddenFileNameCharacters,
  type Template,
  type TemplateInput,
  type TemplateLanguage,
  type TemplateTextKind,
  type TemplateTexts,
  type TemplateUsage,
  templateApi,
  templateLanguages,
  templateLimits,
  templateOptionsQueryPrefix,
  templatesQueryKey,
  templateTextKinds,
  templateUsages,
} from './templateApi'

// Maske «Druckvorlage» (Original: Context «Template»).
// Links die Liste der Vorlagen mit dem Filter nach Bereich, rechts die Grunddaten der gewählten
// Vorlage und ihre vier Texte (im Original die Register «Word Vorlage», «Werbetext», «Fusstext
// Logos», «Grussformel»), je Sprache. Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S).
// Die Texte sind formatierter Text (docs/druck/formatierte-texte.md): Sie werden im gemeinsamen
// Editor bearbeitet und gezeigt und nie unmittelbar als HTML ausgegeben.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'template'; id: string }

/**
 * Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. Fehlt der Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt nichts als gewählt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'template'; template: Template }

/** Inhalt des Formulars. Auswahlfelder führen '' für «keine Auswahl». */
interface Draft {
  departmentId: string
  name: string
  usage: TemplateUsage
  fileName: string
  contractId: string
  contractBlockId: string
  mailTextId: string
  mailTextBlockId: string
  /** Dokument der Maske «Dokumente». */
  textDocumentId: string
  body: TemplateTexts
  advertisement: TemplateTexts
  footer: TemplateTexts
  closing: TemplateTexts
  /** Drucklayout der Maske «Drucklayout»; '' = Vorgabe des Bereichs bzw. der Firma. */
  printLayoutId: string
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

/** Gruppe einer Auswahlliste (Vertrag oder Mailtext) mit ihren Textblöcken. */
interface ChoiceGroup {
  id: string
  label: string
  departmentId: string | null
  blocks: { id: string; label: string }[]
}

interface ChoiceOption {
  value: string
  label: string
}

const departmentOptionsParams = { includeDeleted: true } as const
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', departmentOptionsParams] as const
const contractOptionsQueryKey = ['document', 'templates', 'contract-options'] as const
const mailTextOptionsQueryKey = ['document', 'templates', 'mail-text-options'] as const
// Alle Gruppen aller Bereiche und Sprachen; nach dem Bereich der Vorlage wird hier gefiltert. Der
// Schlüssel beginnt wie alle Auswahllisten der Dokumente: Die Maske «Dokumente» erklärt ihn nach
// jeder Änderung für veraltet.
const textDocumentOptionsKey = textDocumentOptionsQueryKey()

const noTemplates: Template[] = []
const noDepartments: DepartmentOption[] = []
const noGroups: ChoiceGroup[] = []
const noDocumentGroups: TextDocumentGroupOption[] = []
const noPrintLayouts: PrintLayoutOption[] = []
const noFieldErrors: FieldErrors = {}
// Alle Drucklayouts aller Bereiche; nach dem Bereich der Vorlage wird hier gefiltert. Die Maske
// «Drucklayout» erklärt alle Auswahllisten der Layouts nach jeder Änderung für veraltet.
const printLayoutOptionsKey = printLayoutOptionsQueryKey()

const usageLabels: Record<TemplateUsage, string> = {
  general: 'Alle Dokumente',
  quotation: 'Offerte',
  order: 'Auftrag',
  invoice: 'Rechnung',
}

const languageLabels: Record<TemplateLanguage, string> = { de: 'Deutsch', fr: 'Französisch', it: 'Italienisch', en: 'Englisch' }

/** Bezeichnungen der vier Texte. Im Original heisst der Haupttext «Word Vorlage», der Fusstext «Fusstext Logos». */
const textKindLabels: Record<TemplateTextKind, string> = {
  body: 'Haupttext',
  advertisement: 'Werbetext',
  footer: 'Fusstext',
  closing: 'Grussformel',
}

const emptyTexts = (): TemplateTexts => ({ de: '', fr: '', it: '', en: '' })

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

/**
 * Alle vier Sprachen in fester Reihenfolge, auch wenn die API eine Sprache nicht liefert; jede
 * Sprache geprüft (vor dem Anzeigen und vor dem Senden).
 */
const textsOf = (texts: Partial<Record<TemplateLanguage, string | null>> | null | undefined): TemplateTexts => ({
  de: formRichText(texts?.de),
  fr: formRichText(texts?.fr),
  it: formRichText(texts?.it),
  en: formRichText(texts?.en),
})

const emptyDraft = (): Draft => ({
  departmentId: '',
  name: '',
  usage: 'quotation',
  fileName: '',
  contractId: '',
  contractBlockId: '',
  mailTextId: '',
  mailTextBlockId: '',
  textDocumentId: '',
  body: emptyTexts(),
  advertisement: emptyTexts(),
  footer: emptyTexts(),
  closing: emptyTexts(),
  printLayoutId: '',
})

const draftOf = (template: Template): Draft => ({
  departmentId: template.departmentId ?? '',
  name: template.name,
  usage: template.usage,
  fileName: template.fileName,
  contractId: template.contractId ?? '',
  contractBlockId: template.contractBlockId ?? '',
  mailTextId: template.mailTextId ?? '',
  mailTextBlockId: template.mailTextBlockId ?? '',
  textDocumentId: template.textDocumentId ?? '',
  body: textsOf(template.body),
  advertisement: textsOf(template.advertisement),
  footer: textsOf(template.footer),
  closing: textsOf(template.closing),
  printLayoutId: template.printLayoutId ?? '',
})

const idOrNull = (value: string): string | null => (value === '' ? null : value)

const inputOf = (draft: Draft): TemplateInput => ({
  departmentId: idOrNull(draft.departmentId),
  name: draft.name.trim(),
  usage: draft.usage,
  fileName: draft.fileName.trim(),
  contractId: idOrNull(draft.contractId),
  // Ein Textblock gehört zu seiner Gruppe; ohne Gruppe wird keiner gesendet.
  contractBlockId: draft.contractId === '' ? null : idOrNull(draft.contractBlockId),
  mailTextId: idOrNull(draft.mailTextId),
  mailTextBlockId: draft.mailTextId === '' ? null : idOrNull(draft.mailTextBlockId),
  textDocumentId: idOrNull(draft.textDocumentId),
  // Gesendet wird der geprüfte formatierte Text; der Server prüft ihn noch einmal.
  body: textsOf(draft.body),
  advertisement: textsOf(draft.advertisement),
  footer: textsOf(draft.footer),
  closing: textsOf(draft.closing),
  printLayoutId: idOrNull(draft.printLayoutId),
})

function resolve(selection: Selection, templates: readonly Template[]): Selected {
  if (selection.kind !== 'template') {
    return selection
  }
  const template = templates.find((entry) => entry.id === selection.id)
  return template ? { kind: 'template', template } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'template' ? `template:${selected.template.id}` : selected.kind)

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'template' ? selected.template.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft = selected.kind === 'template' ? draftOf(selected.template) : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

/** Beide Stände entstehen aus denselben Funktionen und tragen ihre Felder in derselben Reihenfolge. */
const hasChanges = (editing: Editing): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/** Der erste Text, der in einer Sprache länger ist, als die API speichert; `null`, wenn alle passen. */
function findTooLongText(draft: Draft): { kind: TemplateTextKind; language: TemplateLanguage } | null {
  for (const kind of templateTextKinds) {
    for (const language of templateLanguages) {
      if (draft[kind][language].length > templateLimits.text) {
        return { kind, language }
      }
    }
  }
  return null
}

/** Schlüssel der Meldung zu den Texten in `FieldErrors`; die API kennt kein Feld dieses Namens. */
const textsErrorKey = 'Texts'

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Die Bezeichnung ist Pflicht, der
 * Dateiname enthält keinen Pfad, kein Text ist länger, als die API speichert (gemessen am
 * formatierten Text). Die Längen von Bezeichnung und Dateiname begrenzen die Eingabefelder; alle
 * übrigen Regeln (eindeutige Bezeichnung je Verwendung und Bereich) prüft die API.
 */
function checkDraft(draft: Draft): FieldErrors {
  const errors: FieldErrors = {}
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte eine Bezeichnung eingeben.'
  }
  if (forbiddenFileNameCharacters.test(draft.fileName.trim())) {
    errors.FileName = 'Der Dateiname darf keinen Pfad und keines der Zeichen \\ / : * ? " < > | enthalten.'
  }
  const tooLong = findTooLongText(draft)
  if (tooLong !== null) {
    errors[textsErrorKey] =
      `${textKindLabels[tooLong.kind]} (${languageLabels[tooLong.language]}) ist zu lang: Mit der Formatierung sind höchstens ${templateLimits.text} Zeichen möglich.`
  }
  return errors
}

/** Feldname der API zu einem Feld des Formulars (Felder ohne eigene Meldung fehlen). */
const propertyOf: Partial<Record<keyof Draft, string>> = {
  departmentId: 'DepartmentId',
  name: 'Name',
  usage: 'Usage',
  fileName: 'FileName',
  contractId: 'ContractId',
  contractBlockId: 'ContractBlockId',
  mailTextId: 'MailTextId',
  mailTextBlockId: 'MailTextBlockId',
  textDocumentId: 'TextDocumentId',
  printLayoutId: 'PrintLayoutId',
}

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = { Name: 'template-name', FileName: 'template-file-name' }

/** Reihenfolge der Liste wie in der API: nach Bezeichnung. */
const byName = (a: Template, b: Template): number => a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'accent' })

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Die Vorlage, die geändert wird; `null` für eine neue. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  draft: Draft
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

/**
 * Die Gruppen, die für den Bereich der Vorlage zur Wahl stehen: die des Bereichs und die ohne
 * Bereich; ohne Bereich alle. Die gewählte Gruppe bleibt immer in der Liste.
 */
function groupOptions(groups: readonly ChoiceGroup[], departmentId: string, selectedId: string): ChoiceOption[] {
  return groups
    .filter((group) => departmentId === '' || group.departmentId === null || group.departmentId === departmentId || group.id === selectedId)
    .map((group) => ({ value: group.id, label: group.label }))
}

const blockOptions = (groups: readonly ChoiceGroup[], groupId: string): ChoiceOption[] =>
  (groups.find((group) => group.id === groupId)?.blocks ?? []).map((block) => ({ value: block.id, label: block.label }))

/**
 * Die Dokumente, die für den Bereich der Vorlage zur Wahl stehen: die der Gruppen des Bereichs und
 * die der Gruppen ohne Bereich; ohne Bereich alle. Das gewählte Dokument bleibt in der Liste, auch
 * wenn es zu einem anderen Bereich gehört. Ein gelöschtes Dokument liefert die Auswahlliste nicht:
 * Es erscheint in der Auswahl als «(nicht verfügbar)».
 */
function documentOptions(groups: readonly TextDocumentGroupOption[], departmentId: string, selectedId: string): ChoiceOption[] {
  return groups.flatMap((group) => {
    const inDepartment = departmentId === '' || group.departmentId === null || group.departmentId === departmentId
    return group.documents
      .filter((entry) => inDepartment || entry.id === selectedId)
      .map((entry) => ({
        value: entry.id,
        label: `${group.name || '(ohne Namen)'} – ${entry.description || entry.fileName}${entry.language === null ? '' : ` (${entry.language.toUpperCase()})`}`,
      }))
  })
}

/**
 * Die Drucklayouts, die für den Bereich der Vorlage zur Wahl stehen: die des Bereichs und die ohne
 * Bereich; ohne Bereich alle. Das gewählte Layout bleibt in der Liste.
 */
function printLayoutChoices(options: readonly PrintLayoutOption[], departmentId: string, selectedId: string): ChoiceOption[] {
  return options
    .filter((option) => departmentId === '' || option.departmentId === null || option.departmentId === departmentId || option.id === selectedId)
    .map((option) => ({ value: option.id, label: option.isDefault ? `${option.name} (Vorgabe ${option.departmentId === null ? 'der Firma' : 'des Bereichs'})` : option.name }))
}

/** Welches Layout ohne Auswahl gilt (wie `GetEffectivePrintLayout`: Bereich → Firma → eingebaut). */
function defaultLayoutHint(options: readonly PrintLayoutOption[], departmentId: string): string {
  const company = options.find((option) => option.isDefault && option.departmentId === null)
  const companyText = company === undefined ? 'die eingebaute Vorgabe (A4, Arial 10 Punkt, ohne Briefkopf)' : `«${company.name}» (Vorgabe der Firma)`
  if (departmentId === '') {
    return `Ohne Auswahl gilt beim Druck die Vorgabe des Bereichs des Dokuments, sonst ${companyText}.`
  }
  const department = options.find((option) => option.isDefault && option.departmentId === departmentId)
  return department === undefined ? `Ohne Auswahl gilt ${companyText}.` : `Ohne Auswahl gilt «${department.name}» (Vorgabe des Bereichs).`
}

export function TemplatesPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission, refreshSession } = useAuth()
  const canEdit = hasPermission('document.templates.edit')
  const canRemove = hasPermission('document.templates.delete')

  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: templatesQueryKey,
    queryFn: templateApi.list,
  })
  const templates = data ?? noTemplates

  // Auswahllisten der anderen Masken; sie verlangen nur eine Anmeldung.
  const departmentQuery = useQuery({
    queryKey: departmentOptionsQueryKey,
    queryFn: () => departmentsApi.options(departmentOptionsParams),
  })
  const contractQuery = useQuery({ queryKey: contractOptionsQueryKey, queryFn: () => contractApi.options() })
  const mailTextQuery = useQuery({ queryKey: mailTextOptionsQueryKey, queryFn: () => mailTextApi.options({ language: 'de' }) })
  // Dokumente der Maske «Dokumente» (dasselbe Modul); nur die nicht gelöschten.
  const textDocumentQuery = useQuery({ queryKey: textDocumentOptionsKey, queryFn: () => textDocumentsApi.options() })
  const documentGroups = textDocumentQuery.data ?? noDocumentGroups
  // Drucklayouts der Maske «Drucklayout» (dasselbe Modul); verlangt nur eine Anmeldung.
  const printLayoutQuery = useQuery({ queryKey: printLayoutOptionsKey, queryFn: () => printLayoutApi.options() })
  const printLayouts = printLayoutQuery.data ?? noPrintLayouts

  const departments = departmentQuery.data ?? noDepartments
  const activeDepartments = useMemo(() => departments.filter((department) => !department.isDeleted), [departments])

  const contractGroups = useMemo<ChoiceGroup[]>(
    () =>
      contractQuery.data === undefined
        ? noGroups
        : contractQuery.data.map((contract) => ({
            id: contract.id,
            label: contract.name || '(ohne Bezeichnung)',
            departmentId: contract.departmentId,
            blocks: contract.blocks.map((block) => ({ id: block.id, label: block.title || '(ohne Titel)' })),
          })),
    [contractQuery.data],
  )

  // Die Auswahlliste der Mailtexte liefert eine Zeile je Textblock; hier werden sie je Mailtext gesammelt.
  const mailTextGroups = useMemo<ChoiceGroup[]>(() => {
    if (mailTextQuery.data === undefined) {
      return noGroups
    }
    const groups = new Map<string, ChoiceGroup>()
    for (const option of mailTextQuery.data) {
      let group = groups.get(option.mailTextId)
      if (group === undefined) {
        const name = option.name || '(ohne Bezeichnung)'
        group = {
          id: option.mailTextId,
          label: option.usage === 'quotationFollowUp' ? `${name} (Nachfass-Mail)` : name,
          departmentId: option.departmentId,
          blocks: [],
        }
        groups.set(option.mailTextId, group)
      }
      group.blocks.push({ id: option.blockId, label: option.title || '(ohne Titel)' })
    }
    return [...groups.values()]
  }, [mailTextQuery.data])

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)
  /** Filter der Liste: '' zeigt alle Bereiche, sonst die Vorlagen des Bereichs und jene ohne Bereich. */
  const [departmentFilter, setDepartmentFilter] = useState('')
  const [textKind, setTextKind] = useState<TemplateTextKind>('body')
  const [language, setLanguage] = useState<TemplateLanguage>('de')
  /** Geladenes PDF der Vorschau; der Dialog ist offen, solange es gesetzt ist. */
  const [preview, setPreview] = useState<PdfPreview | null>(null)

  const selected = useMemo(() => resolve(selection, templates), [selection, templates])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'template' && selected.kind === 'none'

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
    mutationFn: ({ id, version, draft: values }: SaveJob): Promise<Template> => {
      const input = inputOf(values)
      return id === null ? templateApi.create(input) : templateApi.update(id, version, input)
    },
    onSuccess: (template) => {
      queryClient.setQueryData<Template[]>(templatesQueryKey, (list = []) => [...list.filter((entry) => entry.id !== template.id), template].sort(byName))
      // Die Auswahllisten anderer Masken zeigen die Vorlage mit ihrem neuen Stand.
      void queryClient.invalidateQueries({ queryKey: templateOptionsQueryPrefix })
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'template', id: template.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'template', template }))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await templateApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<Template[]>(templatesQueryKey, (list = []) => list.filter((entry) => entry.id !== id))
      void queryClient.invalidateQueries({ queryKey: templateOptionsQueryPrefix })
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  // Vorschau des Formulars als PDF in der Sprache, die gerade gezeigt wird; gespeichert wird nichts.
  const showPreview = useMutation({
    mutationFn: ({ draft: values, language: previewLanguage }: { draft: Draft; language: TemplateLanguage }): Promise<Blob> => {
      const input = inputOf(values)
      return templateApi.previewDraft(
        {
          departmentId: input.departmentId,
          name: input.name,
          usage: input.usage,
          body: input.body,
          advertisement: input.advertisement,
          footer: input.footer,
          closing: input.closing,
          printLayoutId: input.printLayoutId,
        },
        previewLanguage,
      )
    },
    onSuccess: (pdf, { draft: values, language: previewLanguage }) => {
      setError(null)
      const name = values.name.trim()
      setPreview({
        title: `Vorschau: ${name === '' ? 'neue Druckvorlage' : name} (${languageLabels[previewLanguage]})`,
        pdf,
        fileName: previewFileName(name),
      })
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

  const onPreview = () => {
    if (!isEditing || showPreview.isPending) {
      return
    }
    const tooLong = findTooLongText(editing.draft)
    if (tooLong !== null) {
      setFieldErrors(checkDraft(editing.draft))
      setTextKind(tooLong.kind)
      setLanguage(tooLong.language)
      return
    }
    showPreview.mutate({ draft: editing.draft, language })
  }

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'template' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass eine Vorlage gewählt oder neu ist.
    if (!canSave) {
      return
    }
    const errors = checkDraft(editing.draft)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      if (firstInvalid === textsErrorKey) {
        // Den zu langen Text zeigen: sein Register und seine Sprache.
        const tooLong = findTooLongText(editing.draft)
        if (tooLong !== null) {
          setTextKind(tooLong.kind)
          setLanguage(tooLong.language)
        }
      } else {
        document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
      }
      return
    }
    startSave({ id: selected.kind === 'template' ? selected.template.id : null, version: editing.version, draft: editing.draft })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'template' || !canDelete) {
      return
    }
    const label = selected.template.name || '(ohne Bezeichnung)'
    if (window.confirm(`Soll die Druckvorlage «${label}» gelöscht werden?`)) {
      remove.mutate({ id: selected.template.id, version: editing.version })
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
      // Eine neue, noch nicht gespeicherte Vorlage besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetch()
    void departmentQuery.refetch()
    void contractQuery.refetch()
    void mailTextQuery.refetch()
    void textDocumentQuery.refetch()
    void printLayoutQuery.refetch()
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

  /** Ändert Felder des Formulars; die eigene Meldung zu einem geänderten Feld gilt für die alte Eingabe. */
  const change = (patch: Partial<Draft>) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, ...patch } }))
    const stale = (Object.keys(patch) as (keyof Draft)[]).map((key) => propertyOf[key]).filter((property) => property !== undefined && fieldErrors[property] !== undefined)
    if (stale.length > 0) {
      setFieldErrors((current) => {
        const next = { ...current }
        for (const property of stale) {
          if (property !== undefined) {
            next[property] = undefined
          }
        }
        return next
      })
    }
  }

  /**
   * Übernimmt einen Text aus dem Editor. Ein Text ohne sichtbares Zeichen ist ''; meldet der Editor,
   * was das Formular schon führt (z. B. beim blossen Anzeigen eines geladenen Textes), ändert sich
   * nichts – auch nicht die Anzeige «Nicht gespeicherte Änderungen».
   */
  const changeText = (kind: TemplateTextKind, textLanguage: TemplateLanguage, value: string) => {
    const next = isRichTextEmpty(value) ? '' : value
    setEditing((current) =>
      current.draft[kind][textLanguage] === next ? current : { ...current, draft: { ...current.draft, [kind]: { ...current.draft[kind], [textLanguage]: next } } },
    )
    // Die eigene Meldung zu den Texten gilt für die alte Eingabe.
    if (fieldErrors[textsErrorKey] !== undefined) {
      setFieldErrors((current) => ({ ...current, [textsErrorKey]: undefined }))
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

  const departmentChoices: ChoiceOption[] = activeDepartments.map((department) => ({ value: department.id, label: department.name }))
  const contractChoices = groupOptions(contractGroups, draft.departmentId, draft.contractId)
  const contractBlockChoices = blockOptions(contractGroups, draft.contractId)
  const mailTextChoices = groupOptions(mailTextGroups, draft.departmentId, draft.mailTextId)
  const mailTextBlockChoices = blockOptions(mailTextGroups, draft.mailTextId)
  const documentChoices = documentOptions(documentGroups, draft.departmentId, draft.textDocumentId)
  const layoutChoices = printLayoutChoices(printLayouts, draft.departmentId, draft.printLayoutId)
  /** Alte Nummer des Dokuments aus der Datenübernahme, solange die Vorlage mit keinem Dokument verknüpft ist. */
  const unlinkedLegacyDocument =
    selected.kind === 'template' && draft.textDocumentId === '' && selected.template.textDocumentId === null
      ? selected.template.legacyTextDocumentId
      : null

  const visibleTemplates = templates.filter(
    (template) => departmentFilter === '' || template.departmentId === null || template.departmentId === departmentFilter,
  )

  const title =
    selected.kind === 'new' ? 'Neue Druckvorlage'
    : selected.kind === 'template' ? selected.template.name || '(ohne Bezeichnung)'
    : 'Keine Druckvorlage gewählt'

  const formDisabled = !isEditing || busy || !canEdit
  const textId = `template-text-${textKind}-${language}`

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Druckvorlage</ScreenTitle>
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
        <ToolbarButton
          icon="preview"
          onClick={onPreview}
          disabled={!isEditing || showPreview.isPending}
          title="Vorschau als PDF mit Briefkopf, Musteradresse, Mustertabelle und Musterwerten, in der gewählten Sprache"
        >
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
          {error?.isConflict && !outdated && selected.kind === 'template' && (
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

      {(departmentQuery.error ?? contractQuery.error ?? mailTextQuery.error ?? textDocumentQuery.error ?? printLayoutQuery.error) && (
        <Banner tone="warning" role="status">
          <p className="text-xs">
            Eine Auswahlliste (Bereich, Vertrag, Mailtext, Dokument oder Drucklayout) konnte nicht geladen werden. Die gespeicherte Auswahl bleibt erhalten;
            «Aktualisieren» lädt die Listen erneut.
          </p>
        </Banner>
      )}

      <Split>
        <SidePane as="aside">
          <Bar>
            <Field label="Bereich Filter" htmlFor="template-department-filter" layout="stacked" className="min-w-0 flex-1">
              <Select id="template-department-filter" value={departmentFilter} onChange={(event) => setDepartmentFilter(event.target.value)}>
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
            <Table singleLine>
              <TableHead>
                <tr>
                  <Th>Bezeichnung</Th>
                  <Th className="w-28">Verwendung</Th>
                </tr>
              </TableHead>
              <tbody>
                {visibleTemplates.map((template) => {
                  const isSelected = selected.kind === 'template' && selected.template.id === template.id
                  return (
                    <Tr key={template.id} selected={isSelected}>
                      <Td flush>
                        {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                        <CellButton selected={isSelected} onClick={() => select({ kind: 'template', id: template.id })}>
                          {template.name || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}
                          <span className="ml-2 text-xs text-ink-subtle">{departmentLabel(template.departmentId)}</span>
                        </CellButton>
                      </Td>
                      <Td muted>
                        {usageLabels[template.usage]}
                      </Td>
                    </Tr>
                  )
                })}
              </tbody>
            </Table>
            {isLoading && <ListMessage loading>Lädt …</ListMessage>}
            {!isLoading && !loadError && templates.length === 0 && <ListMessage>Noch keine Druckvorlage erfasst.</ListMessage>}
            {!isLoading && templates.length > 0 && visibleTemplates.length === 0 && <ListMessage>Keine Druckvorlage für diesen Bereich.</ListMessage>}
          </ScrollArea>
        </SidePane>

        {/* Das Formular rollt als Ganzes; der Bereich der Texte füllt die Höhe, die übrig bleibt. */}
        <MainPane
          as="form"
          className="overflow-auto"
          onSubmit={(event) => {
            event.preventDefault()
            onSave()
          }}
        >
          <Panel>
            <PaneTitle>{title}</PaneTitle>
            <FormGrid as="fieldset" disabled={formDisabled} className="max-w-3xl">
              <Label htmlFor="template-department">Bereich</Label>
              <Field error={fieldError('DepartmentId')}>
                <Choice
                  id="template-department"
                  value={draft.departmentId}
                  onChange={(value) => change({ departmentId: value })}
                  options={departmentChoices}
                  emptyLabel="Alle Bereiche"
                  missingLabel={departmentLabel(draft.departmentId)}
                />
              </Field>

              <Label htmlFor="template-name" required>
                Bezeichnung
              </Label>
              <Field error={fieldError('Name')}>
                <TextInput
                  id="template-name"
                  maxLength={templateLimits.name}
                  aria-required="true"
                  aria-invalid={fieldError('Name') !== undefined}
                  value={draft.name}
                  onChange={(event) => change({ name: event.target.value })}
                />
              </Field>

              <Label htmlFor="template-usage">Verwendung</Label>
              <Field error={fieldError('Usage')}>
                <Select
                  id="template-usage"
                  className="max-w-md"
                  value={draft.usage}
                  onChange={(event) => {
                    const usage = templateUsages.find((entry) => entry === event.target.value)
                    if (usage !== undefined) {
                      change({ usage })
                    }
                  }}
                >
                  {templateUsages.map((usage) => (
                    <option key={usage} value={usage}>
                      {usageLabels[usage]}
                    </option>
                  ))}
                </Select>
              </Field>

              <Label htmlFor="template-file-name">Dateiname</Label>
              <Field error={fieldError('FileName')}>
                <TextInput
                  id="template-file-name"
                  className="max-w-md"
                  maxLength={templateLimits.fileName}
                  placeholder="z. B. Offerte.lst"
                  aria-invalid={fieldError('FileName') !== undefined}
                  value={draft.fileName}
                  onChange={(event) => change({ fileName: event.target.value })}
                />
              </Field>

              <Label htmlFor="template-text-document">Dokument</Label>
              <Field error={fieldError('TextDocumentId')}>
                <Choice
                  id="template-text-document"
                  value={draft.textDocumentId}
                  onChange={(value) => change({ textDocumentId: value })}
                  options={documentChoices}
                  emptyLabel="(kein Dokument)"
                  // Ein gelöschtes oder unbekanntes Dokument bleibt gewählt, bis der Benutzer ein anderes wählt.
                  missingLabel={textDocumentQuery.data === undefined && !textDocumentQuery.error ? '…' : '(nicht verfügbar)'}
                />
                {unlinkedLegacyDocument !== null && (
                  <FieldHint>Altsystem: Dokument Nr. {unlinkedLegacyDocument}; noch mit keinem Dokument der Maske «Dokumente» verknüpft.</FieldHint>
                )}
              </Field>

              <Label htmlFor="template-print-layout">Drucklayout</Label>
              <Field error={fieldError('PrintLayoutId')} hint={draft.printLayoutId === '' ? defaultLayoutHint(printLayouts, draft.departmentId) : undefined}>
                <Choice
                  id="template-print-layout"
                  value={draft.printLayoutId}
                  onChange={(value) => change({ printLayoutId: value })}
                  options={layoutChoices}
                  emptyLabel="(Vorgabe)"
                  // Ein gelöschtes Layout bleibt gewählt, bis der Benutzer ein anderes wählt; der Druck nimmt dann die Vorgabe.
                  missingLabel={printLayoutQuery.data === undefined && !printLayoutQuery.error ? '…' : '(nicht mehr vorhanden – es gilt die Vorgabe)'}
                />
              </Field>

              <Label htmlFor="template-contract">Vertrag Gruppe</Label>
              <Field error={fieldError('ContractId')}>
                <Choice
                  id="template-contract"
                  value={draft.contractId}
                  // Ein anderer Vertrag hat andere Textblöcke.
                  onChange={(value) => change({ contractId: value, contractBlockId: '' })}
                  options={contractChoices}
                  emptyLabel="(kein Vertrag)"
                  missingLabel={contractQuery.data === undefined ? '…' : '(nicht mehr vorhanden)'}
                />
              </Field>

              <Label htmlFor="template-contract-block">Vertrag</Label>
              <Field error={fieldError('ContractBlockId')}>
                <Choice
                  id="template-contract-block"
                  value={draft.contractBlockId}
                  onChange={(value) => change({ contractBlockId: value })}
                  options={contractBlockChoices}
                  emptyLabel="(kein Textblock)"
                  missingLabel={contractQuery.data === undefined ? '…' : '(nicht mehr vorhanden)'}
                  disabled={draft.contractId === ''}
                />
              </Field>

              <Label htmlFor="template-mail-text">Mail Gruppe</Label>
              <Field error={fieldError('MailTextId')}>
                <Choice
                  id="template-mail-text"
                  value={draft.mailTextId}
                  onChange={(value) => change({ mailTextId: value, mailTextBlockId: '' })}
                  options={mailTextChoices}
                  emptyLabel="(kein Mailtext)"
                  missingLabel={mailTextQuery.data === undefined ? '…' : '(nicht mehr vorhanden)'}
                />
              </Field>

              <Label htmlFor="template-mail-text-block">Mailtext</Label>
              <Field error={fieldError('MailTextBlockId')}>
                <Choice
                  id="template-mail-text-block"
                  value={draft.mailTextBlockId}
                  onChange={(value) => change({ mailTextBlockId: value })}
                  options={mailTextBlockChoices}
                  emptyLabel="(kein Textblock)"
                  missingLabel={mailTextQuery.data === undefined ? '…' : '(nicht mehr vorhanden)'}
                  disabled={draft.mailTextId === ''}
                />
              </Field>
            </FormGrid>
          </Panel>

          <div className="flex min-h-64 flex-1 flex-col px-4 py-3">
            {/* Die Register stehen ausserhalb des gesperrten Bereichs: Auch wer nur lesen darf, blättert durch Texte und Sprachen. */}
            <div className="flex flex-wrap items-center gap-1">
              <SegmentedControl
                aria-label="Texte der Vorlage"
                value={textKind}
                onChange={setTextKind}
                disabled={!isEditing}
                items={templateTextKinds.map((kind) => ({ value: kind, label: textKindLabels[kind] }))}
              />
              <ToolbarSeparator />
              <SegmentedControl
                aria-label="Sprache der Texte"
                value={language}
                onChange={setLanguage}
                disabled={!isEditing}
                items={templateLanguages.map((entry) => ({
                  value: entry,
                  label: entry.toUpperCase(),
                  title: languageLabels[entry],
                  // Der Punkt zeigt, dass in dieser Sprache ein Text vorhanden ist.
                  mark: draft[textKind][entry] !== '' ? 'filled' : undefined,
                  markLabel: 'Text vorhanden',
                }))}
              />
            </div>
            <FieldHint className="mb-1 mt-2">
              {textKindLabels[textKind]} ({languageLabels[language]}) – formatierter Text (fett, kursiv, unterstrichen, Aufzählung, Nummerierung); ohne Text in
              dieser Sprache gilt beim Druck der deutsche.
            </FieldHint>
            <div lang={language} className="flex min-h-48 flex-1 flex-col">
              {/* Ein Editor je Vorlage, Text und Sprache: Wechselt eines davon, beginnt er mit dem Text von dort.
                  Er steht ausserhalb des gesperrten Bereichs und wird deshalb ausdrücklich gesperrt, auch für
                  Benutzer ohne Änderungsrecht (sie lesen den formatierten Text). */}
              <RichTextEditor
                key={`${editing.key}:${textKind}:${language}`}
                id={textId}
                ariaLabel={`${textKindLabels[textKind]} (${languageLabels[language]})`}
                value={draft[textKind][language]}
                onChange={(value: string) => changeText(textKind, language, value)}
                disabled={!isEditing || busy || !canEdit}
                invalid={fieldErrors[textsErrorKey] !== undefined}
                minHeightPx={192}
              />
            </div>
            <FieldHint>
              {draft[textKind][language].length} von {templateLimits.text} Zeichen einschliesslich der Formatierung.
            </FieldHint>
            {fieldErrors[textsErrorKey] && <FieldError>{fieldErrors[textsErrorKey]}</FieldError>}
          </div>
          {/* Enter in einem Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
          <button type="submit" hidden disabled={!canSave} />
        </MainPane>
      </Split>

      {preview && <PdfPreviewDialog preview={preview} onClose={() => setPreview(null)} />}
    </Screen>
  )
}

/**
 * Auswahlliste mit «keine Auswahl». Steht der gespeicherte Wert nicht (mehr) in der Liste, bleibt
 * er als eigener Eintrag erhalten, damit das Speichern ihn nicht stillschweigend entfernt.
 */
function Choice(props: {
  id: string
  value: string
  onChange: (value: string) => void
  options: readonly ChoiceOption[]
  emptyLabel: string
  missingLabel: string
  disabled?: boolean
}) {
  const listed = props.value === '' || props.options.some((option) => option.value === props.value)
  return (
    <Select id={props.id} className="max-w-md" value={props.value} disabled={props.disabled} onChange={(event) => props.onChange(event.target.value)}>
      <option value="">{props.emptyLabel}</option>
      {props.options.map((option) => (
        <option key={option.value} value={option.value}>
          {option.label}
        </option>
      ))}
      {!listed && <option value={props.value}>{props.missingLabel}</option>}
    </Select>
  )
}
