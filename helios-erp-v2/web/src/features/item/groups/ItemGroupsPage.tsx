import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { Banner, BannerAction, CellButton, Checkbox, Field, FormGrid, Label, ListMessage, NumberInput, Panel, PaneTitle, Screen, ScreenTitle, ScrollArea,
  Select, Table, TableHead, Td, TextInput, Th, Toolbar, ToolbarButton, ToolbarSeparator, ToolbarStatus, Tr } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import { type TypeValueItem, typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import { type ItemGroup, type ItemGroupInput, itemGroupApi, itemGroupLimits, itemGroupsQueryKey, itemGroupTypeKey } from './itemGroupApi'

// Maske «Artikelgruppe» (Original: Context «ItemGroup»).
// Oben das Formular der gewählten Gruppe (Typ, Nr., Sortierung, Schalter, Beschreibung), darunter
// die Liste aller Gruppen, wie im Original. Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S).
// Der Typ kommt aus der Maske «Typen» (Artikelgruppentyp, Schlüssel 1078); gespeichert wird seine Nummer.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'group'; id: string }

/**
 * Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. Fehlt der Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt nichts als gewählt. Damit kann nirgends
 * auf einen Datensatz zugegriffen werden, den es nicht mehr gibt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'group'; group: ItemGroup }

interface Draft {
  typeNumber: number
  number: string
  name: string
  /** Als Text, damit auch eine halbfertige Eingabe («-») im Feld stehen bleibt. */
  sortOrder: string
  isOrderable: boolean
  isAccessories: boolean
  isWarehouseRent: boolean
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

const noGroups: ItemGroup[] = []
const noTypes: TypeValueItem[] = []
const noFieldErrors: FieldErrors = {}

/** Auch gelöschte Werte, damit die Nummer in einer bestehenden Gruppe beschriftet werden kann. */
const typeLookupOptions = { includeDeleted: true } as const

const emptyDraft = (): Draft => ({
  typeNumber: 0,
  number: '',
  name: '',
  sortOrder: '0',
  isOrderable: false,
  isAccessories: false,
  isWarehouseRent: false,
})

const draftOf = (group: ItemGroup): Draft => ({
  typeNumber: group.typeNumber,
  number: group.number,
  name: group.name,
  sortOrder: String(group.sortOrder),
  isOrderable: group.isOrderable,
  isAccessories: group.isAccessories,
  isWarehouseRent: group.isWarehouseRent,
})

function resolve(selection: Selection, groups: readonly ItemGroup[]): Selected {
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

const draftKeys = ['typeNumber', 'number', 'name', 'sortOrder', 'isOrderable', 'isAccessories', 'isWarehouseRent'] as const satisfies readonly (keyof Draft)[]

const hasChanges = (editing: Editing): boolean => draftKeys.some((key) => editing.draft[key] !== editing.original[key])

const int32Max = 2147483647

/** Liest die Sortierung; `null`, wenn die Eingabe keine ganze Zahl im Bereich der API ist. Leer gilt als 0. */
function parseSortOrder(text: string): number | null {
  const trimmed = text.trim()
  if (trimmed === '') {
    return 0
  }
  if (!/^[+-]?\d{1,10}$/.test(trimmed)) {
    return null
  }
  const value = Number(trimmed)
  return value >= -int32Max - 1 && value <= int32Max ? value : null
}

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Die Beschreibung ist Pflicht,
 * die Sortierung eine ganze Zahl (Original: Validator «Integer»). Die Längen begrenzen die
 * Eingabefelder; alle übrigen Regeln (eindeutige Beschreibung im Typ) prüft die API.
 */
function checkDraft(draft: Draft): FieldErrors {
  const errors: FieldErrors = {}
  if (parseSortOrder(draft.sortOrder) === null) {
    errors.SortOrder = 'Bitte eine ganze Zahl eingeben.'
  }
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte eine Beschreibung eingeben.'
  }
  return errors
}

/** Feldname der API zu einem Feld des Formulars. */
const propertyOf: Record<keyof Draft, string> = {
  typeNumber: 'TypeNumber',
  number: 'Number',
  name: 'Name',
  sortOrder: 'SortOrder',
  isOrderable: 'IsOrderable',
  isAccessories: 'IsAccessories',
  isWarehouseRent: 'IsWarehouseRent',
}

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = {
  TypeNumber: 'itemgrp-type',
  Number: 'itemgrp-number',
  SortOrder: 'itemgrp-sort',
  Name: 'itemgrp-name',
}

/** Reihenfolge der Liste wie in der API: nach Sortierung, dann Beschreibung, dann Nummer. */
const inListOrder = (a: ItemGroup, b: ItemGroup): number =>
  a.sortOrder - b.sortOrder || a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'accent' }) || a.number.localeCompare(b.number)

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Die Gruppe, die geändert wird; `null` für eine neue. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: ItemGroupInput
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

export function ItemGroupsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('item.groups.edit')
  const canRemove = hasPermission('item.groups.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: itemGroupsQueryKey,
    queryFn: itemGroupApi.list,
  })
  const groups = data ?? noGroups

  // Werte des Typs «Artikelgruppentyp» aus der Maske «Typen»; verlangt nur eine Anmeldung.
  const {
    data: typeData,
    error: typeError,
    refetch: refetchTypes,
  } = useQuery({
    queryKey: typeLookupQueryKey(itemGroupTypeKey, typeLookupOptions),
    queryFn: () => typesApi.lookup(itemGroupTypeKey, typeLookupOptions),
  })
  const types = typeData ?? noTypes
  const typeNames = useMemo(() => new Map(types.map((type) => [type.number, type])), [types])

  /** Beschriftung einer Typnummer; eine Nummer ohne Wert in der Maske «Typen» bleibt als Nummer sichtbar. */
  const typeLabel = (typeNumber: number): string => {
    if (typeNumber === 0) {
      return ''
    }
    const type = typeNames.get(typeNumber)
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
  const invalidateOptions = () => void queryClient.invalidateQueries({ queryKey: [...itemGroupsQueryKey, 'options'] })

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob): Promise<ItemGroup> =>
      id === null ? itemGroupApi.create(input) : itemGroupApi.update(id, version, input),
    onSuccess: (group) => {
      queryClient.setQueryData<ItemGroup[]>(itemGroupsQueryKey, (list = []) => [...list.filter((entry) => entry.id !== group.id), group].sort(inListOrder))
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
      await itemGroupApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<ItemGroup[]>(itemGroupsQueryKey, (list = []) => list.filter((entry) => entry.id !== id))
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
    const sortOrder = parseSortOrder(values.sortOrder)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined || sortOrder === null) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf[firstInvalid ?? 'SortOrder'] ?? '')?.focus()
      return
    }
    startSave({
      id: selected.kind === 'group' ? selected.group.id : null,
      version: editing.version,
      input: {
        typeNumber: values.typeNumber,
        number: values.number.trim(),
        name: values.name.trim(),
        sortOrder,
        isOrderable: values.isOrderable,
        isAccessories: values.isAccessories,
        isWarehouseRent: values.isWarehouseRent,
      },
    })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'group' || !canDelete) {
      return
    }
    const label = selected.group.name || selected.group.number || '(ohne Beschreibung)'
    if (window.confirm(`Soll die Artikelgruppe «${label}» gelöscht werden?`)) {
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
    void refetchTypes()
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

  // Auswahl des Typs: die aktiven Werte. Trägt die Gruppe eine Nummer, die es dort nicht (mehr)
  // gibt, bleibt sie als eigener Eintrag wählbar – sonst ginge sie beim Speichern still verloren.
  const activeTypes = types.filter((type) => !type.isDeleted)
  const draftTypeListed = draft.typeNumber === 0 || activeTypes.some((type) => type.number === draft.typeNumber)

  const title =
    selected.kind === 'new' ? 'Neue Artikelgruppe'
    : selected.kind === 'group' ? selected.group.name || '(ohne Beschreibung)'
    : 'Keine Artikelgruppe gewählt'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Artikelgruppe</ScreenTitle>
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

      {typeError && (
        <Banner tone="warning" role="alert" action={<BannerAction onClick={() => void refetchTypes()}>Erneut laden</BannerAction>}>
          <p>
            <span className="font-medium">Die Typen der Artikelgruppen konnten nicht geladen werden.</span> Typen erscheinen als Nummer; die Auswahl ist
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
          <Label htmlFor="itemgrp-type">Typ</Label>
          <Field error={fieldError('TypeNumber')}>
            <div className="flex flex-wrap items-center gap-x-6 gap-y-2">
              <Select
                id="itemgrp-type"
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
              <Checkbox checked={draft.isOrderable} onChange={(value) => set('isOrderable', value)}>
                Bestellbar
              </Checkbox>
              <Checkbox checked={draft.isAccessories} onChange={(value) => set('isAccessories', value)}>
                Zubehör
              </Checkbox>
              <Checkbox checked={draft.isWarehouseRent} onChange={(value) => set('isWarehouseRent', value)}>
                Lagermiete
              </Checkbox>
            </div>
          </Field>
          <Label htmlFor="itemgrp-number">Nr.</Label>
          <Field error={fieldError('Number')}>
            <TextInput
              id="itemgrp-number"
              className="max-w-48"
              maxLength={itemGroupLimits.number}
              value={draft.number}
              onChange={(event) => set('number', event.target.value)}
            />
          </Field>
          <Label htmlFor="itemgrp-sort">Sortierung</Label>
          <Field error={fieldError('SortOrder')}>
            <NumberInput
              id="itemgrp-sort"
              className="max-w-32"
              inputMode="numeric"
              maxLength={11}
              aria-invalid={fieldError('SortOrder') !== undefined}
              value={draft.sortOrder}
              onChange={(event) => set('sortOrder', event.target.value)}
            />
          </Field>
          <Label htmlFor="itemgrp-name" required>Beschreibung</Label>
          <Field error={fieldError('Name')}>
            <TextInput
              id="itemgrp-name"
              maxLength={itemGroupLimits.name}
              aria-required="true"
              aria-invalid={fieldError('Name') !== undefined}
              value={draft.name}
              onChange={(event) => set('name', event.target.value)}
            />
          </Field>
        </FormGrid>
        {/* Enter in einem Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
        <button type="submit" hidden disabled={!canSave} />
      </Panel>

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th className="w-48">Typ</Th>
              <Th className="w-32">Nr.</Th>
              <Th className="w-24" numeric>Sortierung</Th>
              <Th className="w-24 text-center">Bestellbar</Th>
              <Th className="w-24 text-center">Zubehör</Th>
              <Th className="w-24 text-center">Lagermiete</Th>
              <Th>Beschreibung</Th>
            </tr>
          </TableHead>
          <tbody>
            {groups.map((group) => {
              const isSelected = selected.kind === 'group' && selected.group.id === group.id
              return (
                <Tr key={group.id} selected={isSelected}>
                  <Td>{typeLabel(group.typeNumber)}</Td>
                  <Td className="tabular-nums">{group.number}</Td>
                  <Td numeric>{group.sortOrder}</Td>
                  <Td className="text-center">{yesNo(group.isOrderable)}</Td>
                  <Td className="text-center">{yesNo(group.isAccessories)}</Td>
                  <Td className="text-center">{yesNo(group.isWarehouseRent)}</Td>
                  <Td flush>
                    {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                    <CellButton selected={isSelected} onClick={() => select({ kind: 'group', id: group.id })}>
                      {group.name || <span className="text-ink-subtle">(ohne Beschreibung)</span>}
                    </CellButton>
                  </Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && !loadError && groups.length === 0 && <ListMessage>Noch keine Artikelgruppe erfasst.</ListMessage>}
      </ScrollArea>
    </Screen>
  )
}

/** Schalter in der Liste: «Ja» oder leer, wie ein Häkchen im Original. */
const yesNo = (value: boolean): string => (value ? 'Ja' : '')
