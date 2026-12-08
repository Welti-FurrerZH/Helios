import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { customerStorageQueryKey } from '../customer-storage/storage/customerStorageApi'
import {
  Banner,
  BannerAction,
  Bar,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  Icon,
  ListMessage,
  Pager,
  PaneTitle,
  ScreenTitle,
  Screen,
  ScrollArea,
  SearchInput,
  Spinner,
  Table,
  TableHead,
  Td,
  Th,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  ToolbarStatus,
  Tr,
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { formatDate } from '../../../lib/format'
import { formatOrderNumber } from '../../../lib/orderNumber'
import { formatDossierNumber } from '../../project/dossiers/dossierApi'
import {
  fetchRentAccountPdf,
  formatRentDate,
  formatRentMoney,
  formatRentQuantity,
  formatRentTime,
  rentAccountApi,
  rentAccountsQueryKey,
  rentCapabilitiesQueryKey,
  rentJournalQueryKey,
  rentLoadQueryKey,
  rentOpenGoodsQueryKey,
} from './rentAccountApi'
import { rentMoveTypeLabels, rentMoveTypeShort, type RentBookingInput, type RentJournalEntry, type RentLine, type RentOverviewRow, type RentSelectionKey } from './rentAccountTypes'
import { RentBookingDialog } from './RentBookingDialog'
import { RentFixedPriceDialog } from './RentFixedPriceDialog'
import { RentSaleConfirmDialog } from './RentSaleConfirmDialog'
import { emptyRentSearchForm, RentSearchDialog, type RentSearchForm } from './RentSearchDialog'

// Maske «Mietkonto» (Menüschlüssel `RentAccount`; Original `RentAccount.resolved.xml`; Entwurf Mietkonto 2.7, 8.5 «M2»).
// Wie im Original drei Bereiche untereinander (14 % / 26 % / 60 %): oben die Übersicht je Auftrag und Artikel,
// in der Mitte «Mietkonto Detail» mit den Positionen und «Konto schliessen», «Konto öffnen», «Offener Saldo
// Verkauf» und «Festpreis» (Reg. C-091), unten «Mietkonto Journal» der gewählten Position mit «Buchung». Rechts in der Werkzeugleiste
// blättert «Konto n von m» durch die geladenen Kundenkonten. Geladen wird über «Suchen» (F3). Nach jeder
// Aktion liest die Maske die Auswahl neu; hat jemand die Position inzwischen geändert (409), bietet sie
// «Neu laden» an. Rechte prüft der Server; die Schaltflächen folgen den Angaben je Position.

type DialogKind = 'search' | 'booking' | 'sale' | 'fixedPrice' | 'print' | null

/** Erzeugte PDF bleiben so lange gültig, damit der neue Reiter sie sicher fertig liest. */
const revokeDelayMs = 60_000

const messageOf = (failure: unknown): string => (failure instanceof ApiError ? failure.message : 'Unerwarteter Fehler.')

const normalise = (text: string) => text.trim().toLocaleLowerCase('de-CH')

function matchesLine(line: RentLine, term: string): boolean {
  const needle = normalise(term)
  return (
    needle === '' ||
    [formatOrderNumber(line.orderNumber), String(line.orderNumber), String(line.taskNumber), line.itemNumber, line.itemName, line.createdBy, line.modifiedBy ?? ''].some(
      (text) => text.toLocaleLowerCase('de-CH').includes(needle),
    )
  )
}

function matchesEntry(entry: RentJournalEntry, term: string): boolean {
  const needle = normalise(term)
  return (
    needle === '' ||
    [entry.itemNumber, entry.itemName, entry.text, rentMoveTypeShort[entry.moveType], entry.createdBy].some((text) => text.toLocaleLowerCase('de-CH').includes(needle))
  )
}

interface AreaProps {
  label: string
  grow: string
  bar?: ReactNode
  children: ReactNode
}

/** Einer der drei Bereiche: Leiste mit Titel und Schaltflächen, darunter die Tabelle mit eigenem Rollbalken. */
function Area({ label, grow, bar, children }: AreaProps) {
  return (
    <section aria-label={label} className={`flex min-h-0 basis-0 flex-col border-b border-line ${grow}`}>
      {bar}
      <ScrollArea>{children}</ScrollArea>
    </section>
  )
}

export function RentAccountPage({ active, onDirtyChange, openScreen }: ScreenProps) {
  const queryClient = useQueryClient()
  const capabilitiesQuery = useQuery({ queryKey: rentCapabilitiesQueryKey, queryFn: rentAccountApi.capabilities, staleTime: 60_000 })
  const capabilities = capabilitiesQuery.data

  // ---- Auswahl und geladene Konten -------------------------------------------------------------
  const [searchForm, setSearchForm] = useState<RentSearchForm | null>(null)
  const [selection, setSelection] = useState<RentSelectionKey[]>([])
  const [loadId, setLoadId] = useState(0)
  const [accountIndex, setAccountIndex] = useState(0)
  const [selectedLineId, setSelectedLineId] = useState<string | null>(null)
  const [selectedOverview, setSelectedOverview] = useState<string | null>(null)
  const [detailSearch, setDetailSearch] = useState('')
  const [journalSearch, setJournalSearch] = useState('')
  const [dialog, setDialog] = useState<DialogKind>(null)

  const loadQuery = useQuery({
    queryKey: rentLoadQueryKey(loadId),
    queryFn: () => rentAccountApi.load(selection),
    enabled: selection.length > 0,
  })
  const accounts = useMemo(() => (selection.length === 0 ? [] : (loadQuery.data ?? [])), [selection.length, loadQuery.data])
  const shownIndex = Math.min(accountIndex, Math.max(0, accounts.length - 1))
  const account = accounts[shownIndex]
  const lines = useMemo(() => account?.lines ?? [], [account])
  const visibleLines = useMemo(() => lines.filter((line) => matchesLine(line, detailSearch)), [lines, detailSearch])
  const selectedLine = lines.find((line) => line.id === selectedLineId) ?? null

  // Nach dem Laden oder Blättern: gewählte Position behalten, sonst die erste des Kontos.
  useEffect(() => {
    if (lines.length === 0) {
      setSelectedLineId(null)
    } else if (!lines.some((line) => line.id === selectedLineId)) {
      setSelectedLineId(lines[0]?.id ?? null)
    }
  }, [lines, selectedLineId])

  const journalQuery = useQuery({
    queryKey: rentJournalQueryKey(selectedLineId ?? ''),
    queryFn: () => rentAccountApi.journal(selectedLineId ?? ''),
    enabled: selectedLineId !== null,
  })
  const journal = useMemo(() => (selectedLineId === null ? [] : (journalQuery.data ?? []).filter((entry) => matchesEntry(entry, journalSearch))), [
    selectedLineId,
    journalQuery.data,
    journalSearch,
  ])

  // ---- Suche (F3) ---------------------------------------------------------------------------------
  const autoOpened = useRef(false)
  useEffect(() => {
    if (active && capabilities !== undefined && !autoOpened.current && selection.length === 0) {
      autoOpened.current = true
      setDialog('search')
    }
  }, [active, capabilities, selection.length])

  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'F3' && !event.ctrlKey && !event.altKey && !event.metaKey) {
        event.preventDefault()
        setDialog((current) => (current === null ? 'search' : current))
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active])

  // Nicht gespeichert ist nur, was in den Dialogen «Buchung» und «Festpreis» steht; die Maske selbst hält keine Eingaben.
  useEffect(() => {
    onDirtyChange?.(dialog === 'booking' || dialog === 'fixedPrice')
  }, [dialog, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])

  const onSearchConfirm = (keys: RentSelectionKey[], form: RentSearchForm) => {
    setSearchForm(form)
    setSelection(keys)
    setLoadId((current) => current + 1)
    setAccountIndex(0)
    setSelectedLineId(null)
    setSelectedOverview(null)
    setActionFailure(null)
    setDialog(null)
  }

  // ---- Aktionen -------------------------------------------------------------------------------------
  const [busy, setBusy] = useState(false)
  const [actionFailure, setActionFailure] = useState<unknown>(null)
  const [dialogFailure, setDialogFailure] = useState<unknown>(null)
  const [notice, setNotice] = useState<string | null>(null)

  const reload = async () => {
    await queryClient.invalidateQueries({ queryKey: rentAccountsQueryKey })
  }

  const refresh = () => {
    setActionFailure(null)
    void reload()
  }

  /** Führt eine Aktion aus und lädt danach neu; ein Konflikt (409) erscheint mit «Neu laden». */
  const run = async (action: () => Promise<unknown>, success: string, inDialog: boolean): Promise<boolean> => {
    setBusy(true)
    setActionFailure(null)
    setDialogFailure(null)
    setNotice(null)
    try {
      await action()
      setNotice(success)
      if (selectedLine !== null) {
        await queryClient.invalidateQueries({ queryKey: rentOpenGoodsQueryKey(selectedLine.orderId) })
      }
      // Ein offenes «Kundenlager» zeigt sonst alte Lagermiete-Zeilen (Gegenrichtung zu KO).
      void queryClient.invalidateQueries({ queryKey: customerStorageQueryKey })
      await reload()
      return true
    } catch (failure) {
      if (inDialog && !(failure instanceof ApiError && failure.isConflict)) {
        setDialogFailure(failure)
      } else {
        setActionFailure(failure)
        if (inDialog) {
          setDialog(null)
        }
      }
      return false
    } finally {
      setBusy(false)
    }
  }

  const closeLine = () => {
    if (selectedLine !== null) {
      void run(() => rentAccountApi.close(selectedLine.id, selectedLine.version), 'Die Position ist geschlossen.', false)
    }
  }

  const openLine = () => {
    if (selectedLine !== null) {
      void run(() => rentAccountApi.open(selectedLine.id, selectedLine.version), 'Die Position ist wieder offen.', false)
    }
  }

  const book = async (input: RentBookingInput) => {
    if (selectedLine !== null && (await run(() => rentAccountApi.book(selectedLine.id, input), 'Die Buchung ist erfasst.', true))) {
      setDialog(null)
    }
  }

  const setFixedPrice = async (fixedPricePerPeriod: number | null) => {
    const success = fixedPricePerPeriod === null ? 'Der Festpreis ist entfernt.' : 'Der Festpreis ist gespeichert.'
    if (selectedLine !== null && (await run(() => rentAccountApi.setFixedPrice(selectedLine.id, selectedLine.version, fixedPricePerPeriod), success, true))) {
      setDialog(null)
    }
  }

  const sell = async () => {
    if (selectedLine !== null && (await run(() => rentAccountApi.sell(selectedLine.id, selectedLine.version), 'Der offene Saldo ist als Verkauf im Auftrag verrechnet.', true))) {
      setDialog(null)
    }
  }

  const openDialog = (kind: DialogKind) => {
    setDialogFailure(null)
    setDialog(kind)
  }

  const openOrder = (orderId: string) => {
    const result = openScreen?.('Order', { recordId: orderId })
    if (result !== undefined && result !== 'opened') {
      setNotice(result === 'denied' ? 'Die Maske «Auftrag» ist für Sie nicht freigegeben.' : 'Die Maske «Auftrag» steht nicht zur Verfügung.')
    }
  }

  const pickOverview = (row: RentOverviewRow) => {
    const key = `${row.orderId}:${row.itemId}`
    setSelectedOverview(key)
    const first = lines.find((line) => line.orderId === row.orderId && line.itemId === row.itemId)
    if (first !== undefined) {
      setSelectedLineId(first.id)
    }
  }

  // ---- Druck ----------------------------------------------------------------------------------------
  const [withSerialNumbers, setWithSerialNumbers] = useState(false)
  const [printing, setPrinting] = useState(false)
  const [printFailure, setPrintFailure] = useState<unknown>(null)
  const [blockedPdf, setBlockedPdf] = useState<string | null>(null)
  const pdfUrls = useRef<string[]>([])
  useEffect(
    () => () => {
      const pending = pdfUrls.current
      window.setTimeout(() => pending.forEach((url) => URL.revokeObjectURL(url)), revokeDelayMs)
    },
    [],
  )

  /** Muss im Klick laufen, damit der Browser den neuen Reiter zulässt. */
  const print = (showSerialNumbers: boolean) => {
    if (selection.length === 0 || printing) {
      return
    }
    setDialog(null)
    setPrintFailure(null)
    setBlockedPdf(null)
    const tab = window.open('', '_blank')
    if (tab !== null) {
      tab.document.title = 'Mietkonto'
      tab.document.body.textContent = 'PDF wird erstellt …'
    }
    setPrinting(true)
    fetchRentAccountPdf(selection, showSerialNumbers)
      .then((pdf) => {
        const url = URL.createObjectURL(pdf.blob)
        pdfUrls.current.push(url)
        if (tab !== null && !tab.closed) {
          tab.location.href = url
        } else {
          setBlockedPdf(url)
        }
      })
      .catch((failure: unknown) => {
        tab?.close()
        setPrintFailure(failure)
      })
      .finally(() => setPrinting(false))
  }

  const onPrintClick = () => {
    if (capabilities?.serialNumbers) {
      openDialog('print')
    } else {
      print(false)
    }
  }

  // ---- Anzeige --------------------------------------------------------------------------------------
  const loaded = selection.length > 0
  const conflict = actionFailure instanceof ApiError && actionFailure.isConflict
  const loadError = capabilitiesQuery.error ?? loadQuery.error
  const canManage = capabilities?.canManage === true
  const lineBusy = busy || loadQuery.isFetching

  const accountLabel =
    account === undefined ? null : (
      <span className="flex min-w-0 items-center gap-2">
        <span className="whitespace-nowrap">{`Konto ${shownIndex + 1} von ${accounts.length}`}</span>
        <span className="truncate font-medium text-ink" title={account.customerName}>
          {account.customerName}
        </span>
        {account.customerNumber > 0 && <span className="whitespace-nowrap">{`(Kunden-Nr. ${account.customerNumber})`}</span>}
      </span>
    )

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Mietkonto</ScreenTitle>
        <ToolbarButton icon="print" onClick={onPrintClick} disabled={!loaded || printing || accounts.length === 0}>
          {printing ? 'Druckt …' : 'Drucken'}
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="search" onClick={() => openDialog('search')} disabled={capabilities === undefined} title="Suchen (F3)">
          Suchen
        </ToolbarButton>
        <ToolbarButton icon="refresh" onClick={refresh} disabled={busy || loadQuery.isFetching}>
          {loadQuery.isFetching && !loadQuery.isLoading ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {capabilities !== undefined && !capabilities.canManage && !capabilities.canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {accounts.length > 0 && (
          <div className="ml-auto flex min-w-0 items-center">
            <Pager
              page={shownIndex + 1}
              totalPages={accounts.length}
              busy={busy}
              label={accountLabel}
              onPrevious={() => setAccountIndex(Math.max(0, shownIndex - 1))}
              onNext={() => setAccountIndex(Math.min(accounts.length - 1, shownIndex + 1))}
            />
          </div>
        )}
      </Toolbar>

      {loadError && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={refresh}>Erneut laden</BannerAction>}>
          <p className="font-medium">{messageOf(loadError)}</p>
        </Banner>
      )}
      {actionFailure !== null && (
        <Banner
          tone={conflict ? 'warning' : 'error'}
          role="alert"
          action={conflict ? <BannerAction onClick={refresh}>Neu laden</BannerAction> : <BannerAction onClick={() => setActionFailure(null)}>Schliessen</BannerAction>}
        >
          <p className="font-medium">{conflict ? 'Die Position wurde inzwischen geändert. Bitte neu laden und die Aktion wiederholen.' : messageOf(actionFailure)}</p>
        </Banner>
      )}
      {printFailure !== null && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={() => setPrintFailure(null)}>Schliessen</BannerAction>}>
          <p className="font-medium">{messageOf(printFailure)}</p>
        </Banner>
      )}
      {blockedPdf !== null && (
        <Banner tone="info" action={<BannerAction onClick={() => window.open(blockedPdf, '_blank')}>PDF öffnen</BannerAction>}>
          <p>Der Browser hat den neuen Reiter blockiert. Das Mietkonto ist erstellt.</p>
        </Banner>
      )}

      <div className="flex min-h-0 flex-1 flex-col">
        {/* ---- Übersicht ---- */}
        <Area label="Übersicht" grow="grow-[14]">
          <Table dense singleLine>
            <TableHead>
              <tr>
                <Th className="w-28">Dossier</Th>
                <Th className="w-24">Auftrag</Th>
                <Th className="w-24">Auftragsdatum</Th>
                <Th>Artikel</Th>
                <Th numeric className="w-16">
                  Menge
                </Th>
                <Th numeric className="w-24">
                  Menge (Rücknahme)
                </Th>
                <Th numeric className="w-16">
                  Saldo
                </Th>
              </tr>
            </TableHead>
            <tbody>
              {(account?.overview ?? []).map((row) => {
                const key = `${row.orderId}:${row.itemId}`
                return (
                  <Tr
                    key={key}
                    selected={key === selectedOverview}
                    focusable
                    onClick={() => pickOverview(row)}
                    onDoubleClick={() => openOrder(row.orderId)}
                    title="Doppelklick öffnet den Auftrag"
                  >
                    <Td className="tabular-nums">{formatDossierNumber(row.dossierNumber)}</Td>
                    <Td className="tabular-nums">{formatOrderNumber(row.orderNumber)}</Td>
                    <Td className="tabular-nums">{formatDate(row.orderDate)}</Td>
                    <Td>{row.itemName}</Td>
                    <Td numeric>{formatRentQuantity(row.quantity)}</Td>
                    <Td numeric>{formatRentQuantity(row.returnedQuantity)}</Td>
                    <Td numeric>{formatRentQuantity(row.balance)}</Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {!loaded && <ListMessage dense>Kein Mietkonto geladen. Mit «Suchen» (F3) Konten wählen.</ListMessage>}
          {loaded && loadQuery.isLoading && (
            <ListMessage dense loading>
              Lädt …
            </ListMessage>
          )}
          {loaded && !loadQuery.isLoading && !loadQuery.error && accounts.length === 0 && (
            <ListMessage dense>Die gewählten Konten sind nicht mehr vorhanden oder liegen nicht in Ihrem Bereich.</ListMessage>
          )}
        </Area>

        {/* ---- Mietkonto Detail ---- */}
        <Area
          label="Mietkonto Detail"
          grow="grow-[26]"
          bar={
            <Bar>
              <PaneTitle level={3} className="mb-0 shrink-0">
                Mietkonto Detail
              </PaneTitle>
              <Button
                size="sm"
                onClick={closeLine}
                disabled={lineBusy || selectedLine === null || !selectedLine.canClose}
                title={!canManage ? 'Verlangt das Recht «Mietkonto verwalten».' : 'Geschlossen wird nur eine offene Position mit Saldo grösser als 0.'}
              >
                Konto schliessen
              </Button>
              <Button
                size="sm"
                onClick={openLine}
                disabled={lineBusy || selectedLine === null || !selectedLine.canOpen}
                title={!canManage ? 'Verlangt das Recht «Mietkonto verwalten».' : 'Geöffnet wird nur eine geschlossene Position.'}
              >
                Konto öffnen
              </Button>
              <Button
                size="sm"
                onClick={() => openDialog('sale')}
                disabled={lineBusy || selectedLine === null || !selectedLine.canSell}
                title={
                  capabilities !== undefined && !capabilities.orders
                    ? 'Der Auftrag ist nicht angeschlossen.'
                    : 'Verkauft wird nur der Saldo einer offenen Position (Recht «Mietkonto ändern»).'
                }
              >
                Offener Saldo Verkauf
              </Button>
              <Button
                size="sm"
                onClick={() => openDialog('fixedPrice')}
                disabled={lineBusy || selectedLine === null || !selectedLine.canSetFixedPrice}
                title={!canManage ? 'Verlangt das Recht «Mietkonto verwalten».' : 'Festpreis je Periode einer offenen Position setzen oder entfernen.'}
              >
                Festpreis
              </Button>
              <SearchInput
                type="search"
                aria-label="Positionen durchsuchen"
                placeholder="Schnellsuche"
                className="ml-auto w-56"
                value={detailSearch}
                disabled={!loaded}
                onChange={(event) => setDetailSearch(event.target.value)}
              />
            </Bar>
          }
        >
          <Table dense singleLine>
            <TableHead>
              <tr>
                <Th className="w-24">Auftrag</Th>
                <Th numeric className="w-16">
                  Arbeitsschrittnr.
                </Th>
                <Th className="w-24">Artikelnr.</Th>
                <Th>Artikel</Th>
                <Th numeric className="w-16">
                  Menge
                </Th>
                <Th numeric className="w-24">
                  Menge (Rücknahme)
                </Th>
                <Th numeric className="w-16">
                  Saldo
                </Th>
                <Th numeric className="w-24">
                  Festpreis
                </Th>
                <Th className="w-24">Datum (Eingang)</Th>
                <Th className="w-14">geschlossen</Th>
                <Th className="w-24">CRE</Th>
                <Th className="w-24">MOD</Th>
              </tr>
            </TableHead>
            <tbody>
              {visibleLines.map((line) => (
                <Tr
                  key={line.id}
                  selected={line.id === selectedLineId}
                  muted={line.isClosed}
                  focusable
                  onClick={() => setSelectedLineId(line.id)}
                  onDoubleClick={() => openOrder(line.orderId)}
                >
                  <Td className="tabular-nums">{formatOrderNumber(line.orderNumber)}</Td>
                  <Td numeric>{line.taskNumber}</Td>
                  <Td title={line.itemNumber}>{line.itemNumber}</Td>
                  <Td title={line.itemName}>{line.itemName}</Td>
                  <Td numeric>{formatRentQuantity(line.quantity)}</Td>
                  <Td numeric>{formatRentQuantity(line.returnedQuantity)}</Td>
                  <Td numeric title={line.invoicedThrough === null ? undefined : `fakturiert bis ${formatDate(line.invoicedThrough)}`}>
                    {formatRentQuantity(line.balance)}
                  </Td>
                  <Td numeric title={line.fixedPricePerPeriod === null ? undefined : `CHF je Periode (${line.isWarehouseRent ? 'Monat' : 'Halbmonat = 0.5'})`}>
                    {line.fixedPricePerPeriod === null ? '' : formatRentMoney(line.fixedPricePerPeriod)}
                  </Td>
                  <Td className="tabular-nums">{formatRentDate(line.enteredAt)}</Td>
                  <Td>{line.isClosed && <Icon name="check" size={14} title="geschlossen" />}</Td>
                  <Td title={line.createdBy}>{line.createdBy}</Td>
                  <Td title={line.modifiedBy ?? undefined}>{line.modifiedBy ?? ''}</Td>
                </Tr>
              ))}
            </tbody>
          </Table>
          {account !== undefined && visibleLines.length === 0 && (
            <ListMessage dense>{detailSearch.trim() === '' ? 'Keine Positionen.' : 'Keine Position passt zur Schnellsuche.'}</ListMessage>
          )}
        </Area>

        {/* ---- Mietkonto Journal ---- */}
        <Area
          label="Mietkonto Journal"
          grow="grow-[60]"
          bar={
            <Bar>
              <PaneTitle level={3} className="mb-0 shrink-0">
                Mietkonto Journal
              </PaneTitle>
              <Button
                size="sm"
                onClick={() => openDialog('booking')}
                disabled={lineBusy || selectedLine === null || !selectedLine.canBook}
                title={!canManage ? 'Verlangt das Recht «Mietkonto verwalten».' : 'Gebucht wird nur auf eine offene Position.'}
              >
                Buchung
              </Button>
              {notice !== null && (
                <span className="truncate text-sm text-ink-muted" role="status">
                  {notice}
                </span>
              )}
              {busy && <Spinner />}
              <SearchInput
                type="search"
                aria-label="Journal durchsuchen"
                placeholder="Schnellsuche"
                className="ml-auto w-56"
                value={journalSearch}
                disabled={selectedLine === null}
                onChange={(event) => setJournalSearch(event.target.value)}
              />
            </Bar>
          }
        >
          <Table dense singleLine>
            <TableHead>
              <tr>
                <Th className="w-24">Artikelnr.</Th>
                <Th>Artikel</Th>
                <Th className="w-24">Typ</Th>
                <Th numeric className="w-16">
                  Menge
                </Th>
                <Th>Text</Th>
                <Th className="w-24">Datum (Valuta)</Th>
                <Th className="w-24">Datum</Th>
                <Th className="w-14">Zeit</Th>
                <Th className="w-24">CRE</Th>
              </tr>
            </TableHead>
            <tbody>
              {journal.map((entry) => (
                <Tr key={entry.id} plain>
                  <Td title={entry.itemNumber}>{entry.itemNumber}</Td>
                  <Td title={entry.itemName}>{entry.itemName}</Td>
                  <Td title={rentMoveTypeLabels[entry.moveType]}>{rentMoveTypeShort[entry.moveType]}</Td>
                  <Td numeric>{formatRentQuantity(entry.quantity)}</Td>
                  <Td title={entry.text}>{entry.text}</Td>
                  <Td className="tabular-nums">{formatDate(entry.valueDate)}</Td>
                  <Td className="tabular-nums">{formatRentDate(entry.movedAt)}</Td>
                  <Td className="tabular-nums">{formatRentTime(entry.movedAt)}</Td>
                  <Td title={entry.createdBy}>{entry.createdBy}</Td>
                </Tr>
              ))}
            </tbody>
          </Table>
          {selectedLine !== null && journalQuery.isLoading && (
            <ListMessage dense loading>
              Lädt …
            </ListMessage>
          )}
          {journalQuery.error && <ListMessage dense>{messageOf(journalQuery.error)}</ListMessage>}
          {selectedLine !== null && !journalQuery.isLoading && !journalQuery.error && journal.length === 0 && (
            <ListMessage dense>{journalSearch.trim() === '' ? 'Keine Buchungen.' : 'Keine Buchung passt zur Schnellsuche.'}</ListMessage>
          )}
        </Area>
      </div>

      {dialog === 'search' && capabilities !== undefined && (
        <RentSearchDialog
          capabilities={capabilities}
          initial={searchForm ?? emptyRentSearchForm(capabilities)}
          busy={false}
          onCancel={() => setDialog(null)}
          onConfirm={onSearchConfirm}
        />
      )}
      {dialog === 'booking' && selectedLine !== null && (
        <RentBookingDialog line={selectedLine} busy={busy} failure={dialogFailure} onCancel={() => setDialog(null)} onConfirm={(input) => void book(input)} />
      )}
      {dialog === 'fixedPrice' && selectedLine !== null && (
        <RentFixedPriceDialog
          line={selectedLine}
          busy={busy}
          failure={dialogFailure}
          onCancel={() => setDialog(null)}
          onConfirm={(fixedPricePerPeriod) => void setFixedPrice(fixedPricePerPeriod)}
        />
      )}
      {dialog === 'sale' && selectedLine !== null && (
        <RentSaleConfirmDialog line={selectedLine} busy={busy} failure={dialogFailure} onCancel={() => setDialog(null)} onConfirm={() => void sell()} />
      )}
      {dialog === 'print' && (
        <Dialog title="Mietkonto drucken" size="sm" onClose={() => setDialog(null)}>
          <p>{`${accounts.length} ${accounts.length === 1 ? 'Konto' : 'Konten'} geladen.`}</p>
          <Checkbox checked={withSerialNumbers} onChange={setWithSerialNumbers} label="Mit Seriennummern" />
          <DialogActions>
            <Button onClick={() => setDialog(null)}>Abbrechen</Button>
            <Button variant="primary" icon="print" onClick={() => print(withSerialNumbers)}>
              Drucken
            </Button>
          </DialogActions>
        </Dialog>
      )}
    </Screen>
  )
}
