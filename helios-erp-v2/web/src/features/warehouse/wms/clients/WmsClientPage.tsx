import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../../app/screenProps'
import { useScreenRequest } from '../../../../app/useScreenRequest'
import {
  Banner,
  BannerAction,
  MainPane,
  PaneTitle,
  Screen,
  ScreenTitle,
  SidePane,
  Split,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  ToolbarStatus,
} from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { useAuth } from '../../../auth/authContext'
import { useLastClient } from '../shared/useLastClient'
import { parseWmsInteger } from '../shared/wmsFormat'
import { ClientForm, type ClientDraft, clientDraftOf, emptyClientDraft, hasText } from './ClientForm'
import { ClientList } from './ClientList'
import { ClientSitesTable } from './ClientSitesTable'
import {
  type WmsClient,
  type WmsClientInput,
  wmsClientApi,
  wmsClientLanguages,
  wmsClientListQueryKey,
  wmsClientQueryKey,
  wmsClientsQueryKey,
} from './wmsClientApi'

// Maske «Lagerkunde» (Schlüssel `WmsClient`; Original «Mandant», `WCTX/CompanyDepartment`, Fenster
// 1040 × 840). Links 40 % das Formular, rechts oben die Lagerkundenliste, rechts unten die Sparten
// (Entwurf 2.2, 2.12; Abläufe 5.1). Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S); die
// Sparten speichert ihr eigener Dialog sofort. Rechte `warehouse.wms.clients.*`; der Server prüft sie.

type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'client'; id: string }

interface Editing {
  key: string
  /** Versionsmarke des geladenen Datensatzes; -1, solange nichts geladen ist. */
  version: number
  original: ClientDraft
  draft: ClientDraft
}

type FieldErrors = Partial<Record<string, string>>

const noFieldErrors: FieldErrors = {}
const pageSize = 50

const keyOf = (selection: Selection): string => (selection.kind === 'client' ? `client:${selection.id}` : selection.kind)

const sameDraft = (a: ClientDraft, b: ClientDraft): boolean => JSON.stringify(a) === JSON.stringify(b)

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const inputIdOf: Record<string, string> = {
  Name: 'wms-client-name',
  Number: 'wms-client-number',
  Abbreviation: 'wms-client-abbreviation',
  CustomerId: 'wms-client-customer-search',
  DepartmentId: 'wms-client-department',
  BranchId: 'wms-client-branch',
}

/** Prüft vor dem Senden, was sich ohne Server entscheiden lässt (WR-M01, Kern WR-01). */
function checkDraft(draft: ClientDraft): { errors: FieldErrors; input: WmsClientInput | null } {
  const errors: FieldErrors = {}
  const number = parseWmsInteger(draft.number)
  if (number === null || number === undefined || number <= 0) {
    errors.Number = 'Die Nummer muss eine ganze Zahl grösser als 0 sein.'
  }
  if (draft.abbreviation.trim() === '') {
    errors.Abbreviation = 'Bitte ein Kürzel eingeben.'
  }
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte einen Namen eingeben.'
  }
  if (draft.customerId === '') {
    errors.CustomerId = 'Bitte einen Kunden wählen.'
  }
  if (draft.departmentId === '') {
    errors.DepartmentId = 'Bitte einen Bereich wählen.'
  } else if (draft.branchId === '') {
    errors.BranchId = 'Bitte eine Sparte wählen.'
  }
  if (Object.keys(errors).length > 0 || number === null || number === undefined) {
    return { errors, input: null }
  }
  const orNull = (value: string) => (value === '' ? null : value)
  return {
    errors,
    input: {
      number,
      abbreviation: draft.abbreviation.trim(),
      name: draft.name.trim(),
      customerId: draft.customerId,
      departmentId: draft.departmentId,
      branchId: draft.branchId,
      responsibleUserId: orNull(draft.responsibleUserId),
      consultantUserId: orNull(draft.consultantUserId),
      salesUserId: orNull(draft.salesUserId),
      orderChecklistId: orNull(draft.orderChecklistId),
      email: draft.email.trim(),
      // Die Texte ersetzen die bisherigen: eine Sprache ohne Text fällt weg.
      texts: wmsClientLanguages.filter((language) => hasText(draft.texts[language])).map((language) => ({ language, ...draft.texts[language] })),
      orderGroup: draft.orderGroup.trim(),
      defaultDistanceId: orNull(draft.defaultDistanceId),
      notes: draft.notes,
      isActive: draft.isActive,
    },
  }
}

interface SaveJob {
  id: string | null
  version: number
  input: WmsClientInput
}

export function WmsClientPage({ active, onDirtyChange, request }: ScreenProps) {
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('warehouse.wms.clients.edit')
  const canRemove = hasPermission('warehouse.wms.clients.delete')
  const canReadDistances = hasPermission('warehouse.wms.pricemodels.view')
  const [lastClient, setLastClient] = useLastClient('WmsClient')

  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const listSearch = useMemo(() => ({ search, page, pageSize }), [search, page])
  const list = useQuery({ queryKey: wmsClientListQueryKey(listSearch), queryFn: () => wmsClientApi.list(listSearch), placeholderData: keepPreviousData })

  const [selection, setSelection] = useState<Selection>(() => (lastClient !== null ? { kind: 'client', id: lastClient } : { kind: 'none' }))
  const [autoPicked, setAutoPicked] = useState(lastClient !== null)
  // Ohne gemerkten Lagerkunden füllt die erste Zeile das Formular (Ablauf 5.1).
  const firstRow = list.data?.items[0]
  if (!autoPicked && selection.kind === 'none' && firstRow !== undefined) {
    setAutoPicked(true)
    setSelection({ kind: 'client', id: firstRow.id })
  }

  const selectedId = selection.kind === 'client' ? selection.id : null
  const detail = useQuery({
    queryKey: wmsClientQueryKey(selectedId ?? ''),
    queryFn: () => wmsClientApi.get(selectedId ?? ''),
    enabled: selectedId !== null,
    retry: false,
  })
  const client: WmsClient | null = selectedId !== null && detail.data?.id === selectedId ? detail.data : null
  const recordGone = selectedId !== null && detail.error instanceof ApiError && detail.error.status === 404

  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const loadedVersion = selection.kind === 'client' ? (client?.version ?? -1) : 0
  const startEditing = (): Editing => {
    const draft = client !== null ? clientDraftOf(client) : emptyClientDraft()
    return { key: keyOf(selection), version: loadedVersion, original: draft, draft }
  }
  const [storedEditing, setEditing] = useState<Editing>(() => ({ key: 'none', version: 0, original: emptyClientDraft(), draft: emptyClientDraft() }))
  let editing = storedEditing
  const changed = !sameDraft(editing.draft, editing.original)
  if (editing.key !== keyOf(selection) || (editing.version !== loadedVersion && !changed)) {
    editing = startEditing()
    setEditing(editing)
  }
  const draft = editing.draft
  const hasChanges = !sameDraft(editing.draft, editing.original)
  const isNew = selection.kind === 'new'
  const isEditable = isNew || client !== null
  const isDirty = isEditable && (isNew || hasChanges)
  const outdated = selection.kind === 'client' && editing.version !== loadedVersion && editing.version !== -1

  const discardChanges = useCallback(() => setEditing((current) => ({ ...current, draft: current.original })), [])

  const select = useCallback(
    (next: Selection) => {
      if (isDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
        return false
      }
      setError(null)
      setFieldErrors(noFieldErrors)
      discardChanges()
      setSelection(next)
      if (next.kind === 'client') {
        setLastClient(next.id)
      }
      return true
    },
    [isDirty, discardChanges, setLastClient],
  )

  useScreenRequest(request, (next) => {
    if (next.action === 'new') {
      select({ kind: 'new' })
    } else if (next.recordId !== undefined) {
      select({ kind: 'client', id: next.recordId })
    }
  })

  const applySaved = (saved: WmsClient) => {
    queryClient.setQueryData(wmsClientQueryKey(saved.id), saved)
    void queryClient.invalidateQueries({ queryKey: [...wmsClientsQueryKey, 'list'] })
    setError(null)
    setFieldErrors(noFieldErrors)
    setSelection({ kind: 'client', id: saved.id })
    setLastClient(saved.id)
    const fresh = clientDraftOf(saved)
    setEditing({ key: `client:${saved.id}`, version: saved.version, original: fresh, draft: fresh })
  }

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob) => (id === null ? wmsClientApi.create(input) : wmsClientApi.update(id, version, input)),
    onSuccess: applySaved,
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: { id: string; version: number }) => {
      await wmsClientApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.removeQueries({ queryKey: wmsClientQueryKey(id) })
      void queryClient.invalidateQueries({ queryKey: [...wmsClientsQueryKey, 'list'] })
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
      setLastClient(null)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = client !== null && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    if (!canSave) {
      return
    }
    const { errors, input } = checkDraft(editing.draft)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined || input === null) {
      setError(null)
      document.getElementById(inputIdOf[firstInvalid ?? ''] ?? '')?.focus()
      return
    }
    startSave({ id: selection.kind === 'client' ? selection.id : null, version: editing.version, input })
  }, [canSave, editing, selection, startSave])

  const onDelete = () => {
    if (client === null || !canDelete) {
      return
    }
    if (window.confirm(`Soll der Lagerkunde «${client.name || client.abbreviation}» gelöscht werden?`)) {
      remove.mutate({ id: client.id, version: client.version })
    }
  }

  const reload = () => {
    setError(null)
    setFieldErrors(noFieldErrors)
    discardChanges()
    if (selection.kind === 'new') {
      setSelection({ kind: 'none' })
    }
    void list.refetch()
    if (selectedId !== null) {
      void detail.refetch()
    }
  }

  const onRefresh = () => {
    if (isDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
      return
    }
    reload()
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
  useEffect(() => {
    if (!isDirty) {
      return
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [isDirty])

  const onChange = (patch: Partial<ClientDraft>) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, ...patch } }))
    const touched = Object.keys(patch).map((key) => key.charAt(0).toUpperCase() + key.slice(1))
    if (touched.some((property) => fieldErrors[property] !== undefined)) {
      setFieldErrors((current) => {
        const next = { ...current }
        for (const property of touched) {
          delete next[property]
        }
        return next
      })
    }
  }
  // Meldungen des Servers tragen den Feldnamen mit oder ohne «Input.» davor.
  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(property) ?? error?.messageFor(`Input.${property}`)

  const title =
    selection.kind === 'new' ? 'Neuer Lagerkunde'
    : client !== null ? client.name || '(ohne Namen)'
    : selection.kind === 'client' && detail.isLoading ? 'Lädt …'
    : 'Kein Lagerkunde gewählt'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Lagerkunde</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => select({ kind: 'new' })} disabled={busy || !canEdit}>
          Neu
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="save" onClick={onSave} disabled={!canSave} primary title="Speichern (Ctrl+S)">
          {save.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || list.isFetching}>
          {list.isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        <ToolbarButton icon="trash" danger onClick={onDelete} disabled={!canDelete}>
          {remove.isPending ? 'Löscht …' : 'Löschen'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      {error && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{error.message}</p>
          {error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detailEntry) => (
                <li key={`${detailEntry.code}-${detailEntry.property ?? ''}-${detailEntry.message}`}>{detailEntry.message}</li>
              ))}
            </ul>
          )}
          {error.isConflict && !outdated && selection.kind === 'client' && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
        </Banner>
      )}
      {outdated && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Der Lagerkunde wurde inzwischen geändert.</p>
          <p className="text-xs">Die eigenen Eingaben beruhen auf dem früheren Stand und sind nicht überschrieben worden.</p>
          <BannerAction onClick={reload} disabled={busy}>
            Aktuellen Stand laden (Eingaben verwerfen)
          </BannerAction>
        </Banner>
      )}
      {recordGone && (
        <Banner
          tone="warning"
          role="status"
          action={
            <BannerAction
              onClick={() => {
                setSelection({ kind: 'none' })
                setLastClient(null)
              }}
            >
              Schliessen
            </BannerAction>
          }
        >
          <p className="font-medium">Der gewählte Lagerkunde ist nicht mehr vorhanden oder nicht im eigenen Sichtbereich.</p>
        </Banner>
      )}
      {detail.error && !recordGone && (
        <Banner tone="error">
          <p className="font-medium">{(detail.error as Error).message}</p>
        </Banner>
      )}

      <Split>
        <SidePane
          as="form"
          scroll
          padded
          className="w-[40%] min-w-[26rem]"
          noValidate
          onSubmit={(event) => {
            event.preventDefault()
            onSave()
          }}
        >
          <PaneTitle>{title}</PaneTitle>
          <ClientForm
            draft={draft}
            onChange={onChange}
            fieldError={fieldError}
            disabled={!isEditable || busy || !canEdit}
            clientId={client?.id ?? null}
            numberHint={client?.numberHint ?? null}
            canReadDistances={canReadDistances}
          />
          <button type="submit" hidden disabled={!canSave} />
        </SidePane>
        <MainPane>
          <ClientList
            data={list.data}
            isLoading={list.isLoading}
            isFetching={list.isFetching}
            error={list.error}
            selectedId={selectedId}
            onSelect={(id) => select({ kind: 'client', id })}
            onSearch={(text) => {
              setSearch(text.trim())
              setPage(1)
            }}
            page={page}
            onPage={setPage}
          />
          <ClientSitesTable
            client={client}
            canEdit={canEdit && !busy}
            canDelete={canRemove && !busy}
            onChanged={(updated) => {
              if (updated !== null) {
                // Nur die Sparten und die Versionsmarke sind neu; eigene Eingaben im Formular bleiben
                // und beruhen ab jetzt auf dem neuen Stand (sonst meldete das Speichern einen Konflikt).
                queryClient.setQueryData(wmsClientQueryKey(updated.id), updated)
                setEditing((current) =>
                  current.key === `client:${updated.id}` ? { ...current, version: updated.version, original: clientDraftOf(updated) } : current,
                )
              }
            }}
          />
        </MainPane>
      </Split>
    </Screen>
  )
}
