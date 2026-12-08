import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Badge,
  Banner,
  BannerAction,
  Bar,
  Button,
  CellButton,
  ListMessage,
  Pager,
  PaneTitle,
  ScrollArea,
  Screen,
  ScreenTitle,
  SearchInput,
  Spinner,
  Table,
  TableHead,
  Td,
  Th,
  Toolbar,
  ToolbarButton,
  ToolbarStatus,
  Tr,
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import { formatDossierNumber } from '../../project/dossiers/dossierApi'
import {
  doneSteps,
  rentTransferApi,
  rentTransferPermissions,
  rentTransferQueryKey,
  rentTransferStates,
  type RentTransfer,
  type RentTransferDossier,
} from './rentTransferApi'

// Maske «Transfer Mietartikel» (Menüschlüssel `ProjectTransferRentItem`; Entwurf Mietkonto 2.4, 2.7, 4.11).
// Wie im Original drei Listen untereinander: «Kunde», «Quell Dossier», «Ziel Dossier», je mit Suchfeld und
// einfacher Auswahl (Zeile markieren); darunter «Transfer» und die Meldung. Neu: Fortschritt «Auftrag n von m»
// und «Fortsetzen» nach einer Unterbrechung durch einen gescheiterten Schritt; nach dem Transfer lädt die Maske
// Quelle und Ziel neu und wählt eine Quelle ab, die nicht mehr in der Liste steht.
// «Aktualisieren» lädt die Listen neu (im Original Menü «Bearbeiten» → «Aktualisieren», nur die Kunden).

/** Wartezeit nach der letzten Eingabe, bis die Suche auf dem Server läuft. */
const searchDelayMs = 300

function useDebounced(value: string): string {
  const [debounced, setDebounced] = useState(value)
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(value), searchDelayMs)
    return () => window.clearTimeout(timer)
  }, [value])
  return debounced
}

const messageOf = (failure: unknown): string => (failure instanceof ApiError ? failure.message : 'Unerwarteter Fehler.')

/** Quell-Dossier passt zur Suche (Nummer, Name, Sachbearbeiter, Kunde). */
function matchesSource(row: RentTransferDossier, term: string): boolean {
  const needle = term.trim().toLocaleLowerCase('de-CH')
  if (needle === '') {
    return true
  }
  return [formatDossierNumber(row.number), row.number === null ? '' : String(row.number), row.name, row.responsibleName, row.customerName].some((text) =>
    text.toLocaleLowerCase('de-CH').includes(needle),
  )
}

interface ListSectionProps {
  title: string
  searchLabel: string
  searchPlaceholder: string
  search: string
  onSearch: (value: string) => void
  disabled?: boolean
  footer?: ReactNode
  children: ReactNode
}

/** Eine der drei Listen: Titel, Suche, Zähler und Blättern in einer Zeile, darunter die Tabelle. */
function ListSection({ title, searchLabel, searchPlaceholder, search, onSearch, disabled = false, footer, children }: ListSectionProps) {
  return (
    <section aria-label={title} className="flex min-h-0 flex-1 basis-0 flex-col border-b border-line">
      <Bar className="flex-wrap">
        <PaneTitle level={3} className="mb-0 w-28 shrink-0">
          {title}
        </PaneTitle>
        <SearchInput
          type="search"
          aria-label={searchLabel}
          placeholder={searchPlaceholder}
          className="w-72"
          value={search}
          disabled={disabled}
          onChange={(event) => onSearch(event.target.value)}
        />
        {footer !== undefined && <div className="ml-auto flex items-center gap-3">{footer}</div>}
      </Bar>
      <ScrollArea>{children}</ScrollArea>
    </section>
  )
}

interface DossierTableProps {
  rows: RentTransferDossier[]
  selectedId: string | null
  onSelect: (row: RentTransferDossier) => void
  markLocked: boolean
}

/** Spalten wie im Original: Dossier-Nr., Name, Sachbearbeiter, Kunde. */
function DossierTable({ rows, selectedId, onSelect, markLocked }: DossierTableProps) {
  return (
    <Table dense singleLine>
      <TableHead>
        <tr>
          <Th className="w-32">Dossier-Nr.</Th>
          <Th>Name</Th>
          <Th className="w-48">Sachbearbeiter</Th>
          <Th className="w-64">Kunde</Th>
        </tr>
      </TableHead>
      <tbody>
        {rows.map((row) => {
          const isSelected = row.dossierId === selectedId
          return (
            <Tr key={row.dossierId} selected={isSelected} muted={markLocked && row.isLocked}>
              <Td className="tabular-nums">{formatDossierNumber(row.number)}</Td>
              <Td flush>
                <CellButton selected={isSelected} onClick={() => onSelect(row)}>
                  {markLocked && row.isLocked ? (
                    <span className="flex items-center">
                      <span className="truncate">{row.name || '(ohne Name)'}</span>
                      <Badge tone="warning" className="ml-2">
                        gesperrt
                      </Badge>
                    </span>
                  ) : (
                    row.name || <span className="text-ink-subtle">(ohne Name)</span>
                  )}
                </CellButton>
              </Td>
              <Td>{row.responsibleName}</Td>
              <Td>{row.customerName}</Td>
            </Tr>
          )
        })}
      </tbody>
    </Table>
  )
}

export function RentTransferPage({ onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  // Ausführen verlangt zusätzlich die Rechte auf Auftrag und Dossier; die API prüft sie ebenfalls.
  const canEdit =
    hasPermission(rentTransferPermissions.edit) && hasPermission(rentTransferPermissions.orderEdit) && hasPermission(rentTransferPermissions.dossierEdit)

  // ---- Kunde -------------------------------------------------------------------------------------
  const [customerSearch, setCustomerSearch] = useState('')
  const customerTerm = useDebounced(customerSearch)
  const [customerPage, setCustomerPage] = useState(1)
  const [customerId, setCustomerId] = useState<string | null>(null)
  const customers = useQuery({
    queryKey: [...rentTransferQueryKey, 'customers', customerTerm, customerPage],
    queryFn: () => rentTransferApi.customers(customerTerm, customerPage),
    placeholderData: keepPreviousData,
  })

  // ---- Quell-Dossier (alle Dossiers des Kunden; die Suche filtert in der Liste) -------------------
  const [sourceSearch, setSourceSearch] = useState('')
  const [source, setSource] = useState<RentTransferDossier | null>(null)
  const sources = useQuery({
    queryKey: [...rentTransferQueryKey, 'sources', customerId],
    queryFn: () => rentTransferApi.sources(customerId ?? ''),
    enabled: customerId !== null,
  })
  const visibleSources = useMemo(() => (sources.data ?? []).filter((row) => matchesSource(row, sourceSearch)), [sources.data, sourceSearch])

  // ---- Ziel-Dossier (offen, Bereich der Quelle, ohne die Quelle; Suche auf dem Server) -------------
  const [targetSearch, setTargetSearch] = useState('')
  const targetTerm = useDebounced(targetSearch)
  const [targetPage, setTargetPage] = useState(1)
  const [target, setTarget] = useState<RentTransferDossier | null>(null)
  const sourceId = source?.dossierId ?? null
  const targets = useQuery({
    queryKey: [...rentTransferQueryKey, 'targets', sourceId, targetTerm, targetPage],
    queryFn: () => rentTransferApi.targets(sourceId ?? '', targetTerm, targetPage),
    enabled: sourceId !== null,
    placeholderData: keepPreviousData,
  })

  // ---- Transfer ----------------------------------------------------------------------------------
  const [transfer, setTransfer] = useState<RentTransfer | null>(null)
  // «Fortsetzen» nur nach einem gescheiterten Schritt (der Server meldet den Fehler und speichert die Unterbrechung).
  // Meldet «resume» dagegen Erfolg mit «unterbrochen», ist von den geplanten Positionen keine mehr offen: Dann
  // hilft nur ein neuer «Transfer», der mit dem heutigen Stand neu plant.
  const [resumable, setResumable] = useState(false)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const mounted = useRef(true)
  useEffect(() => {
    mounted.current = true
    return () => {
      mounted.current = false
    }
  }, [])

  // Nach dem Neuladen (Transfer abgeschlossen, «Aktualisieren»): Steht die gewählte Quelle nicht mehr in der Liste
  // (alles umgezogen), wird sie mit dem Ziel abgewählt; sonst gilt die neu geladene Zeile.
  const sourceRows = sources.data
  const sourcesFetching = sources.isFetching
  useEffect(() => {
    if (busy || source === null || sourceRows === undefined || sourcesFetching) {
      return
    }
    const fresh = sourceRows.find((row) => row.dossierId === source.dossierId)
    if (fresh === undefined) {
      setSource(null)
      setTarget(null)
      setTargetPage(1)
    } else if (fresh !== source) {
      setSource(fresh)
    }
  }, [busy, source, sourceRows, sourcesFetching])

  // Während des Transfers fragt der Rahmen vor dem Schliessen nach; die offenen Schritte liessen sich später
  // mit «Transfer» (dasselbe Ziel) fortsetzen.
  useEffect(() => {
    onDirtyChange?.(busy)
  }, [busy, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])
  useEffect(() => {
    if (!busy) {
      return
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [busy])

  const selectCustomer = (id: string) => {
    if (busy || id === customerId) {
      return
    }
    setCustomerId(id)
    setSource(null)
    setSourceSearch('')
    setTarget(null)
    setTargetPage(1)
    setTransfer(null)
    setFailure(null)
  }

  const selectSource = (row: RentTransferDossier) => {
    if (busy || row.dossierId === sourceId) {
      return
    }
    setSource(row)
    setTarget(null)
    setTargetPage(1)
  }

  const selectTarget = (row: RentTransferDossier) => {
    if (!busy) {
      setTarget(row)
    }
  }

  /** Ein Schritt nach dem anderen, bis «abgeschlossen» oder «unterbrochen» (Fortsetzen: auch ab «unterbrochen»). */
  const drive = async (start: RentTransfer): Promise<RentTransfer> => {
    let current = start
    let first = true
    // Schutz: je Aufruf erledigt der Server einen Schritt; mehr Runden als Schritte heisst «etwas stimmt nicht».
    let rounds = start.steps.length + 1
    setTransfer(current)
    setResumable(current.state === rentTransferStates.interrupted)
    while (mounted.current && rounds-- > 0 && (current.state === rentTransferStates.pending || (first && current.state === rentTransferStates.interrupted))) {
      first = false
      try {
        current = await rentTransferApi.resume(current.id)
        setTransfer(current)
        // Erfolg mit «unterbrochen»: keine geplante Position mehr offen, «Fortsetzen» wiederholte nur die Meldung.
        setResumable(false)
      } catch (error) {
        // Der Server hat die Unterbrechung gespeichert und den Fehler des Schritts gemeldet: Stand lesen.
        try {
          current = await rentTransferApi.get(current.id)
          setTransfer(current)
        } catch {
          // Stand nicht lesbar: Die Meldung des Schritts genügt.
        }
        setResumable(current.state === rentTransferStates.interrupted)
        if (current.state !== rentTransferStates.interrupted) {
          setFailure(messageOf(error))
        }
        break
      }
    }
    return current
  }

  const afterRun = (done: RentTransfer) => {
    if (done.state !== rentTransferStates.completed) {
      return
    }
    // Quelle und Ziel neu laden (neu; das Original liess die Quelle stehen).
    setTarget(null)
    void queryClient.invalidateQueries({ queryKey: [...rentTransferQueryKey, 'customers'] })
    void queryClient.invalidateQueries({ queryKey: [...rentTransferQueryKey, 'sources'] })
    void queryClient.invalidateQueries({ queryKey: [...rentTransferQueryKey, 'targets'] })
  }

  const canTransfer = canEdit && !busy && source !== null && target !== null && !target.isLocked

  const startTransfer = async () => {
    if (!canTransfer || source === null || target === null) {
      return
    }
    setBusy(true)
    setFailure(null)
    setTransfer(null)
    setResumable(false)
    try {
      afterRun(await drive(await rentTransferApi.create(source.dossierId, target.dossierId)))
    } catch (error) {
      setFailure(messageOf(error))
    } finally {
      if (mounted.current) {
        setBusy(false)
      }
    }
  }

  const resumeTransfer = async () => {
    if (!canEdit || busy || transfer === null || !resumable) {
      return
    }
    setBusy(true)
    setFailure(null)
    try {
      afterRun(await drive(transfer))
    } catch (error) {
      setFailure(messageOf(error))
    } finally {
      if (mounted.current) {
        setBusy(false)
      }
    }
  }

  const refresh = () => {
    void customers.refetch()
    if (customerId !== null) {
      void sources.refetch()
    }
    if (sourceId !== null) {
      void targets.refetch()
    }
  }

  const loadError = customers.error ?? sources.error ?? targets.error
  const customerRows = customers.data?.items ?? []
  const targetRows = targets.data?.items ?? []
  const stepCount = transfer?.steps.length ?? 0
  const currentStep = transfer === null ? 0 : Math.min(doneSteps(transfer) + 1, stepCount)

  let status: ReactNode = null
  if (busy) {
    status = (
      <span className="inline-flex items-center gap-2 text-sm text-ink-muted" role="status">
        <Spinner />
        {transfer === null ? 'Transfer wird vorbereitet …' : `Auftrag ${currentStep} von ${stepCount}`}
      </span>
    )
  } else if (transfer?.state === rentTransferStates.completed) {
    status = (
      <span className="text-sm font-medium text-success-text" role="status">
        {transfer.message}
      </span>
    )
  } else if (transfer?.state === rentTransferStates.interrupted) {
    status = (
      <span className="flex min-w-0 items-center gap-3" role="status">
        <span className="truncate text-sm font-medium text-warning-text" title={transfer.message}>
          Transfer unterbrochen: {transfer.message}
        </span>
        {resumable && (
          <Button size="sm" className="shrink-0" onClick={() => void resumeTransfer()} disabled={!canEdit}>
            Fortsetzen
          </Button>
        )}
      </span>
    )
  } else if (target?.isLocked) {
    status = <span className="text-sm text-ink-muted">Das Ziel-Dossier ist nicht offen oder gesperrt.</span>
  }

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Transfer Mietartikel</ScreenTitle>
        <ToolbarButton icon="refresh" onClick={refresh} disabled={busy}>
          {customers.isFetching && !customers.isLoading ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
      </Toolbar>

      {failure !== null && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{failure}</p>
        </Banner>
      )}
      {loadError !== null && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={refresh}>Erneut laden</BannerAction>}>
          <p className="font-medium">{messageOf(loadError)}</p>
        </Banner>
      )}

      <div className="flex min-h-0 flex-1 flex-col">
        <ListSection
          title="Kunde"
          searchLabel="Kunden suchen nach Name oder Abacus ID"
          searchPlaceholder="Name, Abacus ID"
          search={customerSearch}
          onSearch={(value) => {
            setCustomerSearch(value)
            setCustomerPage(1)
          }}
          footer={
            <>
              <span className="text-xs text-ink-muted">{customers.data ? `${customers.data.totalCount} ${customers.data.totalCount === 1 ? 'Kunde' : 'Kunden'}` : ''}</span>
              <Pager
                page={customerPage}
                totalPages={customers.data?.totalPages ?? 1}
                busy={customers.isFetching}
                onPrevious={() => setCustomerPage((page) => Math.max(1, page - 1))}
                onNext={() => setCustomerPage((page) => page + 1)}
              />
            </>
          }
        >
          <Table dense singleLine>
            <TableHead>
              <tr>
                <Th className="w-28">Abacus ID</Th>
                <Th>Name</Th>
              </tr>
            </TableHead>
            <tbody>
              {customerRows.map((row) => {
                const isSelected = row.customerId === customerId
                return (
                  <Tr key={row.customerId} selected={isSelected}>
                    <Td className="tabular-nums">{row.number > 0 ? row.number : ''}</Td>
                    <Td flush>
                      <CellButton selected={isSelected} onClick={() => selectCustomer(row.customerId)}>
                        {row.name}
                      </CellButton>
                    </Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {customers.isLoading && (
            <ListMessage dense loading>
              Lädt …
            </ListMessage>
          )}
          {!customers.isLoading && !customers.error && customerRows.length === 0 && (
            <ListMessage dense>{customerTerm.trim() === '' ? 'Kein Kunde mit offenen Mietartikeln.' : 'Kein Kunde gefunden.'}</ListMessage>
          )}
        </ListSection>

        <ListSection
          title="Quell Dossier"
          searchLabel="Quell-Dossiers durchsuchen"
          searchPlaceholder="Nr., Name, Sachbearbeiter, Kunde"
          search={sourceSearch}
          onSearch={setSourceSearch}
          disabled={customerId === null}
          footer={
            customerId !== null && sources.data ? (
              <span className="text-xs text-ink-muted">{`${visibleSources.length} ${visibleSources.length === 1 ? 'Dossier' : 'Dossiers'}`}</span>
            ) : undefined
          }
        >
          <DossierTable rows={visibleSources} selectedId={sourceId} onSelect={selectSource} markLocked={false} />
          {customerId === null && <ListMessage dense>Bitte einen Kunden wählen.</ListMessage>}
          {customerId !== null && sources.isLoading && (
            <ListMessage dense loading>
              Lädt …
            </ListMessage>
          )}
          {customerId !== null && !sources.isLoading && !sources.error && visibleSources.length === 0 && (
            <ListMessage dense>{sourceSearch.trim() === '' ? 'Keine Dossiers mit offenen Mietartikeln.' : 'Kein Dossier gefunden.'}</ListMessage>
          )}
        </ListSection>

        <ListSection
          title="Ziel Dossier"
          searchLabel="Ziel-Dossiers suchen nach Nummer oder Name"
          searchPlaceholder="Nr., Name"
          search={targetSearch}
          onSearch={(value) => {
            setTargetSearch(value)
            setTargetPage(1)
          }}
          disabled={sourceId === null}
          footer={
            sourceId !== null ? (
              <>
                <span className="text-xs text-ink-muted">{targets.data ? `${targets.data.totalCount} ${targets.data.totalCount === 1 ? 'Dossier' : 'Dossiers'}` : ''}</span>
                <Pager
                  page={targetPage}
                  totalPages={targets.data?.totalPages ?? 1}
                  busy={targets.isFetching}
                  onPrevious={() => setTargetPage((page) => Math.max(1, page - 1))}
                  onNext={() => setTargetPage((page) => page + 1)}
                />
              </>
            ) : undefined
          }
        >
          <DossierTable rows={sourceId === null ? [] : targetRows} selectedId={target?.dossierId ?? null} onSelect={selectTarget} markLocked />
          {sourceId === null && <ListMessage dense>Bitte ein Quell-Dossier wählen.</ListMessage>}
          {sourceId !== null && targets.isLoading && (
            <ListMessage dense loading>
              Lädt …
            </ListMessage>
          )}
          {sourceId !== null && !targets.isLoading && !targets.error && targetRows.length === 0 && (
            <ListMessage dense>{targetTerm.trim() === '' ? 'Kein offenes Dossier im Bereich der Quelle.' : 'Kein Dossier gefunden.'}</ListMessage>
          )}
        </ListSection>
      </div>

      <Bar position="bottom">
        <Button
          variant="primary"
          onClick={() => void startTransfer()}
          disabled={!canTransfer}
          title={canEdit ? undefined : 'Ausführen verlangt die Rechte «Transfer Mietartikel», «Auftrag» und «Dossier» (ändern).'}
        >
          Transfer
        </Button>
        {status}
      </Bar>
    </Screen>
  )
}
