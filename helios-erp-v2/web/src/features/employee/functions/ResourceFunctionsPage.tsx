import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  CellButton,
  Checkbox,
  Field,
  FieldHint,
  FormGrid,
  Label,
  ListMessage,
  NumberInput,
  Panel,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
  Select,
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
  type ResourceFunction,
  type ResourceFunctionInput,
  resourceFunctionApi,
  resourceFunctionKinds,
  resourceFunctionLimits,
  resourceFunctionOptionsQueryPrefix,
  resourceFunctionSubstituteRules,
  resourceFunctionsQueryKey,
  resourceFunctionTypeGroups,
} from './resourceFunctionApi'

// Maske «Funktion» (Stammdaten › Ressource; Original: Context «ResourceFunction»).
// Oben das Formular der gewählten Funktion, darunter die Liste aller Funktionen, wie im Original.
// Art («Auswahl») und Spezifikation kommen aus der Typenverwaltung (Typen 1051 und 1056); gespeichert
// wird ihre Nummer. Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S).
// Aktiv: wie im Original nur für Administratoren änderbar; für alle anderen ist das Feld gesperrt,
// eine neue Funktion legen sie aktiv an.

/** Berechtigung, die das Kennzeichen «Administrator» verleiht (wie in der Systemverwaltung). */
const administratorPermission = 'system.administrator'

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'function'; id: string }

/**
 * Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. Fehlt der Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt nichts als gewählt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'function'; record: ResourceFunction }

/** Eingaben des Formulars. Auswahlfelder und Zahlen stehen als Text, wie die Eingabefelder sie führen. */
interface Draft {
  name: string
  description: string
  /** Nummer der Art als Text; leer, solange keine gewählt ist. */
  kind: string
  /** Nummer der Spezifikation als Text; leer ohne Spezifikation. */
  specification: string
  sortOrder: string
  isActive: boolean
  /** Id der Ersatzfunktion; leer ohne. */
  substituteFunctionId: string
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

const noFunctions: ResourceFunction[] = []
const noTypeValues: TypeValueItem[] = []
const noFieldErrors: FieldErrors = {}

const emptyDraft = (): Draft => ({
  name: '',
  description: '',
  kind: '',
  specification: '',
  sortOrder: '0',
  isActive: true,
  substituteFunctionId: '',
})

const draftOf = (record: ResourceFunction): Draft => ({
  name: record.name,
  description: record.description,
  // 0 (keine Art) gibt es nur bei übernommenen Altdaten; das Feld bleibt dann leer und muss gewählt werden.
  kind: record.kind > 0 ? String(record.kind) : '',
  specification: record.specification === null ? '' : String(record.specification),
  sortOrder: String(record.sortOrder),
  isActive: record.isActive,
  substituteFunctionId: record.substituteFunctionId ?? '',
})

function resolve(selection: Selection, functions: readonly ResourceFunction[]): Selected {
  if (selection.kind !== 'function') {
    return selection
  }
  const record = functions.find((entry) => entry.id === selection.id)
  return record ? { kind: 'function', record } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'function' ? `function:${selected.record.id}` : selected.kind)

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'function' ? selected.record.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft = selected.kind === 'function' ? draftOf(selected.record) : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const draftKeys = ['name', 'description', 'kind', 'specification', 'sortOrder', 'isActive', 'substituteFunctionId'] as const

const hasChanges = (editing: Editing): boolean => draftKeys.some((key) => editing.draft[key] !== editing.original[key])

const wholeNumber = /^\d+$/

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Name und Art sind Pflicht, die
 * Sortierung ist eine ganze Zahl. Alle übrigen Regeln (eindeutiger Name je Art, gültige
 * Ersatzfunktion) prüft die API.
 */
function checkDraft(draft: Draft): FieldErrors {
  const errors: FieldErrors = {}
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte einen Namen eingeben.'
  }
  if (draft.kind === '') {
    errors.Kind = 'Bitte eine Auswahl (Art der Funktion) treffen.'
  }
  const sortOrder = draft.sortOrder.trim()
  if (!wholeNumber.test(sortOrder) || Number(sortOrder) > resourceFunctionLimits.sortOrderMax) {
    errors.SortOrder = `Bitte eine ganze Zahl von 0 bis ${resourceFunctionLimits.sortOrderMax} eingeben.`
  }
  return errors
}

/** Die geprüften Eingaben in der Form, die die API erwartet. */
const inputOf = (draft: Draft): ResourceFunctionInput => ({
  name: draft.name.trim(),
  description: draft.description.trim(),
  kind: Number(draft.kind),
  specification: draft.specification === '' ? null : Number(draft.specification),
  sortOrder: Number(draft.sortOrder.trim()),
  isActive: draft.isActive,
  substituteFunctionId: draft.substituteFunctionId === '' ? null : draft.substituteFunctionId,
})

/** Feldname der API zu einem Feld des Formulars. */
const propertyOf: Record<keyof Draft, string> = {
  name: 'Name',
  description: 'Description',
  kind: 'Kind',
  specification: 'Specification',
  sortOrder: 'SortOrder',
  isActive: 'IsActive',
  substituteFunctionId: 'SubstituteFunctionId',
}

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = { Name: 'resfn-name', Kind: 'resfn-kind', SortOrder: 'resfn-sort' }

/** Reihenfolge der Liste wie in der API: nach Art, dann Sortierung, dann Name. */
const inDisplayOrder = (a: ResourceFunction, b: ResourceFunction): number =>
  a.kind - b.kind || a.sortOrder - b.sortOrder || a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'accent' }) || a.id.localeCompare(b.id)

/** Beschriftung einer Nummer aus der Typenverwaltung; ohne passenden Wert die Nummer selbst. */
function typeLabel(values: readonly TypeValueItem[], number: number | null): string {
  if (number === null || number === 0) {
    return ''
  }
  return values.find((value) => value.number === number)?.name ?? `Nr. ${number}`
}

/**
 * Einträge eines Auswahlfelds aus der Typenverwaltung: die nicht gelöschten Werte und zusätzlich der
 * gerade gespeicherte, auch wenn er gelöscht oder (noch) nicht geladen ist. So verliert das Formular
 * nie stillschweigend einen gespeicherten Wert.
 */
function typeOptions(values: readonly TypeValueItem[], current: string): { value: string; label: string }[] {
  const options = values.filter((value) => !value.isDeleted).map((value) => ({ value: String(value.number), label: value.name }))
  if (current !== '' && !options.some((option) => option.value === current)) {
    const known = values.find((value) => String(value.number) === current)
    options.push({ value: current, label: known ? `${known.name} (gelöscht)` : `Nr. ${current}` })
  }
  return options
}

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Die Funktion, die geändert wird; `null` für eine neue. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: ResourceFunctionInput
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const substituteRules: readonly string[] = resourceFunctionSubstituteRules

export function ResourceFunctionsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('employee.functions.edit')
  const canRemove = hasPermission('employee.functions.delete')
  // «Aktiv» schaltet wie im Original nur ein Administrator; die API lehnt es von anderen ab.
  const isAdministrator = hasPermission(administratorPermission)
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: resourceFunctionsQueryKey,
    queryFn: resourceFunctionApi.list,
  })
  const functions = data ?? noFunctions

  // Texte zu Art und Spezifikation. Gelöschte Werte werden mitgelesen, damit eine alte Nummer
  // in Liste und Formular beschriftet bleibt.
  const kindLookup = { order: 'Number', includeDeleted: true } as const
  const kindQuery = useQuery({
    queryKey: typeLookupQueryKey(resourceFunctionTypeGroups.kind, kindLookup),
    queryFn: () => typesApi.lookup(resourceFunctionTypeGroups.kind, kindLookup),
  })
  const specificationQuery = useQuery({
    queryKey: typeLookupQueryKey(resourceFunctionTypeGroups.specification, kindLookup),
    queryFn: () => typesApi.lookup(resourceFunctionTypeGroups.specification, kindLookup),
  })
  const kinds = kindQuery.data ?? noTypeValues
  const specifications = specificationQuery.data ?? noTypeValues
  const typesFailed = kindQuery.isError || specificationQuery.isError

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, functions), [selection, functions])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'function' && selected.kind === 'none'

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

  const nameOf = useMemo(() => new Map(functions.map((entry) => [entry.id, entry.name || '(ohne Namen)'])), [functions])

  // Ersatzfunktion: wie im Original nur Funktionen der Art «Funktion», ohne die Funktion selbst.
  // Eine gespeicherte Ersatzfunktion bleibt wählbar, auch wenn sie dem nicht (mehr) entspricht.
  const selectedId = selected.kind === 'function' ? selected.record.id : null
  const substituteOptions = useMemo(() => {
    const options = functions
      .filter((entry) => entry.kind === resourceFunctionKinds.function && entry.id !== selectedId)
      .map((entry) => ({ value: entry.id, label: entry.isActive ? entry.name : `${entry.name} (nicht aktiv)` }))
    const current = draft.substituteFunctionId
    if (current !== '' && !options.some((option) => option.value === current)) {
      options.push({ value: current, label: nameOf.get(current) ?? '(nicht mehr vorhanden)' })
    }
    return options
  }, [functions, selectedId, draft.substituteFunctionId, nameOf])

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

  /** Andere Masken lesen die Funktionen als Auswahlliste; nach einer Änderung sind diese Listen veraltet. */
  const invalidateOptions = () => void queryClient.invalidateQueries({ queryKey: resourceFunctionOptionsQueryPrefix })

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob): Promise<ResourceFunction> =>
      id === null ? resourceFunctionApi.create(input) : resourceFunctionApi.update(id, version, input),
    onSuccess: (record) => {
      queryClient.setQueryData<ResourceFunction[]>(resourceFunctionsQueryKey, (list = []) =>
        [...list.filter((entry) => entry.id !== record.id), record].sort(inDisplayOrder),
      )
      invalidateOptions()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'function', id: record.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'function', record }))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await resourceFunctionApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<ResourceFunction[]>(resourceFunctionsQueryKey, (list = []) => list.filter((entry) => entry.id !== id))
      invalidateOptions()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'function' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass eine Funktion gewählt oder neu ist.
    if (!canSave) {
      return
    }
    const errors = checkDraft(editing.draft)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
      return
    }
    startSave({ id: selected.kind === 'function' ? selected.record.id : null, version: editing.version, input: inputOf(editing.draft) })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'function' || !canDelete) {
      return
    }
    const label = selected.record.name || '(ohne Namen)'
    if (window.confirm(`Soll die Funktion «${label}» gelöscht werden?`)) {
      remove.mutate({ id: selected.record.id, version: editing.version })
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
      // Eine neue, noch nicht gespeicherte Funktion besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetch()
    void kindQuery.refetch()
    void specificationQuery.refetch()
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

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, [key]: value } }))
    // Die eigene Meldung zu diesem Feld gilt für die alte Eingabe.
    const property = propertyOf[key]
    if (fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }
  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(property)
  // Die API lehnt eine ungültige Ersatzfunktion mit einer Geschäftsregel ab; die Meldung gehört zu diesem Feld.
  const substituteError =
    fieldError('SubstituteFunctionId') ?? error?.details.find((detail) => detail.rule !== undefined && substituteRules.includes(detail.rule))?.message

  const title =
    selected.kind === 'new' ? 'Neue Funktion'
    : selected.kind === 'function' ? selected.record.name || '(ohne Namen)'
    : 'Keine Funktion gewählt'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Funktion</ScreenTitle>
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
          {error?.isConflict && !outdated && selected.kind === 'function' && (
            <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>
          )}
        </Banner>
      )}

      {typesFailed && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Die Texte zu «Auswahl» und «Spezifikation» konnten nicht geladen werden.</p>
          <p className="text-xs">Gespeicherte Werte erscheinen mit ihrer Nummer. «Aktualisieren» lädt sie erneut.</p>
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

      <Panel
        as="form"
        onSubmit={(event) => {
          event.preventDefault()
          onSave()
        }}
      >
        <PaneTitle>{title}</PaneTitle>
        <FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit} className="max-w-5xl lg:grid-cols-[auto_1fr_auto_1fr]">
          <Label htmlFor="resfn-name" required>
            Funktion
          </Label>
          <Field error={fieldError('Name')}>
            <TextInput
              id="resfn-name"
              maxLength={resourceFunctionLimits.name}
              aria-required="true"
              aria-invalid={fieldError('Name') !== undefined}
              value={draft.name}
              onChange={(event) => set('name', event.target.value)}
            />
          </Field>
          <Label htmlFor="resfn-kind" required>
            Auswahl
          </Label>
          <Field error={fieldError('Kind')}>
            <Select
              id="resfn-kind"
              aria-required="true"
              aria-invalid={fieldError('Kind') !== undefined}
              value={draft.kind}
              onChange={(event) => set('kind', event.target.value)}
            >
              <option value="">(bitte wählen)</option>
              {typeOptions(kinds, draft.kind).map((option) => (
                <option key={option.value} value={option.value}>
                  {option.label}
                </option>
              ))}
            </Select>
          </Field>
          <Label htmlFor="resfn-description">Beschreibung</Label>
          <Field error={fieldError('Description')}>
            <TextInput
              id="resfn-description"
              maxLength={resourceFunctionLimits.description}
              value={draft.description}
              onChange={(event) => set('description', event.target.value)}
            />
          </Field>
          <Label htmlFor="resfn-specification">Spezifikation</Label>
          <Field error={fieldError('Specification')}>
            <Select id="resfn-specification" value={draft.specification} onChange={(event) => set('specification', event.target.value)}>
              <option value="">(keine)</option>
              {typeOptions(specifications, draft.specification).map((option) => (
                <option key={option.value} value={option.value}>
                  {option.label}
                </option>
              ))}
            </Select>
          </Field>
          <Label htmlFor="resfn-sort">Sortierung</Label>
          <Field error={fieldError('SortOrder')}>
            <div className="flex items-center gap-6">
              <NumberInput
                id="resfn-sort"
                className="max-w-24"
                inputMode="numeric"
                maxLength={5}
                aria-invalid={fieldError('SortOrder') !== undefined}
                value={draft.sortOrder}
                onChange={(event) => set('sortOrder', event.target.value)}
              />
              <Checkbox
                className="shrink-0"
                title={isAdministrator ? undefined : '«Aktiv» schaltet nur ein Administrator.'}
                checked={draft.isActive}
                disabled={!isAdministrator}
                onChange={(checked) => set('isActive', checked)}
              >
                Aktiv
                {canEdit && !isAdministrator && <span className="text-xs text-ink-subtle">(nur Administrator)</span>}
              </Checkbox>
            </div>
          </Field>
          <Label htmlFor="resfn-substitute">Ersatzfunktion</Label>
          <Field error={substituteError}>
            <Select
              id="resfn-substitute"
              aria-describedby="resfn-substitute-hint"
              aria-invalid={substituteError !== undefined}
              value={draft.substituteFunctionId}
              onChange={(event) => set('substituteFunctionId', event.target.value)}
            >
              <option value="">(keine)</option>
              {substituteOptions.map((option) => (
                <option key={option.value} value={option.value}>
                  {option.label}
                </option>
              ))}
            </Select>
            <FieldHint id="resfn-substitute-hint">Nur bei Fähigkeiten anwenden: Die Fähigkeit wird als diese Funktion abgerechnet.</FieldHint>
          </Field>
        </FormGrid>
        {/* Enter in einem Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
        <button type="submit" hidden disabled={!canSave} />
      </Panel>

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th>Funktion</Th>
              <Th className="w-36">Auswahl</Th>
              <Th className="w-36">Spezifikation</Th>
              <Th className="w-24" numeric>
                Sortierung
              </Th>
              <Th className="w-16">Aktiv</Th>
              <Th>Beschreibung</Th>
              <Th>Ersatzfunktion</Th>
            </tr>
          </TableHead>
          <tbody>
            {functions.map((record) => {
              const isSelected = selected.kind === 'function' && selected.record.id === record.id
              return (
                <Tr key={record.id} selected={isSelected} muted={!record.isActive}>
                  <Td flush>
                    {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                    <CellButton selected={isSelected} onClick={() => select({ kind: 'function', id: record.id })}>
                      {record.name || <span className="text-ink-subtle">(ohne Namen)</span>}
                    </CellButton>
                  </Td>
                  <Td>{typeLabel(kinds, record.kind)}</Td>
                  <Td>{typeLabel(specifications, record.specification)}</Td>
                  <Td numeric>{record.sortOrder}</Td>
                  <Td>{record.isActive ? 'Ja' : 'Nein'}</Td>
                  <Td>{record.description}</Td>
                  <Td>{record.substituteFunctionId === null ? '' : (nameOf.get(record.substituteFunctionId) ?? '(nicht mehr vorhanden)')}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && !loadError && functions.length === 0 && <ListMessage>Noch keine Funktion erfasst.</ListMessage>}
      </ScrollArea>
    </Screen>
  )
}
