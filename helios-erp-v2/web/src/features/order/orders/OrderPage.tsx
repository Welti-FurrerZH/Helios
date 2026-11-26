import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Fragment, useCallback, useEffect, useMemo, useState } from 'react'
import type { OpenScreenResult, ScreenProps } from '../../../app/screenProps'
import { useScreenRequest } from '../../../app/useScreenRequest'
import {
  Badge,
  Banner,
  BannerAction,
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
import { useAuth } from '../../auth/authContext'
import { dossierApi, dossierCapabilitiesQueryKey } from '../../project/dossiers/dossierApi'
import { apiFieldError, confirmDiscard, ruleError, toApiError, useEditing } from '../../quotation/offers/offerDrafts'
import { extensionSlots, type OrderTabProps, orderActions, orderTabs } from './extensions'
import { NewOrderDialog, type NewOrderPreset } from './NewOrderDialog'
import {
  type Order,
  orderApi,
  orderDossierNumberQueryKey,
  orderOptionQueryKey,
  orderPermissions,
  orderQueryKey,
  orderRules,
  ordersQueryKey,
  orderTotalsQueryKey,
} from './orderApi'
import {
  addressDraftOf,
  checkHead,
  checkTask,
  emptyHeadDraft,
  emptyTaskDraft,
  type FieldErrors,
  headDraftOf,
  noFieldErrors,
  taskDraftOf,
} from './orderDrafts'
import { OrderHeaderForm } from './OrderHeaderForm'
import { OrderList, OrderSearchDialog } from './OrderList'
import { OrderTextTabs } from './OrderTextTabs'
import { OrderTaskPanel } from './tasks/OrderTaskPanel'
import {
  emptyAddressData,
  type OrderTask,
  type OrderTaskAddress,
  type OrderTaskAddressData,
  type OrderTaskData,
  orderAddressesQueryKey,
  orderTaskApi,
  orderTaskQueryKey,
  orderTasksQueryKey,
} from './tasks/orderTaskApi'
import { formatOrderNumber } from '../../../lib/orderNumber'

// Maske «Auftrag» (Original: Context «Order», Order.resolved.xml; Entwurf Auftrag 2, Paket 5).
// Geöffnet wird ein Auftrag aus einer anderen Maske (`request`: `{ recordId }`), aus der Liste mit
// Suche (neu, N-02; ohne geladenen Auftrag sichtbar, sonst «Suchen», F3) oder nach «Neu» (Vertrag
// 2.8; aus dem Dossier `{ action: 'new', payload: { dossierId } }`).
// Reiter wie im Original: «Allgemein» (Auftrag, Kunde, Währung und Beträge; darunter «Bestellung»
// mit den Etappen), «Textinhalte», «Dokumente», «Schadenfall», «International», «International
// Kalkulation». Die Reiter der späteren Pakete hängen über `extensions.ts` ein und stehen bis dahin
// mit «folgt» an ihrem Platz.
// «Speichern» schreibt Kopf, gewählte Etappe und gewählte Etappenadresse, jede mit ihrer eigenen
// Versionsmarke (Entwurf 3.1, 5.3); die Befehle liefern nur die Id, die Maske liest danach neu.
// Neu, Kopieren und Löschen von Etappen und Adressen sowie Positionen und Bedarf wirken sofort.

type ErrorScope = 'head' | 'task' | 'address' | 'other'

interface SaveJob {
  orderId: string
  head: { version: number; data: Order['data']; flatInForeign: boolean } | null
  task: { id: string; version: number; data: OrderTaskData } | null
  address: { taskId: string; id: string; version: number; data: OrderTaskAddressData } | null
}

/** Reiter der Hauptleiste: eigene und die Plätze der späteren Pakete in der Reihenfolge des Originals. */
const frameTabs = { general: 'general', texts: 'texts' } as const
const slotTabs: { key: string; title: string; follows: string }[] = [
  { key: extensionSlots.orderDocuments, title: 'Dokumente', follows: 'Die Dokumente des Auftrags folgen mit der Dokumentablage.' },
  { key: extensionSlots.claims, title: 'Schadenfall', follows: 'Der Reiter «Schadenfall» folgt mit dem Paket «Zusatzreiter und Papiere».' },
  { key: extensionSlots.international, title: 'International', follows: 'Der Reiter «International» folgt mit dem Paket «Zusatzreiter und Papiere».' },
  {
    key: extensionSlots.internationalCalculation,
    title: 'International Kalkulation',
    follows: 'Der Reiter «International Kalkulation» folgt mit dem Paket «Zusatzreiter und Papiere».',
  },
]
const slotKeys = new Set(slotTabs.map((entry) => entry.key))

const withScope = (reason: unknown, scope: ErrorScope) => Object.assign(toApiError(reason), { scope })

export function OrderPage({ active, onDirtyChange, request, openScreen }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar; die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission(orderPermissions.edit)
  const canRemove = hasPermission(orderPermissions.delete)

  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [tab, setTab] = useState<string>(frameTabs.general)
  const [searchOpen, setSearchOpen] = useState(false)
  const [newPreset, setNewPreset] = useState<NewOrderPreset | null>(null)
  const [taskId, setTaskId] = useState<string | null>(null)
  const [addressId, setAddressId] = useState<string | null>(null)
  const [failure, setFailure] = useState<{ error: ApiError; scope: ErrorScope } | null>(null)
  const [headErrors, setHeadErrors] = useState<FieldErrors>(noFieldErrors)
  const [taskErrors, setTaskErrors] = useState<FieldErrors>(noFieldErrors)
  const [notice, setNotice] = useState<string | null>(null)

  // ---- Lesen -----------------------------------------------------------------------------------

  const orderQuery = useQuery({ queryKey: orderQueryKey(selectedId ?? ''), queryFn: () => orderApi.get(selectedId ?? ''), enabled: selectedId !== null })
  const order = selectedId !== null && orderQuery.data?.id === selectedId ? orderQuery.data : undefined
  const recordGone = selectedId !== null && orderQuery.error !== null && (orderQuery.error as ApiError).status === 404
  const orderId = order?.id ?? ''

  const totalsQuery = useQuery({ queryKey: orderTotalsQueryKey(orderId), queryFn: () => orderApi.totals(orderId), enabled: order !== undefined })
  const tasksQuery = useQuery({ queryKey: orderTasksQueryKey(orderId), queryFn: () => orderTaskApi.list(orderId), enabled: order !== undefined })
  const tasks = useMemo(() => tasksQuery.data ?? [], [tasksQuery.data])

  // Gewählte Etappe und Adresse; ohne Wahl die erste (wie die Bindung des Originals).
  // Eine eben angelegte Etappe bleibt gewählt, während die Liste sie nachlädt.
  const selectedTaskId =
    taskId !== null && (tasks.some((entry) => entry.id === taskId) || tasksQuery.isFetching) ? taskId : (tasks[0]?.id ?? null)
  const taskQuery = useQuery({
    queryKey: orderTaskQueryKey(orderId, selectedTaskId ?? ''),
    queryFn: () => orderTaskApi.get(orderId, selectedTaskId ?? ''),
    enabled: order !== undefined && selectedTaskId !== null,
  })
  const task = selectedTaskId !== null && taskQuery.data?.id === selectedTaskId ? taskQuery.data : undefined

  const addressesQuery = useQuery({
    queryKey: orderAddressesQueryKey(orderId, selectedTaskId ?? ''),
    queryFn: () => orderTaskApi.addresses(orderId, selectedTaskId ?? ''),
    enabled: order !== undefined && selectedTaskId !== null,
  })
  const addresses = useMemo(() => (selectedTaskId !== null ? (addressesQuery.data ?? []) : []), [addressesQuery.data, selectedTaskId])
  const address = addresses.find((entry) => entry.id === addressId) ?? addresses[0]

  const capabilitiesQuery = useQuery({ queryKey: dossierCapabilitiesQueryKey, queryFn: dossierApi.capabilities, staleTime: 5 * 60_000 })

  const dossierNumberQuery = useQuery({
    queryKey: orderDossierNumberQueryKey(order?.dossierId ?? ''),
    queryFn: () => orderApi.dossierNumber(order?.dossierId ?? ''),
    enabled: order !== undefined && order.dossierId !== null && order.dossierNumber === null,
    staleTime: 5 * 60_000,
  })
  const sourceOrderQuery = useQuery({
    queryKey: orderOptionQueryKey(order?.sourceOrderId ?? ''),
    queryFn: () => orderApi.option(order?.sourceOrderId ?? ''),
    enabled: order !== undefined && order.sourceOrderId !== null && order.sourceOrderNumber === null,
    staleTime: 5 * 60_000,
  })

  // ---- Eingaben ------------------------------------------------------------------------------

  const head = useEditing(order?.id ?? '', order?.version ?? 0, order, headDraftOf, emptyHeadDraft)
  const taskEditing = useEditing(task?.id ?? '', task?.version ?? 0, task, taskDraftOf, emptyTaskDraft)
  const addressEditing = useEditing(address?.id ?? '', address?.version ?? 0, address, addressDraftOf, emptyAddressData)

  const isDirty = head.isDirty || taskEditing.isDirty || addressEditing.isDirty
  const outdated = head.outdated || taskEditing.outdated || addressEditing.outdated
  const error = failure?.error ?? null

  const clearMessages = useCallback(() => {
    setFailure(null)
    setHeadErrors(noFieldErrors)
    setTaskErrors(noFieldErrors)
    setNotice(null)
  }, [])

  /** Verwirft alle Eingaben (Kopf, Etappe, Adresse). */
  const discardAll = useCallback(() => {
    head.discard()
    taskEditing.discard()
    addressEditing.discard()
  }, [head, taskEditing, addressEditing])

  /** Öffnet einen Auftrag; vorher wird nachgefragt, wenn Eingaben verloren gingen. */
  const openOrder = useCallback(
    (id: string, ask = true) => {
      if (ask && isDirty && !confirmDiscard()) {
        return false
      }
      clearMessages()
      discardAll()
      setSelectedId(id)
      setTaskId(null)
      setAddressId(null)
      return true
    },
    [isDirty, clearMessages, discardAll],
  )

  const failed = (scope: ErrorScope) => (reason: unknown) => setFailure({ error: toApiError(reason), scope })

  /** Etappen, Positionen, Adressen und Bedarf dieses Auftrags neu lesen (ungespeicherte Eingaben bleiben). */
  const refreshParts = useCallback(
    (id: string) => {
      void queryClient.invalidateQueries({ queryKey: orderTotalsQueryKey(id) })
      void queryClient.invalidateQueries({ queryKey: orderTasksQueryKey(id) })
    },
    [queryClient],
  )

  // ---- Anlegen und Löschen des Auftrags -------------------------------------------------------

  const beginNew = (preset: NewOrderPreset) => {
    if (!canEdit || (isDirty && !confirmDiscard())) {
      return
    }
    clearMessages()
    discardAll()
    setNewPreset(preset)
  }

  const onCreated = (id: string) => {
    setNewPreset(null)
    void queryClient.invalidateQueries({ queryKey: [...ordersQueryKey, 'search'] })
    openOrder(id, false)
    setTab(frameTabs.general)
  }

  const remove = useMutation({
    mutationFn: async (job: { id: string; version: number }) => {
      await orderApi.remove(job.id, job.version)
      return job.id
    },
    onSuccess: (id) => {
      queryClient.removeQueries({ queryKey: orderQueryKey(id) })
      void queryClient.invalidateQueries({ queryKey: [...ordersQueryKey, 'search'] })
      clearMessages()
      setSelectedId(null)
    },
    onError: failed('head'),
  })

  const onDelete = () => {
    if (order === undefined || !canRemove || order.dossierId !== null) {
      return
    }
    if (window.confirm(`Soll der Auftrag «${formatOrderNumber(order.number)}» mit allen Bestellungen gelöscht werden?`)) {
      clearMessages()
      remove.mutate({ id: order.id, version: head.editing.version })
    }
  }

  // ---- Speichern -------------------------------------------------------------------------------

  const { restart: restartHead } = head
  const { restart: restartTask } = taskEditing
  const { restart: restartAddress } = addressEditing

  const save = useMutation({
    // Nacheinander, jede Zeile mit ihrer eigenen Versionsmarke. Was gelungen ist, übernimmt die Maske
    // sofort; scheitert ein späterer Schritt, bleiben nur dessen Eingaben offen.
    mutationFn: async (job: SaveJob) => {
      if (job.head !== null) {
        const fresh = await orderApi.update(job.orderId, job.head.version, job.head.data, job.head.flatInForeign)
        queryClient.setQueryData(orderQueryKey(fresh.id), fresh)
        restartHead(fresh.id, fresh.version, fresh)
      }
      if (job.task !== null) {
        try {
          await orderTaskApi.update(job.orderId, job.task.id, job.task.version, job.task.data)
          const fresh = await orderTaskApi.get(job.orderId, job.task.id)
          queryClient.setQueryData(orderTaskQueryKey(job.orderId, fresh.id), fresh)
          restartTask(fresh.id, fresh.version, fresh)
        } catch (reason) {
          throw withScope(reason, 'task')
        }
      }
      if (job.address !== null) {
        try {
          await orderTaskApi.updateAddress(job.orderId, job.address.taskId, job.address.id, job.address.version, job.address.data)
          const list = await orderTaskApi.addresses(job.orderId, job.address.taskId)
          queryClient.setQueryData(orderAddressesQueryKey(job.orderId, job.address.taskId), list)
          const saved = list.find((entry) => entry.id === job.address?.id)
          if (saved !== undefined) {
            restartAddress(saved.id, saved.version, saved)
          }
        } catch (reason) {
          throw withScope(reason, 'address')
        }
      }
    },
    onSuccess: (_result, job) => {
      clearMessages()
      void queryClient.invalidateQueries({ queryKey: [...ordersQueryKey, 'search'] })
      // Der Server rechnet nach dem Kopf alle Positionen und Summen neu (Entwurf 5.3).
      refreshParts(job.orderId)
    },
    onError: (reason, job) => {
      const scope = (reason as { scope?: ErrorScope }).scope ?? 'head'
      setFailure({ error: toApiError(reason), scope })
      refreshParts(job.orderId)
    },
  })

  const refreshRate = useMutation({
    mutationFn: async (job: { id: string; version: number }) => {
      const fresh = await orderApi.refreshExchangeRate(job.id, job.version)
      queryClient.setQueryData(orderQueryKey(fresh.id), fresh)
      restartHead(fresh.id, fresh.version, fresh)
      return fresh.id
    },
    onSuccess: (id) => {
      clearMessages()
      refreshParts(id)
    },
    onError: failed('head'),
  })

  // ---- Etappen und Adressen (sofort) -----------------------------------------------------------

  const taskAction = useMutation({ mutationFn: (run: () => Promise<string | null>) => run(), onError: failed('task') })
  const addressAction = useMutation({ mutationFn: (run: () => Promise<string | null>) => run(), onError: failed('address') })

  const busy = remove.isPending || save.isPending || refreshRate.isPending || taskAction.isPending || addressAction.isPending
  const orderLocked = order !== undefined && !order.isEditable
  const canSave = order !== undefined && isDirty && !busy && canEdit
  const canDelete = order !== undefined && !busy && canRemove && order.canDelete && order.dossierId === null && !orderLocked

  const taskChanged = () => {
    if (order !== undefined) {
      refreshParts(order.id)
    }
  }

  /** Wechsel der Etappe oder Adresse: verwirft deren ungespeicherte Eingaben nur nach Rückfrage. */
  const selectTask = (id: string) => {
    if (id === selectedTaskId) {
      return
    }
    if ((taskEditing.isDirty || addressEditing.isDirty) && !confirmDiscard()) {
      return
    }
    taskEditing.discard()
    addressEditing.discard()
    setTaskErrors(noFieldErrors)
    setTaskId(id)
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

  /** Vor Neu, Kopieren und Löschen einer Etappe: ungespeicherte Eingaben der Etappe nur nach Rückfrage verwerfen. */
  const leaveTask = (): boolean => {
    if ((taskEditing.isDirty || addressEditing.isDirty) && !confirmDiscard()) {
      return false
    }
    taskEditing.discard()
    addressEditing.discard()
    clearMessages()
    return true
  }

  const afterTaskChange = (id: string, nextTaskId: string | null) => {
    void queryClient.invalidateQueries({ queryKey: orderTasksQueryKey(id) })
    void queryClient.invalidateQueries({ queryKey: orderTotalsQueryKey(id) })
    setTaskId(nextTaskId)
    setAddressId(null)
  }

  const onAddTask = () => {
    if (order === undefined || !leaveTask()) {
      return
    }
    const id = order.id
    // Ohne Angaben setzt der Server die Vorgaben der neuen Etappe (R-32).
    taskAction.mutate(() => orderTaskApi.add(id), { onSuccess: (newId) => afterTaskChange(id, newId) })
  }

  const onCopyTask = (source: OrderTask) => {
    if (order === undefined || !leaveTask()) {
      return
    }
    const id = order.id
    taskAction.mutate(() => orderTaskApi.copy(id, source.id), { onSuccess: (newId) => afterTaskChange(id, newId) })
  }

  const onRemoveTask = (target: OrderTask) => {
    if (order === undefined) {
      return
    }
    const label = target.data.name !== '' ? `${formatOrderNumber(target.number)} «${target.data.name}»` : formatOrderNumber(target.number)
    if (!window.confirm(`Soll die Bestellung ${label} gelöscht werden? Ihre Positionen, Adressen und Bedarfe werden mit gelöscht.`)) {
      return
    }
    if (!leaveTask()) {
      return
    }
    const id = order.id
    const version = target.id === task?.id ? task.version : target.version
    taskAction.mutate(
      async () => {
        await orderTaskApi.remove(id, target.id, version)
        return null
      },
      {
        onSuccess: () => {
          queryClient.removeQueries({ queryKey: orderTaskQueryKey(id, target.id) })
          afterTaskChange(id, null)
        },
      },
    )
  }

  const onAddAddress = () => {
    if (order === undefined || selectedTaskId === null || (addressEditing.isDirty && !confirmDiscard())) {
      return
    }
    addressEditing.discard()
    clearMessages()
    const id = order.id
    const target = selectedTaskId
    addressAction.mutate(() => orderTaskApi.addAddress(id, target, emptyAddressData()), {
      onSuccess: (newId) => {
        void queryClient.invalidateQueries({ queryKey: orderAddressesQueryKey(id, target) })
        setAddressId(newId)
      },
    })
  }

  const onRemoveAddress = (target: OrderTaskAddress) => {
    if (order === undefined || selectedTaskId === null) {
      return
    }
    if (!window.confirm(`Soll die Adresse Nr. ${target.sortOrder} gelöscht werden?`)) {
      return
    }
    addressEditing.discard()
    clearMessages()
    const id = order.id
    const taskOfAddress = selectedTaskId
    addressAction.mutate(
      async () => {
        await orderTaskApi.removeAddress(id, taskOfAddress, target.id, target.version)
        return null
      },
      {
        onSuccess: () => {
          void queryClient.invalidateQueries({ queryKey: orderAddressesQueryKey(id, taskOfAddress) })
          setAddressId(null)
        },
      },
    )
  }

  // ---- Speichern auslösen ----------------------------------------------------------------------

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    if (!canSave || order === undefined) {
      return
    }
    const checkedHead = head.isDirty ? checkHead(head.draft) : { data: null, errors: noFieldErrors }
    const checkedTask = taskEditing.isDirty ? checkTask(taskEditing.draft) : { data: null, errors: noFieldErrors }
    setHeadErrors(checkedHead.errors)
    setTaskErrors(checkedTask.errors)
    const invalidHead = Object.keys(checkedHead.errors)[0]
    const invalidTask = Object.keys(checkedTask.errors)[0]
    if (invalidHead !== undefined || invalidTask !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setFailure(null)
      setTab(frameTabs.general)
      const focusId = invalidHead !== undefined ? `order-${invalidHead}` : `order-task-${invalidTask ?? ''}`
      window.setTimeout(() => document.getElementById(focusId)?.focus(), 0)
      return
    }
    setFailure(null)
    startSave({
      orderId: order.id,
      head:
        head.isDirty && checkedHead.data !== null
          ? { version: head.editing.version, data: checkedHead.data, flatInForeign: head.draft.flatInForeign && head.draft.currencyId !== null }
          : null,
      task: taskEditing.isDirty && task !== undefined && checkedTask.data !== null ? { id: task.id, version: taskEditing.editing.version, data: checkedTask.data } : null,
      address:
        addressEditing.isDirty && selectedTaskId !== null && address !== undefined
          ? { taskId: selectedTaskId, id: address.id, version: addressEditing.editing.version, data: addressEditing.draft }
          : null,
    })
  }, [canSave, order, head, taskEditing, addressEditing, task, selectedTaskId, address, startSave])

  /** Lädt den aktuellen Stand und verwirft alle Eingaben. */
  const reload = () => {
    clearMessages()
    discardAll()
    void orderQuery.refetch()
    if (order !== undefined) {
      refreshParts(order.id)
      void queryClient.invalidateQueries({ queryKey: [...ordersQueryKey, 'tasks', order.id] })
    }
  }

  const onRefresh = () => {
    if (isDirty && !confirmDiscard()) {
      return
    }
    reload()
  }

  // ---- Sprünge in andere Masken ----------------------------------------------------------------

  const reportOpen = (name: string, result: OpenScreenResult | undefined) => {
    if (result === 'opened') {
      return
    }
    setNotice(result === 'denied' ? `Sie haben keinen Zugriff auf die Maske «${name}».` : `Die Maske «${name}» folgt.`)
  }

  const onOpenDossier = () => order?.dossierId != null && reportOpen('Dossier', openScreen?.('Project', { recordId: order.dossierId }))
  const onOpenQuotation = () => order?.quotationId != null && reportOpen('Offerte', openScreen?.('Quotation', { recordId: order.quotationId }))
  const onOpenCustomer = (customerId: string) => reportOpen('Kunde', openScreen?.('Customer', { recordId: customerId }))

  // ---- Anfragen anderer Masken ------------------------------------------------------------------

  useScreenRequest(request, (next) => {
    const payload = next.payload ?? {}
    const text = (key: string) => (typeof payload[key] === 'string' && payload[key] !== '' ? (payload[key] as string) : null)
    if (next.action === 'new') {
      beginNew({ dossierId: text('dossierId'), customerId: text('customerId'), departmentId: text('departmentId'), branchId: text('branchId') })
    } else if (next.action === undefined && next.recordId !== undefined && next.recordId !== '') {
      openOrder(next.recordId)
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

  // ---- Meldungen zu Feldern ------------------------------------------------------------------

  const headFieldError = (key: string): string | undefined =>
    headErrors[key] ?? (failure?.scope === 'head' ? (apiFieldError(error, key) ?? (key === 'orderDate' ? ruleError(error, [orderRules.orderDateRequired]) : undefined)) : undefined)
  const taskFieldError = (key: string): string | undefined =>
    taskErrors[key] ??
    (failure?.scope === 'task' ? (apiFieldError(error, key) ?? (key === 'depotTimeFrom' ? ruleError(error, [orderRules.taskTimesOutOfOrder]) : undefined)) : undefined)
  const addressFieldError = (key: string): string | undefined => (failure?.scope === 'address' ? apiFieldError(error, key) : undefined)

  // ---- Ausgabe ----------------------------------------------------------------------------------

  const headDisabled = !canEdit || busy || order === undefined || orderLocked
  const saving = { onSave, canSave }
  const extraTabs = orderTabs.filter((entry) => !slotKeys.has(entry.key))
  const tabProps: OrderTabProps | null =
    order === undefined
      ? null
      : {
          orderId: order.id,
          readOnly: headDisabled,
          onChanged: () => {
            void orderQuery.refetch()
            refreshParts(order.id)
          },
          headerVersion: head.editing.version,
          language: order.language,
          active,
        }

  const title = order === undefined ? 'Auftrag' : `${formatOrderNumber(order.number)}${order.data.title !== '' ? ` – ${order.data.title}` : ''}`
  const showNewDialog = newPreset !== null && (capabilitiesQuery.isSuccess || capabilitiesQuery.isError)

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Auftrag</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => beginNew({})} disabled={busy || !canEdit}>
          Neu
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="save" primary onClick={onSave} disabled={!canSave} title="Speichern (Ctrl+S)">
          {save.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarButton
          icon="trash"
          danger
          onClick={onDelete}
          disabled={!canDelete}
          title={order?.dossierId != null ? 'Aufträge eines Dossiers werden im Dossier gelöscht.' : undefined}
        >
          {remove.isPending ? 'Löscht …' : 'Löschen'}
        </ToolbarButton>
        {orderActions.length > 0 && tabProps !== null && (
          <>
            <ToolbarSeparator />
            {orderActions.map((action) => (
              <Fragment key={action.key}>{action.component({ ...tabProps, taskId: selectedTaskId })}</Fragment>
            ))}
          </>
        )}
        <ToolbarSeparator />
        <ToolbarButton icon="search" onClick={() => setSearchOpen(true)} disabled={busy} title="Suchen (F3)">
          Suchen
        </ToolbarButton>
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || orderQuery.isFetching || order === undefined}>
          {orderQuery.isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton onClick={onOpenDossier} disabled={order?.dossierId == null} title="Das Dossier dieses Auftrags öffnen">
          Zum Dossier
        </ToolbarButton>
        <ToolbarButton onClick={onOpenQuotation} disabled={order?.quotationId == null} title="Die Offerte dieses Auftrags öffnen">
          Zur Offerte
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {canEdit && orderLocked && <ToolbarStatus icon="lock">Gesperrt</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      {(error ?? (orderQuery.error && !recordGone ? (orderQuery.error as Error) : null)) && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(error ?? (orderQuery.error as Error)).message}</p>
          {error && error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {error?.isConflict && !outdated && order !== undefined && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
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
          <p className="font-medium">Der gewählte Auftrag ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      {order !== undefined && order.lockReasons.length > 0 && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Der Auftrag ist gesperrt.</p>
          <ul className="mt-1 list-inside list-disc text-xs">
            {order.lockReasons.map((reason) => (
              <li key={reason}>{reason}</li>
            ))}
          </ul>
        </Banner>
      )}

      {notice !== null && (
        <Banner tone="info" role="status" action={<BannerAction onClick={() => setNotice(null)}>Schliessen</BannerAction>}>
          <p>{notice}</p>
        </Banner>
      )}

      {order === undefined ? (
        selectedId !== null && orderQuery.isLoading ? (
          <MainPane padded>
            <p className="text-sm text-ink-subtle">Lädt …</p>
          </MainPane>
        ) : (
          <MainPane as="section" aria-label="Aufträge">
            <OrderList idPrefix="order-list" onOpen={(id) => openOrder(id)} />
          </MainPane>
        )
      ) : (
        <MainPane>
          <TabBar title={title}>
            <TabButton current={tab} tab={frameTabs.general} onSelect={setTab}>
              Allgemein
            </TabButton>
            <TabButton current={tab} tab={frameTabs.texts} onSelect={setTab}>
              Textinhalte
            </TabButton>
            {slotTabs.map((slot) => {
              const extension = orderTabs.find((entry) => entry.key === slot.key)
              return (
                <TabButton key={slot.key} current={tab} tab={slot.key} onSelect={setTab}>
                  <span className="inline-flex items-center gap-1.5">
                    {extension?.title ?? slot.title}
                    {extension === undefined && <Badge>folgt</Badge>}
                  </span>
                </TabButton>
              )
            })}
            {extraTabs.map((entry) => (
              <TabButton key={entry.key} current={tab} tab={`ext:${entry.key}`} onSelect={setTab}>
                {entry.title}
              </TabButton>
            ))}
          </TabBar>
          <ScrollArea className="px-4 py-3">
            {tab === frameTabs.general && (
              <>
                <OrderHeaderForm
                  order={order}
                  draft={head.draft}
                  set={head.set}
                  patch={head.patch}
                  disabled={headDisabled}
                  fieldError={headFieldError}
                  saving={saving}
                  dossierNumber={order.dossierNumber ?? dossierNumberQuery.data ?? null}
                  sourceOrderNumber={order.sourceOrderNumber ?? sourceOrderQuery.data?.number ?? null}
                  totals={totalsQuery.data}
                  totalsError={totalsQuery.error as Error | null}
                  headDirty={head.isDirty}
                  refreshingRate={refreshRate.isPending}
                  onRefreshRate={() => refreshRate.mutate({ id: order.id, version: head.editing.version })}
                  onOpenCustomer={onOpenCustomer}
                />
                <OrderTaskPanel
                  order={order}
                  tasks={tasks}
                  tasksLoading={tasksQuery.isLoading}
                  task={task}
                  selectedTaskId={selectedTaskId}
                  onSelectTask={selectTask}
                  taskDraft={taskEditing.draft}
                  setTask={taskEditing.set}
                  patchTask={taskEditing.patch}
                  taskDirty={taskEditing.isDirty}
                  taskFieldError={taskFieldError}
                  disabled={headDisabled}
                  locked={orderLocked}
                  canDelete={canRemove}
                  onAddTask={onAddTask}
                  onCopyTask={onCopyTask}
                  onRemoveTask={onRemoveTask}
                  addresses={addresses}
                  addressesLoading={addressesQuery.isLoading}
                  selectedAddressId={address?.id ?? null}
                  onSelectAddress={selectAddress}
                  addressDraft={addressEditing.draft}
                  setAddress={addressEditing.set}
                  patchAddress={addressEditing.patch}
                  onAddAddress={onAddAddress}
                  onRemoveAddress={onRemoveAddress}
                  addressFieldError={addressFieldError}
                  onTaskChanged={taskChanged}
                  saving={saving}
                />
              </>
            )}
            {tab === frameTabs.texts && (
              <OrderTextTabs
                draft={head.draft}
                set={head.set}
                language={order.language}
                departmentId={order.departmentId}
                disabled={headDisabled}
                fieldError={headFieldError}
                saving={saving}
              />
            )}
            {tabProps !== null &&
              slotTabs.map((slot) => {
                if (tab !== slot.key) {
                  return null
                }
                const extension = orderTabs.find((entry) => entry.key === slot.key)
                return extension !== undefined ? (
                  <Fragment key={slot.key}>{extension.component(tabProps)}</Fragment>
                ) : (
                  <Banner key={slot.key} tone="neutral" role="status" card>
                    <p className="font-medium">{slot.follows}</p>
                  </Banner>
                )
              })}
            {tabProps !== null && extraTabs.map((entry) => (tab === `ext:${entry.key}` ? <Fragment key={entry.key}>{entry.component(tabProps)}</Fragment> : null))}
          </ScrollArea>
        </MainPane>
      )}

      {showNewDialog && newPreset !== null && (
        <NewOrderDialog mode={capabilitiesQuery.data?.orders === true ? 'dossier' : 'direct'} preset={newPreset} onCancel={() => setNewPreset(null)} onCreated={onCreated} />
      )}
      {searchOpen && (
        <OrderSearchDialog
          selectedId={selectedId}
          onClose={() => setSearchOpen(false)}
          onOpen={(id) => {
            if (openOrder(id)) {
              setSearchOpen(false)
            }
          }}
        />
      )}
    </Screen>
  )
}
