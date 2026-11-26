import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type { OpenScreenResult, ScreenProps } from '../../../app/screenProps'
import { useScreenRequest } from '../../../app/useScreenRequest'
import {
  Banner,
  BannerAction,
  Button,
  ListMessage,
  MainPane,
  Screen,
  ScreenTitle,
  ScrollArea,
  SectionTitle,
  TabBar,
  TabButton,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  ToolbarStatus,
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import { customerApi, customerOptionQueryKey } from '../../customer/customers/customerApi'
import { type DepartmentOption, departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { type UserOption, userOptionsQueryKey, usersApi } from '../../systemadmin/users/usersApi'
import { DossierChecklistDialog, DossierChecklistPanel } from './checklist/DossierChecklistPanel'
import { type DossierStepRow, dossierAllStepsQueryKey, stepActions, useDossierSteps } from './checklist/dossierStepApi'
import { ClosingDialog, loadQuotationChoice, QuotationSelectDialog, ResponsibilityDialog } from './DossierDialogs'
import {
  checkDossierDraft,
  type DossierDraft,
  type DossierFieldErrors,
  DossierHeaderForm,
  type DossierHeaderFormProps,
  dossierInputIds,
  emptyDossierDraft,
} from './DossierHeaderForm'
import { DossierQuickSearch } from './DossierQuickSearch'
import {
  defaultDossierCriteria,
  type DossierCriteria,
  type DossierHit,
  dossierHitsQuery,
  DossierSearchDialog,
  dossierSearchParamsOf,
  withQuickText,
} from './DossierSearchDialog'
import {
  type DossierCreateInput,
  dossierApi,
  dossierCapabilitiesQueryKey,
  dossierDetailQueryKey,
  type DossierListItem,
  dossierListQueryKey,
  dossierPageSize,
  dossierPermissions,
  formatDossierNumber,
  formatIsoDate,
  isNotFound,
  noCapabilities,
} from './dossierApi'
import { DossierInvoiceBar } from './invoices/DossierInvoiceBar'
import { DossierOrderChecklistArea, DossierOrdersArea } from './orders/DossierOrdersPanel'

// Maske «Dossier» (Original: Context «Project», `xsProjectManager`; Entwurf
// docs/geschaeft/dossier-entwurf.md, Paket 5). Wie im Original eine ganzseitige Maske für EIN
// Dossier, ohne Liste: Ein Dossier findet man über die Suchzeile (die Treffer klappen unter dem Feld
// auf) oder über «Suchen» (F3; Dialog mit Kriterien und Trefferliste) – der Server sucht und
// blättert, es werden nie alle Dossiers geladen – und blättert dann in der Werkzeugleiste durch die
// Treffer der letzten Suche. Darunter die Reiter «Dossier» und «Dokumente»; der Reiter «Dossier» hat
// zwei Spalten, die je für sich rollen: links Kopf, Leiste «Rechnung», Dossier-Checkliste und
// «Aufträge», rechts die Auftrags-Checkliste des gewählten Auftrags. Ein neues Dossier ist ein
// Entwurf im Browser, bis «Dossier aktivieren» es anlegt; danach ist der Kopf gesperrt (R-07).

type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'dossier'; id: string }

/** Die Treffer der letzten Suche, aus der ein Dossier geöffnet wurde: Durch sie blättert die Werkzeugleiste. */
interface HitSet {
  criteria: DossierCriteria
  /** Anzahl aller Treffer, wie der Server sie zuletzt gemeldet hat. */
  total: number
}

type Tab = 'dossier' | 'documents'

type DialogKind = 'none' | 'search' | 'responsibility' | 'closing' | 'checklist' | 'quotation'

/** Entwurf eines neuen Dossiers: womit er gefüllt wurde und was der Benutzer daraus gemacht hat. */
interface NewDossier {
  original: DossierDraft
  draft: DossierDraft
}

const noDepartments: DepartmentOption[] = []
const noUsers: UserOption[] = []
const noFieldErrors: DossierFieldErrors = {}

/** Auch gelöschte Bereiche, damit bestehende Dossiers beschriftet bleiben (derselbe Schlüssel wie in der Maske «Kunde»). */
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', 'includeDeleted'] as const

/** Feldnamen der API, deren Meldungen beim Feld stehen. */
const draftFields = ['DepartmentId', 'BranchId', 'CustomerId', 'Name1', 'Name2', 'Name3', 'OrderDate', 'ResponsibleUserId', 'ConsultantUserId', 'SalesUserId', 'QuotationId']

/** Masken, die eine Schritt-Aktion öffnet (Vertrag 2.8). */
const actionTargets: Partial<Record<DossierStepRow['action'], { screenKey: string; name: string }>> = {
  [stepActions.openDossier]: { screenKey: 'Project', name: 'Dossier' },
  [stepActions.openQuotation]: { screenKey: 'Quotation', name: 'Offerte' },
  [stepActions.openOrder]: { screenKey: 'Order', name: 'Auftrag' },
  [stepActions.openInvoice]: { screenKey: 'Invoice', name: 'Rechnung' },
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const inputOf = (draft: DossierDraft): DossierCreateInput => ({
  departmentId: draft.departmentId,
  branchId: draft.branchId,
  customerId: draft.customerId,
  name1: draft.name1.trim(),
  name2: draft.name2.trim() === '' ? null : draft.name2.trim(),
  name3: draft.name3.trim() === '' ? null : draft.name3.trim(),
  orderDate: draft.orderDate,
  responsibleUserId: draft.responsibleUserId,
  consultantUserId: draft.consultantUserId,
  salesUserId: draft.salesUserId,
  quotationId: draft.quotationId === '' ? null : draft.quotationId,
})

const hasChanges = (entry: NewDossier): boolean => JSON.stringify(entry.draft) !== JSON.stringify(entry.original)

export function DossiersPage({ active, onDirtyChange, request, openScreen }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar; die API prüft dieselben Rechte noch einmal.
  const { hasPermission, session } = useAuth()
  const canEdit = hasPermission(dossierPermissions.edit)
  const isAdministrator = hasPermission(dossierPermissions.administrator)
  const ownDepartmentId = session?.department?.id ?? ''

  // ---- Was die angeschlossenen Module können ----------------------------------
  const capabilitiesQuery = useQuery({ queryKey: dossierCapabilitiesQueryKey, queryFn: dossierApi.capabilities, staleTime: 5 * 60_000 })
  const capabilities = capabilitiesQuery.data ?? noCapabilities

  // ---- Auswahllisten ----------------------------------------------------------
  const departmentQuery = useQuery({ queryKey: departmentOptionsQueryKey, queryFn: () => departmentsApi.options({ includeDeleted: true }) })
  // Alle Benutzer, auch gesperrte und gelöschte: Sie beschriften bestehende Dossiers; zur Wahl stehen nur die übrigen.
  const userQuery = useQuery({ queryKey: userOptionsQueryKey(true, true), queryFn: () => usersApi.options(true, true) })
  const departments = departmentQuery.data ?? noDepartments
  const users = userQuery.data ?? noUsers
  const optionsError = departmentQuery.error ?? userQuery.error

  // ---- Suche ----------------------------------------------------------------------
  // Die Maske führt keine Liste: Gesucht wird erst, wenn der Benutzer sucht (Suchzeile oder Dialog).
  // `criteria` sind die Kriterien der letzten Suche; die Vorgabe sind wie bisher die eröffneten,
  // aktiven Dossiers des eigenen Bereichs.
  const defaults = useMemo(() => defaultDossierCriteria(ownDepartmentId), [ownDepartmentId])
  const [criteria, setCriteria] = useState<DossierCriteria>(defaults)
  const [quickText, setQuickText] = useState('')
  // Durch diese Treffer blättert die Werkzeugleiste; `position` ist die Stelle des gezeigten Dossiers
  // darin (ab 0) oder `null`, wenn es nicht aus diesen Treffern geöffnet wurde.
  const [hits, setHits] = useState<HitSet | null>(null)
  const [position, setPosition] = useState<number | null>(null)
  const [browsing, setBrowsing] = useState(false)

  const applyCriteria = (next: DossierCriteria) => {
    setCriteria(next)
    // Die Suchzeile zeigt, was davon sie selbst setzen kann.
    setQuickText(next.quickText)
  }

  /** Suchzeile: eine Zahl sucht die Dossier-Nr., ein Text die Bezeichnung; die übrigen Kriterien bleiben. */
  const applyQuick = (text: string) => setCriteria((current) => withQuickText(current, text))

  // ---- Auswahl --------------------------------------------------------------------
  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  // Der in der Liste «Aufträge» gewählte Auftrag; er gilt nur für das Dossier, in dem er gewählt wurde.
  const [orderChoice, setOrderChoice] = useState<{ dossierId: string; key: string } | null>(null)
  const [newDossier, setNewDossier] = useState<NewDossier | null>(null)
  const [tab, setTab] = useState<Tab>('dossier')
  const [dialog, setDialog] = useState<DialogKind>('none')
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<DossierFieldErrors>(noFieldErrors)
  const [notice, setNotice] = useState<string | null>(null)

  const selectedId = selection.kind === 'dossier' ? selection.id : ''
  const detail = useQuery({
    queryKey: dossierDetailQueryKey(selectedId),
    queryFn: () => dossierApi.get(selectedId),
    enabled: selectedId !== '',
  })
  const dossier = selectedId !== '' && detail.data?.id === selectedId ? detail.data : undefined
  const missing = selection.kind === 'dossier' && isNotFound(detail.error)

  const draft = selection.kind === 'new' ? (newDossier?.draft ?? null) : null
  const isDirty = selection.kind === 'new' && newDossier !== null && hasChanges(newDossier)

  // Kunde des Dossiers bzw. des Entwurfs: für «gesperrt» am Feld (Kundenampel, 2.4).
  const shownCustomerId = draft?.customerId ?? dossier?.customerId ?? ''
  const customerQuery = useQuery({
    queryKey: customerOptionQueryKey(shownCustomerId),
    queryFn: () => customerApi.option(shownCustomerId),
    enabled: shownCustomerId !== '',
  })
  const customer = shownCustomerId !== '' && customerQuery.data?.id === shownCustomerId ? customerQuery.data : undefined

  // Name der Dossier-Checkliste für den Kopf; dieselbe Abfrage wie die Checkliste darunter.
  const dossierSteps = useDossierSteps(dossier?.id ?? null, null)
  const checklistName =
    dossier === undefined || dossier.checklistId === null ? ''
    : dossierSteps.data !== undefined ? (dossierSteps.data.isChecklistDeleted ? `${dossierSteps.data.checklistName} (gelöscht)` : dossierSteps.data.checklistName)
    : dossierSteps.isError ? '(Checkliste nicht geladen)'
    : 'Lädt …'

  const confirmDiscard = useCallback(
    () => !isDirty || window.confirm('Das neue Dossier ist noch nicht aktiviert. Eingaben verwerfen?'),
    [isDirty],
  )

  /** Wechselt die Auswahl ohne Rückfrage; `at` ist die Stelle des Dossiers in den Treffern der letzten Suche. */
  const show = useCallback((next: Selection, at: number | null = null) => {
    setError(null)
    setFieldErrors(noFieldErrors)
    setNotice(null)
    setDialog('none')
    setNewDossier(null)
    setSelection(next)
    setPosition(at)
  }, [])

  const select = useCallback(
    (next: Selection, at: number | null = null): boolean => {
      if (!confirmDiscard()) {
        return false
      }
      show(next, at)
      return true
    },
    [confirmDiscard, show],
  )

  /** Ein Treffer der Suchzeile oder des Suchdialogs: Dossier laden; durch seine Suche blättert danach die Werkzeugleiste. */
  const openHit = (hit: DossierHit): boolean => {
    if (!select({ kind: 'dossier', id: hit.id }, hit.index)) {
      return false
    }
    setHits({ criteria: hit.criteria, total: hit.total })
    return true
  }

  /**
   * Blättern durch die Treffer der letzten Suche, über die Seiten hinweg: lädt die Seite, auf der der
   * Treffer steht (aus dem Zwischenspeicher, wenn sie dort noch frisch liegt), und zeigt ihn. Die
   * Trefferzahl kann sich seit der Suche geändert haben; dann gilt die neue, und es wird einmal nachgefasst.
   */
  const goToHit = async (target: number | 'last') => {
    if (hits === null || browsing || !confirmDiscard()) {
      return
    }
    setBrowsing(true)
    try {
      let known = Math.max(1, hits.total)
      let total = known
      let index = 0
      let found: DossierListItem | undefined
      for (let attempt = 0; attempt < 2 && found === undefined; attempt += 1) {
        index = target === 'last' ? known - 1 : Math.min(Math.max(0, target), known - 1)
        const pageNumber = Math.floor(index / dossierPageSize) + 1
        const result = await queryClient.fetchQuery({
          ...dossierHitsQuery(dossierSearchParamsOf(hits.criteria, pageNumber, capabilities)),
          staleTime: 30_000,
        })
        total = result.totalCount
        if (total <= 0) {
          break
        }
        const candidate = result.items[index - (pageNumber - 1) * dossierPageSize]
        // «Letzter» meint den letzten von heute: Hat sich die Trefferzahl geändert, noch einmal mit der neuen.
        if (candidate !== undefined && (target !== 'last' || total === known || attempt > 0)) {
          found = candidate
        }
        known = total
      }
      setHits({ criteria: hits.criteria, total: Math.max(0, total) })
      if (found === undefined) {
        setPosition(null)
        setNotice(total <= 0 ? 'Die letzte Suche hat keine Treffer mehr.' : 'Die Treffer der letzten Suche haben sich geändert. Bitte erneut suchen.')
        return
      }
      show({ kind: 'dossier', id: found.id }, index)
    } catch (failure) {
      setError(toApiError(failure))
    } finally {
      setBrowsing(false)
    }
  }

  /** «Neu»: leerer Entwurf im Bereich des Benutzers (R-02), wahlweise mit Vorgaben (Kunde). */
  const startNew = (prefill: Partial<DossierDraft> = {}): boolean => {
    if (!canEdit) {
      setNotice('Sie dürfen keine Dossiers anlegen.')
      return false
    }
    if (!select({ kind: 'new' })) {
      return false
    }
    const initial = { ...emptyDossierDraft(ownDepartmentId), ...prefill }
    setNewDossier({ original: initial, draft: initial })
    setTab('dossier')
    return true
  }

  /** Neues Dossier zu einem Kunden (Adress-Cockpit, Vertrag 2.8): Name und Nummer kommen nach. */
  const startNewForCustomer = (customerId: string) => {
    if (!startNew({ customerId })) {
      return
    }
    void queryClient
      .fetchQuery({ queryKey: customerOptionQueryKey(customerId), queryFn: () => customerApi.option(customerId) })
      .then((option) => {
        const patch = { customerName: option.name, customerNumber: option.number }
        setNewDossier((current) =>
          current === null || current.draft.customerId !== customerId
            ? current
            : { original: { ...current.original, ...patch }, draft: { ...current.draft, ...patch } },
        )
      })
      .catch((failure: unknown) => setError(toApiError(failure)))
  }

  // `startNew` im Stand der letzten Anzeige: «Dossier anlegen» aus der Offerte ruft es erst, wenn der
  // Vorschlag geladen ist, und muss dann den aktuellen Entwurf kennen (Rückfrage vor dem Verwerfen).
  const startNewRef = useRef(startNew)
  useEffect(() => {
    startNewRef.current = startNew
  })

  /**
   * «Dossier anlegen» in der Maske «Offerte» (Vertrag 2.8): erst den Vorschlag der Offerte laden,
   * dann den Entwurf damit beginnen (R-05) – wie «Offerte wählen», nur ohne Dialog. Führt schon ein
   * anderes Dossier die Offerte, steht das als Hinweis da (Vertrag 2.9).
   */
  const startNewFromQuotation = async (quotationId: string) => {
    try {
      const known = await queryClient.fetchQuery({ queryKey: dossierCapabilitiesQueryKey, queryFn: dossierApi.capabilities, staleTime: 5 * 60_000 })
      if (!known.quotations) {
        if (startNewRef.current()) {
          setNotice('Die Übernahme aus der Offerte steht noch nicht zur Verfügung. Das neue Dossier ist ohne Offerte vorbereitet.')
        }
        return
      }
      const choice = await loadQuotationChoice(queryClient, quotationId)
      if (startNewRef.current(choice.patch)) {
        setNotice(choice.hint)
      }
    } catch (failure) {
      setError(toApiError(failure))
    }
  }

  // Anfragen anderer Masken (Vertrag 2.8): Dossier zeigen, neues Dossier, zu einem Kunden, aus einer Offerte.
  useScreenRequest(request, (next) => {
    const payload = next.payload ?? {}
    if (next.action === 'new') {
      startNew()
    } else if (next.action === 'newForCustomer') {
      if (typeof payload.customerId === 'string' && payload.customerId !== '') {
        startNewForCustomer(payload.customerId)
      } else {
        startNew()
      }
    } else if (next.action === 'newFromQuotation') {
      if (typeof payload.quotationId === 'string' && payload.quotationId !== '') {
        void startNewFromQuotation(payload.quotationId)
      } else {
        startNew()
      }
    } else if (next.action === undefined && next.recordId !== undefined && next.recordId !== '') {
      select({ kind: 'dossier', id: next.recordId })
    }
  })

  const invalidateDossier = (id: string) =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: dossierDetailQueryKey(id) }),
      queryClient.invalidateQueries({ queryKey: dossierListQueryKey }),
    ])

  // ---- Befehle -----------------------------------------------------------------------
  const activate = useMutation({
    mutationFn: (input: DossierCreateInput) => dossierApi.create(input),
    onSuccess: async (id) => {
      setError(null)
      setFieldErrors(noFieldErrors)
      setNewDossier(null)
      setSelection({ kind: 'dossier', id })
      // Das neue Dossier stammt nicht aus den Treffern der letzten Suche.
      setPosition(null)
      await queryClient.invalidateQueries({ queryKey: dossierListQueryKey })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const setActive = useMutation({
    mutationFn: (job: { id: string; version: number; value: boolean }) => dossierApi.setActive(job.id, job.version, job.value),
    onSuccess: async (_result, job) => {
      setError(null)
      await invalidateDossier(job.id)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = activate.isPending || setActive.isPending

  const onActivate = () => {
    if (newDossier === null || !canEdit || busy) {
      return
    }
    const errors = checkDossierDraft(newDossier.draft)
    if (errors.DepartmentId !== undefined && !isAdministrator) {
      errors.DepartmentId = 'Ihnen ist kein Bereich zugeordnet; nur der Administrator wählt den Bereich.'
    }
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      const inputId = dossierInputIds[firstInvalid]
      if (inputId !== undefined) {
        document.getElementById(inputId)?.focus()
      }
      return
    }
    activate.mutate(inputOf(newDossier.draft))
  }

  const onSetActive = (value: boolean) => {
    if (dossier === undefined || busy) {
      return
    }
    if (!value && !window.confirm('Soll das Dossier inaktiv gesetzt werden? Danach sind Aufträge und Rechnungen des Dossiers gesperrt.')) {
      return
    }
    setActive.mutate({ id: dossier.id, version: dossier.version, value })
  }

  const changeDraft = (patch: Partial<DossierDraft>) => {
    setNewDossier((current) => (current === null ? current : { ...current, draft: { ...current.draft, ...patch } }))
    // Die eigene Meldung zu einem geänderten Feld gilt für die alte Eingabe.
    const touched = Object.keys(patch).map((key) => key.charAt(0).toUpperCase() + key.slice(1))
    if (touched.some((key) => fieldErrors[key] !== undefined)) {
      setFieldErrors((current) => {
        const next = { ...current }
        for (const key of touched) {
          delete next[key]
        }
        return next
      })
    }
  }

  /** Meldungen zu den Feldern: die eigene Prüfung vor der Meldung der API. */
  const headerErrors = useMemo((): DossierFieldErrors => {
    const merged: DossierFieldErrors = {}
    for (const detailEntry of error?.details ?? []) {
      const field = draftFields.find((name) => name.toLowerCase() === detailEntry.property?.toLowerCase())
      if (field !== undefined && merged[field] === undefined) {
        merged[field] = detailEntry.message
      }
    }
    return { ...merged, ...fieldErrors }
  }, [error, fieldErrors])

  /** Ergebnis von `openScreen` melden, wenn die Maske nicht aufging. */
  const reportOpen = (name: string, result: OpenScreenResult | undefined) => {
    if (result === 'opened') {
      return
    }
    setNotice(result === 'denied' ? `Sie haben keinen Zugriff auf die Maske «${name}».` : `Die Maske «${name}» folgt.`)
  }

  const runStepAction = (step: DossierStepRow) => {
    const target = actionTargets[step.action]
    if (target === undefined || step.referenceId === null) {
      return
    }
    if (target.screenKey === 'Project') {
      select({ kind: 'dossier', id: step.referenceId })
      return
    }
    reportOpen(target.name, openScreen?.(target.screenKey, { recordId: step.referenceId }))
  }

  const onNewCustomer = () => reportOpen('Kunde', openScreen?.('Customer', { action: 'new' }))

  // ---- Aktualisieren ------------------------------------------------------------------
  // Ein Entwurf besteht nur aus Eingaben im Browser; Aktualisieren lässt ihn stehen.
  const fetching = detail.isFetching
  const onRefresh = () => {
    setError(null)
    // Die Maske zeigt keine Liste; die nächste Suche und das nächste Blättern fragen den Server neu.
    void queryClient.invalidateQueries({ queryKey: dossierListQueryKey })
    if (selectedId !== '') {
      void detail.refetch()
      void queryClient.invalidateQueries({ queryKey: dossierAllStepsQueryKey(selectedId) })
    }
    void capabilitiesQuery.refetch()
    void departmentQuery.refetch()
    void userQuery.refetch()
  }

  // ---- Tastatur, Rahmen ---------------------------------------------------------------
  // F3 öffnet die Suche wie im Original – nur in der sichtbaren Maske.
  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'F3') {
        event.preventDefault()
        setDialog((current) => (current === 'none' ? 'search' : current))
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active])

  // Dem Rahmen melden, ob es einen nicht aktivierten Entwurf gibt: Er fragt damit vor dem Schliessen nach.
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

  // ---- Beschriftungen -----------------------------------------------------------------
  // Kopfzeile wie im Original: «Dossier» mit Nummer (mit Punkten) und Bezeichnung des geladenen Dossiers.
  const title =
    selection.kind === 'new' ? 'Neues Dossier'
    : dossier !== undefined ? `Dossier ${[formatDossierNumber(dossier.number), dossier.name1 || '(ohne Bezeichnung)'].filter((part) => part !== '').join(' · ')}`
    : selection.kind === 'dossier' && !missing ? 'Lädt …'
    : ''
  // Die API liefert zum Dossier das Erstellungsdatum; wer es angelegt und wer es zuletzt geändert hat, führt sie nicht.
  const createdText = dossier !== undefined && dossier.createdOn !== '' ? `erstellt am ${formatIsoDate(dossier.createdOn)}` : ''

  // Blättern durch die Treffer der letzten Suche.
  const hitTotal = hits?.total ?? 0
  const canBrowse = hits !== null && hitTotal > 0 && !browsing
  const positionText = hits === null ? '– von –' : `${position === null ? '–' : position + 1} von ${hitTotal}`
  const selectedOrderKey = dossier !== undefined && orderChoice?.dossierId === dossier.id ? orderChoice.key : null
  const invoiceTitle = capabilities.invoices ? undefined : 'Folgt mit der Maske «Rechnung»'
  const stepsReadOnly = !canEdit || dossier === undefined || !dossier.isActive
  // R-24: Die Auftragsleiste ist gesperrt bei inaktivem oder abgeschlossenem Dossier und bei gesperrtem Kunden.
  const ordersLocked = dossier === undefined || dossier.isLocked || customer?.isBlocked === true

  /** Kopf: Entwurf vor dem Aktivieren, danach das geladene Dossier. */
  const headerMode: DossierHeaderFormProps['mode'] | null =
    draft !== null ? { kind: 'new', draft, errors: headerErrors, onChange: changeDraft, onActivate, activating: activate.isPending }
    : dossier !== undefined ?
      {
        kind: 'dossier',
        dossier,
        checklistName,
        onChangeResponsibility: () => setDialog('responsibility'),
        onSetActive,
        onOpenClosing: () => setDialog('closing'),
        onOpenChecklist: () => setDialog('checklist'),
      }
    : null

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Dossier</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => startNew()} disabled={busy || !canEdit}>
          Neu
        </ToolbarButton>
        <ToolbarSeparator />
        {/* «Speichern» steht wie im Original in der Leiste, hat im Nachbau aber nichts zu tun: Ein Entwurf wird
            mit «Dossier aktivieren» angelegt (R-06), danach ist der Kopf gesperrt (R-07), und «Aktiv»,
            Zuständigkeit, Abschluss, Checkliste und Schritte speichern sofort. */}
        <ToolbarButton
          icon="save"
          primary
          disabled
          title="Ein neues Dossier wird mit «Dossier aktivieren» angelegt; alle späteren Änderungen speichert die Maske sofort."
        >
          Speichern
        </ToolbarButton>
        <ToolbarSeparator />
        {/* Blättern durch die Treffer der letzten Suche (Original: Navigator der Werkzeugleiste). Für «erster» und
            «letzter» gibt es kein Sinnbild; sie stehen als Text. */}
        <div role="group" aria-label="Blättern durch die Treffer der letzten Suche" className="flex items-center gap-x-1">
          <ToolbarButton onClick={() => void goToHit(0)} disabled={!canBrowse || busy || position === 0} title="Erster Treffer der letzten Suche">
            Erster
          </ToolbarButton>
          <ToolbarButton
            icon="chevronLeft"
            onClick={() => position !== null && void goToHit(position - 1)}
            disabled={!canBrowse || busy || position === null || position <= 0}
            title="Voriger Treffer"
          >
            <span className="sr-only">Voriger Treffer</span>
          </ToolbarButton>
          <span aria-live="polite" className="px-1 text-xs whitespace-nowrap text-ink-muted tabular-nums" title="Stelle in den Treffern der letzten Suche">
            {browsing ? 'Lädt …' : positionText}
          </span>
          <ToolbarButton
            icon="chevronRight"
            onClick={() => position !== null && void goToHit(position + 1)}
            disabled={!canBrowse || busy || position === null || position >= hitTotal - 1}
            title="Nächster Treffer"
          >
            <span className="sr-only">Nächster Treffer</span>
          </ToolbarButton>
          <ToolbarButton onClick={() => void goToHit('last')} disabled={!canBrowse || busy || position === hitTotal - 1} title="Letzter Treffer der letzten Suche">
            Letzter
          </ToolbarButton>
        </div>
        <ToolbarSeparator />
        <ToolbarButton icon="search" onClick={() => setDialog('search')} title="Suchen (F3)">
          Suchen
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || fetching}>
          {fetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      {/* Suchzeile über die ganze Breite: dasselbe Suchfeld und «Erweiterte Suche» wie bisher über der Liste;
          die Treffer klappen unter dem Feld auf. */}
      <DossierQuickSearch
        text={quickText}
        onTextChange={setQuickText}
        criteria={criteria}
        defaults={defaults}
        capabilities={capabilities}
        users={users}
        onSearch={applyQuick}
        onReset={() => setCriteria(withQuickText(defaults, quickText))}
        onPick={openHit}
        onAdvanced={() => setDialog('search')}
      />

      {error && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{error.message}</p>
          {error && error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((entry) => (
                <li key={`${entry.code}-${entry.property ?? ''}-${entry.message}`}>{entry.message}</li>
              ))}
            </ul>
          )}
          {error?.isConflict && dossier !== undefined && (
            <BannerAction
              onClick={() => {
                setError(null)
                void detail.refetch()
              }}
            >
              Aktuellen Stand laden
            </BannerAction>
          )}
        </Banner>
      )}

      {detail.error && !missing && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={() => void detail.refetch()}>Erneut laden</BannerAction>}>
          <p className="font-medium">Das Dossier konnte nicht geladen werden: {(detail.error as Error).message}</p>
        </Banner>
      )}

      {optionsError && (
        <Banner
          tone="warning"
          role="alert"
          action={
            <BannerAction
              onClick={() => {
                void departmentQuery.refetch()
                void userQuery.refetch()
              }}
            >
              Erneut laden
            </BannerAction>
          }
        >
          <p>
            <span className="font-medium">Eine Auswahlliste konnte nicht geladen werden.</span> Bereich, Sparte oder Benutzer sind unvollständig.
          </p>
        </Banner>
      )}

      {missing && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => select({ kind: 'none' })}>Schliessen</BannerAction>}>
          <p className="font-medium">Das gewählte Dossier ist nicht vorhanden.</p>
        </Banner>
      )}

      {notice !== null && (
        <Banner tone="info" role="status" action={<BannerAction onClick={() => setNotice(null)}>Schliessen</BannerAction>}>
          <p>{notice}</p>
        </Banner>
      )}

      {/* ---- Das Dossier ---- */}
      {headerMode === null ? (
        <MainPane as="section" aria-label="Dossier">
          {selection.kind === 'dossier' && dossier === undefined && !missing && !detail.error ? (
            <ListMessage loading>Lädt …</ListMessage>
          ) : (
            // Ohne geladenes Dossier: ruhiger leerer Zustand wie in der Maske «Offerte».
            <div className="flex flex-col items-start gap-3 px-4 py-3">
              <p className="text-sm text-ink-muted">Kein Dossier geladen. Ein Dossier suchen (F3) oder ein neues anlegen.</p>
              <div className="flex gap-2">
                <Button icon="search" onClick={() => setDialog('search')}>
                  Suchen
                </Button>
                <Button icon="plus" onClick={() => startNew()} disabled={busy || !canEdit}>
                  Neu
                </Button>
              </div>
            </div>
          )}
        </MainPane>
      ) : (
        <MainPane as="section" aria-label="Dossier">
          {/* Kopfzeile und Reiter in einer Zeile: links «Dossier» mit Nummer und Bezeichnung, rechts klein das Erstellungsdatum. */}
          <TabBar title={title}>
            <TabButton current={tab} tab="dossier" onSelect={setTab}>
              Dossier
            </TabButton>
            <TabButton current={tab} tab="documents" onSelect={setTab}>
              Dokumente
            </TabButton>
            {createdText !== '' && <span className="ml-auto pb-2 text-xs whitespace-nowrap text-ink-subtle">{createdText}</span>}
          </TabBar>

          {/* Reiter «Dossier» in der Anordnung des Originals: links (55 %) Kopf, Leiste «Rechnung», Dossier-Checkliste
              und «Aufträge», rechts (45 %) über die ganze Höhe die Auftrags-Checkliste. Jede Spalte rollt für sich.
              Unter 1100 px Breite des Inhalts stehen die Spalten untereinander und rollen gemeinsam. */}
          {tab === 'dossier' && (
            <div className="@container flex min-h-0 flex-1 flex-col">
              <div className="min-h-0 flex-1 overflow-auto @[1100px]:flex @[1100px]:overflow-hidden">
                <div className="min-w-0 border-line @[1100px]:w-[55%] @[1100px]:shrink-0 @[1100px]:overflow-auto @[1100px]:border-r">
                  <DossierHeaderForm
                    mode={headerMode}
                    departments={departments}
                    users={users}
                    customer={customer}
                    canEdit={canEdit}
                    isAdministrator={isAdministrator}
                    busy={busy}
                    capabilities={capabilities}
                    onNewCustomer={onNewCustomer}
                    onSelectQuotation={() => setDialog('quotation')}
                  />

                  {/* Leiste «Rechnung» (Original `ProjectStrip`; Paket R6, `invoices/DossierInvoiceBar`). */}
                  <DossierInvoiceBar
                    dossierReportsInvoices={capabilities.invoices}
                    unavailableTitle={invoiceTitle}
                    dossier={dossier}
                    selectedOrderKey={selectedOrderKey}
                    locked={ordersLocked}
                    onOpenInvoiceScreen={(invoiceRequest) => reportOpen('Rechnung', openScreen?.('Invoice', invoiceRequest))}
                  />

                  {dossier !== undefined ? (
                    <DossierChecklistPanel
                      dossierId={dossier.id}
                      dossierOrderId={null}
                      title="Dossier-Checkliste"
                      branchId={dossier.branchId}
                      // Ein inaktives Dossier ist nur lesbar; ein abgeschlossenes bleibt bearbeitbar (R-25).
                      readOnly={stepsReadOnly}
                      onRunAction={runStepAction}
                      onChanged={() => setError(null)}
                    />
                  ) : (
                    <section aria-label="Dossier-Checkliste">
                      <SectionTitle className="mb-1 px-4 pt-3">Dossier-Checkliste</SectionTitle>
                      <ListMessage dense>Die Checkliste lässt sich nach dem Aktivieren zuweisen.</ListMessage>
                    </section>
                  )}

                  {/* Bereich «Aufträge» (Original `gbxProjectOrder`; Paket 6, `orders/DossierOrdersPanel`). Bis der Server
                      `capabilities.orders` meldet – oder solange die Route der Aufträge fehlt –, steht hier wie bisher «folgt». */}
                  <DossierOrdersArea
                    available={capabilities.orders}
                    dossierId={dossier?.id ?? null}
                    branchId={dossier?.branchId ?? null}
                    readOnly={!canEdit}
                    // R-24: gesperrt bei inaktivem oder abgeschlossenem Dossier und bei gesperrtem Kunden.
                    locked={ordersLocked}
                    canTransfer={users.some((user) => user.canTransferOrders && user.userName.toLowerCase() === (session?.userName ?? '').toLowerCase())}
                    selectedKey={selectedOrderKey}
                    onSelectKey={(key) => setOrderChoice(key === null || dossier === undefined ? null : { dossierId: dossier.id, key })}
                    onOpenOrder={(orderId) => reportOpen('Auftrag', openScreen?.('Order', { recordId: orderId }))}
                  />
                </div>

                {/* Auftrags-Checkliste des in der Liste «Aufträge» gewählten Auftrags (Original `gbxProjectOrderChecklist`). */}
                <div className="min-w-0 border-t border-line @[1100px]:flex-1 @[1100px]:overflow-auto @[1100px]:border-t-0">
                  <DossierOrderChecklistArea
                    available={capabilities.orders}
                    dossierId={dossier?.id ?? null}
                    branchId={dossier?.branchId ?? null}
                    readOnly={!canEdit}
                    locked={ordersLocked}
                    stepsReadOnly={stepsReadOnly}
                    selectedKey={selectedOrderKey}
                    onRunAction={runStepAction}
                    onChanged={() => setError(null)}
                  />
                </div>
              </div>
            </div>
          )}
          {tab === 'documents' && (
            <ScrollArea className="px-4 py-3">
              <Banner tone="neutral" role="status" card>
                <p className="font-medium">Die Dokumentablage folgt.</p>
                <p className="text-xs">Ordner, Dateien und Vorschau des Dossiers erscheinen hier, sobald die Dokumentablage angeschlossen ist.</p>
              </Banner>
            </ScrollArea>
          )}
        </MainPane>
      )}

      {/* ---- Dialoge ---- */}
      {dialog === 'search' && (
        <DossierSearchDialog
          criteria={criteria}
          defaults={defaults}
          departments={departments}
          users={users}
          isAdministrator={isAdministrator}
          capabilities={capabilities}
          onClose={() => setDialog('none')}
          // «Suchen» merkt sich die Kriterien wie bisher; die Treffer zeigt jetzt der Dialog, bis einer gewählt ist.
          onSearch={applyCriteria}
          onOpen={openHit}
        />
      )}
      {dialog === 'responsibility' && dossier !== undefined && (
        <ResponsibilityDialog
          dossier={dossier}
          users={users}
          onClose={() => setDialog('none')}
          onSaved={() => setDialog('none')}
          onReload={() => void detail.refetch()}
        />
      )}
      {dialog === 'closing' && dossier !== undefined && (
        <ClosingDialog dossier={dossier} onClose={() => setDialog('none')} onSaved={() => setDialog('none')} onReload={() => void detail.refetch()} />
      )}
      {dialog === 'quotation' && draft !== null && (
        <QuotationSelectDialog
          departmentId={draft.departmentId}
          branchId={draft.branchId}
          departments={departments}
          onClose={() => setDialog('none')}
          onSelected={(choice) => {
            changeDraft(choice.patch)
            setDialog('none')
            setNotice(choice.hint)
          }}
        />
      )}
      {dialog === 'checklist' && dossier !== undefined && (
        <DossierChecklistDialog
          dossierId={dossier.id}
          version={dossier.version}
          branchId={dossier.branchId}
          checklistId={dossier.checklistId}
          onClose={() => setDialog('none')}
          onAssigned={() => setDialog('none')}
        />
      )}
    </Screen>
  )
}
