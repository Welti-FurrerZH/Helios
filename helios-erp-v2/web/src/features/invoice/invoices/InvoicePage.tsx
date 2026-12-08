import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type { OpenScreenResult, ScreenProps } from '../../../app/screenProps'
import { useScreenRequest } from '../../../app/useScreenRequest'
import {
  Banner,
  BannerAction,
  Bar,
  Button,
  Checkbox,
  Label,
  MainPane,
  Screen,
  ScreenTitle,
  ScrollArea,
  SearchInput,
  SidePane,
  Split,
  TabBar,
  TabButton,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  ToolbarStatus,
} from '../../../components/ui'
import type { ApiError } from '../../../lib/api'
import { todayIso } from '../../../lib/format'
import { useAuth } from '../../auth/authContext'
import { customerApi, customerOptionQueryKey } from '../../customer/customers/customerApi'
import { useOfferDepartments, useOfferUsers } from '../../quotation/offers/OfferHeaderForm'
import { AdvanceDialog } from './AdvanceDialog'
import { withAdvanceConfirmation } from './advanceBilling'
import { invoiceApi, invoiceCapabilitiesQueryKey, invoiceDetailQueryKey, invoiceFailure, invoicesQueryKey, isNotFound, noInvoiceCapabilities } from './invoiceApi'
import {
  calcSignatureOf,
  calculationInputOf,
  type CalcOptions,
  confirmDiscard,
  decimalText,
  type HeaderDraft,
  isClosedInvoice,
  lineDraftOf,
  type LineDraft,
  newLineKey,
  noCalcOptions,
  saveInputOf,
  useInvoiceWorking,
} from './invoiceDrafts'
import { InvoiceDebtorBox } from './InvoiceDebtorBox'
import { InvoiceHeaderForm } from './InvoiceHeaderForm'
import { type LineContext, InvoiceLineDialog } from './InvoiceLineDialog'
import { InvoiceLineForm } from './InvoiceLineForm'
import { InvoiceLinesTable, type LineNumberField } from './InvoiceLinesTable'
import { kindLabel, useCurrencyOptions, useInvoiceLabels } from './invoiceOptions'
import { InvoiceQuickSearch } from './InvoiceQuickSearch'
import { defaultInvoiceCriteria, type InvoiceCriteria, type InvoiceHit, invoiceHitsQuery, InvoiceSearchDialog } from './InvoiceSearchDialog'
import { InvoiceTaskList } from './InvoiceTaskList'
import { InvoiceTextsTab } from './InvoiceTextsTab'
import { InvoiceTotalsPanel } from './InvoiceTotalsPanel'
import { NewInvoiceDialog } from './NewInvoiceDialog'
import {
  type Invoice,
  invoiceKinds,
  type InvoiceLineInput,
  invoicePageSize,
  invoicePermissions,
  type InvoiceSearchParams,
  invoiceStatus,
  type InvoiceWithoutOrderInput,
  lineOrigins,
} from './invoiceTypes'
import { InvoiceMailAction } from './mail/InvoiceMailDialog'
import { InvoicePrintAction } from './print/InvoicePrintAction'

// Maske «Rechnung» (Original: Context «Invoice», `xsInvoiceManager`, Fenster 1270 × 900; Entwurf
// docs/geschaeft/rechnung-entwurf.md 2.1, 5, 8.7; Paket R6). Wie im Original ein einzelner Beleg ohne
// dauernd sichtbare Liste: gefunden wird über die Schnellsuche (Rechnungs-Nr., auch ihr Anfang, oder
// Kunde; die Treffer klappen unter dem Feld auf) oder über «Suchen» (F3, Dialog «nach Daten suchen»);
// danach blättert die Zeile unter der Werkzeugleiste durch die Treffer der letzten Suche.
//
// Aufbau wie im Original: links fest 320 px oben die Gruppe «Betrag» (Haus- und Fremdwährung,
// «Akonto»; im Original `dock="top"`, dockt zuerst) und darunter «Auftrag» (fakturierbare Etappen,
// füllt den Rest); rechts die Reiter «Allgemein» (Gruppen «Rechnung» und «Debitor», ab 1200 px
// Inhaltsbreite nebeneinander), «Details» (Unterreiter «Liste» und «Position») und «Kopf-/Fussbereich».
// Wechselt das Gutschrifts-Dossier, lädt die Liste «Auftrag» neu; Positionen aus Etappen des alten
// Dossiers gehen nach Rückfrage von der Rechnung (eine Rechnung, ein Dossier).
//
// Die Rechnung wird als Ganzes bearbeitet und gespeichert (5.4). Ein Vorschlag (Neu, Neu aus dem
// Dossier, Gutschrift) ist bis «Speichern» nicht gespeichert und ohne Nebenwirkung (4.1). Gerechnet wird
// nur auf dem Server: Nach jeder Änderung rechnet die Maske verzögert neu, eine Anfrage zur Zeit (5.3).
// Das Kästchen «Rechnung wurde definitiv erstellt.» schliesst ab (5.5); danach – und ab Status 40 –
// ist die Maske gesperrt, sichtbar bleiben «Neue Kopie anlegen» (Gutschrift), «Drucken», «Mailen» und
// der Stand der Übergabe. Anfragen anderer Masken: `{ recordId }` und
// `{ action: 'newForDossier', payload: { dossierId, orderId?, customerId?, departmentId?, branchId? } }`.

type Selection = { kind: 'none' } | { kind: 'invoice'; id: string } | { kind: 'proposal'; key: string; invoice: Invoice }

type Tab = 'general' | 'details' | 'texts'
type DetailTab = 'list' | 'position'
type DialogKind = 'none' | 'search' | 'new' | 'line' | 'advance'

/** Treffer der letzten Suche, durch die die Maske blättert. */
interface HitSet {
  params: InvoiceSearchParams
  total: number
}

/** Meldungen zu Feldern, nach dem Feld des Kopfs (z. B. «bankId»). */
type FieldErrors = Partial<Record<string, string>>

const calcDelayMs = 350

/** Pflichtfelder des Kopfs (Entwurf 2.1, R-71) mit Meldung und Reiter. */
const requiredHeader: { key: keyof HeaderDraft; message: string }[] = [
  { key: 'responsibleUserId', message: 'Bitte den Sachbearbeiter wählen.' },
  { key: 'dossierId', message: 'Bitte das Gutschrifts-Dossier wählen.' },
  { key: 'bankId', message: 'Bitte die Bank wählen.' },
  { key: 'paymentTermNumber', message: 'Bitte die Zahlungskondition wählen.' },
  { key: 'currencyId', message: 'Bitte die Währung wählen.' },
  { key: 'vatCodeId', message: 'Bitte den MwSt.-Code wählen.' },
]

function checkHeader(draft: HeaderDraft, internal: boolean): FieldErrors {
  const errors: FieldErrors = {}
  for (const entry of requiredHeader) {
    const value = draft[entry.key]
    if (value === null || value === '' || value === 0) {
      errors[entry.key] = entry.message
    }
  }
  if (draft.customerId === null) {
    errors.customerId = 'Bitte den Kunden wählen.'
  }
  if (internal && draft.targetDossierId === null) {
    // R-72: bei internem Kunden Pflicht.
    errors.targetDossierId = 'Bei einem internen Kunden ist das Belastungs-Dossier Pflicht.'
  }
  const discount = Number(draft.discountPercent.replace(',', '.'))
  if (!Number.isFinite(discount) || discount < 0 || discount > 100) {
    errors.discountPercent = 'Der Gesamtrabatt muss zwischen 0 und 100 liegen.'
  }
  return errors
}

/**
 * Geschäftsregeln des Servers (`InvoiceRuleNames`), die er beim Speichern ohne `property` meldet, und das
 * Feld des Kopfs, zu dem sie gehören (Vorbild Offerte: `ruleError`).
 */
const ruleFields: Readonly<Record<string, string>> = {
  'invoice.invoice.required.customer': 'customerId',
  'invoice.invoice.required.responsible_user': 'responsibleUserId',
  'invoice.invoice.required.payment_term': 'paymentTermNumber',
  'invoice.invoice.required.currency': 'currencyId',
  'invoice.invoice.required.bank': 'bankId',
  'invoice.invoice.required.vat_code': 'vatCodeId',
  'invoice.invoice.bank_invalid': 'bankId',
  'invoice.invoice.dossier_invalid': 'dossierId',
  'invoice.invoice.target_dossier_required': 'targetDossierId',
  'invoice.invoice.target_dossier_invalid': 'targetDossierId',
  'invoice.invoice.target_dossier_not_allowed': 'targetDossierId',
  'invoice.invoice.customer_blocked': 'customerId',
  'invoice.invoice.value_date_locked': 'valueDate',
}

/** Meldung des Servers zu einem Feld: über den Namen («Header.BankId», «BankId») oder über die Regel. */
function serverFieldError(error: ApiError | null, key: string): string | undefined {
  if (error === null) {
    return undefined
  }
  const property = key.charAt(0).toUpperCase() + key.slice(1)
  return (
    error.messageFor(`Header.${property}`) ??
    error.messageFor(property) ??
    error.details.find((detail) => detail.rule !== undefined && ruleFields[detail.rule] === key)?.message
  )
}

const debtorKeys = new Set(['customerId', 'invoiceAddressId', 'addressText'])

export function InvoicePage({ active, onDirtyChange, request, openScreen }: ScreenProps) {
  const queryClient = useQueryClient()
  const { hasPermission, session } = useAuth()
  const canView = hasPermission(invoicePermissions.view)
  const canEdit = hasPermission(invoicePermissions.edit)
  const canDeletePermission = hasPermission(invoicePermissions.delete)
  const isAdministrator = hasPermission(invoicePermissions.administrator)
  const ownDepartmentId = session?.department?.id ?? ''

  // ---- Fähigkeiten und Auswahllisten -------------------------------------------------------
  const capabilitiesQuery = useQuery({ queryKey: invoiceCapabilitiesQueryKey, queryFn: invoiceApi.capabilities, staleTime: 5 * 60_000 })
  const capabilities = capabilitiesQuery.data ?? noInvoiceCapabilities
  const serverUp = capabilities.server
  const { departments } = useOfferDepartments()
  const { users } = useOfferUsers()
  const currencies = useCurrencyOptions()
  const { kinds, itemGroupTypes } = useInvoiceLabels()

  // ---- Suche ----------------------------------------------------------------------------------
  const defaults = useMemo(() => defaultInvoiceCriteria(isAdministrator ? '' : ownDepartmentId), [isAdministrator, ownDepartmentId])
  const [criteria, setCriteria] = useState<InvoiceCriteria>(defaults)
  const [hits, setHits] = useState<HitSet | null>(null)
  const [position, setPosition] = useState<number | null>(null)
  const [browsing, setBrowsing] = useState(false)
  const quickBase = useMemo(() => (isAdministrator || ownDepartmentId === '' ? {} : { departmentId: ownDepartmentId }), [isAdministrator, ownDepartmentId])

  // ---- Auswahl --------------------------------------------------------------------------------
  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [tab, setTab] = useState<Tab>('general')
  const [detailTab, setDetailTab] = useState<DetailTab>('list')
  const [foreignView, setForeignView] = useState(false)
  const [selectedLineKey, setSelectedLineKey] = useState<string | null>(null)
  const [lineSearch, setLineSearch] = useState('')
  const [dialog, setDialog] = useState<DialogKind>('none')
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({})
  const [notice, setNotice] = useState<{ tone: 'info' | 'warning' | 'success'; lines: string[] } | null>(null)
  const [pendingTasks, setPendingTasks] = useState<ReadonlySet<string>>(new Set())
  // Liste «Auftrag» nach einem Wechsel des Gutschrifts-Dossiers: Laufnummer gegen veraltete Antworten.
  const tasksRequest = useRef(0)
  const [tasksLoading, setTasksLoading] = useState(false)

  const selectedId = selection.kind === 'invoice' ? selection.id : ''
  const invoiceQuery = useQuery({
    queryKey: invoiceDetailQueryKey(selectedId),
    queryFn: () => invoiceApi.get(selectedId),
    enabled: selectedId !== '',
  })
  const loaded = selectedId !== '' && invoiceQuery.data?.id === selectedId ? invoiceQuery.data : undefined
  const source: Invoice | undefined = selection.kind === 'proposal' ? selection.invoice : loaded
  const workingKey = selection.kind === 'invoice' ? selection.id : selection.kind === 'proposal' ? selection.key : ''
  const working = useInvoiceWorking(workingKey, source)
  const { draft, calc } = working
  const missing = selection.kind === 'invoice' && isNotFound(invoiceQuery.error)

  const invoiceId = source?.id ?? null
  const isProposal = source?.isProposal === true
  const closed = source !== undefined && isClosedInvoice(source)
  const locked = source !== undefined && (!source.isEditable || closed)
  const isDirty = working.isDirty || (selection.kind === 'proposal' && source !== undefined)

  // R-77 für den Dialog «Neu»: massgebend sind die Fähigkeiten des Servers (Kennzeichen der Firma oder des
  // Benutzers, Nachzug N1). Rückfall, solange sie nicht geladen sind: Kennzeichen der Firma (Sitzung) oder
  // das Recht, das der Server zur zuletzt gezeigten Rechnung gemeldet hat (es gilt für den Benutzer).
  const [knownValueDateRight, setKnownValueDateRight] = useState(false)
  if (source !== undefined && source.canEditValueDate !== knownValueDateRight) {
    setKnownValueDateRight(source.canEditValueDate)
  }
  const canEditValueDate = capabilities.server ? capabilities.canEditValueDate : session?.isInvoiceValueDateEditable === true || knownValueDateRight

  // Kunde: Preisliste für die Preisabfrage im Dialog «Neue Rechnungsposition erstellen».
  const customerQuery = useQuery({
    queryKey: customerOptionQueryKey(draft.header.customerId ?? ''),
    queryFn: () => customerApi.option(draft.header.customerId ?? ''),
    enabled: draft.header.customerId !== null && dialog === 'line',
  })

  // ---- Rechnen (5.3) --------------------------------------------------------------------------
  const calcOptions = useRef<CalcOptions>(noCalcOptions)
  const calcRunning = useRef(false)
  const failedSignature = useRef<string | null>(null)
  const latestSignature = useRef('')
  const [calcTick, setCalcTick] = useState(0)
  const [calculating, setCalculating] = useState(false)
  const [calcError, setCalcError] = useState<ApiError | null>(null)
  const signature = useMemo(() => calcSignatureOf(draft, invoiceId), [draft, invoiceId])
  latestSignature.current = signature
  const needsCalc = source !== undefined && !locked && serverUp && signature !== calc.signature && signature !== failedSignature.current
  const { applyResult } = working

  useEffect(() => {
    if (!needsCalc) {
      return
    }
    const timer = window.setTimeout(() => {
      if (calcRunning.current) {
        // Eine Anfrage zur Zeit; nach ihrer Antwort wird nachgerechnet.
        return
      }
      calcRunning.current = true
      setCalculating(true)
      const options = calcOptions.current
      const forKey = workingKey
      const forSignature = signature
      invoiceApi
        .calculate(calculationInputOf(draft, invoiceId, options))
        .then((result) => {
          if (latestSignature.current === forSignature) {
            // Die einmaligen Angaben (R-39, R-44) sind verarbeitet.
            calcOptions.current = noCalcOptions
          }
          applyResult(forKey, forSignature, result, options, invoiceId)
          failedSignature.current = null
          setCalcError(null)
        })
        .catch((failure: unknown) => {
          failedSignature.current = forSignature
          setCalcError(invoiceFailure(failure))
        })
        .finally(() => {
          calcRunning.current = false
          setCalculating(false)
          setCalcTick((tick) => tick + 1)
        })
    }, calcDelayMs)
    return () => window.clearTimeout(timer)
  }, [needsCalc, signature, calcTick, draft, invoiceId, workingKey, applyResult])

  // ---- Wechsel --------------------------------------------------------------------------------
  const clearMessages = useCallback(() => {
    setError(null)
    setFieldErrors({})
    setNotice(null)
    setCalcError(null)
    failedSignature.current = null
  }, [])

  /** Wechselt die Rechnung ohne Rückfrage; `at` ist die Stelle in den Treffern der letzten Suche. */
  const show = useCallback(
    (next: Selection, at: number | null = null) => {
      clearMessages()
      calcOptions.current = noCalcOptions
      setDialog('none')
      setSelection(next)
      setPosition(at)
      setSelectedLineKey(null)
      setForeignView(false)
      setPendingTasks(new Set())
      tasksRequest.current += 1
      setTasksLoading(false)
    },
    [clearMessages],
  )

  const select = (next: Selection, at: number | null = null): boolean => {
    if (isDirty && !confirmDiscard()) {
      return false
    }
    show(next, at)
    return true
  }

  const openInvoice = (id: string, at: number | null = null) => select({ kind: 'invoice', id }, at)

  const openHit = (hit: InvoiceHit): boolean => {
    if (!openInvoice(hit.id, hit.index)) {
      return false
    }
    setHits({ params: hit.params, total: hit.total })
    return true
  }

  /** Blättern durch die Treffer der letzten Suche, über die Seiten hinweg (Vorbild Dossier). */
  const goToHit = async (target: number | 'last') => {
    if (hits === null || browsing || (isDirty && !confirmDiscard())) {
      return
    }
    setBrowsing(true)
    try {
      let known = Math.max(1, hits.total)
      let total = known
      let index = 0
      let found: string | undefined
      for (let attempt = 0; attempt < 2 && found === undefined; attempt += 1) {
        index = target === 'last' ? known - 1 : Math.min(Math.max(0, target), known - 1)
        const pageNumber = Math.floor(index / invoicePageSize) + 1
        const result = await queryClient.fetchQuery({ ...invoiceHitsQuery({ ...hits.params, page: pageNumber, pageSize: invoicePageSize }), staleTime: 30_000 })
        total = result.totalCount
        if (total <= 0) {
          break
        }
        const candidate = result.items[index - (pageNumber - 1) * invoicePageSize]
        if (candidate !== undefined && (target !== 'last' || total === known || attempt > 0)) {
          found = candidate.id
        }
        known = total
      }
      setHits({ params: hits.params, total: Math.max(0, total) })
      if (found === undefined) {
        setPosition(null)
        setNotice({ tone: 'info', lines: [total <= 0 ? 'Die letzte Suche hat keine Treffer mehr.' : 'Die Treffer der letzten Suche haben sich geändert. Bitte erneut suchen.'] })
        return
      }
      show({ kind: 'invoice', id: found }, index)
    } catch (failure) {
      setError(invoiceFailure(failure))
    } finally {
      setBrowsing(false)
    }
  }

  /** Ergebnis von `openScreen` melden, wenn die Maske nicht aufging. */
  const reportOpen = (name: string, result: OpenScreenResult | undefined) => {
    if (result === 'opened') {
      return
    }
    setNotice({ tone: 'info', lines: [result === 'denied' ? `Sie haben keinen Zugriff auf die Maske «${name}».` : `Die Maske «${name}» folgt.`] })
  }
  const openDossier = (dossierId: string) => reportOpen('Dossier', openScreen?.('Project', { recordId: dossierId }))
  const openOrder = (orderId: string) => reportOpen('Auftrag', openScreen?.('Order', { recordId: orderId }))
  const openCustomer = (customerId: string) => reportOpen('Kunde', openScreen?.('Customer', { recordId: customerId }))

  // ---- Vorschläge -----------------------------------------------------------------------------
  const proposal = useMutation({
    mutationFn: (load: () => Promise<Invoice>) => load(),
    onSuccess: (invoice) => {
      show({ kind: 'proposal', key: `proposal:${newLineKey()}`, invoice })
      setTab('general')
      if (invoice.hints.length > 0 || invoice.warnings.length > 0) {
        setNotice({ tone: invoice.warnings.length > 0 ? 'warning' : 'info', lines: [...invoice.warnings, ...invoice.hints] })
      }
    },
    onError: (failure) => setError(invoiceFailure(failure)),
  })

  const startProposal = (load: () => Promise<Invoice>): boolean => {
    if (!canEdit) {
      setNotice({ tone: 'info', lines: ['Sie dürfen keine Rechnungen erfassen.'] })
      return false
    }
    if (isDirty && !confirmDiscard()) {
      return false
    }
    clearMessages()
    proposal.mutate(load)
    return true
  }

  const onNewWithoutOrder = (input: InvoiceWithoutOrderInput) => {
    // Die Rückfrage zu ungespeicherten Eingaben kam schon beim Öffnen des Dialogs.
    clearMessages()
    proposal.mutate(() => invoiceApi.proposalWithoutOrder(input), { onSuccess: () => setDialog('none') })
  }

  const onNew = () => {
    // Die Rückfrage kommt hier; der Vorschlag ersetzt danach die Rechnung ohne weitere Rückfrage.
    if (!canEdit || (isDirty && !confirmDiscard())) {
      return
    }
    setError(null)
    setDialog('new')
  }

  /** «Neue Kopie anlegen»: aus einer definitiven Rechnung eine Gutschrift (W-7, R-76). */
  const canCredit = source !== undefined && invoiceId !== null && closed && source.header.kind === invoiceKinds.invoice && source.number !== null
  const onCopy = () => {
    if (!canCredit || invoiceId === null) {
      return
    }
    startProposal(() => invoiceApi.creditNoteProposal(invoiceId))
  }

  // ---- Anfragen anderer Masken -----------------------------------------------------------------
  useScreenRequest(request, (next) => {
    const payload = next.payload ?? {}
    if (next.action === 'newForDossier') {
      const dossierId = typeof payload.dossierId === 'string' && payload.dossierId !== '' ? payload.dossierId : null
      const orderId = typeof payload.orderId === 'string' && payload.orderId !== '' ? payload.orderId : null
      if (dossierId === null) {
        setNotice({ tone: 'info', lines: ['Für eine neue Rechnung aus dem Dossier fehlt das Dossier.'] })
        return
      }
      startProposal(() => invoiceApi.proposal(dossierId, orderId))
    } else if (next.action === undefined && next.recordId !== undefined && next.recordId !== '') {
      openInvoice(next.recordId)
    }
  })

  // ---- Bearbeiten -----------------------------------------------------------------------------
  const { update } = working

  /** Positionen aus den Etappen der Liste «Auftrag» (ohne von Hand erfasste). */
  const isTaskLine = (entry: LineDraft, taskIds: ReadonlySet<string>) =>
    entry.line.origin !== lineOrigins.manual && entry.line.orderTaskId !== null && taskIds.has(entry.line.orderTaskId)

  /**
   * Liste «Auftrag» zum neu gewählten Gutschrifts-Dossier (R-10). Angekreuzt sind die Etappen, deren
   * Positionen auf der Rechnung stehen. Ohne angeschlossenen Auftrag (W-6) bleibt die Liste leer.
   */
  const loadTasks = async (dossierId: string | null) => {
    tasksRequest.current += 1
    const seq = tasksRequest.current
    if (dossierId === null || !capabilities.orders) {
      setTasksLoading(false)
      return
    }
    setTasksLoading(true)
    try {
      const tasks = await invoiceApi.billableTasks(dossierId, null, invoiceId)
      if (seq !== tasksRequest.current) {
        return
      }
      update((current) =>
        current.header.dossierId !== dossierId
          ? current
          : {
              ...current,
              tasks: tasks.map((task) => ({ ...task, isSelected: current.lines.some((entry) => entry.line.origin !== lineOrigins.manual && entry.line.orderTaskId === task.taskId) })),
            },
      )
    } catch (failure) {
      if (seq === tasksRequest.current) {
        setError(invoiceFailure(failure))
      }
    } finally {
      if (seq === tasksRequest.current) {
        setTasksLoading(false)
      }
    }
  }

  const changeHeader = (patch: Partial<HeaderDraft>, options?: { previousDiscount?: number; customerChanged?: boolean }) => {
    // Ein anderes Gutschrifts-Dossier: Eine Rechnung umfasst nur ein Dossier (Entwurf 4.1). Die Positionen
    // aus Etappen des bisherigen Dossiers gehen von der Rechnung, die Liste «Auftrag» lädt neu (R-10).
    const dossierChanged = patch.dossierId !== undefined && patch.dossierId !== draft.header.dossierId
    if (dossierChanged) {
      const oldTaskIds = new Set(draft.tasks.map((task) => task.taskId))
      const affected = draft.lines.filter((entry) => isTaskLine(entry, oldTaskIds)).length
      if (
        affected > 0 &&
        !window.confirm(
          `${affected === 1 ? '1 Position stammt' : `${affected} Positionen stammen`} aus Aufträgen des bisherigen Dossiers. Eine Rechnung umfasst nur ein Dossier; diese Positionen werden von der Rechnung entfernt. Fortfahren?`,
        )
      ) {
        return
      }
    }
    if (options?.previousDiscount !== undefined) {
      calcOptions.current = { ...calcOptions.current, previousDiscountPercent: options.previousDiscount }
    }
    if (options?.customerChanged === true) {
      calcOptions.current = { ...calcOptions.current, applyCustomerDefaults: true }
    }
    update((current) => {
      const header = { ...current.header, ...patch }
      // R-47: neue Währung – der Preis in Hauswährung führt, der Server rechnet die Fremdwährung neu.
      const currencyChanged = patch.currencyId !== undefined && patch.currencyId !== current.header.currencyId
      const repriced = currencyChanged ? current.lines.map((entry) => ({ ...entry, line: { ...entry.line, isForeignPriceLeading: false } })) : current.lines
      if (!dossierChanged) {
        return { ...current, header, lines: repriced }
      }
      const oldTaskIds = new Set(current.tasks.map((task) => task.taskId))
      return { ...current, header, lines: repriced.filter((entry) => !isTaskLine(entry, oldTaskIds)), tasks: [] }
    })
    if (dossierChanged) {
      setPendingTasks(new Set())
      void loadTasks(patch.dossierId ?? null)
    }
    if (patch.currencyId !== undefined) {
      setForeignView(false)
    }
    const touched = Object.keys(patch).filter((key) => fieldErrors[key] !== undefined)
    if (touched.length > 0) {
      setFieldErrors((current) => {
        const next = { ...current }
        for (const key of touched) {
          delete next[key]
        }
        return next
      })
    }
  }

  const changeLine = (key: string, patch: Partial<LineDraft>) =>
    update((current) => ({ ...current, lines: current.lines.map((entry) => (entry.key === key ? { ...entry, ...patch } : entry)) }))

  const changeLineInput = (key: string, patch: Partial<InvoiceLineInput>) =>
    update((current) => ({ ...current, lines: current.lines.map((entry) => (entry.key === key ? { ...entry, line: { ...entry.line, ...patch } } : entry)) }))

  const changeLineNumber = (key: string, field: LineNumberField, text: string) => {
    if (field === 'price') {
      const foreign = foreignView && calc.isForeignCurrency
      update((current) => ({
        ...current,
        lines: current.lines.map((entry) =>
          entry.key !== key ? entry : foreign ? { ...entry, unitPriceForeign: text, line: { ...entry.line, isForeignPriceLeading: true } } : { ...entry, unitPrice: text, line: { ...entry.line, isForeignPriceLeading: false } },
        ),
      }))
      return
    }
    changeLine(key, { [field]: text })
  }

  const addLine = (input: InvoiceLineInput) => {
    const entry = lineDraftOf({ ...input, result: emptyResult }, true, newLineKey())
    update((current) => ({ ...current, lines: [...current.lines, entry] }))
    setSelectedLineKey(entry.key)
    setDialog('none')
    setTab('details')
  }

  /** Etappe ankreuzen (R-15): Positionen holen und anhängen; abwählen: ihre Positionen aus dem Auftrag entfernen. */
  const toggleTask = async (taskId: string, checked: boolean) => {
    const task = draft.tasks.find((entry) => entry.taskId === taskId)
    const dossierId = draft.header.dossierId
    if (task === undefined) {
      return
    }
    if (!checked) {
      update((current) => ({
        ...current,
        tasks: current.tasks.map((entry) => (entry.taskId === taskId ? { ...entry, isSelected: false } : entry)),
        lines: current.lines.filter((entry) => entry.line.orderTaskId !== taskId || entry.line.origin === lineOrigins.manual),
      }))
      return
    }
    if (dossierId === null) {
      setNotice({ tone: 'warning', lines: ['Ohne Gutschrifts-Dossier lassen sich keine Etappen laden.'] })
      return
    }
    update((current) => ({ ...current, tasks: current.tasks.map((entry) => (entry.taskId === taskId ? { ...entry, isSelected: true } : entry)) }))
    setPendingTasks((current) => new Set(current).add(taskId))
    try {
      const header = draft.header
      const request = {
        dossierId,
        invoiceId,
        tasks: [{ taskId, dateFrom: task.dateFrom === '' ? null : task.dateFrom }],
        departmentId: header.departmentId,
        customerId: header.customerId,
        currencyId: header.currencyId,
        vatCodeId: header.vatCodeId,
        language: source?.language ?? null,
        valueDate: header.valueDate,
        periodEndDate: header.periodEndDate,
      }
      // Reg. C-093: Mietperioden mehr als 12 Monate voraus nur nach Rückfrage; die Bestätigung gilt für diese Etappe.
      const result = await withAdvanceConfirmation((confirmAdvanceBilling) => invoiceApi.billableLines(request, confirmAdvanceBilling))
      update((current) => {
        if (current.header.dossierId !== dossierId) {
          // Inzwischen ist ein anderes Dossier gewählt: Die Positionen der alten Etappe gehören nicht mehr dazu.
          return current
        }
        const taken = new Set(current.lines.flatMap((entry) => (entry.line.orderPositionId === null ? [] : [entry.line.orderPositionId])))
        const added = result.lines.filter((line) => line.orderPositionId === null || !taken.has(line.orderPositionId)).map((line) => lineDraftOf(line, true, newLineKey()))
        // R-07: die ersten Positionen eines Auftrags bei Gesamtrabatt 0 – es gelten die Rabattstufen des Auftrags.
        const discounts = result.orderDiscounts
        const firstOfOrder = discounts !== null && !current.lines.some((entry) => entry.line.orderId === discounts.orderId && entry.line.origin !== lineOrigins.manual)
        const header =
          discounts !== null && firstOfOrder && Number(current.header.discountPercent.replace(',', '.')) === 0
            ? {
                ...current.header,
                discountPercent: decimalText(discounts.discountPercent),
                discount2Percent: discounts.discount2Percent,
                discount3Percent: discounts.discount3Percent,
                discount4Percent: discounts.discount4Percent,
              }
            : current.header
        return { ...current, header, lines: [...current.lines, ...added] }
      })
      if (result.warnings.length > 0 || result.hints.length > 0) {
        setNotice({ tone: result.warnings.length > 0 ? 'warning' : 'info', lines: [...result.warnings, ...result.hints] })
      }
    } catch (failure) {
      update((current) => ({ ...current, tasks: current.tasks.map((entry) => (entry.taskId === taskId ? { ...entry, isSelected: false } : entry)) }))
      setError(invoiceFailure(failure))
    } finally {
      setPendingTasks((current) => {
        const next = new Set(current)
        next.delete(taskId)
        return next
      })
    }
  }

  /** «Datum (Von)» einer Etappe: Stichtag der Positionen dieser Etappe auf dieser Rechnung (R-14, R-41). */
  const changeTaskDate = (taskId: string, date: string) =>
    update((current) => ({
      ...current,
      tasks: current.tasks.map((entry) => (entry.taskId === taskId ? { ...entry, dateFrom: date } : entry)),
      lines: current.lines.map((entry) => (entry.line.orderTaskId === taskId ? { ...entry, line: { ...entry.line, serviceDate: date } } : entry)),
    }))

  const changeAdvance = (currency: 'home' | 'foreign', text: string) =>
    changeHeader(currency === 'home' ? { advanceAmount: text, isAdvanceInForeignCurrency: false } : { advanceAmountForeign: text, isAdvanceInForeignCurrency: true })

  // ---- Speichern, Abschliessen, Löschen ---------------------------------------------------------
  const prepareSave = (): boolean => {
    const errors = checkHeader(draft.header, calc.isInternalCustomer)
    setFieldErrors(errors)
    const first = Object.keys(errors)[0]
    if (first !== undefined) {
      setError(null)
      setTab('general')
      window.setTimeout(() => document.getElementById(debtorKeys.has(first) ? `invoice-debtor-${first === 'customerId' ? 'customer' : first}` : `invoice-${first === 'dossierId' ? 'dossier' : first === 'targetDossierId' ? 'targetDossier' : first}`)?.focus(), 0)
      return false
    }
    return true
  }

  const saveMutation = useMutation({
    mutationFn: async (): Promise<Invoice> => {
      // Nur die angekreuzten Positionen; Beträge rechnet der Server beim Speichern selbst (5.3).
      const body = saveInputOf(draft)
      // Die Marke des Stands, auf dem die Eingaben beruhen (nicht die des zuletzt geladenen): Hat jemand
      // anders inzwischen gespeichert, lehnt der Server mit 409 ab.
      const saved = await withAdvanceConfirmation((confirmAdvanceBilling) =>
        invoiceId === null ? invoiceApi.create(body, confirmAdvanceBilling) : invoiceApi.update(invoiceId, working.version, body, confirmAdvanceBilling),
      )
      return queryClient.fetchQuery({ queryKey: invoiceDetailQueryKey(saved.id), queryFn: () => invoiceApi.get(saved.id), staleTime: 0 })
    },
    onSuccess: (fresh) => {
      const id = fresh.id ?? ''
      clearMessages()
      working.restart(id, fresh)
      setSelection({ kind: 'invoice', id })
      void queryClient.invalidateQueries({ queryKey: [...invoicesQueryKey, 'search'] })
      void queryClient.invalidateQueries({ queryKey: [...invoicesQueryKey, 'quick'] })
    },
    onError: (failure) => {
      const shown = invoiceFailure(failure)
      setError(shown)
      // Eine Regel zu einem Feld des Kopfs: den Reiter «Allgemein» zeigen, dort ist das Feld markiert.
      if (shown.details.some((detail) => detail.rule !== undefined && ruleFields[detail.rule] !== undefined)) {
        setTab('general')
      }
    },
  })

  const finalizeMutation = useMutation({
    mutationFn: async (job: { id: string; version: number }) => {
      const result = await invoiceApi.finalize(job.id, job.version)
      const fresh = await queryClient.fetchQuery({ queryKey: invoiceDetailQueryKey(job.id), queryFn: () => invoiceApi.get(job.id), staleTime: 0 })
      return { result, fresh }
    },
    onSuccess: ({ result, fresh }) => {
      working.restart(fresh.id ?? result.id, fresh)
      setSelection({ kind: 'invoice', id: fresh.id ?? result.id })
      setNotice({ tone: result.warnings.length > 0 ? 'warning' : 'success', lines: [`Rechnung Nr. ${result.number || fresh.number || ''} ist definitiv.`, ...result.warnings] })
      void queryClient.invalidateQueries({ queryKey: [...invoicesQueryKey, 'search'] })
    },
    onError: (failure) => setError(invoiceFailure(failure)),
  })

  const removeMutation = useMutation({
    mutationFn: async (job: { id: string; version: number }) => {
      await invoiceApi.remove(job.id, job.version)
      return job.id
    },
    onSuccess: (id) => {
      queryClient.removeQueries({ queryKey: invoiceDetailQueryKey(id) })
      void queryClient.invalidateQueries({ queryKey: [...invoicesQueryKey, 'search'] })
      show({ kind: 'none' })
      setNotice({ tone: 'success', lines: ['Der Entwurf ist gelöscht; seine Auftragspositionen sind wieder fakturierbar.'] })
    },
    onError: (failure) => setError(invoiceFailure(failure)),
  })

  const busy = saveMutation.isPending || finalizeMutation.isPending || removeMutation.isPending || proposal.isPending
  const editable = source !== undefined && !locked && canEdit && serverUp
  const formDisabled = !editable || busy
  const canSave = editable && isDirty && !busy
  // Auch ein übernommener Entwurf (Status 35, `isLegacy`) ist löschbar; der Server prüft nur den Status.
  const canDelete = source !== undefined && invoiceId !== null && source.status === invoiceStatus.draft && canDeletePermission && !busy && serverUp

  const { mutateAsync: runSave } = saveMutation
  /** Speichert die Eingaben; liefert den gespeicherten Stand oder `null` (Meldung steht in der Maske). */
  const saveNow = async (): Promise<Invoice | null> => {
    if (!canSave || !prepareSave()) {
      return null
    }
    try {
      return await runSave()
    } catch {
      // Die Meldung zeigt die Maske (onError).
      return null
    }
  }

  const onSave = () => {
    void saveNow()
  }

  /** Für «Drucken» (Paket R4): gedruckt wird der gespeicherte Stand. */
  const saveUnsaved = async () => (await saveNow()) !== null

  const onFinalize = async () => {
    if (source === undefined || !editable || busy) {
      return
    }
    if (!window.confirm('Rechnung Nr. wird vergeben, danach ist sie nicht mehr änderbar. Fortfahren?')) {
      return
    }
    // 5.5: Ungespeicherte Änderungen werden zuerst gespeichert (IM:1239-1249).
    const target = isDirty ? await saveNow() : source
    if (target === null || target.id === null) {
      return
    }
    finalizeMutation.mutate({ id: target.id, version: target === source ? working.version : target.version })
  }

  const onDelete = () => {
    if (!canDelete || invoiceId === null || source === undefined) {
      return
    }
    if (window.confirm('Soll der Rechnungsentwurf gelöscht werden? Seine Auftragspositionen werden wieder fakturierbar.')) {
      clearMessages()
      removeMutation.mutate({ id: invoiceId, version: working.version })
    }
  }

  /** Lädt den aktuellen Stand und verwirft alle Eingaben. */
  const reload = () => {
    clearMessages()
    if (selection.kind === 'invoice') {
      void invoiceQuery.refetch().then((result) => {
        if (result.data !== undefined) {
          working.restart(selection.id, result.data)
        }
      })
    } else {
      working.discard()
    }
    void capabilitiesQuery.refetch()
  }

  const onRefresh = () => {
    if (isDirty && !confirmDiscard()) {
      return
    }
    reload()
  }

  // ---- Tastatur, Rahmen -------------------------------------------------------------------------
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
      } else if (event.key === 'F3' && !event.ctrlKey && !event.altKey && !event.metaKey) {
        event.preventDefault()
        setDialog((current) => (current === 'none' ? 'search' : current))
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active])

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

  // ---- Beschriftungen -------------------------------------------------------------------------
  const homeCurrency = currencies.find((currency) => currency.id === session?.currencyId) ?? currencies.find((currency) => currency.isBaseCurrency)
  const homeCode = source?.names.baseCurrencyIsoCode || homeCurrency?.isoCode || 'CHF'
  const foreignCode = calc.currencyIsoCode || source?.names.currencyIsoCode || 'FW'
  const showForeign = calc.isForeignCurrency
  const viewForeign = foreignView && showForeign
  const lines = draft.lines
  const checkedLineCount = lines.filter((entry) => entry.checked).length
  const selectedLine = lines.find((entry) => entry.key === selectedLineKey) ?? lines[0]
  const lineIndex = selectedLine === undefined ? -1 : lines.indexOf(selectedLine)
  const vatDate = draft.header.valueDate ?? draft.header.periodEndDate ?? (source?.invoiceDate || todayIso())
  const department = departments.find((entry) => entry.id === draft.header.departmentId)

  const title =
    source === undefined ? (selection.kind === 'invoice' && !missing ? 'Lädt …' : 'Rechnung')
    : isProposal ? `${kindLabel(kinds, draft.header.kind)} (Vorschlag, nicht gespeichert)`
    : `${kindLabel(kinds, source.header.kind)} ${source.number ?? '(Entwurf)'}${draft.header.customerName !== '' ? ` · ${draft.header.customerName}` : ''}`

  const fieldError = (key: string): string | undefined => fieldErrors[key] ?? serverFieldError(error, key)

  // Eine Meldung im Reiter «Allgemein» zeigt den Reiter.
  const generalError = Object.keys(fieldErrors).length > 0
  useEffect(() => {
    if (generalError) {
      setTab('general')
    }
  }, [generalError])

  const lockReasons =
    source === undefined || !locked ? []
    : source.locks.length > 0 ? source.locks.map((lock) => lock.message || lock.code)
    : source.isLegacy && source.status >= invoiceStatus.legacyClosed ? ['Die Rechnung stammt aus dem Altsystem und ist nicht änderbar.']
    : source.status >= invoiceStatus.final ? ['Die Rechnung ist definitiv (Status 45) und nicht mehr änderbar. Korrigiert wird mit «Neue Kopie anlegen» (Gutschrift).']
    : source.status >= invoiceStatus.legacyClosed ? ['Die Rechnung ist abgeschlossen (Status 40) und nicht mehr änderbar.']
    : ['Die Rechnung ist nicht änderbar.']

  // Blättern durch die Treffer der letzten Suche.
  const hitTotal = hits?.total ?? 0
  const canBrowse = hits !== null && hitTotal > 0 && !browsing
  const positionText = hits === null ? '– von –' : `${position === null ? '–' : position + 1} von ${hitTotal}`

  /** «Finde Nächstes» in den Positionen. */
  const findNextLine = () => {
    const term = lineSearch.trim().toLowerCase()
    if (term === '' || lines.length === 0) {
      return
    }
    for (let step = 1; step <= lines.length; step += 1) {
      const entry = lines[(Math.max(lineIndex, -1) + step) % lines.length]
      if (entry !== undefined && `${entry.line.itemNumber} ${entry.line.itemName} ${entry.line.orderNumber}`.toLowerCase().includes(term)) {
        setSelectedLineKey(entry.key)
        return
      }
    }
  }

  const lineContext: LineContext = {
    orderId: selectedLine?.line.orderId ?? null,
    orderNumber: selectedLine?.line.orderNumber ?? 0,
    orderReference: selectedLine?.line.orderReference ?? '',
    orderTaskId: selectedLine?.line.orderTaskId ?? null,
    documentNumber: selectedLine?.line.documentNumber ?? 0,
    serviceDate: selectedLine?.line.serviceDate ?? null,
  }

  const navigator = (
    <div role="group" aria-label="Blättern durch die Treffer der letzten Suche" className="ml-auto flex shrink-0 items-center gap-x-1">
      <Button variant="ghost" size="sm" onClick={() => void goToHit(0)} disabled={!canBrowse || busy || position === 0} title="Erster Treffer der letzten Suche">
        Erster
      </Button>
      <Button
        variant="ghost"
        size="sm"
        icon="chevronLeft"
        aria-label="Voriger Treffer"
        title="Voriger Treffer"
        onClick={() => position !== null && void goToHit(position - 1)}
        disabled={!canBrowse || busy || position === null || position <= 0}
      />
      <span aria-live="polite" className="px-1 text-xs whitespace-nowrap text-ink-muted tabular-nums" title="Stelle in den Treffern der letzten Suche">
        {browsing ? 'Lädt …' : positionText}
      </span>
      <Button
        variant="ghost"
        size="sm"
        icon="chevronRight"
        aria-label="Nächster Treffer"
        title="Nächster Treffer"
        onClick={() => position !== null && void goToHit(position + 1)}
        disabled={!canBrowse || busy || position === null || position >= hitTotal - 1}
      />
      <Button variant="ghost" size="sm" onClick={() => void goToHit('last')} disabled={!canBrowse || busy || position === hitTotal - 1} title="Letzter Treffer der letzten Suche">
        Letzter
      </Button>
    </div>
  )

  if (!canView) {
    return (
      <Screen>
        <Toolbar>
          <ScreenTitle>Rechnung</ScreenTitle>
        </Toolbar>
        <Banner tone="neutral" role="status">
          <p className="font-medium">Sie haben kein Recht, Rechnungen zu lesen.</p>
        </Banner>
      </Screen>
    )
  }

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Rechnung</ScreenTitle>
        <ToolbarButton icon="plus" onClick={onNew} disabled={busy || !canEdit || !serverUp} title="Neue Rechnung ohne Auftrag">
          {proposal.isPending && dialog === 'none' ? 'Lädt …' : 'Neu'}
        </ToolbarButton>
        <ToolbarButton
          icon="copy"
          onClick={onCopy}
          disabled={busy || !canEdit || !canCredit || !serverUp}
          title={canCredit ? 'Gutschrift aus dieser Rechnung (wird erst mit «Speichern» gespeichert)' : 'Eine Gutschrift entsteht nur aus einer definitiven Rechnung mit Nummer.'}
        >
          Neue Kopie anlegen
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="save" primary onClick={onSave} disabled={!canSave} title="Speichern (Ctrl+S)">
          {saveMutation.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarSeparator />
        <InvoicePrintAction
          invoiceId={invoiceId}
          status={source === undefined || isProposal ? null : source.status}
          hasUnsavedChanges={working.isDirty}
          saveUnsaved={saveUnsaved}
          disabled={busy || !serverUp}
          onPrinted={() => void invoiceQuery.refetch()}
        />
        <InvoiceMailAction invoiceId={invoiceId} status={source === undefined || isProposal ? null : source.status} canEdit={canEdit} disabled={busy || !serverUp} onSent={() => void invoiceQuery.refetch()} />
        <ToolbarSeparator />
        <ToolbarButton icon="search" onClick={() => setDialog('search')} disabled={!serverUp} title="Suchen (F3)">
          Suchen
        </ToolbarButton>
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || invoiceQuery.isFetching || source === undefined}>
          {invoiceQuery.isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="trash" danger onClick={onDelete} disabled={!canDelete} title={canDelete ? 'Rechnungsentwurf löschen' : 'Gelöscht wird nur ein Entwurf (Status 35).'}>
          {removeMutation.isPending ? 'Löscht …' : 'Löschen'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {canEdit && locked && <ToolbarStatus icon="lock">Gesperrt</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      <InvoiceQuickSearch base={quickBase} onPick={openHit} trailing={navigator} />

      {!capabilitiesQuery.isLoading && !serverUp && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => void capabilitiesQuery.refetch()}>Erneut prüfen</BannerAction>}>
          <p className="font-medium">Der Server der Rechnung ist noch nicht verfügbar.</p>
          <p className="text-xs">Suchen, Erfassen und Speichern stehen bereit, sobald das Modul «Rechnung» angeschlossen ist.</p>
        </Banner>
      )}

      {(error ?? (invoiceQuery.error && !missing ? invoiceFailure(invoiceQuery.error) : null)) && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(error ?? invoiceFailure(invoiceQuery.error)).message}</p>
          {error && error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {error?.isConflict && !working.outdated && selection.kind === 'invoice' && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
        </Banner>
      )}

      {working.outdated && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Die Rechnung wurde inzwischen geändert.</p>
          <p className="text-xs">Die eigenen Eingaben beruhen auf dem früheren Stand und sind nicht überschrieben worden.</p>
          <BannerAction onClick={reload} disabled={busy}>
            Aktuellen Stand laden (Eingaben verwerfen)
          </BannerAction>
        </Banner>
      )}

      {missing && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => show({ kind: 'none' })}>Schliessen</BannerAction>}>
          <p className="font-medium">Die gewählte Rechnung ist nicht mehr vorhanden.</p>
        </Banner>
      )}

      {lockReasons.length > 0 && (
        <Banner tone="neutral" role="status">
          {lockReasons.map((reason) => (
            <p key={reason} className="font-medium">
              {reason}
            </p>
          ))}
        </Banner>
      )}

      {calcError !== null && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => {
          failedSignature.current = null
          setCalcError(null)
          setCalcTick((tick) => tick + 1)
        }}>Erneut rechnen</BannerAction>}>
          <p className="font-medium">Die Beträge konnten nicht gerechnet werden: {calcError.message}</p>
        </Banner>
      )}

      {calc.warnings.length > 0 && !locked && (
        <Banner tone="warning" role="status">
          <ul className="list-inside list-disc text-xs">
            {calc.warnings.map((warning) => (
              <li key={warning}>{warning}</li>
            ))}
          </ul>
        </Banner>
      )}

      {notice !== null && (
        <Banner tone={notice.tone} role="status" action={<BannerAction onClick={() => setNotice(null)}>Schliessen</BannerAction>}>
          {notice.lines.map((line) => (
            <p key={line}>{line}</p>
          ))}
        </Banner>
      )}

      {source === undefined ? (
        <MainPane padded>
          {(selection.kind === 'invoice' && invoiceQuery.isLoading) || proposal.isPending ? (
            <p className="text-sm text-ink-subtle">Lädt …</p>
          ) : (
            <div className="flex flex-col items-start gap-3">
              <p className="text-sm text-ink-muted">Keine Rechnung geladen. Eine Rechnung suchen (F3) oder eine neue anlegen; eine Rechnung zu einem Auftrag entsteht im Dossier mit «Neue Rechnung».</p>
              <div className="flex gap-2">
                <Button icon="search" onClick={() => setDialog('search')} disabled={!serverUp}>
                  Suchen
                </Button>
                <Button icon="plus" onClick={onNew} disabled={busy || !canEdit || !serverUp}>
                  Neu
                </Button>
              </div>
            </div>
          )}
        </MainPane>
      ) : (
        <Split>
          {/* Links fest 320 px wie im Original: «Betrag» oben (`gbxAmount`, dock top, dockt zuerst), «Auftrag»
              füllt den Rest darunter und rollt (`gbxOrder`, dock fill). */}
          <SidePane className="w-80">
            <InvoiceTotalsPanel
              totals={calc.totals}
              homeCode={homeCode}
              foreignCode={foreignCode}
              showForeign={showForeign}
              advanceAmount={draft.header.advanceAmount}
              advanceAmountForeign={draft.header.advanceAmountForeign}
              advanceFromInvoices={draft.advances.length > 0}
              disabled={formDisabled}
              calculating={calculating}
              onAdvanceChange={changeAdvance}
              onOpenAdvances={() => setDialog('advance')}
              advancesAvailable={draft.header.dossierId !== null && draft.header.customerId !== null}
            />
            <InvoiceTaskList
              tasks={draft.tasks}
              disabled={formDisabled || tasksLoading}
              loading={tasksLoading}
              emptyText={
                !capabilities.orders ? 'Der Auftrag ist nicht angeschlossen: nur Rechnungen ohne Auftrag.'
                : draft.header.dossierId === null ? 'Ohne Dossier keine Etappen.'
                : 'Keine fakturierbaren Etappen.'
              }
              pendingTaskIds={pendingTasks}
              onToggle={(task, checked) => void toggleTask(task.taskId, checked)}
              onDateChange={(task, date) => changeTaskDate(task.taskId, date)}
              onOpenOrder={openOrder}
            />
          </SidePane>

          <MainPane as="section" aria-label="Rechnung">
            <TabBar title={title}>
              <TabButton current={tab} tab="general" onSelect={setTab}>
                Allgemein
              </TabButton>
              <TabButton current={tab} tab="details" onSelect={setTab}>
                {/* Wie im Original die Zahl der angekreuzten Positionen (Trigger `tbpDetails.ContentIndicatorText`, XI:518-522). */}
                {checkedLineCount > 0 ? `Details (${checkedLineCount})` : 'Details'}
              </TabButton>
              <TabButton current={tab} tab="texts" onSelect={setTab}>
                Kopf-/Fussbereich
              </TabButton>
            </TabBar>

            {tab === 'general' && (
              <ScrollArea className="px-4 py-3">
                {/* «Rechnung» und «Debitor» nebeneinander ab 1200 px Inhaltsbreite, sonst untereinander (8.7). */}
                <div className="@container">
                  <div className="grid max-w-3xl gap-x-8 gap-y-6 @[1200px]:max-w-none @[1200px]:grid-cols-2">
                    <InvoiceHeaderForm
                      invoice={source}
                      draft={draft.header}
                      onChange={changeHeader}
                      disabled={formDisabled}
                      exchangeRate={calc.exchangeRate}
                      isInternalCustomer={calc.isInternalCustomer}
                      fieldError={fieldError}
                      onOpenDossier={openDossier}
                      finalize={{
                        checked: source.status >= invoiceStatus.final,
                        disabled: !editable,
                        title: editable ? 'Vergibt die Nummer und schliesst die Rechnung ab; danach ist sie nicht mehr änderbar.' : undefined,
                        busy: finalizeMutation.isPending,
                        onFinalize: () => void onFinalize(),
                      }}
                    />
                    <InvoiceDebtorBox draft={draft.header} disabled={formDisabled} onChange={changeHeader} fieldError={fieldError} onOpenCustomer={openCustomer} />
                  </div>
                </div>
              </ScrollArea>
            )}

            {tab === 'details' && (
              <>
                {/* Leiste der Positionen wie im Original (`InvoiceDetailStrip`, XI:1365-1380): Hinzufügen,
                    Fremdwährung (Kästchen wie in Offerte und Auftrag), Zum Ersten/Vorherigen, Stelle, Zum
                    Nächsten/Letzten, Suchfeld mit «Finde Nächstes». */}
                <Bar className="flex-wrap" role="toolbar" aria-label="Positionen">
                  <Button size="sm" icon="plus" onClick={() => setDialog('line')} disabled={formDisabled} title="Neue Rechnungsposition erstellen">
                    Hinzufügen
                  </Button>
                  <ToolbarSeparator />
                  <Checkbox
                    label="Fremdwährung"
                    checked={viewForeign}
                    disabled={!showForeign}
                    title={showForeign ? `Preise und Beträge in ${foreignCode} zeigen` : 'Nur bei einer Rechnung in Fremdwährung (R-47)'}
                    onChange={setForeignView}
                  />
                  <ToolbarSeparator />
                  <Button variant="ghost" size="sm" title="Zum Ersten" disabled={lineIndex <= 0} onClick={() => setSelectedLineKey(lines[0]?.key ?? null)}>
                    Erster
                  </Button>
                  <Button variant="ghost" size="sm" icon="chevronLeft" aria-label="Zum Vorherigen" title="Zum Vorherigen" disabled={lineIndex <= 0} onClick={() => setSelectedLineKey(lines[lineIndex - 1]?.key ?? null)} />
                  <span className="text-xs whitespace-nowrap text-ink-muted tabular-nums">{lines.length === 0 ? '0 von 0' : `${lineIndex + 1} von ${lines.length}`}</span>
                  <Button
                    variant="ghost"
                    size="sm"
                    icon="chevronRight"
                    aria-label="Zum Nächsten"
                    title="Zum Nächsten"
                    disabled={lineIndex < 0 || lineIndex >= lines.length - 1}
                    onClick={() => setSelectedLineKey(lines[lineIndex + 1]?.key ?? null)}
                  />
                  <Button variant="ghost" size="sm" title="Zum Letzten" disabled={lineIndex < 0 || lineIndex >= lines.length - 1} onClick={() => setSelectedLineKey(lines[lines.length - 1]?.key ?? null)}>
                    Letzter
                  </Button>
                  <ToolbarSeparator />
                  <Label htmlFor="invoice-line-find" srOnly>
                    Position finden
                  </Label>
                  <SearchInput
                    id="invoice-line-find"
                    type="text"
                    className="w-56"
                    placeholder="Finde Nächstes"
                    value={lineSearch}
                    onChange={(event) => setLineSearch(event.target.value)}
                    onKeyDown={(event) => {
                      if (event.key === 'Enter') {
                        event.preventDefault()
                        findNextLine()
                      }
                    }}
                  />
                  <Button size="sm" icon="search" aria-label="Finde Nächstes" title="Finde Nächstes" onClick={findNextLine} />
                </Bar>
                <TabBar>
                  <TabButton current={detailTab} tab="list" onSelect={setDetailTab}>
                    Liste
                  </TabButton>
                  <TabButton current={detailTab} tab="position" onSelect={setDetailTab}>
                    Position
                  </TabButton>
                </TabBar>
                {detailTab === 'list' ? (
                  <ScrollArea>
                    <InvoiceLinesTable
                      lines={lines}
                      calc={calc}
                      foreign={viewForeign}
                      vatDate={vatDate}
                      selectedKey={selectedLine?.key ?? null}
                      onSelect={setSelectedLineKey}
                      onOpenPosition={(key) => {
                        setSelectedLineKey(key)
                        setDetailTab('position')
                      }}
                      disabled={formDisabled}
                      onToggle={(key, checked) => changeLine(key, { checked })}
                      onToggleAll={(checked) => update((current) => ({ ...current, lines: current.lines.map((entry) => ({ ...entry, checked })) }))}
                      onNumberChange={changeLineNumber}
                      onLineChange={changeLineInput}
                      itemGroupTypes={itemGroupTypes}
                    />
                  </ScrollArea>
                ) : (
                  <ScrollArea className="px-4 py-3">
                    <InvoiceLineForm
                      entry={selectedLine}
                      calc={calc}
                      disabled={formDisabled}
                      vatDate={selectedLine?.line.serviceDate ?? vatDate}
                      itemGroupTypes={itemGroupTypes}
                      onChange={changeLineInput}
                      onOpenOrder={openOrder}
                    />
                  </ScrollArea>
                )}
              </>
            )}

            {tab === 'texts' && (
              <ScrollArea className="px-4 py-3">
                <InvoiceTextsTab
                  headerText={draft.header.headerText}
                  footerText={draft.header.footerText}
                  language={source.language}
                  departmentId={draft.header.departmentId}
                  disabled={formDisabled}
                  onChange={(patch) => changeHeader(patch)}
                  fieldError={fieldError}
                />
              </ScrollArea>
            )}
          </MainPane>
        </Split>
      )}

      {/* ---- Dialoge ---- */}
      {dialog === 'search' && (
        <InvoiceSearchDialog
          criteria={criteria}
          defaults={defaults}
          departments={departments}
          users={users}
          isAdministrator={isAdministrator}
          withOrders={capabilities.orders}
          onClose={() => setDialog('none')}
          onSearch={setCriteria}
          onOpen={openHit}
        />
      )}
      {dialog === 'new' && (
        <NewInvoiceDialog
          ownDepartmentId={ownDepartmentId}
          isAdministrator={isAdministrator}
          canEditValueDate={canEditValueDate}
          busy={proposal.isPending}
          error={error?.message ?? null}
          onClose={() => setDialog('none')}
          onCreate={onNewWithoutOrder}
        />
      )}
      {dialog === 'line' && source !== undefined && (
        <InvoiceLineDialog
          context={lineContext}
          vatCodeId={draft.header.vatCodeId}
          vatDate={vatDate}
          language={source.language}
          priceListId={customerQuery.data?.priceListId ?? null}
          fallbackPriceListId={department?.priceListId ?? null}
          exchangeRate={calc.exchangeRate}
          itemGroupTypes={itemGroupTypes}
          onClose={() => setDialog('none')}
          onAdd={addLine}
        />
      )}
      {dialog === 'advance' && draft.header.dossierId !== null && draft.header.customerId !== null && (
        <AdvanceDialog
          dossierId={draft.header.dossierId}
          customerId={draft.header.customerId}
          invoiceId={invoiceId}
          chosen={draft.advances}
          homeCode={homeCode}
          inForeignCurrency={showForeign}
          currencyId={draft.header.currencyId}
          foreignCode={foreignCode}
          exchangeRate={calc.exchangeRate}
          onClose={() => setDialog('none')}
          onApply={(advances, sum) => {
            // Nachzug N1: In Fremdwährung gilt das Akonto in der Rechnungswährung (R-51); den Abzug je
            // Akontorechnung rechnet der Server aus deren Rest.
            update((current) => ({
              ...current,
              advances,
              header: {
                ...current.header,
                advanceAmount: decimalText(sum.home),
                advanceAmountForeign: decimalText(sum.foreign),
                isAdvanceInForeignCurrency: showForeign,
              },
            }))
            setDialog('none')
          }}
        />
      )}
    </Screen>
  )
}

/** Leeres Ergebnis einer neuen Position, bis der Server rechnet. */
const emptyResult = {
  sequence: 0,
  ledgerAccountName: '',
  vatRatePercent: null,
  vatKey: '',
  isAdvance: false,
  effectiveDiscountPercent: 0,
  home: { net: 0, discount: 0, vat: 0, gross: 0 },
  foreign: { net: 0, discount: 0, vat: 0, gross: 0 },
}
