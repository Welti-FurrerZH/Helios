import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  CellButton,
  Field,
  FormGrid,
  Label,
  ListMessage,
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
import { type DepartmentOption, departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { type TypeValueItem, typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import {
  type CustomerGroup,
  type CustomerGroupInput,
  customerGroupApi,
  customerGroupLimits,
  customerGroupsQueryKey,
  customerGroupTypeKey,
} from './customerGroupApi'

// Maske «Kundengruppe» (Original: Context «CustomerGroup»).
// Oben das Formular der gewählten Gruppe (Name, Typ, Priorität, Bereich), darunter die Liste aller
// Gruppen, wie im Original. Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S).
//
// Typ: Im Original ist das Feld gesperrt und seine Auswahl leer (die Maske lädt eine Typ-Gruppe 1,
// die es nicht gibt). Solange nicht feststeht, welcher Typ der Maske «Typen» gemeint ist
// (`customerGroupTypeKey`), zeigt die Maske die gespeicherte Nummer nur an und lässt sie unverändert.
// Bereich: aus der Maske «Bereich»; gespeichert wird seine Id.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'group'; id: string }

/**
 * Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. Fehlt der Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt nichts als gewählt. Damit kann nirgends
 * auf einen Datensatz zugegriffen werden, den es nicht mehr gibt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'group'; group: CustomerGroup }

interface Draft {
  name: string
  typeNumber: number
  grade: string
  /** Id des Bereichs; leer = kein Bereich. */
  departmentId: string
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

const noGroups: CustomerGroup[] = []
const noTypes: TypeValueItem[] = []
const noDepartments: DepartmentOption[] = []
const noFieldErrors: FieldErrors = {}

/** Auch gelöschte Werte, damit die Nummer in einer bestehenden Gruppe beschriftet werden kann. */
const typeLookupOptions = { includeDeleted: true } as const

/** Auch gelöschte Bereiche, damit der Verweis einer bestehenden Gruppe beschriftet werden kann. */
const departmentOptionsParams = { includeDeleted: true } as const
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', departmentOptionsParams] as const

const emptyDraft = (): Draft => ({ name: '', typeNumber: 0, grade: '', departmentId: '' })

const draftOf = (group: CustomerGroup): Draft => ({
  name: group.name,
  typeNumber: group.typeNumber,
  grade: group.grade,
  departmentId: group.departmentId ?? '',
})

function resolve(selection: Selection, groups: readonly CustomerGroup[]): Selected {
  if (selection.kind !== 'group') {
    return selection
  }
  const group = groups.find((entry) => entry.id === selection.id)
  return group ? { kind: 'group', group } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'group' ? `group:${selected.group.id}` : selected.kind)

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'group' ? selected.group.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft = selected.kind === 'group' ? draftOf(selected.group) : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const draftKeys = ['name', 'typeNumber', 'grade', 'departmentId'] as const satisfies readonly (keyof Draft)[]

const hasChanges = (editing: Editing): boolean => draftKeys.some((key) => editing.draft[key] !== editing.original[key])

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Der Name ist Pflicht. Die Längen
 * begrenzen die Eingabefelder; alle übrigen Regeln (eindeutiger Name) prüft die API.
 */
function checkDraft(draft: Draft): FieldErrors {
  const errors: FieldErrors = {}
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte einen Namen eingeben.'
  }
  return errors
}

/** Feldname der API zu einem Feld des Formulars. */
const propertyOf: Record<keyof Draft, string> = {
  name: 'Name',
  typeNumber: 'TypeNumber',
  grade: 'Grade',
  departmentId: 'DepartmentId',
}

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = {
  Name: 'custgrp-name',
  TypeNumber: 'custgrp-type',
  Grade: 'custgrp-grade',
  DepartmentId: 'custgrp-department',
}

/** Vergleich der Priorität wie in der API: als Text, ohne Rücksicht auf Gross- und Kleinschreibung. */
function compareGrade(a: string, b: string): number {
  const left = a.toUpperCase()
  const right = b.toUpperCase()
  return left < right ? -1 : left > right ? 1 : 0
}

/** Reihenfolge der Liste wie in der API: nach Priorität (als Text), dann Name. */
const inListOrder = (a: CustomerGroup, b: CustomerGroup): number =>
  compareGrade(a.grade, b.grade) || a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'accent' })

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Die Gruppe, die geändert wird; `null` für eine neue. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: CustomerGroupInput
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

export function CustomerGroupsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('customer.groups.edit')
  const canRemove = hasPermission('customer.groups.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: customerGroupsQueryKey,
    queryFn: customerGroupApi.list,
  })
  const groups = data ?? noGroups

  // Bereiche aus der Maske «Bereich»; verlangt nur eine Anmeldung.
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

  /** Beschriftung eines Bereichs; ein Verweis ohne Bereich in der Maske «Bereich» bleibt als solcher sichtbar. */
  const departmentLabel = (departmentId: string | null): string => {
    if (departmentId === null || departmentId === '') {
      return ''
    }
    const department = departmentsById.get(departmentId)
    if (!department) {
      return departmentData === undefined ? '…' : '(unbekannter Bereich)'
    }
    return department.isDeleted ? `${department.name} (gelöscht)` : department.name
  }

  // Werte des Typs aus der Maske «Typen» – nur wenn feststeht, welcher Typ gemeint ist.
  const typeKey = customerGroupTypeKey
  const {
    data: typeData,
    error: typeError,
    refetch: refetchTypes,
  } = useQuery({
    queryKey: typeLookupQueryKey(typeKey ?? 0, typeLookupOptions),
    queryFn: () => typesApi.lookup(typeKey ?? 0, typeLookupOptions),
    enabled: typeKey !== null,
  })
  const types = typeData ?? noTypes
  const typesByNumber = useMemo(() => new Map(types.map((type) => [type.number, type])), [types])

  /** Beschriftung einer Typnummer; eine Nummer ohne Wert in der Maske «Typen» bleibt als Nummer sichtbar. */
  const typeLabel = (typeNumber: number): string => {
    if (typeNumber === 0) {
      return ''
    }
    const type = typesByNumber.get(typeNumber)
    if (!type) {
      return `Typ ${typeNumber}`
    }
    return type.isDeleted ? `${type.name} (gelöscht)` : type.name
  }

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, groups), [selection, groups])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'group' && selected.kind === 'none'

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

  /** Die Auswahllisten anderer Masken beruhen auf denselben Gruppen und gelten nach einer Änderung als veraltet. */
  const invalidateOptions = () => void queryClient.invalidateQueries({ queryKey: [...customerGroupsQueryKey, 'options'] })

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob): Promise<CustomerGroup> =>
      id === null ? customerGroupApi.create(input) : customerGroupApi.update(id, version, input),
    onSuccess: (group) => {
      queryClient.setQueryData<CustomerGroup[]>(customerGroupsQueryKey, (list = []) =>
        [...list.filter((entry) => entry.id !== group.id), group].sort(inListOrder),
      )
      invalidateOptions()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'group', id: group.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'group', group }))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await customerGroupApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<CustomerGroup[]>(customerGroupsQueryKey, (list = []) => list.filter((entry) => entry.id !== id))
      invalidateOptions()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'group' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass eine Gruppe gewählt oder neu ist.
    if (!canSave) {
      return
    }
    const values = editing.draft
    const errors = checkDraft(values)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
      return
    }
    startSave({
      id: selected.kind === 'group' ? selected.group.id : null,
      version: editing.version,
      input: {
        name: values.name.trim(),
        typeNumber: values.typeNumber,
        grade: values.grade.trim(),
        departmentId: values.departmentId === '' ? null : values.departmentId,
      },
    })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'group' || !canDelete) {
      return
    }
    const label = selected.group.name || '(ohne Namen)'
    if (window.confirm(`Soll die Kundengruppe «${label}» gelöscht werden?`)) {
      remove.mutate({ id: selected.group.id, version: editing.version })
    }
  }

  /**
   * Lädt den aktuellen Stand und verwirft die Eingaben. Die Eingaben werden zuerst verworfen; ein
   * Formular ohne Änderungen übernimmt den neu geladenen Stand von selbst (siehe oben). Nach dem
   * Laden muss darum nichts mehr gesetzt werden – und nichts kann dabei veraltet sein.
   */
  const reload = () => {
    setError(null)
    setFieldErrors(noFieldErrors)
    discardChanges()
    if (selection.kind === 'new') {
      // Eine neue, noch nicht gespeicherte Gruppe besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetch()
    void refetchDepartments()
    if (typeKey !== null) {
      void refetchTypes()
    }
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

  // Auswahl des Bereichs: die aktiven Bereiche. Verweist die Gruppe auf einen Bereich, den es dort
  // nicht (mehr) gibt, bleibt er als eigener Eintrag wählbar – sonst ginge er beim Speichern still verloren.
  const activeDepartments = departments.filter((department) => !department.isDeleted)
  const draftDepartmentListed = draft.departmentId === '' || activeDepartments.some((department) => department.id === draft.departmentId)

  // Dasselbe für den Typ, sobald er wählbar ist.
  const activeTypes = types.filter((type) => !type.isDeleted)
  const draftTypeListed = draft.typeNumber === 0 || activeTypes.some((type) => type.number === draft.typeNumber)

  const title =
    selected.kind === 'new' ? 'Neue Kundengruppe'
    : selected.kind === 'group' ? selected.group.name || '(ohne Namen)'
    : 'Keine Kundengruppe gewählt'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Kundengruppe</ScreenTitle>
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
          {error?.isConflict && !outdated && selected.kind === 'group' && (
            <BannerAction onClick={reload}>
              Aktuellen Stand laden (Eingaben verwerfen)
            </BannerAction>
          )}
        </Banner>
      )}

      {departmentError && (
        <Banner tone="warning" role="alert" action={<BannerAction onClick={() => void refetchDepartments()}>Erneut laden</BannerAction>}>
          <p>
            <span className="font-medium">Die Bereiche konnten nicht geladen werden.</span> Die Auswahl des Bereichs ist unvollständig.
          </p>
        </Banner>
      )}

      {typeError && (
        <Banner tone="warning" role="alert" action={<BannerAction onClick={() => void refetchTypes()}>Erneut laden</BannerAction>}>
          <p>
            <span className="font-medium">Die Typen der Kundengruppen konnten nicht geladen werden.</span> Typen erscheinen als Nummer; die Auswahl ist
            unvollständig.
          </p>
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
        <FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit} className="max-w-3xl">
          <Label htmlFor="custgrp-name" required>Name</Label>
          <Field error={fieldError('Name')}>
            <TextInput
              id="custgrp-name"
              maxLength={customerGroupLimits.name}
              aria-required="true"
              aria-invalid={fieldError('Name') !== undefined}
              value={draft.name}
              onChange={(event) => set('name', event.target.value)}
            />
          </Field>
          <Label htmlFor="custgrp-type">Typ</Label>
          <Field error={fieldError('TypeNumber')}>
            {typeKey === null ? (
              // Welcher Typ gemeint ist, steht nicht fest: Die gespeicherte Nummer wird nur angezeigt.
              <TextInput
                id="custgrp-type"
                className="max-w-64"
                readOnly
                tabIndex={-1}
                title="Der Typ ist wie im Original nicht wählbar; die gespeicherte Nummer bleibt erhalten."
                value={draft.typeNumber === 0 ? '(kein Typ)' : `Typ ${draft.typeNumber}`}
              />
            ) : (
              <Select
                id="custgrp-type"
                className="max-w-64"
                value={draft.typeNumber}
                onChange={(event) => set('typeNumber', Number(event.target.value))}
              >
                <option value={0}>(kein Typ)</option>
                {!draftTypeListed && <option value={draft.typeNumber}>{typeLabel(draft.typeNumber)}</option>}
                {activeTypes.map((type) => (
                  <option key={type.id} value={type.number}>
                    {type.name}
                  </option>
                ))}
              </Select>
            )}
          </Field>
          <Label htmlFor="custgrp-grade">Priorität</Label>
          <Field error={fieldError('Grade')}>
            <TextInput
              id="custgrp-grade"
              className="max-w-24"
              maxLength={customerGroupLimits.grade}
              aria-invalid={fieldError('Grade') !== undefined}
              value={draft.grade}
              onChange={(event) => set('grade', event.target.value)}
            />
          </Field>
          <Label htmlFor="custgrp-department">Bereich</Label>
          <Field error={fieldError('DepartmentId')}>
            <Select
              id="custgrp-department"
              className="max-w-md"
              value={draft.departmentId}
              onChange={(event) => set('departmentId', event.target.value)}
            >
              <option value="">(kein Bereich)</option>
              {!draftDepartmentListed && <option value={draft.departmentId}>{departmentLabel(draft.departmentId)}</option>}
              {activeDepartments.map((department) => (
                <option key={department.id} value={department.id}>
                  {department.name}
                </option>
              ))}
            </Select>
          </Field>
        </FormGrid>
        {/* Enter in einem Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
        <button type="submit" hidden disabled={!canSave} />
      </Panel>

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th>Name</Th>
              <Th className="w-28">Priorität</Th>
              <Th className="w-40">Typ</Th>
              <Th className="w-80">Bereich</Th>
            </tr>
          </TableHead>
          <tbody>
            {groups.map((group) => {
              const isSelected = selected.kind === 'group' && selected.group.id === group.id
              return (
                <Tr key={group.id} selected={isSelected}>
                  <Td flush>
                    {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                    <CellButton selected={isSelected} onClick={() => select({ kind: 'group', id: group.id })}>
                      {group.name || <span className="text-ink-subtle">(ohne Namen)</span>}
                    </CellButton>
                  </Td>
                  <Td>{group.grade}</Td>
                  <Td>{typeLabel(group.typeNumber)}</Td>
                  <Td>{departmentLabel(group.departmentId)}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && !loadError && groups.length === 0 && <ListMessage>Noch keine Kundengruppe erfasst.</ListMessage>}
      </ScrollArea>
    </Screen>
  )
}
