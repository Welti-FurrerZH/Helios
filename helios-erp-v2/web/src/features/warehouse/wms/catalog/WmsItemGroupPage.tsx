import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../../app/screenProps'
import {
  Bar,
  Banner,
  CellButton,
  Checkbox,
  Field,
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
} from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { useAuth } from '../../../auth/authContext'
import { typeLookupQueryKey, typesApi } from '../../../systemadmin/types/typesApi'
import { ClientFilter } from '../shared/ClientFilter'
import { useLastClient } from '../shared/useLastClient'
import { catalogApi, catalogLimits, itemGroupTypeKey, type WmsItemGroup, type WmsNamedEntryInput, wmsGroupsQueryKey } from './catalogApi'
import { buildGroupInput, emptyGroupDraft as emptyDraft, type GroupDraft as Draft, groupDraftOf as draftOf, type GroupFieldErrors as FieldErrors } from './groupDraft'

// Maske «Kundenartikel-Gruppe» (Schlüssel `WmsItemGroup`; Original «Artikelgruppe» des WMS,
// `WCTX/ItemGroup`, Fenster 600 × 480). Leiste, Zeile «Lagerkunde», Formular, darunter die Tabelle
// (Entwurf 2.4, 2.12; Regeln WR-M20, WR-M21, WR-M24). Die Liste zeigt nur die Gruppen des gewählten
// Lagerkunden (berichtigt, FW-07); eine neue Gruppe erhält ihn. Das Kennzeichen «Lagermiete» entfällt:
// Teil 1 führt es für Kundenartikel-Gruppen nicht (Kern: Kundenartikel tragen `IsWarehouseRent = false`).
// Eine neue Gruppe ist bestellbar wie im Original; Arbeitsstand und Prüfung in `groupDraft.ts`.

type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'group'; id: string }

interface Editing {
  key: string
  original: Draft
  draft: Draft
}

const noGroups: WmsItemGroup[] = []

const keyOf = (selection: Selection, clientId: string | null) => `${clientId ?? '-'}:${selection.kind === 'group' ? selection.id : selection.kind}`

const sameDraft = (a: Draft, b: Draft) => JSON.stringify(a) === JSON.stringify(b)

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const inputIdOf: Record<string, string> = { TypeNumber: 'wms-group-type', SortOrder: 'wms-group-sort', Name: 'wms-group-name' }

export function WmsItemGroupPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('warehouse.wms.itemgroups.edit')
  const canRemove = hasPermission('warehouse.wms.itemgroups.delete')
  const [clientId, setClientId] = useLastClient('WmsItemGroup')

  const groupsQuery = useQuery({
    queryKey: wmsGroupsQueryKey(clientId ?? ''),
    queryFn: () => catalogApi.groups(clientId ?? ''),
    enabled: clientId !== null,
  })
  const groups = groupsQuery.data ?? noGroups
  const types = useQuery({ queryKey: typeLookupQueryKey(itemGroupTypeKey), queryFn: () => typesApi.lookup(itemGroupTypeKey), staleTime: 5 * 60_000 })

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const selected = selection.kind === 'group' ? (groups.find((group) => group.id === selection.id) ?? null) : null
  const recordGone = groupsQuery.data !== undefined && selection.kind === 'group' && selected === null
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({})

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
    setFieldErrors({})
    setEditing((current) => ({ ...current, draft: current.original }))
    setSelection(next)
  }

  const changeClient = (id: string | null) => {
    if (!confirmDiscard()) {
      return
    }
    setError(null)
    setFieldErrors({})
    setSelection({ kind: 'none' })
    setClientId(id)
  }

  const save = useMutation({
    mutationFn: async (job: { clientId: string; id: string | null; input: WmsNamedEntryInput }) => {
      const input = job.input
      const before = new Set(groups.map((group) => group.id))
      const list = job.id === null ? await catalogApi.createGroup(job.clientId, input) : await catalogApi.updateGroup(job.clientId, job.id, input)
      return { list, id: job.id ?? list.find((group) => !before.has(group.id))?.id ?? null, clientId: job.clientId }
    },
    onSuccess: ({ list, id, clientId: savedFor }) => {
      queryClient.setQueryData(wmsGroupsQueryKey(savedFor), list)
      setError(null)
      setFieldErrors({})
      const group = list.find((entry) => entry.id === id)
      setSelection(group !== undefined ? { kind: 'group', id: group.id } : { kind: 'none' })
      if (group !== undefined) {
        const fresh = draftOf(group)
        setEditing({ key: keyOf({ kind: 'group', id: group.id }, savedFor), original: fresh, draft: fresh })
      }
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async (job: { clientId: string; id: string }) => {
      await catalogApi.removeGroup(job.clientId, job.id)
      return job
    },
    onSuccess: (job) => {
      queryClient.setQueryData<WmsItemGroup[]>(wmsGroupsQueryKey(job.clientId), (list = []) => list.filter((group) => group.id !== job.id))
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
    const id = selection.kind === 'group' ? selection.id : null
    const { errors, input } = buildGroupInput(editing.draft, id === null ? null : (groups.find((group) => group.id === id) ?? null))
    setFieldErrors(errors)
    const first = Object.keys(errors)[0]
    if (first !== undefined || input === null) {
      setError(null)
      document.getElementById(inputIdOf[first ?? ''] ?? '')?.focus()
      return
    }
    startSave({ clientId, id, input })
  }, [canSave, clientId, editing, selection, groups, startSave])

  const onDelete = () => {
    if (selected === null || clientId === null || !canDelete) {
      return
    }
    if (window.confirm(`Soll die Gruppe «${selected.name.de || selected.number}» gelöscht werden?`)) {
      remove.mutate({ clientId, id: selected.id })
    }
  }

  const onRefresh = () => {
    if (!confirmDiscard()) {
      return
    }
    setError(null)
    setFieldErrors({})
    setEditing((current) => ({ ...current, draft: current.original }))
    if (selection.kind === 'new') {
      setSelection({ kind: 'none' })
    }
    void groupsQuery.refetch()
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
  const fieldError = (property: keyof FieldErrors) => fieldErrors[property] ?? error?.messageFor(property) ?? error?.messageFor(`Input.${property}`)

  const typeNames = useMemo(() => new Map((types.data ?? []).map((type) => [type.number, type.name])), [types.data])
  const sorted = useMemo(
    () => [...groups].sort((a, b) => a.sortOrder - b.sortOrder || a.name.de.localeCompare(b.name.de, 'de-CH', { sensitivity: 'accent' })),
    [groups],
  )

  const title = selection.kind === 'new' ? 'Neue Gruppe' : selected !== null ? selected.name.de || '(ohne Beschreibung)' : 'Keine Gruppe gewählt'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Kundenartikel-Gruppe</ScreenTitle>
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
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || groupsQuery.isFetching || clientId === null}>
          {groupsQuery.isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      <Bar>
        <ClientFilter value={clientId} onChange={changeClient} disabled={busy} />
      </Bar>

      {(error ?? groupsQuery.error) && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(error ?? (groupsQuery.error as Error)).message}</p>
        </Banner>
      )}
      {recordGone && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Die gewählte Gruppe ist nicht mehr vorhanden; sie wurde inzwischen gelöscht.</p>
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
        <FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit} className="max-w-3xl grid-cols-[auto_minmax(0,1fr)_auto_minmax(0,2fr)] items-center">
          <Label htmlFor="wms-group-type" required>
            Typ
          </Label>
          <Field error={fieldError('TypeNumber')}>
            <Select id="wms-group-type" aria-required="true" invalid={fieldError('TypeNumber') !== undefined} value={draft.typeNumber} onChange={(event) => set('typeNumber', event.target.value)}>
              <option value="">(bitte wählen)</option>
              {draft.typeNumber !== '' && !typeNames.has(Number(draft.typeNumber)) && <option value={draft.typeNumber}>Typ {draft.typeNumber}</option>}
              {(types.data ?? []).map((type) => (
                <option key={type.id} value={String(type.number)}>
                  {type.name}
                </option>
              ))}
            </Select>
          </Field>
          <span />
          <div className="flex flex-wrap gap-x-5 gap-y-1">
            <Checkbox label="Bestellbar" checked={draft.isOrderable} onChange={(checked) => set('isOrderable', checked)} fieldHeight />
            <Checkbox label="Zubehör" title="Zubehör fehlt in den Paletten- und Bewegungslisten" checked={draft.isAccessories} onChange={(checked) => set('isAccessories', checked)} fieldHeight />
          </div>

          <Label htmlFor="wms-group-number">Nr.</Label>
          <Field error={fieldError('Number')}>
            <TextInput id="wms-group-number" className="w-32" maxLength={catalogLimits.number} value={draft.number} onChange={(event) => set('number', event.target.value)} />
          </Field>
          <Label htmlFor="wms-group-name" required>
            Beschreibung
          </Label>
          <Field error={fieldError('Name')}>
            <TextInput
              id="wms-group-name"
              aria-required="true"
              maxLength={catalogLimits.name}
              invalid={fieldError('Name') !== undefined}
              value={draft.name}
              onChange={(event) => set('name', event.target.value)}
            />
          </Field>

          <Label htmlFor="wms-group-sort">Sortierung</Label>
          <Field error={fieldError('SortOrder')}>
            <NumberInput id="wms-group-sort" className="w-24" inputMode="numeric" value={draft.sortOrder} onChange={(event) => set('sortOrder', event.target.value)} />
          </Field>
        </FormGrid>
        <button type="submit" hidden disabled={!canSave} />
      </Panel>

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th className="w-36">Typ</Th>
              <Th className="w-20">Nr.</Th>
              <Th className="w-24" numeric>
                Sortierung
              </Th>
              <Th className="w-24">Bestellbar</Th>
              <Th className="w-20">Zubehör</Th>
              <Th>Beschreibung</Th>
            </tr>
          </TableHead>
          <tbody>
            {sorted.map((group) => {
              const isSelected = selected?.id === group.id
              return (
                <Tr key={group.id} selected={isSelected}>
                  <Td flush>
                    <CellButton selected={isSelected} onClick={() => select({ kind: 'group', id: group.id })}>
                      {typeNames.get(group.typeNumber) ?? (group.typeNumber > 0 ? `Typ ${group.typeNumber}` : '–')}
                    </CellButton>
                  </Td>
                  <Td>{group.number}</Td>
                  <Td numeric>{group.sortOrder}</Td>
                  <Td>{group.isOrderable ? 'ja' : ''}</Td>
                  <Td>{group.isAccessories ? 'ja' : ''}</Td>
                  <Td>{group.name.de}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {clientId === null && <ListMessage>Bitte einen Lagerkunden wählen.</ListMessage>}
        {clientId !== null && groupsQuery.isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {clientId !== null && !groupsQuery.isLoading && !groupsQuery.error && groups.length === 0 && <ListMessage>Noch keine Gruppe erfasst.</ListMessage>}
      </ScrollArea>
    </Screen>
  )
}
