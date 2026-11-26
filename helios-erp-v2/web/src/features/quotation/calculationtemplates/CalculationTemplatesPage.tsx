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
import { type TypeValueItem, typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import {
  type CalculationTemplate,
  type CalculationTemplateInput,
  type CalculationTemplateLine,
  calculationTemplateApi,
  calculationTemplateLimits,
  carrierTypeGroupKey,
} from './calculationTemplateApi'

// Maske «Kalkulationsschema» (Original: Context «CalculationTemplate», Stammdaten › Offerte
// Einstellungen). Links die Schemas, rechts das gewählte Schema: Verkehrsträger, Bezeichnung und
// die Zeilen. Die Offerte legt aus einem Schema die Kalkulation eines Verkehrsträgers an.
// Schema und Zeilen werden wie im Original in einem Zug gespeichert (Schaltfläche oder Ctrl+S).
// Die Spalte «Inkludiert» heisst im Original «Optionen»; in der Offerte heisst dasselbe Feld
// «inkludiert» und entscheidet, ob die Zeile zum Total zählt.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'template'; id: string }

/**
 * Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. Fehlt der Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt nichts als gewählt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'template'; template: CalculationTemplate }

interface LineDraft {
  /** Schlüssel in der Maske: die Id der Zeile oder ein vorläufiger Schlüssel für eine neue. */
  key: string
  /** Id der gespeicherten Zeile; `null` für eine neue. */
  id: string | null
  sortOrder: string
  description: string
  isServiceItem: boolean
  isSalesItem: boolean
  isIncluded: boolean
  price: string
  salesPrice: string
  calcCode: string
}

interface Draft {
  name: string
  /** Nummer des Verkehrsträgers als Text; «0» für alle. */
  carrierTypeNumber: string
  lines: LineDraft[]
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

/** Meldungen zu einzelnen Feldern: «Name», «CarrierTypeNumber» oder `line:<Schlüssel>` für eine Zeile. */
type FieldErrors = Partial<Record<string, string>>

const queryKey = ['quotation', 'calculation-templates'] as const

const noTemplates: CalculationTemplate[] = []
const noCarrierTypes: TypeValueItem[] = []
const noFieldErrors: FieldErrors = {}

/** Auch gelöschte Werte, damit die Nummer in einem bestehenden Schema beschriftet werden kann. */
const carrierLookupOptions = { includeDeleted: true } as const

const allCarriersLabel = '(alle Verkehrsträger)'

let newLineCounter = 0
const newLineKey = (): string => `new:${++newLineCounter}`

/** Preis für das Eingabefeld: mindestens zwei, höchstens vier Nachkommastellen. */
function formatPrice(value: number): string {
  const text = value.toFixed(calculationTemplateLimits.priceDecimals)
  return text.replace(/0{1,2}$/, '')
}

/**
 * Preis aus dem Eingabefeld: Tausendertrennzeichen (Apostroph, Leerzeichen) entfallen, ein Komma
 * gilt als Dezimalpunkt. Höchstens zehn Stellen vor und vier nach dem Punkt, damit die Zahl
 * unterwegs exakt bleibt; sonst `null`. Ein leeres Feld gilt als 0.
 */
function parsePrice(value: string): number | null {
  const text = value.replace(/['’\s]/g, '').replace(',', '.')
  if (text === '') {
    return 0
  }
  return /^-?\d{1,10}(\.\d{1,4})?$/.test(text) ? Number(text) : null
}

/** Sortierung als ganze Zahl von 0 bis 997; sonst `null`. */
function parseSortOrder(value: string): number | null {
  const text = value.trim()
  if (!/^\d{1,3}$/.test(text)) {
    return null
  }
  const number = Number(text)
  return number <= calculationTemplateLimits.sortOrder ? number : null
}

const lineDraftOf = (line: CalculationTemplateLine): LineDraft => ({
  key: line.id,
  id: line.id,
  sortOrder: String(line.sortOrder),
  description: line.description,
  isServiceItem: line.isServiceItem,
  isSalesItem: line.isSalesItem,
  isIncluded: line.isIncluded,
  price: formatPrice(line.price),
  salesPrice: formatPrice(line.salesPrice),
  calcCode: line.calcCode,
})

const draftOf = (template: CalculationTemplate): Draft => ({
  name: template.name,
  carrierTypeNumber: String(template.carrierTypeNumber),
  lines: template.lines.map(lineDraftOf),
})

const emptyDraft = (): Draft => ({ name: '', carrierTypeNumber: '0', lines: [] })

function resolve(selection: Selection, templates: readonly CalculationTemplate[]): Selected {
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

const sameLine = (a: LineDraft, b: LineDraft | undefined): boolean =>
  a === b ||
  (b !== undefined &&
    a.key === b.key &&
    a.sortOrder === b.sortOrder &&
    a.description === b.description &&
    a.isServiceItem === b.isServiceItem &&
    a.isSalesItem === b.isSalesItem &&
    a.isIncluded === b.isIncluded &&
    a.price === b.price &&
    a.salesPrice === b.salesPrice &&
    a.calcCode === b.calcCode)

const hasChanges = (editing: Editing): boolean => {
  const { draft, original } = editing
  return !(
    draft === original ||
    (draft.name === original.name &&
      draft.carrierTypeNumber === original.carrierTypeNumber &&
      draft.lines.length === original.lines.length &&
      draft.lines.every((line, index) => sameLine(line, original.lines[index])))
  )
}

const lineErrorKey = (key: string): string => `line:${key}`

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: die Bezeichnung des Schemas,
 * je Zeile Sortierung, Bezeichnung und die beiden Preise. Die Längen begrenzen die Eingabefelder.
 */
function checkDraft(draft: Draft): FieldErrors {
  const errors: FieldErrors = {}
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte eine Bezeichnung eingeben.'
  }
  for (const line of draft.lines) {
    if (parseSortOrder(line.sortOrder) === null) {
      errors[lineErrorKey(line.key)] = `Sortierung: bitte eine ganze Zahl von 0 bis ${calculationTemplateLimits.sortOrder} eingeben.`
    } else if (line.description.trim() === '') {
      errors[lineErrorKey(line.key)] = 'Bitte eine Bezeichnung eingeben.'
    } else if (parsePrice(line.price) === null) {
      errors[lineErrorKey(line.key)] = 'Preis: bitte eine Zahl mit höchstens vier Nachkommastellen eingeben.'
    } else if (parsePrice(line.salesPrice) === null) {
      errors[lineErrorKey(line.key)] = 'Preis VK: bitte eine Zahl mit höchstens vier Nachkommastellen eingeben.'
    }
  }
  return errors
}

/** Inhalt der Maske, wie ihn die API erwartet. Vorher `checkDraft` aufrufen. */
function toInput(draft: Draft): CalculationTemplateInput {
  return {
    name: draft.name.trim(),
    carrierTypeNumber: Number(draft.carrierTypeNumber) || 0,
    lines: draft.lines.map((line) => ({
      id: line.id,
      sortOrder: parseSortOrder(line.sortOrder) ?? 0,
      description: line.description.trim(),
      isServiceItem: line.isServiceItem,
      isSalesItem: line.isSalesItem,
      isIncluded: line.isIncluded,
      price: parsePrice(line.price) ?? 0,
      salesPrice: parsePrice(line.salesPrice) ?? 0,
      calcCode: line.calcCode.trim(),
    })),
  }
}

/** Reihenfolge der Liste wie in der API: nach Bezeichnung, dann nach Verkehrsträger. */
const byOrder = (a: CalculationTemplate, b: CalculationTemplate): number =>
  a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'accent' }) || a.carrierTypeNumber - b.carrierTypeNumber || a.id.localeCompare(b.id)

/** Beschriftung eines Verkehrsträgers; ohne passenden Wert die Nummer selbst. */
function carrierLabel(values: readonly TypeValueItem[], number: number): string {
  if (number === 0) {
    return allCarriersLabel
  }
  const known = values.find((value) => value.number === number)
  return known ? `${known.name}${known.isDeleted ? ' (gelöscht)' : ''}` : `Nr. ${number}`
}

/**
 * Einträge des Auswahlfelds: die nicht gelöschten Verkehrsträger und zusätzlich der gerade
 * gespeicherte, auch wenn er gelöscht oder (noch) nicht geladen ist. So verliert das Formular nie
 * stillschweigend einen gespeicherten Wert.
 */
function carrierOptions(values: readonly TypeValueItem[], current: string): { value: string; label: string }[] {
  const options = values.filter((value) => !value.isDeleted).map((value) => ({ value: String(value.number), label: value.name }))
  if (current !== '0' && current !== '' && !options.some((option) => option.value === current)) {
    options.push({ value: current, label: carrierLabel(values, Number(current)) })
  }
  return options
}

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Das Schema, das geändert wird; `null` für ein neues. */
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

export function CalculationTemplatesPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht sind «Löschen» und das
  // Entfernen gespeicherter Zeilen gesperrt. Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('quotation.calculationtemplates.edit')
  const canRemove = hasPermission('quotation.calculationtemplates.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey,
    queryFn: calculationTemplateApi.list,
  })
  const templates = data ?? noTemplates

  // Verkehrsträger aus der Maske «Typen» (Typ 1240); gespeichert wird die Nummer des Werts.
  const carrierQuery = useQuery({
    queryKey: typeLookupQueryKey(carrierTypeGroupKey, carrierLookupOptions),
    queryFn: () => typesApi.lookup(carrierTypeGroupKey, carrierLookupOptions),
  })
  const carrierTypes = carrierQuery.data ?? noCarrierTypes

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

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

  const confirmDiscard = (): boolean => !isDirty || window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')

  const select = (next: Selection) => {
    if (!confirmDiscard()) {
      return
    }
    setError(null)
    setFieldErrors(noFieldErrors)
    // Auch wenn derselbe Eintrag erneut gewählt wird, sind die Eingaben damit verworfen.
    setEditing(next.kind === 'new' ? startEditing({ kind: 'new' }) : (current) => ({ ...current, draft: current.original }))
    setSelection(next)
  }

  /**
   * «Schema kopieren» (Original: Schaltfläche mit der Aktion «ExtendedCopy»): Das gewählte Schema
   * wird mit seinen Zeilen als neues, noch nicht gespeichertes Schema in das Formular gelegt.
   */
  const copyTemplate = () => {
    if (selected.kind !== 'template' || !canEdit || !confirmDiscard()) {
      return
    }
    const source = draftOf(selected.template)
    const name = `${source.name} (Kopie)`.slice(0, calculationTemplateLimits.name)
    const copy: Draft = { ...source, name, lines: source.lines.map((line) => ({ ...line, key: newLineKey(), id: null })) }
    setError(null)
    setFieldErrors(noFieldErrors)
    setEditing({ key: 'new', version: 0, original: emptyDraft(), draft: copy })
    setSelection({ kind: 'new' })
  }

  const save = useMutation({
    mutationFn: ({ id, version, draft: values }: SaveJob): Promise<CalculationTemplate> => {
      const input = toInput(values)
      return id === null ? calculationTemplateApi.create(input) : calculationTemplateApi.update(id, version, input)
    },
    onSuccess: (template) => {
      queryClient.setQueryData<CalculationTemplate[]>(queryKey, (list = []) => [...list.filter((entry) => entry.id !== template.id), template].sort(byOrder))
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
      await calculationTemplateApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<CalculationTemplate[]>(queryKey, (list = []) => list.filter((entry) => entry.id !== id))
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
  const canDelete = selected.kind === 'template' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Schema gewählt oder neu ist.
    if (!canSave) {
      return
    }
    const errors = checkDraft(editing.draft)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld oder über den Zeilen.
      setError(null)
      if (firstInvalid === 'Name') {
        document.getElementById('calculation-template-name')?.focus()
      }
      return
    }
    startSave({
      id: selected.kind === 'template' ? selected.template.id : null,
      version: editing.version,
      draft: editing.draft,
    })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'template' || !canDelete) {
      return
    }
    const label = selected.template.name || '(ohne Bezeichnung)'
    const count = selected.template.lines.length
    const linesNote = count === 0 ? '' : count === 1 ? ' Seine Zeile wird mitgelöscht.' : ` Seine ${count} Zeilen werden mitgelöscht.`
    if (window.confirm(`Soll das Kalkulationsschema «${label}» gelöscht werden?${linesNote} Bestehende Offerten behalten ihre Kalkulation.`)) {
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
      // Ein neues, noch nicht gespeichertes Schema besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetch()
    void carrierQuery.refetch()
  }

  const onRefresh = () => {
    if (confirmDiscard()) {
      reload()
    }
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

  const setField = (key: 'name' | 'carrierTypeNumber', value: string) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, [key]: value } }))
    clearFieldError(key === 'name' ? 'Name' : 'CarrierTypeNumber')
  }

  const changeLine = (key: string, change: Partial<LineDraft>) => {
    setEditing((current) => ({
      ...current,
      draft: { ...current.draft, lines: current.draft.lines.map((line) => (line.key === key ? { ...line, ...change } : line)) },
    }))
    clearFieldError(lineErrorKey(key))
  }

  /** Neue Zeile mit der nächsten freien Sortierung (im Original: Anzahl der Zeilen + 1). */
  const addLine = () => {
    if (locked) {
      return
    }
    const highest = draft.lines.reduce((value, line) => Math.max(value, parseSortOrder(line.sortOrder) ?? 0), 0)
    const added: LineDraft = {
      key: newLineKey(),
      id: null,
      sortOrder: String(Math.min(calculationTemplateLimits.sortOrder, highest + 1)),
      description: '',
      isServiceItem: false,
      isSalesItem: false,
      isIncluded: true,
      price: formatPrice(0),
      salesPrice: formatPrice(0),
      calcCode: '',
    }
    setEditing((current) => ({ ...current, draft: { ...current.draft, lines: [...current.draft.lines, added] } }))
  }

  const removeLine = (key: string) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, lines: current.draft.lines.filter((line) => line.key !== key) } }))
    clearFieldError(lineErrorKey(key))
  }

  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(`Data.${property}`)
  const lineMessages = draft.lines.flatMap((line, index) => {
    const message = fieldErrors[lineErrorKey(line.key)]
    return message === undefined ? [] : [{ key: line.key, text: `Zeile ${index + 1}: ${message}` }]
  })

  const title =
    selected.kind === 'new' ? 'Neues Kalkulationsschema'
    : selected.kind === 'template' ? selected.template.name || '(ohne Bezeichnung)'
    : 'Kein Kalkulationsschema gewählt'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Kalkulationsschema</ScreenTitle>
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

      <Split>
        {/* Links: die Schemas (Original: Liste unter «Kalkulationsschema»). */}
        <SidePane scroll className="w-96">
          <Table singleLine>
            <TableHead>
              <tr>
                <Th>Bezeichnung</Th>
                <Th className="w-32">Verkehrsträger</Th>
              </tr>
            </TableHead>
            <tbody>
              {templates.map((template) => {
                const isSelected = selected.kind === 'template' && selected.template.id === template.id
                return (
                  <Tr key={template.id} selected={isSelected}>
                    <Td flush>
                      {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                      <CellButton selected={isSelected} onClick={() => select({ kind: 'template', id: template.id })}>
                        {template.name || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}
                      </CellButton>
                    </Td>
                    <Td muted>{carrierLabel(carrierTypes, template.carrierTypeNumber)}</Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {isLoading && <ListMessage loading>Lädt …</ListMessage>}
          {!isLoading && !loadError && templates.length === 0 && <ListMessage>Noch kein Kalkulationsschema erfasst.</ListMessage>}
        </SidePane>

        {/* Rechts: das gewählte Schema mit seinen Zeilen. */}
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
              <Label htmlFor="calculation-template-carrier">Verkehrsträger</Label>
              <Field error={fieldError('CarrierTypeNumber') ?? (carrierQuery.error ? 'Die Verkehrsträger konnten nicht geladen werden.' : undefined)}>
                <Select
                  id="calculation-template-carrier"
                  className="max-w-md"
                  disabled={locked}
                  value={draft.carrierTypeNumber}
                  onChange={(event) => setField('carrierTypeNumber', event.target.value)}
                >
                  <option value="0">{allCarriersLabel}</option>
                  {carrierOptions(carrierTypes, draft.carrierTypeNumber).map((option) => (
                    <option key={option.value} value={option.value}>
                      {option.label}
                    </option>
                  ))}
                </Select>
              </Field>
              <Label htmlFor="calculation-template-name" required>
                Bezeichnung
              </Label>
              <Field error={fieldError('Name')}>
                <TextInput
                  id="calculation-template-name"
                  maxLength={calculationTemplateLimits.name}
                  disabled={locked}
                  aria-required="true"
                  aria-invalid={fieldError('Name') !== undefined}
                  value={draft.name}
                  onChange={(event) => setField('name', event.target.value)}
                />
              </Field>
              <span />
              <div>
                <Button
                  size="sm"
                  icon="copy"
                  onClick={copyTemplate}
                  disabled={selected.kind !== 'template' || busy || !canEdit}
                  title="Legt das gewählte Schema mit seinen Zeilen als neues Schema an."
                >
                  Schema kopieren
                </Button>
              </div>
            </FormGrid>
          </Panel>

          <div className="flex min-h-0 flex-1 flex-col">
            <Bar>
              <PaneTitle level={3} className="mb-0 mr-auto">
                Details
              </PaneTitle>
              <Button size="sm" icon="plus" onClick={addLine} disabled={locked}>
                Zeile hinzufügen
              </Button>
            </Bar>
            {lineMessages.length > 0 && (
              <Banner tone="error" role="alert">
                <ul className="text-xs">
                  {lineMessages.map((message) => (
                    <li key={message.key}>{message.text}</li>
                  ))}
                </ul>
              </Banner>
            )}
            <ScrollArea>
              <Table dense>
                <TableHead>
                  <tr>
                    <Th className="w-20">Sortierung</Th>
                    <Th>Bezeichnung</Th>
                    <Th className="w-24 text-center" title="Die Offerte holt den Betrag aus ihren Positionen «Dienstleistung».">
                      Dienstleistung
                    </Th>
                    <Th className="w-20 text-center" title="Die Offerte holt den Betrag aus ihren Positionen «Verkauf».">
                      Verkauf
                    </Th>
                    <Th className="w-20 text-center" title="Die Zeile zählt zum Total der Kalkulation (im Original «Optionen»).">
                      Inkludiert
                    </Th>
                    <Th className="w-28" numeric>Preis</Th>
                    <Th className="w-28" numeric>Preis VK</Th>
                    <Th className="w-14" title="Ist das Kennzeichen gesetzt, sind die Preise der Zeile in der Offerte gesperrt.">
                      Calc
                    </Th>
                    <Th className="w-24" />
                  </tr>
                </TableHead>
                <tbody>
                  {draft.lines.map((line, index) => {
                    const invalid = fieldErrors[lineErrorKey(line.key)] !== undefined
                    const label = `Zeile ${index + 1}`
                    // Eine gespeicherte Zeile wird beim Speichern gelöscht; dafür verlangt die API das Löschrecht.
                    const canRemoveLine = !locked && (line.id === null || canRemove)
                    return (
                      <Tr key={line.key} plain tone={invalid ? 'invalid' : undefined}>
                        <Td>
                          <TextInput
                            className="tabular-nums"
                            inputMode="numeric"
                            maxLength={3}
                            disabled={locked}
                            aria-label={`${label}: Sortierung`}
                            value={line.sortOrder}
                            onChange={(event) => changeLine(line.key, { sortOrder: event.target.value })}
                          />
                        </Td>
                        <Td>
                          <TextInput
                            maxLength={calculationTemplateLimits.description}
                            disabled={locked}
                            aria-label={`${label}: Bezeichnung`}
                            value={line.description}
                            onChange={(event) => changeLine(line.key, { description: event.target.value })}
                          />
                        </Td>
                        <Td className="text-center">
                          <Checkbox
                            disabled={locked}
                            aria-label={`${label}: Dienstleistung`}
                            checked={line.isServiceItem}
                            onChange={(checked) => changeLine(line.key, { isServiceItem: checked })}
                          />
                        </Td>
                        <Td className="text-center">
                          <Checkbox
                            disabled={locked}
                            aria-label={`${label}: Verkauf`}
                            checked={line.isSalesItem}
                            onChange={(checked) => changeLine(line.key, { isSalesItem: checked })}
                          />
                        </Td>
                        <Td className="text-center">
                          <Checkbox
                            disabled={locked}
                            aria-label={`${label}: Inkludiert`}
                            checked={line.isIncluded}
                            onChange={(checked) => changeLine(line.key, { isIncluded: checked })}
                          />
                        </Td>
                        <Td>
                          <NumberInput
                            inputMode="decimal"
                            maxLength={20}
                            disabled={locked}
                            aria-label={`${label}: Preis`}
                            value={line.price}
                            onChange={(event) => changeLine(line.key, { price: event.target.value })}
                          />
                        </Td>
                        <Td>
                          <NumberInput
                            inputMode="decimal"
                            maxLength={20}
                            disabled={locked}
                            aria-label={`${label}: Preis VK`}
                            value={line.salesPrice}
                            onChange={(event) => changeLine(line.key, { salesPrice: event.target.value })}
                          />
                        </Td>
                        <Td>
                          <TextInput
                            maxLength={calculationTemplateLimits.calcCode}
                            disabled={locked}
                            aria-label={`${label}: Calc`}
                            value={line.calcCode}
                            onChange={(event) => changeLine(line.key, { calcCode: event.target.value })}
                          />
                        </Td>
                        <Td className="whitespace-nowrap">
                          <Button
                            size="sm"
                            onClick={() => removeLine(line.key)}
                            disabled={!canRemoveLine}
                            title={line.id !== null && !canRemove ? 'Dafür fehlt das Löschrecht.' : undefined}
                          >
                            Entfernen
                          </Button>
                          {line.id === null && (
                            <Badge tone="warning" className="ml-2">
                              neu
                            </Badge>
                          )}
                        </Td>
                      </Tr>
                    )
                  })}
                </tbody>
              </Table>
              {isEditing && draft.lines.length === 0 && <ListMessage dense>Noch keine Zeile erfasst.</ListMessage>}
            </ScrollArea>
            <Bar position="bottom">
              <p className="text-xs text-ink-subtle">
                Die Offerte legt aus dem Schema zuerst die inkludierten Zeilen an, dann «Profit» und «Total», dann die übrigen Zeilen. Preise in
                Firmenwährung mit höchstens vier Nachkommastellen.
              </p>
            </Bar>
          </div>
          {/* Enter in einem einzeiligen Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
          <button type="submit" hidden disabled={!canSave} />
        </MainPane>
      </Split>
    </Screen>
  )
}
