import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useEffectEvent, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../../app/screenProps'
import { useScreenRequest } from '../../../../app/useScreenRequest'
import { Badge, Banner, BannerAction, Button, Icon, Label, Panel, Screen, ScreenTitle, Spinner, TabBar, TabButton, TextInput, Toolbar, ToolbarButton, ToolbarSeparator } from '../../../../components/ui'
import { useAuth } from '../../../auth/authContext'
import { customerApi, customerOptionQueryKey } from '../../../customer/customers/customerApi'
import { RentOptionPicker, type RentPickedOption } from '../../rentaccounts/RentOptionPicker'
import { goodCaption, isConflict, messageOf, storageLimits, storagePermissions, type GoodVersion } from '../shared/storageFormat'
import { invalidateAll, staleAfterGoodsChange } from '../shared/storageInvalidation'
import { PdfBanners, usePdfJob } from '../shared/storagePdf'
import { GoodPositionActions, GoodPositionTab } from './GoodPositionTab'
import {
  customerGoodsQueryKey,
  goodsApi,
  goodsByIdsQueryKey,
  goodsListPrintPath,
  goodsListQueryKey,
  newGoodsLock,
  viewOf,
  type CustomerGood,
  type GoodDraft,
  type GoodField,
  type GoodsBatchResult,
  type GoodView,
} from './goodsApi'
import { GoodsListActions, GoodsListTab } from './GoodsListTab'
import { NewGoodsDialog } from './NewGoodsDialog'
import { TransferGoodsDialog } from './TransferGoodsDialog'

// Maske «Güter» (Menüschlüssel `CustomerGoods`; Original `CustomerGoods.resolved.xml`, «Verwaltung der
// Kunden-Güter»; Entwurf Kundenlager 2.7, 5.8, 8.6). Aufbau wie im Original: Werkzeugleiste «Neu · Speichern ·
// Drucken», darunter die Gruppe «Kunde» (Kunden-Nr., Name, «…» öffnet die Maske «Kunde»), darunter die Reiter
// «Liste» (Eingabetabelle, auf dem Server gesucht und geblättert) und «Position» (Formular des gewählten
// Guts). Die Schaltflächen eines Reiters stehen in der Zeile der Reiter.
//
// «Neu» legt die Güter sofort an; sie stehen danach oben in der Liste. Alle anderen Eingaben bleiben bei der
// Maske, bis «Speichern» (Ctrl+S) die geänderten Zeilen in einem Aufruf schickt. Solange Eingaben offen
// sind, sind Blättern und Suchen gesperrt – so geht keine Eingabe verloren. «Löschen» (im Original im Menü
// «Bearbeiten») und «Transfer» gelten für die angehakten Güter, ohne Häkchen für das gewählte; Güter mit
// Bestand an Lager übergeht der Server und die Maske meldet sie mit «Eintrag ist gesperrt!». Rechte prüft
// der Server.
//
// Die Kundenauswahl bietet auch inaktive und gesperrte Kunden, gekennzeichnet (das Original nur aktive,
// `CustomerGoods.resolved.xml:161-167`): Ihre Güter bleiben einsehbar, änderbar und transferierbar. «Neu»
// ist für einen inaktiven Kunden gesperrt, weil der Server für ihn keine Güter anlegt.

type DialogKind = 'new' | 'transfer' | null
type GoodsTab = 'list' | 'position'

/** So viele der soeben angelegten Güter stehen oben in der Liste (ein Aufruf «nach Id»). */
const maxPinned = storageLimits.maxIds

/** Übergangene Güter nach «Löschen» oder «Transfer». */
interface SkippedNotice {
  /** «gelöscht» oder «transferiert». */
  verb: string
  items: GoodsBatchResult['skipped']
}

const countText = (count: number) => `${count} ${count === 1 ? 'Gut' : 'Güter'}`

const versionsOf = (views: readonly GoodView[]): GoodVersion[] => views.map((view) => ({ goodId: view.good.id, expectedVersion: view.good.version }))

export function CustomerGoodsPage({ active, onDirtyChange, request, openScreen }: ScreenProps) {
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  const canEdit = hasPermission(storagePermissions.goodsEdit)
  const canDelete = hasPermission(storagePermissions.goodsDelete)

  // ---- Kunde ----------------------------------------------------------------------------------------
  const [customerId, setCustomerId] = useState<string | null>(null)
  const customerQuery = useQuery({
    queryKey: customerOptionQueryKey(customerId ?? ''),
    queryFn: () => customerApi.option(customerId as string),
    enabled: customerId !== null,
    staleTime: 60_000,
  })
  const customer = customerId === null ? undefined : customerQuery.data
  const customerName = customer === undefined ? (customerQuery.isError ? '(unbekannter Kunde)' : '…') : customer.name || '(ohne Namen)'
  /** Grund, warum «Neu» für diesen Kunden gesperrt ist (inaktiv, gelöscht). */
  const newLock = newGoodsLock(customer)
  const customerMark =
    customer === undefined
      ? null
      : customer.isDeleted
        ? ({ label: 'gelöscht', tone: 'danger' } as const)
        : !customer.isActive
          ? ({ label: 'inaktiv', tone: 'warning' } as const)
          : customer.isBlocked
            ? ({ label: 'gesperrt', tone: 'neutral' } as const)
            : null

  // ---- Liste ----------------------------------------------------------------------------------------
  const [searchText, setSearchText] = useState('')
  const [term, setTerm] = useState('')
  const [page, setPage] = useState(1)
  /** Soeben angelegte Güter: stehen oben, bis geblättert, gesucht oder neu geladen wird. */
  const [pinnedIds, setPinnedIds] = useState<string[]>([])
  const [drafts, setDrafts] = useState<Record<string, GoodDraft>>({})
  const [currentId, setCurrentId] = useState<string | null>(null)
  const [marked, setMarked] = useState<ReadonlySet<string>>(new Set())

  const listQuery = useQuery({
    queryKey: goodsListQueryKey(customerId ?? '', term, page),
    queryFn: () => goodsApi.list(customerId as string, term, page),
    enabled: customerId !== null,
    // Beim Blättern und Suchen bleibt die bisherige Seite stehen – aber nur die desselben Kunden.
    placeholderData: (previous, previousQuery) => (previousQuery?.queryKey[3] === customerId ? previous : undefined),
  })
  const pinnedQuery = useQuery({
    queryKey: goodsByIdsQueryKey(pinnedIds),
    queryFn: () => goodsApi.byIds(pinnedIds),
    enabled: customerId !== null && pinnedIds.length > 0,
  })
  const pageData = customerId === null ? undefined : listQuery.data
  const pinnedData = pinnedIds.length > 0 ? pinnedQuery.data : undefined

  const goods = useMemo<CustomerGood[]>(() => {
    if (customerId === null) {
      return []
    }
    // Ein inzwischen transferiertes Gut gehört nicht mehr in die Liste dieses Kunden.
    const pinned = (pinnedData ?? []).filter((good) => good.customerId === customerId)
    const pinnedSet = new Set(pinned.map((good) => good.id))
    return [...pinned, ...(pageData?.items ?? []).filter((good) => !pinnedSet.has(good.id))]
  }, [customerId, pinnedData, pageData])
  const newIds = useMemo(() => new Set(pinnedIds), [pinnedIds])
  const views = useMemo(() => goods.map((good) => viewOf(good, drafts[good.id])), [goods, drafts])
  const changedViews = useMemo(() => views.filter((view) => view.isChanged), [views])
  const dirty = changedViews.length > 0

  const currentIndex = views.findIndex((view) => view.good.id === currentId)
  const currentView = views[currentIndex] ?? null
  const markedViews = views.filter((view) => marked.has(view.good.id))
  /** Ziel von «Löschen» und «Transfer»: die angehakten Güter, sonst das gewählte. */
  const targets = markedViews.length > 0 ? markedViews : currentView !== null ? [currentView] : []

  // Ohne gültige Wahl ist das erste Gut der Seite gewählt (der Reiter «Position» zeigt es).
  useEffect(() => {
    const first = views[0]
    if (first !== undefined && !views.some((view) => view.good.id === currentId)) {
      setCurrentId(first.good.id)
    }
  }, [views, currentId])

  // Die Suche läuft auf dem Server, kurz nach der letzten Eingabe; sie beginnt auf Seite 1. Solange Eingaben
  // offen sind, wartet sie – sonst verschwänden die geänderten Zeilen aus der Liste.
  useEffect(() => {
    const next = searchText.trim()
    if (next === term || dirty) {
      return
    }
    const timer = window.setTimeout(() => {
      setTerm(next)
      setPage(1)
      setPinnedIds([])
      setMarked(new Set())
    }, 300)
    return () => window.clearTimeout(timer)
  }, [searchText, term, dirty])

  // ---- Zustand der Aktionen -------------------------------------------------------------------------
  const [tab, setTab] = useState<GoodsTab>('list')
  const [dialog, setDialog] = useState<DialogKind>(null)
  const [busy, setBusy] = useState(false)
  const [actionFailure, setActionFailure] = useState<unknown>(null)
  const [dialogFailure, setDialogFailure] = useState<unknown>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [skipped, setSkipped] = useState<SkippedNotice | null>(null)
  const pdf = usePdfJob()

  /** Lädt die Güter neu. */
  const reload = async () => {
    await queryClient.invalidateQueries({ queryKey: customerGoodsQueryKey })
  }

  /**
   * Nach Neu, Speichern, Löschen und Transfer: lädt die Güter neu und verwirft, was die Nachbarmasken davon
   * zeigen – «Kundenlager» (dieselben Güter), «Korrektur» (Güter, Journal der Auslagerung) und «Lager» (Belegung).
   */
  const reloadAfterChange = async () => {
    invalidateAll(queryClient, staleAfterGoodsChange)
    await reload()
  }

  const clearMessages = () => {
    setActionFailure(null)
    setNotice(null)
    setSkipped(null)
  }

  const chooseCustomer = (id: string | null) => {
    if (id === customerId) {
      return
    }
    if (dirty && !window.confirm('Die Liste enthält nicht gespeicherte Änderungen. Verwerfen?')) {
      return
    }
    setSearchText('')
    setTerm('')
    setPage(1)
    setPinnedIds([])
    setDrafts({})
    setMarked(new Set())
    setCurrentId(null)
    clearMessages()
    pdf.reset()
    setCustomerId(id)
  }

  useScreenRequest(request, (incoming) => {
    if (incoming.recordId !== undefined && incoming.recordId !== '') {
      setDialog(null)
      chooseCustomer(incoming.recordId)
    }
  })

  const showPage = (next: number) => {
    setPage(next)
    setPinnedIds([])
    setMarked(new Set())
  }

  const change = (id: string, field: GoodField, text: string) => setDrafts((current) => ({ ...current, [id]: { ...current[id], [field]: text } }))

  // ---- Aktionen -------------------------------------------------------------------------------------
  /** «Speichern» (R-KL-31): alle geänderten Zeilen in einem Aufruf. Liefert, ob danach nichts mehr offen ist. */
  const save = async (): Promise<boolean> => {
    if (!dirty) {
      return true
    }
    if (!canEdit || busy) {
      return false
    }
    const invalid = changedViews.find((view) => view.hasErrors)
    if (invalid !== undefined) {
      setCurrentId(invalid.good.id)
      setNotice(null)
      setActionFailure(new Error(`Bitte zuerst die rot markierten Eingaben berichtigen (${goodCaption(invalid.good)}).`))
      return false
    }
    const rows = changedViews.flatMap((view) => (view.update === null ? [] : [view.update]))
    setBusy(true)
    clearMessages()
    try {
      await goodsApi.update(rows)
      await reloadAfterChange()
      setDrafts({})
      setNotice(`${countText(rows.length)} gespeichert.`)
      return true
    } catch (failure) {
      setActionFailure(failure)
      return false
    } finally {
      setBusy(false)
    }
  }

  /** «Neu»: offene Eingaben zuerst speichern, denn die neuen Güter verschieben die Seiten der Liste. */
  const startNew = async () => {
    if (customerId === null || !canEdit || busy || newLock !== null) {
      return
    }
    if (dirty) {
      if (!window.confirm('Die Liste enthält nicht gespeicherte Änderungen. Zuerst speichern?')) {
        return
      }
      if (!(await save())) {
        return
      }
    }
    setDialogFailure(null)
    setDialog('new')
  }

  /** «Neu» (R-KL-30): legt die Güter an und stellt sie oben in die Liste. */
  const create = async (count: number, isCrate: boolean) => {
    if (customerId === null) {
      return
    }
    setBusy(true)
    setDialogFailure(null)
    clearMessages()
    let ids: string[]
    try {
      ids = await goodsApi.create(customerId, count, isCrate)
    } catch (failure) {
      setDialogFailure(failure)
      setBusy(false)
      return
    }
    // Angelegt: Der Dialog schliesst in jedem Fall, damit dieselben Güter nicht ein zweites Mal entstehen.
    setDialog(null)
    const pinned = ids.slice(0, maxPinned)
    try {
      await reloadAfterChange()
      if (pinned.length > 0) {
        await queryClient.fetchQuery({ queryKey: goodsByIdsQueryKey(pinned), queryFn: () => goodsApi.byIds(pinned) })
      }
    } catch {
      // Die Liste meldet den Ladefehler selbst.
    }
    setPinnedIds(pinned)
    setMarked(new Set())
    setCurrentId(pinned[0] ?? null)
    setTab('list')
    setNotice(ids.length > pinned.length ? `${countText(ids.length)} angelegt; die ersten ${pinned.length} stehen oben, die übrigen in der Liste.` : `${countText(ids.length)} angelegt.`)
    setBusy(false)
  }

  /** Nach «Löschen» und «Transfer»: Meldung, übergangene Güter, Eingaben zu den erledigten Gütern fallen weg. */
  const finishBatch = async (result: GoodsBatchResult, targetIds: readonly string[], doneText: string, verb: string) => {
    const kept = new Set(result.skipped.map((good) => good.id))
    setDrafts((current) => Object.fromEntries(Object.entries(current).filter(([id]) => !targetIds.includes(id) || kept.has(id))))
    setMarked(new Set())
    setNotice(doneText)
    setSkipped(result.skipped.length > 0 ? { verb, items: result.skipped } : null)
    await reloadAfterChange()
  }

  /** «Löschen» (R-KL-32): die angehakten Güter, sonst das gewählte; Güter mit Bestand bleiben. */
  const remove = async () => {
    if (!canDelete || busy || targets.length === 0) {
      return
    }
    const only = targets.length === 1 ? targets[0] : undefined
    if (!window.confirm(only !== undefined ? `Das Gut «${goodCaption(only.good)}» löschen?` : `${targets.length} Güter löschen?`)) {
      return
    }
    setBusy(true)
    clearMessages()
    try {
      const result = await goodsApi.remove(versionsOf(targets))
      await finishBatch(
        result,
        targets.map((view) => view.good.id),
        `${countText(result.done)} gelöscht.`,
        'gelöscht',
      )
    } catch (failure) {
      setActionFailure(failure)
    } finally {
      setBusy(false)
    }
  }

  /** «Güter zu neuem Kunden transferieren» (R-KL-33); Güter mit Bestand bleiben. */
  const transfer = async (target: RentPickedOption) => {
    if (busy || targets.length === 0) {
      return
    }
    setBusy(true)
    setDialogFailure(null)
    clearMessages()
    try {
      const result = await goodsApi.transfer(versionsOf(targets), target.id)
      setDialog(null)
      await finishBatch(
        result,
        targets.map((view) => view.good.id),
        `${countText(result.done)} zu «${target.label}» transferiert.`,
        'transferiert',
      )
    } catch (failure) {
      if (isConflict(failure)) {
        setDialog(null)
        setActionFailure(failure)
      } else {
        setDialogFailure(failure)
      }
    } finally {
      setBusy(false)
    }
  }

  /** «Drucken»: Güterliste des Kunden als PDF in einem neuen Reiter (gespeicherter Stand). */
  const print = () => {
    if (customerId !== null) {
      pdf.start('Güterliste', goodsListPrintPath(customerId), 'Gueterliste.pdf')
    }
  }

  const refresh = () => {
    if (customerId === null) {
      return
    }
    if (dirty && !window.confirm('Die nicht gespeicherten Änderungen verwerfen und neu laden?')) {
      return
    }
    setDrafts({})
    setPinnedIds([])
    setMarked(new Set())
    clearMessages()
    void customerQuery.refetch()
    void reload()
  }

  /** Nach einem Konflikt: neu laden; die Eingaben bleiben für den nächsten Versuch. */
  const reloadAfterConflict = () => {
    setActionFailure(null)
    void reload()
  }

  const openCustomer = () => {
    if (customerId === null) {
      return
    }
    const result = openScreen?.('Customer', { recordId: customerId })
    if (result !== undefined && result !== 'opened') {
      setNotice(result === 'denied' ? 'Die Maske «Kunde» ist für Sie nicht freigegeben.' : 'Die Maske «Kunde» steht nicht zur Verfügung.')
    }
  }

  // ---- Speichern (Ctrl+S), ungespeicherte Eingaben --------------------------------------------------
  const onSaveKey = useEffectEvent(() => void save())
  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && !event.altKey && event.key.toLowerCase() === 's') {
        event.preventDefault()
        if (dialog === null) {
          onSaveKey()
        }
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active, dialog])

  useEffect(() => {
    onDirtyChange?.(dirty)
  }, [dirty, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])

  // ---- Anzeige --------------------------------------------------------------------------------------
  const loaded = customerId !== null
  const loading = loaded && (listQuery.isLoading || (pinnedIds.length > 0 && pinnedQuery.isLoading))
  /** Während eine andere Seite lädt, steht noch die bisherige da: Ihre Felder sind so lange gesperrt. */
  const locked = busy || (loaded && listQuery.isPlaceholderData)
  const conflict = isConflict(actionFailure)
  const listError = loaded ? (listQuery.error ?? (pinnedIds.length > 0 ? pinnedQuery.error : null)) : null
  const customerError = loaded ? customerQuery.error : null
  const invalidCount = changedViews.filter((view) => view.hasErrors).length
  const transferTitle = !canEdit
    ? 'Verlangt das Recht «Güter ändern».'
    : dirty
      ? 'Zuerst speichern.'
      : targets.length === 0
        ? 'Bitte zuerst Güter anhaken oder ein Gut wählen.'
        : `${countText(targets.length)} zu einem anderen Kunden transferieren`
  const shownSkipped = skipped?.items.slice(0, 8) ?? []

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Güter</ScreenTitle>
        <ToolbarButton
          icon="plus"
          onClick={() => void startNew()}
          disabled={!loaded || !canEdit || busy || newLock !== null}
          title={!canEdit ? 'Verlangt das Recht «Güter ändern».' : !loaded ? 'Bitte zuerst einen Kunden wählen.' : (newLock ?? 'Neue Güter für den Kunden anlegen')}
        >
          Neu
        </ToolbarButton>
        <ToolbarButton icon="save" primary={dirty && canEdit} onClick={() => void save()} disabled={!dirty || !canEdit || busy} title="Speichern (Ctrl+S)">
          Speichern
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="print" onClick={print} disabled={!loaded || pdf.busy} title="Güterliste des Kunden als PDF (gespeicherter Stand)">
          {pdf.busy ? 'Erstellt …' : 'Drucken'}
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton
          icon="trash"
          danger
          onClick={() => void remove()}
          disabled={!loaded || !canDelete || busy || targets.length === 0}
          title={!canDelete ? 'Verlangt das Recht «Güter löschen».' : targets.length === 0 ? 'Bitte zuerst Güter anhaken oder ein Gut wählen.' : `${countText(targets.length)} löschen`}
        >
          Löschen
        </ToolbarButton>
        <ToolbarButton icon="refresh" onClick={refresh} disabled={!loaded || busy || listQuery.isFetching}>
          {listQuery.isFetching && !listQuery.isLoading ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        <div className="ml-auto flex min-w-0 items-center gap-3 text-xs text-ink-subtle">
          {busy && <Spinner />}
          {notice !== null && (
            <span className="truncate text-ink-muted" role="status" title={notice}>
              {notice}
            </span>
          )}
          {dirty && (
            <span className="shrink-0 font-medium text-warning-text">
              {`${changedViews.length} ${changedViews.length === 1 ? 'Zeile' : 'Zeilen'} nicht gespeichert`}
              {invalidCount > 0 && `, ${invalidCount} fehlerhaft`}
            </span>
          )}
          {!canEdit && (
            <span className="inline-flex shrink-0 items-center gap-1.5">
              <Icon name="lock" size={14} />
              Nur Lesen
            </span>
          )}
        </div>
      </Toolbar>

      {customerError && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={() => void customerQuery.refetch()}>Erneut laden</BannerAction>}>
          <p className="font-medium">{`Der Kunde lässt sich nicht laden: ${messageOf(customerError)}`}</p>
        </Banner>
      )}
      {actionFailure !== null && (
        <Banner
          tone={conflict ? 'warning' : 'error'}
          role="alert"
          action={conflict ? <BannerAction onClick={reloadAfterConflict}>Neu laden</BannerAction> : <BannerAction onClick={() => setActionFailure(null)}>Schliessen</BannerAction>}
        >
          <p className="font-medium">{conflict ? 'Die Daten wurden inzwischen geändert. Bitte neu laden und die Aktion wiederholen.' : messageOf(actionFailure)}</p>
        </Banner>
      )}
      {skipped !== null && (
        <Banner tone="warning" role="alert" action={<BannerAction onClick={() => setSkipped(null)}>Schliessen</BannerAction>}>
          <p className="font-medium">{`Eintrag ist gesperrt! ${countText(skipped.items.length)} mit Bestand an Lager ${skipped.items.length === 1 ? 'wurde' : 'wurden'} nicht ${skipped.verb}.`}</p>
          <p className="mt-0.5 text-xs">
            {shownSkipped.map((good) => goodCaption(good)).join(' · ')}
            {skipped.items.length > shownSkipped.length && ` · und ${skipped.items.length - shownSkipped.length} weitere`}
          </p>
        </Banner>
      )}
      <PdfBanners job={pdf} />

      {/* ---- Gruppe «Kunde»: Kunden-Nr., Name, «…» ---- */}
      <Panel as="section" aria-label="Kunde">
        <div className="flex flex-wrap items-start gap-x-2 gap-y-1.5">
          <Label htmlFor="goods-customer-number" className="mr-1">
            Kunde
          </Label>
          <TextInput
            id="goods-customer-number"
            aria-label="Kunden-Nr."
            title="Kunden-Nr."
            placeholder="Kunden-Nr."
            className="w-28 text-right tabular-nums"
            readOnly
            value={customer !== undefined && customer.number > 0 ? String(customer.number) : ''}
          />
          {/* Ohne Kunde nimmt die Suche den Platz; der gewählte Kunde steht kompakt vor «…». */}
          <div className={customerId === null ? 'max-w-[36rem] min-w-[16rem] flex-1' : 'max-w-[36rem] min-w-0'}>
            <RentOptionPicker
              inputId="goods-customer-name"
              label="Kunde"
              placeholder="Name oder Kunden-Nr."
              emptyText="Kein Kunde gefunden."
              queryKey={[...customerGoodsQueryKey, 'customer-options']}
              disabled={busy}
              search={async (searchTerm) => {
                const found = await customerApi.options({ search: searchTerm, includeInactive: true, includeBlocked: true, pageSize: 20 })
                return found.items.map((entry) => ({
                  id: entry.id,
                  label: `${entry.number > 0 ? `${entry.number} ` : ''}${entry.name || '(ohne Namen)'}`,
                  detail: entry.isBlocked ? 'gesperrt' : !entry.isActive ? 'inaktiv' : undefined,
                }))
              }}
              value={customerId === null ? null : { id: customerId, label: customerName }}
              onChange={(next) => chooseCustomer(next?.id ?? null)}
            />
          </div>
          <Button aria-label="Maske «Kunde» öffnen" title="Maske «Kunde» öffnen" disabled={!loaded || openScreen === undefined} onClick={openCustomer}>
            …
          </Button>
          {customerMark !== null && (
            <div className="flex min-h-8 items-center">
              <Badge tone={customerMark.tone} title={newLock ?? 'Der Kunde ist gesperrt.'}>
                {customerMark.label}
              </Badge>
            </div>
          )}
        </div>
      </Panel>

      {/* ---- Liste | Position ---- */}
      <section aria-label="Güter des Kunden" className="flex min-h-0 flex-1 flex-col">
        <TabBar>
          <TabButton tab="list" current={tab} onSelect={setTab}>
            Liste
          </TabButton>
          <TabButton tab="position" current={tab} onSelect={setTab}>
            Position
          </TabButton>
          <div className="flex min-w-0 flex-1 flex-wrap items-center gap-2 py-1">
            {tab === 'list' ? (
              <GoodsListActions
                loaded={loaded}
                page={page}
                totalPages={pageData?.totalPages ?? 1}
                totalCount={pageData?.totalCount ?? null}
                fetching={listQuery.isFetching}
                onPage={showPage}
                search={searchText}
                onSearch={setSearchText}
                lockedByChanges={dirty}
                targetCount={targets.length}
                canTransfer={loaded && canEdit && !dirty && !busy}
                transferTitle={transferTitle}
                onTransfer={() => {
                  setDialogFailure(null)
                  setDialog('transfer')
                }}
              />
            ) : (
              <GoodPositionActions index={currentIndex} count={views.length} onStep={(index) => setCurrentId(views[index]?.good.id ?? null)} />
            )}
          </div>
        </TabBar>
        {tab === 'list' ? (
          <GoodsListTab
            rows={views}
            newIds={newIds}
            loaded={loaded}
            loading={loading}
            errorText={listError ? messageOf(listError) : null}
            searching={term !== ''}
            canEdit={canEdit}
            busy={locked}
            currentId={currentId}
            marked={marked}
            onCurrent={setCurrentId}
            onToggle={(id, on) =>
              setMarked((current) => {
                const next = new Set(current)
                if (on) {
                  next.add(id)
                } else {
                  next.delete(id)
                }
                return next
              })
            }
            onToggleAll={(on) => setMarked(on ? new Set(views.map((view) => view.good.id)) : new Set())}
            onChange={change}
            onOpenPosition={(id) => {
              setCurrentId(id)
              setTab('position')
            }}
          />
        ) : (
          <GoodPositionTab view={currentView} loaded={loaded} loading={loading} canEdit={canEdit} busy={locked} onChange={change} />
        )}
      </section>

      {dialog === 'new' && loaded && <NewGoodsDialog customerName={customerName} busy={busy} failure={dialogFailure} onCancel={() => setDialog(null)} onConfirm={(count, isCrate) => void create(count, isCrate)} />}
      {dialog === 'transfer' && customerId !== null && targets.length > 0 && (
        <TransferGoodsDialog
          customer={{ id: customerId, label: customerName }}
          goodCount={targets.length}
          busy={busy}
          failure={dialogFailure}
          onCancel={() => setDialog(null)}
          onConfirm={(target) => void transfer(target)}
        />
      )}
    </Screen>
  )
}
