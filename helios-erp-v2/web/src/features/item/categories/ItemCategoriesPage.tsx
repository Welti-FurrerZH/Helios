import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { Banner, BannerAction, CellButton, Field, FormGrid, Label, ListMessage, Panel, PaneTitle, Screen, ScreenTitle, ScrollArea, Table, TableHead,
  Td, TextInput, Th, Toolbar, ToolbarButton, ToolbarSeparator, ToolbarStatus, Tr } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import { type ItemCategory, itemCategoryApi, itemCategoryLimits } from './itemCategoryApi'

// Maske «Artikelkategorie» (Original: Context «ItemCategory»).
// Oben das Formular der gewählten Kategorie (Nr., Bezeichnung), darunter die Liste aller
// Kategorien, wie im Original. Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S).

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'category'; id: string }

/**
 * Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. Fehlt der Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt nichts als gewählt. Damit kann nirgends
 * auf einen Datensatz zugegriffen werden, den es nicht mehr gibt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'category'; category: ItemCategory }

interface Draft {
  number: string
  name: string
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

const queryKey = ['item', 'categories'] as const

const noCategories: ItemCategory[] = []
const noFieldErrors: FieldErrors = {}

const emptyDraft = (): Draft => ({ number: '', name: '' })

const draftOf = (category: ItemCategory): Draft => ({ number: category.number, name: category.name })

function resolve(selection: Selection, categories: readonly ItemCategory[]): Selected {
  if (selection.kind !== 'category') {
    return selection
  }
  const category = categories.find((entry) => entry.id === selection.id)
  return category ? { kind: 'category', category } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'category' ? `category:${selected.category.id}` : selected.kind)

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'category' ? selected.category.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft = selected.kind === 'category' ? draftOf(selected.category) : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const hasChanges = (editing: Editing): boolean => editing.draft.number !== editing.original.number || editing.draft.name !== editing.original.name

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Die Bezeichnung ist Pflicht.
 * Die Längen begrenzen die Eingabefelder; alle übrigen Regeln (eindeutige Bezeichnung) prüft die API.
 */
function checkDraft(draft: Draft): FieldErrors {
  const errors: FieldErrors = {}
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte eine Bezeichnung eingeben.'
  }
  return errors
}

/** Feldname der API zu einem Feld des Formulars. */
const propertyOf: Record<keyof Draft, string> = { number: 'Number', name: 'Name' }

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = { Number: 'itemcat-number', Name: 'itemcat-name' }

/** Reihenfolge der Liste wie in der API: nach Bezeichnung, dann nach Nummer. */
const byName = (a: ItemCategory, b: ItemCategory): number =>
  a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'accent' }) || a.number.localeCompare(b.number)

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Die Kategorie, die geändert wird; `null` für eine neue. */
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

export function ItemCategoriesPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('item.categories.edit')
  const canRemove = hasPermission('item.categories.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey,
    queryFn: itemCategoryApi.list,
  })
  const categories = data ?? noCategories

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, categories), [selection, categories])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'category' && selected.kind === 'none'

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
    mutationFn: ({ id, version, draft: values }: SaveJob): Promise<ItemCategory> => {
      const input = { number: values.number.trim(), name: values.name.trim() }
      return id === null ? itemCategoryApi.create(input) : itemCategoryApi.update(id, version, input)
    },
    onSuccess: (category) => {
      queryClient.setQueryData<ItemCategory[]>(queryKey, (list = []) => [...list.filter((entry) => entry.id !== category.id), category].sort(byName))
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'category', id: category.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'category', category }))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await itemCategoryApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<ItemCategory[]>(queryKey, (list = []) => list.filter((entry) => entry.id !== id))
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'category' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass eine Kategorie gewählt oder neu ist.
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
    startSave({ id: selected.kind === 'category' ? selected.category.id : null, version: editing.version, draft: editing.draft })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'category' || !canDelete) {
      return
    }
    const label = selected.category.name || selected.category.number || '(ohne Bezeichnung)'
    if (window.confirm(`Soll die Artikelkategorie «${label}» gelöscht werden?`)) {
      remove.mutate({ id: selected.category.id, version: editing.version })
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
      // Eine neue, noch nicht gespeicherte Kategorie besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetch()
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

  const title =
    selected.kind === 'new' ? 'Neue Artikelkategorie'
    : selected.kind === 'category' ? selected.category.name || '(ohne Bezeichnung)'
    : 'Keine Artikelkategorie gewählt'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Artikelkategorie</ScreenTitle>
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
          {error?.isConflict && !outdated && selected.kind === 'category' && (
            <BannerAction onClick={reload}>
              Aktuellen Stand laden (Eingaben verwerfen)
            </BannerAction>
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

      <Panel
        as="form"
        onSubmit={(event) => {
          event.preventDefault()
          onSave()
        }}
      >
        <PaneTitle>{title}</PaneTitle>
        <FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit} className="max-w-3xl">
          <Label htmlFor="itemcat-number">Nr.</Label>
          <Field error={fieldError('Number')}>
            <TextInput
              id="itemcat-number"
              className="max-w-48"
              maxLength={itemCategoryLimits.number}
              value={draft.number}
              onChange={(event) => set('number', event.target.value)}
            />
          </Field>
          <Label htmlFor="itemcat-name" required>Bezeichnung</Label>
          <Field error={fieldError('Name')}>
            <TextInput
              id="itemcat-name"
              maxLength={itemCategoryLimits.name}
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
              <Th className="w-40">Nr.</Th>
              <Th>Bezeichnung</Th>
            </tr>
          </TableHead>
          <tbody>
            {categories.map((category) => {
              const isSelected = selected.kind === 'category' && selected.category.id === category.id
              return (
                <Tr key={category.id} selected={isSelected}>
                  <Td className="tabular-nums">{category.number}</Td>
                  <Td flush>
                    {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                    <CellButton selected={isSelected} onClick={() => select({ kind: 'category', id: category.id })}>
                      {category.name || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}
                    </CellButton>
                  </Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && !loadError && categories.length === 0 && <ListMessage>Noch keine Artikelkategorie erfasst.</ListMessage>}
      </ScrollArea>
    </Screen>
  )
}
