import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Button,
  CellButton,
  Checkbox,
  Field,
  FieldError,
  FieldHint,
  Fieldset,
  FormGrid,
  Label,
  ListMessage,
  MainPane,
  NumberInput,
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
  Textarea,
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
import { type PriceListOption, itemPriceApi, priceListOptionsQueryKey } from '../../item/prices/itemPriceApi'
import {
  type Department,
  type DepartmentInput,
  type DepartmentLanguage,
  departmentLanguages,
  departmentLimits,
  departmentsApi,
} from './departmentsApi'

// Maske «Bereich» (Original: Context «CompanyDepartment»).
// Links die Liste der Bereiche, rechts das Formular des gewählten Bereichs mit seinen Texten je
// Sprache, den Sparten und den Standorten. Wie im Original wird alles zusammen gespeichert
// (Schaltfläche oder Ctrl+S): Bereich, Sparten und Standorte in einem Zug.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'department'; id: string }

/**
 * Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. Fehlt der Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt nichts als gewählt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'department'; department: Department }

interface TextsDraft {
  documentHeader: string
  terms: string
  documentFooter: string
  printName: string
  city: string
  remarks: string
}

interface BranchDraft {
  /** Schlüssel der Zeile in der Maske; bleibt gleich, solange die Zeile angezeigt wird. */
  key: string
  /** Id der gespeicherten Sparte; `null` für eine neue Zeile. */
  id: string | null
  number: string
  name: string
  notes: string
}

interface LocationDraft {
  key: string
  id: string | null
  number: string
  abbreviation: string
  name: string
  notes: string
}

interface Draft {
  number: string
  abbreviation: string
  name: string
  isSchedulingDepartment: boolean
  email: string
  /** «Preisliste»: Id einer Preisliste der Maske «Artikelpreise»; leer = keine. */
  priceListId: string
  /** Nummer des Altsystems; wird als Hinweis gezeigt und unverändert zurückgesendet (die API leert sie, wenn sich die Preisliste ändert). */
  priceListLegacyId: number | null
  documentPath: string
  templatePath: string
  savePath: string
  firstPageTray: string
  otherPagesTray: string
  highValueQuotationText: string
  texts: Record<DepartmentLanguage, TextsDraft>
  branches: BranchDraft[]
  locations: LocationDraft[]
}

/** Einfache Textfelder des Bereichs, die `setField` setzt. */
type TextFieldKey =
  | 'number'
  | 'abbreviation'
  | 'name'
  | 'email'
  | 'documentPath'
  | 'templatePath'
  | 'savePath'
  | 'firstPageTray'
  | 'otherPagesTray'
  | 'highValueQuotationText'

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

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API ohne «Data.» (z. B. «Name», «Branches[0].Name»). */
type FieldErrors = Partial<Record<string, string>>

const queryKey = ['systemadmin', 'departments'] as const

const noDepartments: Department[] = []
const noPriceLists: PriceListOption[] = []
const noFieldErrors: FieldErrors = {}

const languageLabels: Record<DepartmentLanguage, string> = { de: 'Deutsch', fr: 'Französisch', it: 'Italienisch', en: 'Englisch' }

const emptyTexts = (): TextsDraft => ({ documentHeader: '', terms: '', documentFooter: '', printName: '', city: '', remarks: '' })

const emptyDraft = (): Draft => ({
  number: '0',
  abbreviation: '',
  name: '',
  isSchedulingDepartment: false,
  email: '',
  priceListId: '',
  priceListLegacyId: null,
  documentPath: '',
  templatePath: '',
  savePath: '',
  firstPageTray: '',
  otherPagesTray: '',
  highValueQuotationText: '',
  texts: { de: emptyTexts(), fr: emptyTexts(), it: emptyTexts(), en: emptyTexts() },
  branches: [],
  locations: [],
})

function textsOf(department: Department, language: DepartmentLanguage): TextsDraft {
  const texts = department.texts.find((entry) => entry.language === language)
  return texts
    ? {
        documentHeader: texts.documentHeader,
        terms: texts.terms,
        documentFooter: texts.documentFooter,
        printName: texts.printName,
        city: texts.city,
        remarks: texts.remarks,
      }
    : emptyTexts()
}

const draftOf = (department: Department): Draft => ({
  number: String(department.number),
  abbreviation: department.abbreviation,
  name: department.name,
  isSchedulingDepartment: department.isSchedulingDepartment,
  email: department.email,
  priceListId: department.priceListId ?? '',
  priceListLegacyId: department.priceListLegacyId,
  documentPath: department.documentPath,
  templatePath: department.templatePath,
  savePath: department.savePath,
  firstPageTray: department.firstPageTray,
  otherPagesTray: department.otherPagesTray,
  highValueQuotationText: department.highValueQuotationText,
  texts: {
    de: textsOf(department, 'de'),
    fr: textsOf(department, 'fr'),
    it: textsOf(department, 'it'),
    en: textsOf(department, 'en'),
  },
  branches: department.branches.map((branch) => ({
    key: branch.id,
    id: branch.id,
    number: String(branch.number),
    name: branch.name,
    notes: branch.notes,
  })),
  locations: department.locations.map((location) => ({
    key: location.id,
    id: location.id,
    number: String(location.number),
    abbreviation: location.abbreviation,
    name: location.name,
    notes: location.notes,
  })),
})

function resolve(selection: Selection, departments: readonly Department[]): Selected {
  if (selection.kind !== 'department') {
    return selection
  }
  const department = departments.find((entry) => entry.id === selection.id)
  return department ? { kind: 'department', department } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'department' ? `department:${selected.department.id}` : selected.kind)

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'department' ? selected.department.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft = selected.kind === 'department' ? draftOf(selected.department) : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

/** Die Entwürfe bestehen nur aus Text, Zahlen und Listen in fester Reihenfolge: Der Vergleich als JSON ist genau. */
const hasChanges = (editing: Editing): boolean => editing.draft !== editing.original && JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/** Ganze Zahl ab 0 aus einem Eingabefeld; `null`, wenn die Eingabe keine ist. */
function parseNumber(text: string): number | null {
  const trimmed = text.trim()
  if (!/^\d{1,9}$/.test(trimmed)) {
    return null
  }
  return Number(trimmed)
}

const numberMessage = 'Bitte eine ganze Zahl ab 0 eingeben.'

/** Leer ist erlaubt; sonst genügt hier wie in der API ein «@» mit Text davor und danach und kein Leerraum. */
function looksLikeEmail(text: string): boolean {
  const trimmed = text.trim()
  if (trimmed === '') {
    return true
  }
  const at = trimmed.indexOf('@')
  return at > 0 && at < trimmed.length - 1 && !/\s/.test(trimmed)
}

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt. Die Längen begrenzen die
 * Eingabefelder. Die Feldnamen sind die der API ohne «Data.».
 */
function checkDraft(draft: Draft): FieldErrors {
  const errors: FieldErrors = {}
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte einen Namen eingeben.'
  }
  if (parseNumber(draft.number) === null) {
    errors.Number = numberMessage
  }
  if (!looksLikeEmail(draft.email)) {
    errors.Email = 'Die E-Mail-Adresse ist ungültig.'
  }
  draft.branches.forEach((branch, index) => {
    if (parseNumber(branch.number) === null) {
      errors[`Branches[${index}].Number`] = numberMessage
    }
    if (branch.name.trim() === '') {
      errors[`Branches[${index}].Name`] = 'Bitte einen Namen eingeben.'
    }
  })
  draft.locations.forEach((location, index) => {
    if (parseNumber(location.number) === null) {
      errors[`Locations[${index}].Number`] = numberMessage
    }
    if (location.name.trim() === '') {
      errors[`Locations[${index}].Name`] = 'Bitte einen Namen eingeben.'
    }
  })
  return errors
}

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf = (property: string): string => `dept-${property.replace(/[^A-Za-z0-9]+/g, '-').toLowerCase()}`

/** Baut aus dem geprüften Entwurf, was die API erwartet. */
function inputOf(draft: Draft): DepartmentInput {
  return {
    number: parseNumber(draft.number) ?? 0,
    abbreviation: draft.abbreviation.trim(),
    name: draft.name.trim(),
    isSchedulingDepartment: draft.isSchedulingDepartment,
    email: draft.email.trim(),
    priceListId: draft.priceListId === '' ? null : draft.priceListId,
    priceListLegacyId: draft.priceListLegacyId,
    documentPath: draft.documentPath.trim(),
    templatePath: draft.templatePath.trim(),
    savePath: draft.savePath.trim(),
    firstPageTray: draft.firstPageTray.trim(),
    otherPagesTray: draft.otherPagesTray.trim(),
    highValueQuotationText: draft.highValueQuotationText,
    texts: departmentLanguages.map((language) => ({ language, ...draft.texts[language] })),
    branches: draft.branches.map((branch) => ({
      id: branch.id,
      number: parseNumber(branch.number) ?? 0,
      name: branch.name.trim(),
      notes: branch.notes.trim(),
    })),
    locations: draft.locations.map((location) => ({
      id: location.id,
      number: parseNumber(location.number) ?? 0,
      abbreviation: location.abbreviation.trim(),
      name: location.name.trim(),
      notes: location.notes.trim(),
    })),
  }
}

/** Reihenfolge der Liste wie in der API: nach Nummer, dann nach Name. */
const byNumber = (a: Department, b: Department): number => a.number - b.number || a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'accent' })

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Der Bereich, der geändert wird; `null` für einen neuen. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: DepartmentInput
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

let nextRowKey = 0
/** Schlüssel für eine neue, noch nicht gespeicherte Zeile. */
const newRowKey = (): string => `new-${++nextRowKey}`

export function DepartmentsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht sind «Löschen» und das
  // Entfernen gespeicherter Sparten und Standorte gesperrt. Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('systemadmin.departments.edit')
  const canRemove = hasPermission('systemadmin.departments.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey,
    queryFn: departmentsApi.list,
  })
  const departments = data ?? noDepartments
  // Die Preislisten pflegt die Maske «Artikelpreise»; die Auswahlliste verlangt nur eine Anmeldung.
  const {
    data: priceListData,
    error: priceListError,
    refetch: refetchPriceLists,
  } = useQuery({ queryKey: priceListOptionsQueryKey(), queryFn: () => itemPriceApi.listOptions() })
  const priceLists = priceListData ?? noPriceLists

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [language, setLanguage] = useState<DepartmentLanguage>('de')
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, departments), [selection, departments])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'department' && selected.kind === 'none'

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
    mutationFn: ({ id, version, input }: SaveJob): Promise<Department> =>
      id === null ? departmentsApi.create(input) : departmentsApi.update(id, version, input),
    onSuccess: (department) => {
      queryClient.setQueryData<Department[]>(queryKey, (list = []) => [...list.filter((entry) => entry.id !== department.id), department].sort(byNumber))
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'department', id: department.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'department', department }))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await departmentsApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<Department[]>(queryKey, (list = []) => list.filter((entry) => entry.id !== id))
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'department' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Bereich gewählt oder neu ist.
    if (!canSave) {
      return
    }
    const errors = checkDraft(editing.draft)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf(firstInvalid))?.focus()
      return
    }
    startSave({ id: selected.kind === 'department' ? selected.department.id : null, version: editing.version, input: inputOf(editing.draft) })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'department' || !canDelete) {
      return
    }
    const label = selected.department.name || selected.department.abbreviation || '(ohne Namen)'
    if (window.confirm(`Soll der Bereich «${label}» mit seinen Sparten und Standorten gelöscht werden?`)) {
      remove.mutate({ id: selected.department.id, version: editing.version })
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
      // Ein neuer, noch nicht gespeicherter Bereich besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetch()
    void refetchPriceLists()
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

  /** Ändert den Entwurf. Die eigenen Meldungen gelten für die alte Eingabe und entfallen. */
  const change = (update: (current: Draft) => Draft, ...properties: string[]) => {
    setEditing((current) => ({ ...current, draft: update(current.draft) }))
    if (properties.some((property) => fieldErrors[property] !== undefined)) {
      setFieldErrors((current) => {
        const next = { ...current }
        for (const property of properties) {
          delete next[property]
        }
        return next
      })
    }
  }

  const setField = (key: TextFieldKey, property: string, value: string) => change((current) => ({ ...current, [key]: value }), property)

  const setText = (key: keyof TextsDraft, value: string) =>
    change((current) => ({ ...current, texts: { ...current.texts, [language]: { ...current.texts[language], [key]: value } } }))

  const setBranch = (index: number, key: 'number' | 'name' | 'notes', property: string, value: string) =>
    change(
      (current) => ({ ...current, branches: current.branches.map((branch, position) => (position === index ? { ...branch, [key]: value } : branch)) }),
      `Branches[${index}].${property}`,
    )

  const setLocation = (index: number, key: 'number' | 'abbreviation' | 'name' | 'notes', property: string, value: string) =>
    change(
      (current) => ({
        ...current,
        locations: current.locations.map((location, position) => (position === index ? { ...location, [key]: value } : location)),
      }),
      `Locations[${index}].${property}`,
    )

  /** Nummer für eine neue Zeile: die höchste lesbare Nummer plus 1. */
  const nextNumber = (rows: readonly { number: string }[]): string => String(rows.reduce((highest, row) => Math.max(highest, parseNumber(row.number) ?? 0), 0) + 1)

  // Beim Hinzufügen und Entfernen verschieben sich die Zeilen: Meldungen zu Zeilen gelten dann nicht mehr.
  const clearRowErrors = () => setFieldErrors(noFieldErrors)

  const addBranch = () => {
    clearRowErrors()
    change((current) => ({ ...current, branches: [...current.branches, { key: newRowKey(), id: null, number: nextNumber(current.branches), name: '', notes: '' }] }))
  }

  const removeBranch = (index: number) => {
    clearRowErrors()
    change((current) => ({ ...current, branches: current.branches.filter((_, position) => position !== index) }))
  }

  const addLocation = () => {
    clearRowErrors()
    change((current) => ({
      ...current,
      locations: [...current.locations, { key: newRowKey(), id: null, number: nextNumber(current.locations), abbreviation: '', name: '', notes: '' }],
    }))
  }

  const removeLocation = (index: number) => {
    clearRowErrors()
    change((current) => ({ ...current, locations: current.locations.filter((_, position) => position !== index) }))
  }

  /** Meldung zu einem Feld: die eigene Prüfung, sonst die der API (dort beginnt der Feldname mit «Data.»). */
  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(`Data.${property}`) ?? error?.messageFor(property)

  const title =
    selected.kind === 'new' ? 'Neuer Bereich'
    : selected.kind === 'department' ? selected.department.name || '(ohne Namen)'
    : 'Kein Bereich gewählt'

  const texts = draft.texts[language]
  const formDisabled = !isEditing || busy || !canEdit

  // Zur Auswahl stehen die Preislisten ohne Bereich und jene dieses Bereichs. Eine gewählte Liste,
  // die es nicht (mehr) gibt oder die einem anderen Bereich gehört, bleibt als eigener Eintrag erhalten.
  const ownDepartmentId = selected.kind === 'department' ? selected.department.id : null
  const selectablePriceLists = priceLists.filter((list) => list.departmentId === null || list.departmentId === ownDepartmentId)
  const draftPriceListListed = draft.priceListId === '' || selectablePriceLists.some((list) => list.id === draft.priceListId)
  const draftPriceList = priceLists.find((list) => list.id === draft.priceListId)
  // Solange nur die Nummer des Altsystems vorhanden ist, nennt die Maske sie; gewählt wird ausdrücklich.
  const legacyPriceListNumber = draft.priceListId === '' ? draft.priceListLegacyId : null
  const legacyPriceList = legacyPriceListNumber === null ? undefined : priceLists.find((list) => list.legacyId === legacyPriceListNumber)

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Bereich</ScreenTitle>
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
          {error?.isConflict && !outdated && selected.kind === 'department' && (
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

      <Split className="flex-col lg:flex-row">
        {/* Bereichsliste */}
        <SidePane scroll className="max-h-56 w-full border-b lg:max-h-none lg:w-96 lg:border-b-0">
          <Table singleLine>
            <TableHead>
              <tr>
                <Th className="w-16">Nr.</Th>
                <Th className="w-20">Abk.</Th>
                <Th>Name</Th>
              </tr>
            </TableHead>
            <tbody>
              {departments.map((department) => {
                const isSelected = selected.kind === 'department' && selected.department.id === department.id
                return (
                  <Tr key={department.id} selected={isSelected}>
                    <Td className="tabular-nums">{department.number}</Td>
                    <Td>{department.abbreviation}</Td>
                    <Td flush>
                      {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                      <CellButton selected={isSelected} onClick={() => select({ kind: 'department', id: department.id })}>
                        {department.name || <span className="text-ink-subtle">(ohne Namen)</span>}
                      </CellButton>
                    </Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {isLoading && <ListMessage loading>Lädt …</ListMessage>}
          {!isLoading && !loadError && departments.length === 0 && <ListMessage>Noch kein Bereich erfasst.</ListMessage>}
        </SidePane>

        {/* Formular des gewählten Bereichs */}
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
          <Fieldset disabled={formDisabled} className="max-w-5xl space-y-5">
            <Section title="Bereich">
              <FormGrid>
                <Label htmlFor={inputIdOf('Name')} required>
                  Name
                </Label>
                <Field error={fieldError('Name')}>
                  <TextInput
                    id={inputIdOf('Name')}
                    maxLength={departmentLimits.name}
                    aria-required="true"
                    aria-invalid={fieldError('Name') !== undefined}
                    value={draft.name}
                    onChange={(event) => setField('name', 'Name', event.target.value)}
                  />
                </Field>
                <Label htmlFor={inputIdOf('Number')} required>
                  Nr. / Abk.
                </Label>
                <Field error={fieldError('Number') ?? fieldError('Abbreviation')}>
                  <div className="flex flex-wrap items-center gap-2">
                    <NumberInput
                      id={inputIdOf('Number')}
                      className="w-24"
                      inputMode="numeric"
                      maxLength={9}
                      aria-label="Nummer"
                      aria-required="true"
                      aria-invalid={fieldError('Number') !== undefined}
                      value={draft.number}
                      onChange={(event) => setField('number', 'Number', event.target.value)}
                    />
                    <TextInput
                      id={inputIdOf('Abbreviation')}
                      className="w-32"
                      maxLength={departmentLimits.abbreviation}
                      aria-label="Abkürzung"
                      value={draft.abbreviation}
                      onChange={(event) => setField('abbreviation', 'Abbreviation', event.target.value)}
                    />
                    <Checkbox
                      className="ml-3"
                      checked={draft.isSchedulingDepartment}
                      onChange={(checked) => change((current) => ({ ...current, isSchedulingDepartment: checked }))}
                    >
                      Dispositionsbereich
                    </Checkbox>
                  </div>
                  <FieldHint>Die Nummer ist Teil der Auftrags- und der Rechnungsnummer, die Abkürzung der Beginn der Offertnummer.</FieldHint>
                </Field>
                <Label htmlFor={inputIdOf('Email')}>E-Mail</Label>
                <Field error={fieldError('Email')}>
                  <TextInput
                    id={inputIdOf('Email')}
                    type="text"
                    inputMode="email"
                    className="max-w-md"
                    maxLength={departmentLimits.email}
                    aria-invalid={fieldError('Email') !== undefined}
                    value={draft.email}
                    onChange={(event) => setField('email', 'Email', event.target.value)}
                  />
                </Field>
                <Label htmlFor={inputIdOf('PriceListId')}>Preisliste</Label>
                <Field error={fieldError('PriceListId')}>
                  <Select
                    id={inputIdOf('PriceListId')}
                    className="max-w-md"
                    value={draft.priceListId}
                    disabled={priceListData === undefined}
                    onChange={(event) => change((current) => ({ ...current, priceListId: event.target.value }), 'PriceListId')}
                  >
                    <option value="">(keine)</option>
                    {!draftPriceListListed && (
                      <option value={draft.priceListId}>
                        {draftPriceList ? `${draftPriceList.name} (anderer Bereich)` : priceListData === undefined ? '…' : '(nicht verfügbar)'}
                      </option>
                    )}
                    {selectablePriceLists.map((list) => (
                      <option key={list.id} value={list.id}>
                        {list.name}
                      </option>
                    ))}
                  </Select>
                  {priceListError ? (
                    <FieldHint>Die Preislisten konnten nicht geladen werden.</FieldHint>
                  ) : (
                    legacyPriceListNumber !== null && (
                      <FieldHint>
                        Altsystem: Preisliste Nr. {legacyPriceListNumber}
                        {legacyPriceList ? ` («${legacyPriceList.name}»)` : ''}
                      </FieldHint>
                    )
                  )}
                </Field>
              </FormGrid>
            </Section>

            <Section title="Verzeichnisse" hint="Pfade auf dem Dateiserver, wie sie die Arbeitsplätze sehen. Leer gilt das Verzeichnis der Firma.">
              <FormGrid>
                <Label htmlFor={inputIdOf('DocumentPath')}>Dokumente</Label>
                <Field error={fieldError('DocumentPath')}>
                  <TextInput
                    id={inputIdOf('DocumentPath')}
                    mono
                    maxLength={departmentLimits.path}
                    value={draft.documentPath}
                    onChange={(event) => setField('documentPath', 'DocumentPath', event.target.value)}
                  />
                </Field>
                <Label htmlFor={inputIdOf('TemplatePath')}>Dokumentenvorlagen</Label>
                <Field error={fieldError('TemplatePath')}>
                  <TextInput
                    id={inputIdOf('TemplatePath')}
                    mono
                    maxLength={departmentLimits.path}
                    value={draft.templatePath}
                    onChange={(event) => setField('templatePath', 'TemplatePath', event.target.value)}
                  />
                </Field>
                <Label htmlFor={inputIdOf('SavePath')}>Gespeicherte Dokumente</Label>
                <Field error={fieldError('SavePath')}>
                  <TextInput
                    id={inputIdOf('SavePath')}
                    mono
                    maxLength={departmentLimits.path}
                    value={draft.savePath}
                    onChange={(event) => setField('savePath', 'SavePath', event.target.value)}
                  />
                </Field>
              </FormGrid>
            </Section>

            <Section title="Texte für Dokumente" hint="Dokumente werden in der Sprache des Empfängers gedruckt. Fehlt ein Text in einer Sprache, gilt der deutsche.">
              {/* Der Umschalter besteht nicht aus Formularfeldern: Auch im gesperrten Formular (nur Lesen) wechselt er die Sprache. */}
              <SegmentedControl
                aria-label="Sprache der Texte"
                className="mb-2"
                value={language}
                onChange={setLanguage}
                items={departmentLanguages.map((code) => ({ value: code, label: languageLabels[code] }))}
              />
              <FormGrid>
                <Label htmlFor="dept-text-printname">Bereichsname</Label>
                <TextInput
                  id="dept-text-printname"
                  maxLength={departmentLimits.printName}
                  value={texts.printName}
                  onChange={(event) => setText('printName', event.target.value)}
                />
                <Label htmlFor="dept-text-city">Ortschaft</Label>
                <TextInput
                  id="dept-text-city"
                  className="max-w-md"
                  maxLength={departmentLimits.city}
                  value={texts.city}
                  onChange={(event) => setText('city', event.target.value)}
                />
                <Label htmlFor="dept-text-header">Dokumentenkopf Adresse</Label>
                <Textarea
                  id="dept-text-header"
                  className="h-24"
                  maxLength={departmentLimits.documentHeader}
                  value={texts.documentHeader}
                  onChange={(event) => setText('documentHeader', event.target.value)}
                />
                <Label htmlFor="dept-text-terms">Dokument AGB</Label>
                <Textarea
                  id="dept-text-terms"
                  className="h-24"
                  maxLength={departmentLimits.terms}
                  value={texts.terms}
                  onChange={(event) => setText('terms', event.target.value)}
                />
                <Label htmlFor="dept-text-footer">Dokument Fusszeile</Label>
                <Textarea
                  id="dept-text-footer"
                  className="h-24"
                  maxLength={departmentLimits.documentFooter}
                  value={texts.documentFooter}
                  onChange={(event) => setText('documentFooter', event.target.value)}
                />
                <Label htmlFor="dept-text-remarks">Bemerkungen</Label>
                <Textarea
                  id="dept-text-remarks"
                  className="h-24"
                  maxLength={departmentLimits.remarks}
                  value={texts.remarks}
                  onChange={(event) => setText('remarks', event.target.value)}
                />
              </FormGrid>
            </Section>

            <Section title="Offerte und Word-Dokumente">
              <FormGrid>
                <Label htmlFor={inputIdOf('HighValueQuotationText')}>Text, wenn Offerte &gt; CHF 50&#8217;000.00</Label>
                <Field error={fieldError('HighValueQuotationText')}>
                  <Textarea
                    id={inputIdOf('HighValueQuotationText')}
                    className="h-24"
                    maxLength={departmentLimits.highValueQuotationText}
                    value={draft.highValueQuotationText}
                    onChange={(event) => setField('highValueQuotationText', 'HighValueQuotationText', event.target.value)}
                  />
                </Field>
                <Label htmlFor={inputIdOf('FirstPageTray')}>Schacht erste Seite</Label>
                <Field error={fieldError('FirstPageTray')}>
                  <TextInput
                    id={inputIdOf('FirstPageTray')}
                    className="max-w-md"
                    maxLength={departmentLimits.tray}
                    value={draft.firstPageTray}
                    onChange={(event) => setField('firstPageTray', 'FirstPageTray', event.target.value)}
                  />
                </Field>
                <Label htmlFor={inputIdOf('OtherPagesTray')}>Schacht Folgeseiten</Label>
                <Field error={fieldError('OtherPagesTray')}>
                  <TextInput
                    id={inputIdOf('OtherPagesTray')}
                    className="max-w-md"
                    maxLength={departmentLimits.tray}
                    value={draft.otherPagesTray}
                    onChange={(event) => setField('otherPagesTray', 'OtherPagesTray', event.target.value)}
                  />
                </Field>
              </FormGrid>
            </Section>

            <Section title="Sparten" hint="Die Nummer der Sparte ist Teil der Rechnungs- und der Projektnummer.">
              {fieldError('Branches') && <FieldError className="mb-1">{fieldError('Branches')}</FieldError>}
              <Table dense>
                <TableHead sticky={false}>
                  <tr>
                    <Th className="w-28">Nummer</Th>
                    <Th>Name</Th>
                    <Th>Bemerkungen</Th>
                    <Th className="w-24" />
                  </tr>
                </TableHead>
                <tbody>
                  {draft.branches.map((branch, index) => (
                    <Tr key={branch.key} plain className="align-top">
                      <Td>
                        <Field error={fieldError(`Branches[${index}].Number`)}>
                          <NumberInput
                            id={inputIdOf(`Branches[${index}].Number`)}
                            inputMode="numeric"
                            maxLength={9}
                            aria-label={`Nummer der Sparte ${index + 1}`}
                            value={branch.number}
                            onChange={(event) => setBranch(index, 'number', 'Number', event.target.value)}
                          />
                        </Field>
                      </Td>
                      <Td>
                        <Field error={fieldError(`Branches[${index}].Name`)}>
                          <TextInput
                            id={inputIdOf(`Branches[${index}].Name`)}
                            maxLength={departmentLimits.childName}
                            aria-label={`Name der Sparte ${index + 1}`}
                            value={branch.name}
                            onChange={(event) => setBranch(index, 'name', 'Name', event.target.value)}
                          />
                        </Field>
                      </Td>
                      <Td>
                        <Field error={fieldError(`Branches[${index}].Notes`)}>
                          <TextInput
                            maxLength={departmentLimits.childNotes}
                            aria-label={`Bemerkungen der Sparte ${index + 1}`}
                            value={branch.notes}
                            onChange={(event) => setBranch(index, 'notes', 'Notes', event.target.value)}
                          />
                        </Field>
                      </Td>
                      <Td className="text-right">
                        <Button
                          size="sm"
                          onClick={() => removeBranch(index)}
                          disabled={branch.id !== null && !canRemove}
                          title={branch.id !== null && !canRemove ? 'Zum Entfernen fehlt das Löschrecht.' : undefined}
                        >
                          Entfernen
                        </Button>
                      </Td>
                    </Tr>
                  ))}
                </tbody>
              </Table>
              {draft.branches.length === 0 && <ListMessage dense>Keine Sparte erfasst.</ListMessage>}
              <div className="mt-2">
                <Button size="sm" onClick={addBranch}>
                  Sparte hinzufügen
                </Button>
              </div>
            </Section>

            <Section title="Standorte">
              {fieldError('Locations') && <FieldError className="mb-1">{fieldError('Locations')}</FieldError>}
              <Table dense>
                <TableHead sticky={false}>
                  <tr>
                    <Th className="w-28">Nummer</Th>
                    <Th className="w-28">Abk.</Th>
                    <Th>Name</Th>
                    <Th>Bemerkungen</Th>
                    <Th className="w-24" />
                  </tr>
                </TableHead>
                <tbody>
                  {draft.locations.map((location, index) => (
                    <Tr key={location.key} plain className="align-top">
                      <Td>
                        <Field error={fieldError(`Locations[${index}].Number`)}>
                          <NumberInput
                            id={inputIdOf(`Locations[${index}].Number`)}
                            inputMode="numeric"
                            maxLength={9}
                            aria-label={`Nummer des Standorts ${index + 1}`}
                            value={location.number}
                            onChange={(event) => setLocation(index, 'number', 'Number', event.target.value)}
                          />
                        </Field>
                      </Td>
                      <Td>
                        <Field error={fieldError(`Locations[${index}].Abbreviation`)}>
                          <TextInput
                            maxLength={departmentLimits.childAbbreviation}
                            aria-label={`Abkürzung des Standorts ${index + 1}`}
                            value={location.abbreviation}
                            onChange={(event) => setLocation(index, 'abbreviation', 'Abbreviation', event.target.value)}
                          />
                        </Field>
                      </Td>
                      <Td>
                        <Field error={fieldError(`Locations[${index}].Name`)}>
                          <TextInput
                            id={inputIdOf(`Locations[${index}].Name`)}
                            maxLength={departmentLimits.childName}
                            aria-label={`Name des Standorts ${index + 1}`}
                            value={location.name}
                            onChange={(event) => setLocation(index, 'name', 'Name', event.target.value)}
                          />
                        </Field>
                      </Td>
                      <Td>
                        <Field error={fieldError(`Locations[${index}].Notes`)}>
                          <TextInput
                            maxLength={departmentLimits.childNotes}
                            aria-label={`Bemerkungen des Standorts ${index + 1}`}
                            value={location.notes}
                            onChange={(event) => setLocation(index, 'notes', 'Notes', event.target.value)}
                          />
                        </Field>
                      </Td>
                      <Td className="text-right">
                        <Button
                          size="sm"
                          onClick={() => removeLocation(index)}
                          disabled={location.id !== null && !canRemove}
                          title={location.id !== null && !canRemove ? 'Zum Entfernen fehlt das Löschrecht.' : undefined}
                        >
                          Entfernen
                        </Button>
                      </Td>
                    </Tr>
                  ))}
                </tbody>
              </Table>
              {draft.locations.length === 0 && <ListMessage dense>Kein Standort erfasst.</ListMessage>}
              <div className="mt-2">
                <Button size="sm" onClick={addLocation}>
                  Standort hinzufügen
                </Button>
              </div>
            </Section>
          </Fieldset>
          {/* Enter in einem einzeiligen Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
          <button type="submit" hidden disabled={!canSave} />
        </MainPane>
      </Split>
    </Screen>
  )
}
