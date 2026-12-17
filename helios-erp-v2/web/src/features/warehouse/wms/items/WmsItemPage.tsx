import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../../app/screenProps'
import { useScreenRequest } from '../../../../app/useScreenRequest'
import {
  Banner,
  BannerAction,
  Bar,
  ListMessage,
  Screen,
  ScreenTitle,
  TabBar,
  TabButton,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  ToolbarStatus,
} from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { useAuth } from '../../../auth/authContext'
import { wmsClientApi, wmsClientLimits, wmsClientListQueryKey } from '../clients/wmsClientApi'
import { ClientFilter } from '../shared/ClientFilter'
import { useLastClient } from '../shared/useLastClient'
import { wmsClientLabel } from '../shared/wmsFormat'
import { buildItemInput, emptyItemDraft, type ItemDraft, type ItemFieldErrors, itemDraftOf, itemInputIdOf } from './itemDraft'
import { defaultItemFilter, type ItemFilter, ItemFilterDialog } from './ItemFilterDialog'
import { ItemGeneralTab } from './ItemGeneralTab'
import { ItemListTab } from './ItemListTab'
import { ItemPrintMenu } from './ItemPrintMenu'
import { ItemSerialsTab, type SerialHighlight } from './ItemSerialsTab'
import { SerialSearchDialog } from './SerialSearchDialog'
import { type WmsItem, type WmsItemInput, type WmsItemSearch, wmsItemApi, wmsItemQueryKey, wmsItemsQueryKey } from './wmsItemApi'

// Maske «Kundenartikel» (Schlüssel `WmsItem`; Original «Artikel» des WMS, `WCTX/Item`, Fenster 1120 × 840).
// Werkzeugleiste (Neu, Speichern, Löschen, Drucken ▾, Filter F4, Filter zurücksetzen Umschalt+F4,
// «Seriennummer suchen» F3, Aktualisieren), Zeile «Lagerkunde» (zuletzt gewählter je Benutzer), Reiter
// «Allgemein», «Artikel Seriennummern», «Liste» (Entwurf 2.3, 2.12; Regeln WR-M10 bis WR-M19). Der
// Lagerkunde eines Artikels ist nach dem Anlegen fest (WR-M10, A-139): wer falsch zugeordnet hat, löscht
// den Artikel und legt ihn neu an. Rechte `warehouse.wms.items.*`; der Server prüft sie.

type Tab = 'general' | 'serials' | 'list'
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'item'; id: string }

interface Editing {
  key: string
  /** Versionsmarke des geladenen Artikels; -1, solange nichts geladen ist. */
  version: number
  original: ItemDraft
  draft: ItemDraft
}

const noFieldErrors: ItemFieldErrors = {}
const pageSize = 50
const clientListSearch = { pageSize: wmsClientLimits.pageSize } as const
const discardQuestion = 'Die Änderungen sind noch nicht gespeichert. Verwerfen?'

const keyOf = (selection: Selection, clientId: string | null): string =>
  selection.kind === 'item' ? `item:${selection.id}` : `${selection.kind}:${clientId ?? '-'}`

const sameDraft = (a: ItemDraft, b: ItemDraft): boolean => JSON.stringify(a) === JSON.stringify(b)

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

interface SaveJob {
  id: string | null
  clientId: string
  version: number
  input: WmsItemInput
}

export function WmsItemPage({ active, onDirtyChange, request }: ScreenProps) {
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('warehouse.wms.items.edit')
  const canRemove = hasPermission('warehouse.wms.items.delete')
  const [clientId, setClientId] = useLastClient('WmsItem')
  const [tab, setTab] = useState<Tab>('general')

  // ---- Liste der Artikel des Lagerkunden (Reiter «Liste» und linke Liste der Seriennummern) ----
  const [filter, setFilter] = useState<ItemFilter>(defaultItemFilter)
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const listSearch = useMemo<WmsItemSearch | null>(
    () => (clientId === null ? null : { clientId, search: search === '' ? undefined : search, onlyActive: filter.onlyActive || undefined, page, pageSize }),
    [clientId, search, filter.onlyActive, page],
  )
  const list = useQuery({
    queryKey: [...wmsItemsQueryKey, 'list', listSearch],
    queryFn: () => wmsItemApi.list(listSearch ?? { clientId: '' }),
    enabled: listSearch !== null,
    placeholderData: keepPreviousData,
  })
  const listData = listSearch !== null ? list.data : undefined

  const clients = useQuery({ queryKey: wmsClientListQueryKey(clientListSearch), queryFn: () => wmsClientApi.list(clientListSearch), staleTime: 60_000 })

  // ---- gewählter Artikel ----
  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [autoPickFor, setAutoPickFor] = useState<string | null>(null)
  // Ohne gewählten Artikel füllt die erste Zeile der Liste das Formular (wie das Original nach dem Laden).
  const firstRow = listData?.items[0]
  if (selection.kind === 'none' && firstRow !== undefined && autoPickFor !== clientId) {
    setAutoPickFor(clientId)
    setSelection({ kind: 'item', id: firstRow.id })
  }
  const selectedId = selection.kind === 'item' ? selection.id : null
  const detail = useQuery({
    queryKey: wmsItemQueryKey(selectedId ?? ''),
    queryFn: () => wmsItemApi.get(selectedId ?? ''),
    enabled: selectedId !== null,
    retry: false,
  })
  const item: WmsItem | null = selectedId !== null && detail.data?.id === selectedId ? detail.data : null
  const recordGone = selectedId !== null && detail.error instanceof ApiError && detail.error.status === 404
  /** Treffer aus «Seriennummer suchen»: der Reiter «Artikel Seriennummern» zeigt ihn beim Artikel des Treffers. */
  const [highlight, setHighlight] = useState<SerialHighlight | null>(null)

  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<ItemFieldErrors>(noFieldErrors)
  const [dialog, setDialog] = useState<'none' | 'filter' | 'serialSearch'>('none')
  const [printRequest, setPrintRequest] = useState(0)

  // ---- Bearbeitung ----
  const loadedVersion = selection.kind === 'item' ? (item?.version ?? -1) : 0
  const key = keyOf(selection, clientId)
  const [storedEditing, setEditing] = useState<Editing>(() => ({ key: '', version: 0, original: emptyItemDraft(), draft: emptyItemDraft() }))
  let editing = storedEditing
  if (editing.key !== key || (editing.version !== loadedVersion && sameDraft(editing.draft, editing.original))) {
    const fresh = item !== null ? itemDraftOf(item) : emptyItemDraft()
    editing = { key, version: loadedVersion, original: fresh, draft: fresh }
    setEditing(editing)
  }
  const draft = editing.draft
  const isNew = selection.kind === 'new'
  const isEditable = isNew || item !== null
  const isDirty = isEditable && (isNew || !sameDraft(editing.draft, editing.original))
  const outdated = selection.kind === 'item' && editing.version !== loadedVersion && editing.version !== -1

  const confirmDiscard = useCallback(() => !isDirty || window.confirm(discardQuestion), [isDirty])
  const resetMessages = () => {
    setError(null)
    setFieldErrors(noFieldErrors)
  }

  const select = useCallback(
    (next: Selection) => {
      if (!confirmDiscard()) {
        return false
      }
      setError(null)
      setFieldErrors(noFieldErrors)
      setEditing((current) => ({ ...current, draft: current.original }))
      setSelection(next)
      return true
    },
    [confirmDiscard],
  )

  const changeClient = useCallback(
    (id: string | null, next: Selection = { kind: 'none' }) => {
      if (!confirmDiscard()) {
        return false
      }
      setError(null)
      setFieldErrors(noFieldErrors)
      setClientId(id)
      setSearch('')
      setPage(1)
      setHighlight(null)
      setAutoPickFor(next.kind === 'none' ? null : id)
      setSelection(next)
      return true
    },
    [confirmDiscard, setClientId],
  )

  /** Öffnet einen Artikel, auch eines anderen Lagerkunden (Aufruf aus einer anderen Maske, Seriennummernsuche). */
  const openItem = useCallback(
    async (id: string, nextTab: Tab) => {
      try {
        const loaded = await queryClient.fetchQuery({ queryKey: wmsItemQueryKey(id), queryFn: () => wmsItemApi.get(id) })
        const done = loaded.clientId === clientId ? select({ kind: 'item', id }) : changeClient(loaded.clientId, { kind: 'item', id })
        if (done) {
          setTab(nextTab)
        }
      } catch (failure) {
        setError(toApiError(failure))
      }
    },
    [queryClient, clientId, select, changeClient],
  )

  useScreenRequest(request, (next) => {
    if (next.action === 'new') {
      if (clientId !== null && select({ kind: 'new' })) {
        setTab('general')
      }
    } else if (next.recordId !== undefined) {
      void openItem(next.recordId, 'general')
    }
  })

  const applySaved = (saved: WmsItem) => {
    queryClient.setQueryData(wmsItemQueryKey(saved.id), saved)
    void queryClient.invalidateQueries({ queryKey: [...wmsItemsQueryKey, 'list'] })
    resetMessages()
    setSelection({ kind: 'item', id: saved.id })
    const fresh = itemDraftOf(saved)
    setEditing({ key: `item:${saved.id}`, version: saved.version, original: fresh, draft: fresh })
  }

  const save = useMutation({
    mutationFn: (job: SaveJob) => (job.id === null ? wmsItemApi.create(job.clientId, job.input) : wmsItemApi.update(job.id, job.clientId, job.version, job.input)),
    onSuccess: applySaved,
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async (job: { id: string; version: number }) => {
      await wmsItemApi.remove(job.id, job.version)
      return job.id
    },
    onSuccess: (id) => {
      queryClient.removeQueries({ queryKey: wmsItemQueryKey(id) })
      void queryClient.invalidateQueries({ queryKey: [...wmsItemsQueryKey, 'list'] })
      resetMessages()
      // Nicht gleich die erste Zeile wählen: die Liste kann den gelöschten Artikel noch zeigen.
      setAutoPickFor(clientId)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit && clientId !== null
  const canDelete = item !== null && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    if (!canSave) {
      return
    }
    // Ein neuer Artikel gehört dem Lagerkunden der Kopfzeile; ein gespeicherter behält seinen (WR-M10).
    const owner = selection.kind === 'item' ? item?.clientId : clientId
    if (owner === undefined || owner === null) {
      return
    }
    const { errors, input } = buildItemInput(editing.draft, item)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined || input === null) {
      setError(null)
      setTab('general')
      window.setTimeout(() => document.getElementById(itemInputIdOf[firstInvalid ?? ''] ?? '')?.focus(), 0)
      return
    }
    startSave({ id: selection.kind === 'item' ? selection.id : null, clientId: owner, version: editing.version, input })
  }, [canSave, selection, item, clientId, editing, startSave])

  const onDelete = () => {
    if (item === null || !canDelete) {
      return
    }
    if (window.confirm(`Soll der Kundenartikel «${item.number} ${item.name.de}» gelöscht werden?`)) {
      remove.mutate({ id: item.id, version: item.version })
    }
  }

  const reload = () => {
    resetMessages()
    setEditing((current) => ({ ...current, draft: current.original }))
    if (selection.kind === 'new') {
      setSelection({ kind: 'none' })
    }
    void list.refetch()
    if (selectedId !== null) {
      void detail.refetch()
    }
  }

  const onRefresh = () => {
    if (confirmDiscard()) {
      reload()
    }
  }

  const applyFilter = (next: ItemFilter) => {
    setDialog('none')
    setFilter(next)
    setPage(1)
  }

  // Tasten des Originals: Ctrl+S Speichern, Ctrl+P Drucken, F3 Seriennummer suchen, F4 Filter, Umschalt+F4 Filter zurücksetzen.
  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      const ctrl = event.ctrlKey || event.metaKey
      if (ctrl && event.key.toLowerCase() === 's') {
        event.preventDefault()
        onSave()
      } else if (ctrl && event.key.toLowerCase() === 'p') {
        event.preventDefault()
        setPrintRequest((count) => count + 1)
      } else if (event.key === 'F3' && !ctrl) {
        event.preventDefault()
        setDialog('serialSearch')
      } else if (event.key === 'F4' && !ctrl && clientId !== null) {
        event.preventDefault()
        if (event.shiftKey) {
          setFilter(defaultItemFilter)
          setPage(1)
        } else {
          setDialog('filter')
        }
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active, onSave, clientId])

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

  const onChange = (patch: Partial<ItemDraft>) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, ...patch } }))
    const touched = Object.keys(patch).map((name) => (name === 'quantityInBox' ? 'QuantityPerBox' : name.charAt(0).toUpperCase() + name.slice(1)))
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
  // Meldungen des Servers tragen den Feldnamen mit «Input.» davor, bei Texten mit «.De» dahinter.
  const fieldError = (property: string) =>
    fieldErrors[property] ?? error?.messageFor(property) ?? error?.messageFor(`Input.${property}`) ?? error?.messageFor(`Input.${property}.De`)

  const ownerId = item?.clientId ?? clientId
  const owner = clients.data?.items.find((entry) => entry.id === ownerId)
  const ownerLabel = owner !== undefined ? wmsClientLabel(owner) : ownerId === null ? '' : '(Lagerkunde nicht in der Liste)'
  const clientChangeRejected = error?.code === 'wms.item.client_change_not_allowed'
  const filterActive = filter.onlyActive

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Kundenartikel</ScreenTitle>
        <ToolbarButton
          icon="plus"
          disabled={busy || !canEdit || clientId === null}
          onClick={() => {
            if (select({ kind: 'new' })) {
              setTab('general')
            }
          }}
        >
          Neu
        </ToolbarButton>
        <ToolbarButton icon="save" primary onClick={onSave} disabled={!canSave} title="Speichern (Ctrl+S)">
          {save.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarButton icon="trash" danger onClick={onDelete} disabled={!canDelete}>
          {remove.isPending ? 'Löscht …' : 'Löschen'}
        </ToolbarButton>
        <ToolbarSeparator />
        <ItemPrintMenu
          clientId={clientId}
          item={item !== null ? { id: item.id, number: item.number, name: item.name.de } : null}
          onSerialLabels={() => setTab('serials')}
          openRequest={printRequest}
        />
        <ToolbarSeparator />
        <ToolbarButton icon="filter" onClick={() => setDialog('filter')} disabled={clientId === null} title="Filter (F4)" primary={filterActive}>
          Filter
        </ToolbarButton>
        <ToolbarButton
          icon="close"
          onClick={() => applyFilter(defaultItemFilter)}
          disabled={clientId === null || !filterActive}
          title="Filter zurücksetzen (Umschalt+F4)"
        >
          Filter zurücksetzen
        </ToolbarButton>
        <ToolbarButton icon="search" onClick={() => setDialog('serialSearch')} title="Seriennummer suchen (F3)">
          Seriennummer suchen
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || clientId === null}>
          Aktualisieren
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      <Bar>
        <ClientFilter value={clientId} onChange={(id) => void changeClient(id)} disabled={busy} />
        {filterActive && <span className="text-xs text-ink-muted">Filter: nur aktive Artikel</span>}
      </Bar>

      {error && (
        <Banner tone="error" role="alert">
          <p className="font-medium">
            {clientChangeRejected ? 'Der Lagerkunde eines Kundenartikels lässt sich nach dem Anlegen nicht ändern. Bitte den Artikel löschen und neu anlegen.' : error.message}
          </p>
          {error.isConflict && !outdated && selection.kind === 'item' && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
        </Banner>
      )}
      {outdated && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Der Kundenartikel wurde inzwischen geändert. Ihre Eingaben beruhen auf dem früheren Stand.</p>
          <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>
        </Banner>
      )}
      {recordGone && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Der gewählte Kundenartikel ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
        </Banner>
      )}
      {detail.error && !recordGone && (
        <Banner tone="error">
          <p className="font-medium">{(detail.error as Error).message}</p>
        </Banner>
      )}

      <TabBar aria-label="Bereiche des Kundenartikels">
        <TabButton tab="general" current={tab} onSelect={setTab}>
          Allgemein
        </TabButton>
        <TabButton tab="serials" current={tab} onSelect={setTab}>
          Artikel Seriennummern
        </TabButton>
        <TabButton tab="list" current={tab} onSelect={setTab}>
          Liste
        </TabButton>
      </TabBar>

      {clientId === null ? (
        <ListMessage>Bitte einen Lagerkunden wählen.</ListMessage>
      ) : tab === 'general' ? (
        <form
          className="flex min-h-0 flex-1 flex-col"
          noValidate
          onSubmit={(event) => {
            event.preventDefault()
            onSave()
          }}
        >
          {!isEditable && selection.kind === 'item' && detail.isLoading && <ListMessage loading>Lädt …</ListMessage>}
          {selection.kind === 'none' && !list.isLoading && (listData?.items.length ?? 0) === 0 && (
            <ListMessage>Dieser Lagerkunde hat noch keinen Kundenartikel{filterActive ? ' (Filter: nur aktive)' : ''}.</ListMessage>
          )}
          <ItemGeneralTab
            clientId={ownerId ?? clientId}
            clientLabel={ownerLabel}
            item={item}
            draft={draft}
            onChange={onChange}
            fieldError={fieldError}
            disabled={!isEditable || busy || !canEdit}
            canEdit={canEdit}
            onItemChanged={(updated) => {
              queryClient.setQueryData(wmsItemQueryKey(updated.id), updated)
              // Ein Bild ändert die Versionsmarke: offene Eingaben bleiben, beruhen nun auf dem neuen Stand.
              setEditing((current) => (current.key === `item:${updated.id}` ? { ...current, version: updated.version } : current))
            }}
          />
          <button type="submit" hidden disabled={!canSave} />
        </form>
      ) : tab === 'serials' ? (
        <ItemSerialsTab
          items={listData}
          itemsLoading={list.isLoading}
          itemsFetching={list.isFetching}
          itemPage={page}
          onItemPage={setPage}
          selectedItemId={selectedId}
          onSelectItem={(id) => void select({ kind: 'item', id })}
          highlight={highlight}
          onClearHighlight={() => setHighlight(null)}
          canMarkPrinted={canEdit}
          onSearchSerial={() => setDialog('serialSearch')}
        />
      ) : (
        <ItemListTab
          data={listData}
          isLoading={list.isLoading}
          isFetching={list.isFetching}
          error={list.error}
          selectedId={selectedId}
          onSelect={(id) => void select({ kind: 'item', id })}
          onOpen={(id) => {
            if (select({ kind: 'item', id })) {
              setTab('general')
            }
          }}
          search={search}
          onSearch={(text) => {
            setSearch(text.trim())
            setPage(1)
          }}
          page={page}
          onPage={setPage}
        />
      )}

      {dialog === 'filter' && <ItemFilterDialog filter={filter} onApply={applyFilter} onClose={() => setDialog('none')} />}
      {dialog === 'serialSearch' && (
        <SerialSearchDialog
          onClose={() => setDialog('none')}
          onOpen={(serial) => {
            setDialog('none')
            setHighlight({ itemId: serial.itemId, number: serial.number })
            void openItem(serial.itemId, 'serials')
          }}
        />
      )}
    </Screen>
  )
}
