import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useEffectEvent, useMemo, useRef, useState } from 'react'
import type { ScreenProps } from '../../../../app/screenProps'
import { useScreenRequest } from '../../../../app/useScreenRequest'
import { Banner, BannerAction, Icon, Screen, ScreenTitle, Spinner, TabBar, TabButton, Toolbar, ToolbarButton, ToolbarSeparator } from '../../../../components/ui'
import { useAuth } from '../../../auth/authContext'
import type { LocationChoice } from '../shared/LocationPicker'
import { goodCaption, isConflict, labelText, matchesTerm, messageOf, parseDecimal, quantityInputText, storagePermissions } from '../shared/storageFormat'
import { invalidateAll, staleAfterStorageChange } from '../shared/storageInvalidation'
import {
  customerStorageApi,
  storageOrderScopeQueryKey,
  storagePageSizes,
  useGoodsJournal,
  useRentJournal,
  useStorageCapabilities,
  useStorageOrder,
  type GoodBookingInput,
  type LineBookingInput,
  type SelectableGood,
  type StorageOrderRow,
  type StoredGood,
} from './customerStorageApi'
import { GoodBookingDialog } from './GoodBookingDialog'
import { GoodsJournalTab } from './GoodsJournalTab'
import { GoodsSelectionDialog } from './GoodsSelectionDialog'
import { appliedLocationNotice, goodTargetsOf, hiddenMarkedHint, removalQuestion } from './goodsTargets'
import { RentBookingDialog } from './RentBookingDialog'
import { JournalPager, RentJournalTab } from './RentJournalTab'
import { rentLineMatches, RentLinesActions, RentLinesTab } from './RentLinesTab'
import { droppedSelectionText, readSelectableAgain, reconcileSelection } from './selectionRefresh'
import { StorageOrderHeader } from './StorageOrderHeader'
import { StoragePrintDialog } from './StoragePrintDialog'
import { StorageQuickSearch } from './StorageQuickSearch'
import { StorageSearchDialog } from './StorageSearchDialog'
import { emptyStorageSearchForm, type StorageSearchForm } from './storageSearchForm'
import { isChangedRow, StoredGoodsActions, StoredGoodsTab, type GoodRow } from './StoredGoodsTab'
import { StoreValueDateDialog } from './StoreValueDateDialog'

// Maske «Kundenlager» (Menüschlüssel `CustomerWarehouse`; Original `CustomerWarehouse.resolved.xml`; Entwurf
// Kundenlager 2.7, 5.1 bis 5.7, 8.6). Aufbau wie im Original: Werkzeugleiste «Neu · Drucken · Suchen» mit der
// Schnellsuche «Auftr.-Nr.» (A-KL-18), darunter der Auftrag in einer Zeile, oben die Reiter «Artikel» und
// «Journal» der Lagermiete, unten die Reiter «Güter» und «Journal». Die Schaltflächen eines Reiters stehen in
// der Zeile der Reiter, damit bei 1280 × 760 beide Tabellen sieben Zeilen zeigen.
//
// Geladen wird ein Auftrag über «Suchen» (F3), die Schnellsuche oder den Sprung aus einer anderen Maske
// (`recordId` = Auftrag). Fehlen dem Auftrag Lagermiete-Zeilen und hat der Benutzer das Änderungsrecht,
// eröffnet die Maske das Konto und lädt neu; sonst zeigt sie den Hinweis «Lagermiete-Konto noch nicht
// eröffnet» (A-KL-01). Lagerort und Nettogewicht der Güter ändert die Maske zuerst nur bei sich; «Speichern»
// fragt die Valuta und schickt die neuen und geänderten Zeilen in einem Aufruf (alles oder nichts).
// «Speichern» und «Löschen» der Werkzeugleiste des Originals sind ohne Wirkung und entfallen (W-KL-04).
// Rechte und Bereich prüft der Server.
//
// «Buchung», «Übernehmen» und «Teilauslagerung» treffen nur Zeilen, die die Schnellsuche des Reiters «Güter»
// gerade zeigt (`goodsTargets.ts`); Häkchen an ausgeblendeten Zeilen bleiben, die Maske weist darauf hin.
// Nach einem Konflikt (409) liest «Neu laden» auch die Güter der «Auswahl» neu (`selectionRefresh.ts`). Nach
// jeder gelungenen Änderung verwirft die Maske, was «Mietkonto», «Güter», «Korrektur» und «Lager» davon zeigen.

type DialogKind = 'search' | 'new' | 'lineBooking' | 'goodBooking' | 'selection' | 'valueDate' | 'print' | null
type UpperTab = 'lines' | 'journal'
type LowerTab = 'goods' | 'journal'

/** Eingaben der Maske zu einem Gut, solange sie nicht gespeichert sind. */
interface GoodEdit {
  /** Gewählter Lagerort; fehlt die Angabe, gilt der gespeicherte. */
  location?: LocationChoice | null
  /** Nettogewicht, wie es im Feld steht. */
  netWeight?: string
}

function storedRow(good: StoredGood, edit: GoodEdit | undefined): GoodRow {
  const saved = good.locationId === null ? null : { id: good.locationId, path: good.locationPath }
  const location = edit?.location !== undefined ? edit.location : saved
  const netWeight = edit?.netWeight === undefined ? good.netWeight : parseDecimal(edit.netWeight)
  return {
    id: good.id,
    uniqueNumber: good.uniqueNumber,
    labelNumber: good.labelNumber,
    quantity: good.quantity,
    returnedQuantity: good.returnedQuantity,
    balance: good.balance,
    owner: good.owner,
    description: good.description,
    remarks: good.remarks,
    storedSince: good.storedSince,
    createdBy: good.createdBy,
    createdAt: good.createdAt,
    modifiedBy: good.modifiedBy,
    modifiedAt: good.modifiedAt,
    version: good.version,
    rentAccountLineId: good.rentAccountLineId,
    isNew: false,
    isStored: good.locationId !== null,
    location,
    locationChanged: (location?.id ?? null) !== good.locationId,
    netWeightText: edit?.netWeight ?? quantityInputText(good.netWeight),
    netWeight,
    netWeightChanged: edit?.netWeight !== undefined && netWeight !== good.netWeight,
  }
}

function newRow(good: SelectableGood, edit: GoodEdit | undefined): GoodRow {
  const netWeight = edit?.netWeight === undefined ? good.netWeight : parseDecimal(edit.netWeight)
  return {
    id: good.id,
    uniqueNumber: good.uniqueNumber,
    labelNumber: good.labelNumber,
    quantity: good.quantity,
    returnedQuantity: null,
    balance: null,
    owner: good.owner,
    description: good.description,
    remarks: '',
    storedSince: null,
    createdBy: '',
    createdAt: null,
    modifiedBy: null,
    modifiedAt: null,
    version: good.version,
    rentAccountLineId: null,
    isNew: true,
    isStored: false,
    location: edit?.location ?? null,
    locationChanged: false,
    netWeightText: edit?.netWeight ?? quantityInputText(good.netWeight),
    netWeight,
    netWeightChanged: edit?.netWeight !== undefined && netWeight !== good.netWeight,
  }
}

const countText = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`

export function CustomerWarehousePage({ active, onDirtyChange, request, openScreen }: ScreenProps) {
  const queryClient = useQueryClient()
  const { hasPermission, session } = useAuth()
  const mayEdit = hasPermission(storagePermissions.storageEdit)
  const capabilitiesQuery = useStorageCapabilities()
  const capabilities = capabilitiesQuery.data
  const usable = capabilities?.orders === true

  // ---- Geladener Auftrag ----------------------------------------------------------------------------
  const [orderId, setOrderId] = useState<string | null>(null)
  const orderQuery = useStorageOrder(orderId)
  const order = orderId === null ? undefined : orderQuery.data
  const canEdit = mayEdit && order?.canEdit === true

  const [upperTab, setUpperTab] = useState<UpperTab>('lines')
  const [lowerTab, setLowerTab] = useState<LowerTab>('goods')
  const [rentJournalPage, setRentJournalPage] = useState(1)
  const [goodsJournalPage, setGoodsJournalPage] = useState(1)
  const rentJournal = useRentJournal(orderId, rentJournalPage, upperTab === 'journal')
  const goodsJournal = useGoodsJournal(orderId, goodsJournalPage, lowerTab === 'journal')

  const [selectedLineId, setSelectedLineId] = useState<string | null>(null)
  const [linesSearch, setLinesSearch] = useState('')
  const [goodsSearch, setGoodsSearch] = useState('')
  const [added, setAdded] = useState<SelectableGood[]>([])
  const [edits, setEdits] = useState<Record<string, GoodEdit>>({})
  const [marked, setMarked] = useState<ReadonlySet<string>>(new Set())
  const [currentGoodId, setCurrentGoodId] = useState<string | null>(null)
  const [barLocation, setBarLocation] = useState<LocationChoice | null>(null)

  const [dialog, setDialog] = useState<DialogKind>(null)
  const [searchForm, setSearchForm] = useState<StorageSearchForm | null>(null)
  const [busy, setBusy] = useState(false)
  const [actionFailure, setActionFailure] = useState<unknown>(null)
  const [dialogFailure, setDialogFailure] = useState<unknown>(null)
  const [notice, setNotice] = useState<string | null>(null)
  /** Meldung zu Gütern der «Auswahl», die beim Auffrischen entfallen sind. */
  const [selectionNotice, setSelectionNotice] = useState<string | null>(null)

  // ---- Lagermiete-Zeilen ----------------------------------------------------------------------------
  const lines = useMemo(() => order?.lines ?? [], [order])
  const selectedLine = lines.find((line) => line.id === selectedLineId) ?? null
  /** Zeile für «Buchung», «Konto schliessen» und «Konto öffnen»: die gewählte, sofern die Schnellsuche sie zeigt. */
  const actionLine = selectedLine !== null && rentLineMatches(linesSearch, selectedLine) ? selectedLine : null

  // Hat der Auftrag genau eine offene Zeile, ist sie vorgewählt (5.4); eine verschwundene Wahl fällt weg.
  useEffect(() => {
    if (selectedLineId !== null) {
      if (!lines.some((line) => line.id === selectedLineId)) {
        setSelectedLineId(null)
      }
      return
    }
    const open = lines.filter((line) => !line.isClosed)
    const only = open.length === 1 ? open[0] : undefined
    if (only !== undefined) {
      setSelectedLineId(only.id)
    }
  }, [lines, selectedLineId])

  // ---- Gütertabelle ---------------------------------------------------------------------------------
  const rows = useMemo<GoodRow[]>(() => {
    if (order === undefined) {
      return []
    }
    const storedIds = new Set(order.goods.map((good) => good.id))
    const fresh = added.filter((good) => !storedIds.has(good.id)).map((good) => newRow(good, edits[good.id]))
    return [...fresh, ...order.goods.map((good) => storedRow(good, edits[good.id]))]
  }, [order, added, edits])
  const visibleRows = useMemo(
    () => rows.filter((row) => matchesTerm(goodsSearch, [String(row.uniqueNumber), labelText(row.labelNumber), row.owner, row.description, row.remarks, row.location?.path])),
    [rows, goodsSearch],
  )
  const changed = useMemo(() => rows.filter(isChangedRow), [rows])
  const dirty = changed.length > 0
  /**
   * Gewählte Zeile und Ziele von «Übernehmen» und «Teilauslagerung»: die angehakten Zeilen, sonst die gewählte –
   * aber nur, was die Schnellsuche zeigt. `hiddenMarked` zählt die angehakten Zeilen, die sie ausblendet.
   */
  const {
    current: currentGood,
    targets,
    storedTargets,
    hiddenMarked,
  } = useMemo(() => goodTargetsOf(rows, visibleRows, marked, currentGoodId), [rows, visibleRows, marked, currentGoodId])

  /** Lagermiete-Zeile für «Speichern»: die gewählte; für blosse Umlagerungen ersatzweise die Zeile des Guts. */
  const targetLine =
    selectedLine ?? (changed.length > 0 && changed.every((row) => !row.isNew && row.isStored) ? (lines.find((line) => line.id === changed[0]?.rentAccountLineId) ?? null) : null)

  const resetOrderState = () => {
    setAdded([])
    setEdits({})
    setMarked(new Set())
    setCurrentGoodId(null)
    setSelectedLineId(null)
    setLinesSearch('')
    setGoodsSearch('')
    setRentJournalPage(1)
    setGoodsJournalPage(1)
    setActionFailure(null)
    setNotice(null)
    setSelectionNotice(null)
  }

  /** Vor dem Wechsel des Auftrags: nicht gespeicherte Änderungen der Gütertabelle nur nach Rückfrage verwerfen. */
  const mayLeave = () => !dirty || window.confirm('Die Gütertabelle enthält nicht gespeicherte Änderungen. Verwerfen?')

  const accountAttempt = useRef<string | null>(null)

  const reloadOrder = async (id: string) => {
    await queryClient.invalidateQueries({ queryKey: storageOrderScopeQueryKey(id) })
  }

  /** Nach einer gelungenen Änderung: «Mietkonto», «Güter», «Korrektur» und «Lager» zeigen sonst den alten Stand. */
  const markNeighboursStale = () => invalidateAll(queryClient, staleAfterStorageChange)

  const showOrder = (id: string) => {
    resetOrderState()
    accountAttempt.current = null
    if (id === orderId) {
      void reloadOrder(id)
    } else {
      setOrderId(id)
    }
  }

  useScreenRequest(request, (incoming) => {
    if (incoming.recordId !== undefined && incoming.recordId !== '' && mayLeave()) {
      setDialog(null)
      showOrder(incoming.recordId)
    }
  })

  // ---- Aktionen -------------------------------------------------------------------------------------
  /** Führt eine Aktion aus, lädt den Auftrag neu und verwirft die Nachbarmasken; ein Konflikt (409) erscheint mit «Neu laden». */
  const run = async (action: () => Promise<string | null>, inDialog: boolean): Promise<boolean> => {
    setBusy(true)
    setActionFailure(null)
    setDialogFailure(null)
    setNotice(null)
    try {
      const message = await action()
      setNotice(message)
      markNeighboursStale()
      if (orderId !== null) {
        await reloadOrder(orderId)
      }
      return true
    } catch (failure) {
      if (inDialog && !isConflict(failure)) {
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

  // Öffnen (5.1): fehlen Lagermiete-Zeilen und darf der Benutzer ändern, eröffnet die Maske das Konto – je
  // geladenem Auftrag einmal, damit ein Fehler des Servers keine Schleife auslöst.
  const missingLines = order?.missingLineCount ?? 0
  const orderSettled = order !== undefined && !orderQuery.isFetching
  useEffect(() => {
    if (orderId === null || !orderSettled || !canEdit || missingLines === 0 || accountAttempt.current === orderId) {
      return
    }
    accountAttempt.current = orderId
    setBusy(true)
    customerStorageApi
      .openAccount(orderId)
      .then(async (opened) => {
        if (opened.createdLines > 0) {
          setNotice(`Das Lagermiete-Konto ist eröffnet (${countText(opened.createdLines, 'Zeile', 'Zeilen')}).`)
          invalidateAll(queryClient, staleAfterStorageChange)
        }
        await queryClient.invalidateQueries({ queryKey: storageOrderScopeQueryKey(orderId) })
      })
      .catch((failure: unknown) => setActionFailure(failure))
      .finally(() => setBusy(false))
  }, [orderId, orderSettled, canEdit, missingLines, queryClient])

  const openDialog = (kind: DialogKind) => {
    setDialogFailure(null)
    setDialog(kind)
  }

  const onSearchConfirm = (row: StorageOrderRow, form: StorageSearchForm) => {
    if (!mayLeave()) {
      return
    }
    setSearchForm(form)
    showOrder(row.orderId)
    setDialog(null)
  }

  /** «Neu» (A-KL-21): eröffnet das Lagermiete-Konto des gewählten Auftrags und zeigt ihn. */
  const onNewConfirm = async (row: StorageOrderRow, form: StorageSearchForm) => {
    if (!mayLeave()) {
      return
    }
    setSearchForm(form)
    setBusy(true)
    setDialogFailure(null)
    try {
      const opened = await customerStorageApi.openAccount(row.orderId)
      if (opened.createdLines > 0) {
        markNeighboursStale()
      }
      showOrder(row.orderId)
      accountAttempt.current = row.orderId
      setNotice(opened.createdLines > 0 ? `Das Lagermiete-Konto ist eröffnet (${countText(opened.createdLines, 'Zeile', 'Zeilen')}).` : 'Das Lagermiete-Konto besteht bereits.')
      setDialog(null)
    } catch (failure) {
      setDialogFailure(failure)
    } finally {
      setBusy(false)
    }
  }

  const bookLine = async (input: LineBookingInput) => {
    if (actionLine !== null && (await run(async () => (await customerStorageApi.bookLine(actionLine.id, input), 'Die Buchung ist erfasst.'), true))) {
      setDialog(null)
    }
  }

  const setLineClosed = (isClosed: boolean) => {
    if (actionLine !== null) {
      void run(async () => (await customerStorageApi.setLineClosed(actionLine.id, actionLine.version, isClosed), isClosed ? 'Die Zeile ist geschlossen.' : 'Die Zeile ist wieder offen.'), false)
    }
  }

  const bookGood = async (input: GoodBookingInput) => {
    if (currentGood !== null && (await run(async () => (await customerStorageApi.bookGood(currentGood.id, input), 'Die Buchung ist erfasst.'), true))) {
      setDialog(null)
    }
  }

  const onSelection = (goods: SelectableGood[]) => {
    setAdded((current) => [...current, ...goods.filter((good) => !current.some((entry) => entry.id === good.id))])
    setCurrentGoodId(goods[0]?.id ?? currentGoodId)
    setGoodsSearch('')
    setLowerTab('goods')
    setDialog(null)
  }

  const patchEdit = (id: string, patch: (edit: GoodEdit) => GoodEdit) => setEdits((current) => ({ ...current, [id]: patch(current[id] ?? {}) }))

  const onLocation = (id: string, location: LocationChoice | null | undefined) =>
    patchEdit(id, (edit) => {
      if (location !== undefined) {
        return { ...edit, location }
      }
      const { location: _dropped, ...rest } = edit
      return rest
    })

  const applyLocation = () => {
    if (barLocation === null || targets.length === 0) {
      return
    }
    setEdits((current) => {
      const next = { ...current }
      for (const row of targets) {
        next[row.id] = { ...next[row.id], location: barLocation }
      }
      return next
    })
    setNotice(appliedLocationNotice(targets.length, hiddenMarked))
  }

  const dropNew = (id: string) => {
    setAdded((current) => current.filter((good) => good.id !== id))
    setEdits((current) => {
      const { [id]: _dropped, ...rest } = current
      return rest
    })
    setMarked((current) => {
      const next = new Set(current)
      next.delete(id)
      return next
    })
  }

  /** «Speichern» (5.4): prüft die Zeilen und fragt dann die Valuta. */
  const startSave = () => {
    if (!canEdit || busy || changed.length === 0) {
      return
    }
    setNotice(null)
    const withoutLocation = changed.filter((row) => row.location === null)
    if (withoutLocation.length > 0) {
      const names = withoutLocation.slice(0, 5).map(goodCaption).join('; ')
      setActionFailure(new Error(`Jede neue oder geänderte Zeile braucht einen Lagerort. Ohne Lagerort: ${names}${withoutLocation.length > 5 ? ' …' : ''}`))
      return
    }
    if (changed.some((row) => row.netWeight === null)) {
      setActionFailure(new Error('Das Nettogewicht ist keine Zahl (höchstens zwei Nachkommastellen).'))
      return
    }
    if (targetLine === null) {
      setUpperTab('lines')
      setActionFailure(new Error('Bitte die Lagermiete-Zeile wählen (Reiter «Artikel»).'))
      return
    }
    if (targetLine.isClosed && changed.some((row) => row.isNew || !row.isStored)) {
      setActionFailure(new Error('Die gewählte Lagermiete-Zeile ist geschlossen; auf sie wird nicht eingelagert.'))
      return
    }
    setActionFailure(null)
    openDialog('valueDate')
  }

  const save = async (valueDate: string) => {
    if (orderId === null || targetLine === null) {
      return
    }
    const placements = changed.map((row) => ({ goodId: row.id, expectedVersion: row.version, locationId: row.location?.id ?? null, netWeight: row.netWeight ?? 0 }))
    const done = await run(async () => {
      const result = await customerStorageApi.storeGoods(orderId, targetLine.id, valueDate, placements)
      setAdded([])
      setEdits({})
      setMarked(new Set())
      const parts = [
        result.storedIn > 0 ? `${result.storedIn} eingelagert` : '',
        result.relocated > 0 ? `${result.relocated} umgelagert` : '',
        result.unchanged > 0 ? `${result.unchanged} ohne Bewegung` : '',
      ].filter((part) => part !== '')
      return parts.length === 0 ? 'Gespeichert.' : `Gespeichert: ${parts.join(', ')}.`
    }, true)
    if (done) {
      setDialog(null)
    }
  }

  /**
   * «Teilauslagerung» (5.6): fragt zuerst nach offenen Änderungen, dann nach der Auslagerung (A-KL-20). Die
   * Rückfrage nennt die Güter; ausgelagert wird nur, was die Schnellsuche zeigt.
   */
  const partialRemoval = () => {
    if (orderId === null || storedTargets.length === 0) {
      return
    }
    if (dirty) {
      if (window.confirm('Änderungen zuerst speichern?\n\nDie Gütertabelle enthält nicht gespeicherte Änderungen. «OK» öffnet das Speichern; die Teilauslagerung danach erneut wählen.')) {
        startSave()
      }
      return
    }
    if (!window.confirm(removalQuestion(storedTargets, hiddenMarked))) {
      return
    }
    const goods = storedTargets.map((row) => ({ goodId: row.id, expectedVersion: row.version }))
    void run(async () => {
      const count = await customerStorageApi.removeGoods(orderId, goods)
      // Die Häkchen der ausgelagerten Güter fallen weg; die ausgeblendeten bleiben.
      setMarked((current) => {
        const next = new Set(current)
        for (const good of goods) {
          next.delete(good.goodId)
        }
        return next
      })
      return `${countText(count, 'Gut', 'Güter')} ausgelagert.`
    }, false)
  }

  const refresh = () => {
    if (orderId === null) {
      void capabilitiesQuery.refetch()
      return
    }
    if (dirty && !window.confirm('Die nicht gespeicherten Änderungen der Gütertabelle verwerfen und neu laden?')) {
      return
    }
    showOrder(orderId)
  }

  /**
   * Nach einem Konflikt: den Auftrag neu laden und die Güter der «Auswahl» auffrischen (Versionsmarke, Felder);
   * die Eingaben der Gütertabelle bleiben für den nächsten Versuch. Güter, die nicht mehr wählbar sind, fallen
   * samt ihren Eingaben aus der Tabelle und werden gemeldet.
   */
  const reloadAfterConflict = async () => {
    setActionFailure(null)
    setSelectionNotice(null)
    if (orderId === null) {
      return
    }
    const chosen = added
    setBusy(true)
    try {
      const [, fresh] = await Promise.all([
        reloadOrder(orderId),
        chosen.length === 0 ? null : readSelectableAgain((search, page) => customerStorageApi.selectableGoods(orderId, search, page, storagePageSizes.refresh), chosen),
      ])
      if (fresh !== null) {
        const refreshed = reconcileSelection(chosen, fresh)
        const droppedIds = new Set(refreshed.dropped.map((good) => good.id))
        setAdded(refreshed.kept)
        if (droppedIds.size > 0) {
          setEdits((current) => Object.fromEntries(Object.entries(current).filter(([id]) => !droppedIds.has(id))))
          setMarked((current) => new Set([...current].filter((id) => !droppedIds.has(id))))
        }
        setSelectionNotice(droppedSelectionText(refreshed.dropped))
      }
      setNotice('Neu geladen. Bitte die Aktion wiederholen.')
    } catch (failure) {
      setActionFailure(failure)
    } finally {
      setBusy(false)
    }
  }

  const openOrder = (id: string) => {
    const result = openScreen?.('Order', { recordId: id })
    if (result !== undefined && result !== 'opened') {
      setNotice(result === 'denied' ? 'Die Maske «Auftrag» ist für Sie nicht freigegeben.' : 'Die Maske «Auftrag» steht nicht zur Verfügung.')
    }
  }

  // ---- Suche (F3), Speichern (Ctrl+S), ungespeicherte Eingaben --------------------------------------
  const autoOpened = useRef(false)
  useEffect(() => {
    if (active && usable && !autoOpened.current && orderId === null) {
      autoOpened.current = true
      setDialog((current) => current ?? 'search')
    }
  }, [active, usable, orderId])

  const onSaveKey = useEffectEvent(() => startSave())
  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'F3' && !event.ctrlKey && !event.altKey && !event.metaKey) {
        event.preventDefault()
        if (usable) {
          setDialog((current) => current ?? 'search')
        }
      } else if ((event.ctrlKey || event.metaKey) && !event.altKey && event.key.toLowerCase() === 's') {
        event.preventDefault()
        if (dialog === null) {
          onSaveKey()
        }
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active, usable, dialog])

  useEffect(() => {
    onDirtyChange?.(dirty || dialog === 'lineBooking' || dialog === 'goodBooking')
  }, [dirty, dialog, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])

  // ---- Anzeige --------------------------------------------------------------------------------------
  const loaded = order !== undefined
  const loading = orderId !== null && orderQuery.isLoading
  const conflict = isConflict(actionFailure)
  const loadError = capabilitiesQuery.error ?? (orderId !== null ? orderQuery.error : null)
  const accountHint = loaded && missingLines > 0 && !busy ? 'Lagermiete-Konto noch nicht eröffnet' : null
  const ownDepartmentId = session?.department?.id ?? ''
  const targetLineCaption = targetLine === null ? '' : `${targetLine.itemNumber} ${targetLine.itemName}`.trim()

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Kundenlager</ScreenTitle>
        <ToolbarButton
          icon="plus"
          onClick={() => openDialog('new')}
          disabled={!usable || !mayEdit || busy}
          title={mayEdit ? 'Lagermiete-Konto für einen Auftrag eröffnen' : 'Verlangt das Recht «Kundenlager ändern».'}
        >
          Neu
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="print" onClick={() => openDialog('print')} disabled={capabilities === undefined}>
          Drucken
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="search" onClick={() => openDialog('search')} disabled={!usable} title="Suchen (F3)">
          Suchen
        </ToolbarButton>
        <StorageQuickSearch
          disabled={!usable}
          onPick={(row) => {
            if (!mayLeave()) {
              return false
            }
            showOrder(row.orderId)
            return true
          }}
        />
        <ToolbarButton icon="refresh" onClick={refresh} disabled={busy || orderQuery.isFetching}>
          {orderQuery.isFetching && !orderQuery.isLoading ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        <div className="ml-auto flex min-w-0 items-center gap-3 text-xs text-ink-subtle">
          {busy && <Spinner />}
          {notice !== null && (
            <span className="truncate text-ink-muted" role="status" title={notice}>
              {notice}
            </span>
          )}
          {dirty && <span className="shrink-0 font-medium text-warning-text">{countText(changed.length, 'Zeile', 'Zeilen')} nicht gespeichert</span>}
          {capabilities !== undefined && (!mayEdit || (loaded && !canEdit)) && (
            <span className="inline-flex shrink-0 items-center gap-1.5">
              <Icon name="lock" size={14} />
              Nur Lesen
            </span>
          )}
        </div>
      </Toolbar>

      {capabilities !== undefined && !capabilities.orders && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Die Aufträge sind nicht angeschlossen; das Kundenlager lässt sich nicht öffnen.</p>
        </Banner>
      )}
      {loadError && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={() => (orderId === null ? void capabilitiesQuery.refetch() : void orderQuery.refetch())}>Erneut laden</BannerAction>}>
          <p className="font-medium">{messageOf(loadError)}</p>
        </Banner>
      )}
      {actionFailure !== null && (
        <Banner
          tone={conflict ? 'warning' : 'error'}
          role="alert"
          action={conflict ? <BannerAction onClick={() => void reloadAfterConflict()}>Neu laden</BannerAction> : <BannerAction onClick={() => setActionFailure(null)}>Schliessen</BannerAction>}
        >
          <p className="font-medium">{conflict ? 'Die Daten wurden inzwischen geändert. Bitte neu laden und die Aktion wiederholen.' : messageOf(actionFailure)}</p>
        </Banner>
      )}
      {selectionNotice !== null && (
        <Banner tone="warning" role="alert" action={<BannerAction onClick={() => setSelectionNotice(null)}>Schliessen</BannerAction>}>
          <p className="font-medium">{selectionNotice}</p>
        </Banner>
      )}

      <StorageOrderHeader header={order?.header ?? null} hint={accountHint} onOpenOrder={openScreen === undefined ? undefined : openOrder} />

      <div className="flex min-h-0 flex-1 flex-col">
        {/* ---- Lagermiete: Artikel | Journal ---- */}
        <section aria-label="Lagermiete" className="flex min-h-0 basis-0 grow-[47] flex-col border-b border-line">
          <TabBar>
            <TabButton tab="lines" current={upperTab} onSelect={setUpperTab}>
              Artikel
            </TabButton>
            <TabButton tab="journal" current={upperTab} onSelect={setUpperTab}>
              Journal
            </TabButton>
            <div className="flex min-w-0 flex-1 flex-wrap items-center gap-2 py-1">
              {upperTab === 'lines' ? (
                <RentLinesActions
                  canEdit={canEdit}
                  busy={busy || orderQuery.isFetching}
                  line={actionLine}
                  loaded={loaded}
                  search={linesSearch}
                  onSearch={setLinesSearch}
                  onBook={() => openDialog('lineBooking')}
                  onClose={() => setLineClosed(true)}
                  onOpen={() => setLineClosed(false)}
                />
              ) : (
                loaded && <JournalPager query={rentJournal} page={rentJournalPage} onPage={setRentJournalPage} />
              )}
            </div>
          </TabBar>
          {upperTab === 'lines' ? (
            <RentLinesTab lines={lines} loaded={loaded} loading={loading} selectedId={selectedLineId} search={linesSearch} onSelect={setSelectedLineId} />
          ) : (
            <RentJournalTab query={rentJournal} loaded={loaded} />
          )}
        </section>

        {/* ---- Güter | Journal ---- */}
        <section aria-label="Güter" className="flex min-h-0 basis-0 grow-[53] flex-col">
          <TabBar>
            <TabButton tab="goods" current={lowerTab} onSelect={setLowerTab}>
              Güter
            </TabButton>
            <TabButton tab="journal" current={lowerTab} onSelect={setLowerTab}>
              Journal
            </TabButton>
            <div className="flex min-w-0 flex-1 flex-wrap items-center gap-2 py-1">
              {lowerTab === 'goods' ? (
                <StoredGoodsActions
                  canEdit={canEdit}
                  busy={busy || orderQuery.isFetching}
                  loaded={loaded}
                  changedCount={changed.length}
                  current={currentGood}
                  targetCount={targets.length}
                  storedTargetCount={storedTargets.length}
                  search={goodsSearch}
                  onSearch={setGoodsSearch}
                  barLocation={barLocation}
                  onBarLocation={setBarLocation}
                  onSelect={() => openDialog('selection')}
                  onSave={startSave}
                  onBook={() => openDialog('goodBooking')}
                  onApply={applyLocation}
                  onPartialRemoval={partialRemoval}
                />
              ) : (
                loaded && <JournalPager query={goodsJournal} page={goodsJournalPage} onPage={setGoodsJournalPage} />
              )}
            </div>
          </TabBar>
          {lowerTab === 'goods' && hiddenMarked > 0 && (
            <Banner tone="info" role="status" action={<BannerAction onClick={() => setGoodsSearch('')}>Suche leeren</BannerAction>}>
              <p>{hiddenMarkedHint(hiddenMarked)}</p>
            </Banner>
          )}
          {lowerTab === 'goods' ? (
            <StoredGoodsTab
              rows={visibleRows}
              loaded={loaded}
              loading={loading}
              canEdit={canEdit}
              busy={busy}
              filtered={rows.length > 0}
              currentId={currentGoodId}
              marked={marked}
              onCurrent={setCurrentGoodId}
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
              onToggleAll={(on) =>
                setMarked((current) => {
                  const next = new Set(current)
                  for (const row of visibleRows) {
                    if (on) {
                      next.add(row.id)
                    } else {
                      next.delete(row.id)
                    }
                  }
                  return next
                })
              }
              onLocation={onLocation}
              onNetWeight={(id, text) => patchEdit(id, (edit) => ({ ...edit, netWeight: text }))}
              onDropNew={dropNew}
            />
          ) : (
            <GoodsJournalTab query={goodsJournal} loaded={loaded} />
          )}
        </section>
      </div>

      {(dialog === 'search' || dialog === 'new') && capabilities !== undefined && (
        <StorageSearchDialog
          key={dialog}
          mode={dialog === 'new' ? 'new' : 'open'}
          capabilities={capabilities}
          initial={searchForm ?? emptyStorageSearchForm(ownDepartmentId)}
          busy={busy}
          failure={dialogFailure}
          onCancel={() => setDialog(null)}
          onConfirm={(row, form) => (dialog === 'new' ? void onNewConfirm(row, form) : onSearchConfirm(row, form))}
        />
      )}
      {dialog === 'lineBooking' && actionLine !== null && order !== undefined && (
        <RentBookingDialog
          line={actionLine}
          orderNumber={order.header.number}
          busy={busy}
          failure={dialogFailure}
          onCancel={() => setDialog(null)}
          onConfirm={(input) => void bookLine(input)}
        />
      )}
      {dialog === 'goodBooking' && currentGood !== null && (
        <GoodBookingDialog good={currentGood} busy={busy} failure={dialogFailure} onCancel={() => setDialog(null)} onConfirm={(input) => void bookGood(input)} />
      )}
      {dialog === 'selection' && order !== undefined && (
        <GoodsSelectionDialog
          orderId={order.header.orderId}
          customerName={order.header.customerName}
          alreadyChosen={new Set(added.map((good) => good.id))}
          onCancel={() => setDialog(null)}
          onConfirm={onSelection}
        />
      )}
      {dialog === 'valueDate' && targetLine !== null && (
        <StoreValueDateDialog
          newCount={changed.filter((row) => row.isNew).length}
          changedCount={changed.filter((row) => !row.isNew).length}
          lineCaption={targetLineCaption}
          busy={busy}
          failure={dialogFailure}
          onCancel={() => setDialog(null)}
          onConfirm={(valueDate) => void save(valueDate)}
        />
      )}
      {dialog === 'print' && capabilities !== undefined && (
        <StoragePrintDialog
          capabilities={capabilities}
          order={order === undefined ? null : { orderId: order.header.orderId, number: order.header.number }}
          onClose={() => setDialog(null)}
        />
      )}
    </Screen>
  )
}
