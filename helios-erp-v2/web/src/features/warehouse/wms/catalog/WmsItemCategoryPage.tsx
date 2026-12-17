import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../../app/screenProps'
import {
  Bar,
  Banner,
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
} from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { useAuth } from '../../../auth/authContext'
import { ClientFilter } from '../shared/ClientFilter'
import { useLastClient } from '../shared/useLastClient'
import { catalogApi, catalogLimits, emptyWmsTexts, type WmsItemCategory, wmsCategoriesQueryKey } from './catalogApi'

// Maske «Kundenartikel-Kategorie» (Schlüssel `WmsItemCategory`; Original «Artikelkategorie» des WMS,
// `WCTX/ItemCategory`, Fenster 600 × 480). Leiste, Zeile «Lagerkunde», Formular (Nr., Beschreibung),
// darunter die Tabelle (Entwurf 2.4, 2.12; Regeln WR-M20, WR-M22, WR-M24). Die Liste zeigt nur die
// Kategorien des gewählten Lagerkunden (berichtigt, FW-07). Die Kategorie ist Achse des Preismodells.

type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'category'; id: string }

interface Draft {
  number: string
  name: string
}

interface Editing {
  key: string
  original: Draft
  draft: Draft
}

const noCategories: WmsItemCategory[] = []

const emptyDraft = (): Draft => ({ number: '', name: '' })

const draftOf = (category: WmsItemCategory): Draft => ({ number: category.number, name: category.name.de })

const keyOf = (selection: Selection, clientId: string | null) => `${clientId ?? '-'}:${selection.kind === 'category' ? selection.id : selection.kind}`

const sameDraft = (a: Draft, b: Draft) => a.number === b.number && a.name === b.name

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

export function WmsItemCategoryPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('warehouse.wms.itemcategories.edit')
  const canRemove = hasPermission('warehouse.wms.itemcategories.delete')
  const [clientId, setClientId] = useLastClient('WmsItemCategory')

  const categoriesQuery = useQuery({
    queryKey: wmsCategoriesQueryKey(clientId ?? ''),
    queryFn: () => catalogApi.categories(clientId ?? ''),
    enabled: clientId !== null,
  })
  const categories = categoriesQuery.data ?? noCategories

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const selected = selection.kind === 'category' ? (categories.find((category) => category.id === selection.id) ?? null) : null
  const recordGone = categoriesQuery.data !== undefined && selection.kind === 'category' && selected === null
  const [error, setError] = useState<ApiError | null>(null)
  const [nameError, setNameError] = useState<string | undefined>(undefined)

  const key = keyOf(selection, clientId)
  const loaded = selected !== null ? draftOf(selected) : emptyDraft()
  const [storedEditing, setEditing] = useState<Editing>({ key: '', original: emptyDraft(), draft: emptyDraft() })
  let editing = storedEditing
  if (editing.key !== key || (!sameDraft(editing.original, loaded) && sameDraft(editing.draft, editing.original))) {
    editing = { key, original: loaded, draft: loaded }
    setEditing(editing)
  }
  const draft = editing.draft
  const isEditing = selection.kind === 'new' || selected !== null
  const isDirty = isEditing && (selection.kind === 'new' || !sameDraft(editing.draft, editing.original))

  const confirmDiscard = useCallback(() => !isDirty || window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?'), [isDirty])

  const select = (next: Selection) => {
    if (!confirmDiscard()) {
      return
    }
    setError(null)
    setNameError(undefined)
    setEditing((current) => ({ ...current, draft: current.original }))
    setSelection(next)
  }

  const changeClient = (id: string | null) => {
    if (!confirmDiscard()) {
      return
    }
    setError(null)
    setNameError(undefined)
    setSelection({ kind: 'none' })
    setClientId(id)
  }

  const save = useMutation({
    mutationFn: async (job: { clientId: string; id: string | null; draft: Draft }) => {
      const current = job.id === null ? null : (categories.find((category) => category.id === job.id) ?? null)
      const input = {
        number: job.draft.number.trim(),
        sortOrder: 0,
        // Nur die deutsche Beschreibung wird hier gepflegt; die übrigen Sprachen bleiben.
        name: { ...(current?.name ?? emptyWmsTexts()), de: job.draft.name.trim() },
      }
      const before = new Set(categories.map((category) => category.id))
      const list =
        job.id === null ? await catalogApi.createCategory(job.clientId, input) : await catalogApi.updateCategory(job.clientId, job.id, input)
      return { list, id: job.id ?? list.find((category) => !before.has(category.id))?.id ?? null, clientId: job.clientId }
    },
    onSuccess: ({ list, id, clientId: savedFor }) => {
      queryClient.setQueryData(wmsCategoriesQueryKey(savedFor), list)
      setError(null)
      setNameError(undefined)
      const category = list.find((entry) => entry.id === id)
      setSelection(category !== undefined ? { kind: 'category', id: category.id } : { kind: 'none' })
      if (category !== undefined) {
        const fresh = draftOf(category)
        setEditing({ key: keyOf({ kind: 'category', id: category.id }, savedFor), original: fresh, draft: fresh })
      }
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async (job: { clientId: string; id: string }) => {
      await catalogApi.removeCategory(job.clientId, job.id)
      return job
    },
    onSuccess: (job) => {
      queryClient.setQueryData<WmsItemCategory[]>(wmsCategoriesQueryKey(job.clientId), (list = []) => list.filter((category) => category.id !== job.id))
      setError(null)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit && clientId !== null
  const canDelete = selected !== null && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    if (!canSave || clientId === null) {
      return
    }
    if (editing.draft.name.trim() === '') {
      setNameError('Bitte eine Beschreibung eingeben.')
      setError(null)
      document.getElementById('wms-category-name')?.focus()
      return
    }
    setNameError(undefined)
    startSave({ clientId, id: selection.kind === 'category' ? selection.id : null, draft: editing.draft })
  }, [canSave, clientId, editing, selection, startSave])

  const onDelete = () => {
    if (selected === null || clientId === null || !canDelete) {
      return
    }
    if (window.confirm(`Soll die Kategorie «${selected.name.de || selected.number}» gelöscht werden?`)) {
      remove.mutate({ clientId, id: selected.id })
    }
  }

  const onRefresh = () => {
    if (!confirmDiscard()) {
      return
    }
    setError(null)
    setNameError(undefined)
    setEditing((current) => ({ ...current, draft: current.original }))
    if (selection.kind === 'new') {
      setSelection({ kind: 'none' })
    }
    void categoriesQuery.refetch()
  }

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

  const set = <K extends keyof Draft>(field: K, value: Draft[K]) => setEditing((current) => ({ ...current, draft: { ...current.draft, [field]: value } }))
  const fieldError = (property: string) => error?.messageFor(property) ?? error?.messageFor(`Input.${property}`)

  const sorted = useMemo(
    () => [...categories].sort((a, b) => a.name.de.localeCompare(b.name.de, 'de-CH', { sensitivity: 'accent' }) || a.number.localeCompare(b.number)),
    [categories],
  )
  const title = selection.kind === 'new' ? 'Neue Kategorie' : selected !== null ? selected.name.de || '(ohne Beschreibung)' : 'Keine Kategorie gewählt'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Kundenartikel-Kategorie</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => select({ kind: 'new' })} disabled={busy || !canEdit || clientId === null}>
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
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || categoriesQuery.isFetching || clientId === null}>
          {categoriesQuery.isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      <Bar>
        <ClientFilter value={clientId} onChange={changeClient} disabled={busy} />
      </Bar>

      {(error ?? categoriesQuery.error) && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(error ?? (categoriesQuery.error as Error)).message}</p>
        </Banner>
      )}
      {recordGone && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Die gewählte Kategorie ist nicht mehr vorhanden; sie wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      <Panel
        as="form"
        noValidate
        onSubmit={(event) => {
          event.preventDefault()
          onSave()
        }}
      >
        <PaneTitle>{title}</PaneTitle>
        <FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit} className="max-w-3xl">
          <Label htmlFor="wms-category-number">Nr.</Label>
          <Field error={fieldError('Number')}>
            <TextInput id="wms-category-number" className="max-w-48" maxLength={catalogLimits.number} value={draft.number} onChange={(event) => set('number', event.target.value)} />
          </Field>
          <Label htmlFor="wms-category-name" required>
            Beschreibung
          </Label>
          <Field error={nameError ?? fieldError('Name')}>
            <TextInput
              id="wms-category-name"
              aria-required="true"
              maxLength={catalogLimits.name}
              invalid={(nameError ?? fieldError('Name')) !== undefined}
              value={draft.name}
              onChange={(event) => {
                set('name', event.target.value)
                setNameError(undefined)
              }}
            />
          </Field>
        </FormGrid>
        <button type="submit" hidden disabled={!canSave} />
      </Panel>

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th className="w-40">Nr.</Th>
              <Th>Beschreibung</Th>
            </tr>
          </TableHead>
          <tbody>
            {sorted.map((category) => {
              const isSelected = selected?.id === category.id
              return (
                <Tr key={category.id} selected={isSelected}>
                  <Td>{category.number}</Td>
                  <Td flush>
                    <CellButton selected={isSelected} onClick={() => select({ kind: 'category', id: category.id })}>
                      {category.name.de || <span className="text-ink-subtle">(ohne Beschreibung)</span>}
                    </CellButton>
                  </Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {clientId === null && <ListMessage>Bitte einen Lagerkunden wählen.</ListMessage>}
        {clientId !== null && categoriesQuery.isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {clientId !== null && !categoriesQuery.isLoading && !categoriesQuery.error && categories.length === 0 && <ListMessage>Noch keine Kategorie erfasst.</ListMessage>}
      </ScrollArea>
    </Screen>
  )
}
