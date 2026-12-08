import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useEffectEvent, useMemo, useRef, useState, type ReactNode } from 'react'
import type { ScreenProps } from '../../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Bar,
  Button,
  Icon,
  LinkButton,
  ListMessage,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
  SearchInput,
  Spinner,
  Table,
  TableHead,
  Td,
  TextInput,
  Th,
  Toolbar,
  ToolbarButton,
  Tr,
} from '../../../../components/ui'
import { formatDate } from '../../../../lib/format'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { useAuth } from '../../../auth/authContext'
import { formatDossierNumber } from '../../../project/dossiers/dossierApi'
import { formatInstantDate, formatInstantTime, formatQuantity, goodCaption, isConflict, labelText, matchesTerm, messageOf, movementLabel, storageLimits, storagePermissions } from '../shared/storageFormat'
import { customerStorageQueryKey } from '../storage/customerStorageApi'
import { correctionApi, correctionLimits, correctionLoadQueryKey, goodsCorrectionsQueryKey, journalViewOf, type CorrectionJournalRow, type JournalDraft, type JournalView } from './correctionApi'
import { CorrectionSearchDialog, emptyCorrectionSearchForm, type CorrectionSearchForm } from './CorrectionSearchDialog'

// Maske «Kunden-Güter Buchungen korrigieren» (Menüschlüssel `CustomerGoodsCorrBooking`; Original
// `CustomerGoodsCorrBooking.resolved.xml`, «Güter Korrektur»; Entwurf Kundenlager 2.7, 5.9, 8.6). Aufbau wie
// im Original: drei Tabellen übereinander – oben die Lagermiete je Auftrag und Artikel, in der Mitte die
// geladenen Güter, unten das Journal des gewählten Guts mit «Speichern» in seiner Leiste.
//
// Geladen wird über «Suchen» (F3): Treffer anhaken, «Ok». Im Journal sind nur «Datum (Valuta)» und «Text»
// änderbar (A-KL-09); «Speichern» (Ctrl+S) schickt die geänderten Zeilen aller geladenen Güter in einem
// Aufruf – nur diese, das Gut selbst bleibt unverändert (berichtigt F-KL-17). Mengen, Lagerorte und Typ
// lassen sich nie ändern. Rechte und Bereich prüft der Server.

/** So viele Journalzeilen eines Guts zeigt die Tabelle höchstens; die Schnellsuche grenzt ein. */
const maxShownRows = 500

interface AreaProps {
  label: string
  /** Anteil an der Höhe (`grow-[…]`). */
  grow: string
  bar?: ReactNode
  children: ReactNode
}

/** Einer der drei Bereiche: wahlweise eine Leiste, darunter die Tabelle mit eigenem Rollbalken. */
function Area({ label, grow, bar, children }: AreaProps) {
  return (
    <section aria-label={label} className={`flex min-h-0 basis-0 flex-col border-b border-line ${grow}`}>
      {bar}
      <ScrollArea>{children}</ScrollArea>
    </section>
  )
}

const countText = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`

export function GoodsCorrectionPage({ active, onDirtyChange, openScreen }: ScreenProps) {
  const queryClient = useQueryClient()
  const { hasPermission, session } = useAuth()
  const canEdit = hasPermission(storagePermissions.correctionsEdit)

  // ---- Geladene Güter -------------------------------------------------------------------------------
  const [goodIds, setGoodIds] = useState<string[]>([])
  const loadQuery = useQuery({
    queryKey: correctionLoadQueryKey(goodIds),
    queryFn: () => correctionApi.load(goodIds),
    enabled: goodIds.length > 0,
  })
  const data = goodIds.length > 0 ? loadQuery.data : undefined
  const loaded = goodIds.length > 0

  const [selectedGoodId, setSelectedGoodId] = useState<string | null>(null)
  const [drafts, setDrafts] = useState<Record<string, JournalDraft>>({})
  const [journalSearch, setJournalSearch] = useState('')
  const [dialogOpen, setDialogOpen] = useState(false)
  const [searchForm, setSearchForm] = useState<CorrectionSearchForm | null>(null)
  const [busy, setBusy] = useState(false)
  const [actionFailure, setActionFailure] = useState<unknown>(null)
  const [notice, setNotice] = useState<string | null>(null)

  const goods = useMemo(() => data?.goods ?? [], [data])
  const selectedGood = goods.find((good) => good.id === selectedGoodId) ?? null

  // Ohne gültige Wahl ist das erste Gut gewählt: Das Journal zeigt immer ein Gut.
  useEffect(() => {
    const first = goods[0]
    if (first !== undefined && !goods.some((good) => good.id === selectedGoodId)) {
      setSelectedGoodId(first.id)
    }
  }, [goods, selectedGoodId])

  // ---- Journal und Eingaben -------------------------------------------------------------------------
  const journalByGood = useMemo(() => {
    const map = new Map<string, CorrectionJournalRow[]>()
    for (const row of data?.journal ?? []) {
      const list = map.get(row.goodId)
      if (list === undefined) {
        map.set(row.goodId, [row])
      } else {
        list.push(row)
      }
    }
    return map
  }, [data])
  const rowsById = useMemo(() => new Map((data?.journal ?? []).map((row) => [row.id, row])), [data])

  /** Geänderte Journalzeilen aller geladenen Güter. */
  const changedViews = useMemo(
    () =>
      Object.entries(drafts).flatMap(([id, draft]) => {
        const row = rowsById.get(id)
        if (row === undefined) {
          return []
        }
        const view = journalViewOf(row, draft)
        return view.isChanged ? [view] : []
      }),
    [drafts, rowsById],
  )
  const dirty = changedViews.length > 0
  const changedByGood = useMemo(() => {
    const map = new Map<string, number>()
    for (const view of changedViews) {
      map.set(view.row.goodId, (map.get(view.row.goodId) ?? 0) + 1)
    }
    return map
  }, [changedViews])

  const goodJournal = useMemo(() => (selectedGoodId === null ? [] : (journalByGood.get(selectedGoodId) ?? [])), [journalByGood, selectedGoodId])
  const matchingJournal = useMemo(
    () => goodJournal.filter((row) => matchesTerm(journalSearch, [movementLabel(row.movement), row.text, drafts[row.id]?.text, row.fromPath, row.toPath, formatDate(row.valueDate)])),
    [goodJournal, journalSearch, drafts],
  )
  const journalViews = useMemo<JournalView[]>(() => matchingJournal.slice(0, maxShownRows).map((row) => journalViewOf(row, drafts[row.id])), [matchingJournal, drafts])

  const change = (id: string, patch: JournalDraft) => setDrafts((current) => ({ ...current, [id]: { ...current[id], ...patch } }))

  // ---- Aktionen -------------------------------------------------------------------------------------
  const reload = async () => {
    void queryClient.invalidateQueries({ queryKey: customerStorageQueryKey })
    await queryClient.invalidateQueries({ queryKey: goodsCorrectionsQueryKey })
  }

  /** «Speichern» (R-KL-42): nur die geänderten Journalzeilen, nur Valuta und Text. */
  const save = async () => {
    if (!dirty || !canEdit || busy) {
      return
    }
    const invalid = changedViews.find((view) => view.hasErrors)
    if (invalid !== undefined) {
      setSelectedGoodId(invalid.row.goodId)
      setJournalSearch('')
      setNotice(null)
      setActionFailure(new Error(invalid.dateError ?? invalid.textError ?? 'Bitte zuerst die rot markierten Eingaben berichtigen.'))
      return
    }
    const rows = changedViews.flatMap((view) => (view.correction === null ? [] : [view.correction]))
    if (rows.length > correctionLimits.maxCorrections) {
      setActionFailure(new Error(`Höchstens ${correctionLimits.maxCorrections} Journalzeilen je Speichern; geändert sind ${rows.length}.`))
      return
    }
    setBusy(true)
    setActionFailure(null)
    setNotice(null)
    try {
      await correctionApi.saveJournal(rows)
      await reload()
      setDrafts({})
      setNotice(`${countText(rows.length, 'Journalzeile', 'Journalzeilen')} gespeichert.`)
    } catch (failure) {
      setActionFailure(failure)
    } finally {
      setBusy(false)
    }
  }

  const onSearchConfirm = (ids: string[], form: CorrectionSearchForm) => {
    if (dirty && !window.confirm('Das Journal enthält nicht gespeicherte Korrekturen. Verwerfen?')) {
      return
    }
    setSearchForm(form)
    setDrafts({})
    setSelectedGoodId(null)
    setJournalSearch('')
    setActionFailure(null)
    setNotice(null)
    setGoodIds(ids)
    setDialogOpen(false)
  }

  const refresh = () => {
    if (!loaded) {
      return
    }
    if (dirty && !window.confirm('Die nicht gespeicherten Korrekturen verwerfen und neu laden?')) {
      return
    }
    setDrafts({})
    setActionFailure(null)
    setNotice(null)
    void reload()
  }

  /** Nach einem Konflikt: neu laden; die Eingaben bleiben für den nächsten Versuch. */
  const reloadAfterConflict = () => {
    setActionFailure(null)
    void reload()
  }

  const openOrder = (orderId: string) => {
    const result = openScreen?.('Order', { recordId: orderId })
    if (result !== undefined && result !== 'opened') {
      setNotice(result === 'denied' ? 'Die Maske «Auftrag» ist für Sie nicht freigegeben.' : 'Die Maske «Auftrag» steht nicht zur Verfügung.')
    }
  }

  // ---- Suche (F3), Speichern (Ctrl+S), ungespeicherte Eingaben --------------------------------------
  const autoOpened = useRef(false)
  useEffect(() => {
    if (active && !autoOpened.current && !loaded) {
      autoOpened.current = true
      setDialogOpen(true)
    }
  }, [active, loaded])

  const onSaveKey = useEffectEvent(() => void save())
  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'F3' && !event.ctrlKey && !event.altKey && !event.metaKey) {
        event.preventDefault()
        setDialogOpen(true)
      } else if ((event.ctrlKey || event.metaKey) && !event.altKey && event.key.toLowerCase() === 's') {
        event.preventDefault()
        if (!dialogOpen) {
          onSaveKey()
        }
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active, dialogOpen])

  useEffect(() => {
    onDirtyChange?.(dirty)
  }, [dirty, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])

  // ---- Anzeige --------------------------------------------------------------------------------------
  const loading = loaded && loadQuery.isLoading
  const loadError = loaded ? loadQuery.error : null
  const conflict = isConflict(actionFailure)
  const locked = !canEdit || busy || loadQuery.isFetching
  const invalidCount = changedViews.filter((view) => view.hasErrors).length
  const missingGoods = data !== undefined ? goodIds.length - goods.length : 0
  const selectedCaption = selectedGood === null ? '' : goodCaption(selectedGood)

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Güter Korrektur</ScreenTitle>
        <ToolbarButton icon="search" onClick={() => setDialogOpen(true)} title="Suchen (F3)">
          Suchen
        </ToolbarButton>
        <ToolbarButton icon="refresh" onClick={refresh} disabled={!loaded || busy || loadQuery.isFetching}>
          {loadQuery.isFetching && !loadQuery.isLoading ? 'Lädt …' : 'Aktualisieren'}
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
              {`${countText(changedViews.length, 'Journalzeile', 'Journalzeilen')} nicht gespeichert`}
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

      {loadError && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={() => void loadQuery.refetch()}>Erneut laden</BannerAction>}>
          <p className="font-medium">{messageOf(loadError)}</p>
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
      {missingGoods > 0 && (
        <Banner tone="warning" role="status">
          <p>{`${countText(missingGoods, 'gewähltes Gut ist', 'gewählte Güter sind')} nicht mehr vorhanden oder ${missingGoods === 1 ? 'liegt' : 'liegen'} nicht in Ihrem Bereich.`}</p>
        </Banner>
      )}

      <div className="flex min-h-0 flex-1 flex-col">
        {/* ---- Lagermiete je Auftrag und Artikel ---- */}
        <Area label="Lagermiete" grow="grow-[17]">
          <Table dense singleLine className="min-w-[52rem]">
            <TableHead>
              <tr>
                <Th className="w-32">Dossier</Th>
                <Th className="w-24">Auftrag</Th>
                <Th className="w-28">Auftragsdatum</Th>
                <Th>Artikel</Th>
                <Th numeric className="w-20">
                  Menge
                </Th>
                <Th numeric className="w-40">
                  Menge (Rücknahme)
                </Th>
                <Th numeric className="w-20">
                  Saldo
                </Th>
              </tr>
            </TableHead>
            <tbody>
              {(data?.rentGroups ?? []).map((group, index) => (
                <Tr key={`${group.orderId}:${group.itemName}:${index}`} plain>
                  <Td className="tabular-nums">{formatDossierNumber(group.dossierNumber)}</Td>
                  <Td className="tabular-nums">
                    {openScreen !== undefined ? (
                      <LinkButton inline title="Auftrag öffnen" onClick={() => openOrder(group.orderId)}>
                        {formatOrderNumber(group.orderNumber)}
                      </LinkButton>
                    ) : (
                      formatOrderNumber(group.orderNumber)
                    )}
                  </Td>
                  <Td className="tabular-nums">{formatDate(group.orderDate)}</Td>
                  <Td>{group.itemName}</Td>
                  <Td numeric>{formatQuantity(group.quantity)}</Td>
                  <Td numeric>{formatQuantity(group.returnedQuantity)}</Td>
                  <Td numeric>{formatQuantity(group.balance)}</Td>
                </Tr>
              ))}
            </tbody>
          </Table>
          {!loaded && <ListMessage dense>Keine Güter geladen. Mit «Suchen» (F3) Güter wählen.</ListMessage>}
          {loading && (
            <ListMessage dense loading>
              Lädt …
            </ListMessage>
          )}
          {data !== undefined && data.rentGroups.length === 0 && <ListMessage dense>Keine Lagermiete-Zeilen zu den gewählten Gütern.</ListMessage>}
        </Area>

        {/* ---- Güter ---- */}
        <Area label="Güter" grow="grow-[29]">
          <Table dense singleLine className="min-w-[76rem]">
            <TableHead>
              <tr>
                <Th numeric className="w-20">
                  Nr.
                </Th>
                <Th numeric className="w-20">
                  Saldo
                </Th>
                <Th className="w-56">Lagerort</Th>
                <Th className="w-40">Eigentümer</Th>
                <Th>Beschreibung</Th>
                <Th className="w-56">Bemerkungen</Th>
                <Th numeric className="w-28">
                  Etiketten-Nr.
                </Th>
                <Th className="w-32">Ersteinlagerung</Th>
              </tr>
            </TableHead>
            <tbody>
              {goods.map((good) => {
                const changes = changedByGood.get(good.id) ?? 0
                return (
                  <Tr
                    key={good.id}
                    selected={good.id === selectedGoodId}
                    tone={changes > 0 ? 'changed' : undefined}
                    focusable
                    onClick={() => setSelectedGoodId(good.id)}
                    title={changes > 0 ? `${countText(changes, 'Journalzeile', 'Journalzeilen')} nicht gespeichert` : undefined}
                  >
                    <Td numeric>{good.uniqueNumber}</Td>
                    <Td numeric>{formatQuantity(good.balance)}</Td>
                    <Td>{good.locationPath}</Td>
                    <Td>{good.owner}</Td>
                    <Td>{good.description}</Td>
                    <Td>{good.remarks.replace(/\s*\n\s*/g, ' · ')}</Td>
                    <Td numeric>{labelText(good.labelNumber)}</Td>
                    <Td className="tabular-nums">{good.storedSince === null ? '' : formatDate(good.storedSince)}</Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {data !== undefined && goods.length === 0 && <ListMessage dense>Die gewählten Güter sind nicht mehr vorhanden oder liegen nicht in Ihrem Bereich.</ListMessage>}
        </Area>

        {/* ---- Journal des gewählten Guts ---- */}
        <Area
          label="Journal"
          grow="grow-[54]"
          bar={
            <Bar className="flex-wrap">
              <PaneTitle level={3} className="mb-0 shrink-0">
                Journal
              </PaneTitle>
              <Button
                size="sm"
                variant={dirty && canEdit ? 'primary' : 'secondary'}
                onClick={() => void save()}
                disabled={!dirty || !canEdit || busy}
                title={canEdit ? 'Geänderte Journalzeilen aller geladenen Güter speichern (Ctrl+S)' : 'Verlangt das Recht «Güter-Buchungen korrigieren».'}
              >
                {busy ? 'Speichert …' : 'Speichern'}
              </Button>
              <SearchInput
                type="search"
                aria-label="Schnellsuche im Journal"
                placeholder="Schnellsuche"
                className="w-48"
                maxLength={storageLimits.searchText}
                value={journalSearch}
                disabled={selectedGood === null}
                onChange={(event) => setJournalSearch(event.target.value)}
              />
              {selectedGood !== null && (
                <span className="min-w-0 flex-1 truncate text-sm text-ink-muted" title={selectedCaption}>
                  {`${selectedCaption} · ${countText(goodJournal.length, 'Zeile', 'Zeilen')}`}
                </span>
              )}
            </Bar>
          }
        >
          <Table dense className="min-w-[79rem] table-fixed">
            <TableHead>
              <tr>
                <Th className="w-44">Güter</Th>
                <Th className="w-24">Typ</Th>
                <Th numeric className="w-20">
                  Menge
                </Th>
                <Th className="w-40">Datum (Valuta)</Th>
                <Th>Text</Th>
                <Th className="w-44">Lagerort (von)</Th>
                <Th className="w-44">Lagerort (nach)</Th>
                <Th className="w-24">Datum</Th>
                <Th className="w-16">Zeit</Th>
              </tr>
            </TableHead>
            <tbody>
              {journalViews.map((view) => {
                const { row } = view
                const label = `${movementLabel(row.movement)} vom ${formatDate(row.valueDate)}`
                return (
                  <Tr key={row.id} plain tone={view.hasErrors ? 'invalid' : view.isChanged ? 'changed' : undefined}>
                    <Td>
                      <span className="block truncate">{selectedCaption}</span>
                    </Td>
                    <Td>
                      <span className="block truncate">{movementLabel(row.movement)}</span>
                    </Td>
                    <Td numeric>{formatQuantity(row.quantity)}</Td>
                    {canEdit ? (
                      <Td tone={view.dateError !== undefined ? 'invalid' : view.dateChanged ? 'changed' : undefined}>
                        <TextInput
                          type="date"
                          aria-label={`Datum (Valuta), ${label}`}
                          disabled={locked}
                          invalid={view.dateError !== undefined}
                          title={view.dateError}
                          value={view.valueDate}
                          onChange={(event) => change(row.id, { valueDate: event.target.value })}
                        />
                      </Td>
                    ) : (
                      <Td className="tabular-nums">{formatDate(row.valueDate)}</Td>
                    )}
                    {canEdit ? (
                      <Td tone={view.textError !== undefined ? 'invalid' : view.textChanged ? 'changed' : undefined}>
                        <TextInput
                          aria-label={`Text, ${label}`}
                          disabled={locked}
                          invalid={view.textError !== undefined}
                          title={view.textError}
                          value={view.text}
                          onChange={(event) => change(row.id, { text: event.target.value })}
                        />
                      </Td>
                    ) : (
                      <Td>
                        <span className="block truncate">{row.text}</span>
                      </Td>
                    )}
                    <Td>
                      <span className="block truncate">{row.fromPath}</span>
                    </Td>
                    <Td>
                      <span className="block truncate">{row.toPath}</span>
                    </Td>
                    <Td className="tabular-nums">{formatInstantDate(row.movedAt)}</Td>
                    <Td className="tabular-nums">{formatInstantTime(row.movedAt)}</Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {loaded && !loading && selectedGood !== null && matchingJournal.length === 0 && (
            <ListMessage dense>{journalSearch.trim() === '' ? 'Das Gut hat keine Journalzeilen.' : 'Keine Journalzeile passt zur Schnellsuche.'}</ListMessage>
          )}
          {matchingJournal.length > journalViews.length && (
            <ListMessage dense>{`Gezeigt sind die ersten ${journalViews.length} von ${matchingJournal.length} Zeilen; die Schnellsuche grenzt ein.`}</ListMessage>
          )}
        </Area>
      </div>

      {dialogOpen && <CorrectionSearchDialog initial={searchForm ?? emptyCorrectionSearchForm(session?.department?.id ?? '')} onCancel={() => setDialogOpen(false)} onConfirm={onSearchConfirm} />}
    </Screen>
  )
}
