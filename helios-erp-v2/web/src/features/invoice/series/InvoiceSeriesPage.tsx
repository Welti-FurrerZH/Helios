import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { useScreenRequest } from '../../../app/useScreenRequest'
import {
  Badge,
  Banner,
  BannerAction,
  Bar,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  Field,
  FormGrid,
  Label,
  LinkButton,
  ListMessage,
  NumberInput,
  PaneTitle,
  Panel,
  ResultItem,
  ResultList,
  ResultMessage,
  Screen,
  ScreenTitle,
  ScrollArea,
  SearchInput,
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
} from '../../../components/ui'
import type { ApiError } from '../../../lib/api'
import { formatDate } from '../../../lib/format'
import { formatOrderNumber } from '../../../lib/orderNumber'
import { useAuth } from '../../auth/authContext'
import { customerApi, customerOptionsQueryKey } from '../../customer/customers/customerApi'
import { vatApi } from '../../finance/vat/vatApi'
import { AddressPicker } from '../../quotation/offers/OfferAddressBox'
import { userOptionsQueryKey, usersApi, type UserOption } from '../../systemadmin/users/usersApi'
import { type AdvanceConfirmation, withAdvanceConfirmation } from '../invoices/advanceBilling'
import { DossierPick, NewSeriesDialog, type NewSeriesLine, SeriesLineDialog, SeriesPrintDialog, SeriesSearchDialog } from './SeriesDialogs'
import { type SeriesDetailTab, SeriesLinesPanel } from './SeriesLinesPanel'
import {
  formatAmount,
  formatDossierNo,
  inputOf,
  noSeriesCapabilities,
  parseDecimal,
  paymentSlipKinds,
  seriesApi,
  seriesCapabilitiesQueryKey,
  type SeriesInvoice,
  seriesItemStates,
  type SeriesLine,
  seriesPermissions,
  type SeriesProposal,
  type SeriesProposalParams,
  seriesQueryKey,
  type SeriesRunResult,
  seriesRunStates,
  seriesStatus,
  statusText,
  toApiError,
} from './seriesApi'

// Maske «Serienfakturierung» (Original: Context «InvoiceSeries», `xsInvoiceSeriesManager`; Entwurf
// docs/geschaeft/rechnung-entwurf.md 2.2, 4.15, 5.9). Aufbau wie im Original: Werkzeugleiste (Neu,
// Speichern, Drucken, Suchen), Kopf mit Dossier und dem Kästchen «Rechnung wurde definitiv erstellt.
// Rechnung wird transferiert.», darunter die Gruppe «Rechnung» (eine Zeile je Rechnung) und die Gruppe
// «Rechnungsdetail» (Positionen der gewählten Rechnung, Reiter «Liste» und «Position»).
//
// Die Serie ist ein Mietlauf und braucht das Mietkonto. Solange es nicht angeschlossen ist, zeigt die
// Maske den Hinweis und bietet über «Suchen» die Serienrechnungen an, auch die übernommenen.

type DialogKind = 'none' | 'new' | 'search' | 'print' | 'line' | 'invoice'

const noUsers: UserOption[] = []
const noInvoices: SeriesInvoice[] = []
const calculateDelayMs = 350

const paramsOf = (proposal: SeriesProposal): SeriesProposalParams | null =>
  proposal.vatCodeId === null
    ? null
    : { dossierId: proposal.dossierId, periodEndDate: proposal.periodEndDate, vatCodeId: proposal.vatCodeId, responsibleUserId: proposal.responsibleUserId }

export function InvoiceSeriesPage({ active, onDirtyChange, request, openScreen }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar; die API prüft dieselben Rechte noch einmal.
  const { hasPermission, session } = useAuth()
  const canEdit = hasPermission(seriesPermissions.edit)
  // Speichern, Abschliessen und Sammelmail gehen durch die Rechnung: Sie verlangen auch «Rechnung bearbeiten».
  const canSaveInvoices = canEdit && hasPermission(seriesPermissions.invoicesEdit)
  // Der Sammeldruck gibt Rechnungen aus: wie der Druck einer einzelnen Rechnung mit «Rechnung lesen».
  const canViewInvoices = hasPermission(seriesPermissions.invoicesView)

  const capabilitiesQuery = useQuery({ queryKey: seriesCapabilitiesQueryKey, queryFn: seriesApi.capabilities, staleTime: 5 * 60_000 })
  const capabilities = capabilitiesQuery.data ?? noSeriesCapabilities
  const userQuery = useQuery({ queryKey: userOptionsQueryKey(false, false), queryFn: () => usersApi.options(false, false) })
  const users = userQuery.data ?? noUsers
  // Die Sitzung nennt den Benutzernamen, nicht die Id: Der eigene Eintrag der Auswahl gibt sie.
  const ownUserId = users.find((user) => user.userName === session?.userName)?.id ?? ''

  // ---- Stand der Maske ------------------------------------------------------------------------
  const [proposal, setProposal] = useState<SeriesProposal | null>(null)
  const [invoices, setInvoices] = useState<SeriesInvoice[]>(noInvoices)
  const [selectedOrderId, setSelectedOrderId] = useState<string | null>(null)
  const [selectedLineKey, setSelectedLineKey] = useState<string | null>(null)
  const [detailTab, setDetailTab] = useState<SeriesDetailTab>('list')
  const [foreignView, setForeignView] = useState(false)
  const [dialog, setDialog] = useState<DialogKind>('none')
  const [presetDossier, setPresetDossier] = useState<{ id: string; label: string } | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const [newError, setNewError] = useState<string | null>(null)
  const [result, setResult] = useState<{ title: string; run: SeriesRunResult } | null>(null)
  const [dirty, setDirty] = useState(false)
  const [calculating, setCalculating] = useState<ReadonlySet<string>>(new Set())
  // Reg. C-093: Liegt das Periodenende mehr als 12 Monate voraus, fragt die Maske einmal je geladenem
  // Vorschlag bzw. Lauf nach; das «Ja» geht danach mit jedem Aufruf mit (der Server prüft jeden Aufruf).
  // Ein «Nein» unterdrückt die Frage beim automatischen Neurechnen; Speichern und Drucken fragen erneut.
  const advanceConfirmedRef = useRef(false)
  const advanceDeclinedRef = useRef(false)
  const advanceConfirmation = useMemo<AdvanceConfirmation>(
    () => ({
      isConfirmed: () => advanceConfirmedRef.current,
      confirm: () => {
        advanceConfirmedRef.current = true
        advanceDeclinedRef.current = false
      },
    }),
    [],
  )

  const params = useMemo(() => (proposal === null ? null : paramsOf(proposal)), [proposal])
  const selected = invoices.find((invoice) => invoice.orderId === selectedOrderId) ?? null
  const runOpen = proposal !== null && proposal.runState === seriesRunStates.open
  const editable = canEdit && capabilities.rentAccount && runOpen && proposal !== null && !proposal.isDossierLocked
  const foreign = foreignView && selected !== null && selected.isForeignCurrency
  const checkedCount = invoices.filter((invoice) => invoice.isSelected).length
  const savedCount = invoices.filter((invoice) => invoice.status === seriesStatus.draft).length
  const finalCount = invoices.filter((invoice) => invoice.status === seriesStatus.final).length

  useEffect(() => {
    onDirtyChange?.(dirty)
  }, [dirty, onDirtyChange])

  const vatDate = selected?.invoiceDate ?? ''
  const vatQuery = useQuery({ queryKey: ['finance', 'vat', 'valid', vatDate], queryFn: () => vatApi.listValid(vatDate), enabled: vatDate !== '' })
  const vatCodes = vatQuery.data ?? []

  const show = useCallback((next: SeriesProposal) => {
    setProposal(next)
    setInvoices(next.invoices)
    setSelectedOrderId(next.invoices[0]?.orderId ?? null)
    setSelectedLineKey(null)
    setDetailTab('list')
    setDirty(false)
  }, [])

  // ---- Neu rechnen: eine Anfrage je Rechnung, die jüngste Eingabe gewinnt ---------------------
  const invoicesRef = useRef(invoices)
  const foreignRef = useRef(foreignView)
  const tickets = useRef(new Map<string, number>())
  const timers = useRef(new Map<string, number>())
  useEffect(() => {
    invoicesRef.current = invoices
    foreignRef.current = foreignView
  }, [invoices, foreignView])
  useEffect(() => {
    const pending = timers.current
    return () => pending.forEach((timer) => window.clearTimeout(timer))
  }, [])

  const calculate = useCallback(
    (orderId: string, ticket: number, usedParams: SeriesProposalParams) => {
      const current = invoicesRef.current.find((invoice) => invoice.orderId === orderId)
      if (current === undefined || tickets.current.get(orderId) !== ticket) {
        return
      }
      setCalculating((set) => new Set(set).add(orderId))
      const input = inputOf(current, foreignRef.current)
      const askOnce = (question: string): boolean => {
        if (advanceDeclinedRef.current) {
          return false
        }
        const yes = window.confirm(question)
        advanceDeclinedRef.current = !yes
        return yes
      }
      withAdvanceConfirmation((confirmAdvanceBilling) => seriesApi.calculate({ ...usedParams, confirmAdvanceBilling }, input), advanceConfirmation, askOnce)
        .then((fresh) => {
          if (tickets.current.get(orderId) === ticket) {
            setInvoices((list) => list.map((invoice) => (invoice.orderId === orderId ? { ...fresh, isSelected: invoice.isSelected, message: invoice.message, itemState: invoice.itemState } : invoice)))
          }
        })
        .catch((failure: unknown) => {
          if (tickets.current.get(orderId) === ticket) {
            setError(toApiError(failure))
          }
        })
        .finally(() => {
          if (tickets.current.get(orderId) === ticket) {
            setCalculating((set) => {
              const next = new Set(set)
              next.delete(orderId)
              return next
            })
          }
        })
    },
    [advanceConfirmation],
  )

  /** Jede Eingabe macht eine laufende Antwort ungültig und rechnet nach kurzer Pause neu. */
  const scheduleCalculation = (orderId: string) => {
    if (params === null) {
      return
    }
    const ticket = (tickets.current.get(orderId) ?? 0) + 1
    tickets.current.set(orderId, ticket)
    window.clearTimeout(timers.current.get(orderId))
    timers.current.set(
      orderId,
      window.setTimeout(() => calculate(orderId, ticket, params), calculateDelayMs),
    )
  }

  const patchInvoice = (orderId: string, patch: Partial<SeriesInvoice>, recalculate: boolean) => {
    setInvoices((list) => list.map((invoice) => (invoice.orderId === orderId ? { ...invoice, ...patch } : invoice)))
    setDirty(true)
    if (recalculate) {
      scheduleCalculation(orderId)
    }
  }

  const patchLine = (key: string, patch: Partial<SeriesLine>, recalculate: boolean) => {
    if (selected === null) {
      return
    }
    patchInvoice(selected.orderId, { lines: selected.lines.map((line) => (line.key === key ? { ...line, ...patch } : line)) }, recalculate)
  }

  /** Ankreuzen einer Rechnung ohne angekreuzte Position kreuzt alle ihre Positionen an (wie `Invoice_CheckedChanged`). */
  const toggleInvoice = (invoice: SeriesInvoice, checked: boolean) => {
    const noneChecked = invoice.lines.every((line) => !line.isSelected)
    if (checked && noneChecked) {
      patchInvoice(invoice.orderId, { isSelected: true, lines: invoice.lines.map((line) => ({ ...line, isSelected: true })) }, true)
    } else {
      patchInvoice(invoice.orderId, { isSelected: checked }, false)
    }
  }

  const selectableInvoices = invoices.filter((invoice) => invoice.isEditable)
  const allChecked = selectableInvoices.length > 0 && selectableInvoices.every((invoice) => invoice.isSelected)

  // ---- Laden ------------------------------------------------------------------------------------
  const loadProposal = useMutation({
    mutationFn: async (wanted: SeriesProposalParams) => {
      // Die Bestätigung gilt für den neuen Vorschlag; erst mit dessen Antwort ersetzt sie die des alten.
      let confirmed = false
      const next = await withAdvanceConfirmation((confirmAdvanceBilling) => seriesApi.proposal({ ...wanted, confirmAdvanceBilling }), {
        isConfirmed: () => confirmed,
        confirm: () => {
          confirmed = true
        },
      })
      return { next, confirmed }
    },
    onSuccess: ({ next, confirmed }) => {
      advanceConfirmedRef.current = confirmed
      advanceDeclinedRef.current = false
      show(next)
      setDialog('none')
      setNewError(null)
      setError(null)
      setResult(null)
    },
    onError: (failure) => setNewError(toApiError(failure).message),
  })
  const loadRun = useMutation({
    mutationFn: (runId: string) => seriesApi.get(runId),
    onSuccess: (next) => {
      // Ein gespeicherter Lauf lädt ohne Bestätigung; Rechnen und Speichern fragen bei Bedarf nach.
      advanceConfirmedRef.current = false
      advanceDeclinedRef.current = false
      show(next)
      setDialog('none')
      setError(null)
      setResult(null)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const confirmDiscard = (): boolean => !dirty || window.confirm('Die nicht gespeicherten Änderungen gehen verloren. Fortfahren?')

  useScreenRequest(request, (incoming) => {
    if (incoming.recordId !== undefined) {
      if (confirmDiscard()) {
        loadRun.mutate(incoming.recordId)
      }
      return
    }
    if (incoming.action === 'newForDossier' && typeof incoming.payload?.dossierId === 'string') {
      const label = typeof incoming.payload.label === 'string' ? incoming.payload.label : 'gewähltes Dossier'
      setPresetDossier({ id: incoming.payload.dossierId, label })
      setNewError(null)
      setDialog('new')
    }
  })

  // ---- Speichern und Abschliessen -----------------------------------------------------------------
  /** Übernimmt nach einem Lauf den Stand des Servers; Rechnungen, die gescheitert sind, behalten die Eingaben. */
  const merge = (fresh: SeriesProposal, run: SeriesRunResult) => {
    const failed = new Map(run.items.filter((item) => !item.succeeded).map((item) => [item.orderId, item]))
    const local = new Map(invoicesRef.current.map((invoice) => [invoice.orderId, invoice]))
    const merged = fresh.invoices.map((invoice) => {
      const failure = failed.get(invoice.orderId)
      const kept = local.get(invoice.orderId)
      return failure !== undefined && kept !== undefined && kept.isEditable && invoice.isEditable
        ? { ...kept, message: failure.message, itemState: seriesItemStates.failed, invoiceId: invoice.invoiceId, invoiceVersion: invoice.invoiceVersion }
        : invoice
    })
    setProposal(fresh)
    setInvoices(merged)
    setSelectedOrderId((current) => (merged.some((invoice) => invoice.orderId === current) ? current : (merged[0]?.orderId ?? null)))
    setDirty(merged.some((invoice) => invoice.isEditable && invoice.isSelected))
  }

  const save = useMutation({
    mutationFn: async () => {
      if (proposal === null || params === null) {
        throw new Error('Kein Vorschlag geladen.')
      }
      const selectedInputs = invoicesRef.current.filter((invoice) => invoice.isEditable && invoice.isSelected).map((invoice) => inputOf(invoice, foreignRef.current))
      const run = await withAdvanceConfirmation(
        (confirmAdvanceBilling) => seriesApi.save(proposal.runId, proposal.runVersion, { ...params, confirmAdvanceBilling }, selectedInputs),
        advanceConfirmation,
      )
      return { run, fresh: await seriesApi.get(run.runId) }
    },
    onSuccess: ({ run, fresh }) => {
      merge(fresh, run)
      setResult({ title: 'Speichern', run })
      setError(null)
      void queryClient.invalidateQueries({ queryKey: [...seriesQueryKey, 'search'] })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const finalize = useMutation({
    mutationFn: async () => {
      if (proposal === null || proposal.runId === null || proposal.runVersion === null) {
        throw new Error('Der Lauf ist noch nicht gespeichert.')
      }
      const run = await seriesApi.finalize(proposal.runId, proposal.runVersion)
      return { run, fresh: await seriesApi.get(run.runId) }
    },
    onSuccess: ({ run, fresh }) => {
      merge(fresh, run)
      setResult({ title: 'Abschliessen', run })
      setError(null)
      void queryClient.invalidateQueries({ queryKey: [...seriesQueryKey, 'search'] })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || finalize.isPending || loadProposal.isPending || loadRun.isPending
  const canSave = editable && canSaveInvoices && checkedCount > 0 && !busy && calculating.size === 0
  const canFinalize = canSaveInvoices && runOpen && proposal?.runId != null && savedCount > 0 && !busy && !dirty

  const onSave = () => {
    if (canSave) {
      save.mutate()
    }
  }
  const onFinalize = () => {
    if (!canFinalize) {
      return
    }
    // Rückfrage wie in der Maske «Rechnung» (Entwurf 5.5).
    if (window.confirm(`${savedCount} Rechnung(en) werden definitiv: Die Rechnungs-Nr. wird vergeben, danach sind sie nicht mehr änderbar. Fortfahren?`)) {
      finalize.mutate()
    }
  }

  // Ctrl+S speichert wie in den übrigen Masken.
  const onSaveRef = useRef(onSave)
  useEffect(() => {
    onSaveRef.current = onSave
  })
  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
        event.preventDefault()
        onSaveRef.current()
      } else if (event.key === 'F3') {
        event.preventDefault()
        setDialog('search')
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active])

  const openInvoice = (invoiceId: string) => {
    const opened = openScreen?.('Invoice', { recordId: invoiceId })
    if (opened !== undefined && opened !== 'opened') {
      setError(toApiError(opened === 'denied' ? 'Für die Maske «Rechnung» fehlt das Recht.' : 'Die Maske «Rechnung» ist nicht verfügbar.'))
    }
  }

  const addLine = (line: NewSeriesLine) => {
    if (selected === null) {
      return
    }
    const key = `m:${crypto.randomUUID()}`
    const fresh: SeriesLine = {
      key,
      origin: 0,
      isSelected: true,
      orderNumber: selected.orderNumber,
      orderReference: selected.orderReference,
      documentNumber: 0,
      ledgerAccountNumber: '',
      ledgerAccountName: '',
      kind: line.item.groupTypeNumber,
      itemId: line.item.id,
      itemNumber: line.item.number,
      itemName: line.itemName !== '' ? line.itemName : line.item.name,
      isOverwritable: line.item.isOverwritable,
      isDiscountAllowed: line.item.isDiscountAllowed,
      isFlatPrice: line.item.isFlatPrice,
      // Menge und Stunden/Periode 0 bis zur Eingabe (Original: Vorgabe 0.00).
      factor: 0,
      quantity: 0,
      unitPrice: line.unitPrice,
      unitPriceForeign: line.unitPrice,
      discountPercent: line.discountPercent,
      vatCodeId: line.vatCodeId,
      vatRatePercent: null,
      netAmount: 0,
      discountAmount: 0,
      vatAmount: 0,
      grossAmount: 0,
      netAmountForeign: 0,
      discountAmountForeign: 0,
      vatAmountForeign: 0,
      grossAmountForeign: 0,
      dateFrom: null,
      dateTo: null,
      isFinalInvoice: false,
      hasReturns: false,
      textBlock: '',
    }
    // Der Preis des Dialogs ist in Hauswährung erfasst; der Server rechnet ihn um.
    foreignRef.current = false
    setForeignView(false)
    patchInvoice(selected.orderId, { lines: [...selected.lines, fresh] }, true)
    setSelectedLineKey(key)
    setDialog('none')
  }

  const dossierTitle = proposal === null ? '' : `${formatDossierNo(proposal.dossierNumber)} ${proposal.dossierName}`.trim()

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Serienfakturierung</ScreenTitle>
        <ToolbarButton
          icon="plus"
          disabled={busy || !canEdit || !capabilities.rentAccount}
          title={!capabilities.rentAccount ? 'Das Mietkonto ist nicht verfügbar.' : undefined}
          onClick={() => {
            if (confirmDiscard()) {
              setPresetDossier(null)
              setNewError(null)
              setDialog('new')
            }
          }}
        >
          Neu
        </ToolbarButton>
        <ToolbarButton icon="save" primary disabled={!canSave} title="Speichern (Ctrl+S)" onClick={onSave}>
          {save.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="print" disabled={busy || proposal === null} onClick={() => setDialog('print')}>
          Drucken
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="search" disabled={busy} title="Suchen (F3)" onClick={() => setDialog('search')}>
          Suchen
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {canEdit && !canSaveInvoices && <ToolbarStatus icon="lock">Speichern verlangt das Recht «Rechnung bearbeiten»</ToolbarStatus>}
        {dirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      {!capabilitiesQuery.isLoading && !capabilities.rentAccount && (
        <Banner tone="info" role="status">
          <p className="font-medium">Mietkonto nicht verfügbar</p>
          <p className="text-xs">
            Die Serienfakturierung erzeugt die periodischen Mietrechnungen eines Dossiers aus dem Mietkonto. Das Mietkonto ist in Helios noch nicht angeschlossen; darum lässt sich
            kein neuer Lauf erstellen. Über «Suchen» stehen die Serienrechnungen bereit, auch die aus dem Altsystem übernommenen.
          </p>
        </Banner>
      )}
      {(error ?? capabilitiesQuery.error) && (
        <Banner tone="error" role="alert" action={error ? <BannerAction onClick={() => setError(null)}>Schliessen</BannerAction> : undefined}>
          <p className="font-medium">{(error ?? toApiError(capabilitiesQuery.error)).message}</p>
          {error && error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail) => (
                <li key={`${detail.code}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
        </Banner>
      )}
      {proposal !== null && proposal.warnings.length > 0 && (
        <Banner tone="warning" role="status">
          <ul className="list-inside list-disc text-xs">
            {proposal.warnings.map((warning) => (
              <li key={warning}>{warning}</li>
            ))}
          </ul>
        </Banner>
      )}
      {result !== null && <RunResultBanner title={result.title} run={result.run} onClose={() => setResult(null)} />}

      <Panel className="flex flex-wrap items-center gap-x-8 gap-y-2">
        <div className="min-w-0 flex-1">
          <PaneTitle className="mb-0 truncate">{proposal === null ? 'Dossier' : `Dossier: ${dossierTitle}`}</PaneTitle>
          {proposal !== null && (
            <p className="mt-0.5 flex flex-wrap items-center gap-2 text-xs text-ink-muted">
              <span>Periodenende {formatDate(proposal.periodEndDate)}</span>
              <Badge tone={proposal.runState === seriesRunStates.finalized ? 'neutral' : proposal.runId === null ? 'info' : 'success'}>
                {proposal.runState === seriesRunStates.finalized ? 'Lauf abgeschlossen' : proposal.runId === null ? 'Vorschlag, nicht gespeichert' : 'Lauf offen'}
              </Badge>
              {proposal.isDossierLocked && <Badge tone="warning">Dossier gesperrt</Badge>}
            </p>
          )}
        </div>
        <Checkbox
          align="start"
          checked={proposal !== null && proposal.runState === seriesRunStates.finalized}
          disabled={!canFinalize}
          title={
            proposal?.runState === seriesRunStates.finalized
              ? undefined
              : dirty
                ? 'Zuerst speichern.'
                : savedCount === 0
                  ? 'Der Lauf hat keine gespeicherte Rechnung.'
                  : undefined
          }
          onChange={(checked) => {
            if (checked) {
              onFinalize()
            }
          }}
        >
          <span className="block">Rechnung wurde definitiv erstellt.</span>
          <span className="block">{finalize.isPending ? 'Rechnungen werden abgeschlossen …' : 'Rechnung wird transferiert.'}</span>
        </Checkbox>
      </Panel>

      <section aria-label="Rechnung" className="flex h-[40%] min-h-44 shrink-0 flex-col border-b border-line">
        <Bar>
          <PaneTitle level={3} className="mb-0">
            Rechnung
          </PaneTitle>
          <span className="text-ink-muted">
            {checkedCount} von {invoices.length} angekreuzt
            {savedCount + finalCount > 0 ? ` · ${savedCount} gespeichert · ${finalCount} definitiv` : ''}
          </span>
          <Button size="sm" icon="edit" className="ml-auto" disabled={selected === null || !selected.isEditable || !editable} onClick={() => setDialog('invoice')}>
            Rechnung bearbeiten
          </Button>
          <Button size="sm" icon="document" disabled={selected === null || selected.invoiceId === null} onClick={() => selected?.invoiceId != null && openInvoice(selected.invoiceId)}>
            Rechnung öffnen
          </Button>
        </Bar>
        <ScrollArea>
          <Table singleLine className="min-w-[132rem]">
            <TableHead>
              <tr>
                <Th className="w-12">
                  <Checkbox
                    aria-label="Alle Rechnungen ankreuzen"
                    checked={allChecked}
                    disabled={!editable || selectableInvoices.length === 0}
                    onChange={(checked) => selectableInvoices.forEach((invoice) => toggleInvoice(invoice, checked))}
                  />
                </Th>
                <Th className="w-24">Versand</Th>
                <Th className="w-28" numeric>
                  Rechnungs-Nr.
                </Th>
                <Th className="w-60">Belastungs-Dossier/-Kostenstelle</Th>
                <Th className="w-32">Rechnungsdatum</Th>
                <Th className="w-28">Valutadatum</Th>
                <Th>Kunde</Th>
                <Th>Rechnungsadr.</Th>
                <Th className="w-40">Kontakt</Th>
                <Th className="w-16">QR</Th>
                <Th className="w-28" numeric>
                  Nettobetrag
                </Th>
                <Th className="w-28" numeric>
                  Rabattbetrag
                </Th>
                <Th className="w-28" numeric>
                  MwSt.-Betrag
                </Th>
                <Th className="w-28" numeric>
                  Gesamtbetrag
                </Th>
                <Th className="w-24" numeric>
                  Rundung
                </Th>
                <Th className="w-24" numeric>
                  Akonto
                </Th>
                <Th className="w-28" numeric>
                  Ausstehend
                </Th>
                <Th className="w-72">Stand</Th>
              </tr>
            </TableHead>
            <tbody>
              {invoices.map((invoice) => {
                const isSelected = invoice.orderId === selectedOrderId
                const amounts = invoice.amounts
                const inForeign = foreignView && invoice.isForeignCurrency
                const note = invoice.message !== '' ? invoice.message : invoice.problems.join(' · ')
                return (
                  <Tr
                    key={invoice.orderId}
                    selected={isSelected}
                    focusable
                    tone={invoice.itemState === seriesItemStates.failed ? 'invalid' : undefined}
                    onClick={() => {
                      setSelectedOrderId(invoice.orderId)
                      setSelectedLineKey(null)
                      setDetailTab('list')
                    }}
                    onDoubleClick={() => invoice.isEditable && editable && setDialog('invoice')}
                  >
                    <Td>
                      <span onClick={(event) => event.stopPropagation()}>
                        <Checkbox
                          aria-label={`Rechnung für Auftrag ${formatOrderNumber(invoice.orderNumber)} ankreuzen`}
                          checked={invoice.isSelected}
                          disabled={!editable || !invoice.isEditable}
                          onChange={(checked) => toggleInvoice(invoice, checked)}
                        />
                      </span>
                    </Td>
                    <Td>{invoice.deliveryTypeName}</Td>
                    <Td numeric>{invoice.invoiceNumber ?? ''}</Td>
                    <Td>{formatDossierNo(invoice.targetDossierNumber)}</Td>
                    <Td>{formatDate(invoice.invoiceDate)}</Td>
                    <Td>{invoice.valueDate === null ? '' : formatDate(invoice.valueDate)}</Td>
                    <Td>{invoice.customerNumber === 0 ? invoice.customerName : `${invoice.customerNumber} ${invoice.customerName}`}</Td>
                    <Td>{invoice.invoiceAddressName}</Td>
                    <Td>{invoice.invoiceContactName}</Td>
                    <Td>{invoice.paymentSlipKind === paymentSlipKinds.qr ? 'QR' : 'Bank'}</Td>
                    <Td numeric>{formatAmount(inForeign ? amounts.netAmountForeign : amounts.netAmount)}</Td>
                    <Td numeric>{formatAmount(inForeign ? amounts.discountAmountForeign : amounts.discountAmount)}</Td>
                    <Td numeric>{formatAmount(inForeign ? amounts.vatAmountForeign : amounts.vatAmount)}</Td>
                    <Td numeric>{formatAmount(inForeign ? amounts.grossAmountForeign : amounts.grossAmount)}</Td>
                    <Td numeric>{formatAmount(amounts.roundingDifference)}</Td>
                    <Td numeric>{formatAmount(inForeign ? amounts.advanceAmountForeign : amounts.advanceAmount)}</Td>
                    <Td numeric>{formatAmount(inForeign ? amounts.payableAmountForeign : amounts.payableAmount)}</Td>
                    <Td>
                      <span className="flex items-center">
                        <Badge tone={invoice.status === seriesStatus.final ? 'neutral' : invoice.status === seriesStatus.draft ? 'success' : invoice.itemState === seriesItemStates.failed ? 'danger' : 'info'}>
                          {statusText(invoice)}
                        </Badge>
                        <span className="ml-2 truncate">{note}</span>
                      </span>
                    </Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {proposal === null && (
            <ListMessage>
              Kein Lauf geladen. {capabilities.rentAccount ? '«Neu» erstellt den Vorschlag für ein Dossier; ' : ''}«Suchen» zeigt die Serienrechnungen, auch die übernommenen.
            </ListMessage>
          )}
          {loadRun.isPending && <ListMessage loading>Lädt …</ListMessage>}
          {proposal !== null && invoices.length === 0 && <ListMessage>Für dieses Dossier gibt es bis zum Periodenende keine offenen Mietpositionen.</ListMessage>}
        </ScrollArea>
      </section>

      <SeriesLinesPanel
        invoice={selected}
        vatCodes={vatCodes}
        tab={detailTab}
        onTabChange={setDetailTab}
        selectedKey={selectedLineKey}
        onSelect={setSelectedLineKey}
        foreignView={foreign}
        onForeignViewChange={setForeignView}
        calculating={selected !== null && calculating.has(selected.orderId)}
        disabled={!editable || busy}
        onLineChange={patchLine}
        onAdd={() => setDialog('line')}
      />

      {dialog === 'new' && (
        <NewSeriesDialog
          users={users}
          ownUserId={ownUserId}
          presetDossier={presetDossier}
          busy={loadProposal.isPending}
          error={newError}
          onClose={() => setDialog('none')}
          onConfirm={(wanted) => loadProposal.mutate(wanted)}
        />
      )}
      {dialog === 'search' && (
        <SeriesSearchDialog
          users={users}
          ordersAvailable={capabilities.orders}
          onClose={() => setDialog('none')}
          onOpenRun={(runId) => {
            if (confirmDiscard()) {
              loadRun.mutate(runId)
            }
          }}
          onOpenInvoice={openInvoice}
        />
      )}
      {dialog === 'print' && proposal !== null && (
        <SeriesPrintDialog
          runId={proposal.runId}
          proposalParams={capabilities.rentAccount && runOpen ? params : null}
          advanceConfirmation={advanceConfirmation}
          finalCount={finalCount}
          canEdit={canSaveInvoices}
          canViewInvoices={canViewInvoices}
          mailAvailable={capabilities.mail}
          onClose={() => setDialog('none')}
          onMailed={() => void queryClient.invalidateQueries({ queryKey: [...seriesQueryKey, 'search'] })}
        />
      )}
      {dialog === 'line' && selected !== null && (
        <SeriesLineDialog
          orderNumberText={formatOrderNumber(selected.orderNumber)}
          invoiceDate={selected.invoiceDate}
          defaultVatCodeId={selected.lines.find((line) => line.key === selectedLineKey)?.vatCodeId ?? proposal?.vatCodeId ?? ''}
          onClose={() => setDialog('none')}
          onConfirm={addLine}
        />
      )}
      {dialog === 'invoice' && selected !== null && proposal !== null && (
        <SeriesInvoiceDialog
          invoice={selected}
          canEditValueDate={proposal.canEditValueDate}
          onClose={() => setDialog('none')}
          onApply={(patch) => {
            patchInvoice(selected.orderId, patch, true)
            setDialog('none')
          }}
        />
      )}
    </Screen>
  )
}

// ---- Ergebnis eines Laufs: je Rechnung eine Zeile ------------------------------------------------

function RunResultBanner({ title, run, onClose }: { title: string; run: SeriesRunResult; onClose: () => void }) {
  const failed = run.items.filter((item) => !item.succeeded)
  const done = run.items.length - failed.length
  return (
    <Banner tone={failed.length > 0 ? 'warning' : 'success'} role="status" action={<BannerAction onClick={onClose}>Schliessen</BannerAction>}>
      <p className="font-medium">
        {title}: {done} Rechnung(en) verarbeitet{failed.length > 0 ? `, ${failed.length} fehlgeschlagen. Die übrigen sind gespeichert; der Lauf lässt sich fortsetzen.` : '.'}
      </p>
      {(failed.length > 0 || run.items.some((item) => item.warnings.length > 0)) && (
        <ul className="mt-1 max-h-28 list-inside list-disc overflow-auto text-xs">
          {run.items
            .filter((item) => !item.succeeded || item.warnings.length > 0)
            .map((item) => (
              <li key={item.orderId}>
                Auftrag {formatOrderNumber(item.orderNumber)}
                {item.invoiceNumber !== null ? `, Rechnung ${item.invoiceNumber}` : ''}: {[item.message, ...item.warnings].filter((text) => text !== '').join(' · ')}
              </li>
            ))}
        </ul>
      )}
    </Banner>
  )
}

// ---- «Rechnung bearbeiten»: die änderbaren Spalten der gewählten Rechnung (R-83) -----------------

interface SeriesInvoiceDialogProps {
  invoice: SeriesInvoice
  canEditValueDate: boolean
  onClose: () => void
  onApply: (patch: Partial<SeriesInvoice>) => void
}

function SeriesInvoiceDialog({ invoice, canEditValueDate, onClose, onApply }: SeriesInvoiceDialogProps) {
  const [draft, setDraft] = useState(invoice)
  const [advance, setAdvance] = useState(invoice.amounts.advanceAmount.toFixed(2))
  const [customerText, setCustomerText] = useState('')
  const [customerTerm, setCustomerTerm] = useState('')
  const customerSearch = useMemo(() => ({ search: customerTerm, pageSize: 20 }), [customerTerm])
  const customers = useQuery({ queryKey: customerOptionsQueryKey(customerSearch), queryFn: () => customerApi.options(customerSearch), enabled: customerTerm !== '' })
  const advanceValue = parseDecimal(advance)
  const advanceError = advanceValue === null || advanceValue < 0 ? 'Bitte einen Betrag ab 0 eingeben.' : undefined
  const addressChanged = draft.invoiceAddressId !== invoice.invoiceAddressId || draft.customerId !== invoice.customerId

  return (
    <Dialog title={`Rechnung, Auftrag ${formatOrderNumber(invoice.orderNumber)}`} size="lg" onClose={onClose}>
      <form
        noValidate
        className="flex flex-col gap-3.5"
        onSubmit={(event) => {
          event.preventDefault()
          if (advanceError === undefined) {
            onApply({
              targetDossierId: draft.targetDossierId,
              targetDossierNumber: draft.targetDossierNumber,
              valueDate: draft.valueDate,
              customerId: draft.customerId,
              customerNumber: draft.customerNumber,
              customerName: draft.customerName,
              invoiceAddressId: draft.invoiceAddressId,
              invoiceAddressName: draft.invoiceAddressName,
              invoiceContactId: draft.invoiceContactId,
              invoiceContactName: draft.invoiceContactName,
              paymentSlipKind: draft.paymentSlipKind,
              amounts: { ...draft.amounts, advanceAmount: advanceValue ?? 0 },
            })
          }
        }}
      >
        <FormGrid className="grid-cols-[14rem_1fr] items-start">
          <Label htmlFor="series-inv-target" required={draft.isInternalCustomer}>
            Belastungs-Dossier/-Kostenstelle
          </Label>
          <Field hint={draft.isInternalCustomer ? 'Interner Kunde: Pflichtfeld.' : undefined}>
            {draft.targetDossierId !== null ? (
              <div className="flex min-h-8 items-center gap-2">
                <span>{formatDossierNo(draft.targetDossierNumber)}</span>
                <Button size="sm" variant="ghost" onClick={() => setDraft({ ...draft, targetDossierId: null, targetDossierNumber: null })}>
                  Entfernen
                </Button>
              </div>
            ) : (
              <DossierPick inputId="series-inv-target" label="Belastungs-Dossier" onPick={(dossier) => setDraft({ ...draft, targetDossierId: dossier.id, targetDossierNumber: dossier.number })} />
            )}
          </Field>

          <Label htmlFor="series-inv-value-date">Valutadatum</Label>
          <Field hint={canEditValueDate ? undefined : 'Das Valutadatum ist für diesen Benutzer nicht änderbar.'}>
            <TextInput
              id="series-inv-value-date"
              type="date"
              className="w-40"
              disabled={!canEditValueDate}
              value={draft.valueDate ?? ''}
              onChange={(event) => setDraft({ ...draft, valueDate: event.target.value === '' ? null : event.target.value })}
            />
          </Field>

          <Label htmlFor="series-inv-customer" required>
            Kunde
          </Label>
          <Field>
            <p className="flex min-h-8 items-center">{draft.customerId === null ? '(kein Kunde)' : `${draft.customerNumber} ${draft.customerName}`}</p>
            <SearchInput
              id="series-inv-customer"
              type="text"
              placeholder="Anderen Kunden suchen: Name oder Kunden-Nr., Enter sucht"
              value={customerText}
              onChange={(event) => setCustomerText(event.target.value)}
              onKeyDown={(event) => {
                if (event.key === 'Enter') {
                  event.preventDefault()
                  setCustomerTerm(customerText.trim())
                }
              }}
            />
            {customerTerm !== '' && (
              <ResultList className="mt-1">
                {customers.isFetching && <ResultMessage>Sucht …</ResultMessage>}
                {customers.error && <ResultMessage tone="error">{toApiError(customers.error).message}</ResultMessage>}
                {!customers.isFetching && !customers.error && (customers.data?.items.length ?? 0) === 0 && <ResultMessage>Kein Kunde gefunden.</ResultMessage>}
                {(customers.data?.items ?? []).map((customer) => (
                  <ResultItem
                    key={customer.id}
                    detail={String(customer.number)}
                    onClick={() => {
                      // Ein anderer Kunde bringt seine Rechnungsadresse mit; der Kontakt wird leer.
                      setDraft({
                        ...draft,
                        customerId: customer.id,
                        customerNumber: customer.number,
                        customerName: customer.name,
                        invoiceAddressId: null,
                        invoiceAddressName: '(Rechnungsadresse des Kunden)',
                        invoiceContactId: null,
                        invoiceContactName: '',
                      })
                      setCustomerTerm('')
                      setCustomerText('')
                    }}
                  >
                    {customer.name}
                  </ResultItem>
                ))}
              </ResultList>
            )}
          </Field>

          <Label htmlFor="series-inv-address">Rechnungsadr.</Label>
          <Field>
            <p className="flex min-h-8 items-center">{draft.invoiceAddressName === '' ? '(Kundenadresse)' : draft.invoiceAddressName}</p>
            <AddressPicker
              inputId="series-inv-address"
              label="Andere Rechnungsadresse suchen"
              onPick={(address) =>
                // Eine andere Rechnungsadresse leert den Kontakt (wie `Address_CurrentChanged`).
                setDraft({ ...draft, invoiceAddressId: address.id, invoiceAddressName: address.displayName, invoiceContactId: null, invoiceContactName: '' })
              }
            />
          </Field>

          <Label htmlFor="series-inv-contact">Kontakt</Label>
          <Field hint={addressChanged ? 'Die Kontakte der neuen Adresse stehen nach dem Übernehmen zur Wahl.' : undefined}>
            <Select
              id="series-inv-contact"
              className="max-w-80"
              disabled={addressChanged}
              value={draft.invoiceContactId ?? ''}
              onChange={(event) => {
                const contact = invoice.contacts.find((entry) => entry.id === event.target.value)
                setDraft({ ...draft, invoiceContactId: contact?.id ?? null, invoiceContactName: contact?.name ?? '' })
              }}
            >
              <option value="">(kein Kontakt)</option>
              {invoice.contacts.map((contact) => (
                <option key={contact.id} value={contact.id}>
                  {contact.name}
                </option>
              ))}
            </Select>
          </Field>

          <Label htmlFor="series-inv-slip">QR</Label>
          <Select id="series-inv-slip" className="w-48" value={draft.paymentSlipKind} onChange={(event) => setDraft({ ...draft, paymentSlipKind: Number(event.target.value) })}>
            <option value={paymentSlipKinds.qr}>QR</option>
            <option value={paymentSlipKinds.none}>Bank (leer)</option>
          </Select>

          <Label htmlFor="series-inv-advance">Akonto</Label>
          <Field error={advanceError}>
            <NumberInput id="series-inv-advance" className="w-40" invalid={advanceError !== undefined} value={advance} onChange={(event) => setAdvance(event.target.value)} />
          </Field>
        </FormGrid>
        <DialogActions>
          <LinkButton className="mr-auto" onClick={() => setDraft(invoice)}>
            Eingaben zurücksetzen
          </LinkButton>
          <Button onClick={onClose}>Abbrechen</Button>
          <Button type="submit" variant="primary" disabled={advanceError !== undefined}>
            Übernehmen
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
