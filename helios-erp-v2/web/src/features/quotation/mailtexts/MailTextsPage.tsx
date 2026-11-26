import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { RichTextEditor, type RichTextEditorHandle } from '../../../components/richtext/RichTextEditor'
import {
  Badge,
  Banner,
  BannerAction,
  Button,
  Card,
  CellButton,
  cx,
  Field,
  FieldError,
  FieldHint,
  Fieldset,
  FormGrid,
  Label,
  LinkButton,
  ListMessage,
  MainPane,
  PaneTitle,
  Screen,
  ScreenTitle,
  Section,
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
import { richTextToPlain, sanitizeRichText } from '../../../lib/richText'
import { useAuth } from '../../auth/authContext'
import { type DepartmentOption, departmentsApi } from '../../systemadmin/departments/departmentsApi'
import {
  type MailText,
  type MailTextInput,
  type MailTextLanguage,
  type MailTextPlaceholder,
  type MailTextUsage,
  mailTextApi,
  mailTextLanguages,
  mailTextLimits,
  placeholderPattern,
} from './mailTextApi'

// Maske «Mailtext» (Original: Context «MailText», Stammdaten › Offerte Einstellungen).
// Links die Liste der Mailtexte («Gruppe» im Original), rechts die Angaben des gewählten
// Mailtextes und seine Textblöcke mit Titel und Text je Sprache. Gespeichert wird ausdrücklich
// (Schaltfläche oder Ctrl+S), der Mailtext samt allen Textblöcken in einem Schritt.
//
// Titel und Text tragen Platzhalter der Form [[Name]]. Der Titel ist reiner Text (er wird zum
// Betreff). Der Text der Mail ist formatierter Text (fett, kursiv, unterstrichen, Aufzählung,
// Nummerierung; siehe docs/druck/formatierte-texte.md): Er wird nur im gemeinsamen Editor gezeigt
// und bearbeitet, nie von dieser Maske selbst als HTML ausgegeben. Platzhalter sind gewöhnlicher
// Text; gesucht werden sie im reinen Text des Felds.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'mailText'; id: string }

/** Die Auswahl zusammen mit ihrem Datensatz. Fehlt er (inzwischen gelöscht), gilt nichts als gewählt. */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'mailText'; mailText: MailText }

interface TextDraft {
  /** Titel, reiner Text. */
  title: string
  /** Text der Mail, formatierter Text in geprüfter Form (so, wie ihn auch der Editor liefert). */
  body: string
}

interface BlockDraft {
  /** Schlüssel in der Maske; bei neuen Textblöcken ein vorläufiger. */
  key: string
  /** Id des gespeicherten Textblocks; `null` für einen neuen. */
  id: string | null
  sortOrder: string
  texts: Record<MailTextLanguage, TextDraft>
}

interface Draft {
  /** Bereich; leer = kein Bereich. */
  departmentId: string
  sortOrder: string
  name: string
  usage: MailTextUsage
  daysBack: string
  discountPercent: string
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
}

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API (z. B. «Name»). */
type FieldErrors = Partial<Record<string, string>>

/** Ergebnis der Prüfung vor dem Senden. */
interface Check {
  errors: FieldErrors
  /** Textblock, Sprache und Feld, die den ersten Fehler in einem Textblock enthalten. */
  block?: { key: string; language: MailTextLanguage; field: keyof TextDraft }
}

const queryKey = ['quotation', 'mail-texts'] as const
const placeholderQueryKey = ['quotation', 'mail-texts', 'placeholders'] as const
const departmentQueryKey = ['system', 'departments', 'options', { includeDeleted: true }] as const

const noMailTexts: MailText[] = []
const noDepartments: DepartmentOption[] = []
const noPlaceholders: MailTextPlaceholder[] = []
const noFieldErrors: FieldErrors = {}

const languageLabels: Record<MailTextLanguage, string> = { de: 'Deutsch', fr: 'Französisch', it: 'Italienisch', en: 'Englisch' }
const usageLabels: Record<MailTextUsage, string> = { general: 'Allgemein (über Druckvorlage)', quotationFollowUp: 'Nachfass-Mail zur Offerte' }

let nextBlockKey = 1

const emptyTexts = (): Record<MailTextLanguage, TextDraft> => ({
  de: { title: '', body: '' },
  fr: { title: '', body: '' },
  it: { title: '', body: '' },
  en: { title: '', body: '' },
})

const newBlock = (sortOrder: number): BlockDraft => ({ key: `new-${nextBlockKey++}`, id: null, sortOrder: String(sortOrder), texts: emptyTexts() })

const emptyDraft = (): Draft => ({ departmentId: '', sortOrder: '1', name: '', usage: 'general', daysBack: '0', discountPercent: '0', blocks: [newBlock(1)] })

function draftOf(mailText: MailText): Draft {
  return {
    departmentId: mailText.departmentId ?? '',
    sortOrder: String(mailText.sortOrder),
    name: mailText.name,
    usage: mailText.usage,
    daysBack: String(mailText.daysBack),
    discountPercent: String(mailText.discountPercent),
    blocks: mailText.blocks.map((block) => {
      const texts = emptyTexts()
      for (const text of block.texts) {
        if (mailTextLanguages.includes(text.language)) {
          // Der Text der Mail kommt in geprüfter Form ins Formular – in derselben, in der ihn der
          // Editor zurückgibt. So gilt blosses Laden und Anzeigen nie als Änderung, auch wenn der
          // gespeicherte Text (noch) nicht in dieser Form vorliegt.
          texts[text.language] = { title: text.title, body: sanitizeRichText(text.body) }
        }
      }
      return { key: block.id, id: block.id, sortOrder: String(block.sortOrder), texts }
    }),
  }
}

function resolve(selection: Selection, mailTexts: readonly MailText[]): Selected {
  if (selection.kind !== 'mailText') {
    return selection
  }
  const mailText = mailTexts.find((entry) => entry.id === selection.id)
  return mailText ? { kind: 'mailText', mailText } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'mailText' ? `mailText:${selected.mailText.id}` : selected.kind)

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'mailText' ? selected.mailText.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft = selected.kind === 'mailText' ? draftOf(selected.mailText) : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

/** Die Entwürfe sind klein; der Vergleich über ihre Textform genügt. */
const hasChanges = (editing: Editing): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/** Ganze Zahl ab 0 aus einer Eingabe; `null`, wenn die Eingabe keine ist. */
function wholeNumber(text: string): number | null {
  const trimmed = text.trim()
  return /^\d{1,9}$/.test(trimmed) ? Number(trimmed) : null
}

/** Zahl mit höchstens zwei Nachkommastellen; Komma und Punkt gelten beide als Dezimalzeichen. */
function decimalNumber(text: string): number | null {
  const trimmed = text.trim().replace(',', '.')
  return /^\d{1,3}(\.\d{1,2})?$/.test(trimmed) ? Number(trimmed) : null
}

const blockLabel = (block: BlockDraft): string => block.texts.de.title.trim() || '(ohne Titel)'

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt (dieselben Regeln wie die
 * Validatoren der API). Eindeutiger Name und «eine Nachfass-Mail je Bereich» prüft die API.
 */
function checkDraft(draft: Draft): Check {
  const errors: FieldErrors = {}
  let block: Check['block']

  if (draft.name.trim() === '') {
    errors.Name = 'Bitte einen Namen eingeben.'
  }
  if (wholeNumber(draft.sortOrder) === null) {
    errors.SortOrder = 'Bitte eine ganze Zahl ab 0 eingeben.'
  }

  const isFollowUp = draft.usage === 'quotationFollowUp'
  // Tage und Rabatt gehören zur Nachfass-Mail; sonst sind die Felder gesperrt und werden nicht beanstandet.
  if (isFollowUp) {
    const daysBack = wholeNumber(draft.daysBack)
    if (daysBack === null || daysBack < 1 || daysBack > mailTextLimits.daysBackMax) {
      errors.DaysBack = `Für die Nachfass-Mail bitte eine ganze Zahl von 1 bis ${mailTextLimits.daysBackMax} eingeben.`
    }
    const discount = decimalNumber(draft.discountPercent)
    if (discount === null || discount > mailTextLimits.discountMax) {
      errors.DiscountPercent = 'Bitte einen Rabatt von 0 bis 100 Prozent eingeben (höchstens zwei Nachkommastellen).'
    }
    if (draft.departmentId === '') {
      errors.DepartmentId = 'Für die Nachfass-Mail ist ein Bereich erforderlich.'
    }
  }

  if (isFollowUp && draft.blocks.length === 0) {
    errors.Blocks = 'Für die Nachfass-Mail ist ein Textblock erforderlich.'
  }
  for (const entry of draft.blocks) {
    if (wholeNumber(entry.sortOrder) === null) {
      errors.Blocks = `Textblock «${blockLabel(entry)}»: Bitte als Sortierung eine ganze Zahl ab 0 eingeben.`
      block = { key: entry.key, language: 'de', field: 'title' }
      break
    }
    if (entry.texts.de.title.trim() === '') {
      errors.Blocks = 'Jeder Textblock braucht einen deutschen Titel.'
      block = { key: entry.key, language: 'de', field: 'title' }
      break
    }
    // Der Text der Mail ist formatierter Text: Begrenzt ist die gespeicherte Zeichenkette samt
    // den Elementen der Formatierung.
    const tooLong = mailTextLanguages.find((language) => entry.texts[language].body.length > mailTextLimits.body)
    if (tooLong !== undefined) {
      errors.Blocks = `Textblock «${blockLabel(entry)}»: Der Text (${languageLabels[tooLong]}) ist samt Formatierung zu lang: höchstens ${mailTextLimits.body} Zeichen.`
      block = { key: entry.key, language: tooLong, field: 'body' }
      break
    }
  }

  return { errors, block }
}

/** Was gesendet wird. Nur aufrufen, wenn `checkDraft` nichts beanstandet hat. */
function inputOf(draft: Draft): MailTextInput {
  return {
    departmentId: draft.departmentId === '' ? null : draft.departmentId,
    sortOrder: wholeNumber(draft.sortOrder) ?? 0,
    name: draft.name.trim(),
    usage: draft.usage,
    daysBack: wholeNumber(draft.daysBack) ?? 0,
    discountPercent: decimalNumber(draft.discountPercent) ?? 0,
    blocks: draft.blocks.map((block) => ({
      id: block.id,
      sortOrder: wholeNumber(block.sortOrder) ?? 0,
      // Der formatierte Text wird vor dem Senden noch einmal geprüft (massgebend ist die Prüfung
      // der API); Platzhalter sind gewöhnlicher Text und bleiben, wie sie eingegeben wurden.
      texts: mailTextLanguages.map((language) => ({
        language,
        title: block.texts[language].title.trim(),
        body: sanitizeRichText(block.texts[language].body),
      })),
    })),
  }
}

/** Alle Platzhalter einer Zeichenkette in der Reihenfolge ihres Auftretens, mit Wiederholungen. */
function placeholderOccurrences(text: string): string[] {
  const names: string[] = []
  for (const match of text.matchAll(placeholderPattern)) {
    const name = match[1]
    if (name !== undefined) {
      names.push(name)
    }
  }
  return names
}

/** Namen der Platzhalter in einem reinen Text, je einmal. */
const placeholdersIn = (plainText: string): string[] => [...new Set(placeholderOccurrences(plainText))]

/**
 * Platzhalter, die im formatierten Text durch Formatierung zerrissen sind (z. B. nur ein Teil des
 * Namens fett): Im reinen Text stehen sie vollständig da, in der gespeicherten Zeichenkette liegt
 * ein Element dazwischen. Der Mailversand ersetzt sie nicht (wie die API: `FindSplitInBody`).
 */
function splitPlaceholdersIn(body: string, plainBody: string): string[] {
  const inText = placeholderOccurrences(plainBody)
  const intact = placeholderOccurrences(body)
  const count = (names: readonly string[], name: string): number => names.filter((entry) => entry === name).length
  return [...new Set(inText)].filter((name) => count(inText, name) > count(intact, name))
}

/** Feldname der API zu einem Feld des Kopfs. */
const propertyOf: Record<Exclude<keyof Draft, 'blocks'>, string> = {
  departmentId: 'DepartmentId',
  sortOrder: 'SortOrder',
  name: 'Name',
  usage: 'Usage',
  daysBack: 'DaysBack',
  discountPercent: 'DiscountPercent',
}

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = {
  DepartmentId: 'mailtext-department',
  SortOrder: 'mailtext-sort',
  Name: 'mailtext-name',
  DaysBack: 'mailtext-days',
  DiscountPercent: 'mailtext-discount',
  Blocks: 'mailtext-block-title',
}

/** Reihenfolge der Liste wie in der API: nach Sortierung, dann nach Name. */
const byOrder = (a: MailText, b: MailText): number =>
  a.sortOrder - b.sortOrder || a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'accent' }) || a.id.localeCompare(b.id)

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Der Mailtext, der geändert wird; `null` für einen neuen. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: MailTextInput
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

export function MailTextsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('quotation.mailtexts.edit')
  const canRemove = hasPermission('quotation.mailtexts.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({ queryKey, queryFn: mailTextApi.list })
  const mailTexts = data ?? noMailTexts
  // Bereiche samt gelöschten, damit auch ein alter Verweis beschriftet werden kann.
  const departmentQuery = useQuery({ queryKey: departmentQueryKey, queryFn: () => departmentsApi.options({ includeDeleted: true }) })
  const departments = departmentQuery.data ?? noDepartments
  const placeholderQuery = useQuery({ queryKey: placeholderQueryKey, queryFn: mailTextApi.placeholders, staleTime: Infinity })
  const placeholders = placeholderQuery.data ?? noPlaceholders

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)
  const [blockKey, setBlockKey] = useState<string | null>(null)
  const [language, setLanguage] = useState<MailTextLanguage>('de')
  /** Feld, in das ein Platzhalter eingefügt wird: das zuletzt benutzte von Titel und Text. */
  const [insertTarget, setInsertTarget] = useState<'title' | 'body'>('body')
  const titleRef = useRef<HTMLInputElement>(null)
  const bodyRef = useRef<RichTextEditorHandle>(null)

  const selected = useMemo(() => resolve(selection, mailTexts), [selection, mailTexts])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'mailText' && selected.kind === 'none'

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

  // Der gewählte Textblock; fehlt er im Formular (anderer Mailtext, entfernt), gilt der erste.
  const block = draft.blocks.find((entry) => entry.key === blockKey) ?? draft.blocks[0]
  const text = block?.texts[language]

  // Der gezeigte Text der Mail (formatierter Text) und sein reiner Text: Im reinen Text werden
  // die Platzhalter gesucht und die Zeichen gezählt; begrenzt ist die gespeicherte Zeichenkette
  // samt Formatierung.
  const currentBody = text?.body ?? ''
  const plainBody = useMemo(() => richTextToPlain(currentBody), [currentBody])
  const bodyTooLong = currentBody.length > mailTextLimits.body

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
      setBlockKey(null)
      setLanguage('de')
      setSelection(next)
    },
    [isDirty, discardChanges],
  )

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob): Promise<MailText> => (id === null ? mailTextApi.create(input) : mailTextApi.update(id, version, input)),
    onSuccess: (mailText, job) => {
      queryClient.setQueryData<MailText[]>(queryKey, (list = []) => [...list.filter((entry) => entry.id !== mailText.id), mailText].sort(byOrder))
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'mailText', id: mailText.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      const next = startEditing({ kind: 'mailText', mailText })
      setEditing(next)
      // Der bearbeitete Textblock bleibt gewählt: ein bestehender über seine Id, ein neuer über
      // Sortierung und deutschen Titel, mit denen er gesendet wurde.
      const sent = job.input.blocks[draft.blocks.findIndex((entry) => entry.key === block?.key)]
      const kept =
        sent === undefined ? undefined
        : sent.id !== null ? next.draft.blocks.find((entry) => entry.id === sent.id)
        : next.draft.blocks.find((entry) => Number(entry.sortOrder) === sent.sortOrder && entry.texts.de.title === sent.texts[0]?.title)
      setBlockKey(kept?.key ?? null)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await mailTextApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<MailText[]>(queryKey, (list = []) => list.filter((entry) => entry.id !== id))
      setError(null)
      setFieldErrors(noFieldErrors)
      setBlockKey(null)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'mailText' && !busy && canRemove
  const readOnly = !isEditing || busy || !canEdit

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Mailtext gewählt oder neu ist.
    if (!canSave) {
      return
    }
    const check = checkDraft(editing.draft)
    setFieldErrors(check.errors)
    const firstInvalid = Object.keys(check.errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      if (check.block) {
        setBlockKey(check.block.key)
        setLanguage(check.block.language)
      }
      // Erst nach dem nächsten Rendern steht das Feld des richtigen Textblocks bereit. Betrifft
      // die Meldung den Text der Mail, erhält der Editor den Fokus, sonst das Eingabefeld.
      const focusBody = check.block?.field === 'body'
      window.setTimeout(() => {
        if (focusBody) {
          bodyRef.current?.focus()
        } else {
          document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
        }
      }, 0)
      return
    }
    startSave({ id: selected.kind === 'mailText' ? selected.mailText.id : null, version: editing.version, input: inputOf(editing.draft) })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'mailText' || !canDelete) {
      return
    }
    const label = selected.mailText.name || '(ohne Namen)'
    if (window.confirm(`Soll der Mailtext «${label}» mit seinen Textblöcken gelöscht werden?`)) {
      remove.mutate({ id: selected.mailText.id, version: editing.version })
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
      // Ein neuer, noch nicht gespeicherter Mailtext besteht nur aus Eingaben.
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

  const set = <K extends Exclude<keyof Draft, 'blocks'>>(key: K, value: Draft[K]) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, [key]: value } }))
    clearFieldError(propertyOf[key])
  }

  const changeBlock = (key: string, change: (current: BlockDraft) => BlockDraft) => {
    setEditing((current) => ({
      ...current,
      draft: { ...current.draft, blocks: current.draft.blocks.map((entry) => (entry.key === key ? change(entry) : entry)) },
    }))
    clearFieldError('Blocks')
  }

  /**
   * Setzt den Titel oder den Text eines bestimmten Textblocks in einer bestimmten Sprache.
   * Textblock und Sprache stehen fest, wenn das Feld gezeichnet wird: Eine Meldung des Editors
   * landet so immer bei dem Text, den er zeigt. Meldet er denselben Text noch einmal (etwa beim
   * Einhängen), bleibt der Stand des Formulars derselbe – das gilt nicht als Änderung.
   */
  const setText = (key: string, target: MailTextLanguage, field: keyof TextDraft, value: string) => {
    setEditing((current) => {
      const entry = current.draft.blocks.find((candidate) => candidate.key === key)
      if (entry === undefined || entry.texts[target][field] === value) {
        return current
      }
      const changed: BlockDraft = { ...entry, texts: { ...entry.texts, [target]: { ...entry.texts[target], [field]: value } } }
      return { ...current, draft: { ...current.draft, blocks: current.draft.blocks.map((candidate) => (candidate.key === key ? changed : candidate)) } }
    })
    // Die eigene Meldung zu den Textblöcken gilt für die alte Eingabe – aber nur, wenn sich etwas geändert hat.
    const shown = draft.blocks.find((candidate) => candidate.key === key)
    if (shown !== undefined && shown.texts[target][field] !== value) {
      clearFieldError('Blocks')
    }
  }

  const addBlock = () => {
    // Vorgabe der Sortierung wie im Original: die nächste freie Nummer.
    const highest = draft.blocks.reduce((max, entry) => Math.max(max, wholeNumber(entry.sortOrder) ?? 0), 0)
    const added = newBlock(highest + 1)
    setEditing((current) => ({ ...current, draft: { ...current.draft, blocks: [...current.draft.blocks, added] } }))
    clearFieldError('Blocks')
    setBlockKey(added.key)
    setLanguage('de')
  }

  const removeBlock = () => {
    if (!block) {
      return
    }
    const hasContent = block.id !== null || mailTextLanguages.some((entry) => block.texts[entry].title !== '' || block.texts[entry].body !== '')
    if (hasContent && !window.confirm(`Soll der Textblock «${blockLabel(block)}» entfernt werden? Gelöscht wird er erst beim Speichern.`)) {
      return
    }
    setEditing((current) => ({ ...current, draft: { ...current.draft, blocks: current.draft.blocks.filter((entry) => entry.key !== block.key) } }))
    clearFieldError('Blocks')
    setBlockKey(null)
  }

  /** Fügt den Platzhalter an der Schreibmarke des zuletzt benutzten Feldes (Titel oder Text) ein. */
  const insertPlaceholder = (token: string) => {
    if (!block || !text || readOnly) {
      return
    }
    if (insertTarget === 'body') {
      // Der Editor fügt den Platzhalter als reinen Text an seiner Schreibmarke ein (ohne dass eine
      // Auszeichnung ihn zerreisst) und meldet den neuen Text wie jede Eingabe über onChange.
      if (text.body.length + token.length > mailTextLimits.body) {
        return
      }
      bodyRef.current?.insertText(token)
      return
    }
    // Der Titel ist ein gewöhnliches Eingabefeld mit reinem Text.
    const element = titleRef.current
    const value = text.title
    const start = element?.selectionStart ?? value.length
    const end = element?.selectionEnd ?? value.length
    const next = value.slice(0, start) + token + value.slice(end)
    if (next.length > mailTextLimits.title) {
      return
    }
    setText(block.key, language, 'title', next)
    // Die Schreibmarke steht danach hinter dem Platzhalter; das Feld ist erst nach dem Rendern nachgeführt.
    window.setTimeout(() => {
      element?.focus()
      element?.setSelectionRange(start + token.length, start + token.length)
    }, 0)
  }

  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(property)

  const departmentName = (id: string | null): string => {
    if (id === null || id === '') {
      return ''
    }
    const department = departments.find((entry) => entry.id === id)
    return department ? department.name + (department.isDeleted ? ' (gelöscht)' : '') : '(unbekannter Bereich)'
  }

  // Auswahl des Bereichs: die nicht gelöschten, dazu der zugeordnete, falls er gelöscht oder unbekannt ist.
  const departmentChoices = departments.filter((entry) => !entry.isDeleted || entry.id === draft.departmentId)
  const departmentMissing = draft.departmentId !== '' && !departments.some((entry) => entry.id === draft.departmentId)

  // Hinweise zu den Platzhaltern des gezeigten Textes. Sie verhindern das Speichern nicht.
  // Gesucht wird im Titel (reiner Text) und im reinen Text des Mailtextes: Ein Platzhalter, in
  // dem eine Auszeichnung liegt, gilt deshalb nicht als unbekannt – er wird eigens gemeldet,
  // weil ihn der Versand nicht ersetzt.
  const usedPlaceholders = text ? placeholdersIn(`${text.title}\n${plainBody}`) : []
  const splitPlaceholders = splitPlaceholdersIn(currentBody, plainBody)
  const unknownPlaceholders = placeholders.length === 0 ? [] : usedPlaceholders.filter((name) => !placeholders.some((entry) => entry.name === name))
  const isFollowUp = draft.usage === 'quotationFollowUp'
  const notReplaced = usedPlaceholders.filter((name) => {
    const known = placeholders.find((entry) => entry.name === name)
    return known !== undefined && !(isFollowUp ? known.inFollowUpMail : known.inQuotationMail)
  })

  const title =
    selected.kind === 'new' ? 'Neuer Mailtext'
    : selected.kind === 'mailText' ? selected.mailText.name || '(ohne Namen)'
    : 'Kein Mailtext gewählt'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Mailtext</ScreenTitle>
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
          {error?.isConflict && !outdated && selected.kind === 'mailText' && (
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
        {/* Liste der Mailtexte («Gruppe» im Original) */}
        <SidePane scroll className="w-2/5 min-w-72">
          <Table singleLine>
            <TableHead>
              <tr>
                <Th className="w-16">Sort.</Th>
                <Th>Name</Th>
                <Th className="w-28">Bereich</Th>
                <Th className="w-16" numeric>
                  Tage
                </Th>
                <Th className="w-20" numeric>
                  Rabatt
                </Th>
              </tr>
            </TableHead>
            <tbody>
              {mailTexts.map((mailText) => {
                const isSelected = selected.kind === 'mailText' && selected.mailText.id === mailText.id
                const followUp = mailText.usage === 'quotationFollowUp'
                return (
                  <Tr key={mailText.id} selected={isSelected}>
                    <Td className="tabular-nums">{mailText.sortOrder}</Td>
                    <Td flush>
                      {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                      <CellButton selected={isSelected} onClick={() => select({ kind: 'mailText', id: mailText.id })}>
                        {/* Einzeilig: Nur der Name endet mit «…», die Marke bleibt sichtbar. */}
                        <span className="flex items-center">
                          <span className="truncate">{mailText.name || <span className="text-ink-subtle">(ohne Namen)</span>}</span>
                          {followUp && <Badge className="ml-2">Nachfass-Mail</Badge>}
                        </span>
                      </CellButton>
                    </Td>
                    <Td>{departmentName(mailText.departmentId)}</Td>
                    <Td numeric>{followUp ? mailText.daysBack : ''}</Td>
                    <Td numeric>{followUp ? `${mailText.discountPercent} %` : ''}</Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {isLoading && <ListMessage loading>Lädt …</ListMessage>}
          {!isLoading && !loadError && mailTexts.length === 0 && <ListMessage>Noch kein Mailtext erfasst.</ListMessage>}
        </SidePane>

        {/* Formular des gewählten Mailtextes mit seinen Textblöcken */}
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
          <FormGrid as="fieldset" disabled={readOnly} className="max-w-4xl">
            <Label htmlFor="mailtext-department">Bereich</Label>
            <Field error={fieldError('DepartmentId')}>
              <Select
                id="mailtext-department"
                className="max-w-md"
                value={draft.departmentId}
                aria-invalid={fieldError('DepartmentId') !== undefined}
                onChange={(event) => set('departmentId', event.target.value)}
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

            <Label htmlFor="mailtext-sort">Sortierung</Label>
            <Field error={fieldError('SortOrder')}>
              <TextInput
                id="mailtext-sort"
                className="max-w-24"
                inputMode="numeric"
                maxLength={9}
                value={draft.sortOrder}
                aria-invalid={fieldError('SortOrder') !== undefined}
                onChange={(event) => set('sortOrder', event.target.value)}
              />
            </Field>

            <Label htmlFor="mailtext-name" required>
              Name
            </Label>
            <Field error={fieldError('Name')}>
              <TextInput
                id="mailtext-name"
                maxLength={mailTextLimits.name}
                aria-required="true"
                aria-invalid={fieldError('Name') !== undefined}
                value={draft.name}
                onChange={(event) => set('name', event.target.value)}
              />
            </Field>

            <Label htmlFor="mailtext-usage">Verwendung</Label>
            <Field error={fieldError('Usage')}>
              <Select
                id="mailtext-usage"
                className="max-w-md"
                value={draft.usage}
                onChange={(event) => set('usage', event.target.value === 'quotationFollowUp' ? 'quotationFollowUp' : 'general')}
              >
                <option value="general">{usageLabels.general}</option>
                <option value="quotationFollowUp">{usageLabels.quotationFollowUp}</option>
              </Select>
              {isFollowUp && (
                <FieldHint>
                  Offene Offerten des Bereichs werden nach der Anzahl Tage mit dem neuen Rabatt neu berechnet und mit dem ersten Textblock verschickt.
                </FieldHint>
              )}
            </Field>

            <Label htmlFor="mailtext-days">Tage</Label>
            <Field error={fieldError('DaysBack')}>
              <TextInput
                id="mailtext-days"
                className="max-w-24"
                inputMode="numeric"
                maxLength={4}
                disabled={!isFollowUp}
                value={draft.daysBack}
                aria-invalid={fieldError('DaysBack') !== undefined}
                onChange={(event) => set('daysBack', event.target.value)}
              />
            </Field>

            <Label htmlFor="mailtext-discount">Rabatt %</Label>
            <Field error={fieldError('DiscountPercent')}>
              <TextInput
                id="mailtext-discount"
                className="max-w-24"
                inputMode="decimal"
                maxLength={6}
                disabled={!isFollowUp}
                value={draft.discountPercent}
                aria-invalid={fieldError('DiscountPercent') !== undefined}
                onChange={(event) => set('discountPercent', event.target.value)}
              />
            </Field>
          </FormGrid>

          <Section title="Textblöcke" className="mt-4 max-w-4xl">
            {fieldError('Blocks') && (
              <FieldError role="alert" className="mb-1">
                {fieldError('Blocks')}
              </FieldError>
            )}
            {/* Die Umschalter (Textblock, Sprache) bestehen nicht aus Formularfeldern: Im gesperrten Bereich
                bleiben sie bedienbar, auch wer nur lesen darf, blättert durch Textblöcke und Sprachen. */}
            <Fieldset disabled={readOnly}>
              <div className="flex flex-wrap items-center gap-1">
                {draft.blocks.length > 0 && (
                  <SegmentedControl
                    aria-label="Textblöcke"
                    value={block?.key}
                    onChange={setBlockKey}
                    items={draft.blocks.map((entry) => ({
                      value: entry.key,
                      label: (
                        <>
                          <span className="tabular-nums text-ink-subtle">{entry.sortOrder}</span>
                          {blockLabel(entry)}
                        </>
                      ),
                    }))}
                  />
                )}
                {/* Das Pluszeichen ist ein Sinnbild; für Vorlesehilfen heisst die Schaltfläche wie bisher. */}
                <Button variant="ghost" icon="plus" aria-label="+ Textblock" onClick={addBlock}>
                  Textblock
                </Button>
              </div>

              {block && text ? (
                <Card padded className="mt-2">
                  <div className="mb-2 flex flex-wrap items-center gap-2">
                    <Label htmlFor="mailtext-block-sort">Sortierung</Label>
                    <TextInput
                      id="mailtext-block-sort"
                      className="w-20"
                      inputMode="numeric"
                      maxLength={9}
                      value={block.sortOrder}
                      onChange={(event) => changeBlock(block.key, (current) => ({ ...current, sortOrder: event.target.value }))}
                    />
                    <SegmentedControl
                      aria-label="Sprache"
                      size="sm"
                      className="ml-4"
                      value={language}
                      onChange={setLanguage}
                      items={mailTextLanguages.map((entry) => {
                        // Der Text liegt im Formular in geprüfter Form vor: Ohne sichtbares Zeichen ist er leer.
                        const filled = block.texts[entry].title !== '' || block.texts[entry].body !== ''
                        return {
                          value: entry,
                          label: entry.toUpperCase(),
                          title: languageLabels[entry] + (filled ? '' : ' (kein Text)'),
                          mark: filled ? 'filled' : 'empty',
                          markLabel: filled ? 'Text vorhanden' : 'kein Text',
                        }
                      })}
                    />
                    <LinkButton tone="danger" className="ml-auto" onClick={removeBlock}>
                      Textblock entfernen
                    </LinkButton>
                  </div>

                  <Label htmlFor="mailtext-block-title" stacked required={language === 'de'}>
                    Titel ({languageLabels[language]})
                  </Label>
                  <TextInput
                    id="mailtext-block-title"
                    ref={titleRef}
                    maxLength={mailTextLimits.title}
                    aria-required={language === 'de'}
                    value={text.title}
                    onFocus={() => setInsertTarget('title')}
                    onChange={(event) => setText(block.key, language, 'title', event.target.value)}
                  />
                  {isFollowUp && <FieldHint>Der Titel ist der Anfang des Betreffs der Nachfass-Mail; danach folgt «, Offerte» und die Nummer.</FieldHint>}

                  <Label htmlFor="mailtext-block-body" stacked className="mt-2">
                    Text ({languageLabels[language]})
                  </Label>
                  {/* Der Fokus im Editor macht den Text zum Ziel der Platzhalter-Schaltflächen; die Sprache gilt für die Rechtschreibprüfung. */}
                  <div lang={language} onFocus={() => setInsertTarget('body')}>
                    <RichTextEditor
                      // Je Textblock und Sprache ein eigener Editor: Nach einem Wechsel zeigt er den Text
                      // des gewählten Felds, ohne Schreibmarke und Rückgängig-Schritte des vorigen.
                      key={`${block.key}:${language}`}
                      ref={bodyRef}
                      id="mailtext-block-body"
                      ariaLabel={`Text der Mail (${languageLabels[language]})`}
                      value={currentBody}
                      onChange={(value: string) => setText(block.key, language, 'body', value)}
                      // Das umgebende gesperrte fieldset sperrt nur Eingabefelder; der Editor wird eigens
                      // gesperrt. Nur lesen heisst: keine Werkzeugleiste, kein Eingeben.
                      disabled={readOnly}
                      invalid={bodyTooLong}
                      minHeightPx={256}
                    />
                  </div>
                  <FieldHint tone={bodyTooLong ? 'error' : 'subtle'}>
                    {plainBody.length} Zeichen; gespeichert werden samt Formatierung {currentBody.length} von höchstens {mailTextLimits.body}.
                  </FieldHint>
                  {language !== 'de' && text.title === '' && text.body === '' && <FieldHint>Ohne Text in dieser Sprache gilt beim Versand der deutsche.</FieldHint>}
                  {unknownPlaceholders.length > 0 && (
                    <FieldHint tone="warning" role="status">
                      Unbekannte Platzhalter (bleiben in der Mail unverändert stehen): {unknownPlaceholders.map((name) => `[[${name}]]`).join(', ')}
                    </FieldHint>
                  )}
                  {splitPlaceholders.length > 0 && (
                    <FieldHint tone="warning" role="status">
                      Durch Formatierung zerrissene Platzhalter (werden in der Mail nicht ersetzt; die Auszeichnung bitte auf den ganzen Platzhalter legen
                      oder entfernen): {splitPlaceholders.map((name) => `[[${name}]]`).join(', ')}
                    </FieldHint>
                  )}
                  {notReplaced.length > 0 && (
                    <FieldHint tone="warning" role="status">
                      {isFollowUp ? 'In der Nachfass-Mail' : 'Beim Versand einer Offerte'} nicht ersetzt: {notReplaced.map((name) => `[[${name}]]`).join(', ')}
                    </FieldHint>
                  )}

                  <div className="mt-3">
                    <p className="text-xs font-semibold text-ink-muted">
                      Platzhalter einfügen (in {insertTarget === 'title' ? 'den Titel' : 'den Text'}, an der Schreibmarke)
                    </p>
                    {placeholderQuery.error && <FieldError>Die Platzhalter konnten nicht geladen werden.</FieldError>}
                    <ul className="mt-1 grid gap-1 sm:grid-cols-2">
                      {placeholders.map((placeholder) => {
                        const replaced = isFollowUp ? placeholder.inFollowUpMail : placeholder.inQuotationMail
                        return (
                          <li key={placeholder.name} className="flex items-baseline gap-2">
                            <Button
                              size="sm"
                              className="font-mono"
                              // Das Feld behält Fokus und Schreibmarke, wenn die Schaltfläche gedrückt wird.
                              onMouseDown={(event) => event.preventDefault()}
                              onClick={() => insertPlaceholder(placeholder.token)}
                            >
                              {placeholder.token}
                            </Button>
                            <span className={cx('text-xs', replaced ? 'text-ink-muted' : 'text-ink-subtle')}>
                              {placeholder.description}
                              {!replaced && (isFollowUp ? ' – nicht in der Nachfass-Mail' : ' – nur in der Nachfass-Mail')}
                            </span>
                          </li>
                        )
                      })}
                    </ul>
                  </div>
                </Card>
              ) : (
                isEditing && <p className="mt-2 text-ink-subtle">Dieser Mailtext hat keinen Textblock.</p>
              )}
            </Fieldset>
          </Section>
          {/* Enter in einem einzeiligen Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
          <button type="submit" hidden disabled={!canSave} />
        </MainPane>
      </Split>
    </Screen>
  )
}
