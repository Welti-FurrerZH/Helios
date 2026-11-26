import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Fragment, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { useScreenRequest } from '../../../app/useScreenRequest'
import {
  Banner,
  BannerAction,
  Button,
  FieldHint,
  MainPane,
  Screen,
  ScreenTitle,
  ScrollArea,
  TabBar,
  TabButton,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  ToolbarStatus,
} from '../../../components/ui'
import type { ApiError } from '../../../lib/api'
import { todayIso } from '../../../lib/format'
import { addressApi } from '../../address/addresses/addressApi'
import { useAuth } from '../../auth/authContext'
import { customerApi } from '../../customer/customers/customerApi'
import { offerApi, offerPermissions, offerQueryKey, offerRules, offersQueryKey, offerSettingsQueryKey, offerStatus } from './offerApi'
import {
  type AddressDraft,
  apiFieldError,
  confirmDiscard,
  emptyAddressData,
  emptyStageData,
  type HeadDraft,
  headDataOf,
  headDraftOf,
  ruleError,
  type StageDraft,
  toApiError,
  useEditing,
} from './offerDrafts'
import { OfferDepartmentDialog } from './OfferDepartmentDialog'
import { OfferHeaderForm } from './OfferHeaderForm'
import { OfferSearchDialog } from './OfferSearchDialog'
import { OfferStagesPanel } from './OfferStagesPanel'
import { byOrder, offerFrameTabKeys, offerStageParts, offerTabs, offerToolbarActions } from './offerTabRegistry'
import { OfferTextsTab } from './OfferTextsTab'
import type { CreateOfferInput, Offer, OfferData, OfferPartProps, OfferStage, OfferStageAddress, OfferStageAddressData, OfferStageData } from './offerTypes'

// Maske «Offerte» (Offertenverwaltung; Original: Context «Quotation», Quotation.resolved.xml).
// Wie im Original ist immer eine Offerte geladen; gewechselt wird über «Suchen» (F3) oder durch
// den Aufruf aus einer anderen Maske (`request`: `{ recordId }`, `{ action: 'new', payload: { addressId } }`).
// Reiter: «Allgemein» (Kopf, darunter «Bestellung» mit den Etappen), «Textinhalte»; die Reiter
// «International» und «International Kalkulation» bringt Paket 3 über `offerTabRegistry.ts` mit.
// «Speichern» schreibt Kopf, gewählte Etappe und gewählte Etappenadresse, jede mit ihrer eigenen
// Versionsmarke (Entwurf Offerte 3.1); Neu, Kopieren und Löschen von Etappen und Adressen wirken sofort.
// Eine umgewandelte Offerte ist schreibgeschützt: änderbar bleiben Status und Ablehnung (3.6).
// Teile der anderen Pakete melden ungespeicherte Eingaben mit `useOfferPartUnsaved` (offerTypes.ts);
// Schliessen und Wechsel von Offerte, Reiter und Etappe fragen dann nach, `saveUnsaved` speichert vor dem Druck.

const emptyHead = (): HeadDraft => ({
  editionNumber: '1',
  title: '',
  statusNumber: offerStatus.captured,
  declineReasonNumber: null,
  declineText: '',
  offerDate: '',
  firstContactDate: null,
  isSurveyRequired: false,
  surveyDate: null,
  departmentId: '',
  branchId: null,
  clerkUserId: null,
  consultantUserId: null,
  salesUserId: null,
  customerId: null,
  addressId: null,
  contactId: null,
  invoiceAddressId: null,
  invoiceContactId: null,
  contactPerson1: '',
  contactPerson2: '',
  contactPhone1: '',
  contactPhone2: '',
  contactMobile: '',
  contactFax: '',
  contactEmail: '',
  reachableFrom: null,
  reachableTo: null,
  contactTypeNumber: 0,
  deliveryTypeNumber: 0,
  paymentTermNumber: 0,
  reference: '',
  volumeText: '',
  objectText: '',
  language: 'de',
  cleaningCompanyAddressId: null,
  cleaningStatusNumber: 0,
  introText: '',
  ourServicesText: '',
  yourServicesText: '',
  specialText: '',
  remarksText: '',
  closingText: '',
  freightText: '',
  internalNotes: '',
})

const stageDraftOf = (data: OfferStageData): StageDraft => ({ ...data })
const addressDraftOf = (data: OfferStageAddressData): AddressDraft => ({ ...data })

/** Meldungen zu einzelnen Feldern, nach dem Feld des Formulars (z. B. «title»). */
type FieldErrors = Partial<Record<string, string>>

/** Wozu ein Fehler der API gehört: Er beschriftet nur die Felder dieses Formulars. */
type ErrorScope = 'head' | 'stage' | 'address' | 'other'

const noFieldErrors: FieldErrors = {}

const noUnsavedParts: ReadonlySet<string> = new Set()

/** Prüft den Kopf vor dem Senden, soweit es ohne die API geht. */
function checkHead(draft: HeadDraft, statusOnly: boolean): FieldErrors {
  const errors: FieldErrors = {}
  if (statusOnly) {
    return errors
  }
  if (!/^\d{1,5}$/.test(draft.editionNumber.trim()) || Number(draft.editionNumber.trim()) < 1) {
    errors.editionNumber = 'Bitte eine ganze Zahl ab 1 eingeben.'
  }
  if (draft.offerDate === '') {
    errors.offerDate = 'Bitte das Datum der Offerte eingeben.'
  }
  if (draft.departmentId === '') {
    errors.departmentId = 'Bitte den Bereich wählen.'
  }
  if (draft.clerkUserId === null) {
    errors.clerkUserId = 'Bitte den Sachbearbeiter wählen.'
  }
  if (draft.consultantUserId === null) {
    // Pflichtfeld im Original (Quotation.resolved.xml:1497, mandatory).
    errors.consultantUserId = 'Bitte den Berater/Vermittler wählen.'
  }
  return errors
}

function checkStage(draft: StageDraft): FieldErrors {
  const errors: FieldErrors = {}
  if (draft.dateFrom !== null && draft.dateTo !== null && draft.dateTo < draft.dateFrom) {
    errors.dateTo = 'Das Datum bis darf nicht vor dem Datum von liegen.'
  }
  return errors
}

const first = (errors: FieldErrors): string | undefined => Object.keys(errors)[0]

/** Die Etappe mit der höchsten Nummer: Neu und Kopieren legen sie dort an. */
const lastStage = (offer: Offer): OfferStage | undefined => offer.stages.reduce<OfferStage | undefined>((max, stage) => (max === undefined || stage.number > max.number ? stage : max), undefined)

/** Die Adresse mit der höchsten «Nr.» einer Etappe. */
const lastAddress = (stage: OfferStage | undefined): OfferStageAddress | undefined =>
  stage?.addresses.reduce<OfferStageAddress | undefined>((max, address) => (max === undefined || address.sortOrder > max.sortOrder ? address : max), undefined)

interface SaveJob {
  offerId: string
  head: { version: number; data: OfferData; statusOnly: boolean } | null
  stage: { id: string; version: number; data: OfferStageData } | null
  address: { stageId: string; id: string; version: number; data: OfferStageAddressData } | null
}

export function OffersPage({ active, onDirtyChange, request, openScreen }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission(offerPermissions.edit)
  const canRemove = hasPermission(offerPermissions.delete)

  const settingsQuery = useQuery({ queryKey: offerSettingsQueryKey, queryFn: offerApi.settings })
  const settings = settingsQuery.data

  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [tab, setTab] = useState<string>(offerFrameTabKeys.general)
  const [searchOpen, setSearchOpen] = useState(false)
  /** Neue Offerte wartet auf die Wahl des Bereichs (Benutzer ohne eigenen Bereich); mit Adresse aus der Maske «Adresse». */
  const [pendingNew, setPendingNew] = useState<{ addressId: string | null } | null>(null)
  const [stageId, setStageId] = useState<string | null>(null)
  const [addressId, setAddressId] = useState<string | null>(null)
  const [failure, setFailure] = useState<{ error: ApiError; scope: ErrorScope } | null>(null)
  const [headErrors, setHeadErrors] = useState<FieldErrors>(noFieldErrors)
  const [stageErrors, setStageErrors] = useState<FieldErrors>(noFieldErrors)
  const [reloadKey, setReloadKey] = useState(0)
  /** Teile der anderen Pakete mit ungespeicherten Eingaben (Schlüssel des Registers) und ihre Speicherfunktionen. */
  const [unsavedParts, setUnsavedParts] = useState<ReadonlySet<string>>(noUnsavedParts)
  const partSavers = useRef(new Map<string, () => Promise<boolean>>())

  const offerQuery = useQuery({
    queryKey: offerQueryKey(selectedId ?? ''),
    queryFn: () => offerApi.get(selectedId ?? ''),
    enabled: selectedId !== null,
  })
  const offer = selectedId !== null && offerQuery.data?.id === selectedId ? offerQuery.data : undefined
  const recordGone = selectedId !== null && offerQuery.error !== null && (offerQuery.error as ApiError).status === 404

  // Gewählte Etappe und Adresse; ohne Wahl die erste (wie die Bindung des Originals).
  const stage = offer === undefined ? undefined : (offer.stages.find((entry) => entry.id === stageId) ?? offer.stages[0])
  const address = stage === undefined ? undefined : (stage.addresses.find((entry) => entry.id === addressId) ?? stage.addresses[0])

  const head = useEditing(selectedId ?? '', offer?.version ?? 0, offer?.data, headDraftOf, emptyHead)
  const stageEditing = useEditing(stage?.id ?? '', stage?.version ?? 0, stage?.data, stageDraftOf, emptyStageData)
  const addressEditing = useEditing(address?.id ?? '', address?.version ?? 0, address?.data, addressDraftOf, emptyAddressData)

  const isLocked = offer?.isLocked === true
  /** Eingaben des Rahmens selbst (Kopf, Etappe, Adresse); «Speichern» schreibt sie. */
  const frameDirty = head.isDirty || stageEditing.isDirty || addressEditing.isDirty
  /** Ungespeicherte Eingaben irgendwo in der Maske, auch in den Teilen der anderen Pakete: Schliessen und Wechseln fragen nach. */
  const isDirty = frameDirty || unsavedParts.size > 0
  /** Ein Wechsel der Etappe verwirft Eingaben der Etappe, ihrer Adresse und der Teile unter der Etappe. */
  const stageUnsaved = stageEditing.isDirty || addressEditing.isDirty || offerStageParts.some((part) => unsavedParts.has(part.key))
  const outdated = head.outdated || stageEditing.outdated || addressEditing.outdated
  const error = failure?.error ?? null

  const clearMessages = useCallback(() => {
    setFailure(null)
    setHeadErrors(noFieldErrors)
    setStageErrors(noFieldErrors)
  }, [])

  /** Verwirft alle Eingaben (Kopf, Etappe, Adresse). */
  const discardAll = useCallback(() => {
    head.discard()
    stageEditing.discard()
    addressEditing.discard()
  }, [head, stageEditing, addressEditing])

  /** Übernimmt eine Offerte, wie die API sie nach dem Speichern liefert, in den Abfrage-Cache. */
  const applyOffer = useCallback(
    (saved: Offer) => {
      queryClient.setQueryData(offerQueryKey(saved.id), saved)
      void queryClient.invalidateQueries({ queryKey: [...offersQueryKey, 'search'] })
    },
    [queryClient],
  )

  const failed = (scope: ErrorScope) => (reason: unknown) => setFailure({ error: toApiError(reason), scope })

  /** Öffnet eine Offerte; vorher wird nachgefragt, wenn Eingaben verloren gingen. */
  const openOffer = useCallback(
    (id: string, ask = true) => {
      if (ask && isDirty && !confirmDiscard()) {
        return false
      }
      clearMessages()
      discardAll()
      setSelectedId(id)
      setStageId(null)
      setAddressId(null)
      setReloadKey((key) => key + 1)
      return true
    },
    [isDirty, clearMessages, discardAll],
  )

  // ---- Anlegen, Kopieren, Löschen der Offerte ---------------------------------------------------

  const create = useMutation({
    mutationFn: (input: CreateOfferInput) => offerApi.create(input),
    onSuccess: (created) => {
      applyOffer(created)
      openOffer(created.id, false)
      setTab(offerFrameTabKeys.general)
    },
    onError: failed('other'),
  })

  const copy = useMutation({
    mutationFn: (id: string) => offerApi.copy(id),
    onSuccess: (created) => {
      applyOffer(created)
      openOffer(created.id, false)
    },
    onError: failed('other'),
  })

  const remove = useMutation({
    mutationFn: async (job: { id: string; version: number }) => {
      await offerApi.remove(job.id, job.version)
      return job.id
    },
    onSuccess: (id) => {
      queryClient.removeQueries({ queryKey: offerQueryKey(id) })
      void queryClient.invalidateQueries({ queryKey: [...offersQueryKey, 'search'] })
      clearMessages()
      setSelectedId(null)
    },
    onError: failed('head'),
  })

  /** Neue Offerte: Bereich des Benutzers; ein Administrator ohne eigenen Bereich nimmt den der geladenen Offerte. */
  const departmentForNew = (): string | null => settings?.departmentId ?? offer?.data.departmentId ?? null

  /** Legt die neue Offerte an; ohne bekannten Bereich wird er zuerst im Dialog gewählt. */
  const beginNew = (newAddressId: string | null, departmentId: string | null = departmentForNew()) => {
    if (departmentId === null) {
      setPendingNew({ addressId: newAddressId })
      return
    }
    setPendingNew(null)
    if (newAddressId === null) {
      create.mutate({ departmentId })
    } else {
      void startNewWithAddress(newAddressId, departmentId)
    }
  }

  const onNew = () => {
    if (!canEdit || (isDirty && !confirmDiscard())) {
      return
    }
    clearMessages()
    discardAll()
    beginNew(null)
  }

  /** «Neue Offerte» aus der Maske «Adresse»: Kunde und Sprache kommen aus der Adresse. */
  const startNewWithAddress = async (newAddressId: string, departmentId: string) => {
    const [option, customers] = await Promise.all([
      addressApi.option(newAddressId).catch(() => undefined),
      customerApi.options({ addressId: newAddressId, pageSize: 1, includeInactive: true, includeBlocked: true }).catch(() => undefined),
    ])
    create.mutate({
      departmentId,
      addressId: newAddressId,
      customerId: customers?.items[0]?.id ?? null,
      language: option?.language ?? null,
    })
  }

  const onCopy = () => {
    if (offer === undefined || !canEdit || (isDirty && !confirmDiscard())) {
      return
    }
    clearMessages()
    discardAll()
    copy.mutate(offer.id)
  }

  const onDelete = () => {
    if (offer === undefined || !canRemove) {
      return
    }
    if (window.confirm(`Soll die Offerte «${offer.number}» gelöscht werden?`)) {
      clearMessages()
      remove.mutate({ id: offer.id, version: head.editing.version })
    }
  }

  // ---- Speichern -------------------------------------------------------------------------------

  const { restart: restartHead } = head
  const { restart: restartStage } = stageEditing
  const { restart: restartAddress } = addressEditing

  const save = useMutation({
    // Nacheinander, jede Zeile mit ihrer eigenen Versionsmarke. Was gelungen ist, übernimmt die Maske
    // sofort; scheitert ein späterer Schritt, bleiben nur dessen Eingaben offen.
    mutationFn: async (job: SaveJob) => {
      if (job.head !== null) {
        const saved = job.head.statusOnly
          ? await offerApi.changeStatus(job.offerId, job.head.version, job.head.data.statusNumber, job.head.data.declineReasonNumber, job.head.data.declineText)
          : await offerApi.update(job.offerId, job.head.version, job.head.data)
        applyOffer(saved)
        restartHead(saved.id, saved.version, saved.data)
        setReloadKey((key) => key + 1)
      }
      if (job.stage !== null) {
        try {
          const saved = await offerApi.updateStage(job.offerId, job.stage.id, job.stage.version, job.stage.data)
          applyOffer(saved)
          const savedStage = saved.stages.find((entry) => entry.id === job.stage?.id)
          if (savedStage) {
            restartStage(savedStage.id, savedStage.version, savedStage.data)
          }
        } catch (reason) {
          throw Object.assign(toApiError(reason), { scope: 'stage' as ErrorScope })
        }
      }
      if (job.address !== null) {
        try {
          const saved = await offerApi.updateStageAddress(job.offerId, job.address.stageId, job.address.id, job.address.version, job.address.data)
          applyOffer(saved)
          const savedAddress = saved.stages.flatMap((entry) => entry.addresses).find((entry) => entry.id === job.address?.id)
          if (savedAddress) {
            restartAddress(savedAddress.id, savedAddress.version, savedAddress.data)
          }
        } catch (reason) {
          throw Object.assign(toApiError(reason), { scope: 'address' as ErrorScope })
        }
      }
    },
    onSuccess: () => clearMessages(),
    onError: (reason) => {
      const scope = (reason as { scope?: ErrorScope }).scope ?? 'head'
      setFailure({ error: toApiError(reason), scope })
    },
  })

  // ---- Etappen und Adressen (sofort) -----------------------------------------------------------

  const stageAction = useMutation({
    mutationFn: (run: () => Promise<Offer>) => run(),
    onError: failed('stage'),
  })

  const addressAction = useMutation({
    mutationFn: (run: () => Promise<Offer>) => run(),
    onError: failed('address'),
  })

  const busy = create.isPending || copy.isPending || remove.isPending || save.isPending || stageAction.isPending || addressAction.isPending
  const canSave = offer !== undefined && frameDirty && !busy && canEdit
  const canDelete = offer !== undefined && !busy && canRemove && !isLocked

  /** Wechsel der Etappe oder Adresse: verwirft deren ungespeicherte Eingaben nur nach Rückfrage. */
  const selectStage = (id: string) => {
    if (id === stage?.id) {
      return
    }
    if (stageUnsaved && !confirmDiscard()) {
      return
    }
    stageEditing.discard()
    addressEditing.discard()
    setStageErrors(noFieldErrors)
    setStageId(id)
    setAddressId(null)
  }

  const selectAddress = (id: string) => {
    if (id === address?.id) {
      return
    }
    if (addressEditing.isDirty && !confirmDiscard()) {
      return
    }
    addressEditing.discard()
    setAddressId(id)
  }

  const onAddStage = () => {
    if (offer === undefined || (stageUnsaved && !confirmDiscard())) {
      return
    }
    stageEditing.discard()
    addressEditing.discard()
    clearMessages()
    stageAction.mutate(() => offerApi.addStage(offer.id, { ...emptyStageData(), dateFrom: todayIso() }), {
      onSuccess: (saved) => {
        applyOffer(saved)
        setStageId(lastStage(saved)?.id ?? null)
        setAddressId(null)
      },
    })
  }

  const onCopyStage = (source: OfferStage) => {
    if (offer === undefined || (stageUnsaved && !confirmDiscard())) {
      return
    }
    stageEditing.discard()
    addressEditing.discard()
    clearMessages()
    stageAction.mutate(() => offerApi.copyStage(offer.id, source.id), {
      onSuccess: (saved) => {
        applyOffer(saved)
        setStageId(lastStage(saved)?.id ?? null)
        setAddressId(null)
      },
    })
  }

  const onRemoveStage = (target: OfferStage) => {
    if (offer === undefined) {
      return
    }
    const label = target.data.name !== '' ? `${target.number} «${target.data.name}»` : String(target.number)
    if (!window.confirm(`Soll die Etappe ${label} gelöscht werden? Ihre Adressen und Positionen werden mit gelöscht.`)) {
      return
    }
    stageEditing.discard()
    addressEditing.discard()
    clearMessages()
    stageAction.mutate(() => offerApi.removeStage(offer.id, target.id, target.version), {
      onSuccess: (saved) => {
        applyOffer(saved)
        setStageId(null)
        setAddressId(null)
      },
    })
  }

  const onAddAddress = () => {
    if (offer === undefined || stage === undefined || (addressEditing.isDirty && !confirmDiscard())) {
      return
    }
    addressEditing.discard()
    clearMessages()
    const target = stage.id
    addressAction.mutate(() => offerApi.addStageAddress(offer.id, target, emptyAddressData()), {
      onSuccess: (saved) => {
        applyOffer(saved)
        setAddressId(lastAddress(saved.stages.find((entry) => entry.id === target))?.id ?? null)
      },
    })
  }

  const onRemoveAddress = (target: OfferStageAddress) => {
    if (offer === undefined || stage === undefined) {
      return
    }
    if (!window.confirm(`Soll die Adresse Nr. ${target.sortOrder} gelöscht werden?`)) {
      return
    }
    addressEditing.discard()
    clearMessages()
    addressAction.mutate(() => offerApi.removeStageAddress(offer.id, stage.id, target.id, target.version), {
      onSuccess: (saved) => {
        applyOffer(saved)
        setAddressId(null)
      },
    })
  }

  // ---- Speichern auslösen ----------------------------------------------------------------------

  const { mutate: startSave, mutateAsync: runSave } = save

  /**
   * Prüft die Eingaben des Rahmens und bildet den Auftrag zum Speichern. `null`, wenn eine Eingabe
   * fehlt: Die Meldung steht dann beim Feld, und das Feld erhält den Fokus.
   */
  const prepareSave = useCallback((): SaveJob | null => {
    if (offer === undefined) {
      return null
    }
    const nextHeadErrors = head.isDirty ? checkHead(head.draft, isLocked) : noFieldErrors
    const nextStageErrors = stageEditing.isDirty ? checkStage(stageEditing.draft) : noFieldErrors
    setHeadErrors(nextHeadErrors)
    setStageErrors(nextStageErrors)
    const invalidHead = first(nextHeadErrors)
    const invalidStage = first(nextStageErrors)
    if (invalidHead !== undefined || invalidStage !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setFailure(null)
      setTab(offerFrameTabKeys.general)
      const focusId = invalidHead !== undefined ? `offer-${invalidHead}` : `offer-stage-${invalidStage ?? ''}`
      window.setTimeout(() => document.getElementById(focusId)?.focus(), 0)
      return null
    }
    setFailure(null)
    return {
      offerId: offer.id,
      head: head.isDirty ? { version: head.editing.version, data: headDataOf(head.draft), statusOnly: isLocked } : null,
      stage: stageEditing.isDirty && stage !== undefined ? { id: stage.id, version: stageEditing.editing.version, data: stageEditing.draft } : null,
      address:
        addressEditing.isDirty && stage !== undefined && address !== undefined
          ? { stageId: stage.id, id: address.id, version: addressEditing.editing.version, data: addressEditing.draft }
          : null,
    }
  }, [offer, head, stageEditing, addressEditing, isLocked, stage, address])

  const onSave = useCallback(() => {
    if (!canSave) {
      return
    }
    const job = prepareSave()
    if (job !== null) {
      startSave(job)
    }
  }, [canSave, prepareSave, startSave])

  /**
   * Speichert vor einer Aktion eines Teils (z. B. Drucken) alles Ungespeicherte: zuerst die Eingaben
   * des Rahmens, dann die der Teile, die eine Speicherfunktion gemeldet haben (`OfferPartProps.saveUnsaved`).
   */
  const saveUnsaved = useCallback(async (): Promise<boolean> => {
    if (frameDirty) {
      const job = canEdit && !busy ? prepareSave() : null
      if (job === null) {
        return false
      }
      try {
        await runSave(job)
      } catch {
        // Die Meldung zeigt der Rahmen (onError der Mutation).
        return false
      }
    }
    for (const partKey of unsavedParts) {
      const saveChanges = partSavers.current.get(partKey)
      if (saveChanges === undefined || !(await saveChanges())) {
        return false
      }
    }
    return true
  }, [frameDirty, canEdit, busy, prepareSave, runSave, unsavedParts])

  /** Lädt den aktuellen Stand und verwirft alle Eingaben. */
  const reload = () => {
    clearMessages()
    discardAll()
    setReloadKey((key) => key + 1)
    void offerQuery.refetch()
    void settingsQuery.refetch()
  }

  const onRefresh = () => {
    if (isDirty && !confirmDiscard()) {
      return
    }
    reload()
  }

  const onSearch = () => setSearchOpen(true)

  // ---- Anfragen anderer Masken ------------------------------------------------------------------

  useScreenRequest(request, (next) => {
    if (next.action === 'new') {
      const newAddressId = typeof next.payload?.addressId === 'string' ? next.payload.addressId : null
      if (!canEdit || (isDirty && !confirmDiscard())) {
        return
      }
      clearMessages()
      discardAll()
      beginNew(newAddressId)
    } else if (next.action === undefined && next.recordId !== undefined) {
      openOffer(next.recordId)
    }
  })

  // ---- Tastatur, Rahmen, Browser ---------------------------------------------------------------

  // Ctrl+S speichert, F3 sucht – nur in der sichtbaren Maske.
  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
        event.preventDefault()
        onSave()
      } else if (event.key === 'F3' && !event.ctrlKey && !event.altKey && !event.metaKey) {
        event.preventDefault()
        setSearchOpen(true)
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active, onSave])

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

  // ---- Teile der anderen Pakete -----------------------------------------------------------------

  const offerId = offer?.id
  const { adoptVersion } = head
  const onAmountsChanged = useCallback(() => {
    setReloadKey((key) => key + 1)
    void queryClient.invalidateQueries({ queryKey: offersQueryKey })
  }, [queryClient])

  const onHeaderVersionChanged = useCallback(
    (version: number) => {
      if (offerId === undefined) {
        return
      }
      // Ein Teil hat Felder des Kopfs gespeichert (Preisrechnung, Agenten): Die Eingaben des Rahmens
      // beruhen ab jetzt auf der neuen Versionsmarke; neu geladen wird nur der gelesene Stand.
      adoptVersion(version)
      queryClient.setQueryData<Offer>(offerQueryKey(offerId), (current) => (current === undefined ? current : { ...current, version }))
      void queryClient.invalidateQueries({ queryKey: offerQueryKey(offerId) })
    },
    [offerId, adoptVersion, queryClient],
  )

  /** Ein Teil meldet seine ungespeicherten Eingaben (`OfferPartProps.onUnsavedChange`, Paket 7). */
  const onUnsavedChange = useCallback((partKey: string, unsaved: boolean, saveChanges?: () => Promise<boolean>) => {
    if (unsaved && saveChanges !== undefined) {
      partSavers.current.set(partKey, saveChanges)
    } else {
      partSavers.current.delete(partKey)
    }
    setUnsavedParts((current) => {
      if (current.has(partKey) === unsaved) {
        return current
      }
      const next = new Set(current)
      if (unsaved) {
        next.add(partKey)
      } else {
        next.delete(partKey)
      }
      return next
    })
  }, [])

  const partProps = useMemo<OfferPartProps | null>(
    () =>
      offer === undefined
        ? null
        : {
            offerId: offer.id,
            offerDate: offer.data.offerDate,
            language: offer.data.language,
            currencyId: offer.pricing.currencyId,
            readOnly: !canEdit || offer.isLocked,
            active,
            stageId: stage?.id ?? null,
            reloadKey,
            onAmountsChanged,
            headerVersion: head.editing.version,
            onHeaderVersionChanged,
            pricing: offer.pricing,
            onUnsavedChange,
            hasUnsavedChanges: isDirty,
            saveUnsaved,
            openScreen,
          },
    [offer, canEdit, active, stage, reloadKey, onAmountsChanged, head.editing.version, onHeaderVersionChanged, onUnsavedChange, isDirty, saveUnsaved, openScreen],
  )

  // ---- Meldungen zu Feldern ------------------------------------------------------------------

  const headFieldError = (key: string): string | undefined => headErrors[key] ?? (failure?.scope === 'head' ? apiFieldError(error, key) : undefined)
  const stageFieldError = (key: string): string | undefined =>
    stageErrors[key] ??
    (failure?.scope === 'stage' ? (apiFieldError(error, key) ?? (key === 'dateTo' ? ruleError(error, [offerRules.stageDateOrder]) : undefined)) : undefined)
  const addressFieldError = (key: string): string | undefined => (failure?.scope === 'address' ? apiFieldError(error, key) : undefined)

  const headDisabled = !canEdit || busy || offer === undefined
  const partsDisabled = !canEdit || busy || offer === undefined || isLocked
  const tabs = byOrder(offerTabs)
  const currentTab = tabs.find((entry) => entry.key === tab) ?? tabs[0]
  const toolbarActions = byOrder(offerToolbarActions)
  const saving = { onSave, canSave }
  const isOwnTab = currentTab === undefined || currentTab.key === offerFrameTabKeys.general || currentTab.key === offerFrameTabKeys.texts

  /**
   * Wechsel des Reiters: Die Teile des bisherigen Reiters verschwinden mit ihren Eingaben; die
   * Aktionen der Werkzeugleiste bleiben stehen. Die Eingaben des Rahmens (Kopf, Texte) bleiben erhalten.
   */
  const selectTab = (key: string) => {
    if (key === currentTab?.key) {
      return
    }
    const leaving = [...unsavedParts].some((partKey) => !toolbarActions.some((action) => action.key === partKey))
    if (leaving && !confirmDiscard()) {
      return
    }
    setTab(key)
  }

  const title = offer === undefined ? 'Offerte' : `${offer.number}${offer.data.title !== '' ? ` – ${offer.data.title}` : ''}`

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Offerte</ScreenTitle>
        <ToolbarButton icon="plus" onClick={onNew} disabled={busy || !canEdit}>
          {create.isPending ? 'Legt an …' : 'Neu'}
        </ToolbarButton>
        <ToolbarButton icon="copy" onClick={onCopy} disabled={busy || !canEdit || offer === undefined}>
          {copy.isPending ? 'Kopiert …' : 'Neue Kopie anlegen'}
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="save" primary onClick={onSave} disabled={!canSave} title="Speichern (Ctrl+S)">
          {save.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarButton icon="trash" danger onClick={onDelete} disabled={!canDelete}>
          {remove.isPending ? 'Löscht …' : 'Löschen'}
        </ToolbarButton>
        {toolbarActions.length > 0 && partProps !== null && (
          <>
            <ToolbarSeparator />
            {toolbarActions.map((action) => (
              <Fragment key={action.key}>{action.render(partProps)}</Fragment>
            ))}
          </>
        )}
        <ToolbarSeparator />
        <ToolbarButton icon="search" onClick={onSearch} disabled={busy} title="Suchen (F3)">
          Suchen
        </ToolbarButton>
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || offerQuery.isFetching || offer === undefined}>
          {offerQuery.isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {canEdit && isLocked && <ToolbarStatus icon="lock">Schreibgeschützt (Auftrag erfasst)</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      {(error ?? (offerQuery.error && !recordGone ? (offerQuery.error as Error) : null)) && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(error ?? (offerQuery.error as Error)).message}</p>
          {error && error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {error?.isConflict && !outdated && offer !== undefined && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
        </Banner>
      )}

      {outdated && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Der Datensatz wurde inzwischen geändert.</p>
          <p className="text-xs">Die eigenen Eingaben beruhen auf dem früheren Stand und sind nicht überschrieben worden.</p>
          <BannerAction onClick={reload} disabled={busy}>
            Aktuellen Stand laden (Eingaben verwerfen)
          </BannerAction>
        </Banner>
      )}

      {recordGone && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => setSelectedId(null)}>Schliessen</BannerAction>}>
          <p className="font-medium">Die gewählte Offerte ist nicht mehr vorhanden; sie wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      {offer === undefined || partProps === null ? (
        <MainPane padded>
          {selectedId !== null && offerQuery.isLoading ? (
            <p className="text-sm text-ink-subtle">Lädt …</p>
          ) : (
            <div className="flex flex-col items-start gap-3">
              <p className="text-sm text-ink-muted">Keine Offerte geladen. Eine Offerte suchen (F3) oder eine neue anlegen.</p>
              <div className="flex gap-2">
                <Button icon="search" onClick={onSearch}>
                  Suchen
                </Button>
                <Button icon="plus" onClick={onNew} disabled={busy || !canEdit}>
                  Neu
                </Button>
              </div>
            </div>
          )}
        </MainPane>
      ) : (
        <MainPane>
          <TabBar title={title}>
            {tabs.map((entry) => (
              <TabButton key={entry.key} current={currentTab?.key ?? ''} tab={entry.key} onSelect={selectTab}>
                {entry.label}
              </TabButton>
            ))}
          </TabBar>
          <ScrollArea className="px-4 py-3">
            {isOwnTab ? (
              <>
                {currentTab?.key === offerFrameTabKeys.general && (
                  <>
                    <OfferHeaderForm
                      draft={head.draft}
                      set={head.set}
                      patch={head.patch}
                      number={offer.number}
                      disabled={headDisabled}
                      statusOnly={isLocked}
                      isAdministrator={settings?.isAdministrator === true}
                      manualStatusNumbers={settings?.manualStatusNumbers ?? defaultManualStatuses}
                      fieldError={headFieldError}
                      partProps={partProps}
                      saving={saving}
                    />
                    <OfferStagesPanel
                      offer={offer}
                      selectedStageId={stage?.id ?? null}
                      onSelectStage={selectStage}
                      stageDraft={stageEditing.draft}
                      setStage={stageEditing.set}
                      disabled={partsDisabled}
                      onAddStage={onAddStage}
                      onCopyStage={onCopyStage}
                      onRemoveStage={onRemoveStage}
                      stageFieldError={stageFieldError}
                      selectedAddressId={address?.id ?? null}
                      onSelectAddress={selectAddress}
                      addressDraft={addressEditing.draft}
                      setAddress={addressEditing.set}
                      patchAddress={addressEditing.patch}
                      onAddAddress={onAddAddress}
                      onRemoveAddress={onRemoveAddress}
                      addressFieldError={addressFieldError}
                      partProps={partProps}
                      saving={saving}
                    />
                  </>
                )}
                {currentTab?.key === offerFrameTabKeys.texts && (
                  <OfferTextsTab draft={head.draft} set={head.set} disabled={headDisabled || isLocked} fieldError={headFieldError} saving={saving} />
                )}
              </>
            ) : (
              // Reiter der anderen Pakete stehen ausserhalb der eigenen Formulare: Sie haben eigene.
              currentTab?.render(partProps)
            )}
            {offer.isLocked && <FieldHint className="mt-4">Die Offerte ist in einen Auftrag umgewandelt. Änderbar sind nur noch Status und Ablehnung; Kopie und Druck bleiben möglich.</FieldHint>}
          </ScrollArea>
        </MainPane>
      )}

      {pendingNew && (
        <OfferDepartmentDialog
          busy={create.isPending}
          onCancel={() => setPendingNew(null)}
          onConfirm={(departmentId) => beginNew(pendingNew.addressId, departmentId)}
        />
      )}
      {searchOpen && (
        <OfferSearchDialog
          settings={settings}
          onClose={() => setSearchOpen(false)}
          onOpen={(id) => {
            if (openOffer(id)) {
              setSearchOpen(false)
            }
          }}
        />
      )}
    </Screen>
  )
}

const defaultManualStatuses: readonly number[] = [offerStatus.captured, offerStatus.negotiating, offerStatus.declined, offerStatus.reserved, offerStatus.ordered]
