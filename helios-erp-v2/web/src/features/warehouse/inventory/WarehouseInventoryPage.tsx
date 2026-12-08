import { useQuery, useQueryClient } from '@tanstack/react-query'
import { memo, useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Bar,
  Button,
  ListMessage,
  NumberInput,
  Pager,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
  TabBar,
  TabButton,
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
import { bookingsQueryKey, type StockBookingResult } from '../bookings/bookingsApi'
import { structureQueryKey } from '../structure/structureApi'
import { formatQuantity } from '../structure/structureFormat'
import {
  comparisonKey,
  inventoryApi,
  inventoryCountPageQueryKey,
  inventoryCountPageSize,
  inventoryCountsQueryKey,
  inventoryLimits,
  inventoryMessageOf,
  inventoryOptionsQueryKey,
  inventoryQueryKey,
  inventoryRunQueryKey,
  parseInventoryQuantity,
  type InventoryComparisonRow,
  type InventoryCount,
  type InventoryCountInput,
  type InventoryRun,
  type InventoryRunRow,
} from './inventoryApi'
import { InventoryCountDialog, InventoryNameDialog } from './InventoryDialogs'
import { emptyInventorySearchForm, InventorySearchDialog, type InventorySearchForm } from './InventorySearchDialog'

// Maske «Lager Inventur» (Menüschlüssel `WarehouseInventory`; Original `WarehouseInventory.resolved.xml`;
// Entwurf «Lager» 2.2, 8.5 «L5»): ein einzelner Inventurlauf, geladen über «Suchen» (F3) oder «Neu»; keine
// dauernd sichtbare Liste. Kopf mit Bezeichnung und «Status: …», darunter die Leiste «Speichern»
// (Korrekturen verbuchen), «Inventardaten komprimieren», «Bezeichnung ändern» und neu «Zählung erfassen»,
// dann die drei Reiter. Berichtigt gegenüber dem Original: «Aktualisieren» liest neu (F-L22), der Vergleich
// zeigt auch Bestand ohne Zählung und Zählung ohne Bestand (F-L18), die Korrektur 0 ist möglich (F-L19),
// verbucht wird in einem Schritt (F-L24), das Journal zeigt die Seriennummer (F-L31). Die Ankreuzspalte, «Drucken»
// und die Menüpunkte «Speichern» und «Löschen» des Originals hatten keine Wirkung und entfallen (W-L13).
// Rechte und Bereich prüft der Server; die Schaltflächen folgen den Angaben `can…` des Laufs.

type TabKey = 'comparison' | 'lines' | 'journal'

type DialogKind = 'search' | 'new' | 'rename' | 'count' | null

interface Notice {
  tone: 'success' | 'warning' | 'error'
  text: string
  details: string[]
  /** Jemand hat den Lauf oder den Bestand inzwischen geändert (409): «Aktualisieren» anbieten. */
  conflict?: boolean
}

const failureNotice = (failure: unknown): Notice => {
  const conflict = failure instanceof ApiError && failure.isConflict
  return {
    tone: conflict ? 'warning' : 'error',
    text: inventoryMessageOf(failure),
    details: failure instanceof ApiError ? failure.details.map((detail) => detail.message).filter((text) => text !== failure.message) : [],
    conflict,
  }
}

const plural = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`

interface ComparisonRowProps {
  row: InventoryComparisonRow
  /** Eingetragene Korrektur als Text; leer = keine Korrektur. */
  text: string
  /** Fehler des Servers zu dieser Zeile. */
  issue: string | undefined
  disabled: boolean
  onChange: (key: string, text: string) => void
}

/** Zeile des Reiters «Vergleich und Korrektur». Für sich gemerkt, damit eine Eingabe nicht alle Zeilen neu zeichnet. */
const ComparisonRowView = memo(function ComparisonRowView({ row, text, issue, disabled, onChange }: ComparisonRowProps) {
  const key = comparisonKey(row)
  const parsed = parseInventoryQuantity(text)
  const tone = issue !== undefined ? 'invalid' : row.canCorrect && parsed !== undefined ? 'changed' : undefined
  return (
    <Tr plain tone={tone} title={issue}>
      <Td>{row.itemName}</Td>
      <Td numeric muted={row.isUncounted}>
        {row.isUncounted ? 'nicht gezählt' : formatQuantity(row.countedQuantity)}
      </Td>
      <Td numeric>{row.systemQuantity === null ? '' : formatQuantity(row.systemQuantity)}</Td>
      <Td numeric>
        {row.canCorrect ? (
          <NumberInput
            aria-label={`Effektive Lagermenge für ${row.itemName} am Ort ${row.locationPath}`}
            className="w-36"
            maxLength={16}
            invalid={parsed === null || issue !== undefined}
            title={parsed === null ? 'Eine Zahl ab 0 mit höchstens zwei Nachkommastellen; leer = keine Korrektur.' : issue}
            disabled={disabled}
            value={text}
            onChange={(event) => onChange(key, event.target.value)}
          />
        ) : row.correctedQuantity !== null ? (
          formatQuantity(row.correctedQuantity)
        ) : (
          ''
        )}
      </Td>
      <Td>{row.locationPath}</Td>
    </Tr>
  )
})

export function WarehouseInventoryPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()

  const [runId, setRunId] = useState<string | null>(null)
  const [tab, setTab] = useState<TabKey>('comparison')
  const [dialog, setDialog] = useState<DialogKind>(null)
  const [searchForm, setSearchForm] = useState<InventorySearchForm | null>(null)
  const [corrections, setCorrections] = useState<ReadonlyMap<string, string>>(new Map())
  const [issues, setIssues] = useState<ReadonlyMap<string, string>>(new Map())
  const [journalPage, setJournalPage] = useState(1)
  const [busy, setBusy] = useState(false)
  const [notice, setNotice] = useState<Notice | null>(null)
  const [dialogFailure, setDialogFailure] = useState<unknown>(null)
  const [countsAdded, setCountsAdded] = useState(0)

  // ---- Daten ------------------------------------------------------------------------------------
  const optionsQuery = useQuery({ queryKey: inventoryOptionsQueryKey, queryFn: inventoryApi.options, staleTime: 60_000 })
  const options = optionsQuery.data
  const canEdit = options?.canEdit === true

  const runQuery = useQuery({
    queryKey: inventoryRunQueryKey(runId ?? ''),
    queryFn: () => inventoryApi.get(runId ?? ''),
    enabled: runId !== null,
  })
  const run = runId === null ? undefined : runQuery.data

  const countsQuery = useQuery({
    queryKey: inventoryCountPageQueryKey(runId ?? '', journalPage),
    queryFn: () => inventoryApi.counts(runId ?? '', journalPage),
    enabled: runId !== null && tab === 'journal',
    // Beim Blättern bleibt die vorige Seite stehen, bis die nächste da ist – aber nie die eines anderen Laufs.
    placeholderData: (previous, previousQuery) => (previousQuery?.queryKey[3] === runId ? previous : undefined),
  })
  const countPage = runId === null ? undefined : countsQuery.data

  // ---- Korrekturen ------------------------------------------------------------------------------
  const comparison = useMemo(() => run?.comparison ?? [], [run])

  /** Die eingetragenen Korrekturen in der Reihenfolge der Anzeige; `value` ist `null` bei einer unlesbaren Eingabe. */
  const entered = useMemo(() => {
    const list: Array<{ row: InventoryComparisonRow; key: string; value: number | null }> = []
    for (const row of comparison) {
      if (!row.canCorrect) {
        continue
      }
      const key = comparisonKey(row)
      const value = parseInventoryQuantity(corrections.get(key) ?? '')
      if (value !== undefined) {
        list.push({ row, key, value })
      }
    }
    return list
  }, [comparison, corrections])

  const invalidCount = entered.filter((entry) => entry.value === null).length
  const dirty = entered.length > 0
  const tooMany = entered.length > inventoryLimits.maxCorrections
  const loading = busy || runQuery.isFetching
  const canSave = run?.canBook === true && dirty && invalidCount === 0 && !tooMany && !loading

  const changeCorrection = useCallback((key: string, text: string) => {
    setCorrections((current) => {
      const next = new Map(current)
      if (text === '') {
        next.delete(key)
      } else {
        next.set(key, text)
      }
      return next
    })
    setIssues((current) => {
      if (!current.has(key)) {
        return current
      }
      const next = new Map(current)
      next.delete(key)
      return next
    })
  }, [])

  // Nicht gespeichert sind die eingetragenen Korrekturen und was in den Dialogen mit Eingabe steht.
  useEffect(() => {
    onDirtyChange?.(dirty || dialog === 'new' || dialog === 'rename' || dialog === 'count')
  }, [dirty, dialog, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])

  // ---- Suchen (F3), Neu, Aktualisieren ----------------------------------------------------------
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

  const confirmDiscard = () => !dirty || window.confirm('Die eingetragenen Korrekturen sind nicht verbucht. Verwerfen?')

  const openDialog = (kind: DialogKind) => {
    setDialogFailure(null)
    setCountsAdded(0)
    setDialog(kind)
  }

  /** Übernimmt den vom Server neu gelesenen Lauf (gültige Versionsmarke). */
  const adopt = (next: InventoryRun) => queryClient.setQueryData(inventoryRunQueryKey(next.id), next)

  const show = (id: string) => {
    setRunId(id)
    setCorrections(new Map())
    setIssues(new Map())
    setJournalPage(1)
    setTab('comparison')
    setNotice(null)
  }

  /** Liest den Lauf und das Journal neu; die eingetragenen Korrekturen bleiben stehen. */
  const refresh = () => {
    setNotice(null)
    setIssues(new Map())
    void queryClient.invalidateQueries({ queryKey: inventoryOptionsQueryKey })
    if (runId !== null) {
      void queryClient.invalidateQueries({ queryKey: inventoryRunQueryKey(runId) })
      void queryClient.invalidateQueries({ queryKey: inventoryCountsQueryKey(runId) })
    }
  }

  const onNew = () => {
    if (confirmDiscard()) {
      openDialog('new')
    }
  }

  const onSearchConfirm = (row: InventoryRunRow, form: InventorySearchForm) => {
    if (row.id === runId) {
      setSearchForm(form)
      setDialog(null)
      refresh()
      return
    }
    if (!confirmDiscard()) {
      return
    }
    setSearchForm(form)
    setDialog(null)
    show(row.id)
  }

  // ---- Aktionen ---------------------------------------------------------------------------------
  const create = async (name: string) => {
    setBusy(true)
    setDialogFailure(null)
    try {
      const created = await inventoryApi.create(name)
      adopt(created)
      show(created.id)
      setDialog(null)
      setNotice({ tone: 'success', text: `Die Inventur ${created.number} ist angelegt.`, details: [] })
      void queryClient.invalidateQueries({ queryKey: [...inventoryQueryKey, 'search'] })
    } catch (failure) {
      setDialogFailure(failure)
    } finally {
      setBusy(false)
    }
  }

  const rename = async (name: string) => {
    if (run === undefined) {
      return
    }
    setBusy(true)
    setDialogFailure(null)
    try {
      adopt(await inventoryApi.rename(run.id, run.version, name))
      setDialog(null)
      setNotice({ tone: 'success', text: 'Die Bezeichnung ist geändert.', details: [] })
      void queryClient.invalidateQueries({ queryKey: [...inventoryQueryKey, 'search'] })
    } catch (failure) {
      if (failure instanceof ApiError && failure.isConflict) {
        setDialog(null)
        setNotice(failureNotice(failure))
      } else {
        setDialogFailure(failure)
      }
    } finally {
      setBusy(false)
    }
  }

  const addCount = async (input: InventoryCountInput): Promise<boolean> => {
    if (run === undefined) {
      return false
    }
    setBusy(true)
    setDialogFailure(null)
    try {
      const next = await inventoryApi.addCount(run.id, input)
      adopt(next)
      setCountsAdded((count) => count + 1)
      // Die neue Zählung steht am Ende des Journals.
      setJournalPage(Math.max(1, Math.ceil(next.countTotal / inventoryCountPageSize)))
      void queryClient.invalidateQueries({ queryKey: inventoryCountsQueryKey(run.id) })
      return true
    } catch (failure) {
      setDialogFailure(failure)
      return false
    } finally {
      setBusy(false)
    }
  }

  /** Führt eine Aktion der Maske aus; ein Fehler steht danach als Meldung da. */
  const act = async (action: () => Promise<void>, success: string) => {
    setBusy(true)
    setNotice(null)
    try {
      await action()
      setNotice({ tone: 'success', text: success, details: [] })
    } catch (failure) {
      setNotice(failureNotice(failure))
    } finally {
      setBusy(false)
    }
  }

  const removeCount = (count: InventoryCount) => {
    if (run === undefined || !window.confirm(`Die Zählung «${count.itemName}», Menge ${formatQuantity(count.quantity)}, löschen?`)) {
      return
    }
    void act(async () => {
      const next = await inventoryApi.removeCount(run.id, count.id)
      adopt(next)
      setJournalPage((current) => Math.min(current, Math.max(1, Math.ceil(next.countTotal / inventoryCountPageSize))))
      await queryClient.invalidateQueries({ queryKey: inventoryCountsQueryKey(run.id) })
    }, 'Die Zählung ist gelöscht.')
  }

  const compress = () => {
    if (
      run === undefined ||
      !window.confirm('Die erfassten Zählungen werden je Lagerort und Artikel zusammengezählt. Komprimierte Zählungen lassen sich nicht mehr löschen. Fortfahren?')
    ) {
      return
    }
    void act(async () => {
      adopt(await inventoryApi.compress(run.id, run.version))
      await queryClient.invalidateQueries({ queryKey: inventoryCountsQueryKey(run.id) })
    }, 'Die Inventardaten sind komprimiert.')
  }

  /** «Speichern»: verbucht alle eingetragenen Korrekturen in einem Schritt; danach ist der Lauf abgeschlossen. */
  const save = async () => {
    if (run === undefined || !canSave) {
      return
    }
    const sent = entered
    const subject = sent.length === 1 ? 'Die Korrektur wird als Lagerbewegung' : `${sent.length} Korrekturen werden als Lagerbewegungen`
    if (
      !window.confirm(
        `${subject} verbucht (Valuta ${formatDate(run.date)}), und die Inventur wird abgeschlossen. Zeilen ohne Korrektur lassen sich danach nicht mehr korrigieren. Fortfahren?`,
      )
    ) {
      return
    }
    setBusy(true)
    setNotice(null)
    setIssues(new Map())
    let result: StockBookingResult
    try {
      result = await inventoryApi.book(
        run.id,
        run.version,
        sent.map(({ row, value }) => ({
          locationId: row.locationId,
          itemId: row.itemId,
          correctedQuantity: value ?? 0,
          expectedSystemQuantity: row.systemQuantity,
          expectedCountedQuantity: row.countedQuantity,
        })),
      )
    } catch (failure) {
      // Die Eingaben bleiben stehen: Nach «Aktualisieren» lassen sie sich prüfen und erneut verbuchen. Lehnt der
      // Server ab (4xx), ist nichts verbucht; die Meldungen nennen Stelle, Artikel und Lagerort der Korrektur.
      const notice = failureNotice(failure)
      const refused = failure instanceof ApiError && failure.status >= 400 && failure.status < 500
      setNotice(refused ? { ...notice, text: `Nichts verbucht. ${notice.text}` } : notice)
      setBusy(false)
      return
    }
    if (result.issues.length > 0) {
      // Die Zeile eines Fehlers ist die Stelle in den gesendeten Korrekturen, ab 1.
      const found = new Map<string, string>()
      const details: string[] = []
      for (const issue of result.issues) {
        const entry = sent[issue.lineNumber - 1]
        if (entry === undefined) {
          details.push(issue.message)
          continue
        }
        found.set(entry.key, found.has(entry.key) ? `${found.get(entry.key)} ${issue.message}` : issue.message)
        details.push(`${entry.row.itemName}, ${entry.row.locationPath}: ${issue.message}`)
      }
      setIssues(found)
      setNotice({ tone: 'error', text: `Nichts verbucht: ${plural(result.issues.length, 'Fehler', 'Fehler')}.`, details })
      setBusy(false)
      return
    }
    setCorrections(new Map())
    setNotice({
      tone: result.warnings.length > 0 ? 'warning' : 'success',
      text: `Die Inventur ist verbucht: ${plural(result.movementCount, 'Bewegung', 'Bewegungen')}.`,
      details: result.warnings,
    })
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: inventoryQueryKey }),
      queryClient.invalidateQueries({ queryKey: structureQueryKey }),
      queryClient.invalidateQueries({ queryKey: bookingsQueryKey }),
    ])
    setBusy(false)
  }

  // ---- Anzeige ----------------------------------------------------------------------------------
  const loadError = optionsQuery.error ?? (runId !== null ? runQuery.error : null)
  const journalPages = Math.max(1, countPage?.totalPages ?? 1)
  // Übernommene Läufe (Reg. C-088) stehen im Status des Altsystems, meist «erfasst»; sie sind Historie.
  const historyHint = run?.isHistory === true ? 'Diese Inventur stammt aus dem Altsystem und lässt sich nur ansehen.' : undefined
  const saveHint =
    run === undefined ? undefined
    : historyHint !== undefined ? historyHint
    : run.status === 1 ? 'Zuerst die Inventardaten komprimieren.'
    : run.status === 2 && run.openCountTotal > 0 ? 'Es bestehen noch nicht komprimierte Zählungen; bitte erneut komprimieren.'
    : run.status > 2 ? 'Die Inventur ist abgeschlossen.'
    : invalidCount > 0 ? 'Nicht jede eingetragene Korrektur ist eine Zahl ab 0.'
    : tooMany ? `Höchstens ${inventoryLimits.maxCorrections} Korrekturen lassen sich in einem Schritt verbuchen.`
    : !dirty ? 'Noch keine Korrektur eingetragen.'
    : undefined
  const summary =
    run === undefined ? ''
    : [
        plural(run.countTotal, 'Zählung', 'Zählungen'),
        run.openCountTotal > 0 ? `${run.openCountTotal} nicht komprimiert` : null,
        dirty ? plural(entered.length, 'Korrektur eingetragen', 'Korrekturen eingetragen') : null,
      ]
        .filter((part) => part !== null)
        .join(', ')

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Lager Inventur</ScreenTitle>
        <ToolbarButton icon="plus" onClick={onNew} disabled={!canEdit || busy}>
          Neu
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="search" onClick={() => openDialog('search')} disabled={options === undefined} title="Suchen (F3)">
          Suchen
        </ToolbarButton>
        <ToolbarButton icon="refresh" onClick={refresh} disabled={runId === null || loading}>
          {runQuery.isFetching && !runQuery.isLoading ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {options !== undefined && !canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {canEdit && historyHint !== undefined && (
          <ToolbarStatus icon="lock" title={historyHint}>
            Altsystem: nur Ansicht
          </ToolbarStatus>
        )}
        {dirty && <ToolbarStatus tone="warning">Nicht verbuchte Korrekturen</ToolbarStatus>}
      </Toolbar>

      {loadError && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={refresh}>Erneut laden</BannerAction>}>
          <p className="font-medium">{inventoryMessageOf(loadError)}</p>
        </Banner>
      )}
      {notice !== null && (
        <Banner
          tone={notice.tone}
          role={notice.tone === 'success' ? 'status' : 'alert'}
          action={
            notice.conflict ? <BannerAction onClick={refresh}>Aktualisieren</BannerAction> : <BannerAction onClick={() => setNotice(null)}>Schliessen</BannerAction>
          }
        >
          <p className="font-medium">{notice.text}</p>
          {notice.details.length > 0 && (
            <ul className="mt-1 max-h-32 list-disc overflow-auto pl-5 text-sm">
              {notice.details.map((detail, index) => (
                <li key={`${index}:${detail}`}>{detail}</li>
              ))}
            </ul>
          )}
        </Banner>
      )}

      {runId === null && <ListMessage>Inventur suchen oder neu anlegen.</ListMessage>}
      {runId !== null && run === undefined && runQuery.isLoading && <ListMessage loading>Lädt …</ListMessage>}

      {run !== undefined && (
        <>
          {/* Kopfzeilen: Bezeichnung (fett) und «Status: ‹Text›». */}
          <div className="flex shrink-0 flex-wrap items-baseline gap-x-6 gap-y-0.5 border-b border-line bg-surface px-4 py-2">
            <div className="min-w-0 flex-1 basis-64">
              <PaneTitle className="mb-0 truncate">{run.name}</PaneTitle>
              <p className="truncate text-sm text-ink-muted">{`Status: ${run.statusText}`}</p>
            </div>
            <p className="text-xs text-ink-subtle">
              {[`Inventar ID ${run.number}`, formatDate(run.date), run.departmentName].filter((part) => part !== '').join(' · ')}
            </p>
          </div>

          <Bar className="flex-wrap gap-x-1 gap-y-1 py-1">
            <ToolbarButton icon="save" primary disabled={!canSave} title={saveHint} onClick={() => void save()}>
              {busy ? 'Speichert …' : 'Speichern'}
            </ToolbarButton>
            <ToolbarButton icon="download" disabled={!run.canCompress || loading} title={historyHint} onClick={compress}>
              Inventardaten komprimieren
            </ToolbarButton>
            <ToolbarButton icon="edit" disabled={!run.canRename || loading} onClick={() => openDialog('rename')}>
              Bezeichnung ändern
            </ToolbarButton>
            <ToolbarButton icon="plus" disabled={!run.canAddCount || loading} title={historyHint} onClick={() => openDialog('count')}>
              Zählung erfassen
            </ToolbarButton>
            <span className="ml-auto text-xs text-ink-subtle">{summary}</span>
          </Bar>

          <TabBar>
            <TabButton tab="comparison" current={tab} onSelect={setTab}>
              Vergleich und Korrektur
            </TabButton>
            <TabButton tab="lines" current={tab} onSelect={setTab}>
              Inventardetail (komprimiert)
            </TabButton>
            <TabButton tab="journal" current={tab} onSelect={setTab}>
              Inventar Journal
            </TabButton>
          </TabBar>

          {tab === 'comparison' && (
            <ScrollArea>
              <Table dense singleLine className="min-w-[60rem]">
                <TableHead>
                  <tr>
                    <Th>Artikel</Th>
                    <Th numeric className="w-28">
                      Menge Inventar
                    </Th>
                    <Th numeric className="w-28">
                      Menge an Lager
                    </Th>
                    <Th numeric className="w-56">
                      Effektive Lagermenge (Korrektur)
                    </Th>
                    <Th className="w-[22rem]">Lagerort</Th>
                  </tr>
                </TableHead>
                <tbody>
                  {comparison.map((row) => {
                    const key = comparisonKey(row)
                    return (
                      <ComparisonRowView
                        key={key}
                        row={row}
                        text={corrections.get(key) ?? ''}
                        issue={issues.get(key)}
                        disabled={busy}
                        onChange={changeCorrection}
                      />
                    )
                  })}
                </tbody>
              </Table>
              {comparison.length === 0 && (
                <ListMessage dense>
                  {run.status === 1
                    ? 'Noch kein Vergleich: Zählungen erfassen und die Inventardaten komprimieren.'
                    : 'Diese Inventur hat keine komprimierten Zeilen.'}
                </ListMessage>
              )}
            </ScrollArea>
          )}

          {tab === 'lines' && (
            <ScrollArea>
              <Table dense singleLine className="min-w-[56rem]">
                <TableHead>
                  <tr>
                    <Th>Artikel</Th>
                    <Th numeric className="w-28">
                      Menge
                    </Th>
                    <Th className="w-32">Bewegung</Th>
                    <Th className="w-52">Status</Th>
                    <Th className="w-[18rem]">Lagerort</Th>
                  </tr>
                </TableHead>
                <tbody>
                  {run.lines.map((line) => (
                    <Tr key={line.id} plain>
                      <Td>{line.itemName}</Td>
                      <Td numeric>{formatQuantity(line.quantity)}</Td>
                      <Td>{line.moveKindText}</Td>
                      <Td>{line.statusText}</Td>
                      <Td>{line.locationPath}</Td>
                    </Tr>
                  ))}
                </tbody>
              </Table>
              {run.lines.length === 0 && <ListMessage dense>Noch keine komprimierten Zeilen.</ListMessage>}
            </ScrollArea>
          )}

          {tab === 'journal' && (
            <>
              <ScrollArea>
                <Table dense singleLine className="min-w-[60rem]">
                  <TableHead>
                    <tr>
                      <Th>Artikel</Th>
                      <Th numeric className="w-28">
                        Menge
                      </Th>
                      <Th className="w-36">Serien-Nr.</Th>
                      <Th className="w-52">Status</Th>
                      <Th className="w-[18rem]">Lagerort</Th>
                      {run.canAddCount && (
                        <Th className="w-12">
                          <span className="sr-only">Löschen</span>
                        </Th>
                      )}
                    </tr>
                  </TableHead>
                  <tbody>
                    {(countPage?.items ?? []).map((count) => (
                      <Tr key={count.id} plain>
                        <Td>{count.itemName}</Td>
                        <Td numeric>{formatQuantity(count.quantity)}</Td>
                        <Td>{count.serialNumber}</Td>
                        <Td>{count.statusText}</Td>
                        <Td>{count.locationPath}</Td>
                        {run.canAddCount && (
                          <Td>
                            {count.canRemove && (
                              <Button
                                size="sm"
                                variant="ghost-danger"
                                icon="trash"
                                aria-label={`Zählung «${count.itemName}» löschen`}
                                title="Zählung löschen"
                                disabled={loading}
                                onClick={() => removeCount(count)}
                              />
                            )}
                          </Td>
                        )}
                      </Tr>
                    ))}
                  </tbody>
                </Table>
                {countsQuery.isLoading && (
                  <ListMessage dense loading>
                    Lädt …
                  </ListMessage>
                )}
                {countsQuery.error && <ListMessage dense>{inventoryMessageOf(countsQuery.error)}</ListMessage>}
                {!countsQuery.isLoading && !countsQuery.error && (countPage?.items.length ?? 0) === 0 && <ListMessage dense>Noch keine Zählungen.</ListMessage>}
              </ScrollArea>
              <Bar position="bottom" className="flex-wrap justify-between py-1">
                <span className="text-xs text-ink-subtle">{plural(countPage?.totalCount ?? run.countTotal, 'Zählung', 'Zählungen')}</span>
                <Pager
                  page={journalPage}
                  totalPages={journalPages}
                  busy={countsQuery.isFetching}
                  onPrevious={() => setJournalPage((current) => Math.max(1, current - 1))}
                  onNext={() => setJournalPage((current) => Math.min(journalPages, current + 1))}
                />
              </Bar>
            </>
          )}
        </>
      )}

      {dialog === 'search' && options !== undefined && (
        <InventorySearchDialog
          options={options}
          initial={searchForm ?? emptyInventorySearchForm(options)}
          onCancel={() => setDialog(null)}
          onConfirm={onSearchConfirm}
        />
      )}
      {dialog === 'new' && <InventoryNameDialog initialName="" busy={busy} failure={dialogFailure} onCancel={() => setDialog(null)} onConfirm={(name) => void create(name)} />}
      {dialog === 'rename' && run !== undefined && (
        <InventoryNameDialog initialName={run.name} busy={busy} failure={dialogFailure} onCancel={() => setDialog(null)} onConfirm={(name) => void rename(name)} />
      )}
      {dialog === 'count' && run !== undefined && (
        <InventoryCountDialog busy={busy} failure={dialogFailure} addedCount={countsAdded} onClose={() => setDialog(null)} onSubmit={addCount} />
      )}
    </Screen>
  )
}
