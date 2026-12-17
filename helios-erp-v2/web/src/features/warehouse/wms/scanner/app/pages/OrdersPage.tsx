import { useEffect, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Badge, Banner, BannerAction, cx } from '../../../../../../components/ui'
import { formatDate } from '../../../../../../lib/format'
import { EmptyHint, LinesView, OrderItemList } from '../DraftLists'
import { ScannerScreen, useFrame } from '../frame'
import { useQuestions } from '../questions'
import { ScanField } from '../ScanField'
import { failureText, type ScanDraft, scannerApi, scannerKeys, type ScannerOrder } from '../scannerApi'
import {
  completionMessage,
  type Direction,
  directions,
  orderTexts,
  questions as texts,
  scannerPermissions,
  sortOrders,
  uncommittedHint,
} from '../scannerLogic'
import { IconButton, Loading, MessageLine, type PageMessage, TouchButton, TouchTabs } from '../ui'
import { useDraftScanner } from '../useDraftScanner'

// «Aufträge» (Entwurf «Scanner-App» 5.3 bis 5.5; `OrderPage`, `OrderMoveOutPage`, `OrderMoveInPage`): Reiter
// «Auslagern» | «Einlagern», Liste nach Datum und Nummer (WR-S30), aufklappen → «Annehmen» mit Rückfrage (WR-S31),
// Pfeil → Positionen (ohne Annahme nur Ansicht, Scanfeld grau). Eine eigene angenommene Etappe öffnet ihre Liste.

type View =
  | { kind: 'list' }
  | { kind: 'view'; taskId: string; direction: Direction }
  | { kind: 'draft'; draft: ScanDraft; direction: Direction }

const tabs = [
  { key: 'issue', title: orderTexts[directions.issue].tab },
  { key: 'receipt', title: orderTexts[directions.receipt].tab },
] as const

export function OrdersPage() {
  const [tab, setTab] = useState<'issue' | 'receipt'>('issue')
  const [view, setView] = useState<View>({ kind: 'list' })
  const [notice, setNotice] = useState<PageMessage | null>(null)
  const queryClient = useQueryClient()
  const direction = tab === 'issue' ? directions.issue : directions.receipt

  const backToList = (message: PageMessage | null) => {
    setNotice(message)
    setView({ kind: 'list' })
    void queryClient.invalidateQueries({ queryKey: scannerKeys.orders(direction) })
  }

  if (view.kind === 'draft') {
    return <OrderDraftView initial={view.draft} direction={view.direction} onClose={backToList} />
  }
  if (view.kind === 'view') {
    return <OrderLinesView taskId={view.taskId} direction={view.direction} onBack={() => setView({ kind: 'list' })} />
  }
  return (
    <OrderList
      tab={tab}
      direction={direction}
      notice={notice}
      onNotice={setNotice}
      onTab={(next) => {
        setTab(next)
        setNotice(null)
      }}
      onOpenDraft={(draft) => setView({ kind: 'draft', draft, direction })}
      onOpenView={(taskId) => setView({ kind: 'view', taskId, direction })}
    />
  )
}

function OrderList({
  tab,
  direction,
  notice,
  onNotice,
  onTab,
  onOpenDraft,
  onOpenView,
}: {
  tab: 'issue' | 'receipt'
  direction: Direction
  notice: PageMessage | null
  onNotice: (message: PageMessage | null) => void
  onTab: (tab: 'issue' | 'receipt') => void
  onOpenDraft: (draft: ScanDraft) => void
  onOpenView: (taskId: string) => void
}) {
  const frame = useFrame()
  const questions = useQuestions()
  const canEdit = frame.can(scannerPermissions.edit)
  const [expanded, setExpanded] = useState<string | null>(null)
  const [busy, setBusy] = useState<string | null>(null)
  const orders = useQuery({ queryKey: scannerKeys.orders(direction), queryFn: () => scannerApi.orders(direction) })
  const rows = sortOrders(orders.data ?? [])

  const accept = async (order: ScannerOrder, ask: boolean) => {
    if (ask && !(await questions.ask(texts.accept.title, texts.accept.text))) {
      return
    }
    setBusy(order.taskId)
    onNotice(null)
    try {
      onOpenDraft(await scannerApi.accept(order.taskId, direction))
    } catch (failure) {
      onNotice({ tone: 'error', text: failureText(failure) })
      void orders.refetch()
    } finally {
      setBusy(null)
    }
  }

  // Pfeil: eigene angenommene Etappe → bestehende Liste (5.3 Schritt 4), sonst nur Ansicht (Schritt 3).
  const openOrder = (order: ScannerOrder) => {
    if (order.isMine && canEdit) {
      void accept(order, false)
    } else {
      onOpenView(order.taskId)
    }
  }

  return (
    <ScannerScreen title="Aufträge">
      <TouchTabs label="Aufträge" tabs={tabs} current={tab} onSelect={onTab} />
      <div className="flex items-center justify-between border-b border-line bg-surface pl-3">
        <span className="text-sm text-ink-muted">{orders.data ? `${rows.length} Etappen` : ''}</span>
        <IconButton icon="refresh" label="Aktualisieren" disabled={orders.isFetching} onClick={() => void orders.refetch()} />
      </div>
      <MessageLine message={notice} onClose={() => onNotice(null)} />
      {orders.isPending ? (
        <Loading />
      ) : orders.isError ? (
        <Banner tone="error" action={<BannerAction onClick={() => void orders.refetch()}>Erneut versuchen</BannerAction>}>
          <p className="font-medium">{failureText(orders.error)}</p>
        </Banner>
      ) : rows.length === 0 ? (
        <EmptyHint>Keine Aufträge.</EmptyHint>
      ) : (
        <ul>
          {rows.map((order) => {
            const isExpanded = expanded === order.taskId
            return (
              <li key={order.taskId} className={cx('border-b border-line', isExpanded ? 'bg-surface-hover' : 'bg-surface')}>
                <div className="flex items-stretch">
                  <button
                    type="button"
                    aria-expanded={isExpanded}
                    onClick={() => setExpanded(isExpanded ? null : order.taskId)}
                    className="min-h-12 min-w-0 flex-1 px-3 py-2 text-left focus-visible:outline-2 focus-visible:outline-offset-[-2px] focus-visible:outline-focus"
                  >
                    <div className="flex items-center gap-2">
                      <span className="font-semibold text-ink">{order.orderNumber}</span>
                      {order.inProgress && <Badge tone="brand">In Bearbeitung</Badge>}
                      <span className="ml-auto shrink-0 text-sm tabular-nums text-ink-muted">{formatDate(order.date)}</span>
                    </div>
                    <p className="truncate text-sm text-ink">{order.clientName}</p>
                    {order.remarks && <p className={cx('text-sm text-ink-muted', !isExpanded && 'line-clamp-2')}>{order.remarks}</p>}
                  </button>
                  <IconButton icon="chevronRight" label="Positionen" className="self-center" disabled={busy !== null} onClick={() => openOrder(order)} />
                </div>
                {isExpanded && (
                  <div className="px-3 pb-3">
                    <TouchButton
                      variant="primary"
                      className="w-full"
                      busy={busy === order.taskId}
                      disabled={!canEdit || order.inProgress || busy !== null}
                      onClick={() => void accept(order, true)}
                    >
                      Annehmen
                    </TouchButton>
                  </div>
                )}
              </li>
            )
          })}
        </ul>
      )}
    </ScannerScreen>
  )
}

/** Positionen ohne Annahme: nur Ansicht, Scanfeld grau, Knöpfe gesperrt (heute `isMoveOutEnabled` = `InProgress`). */
function OrderLinesView({ taskId, direction, onBack }: { taskId: string; direction: Direction; onBack: () => void }) {
  const [expandedId, setExpandedId] = useState<string | null>(null)
  const [message, setMessage] = useState<PageMessage | null>(null)
  const lines = useQuery({ queryKey: scannerKeys.orderLines(taskId, direction), queryFn: () => scannerApi.orderLines(taskId, direction) })
  const title = lines.data?.title || orderTexts[direction].tab
  return (
    <ScannerScreen
      title={title}
      onBack={onBack}
      actions={
        <>
          <TouchButton variant="primary" className="flex-1" disabled>
            {orderTexts[direction].complete}
          </TouchButton>
          <TouchButton className="flex-1" disabled>
            Löschen
          </TouchButton>
        </>
      }
    >
      <ScanField onScan={() => undefined} disabled onRejected={() => setMessage({ tone: 'warning', text: 'Nur Ansicht: Bitte den Auftrag zuerst annehmen.' })} />
      <MessageLine message={message} onClose={() => setMessage(null)} />
      {lines.isPending ? (
        <Loading />
      ) : lines.isError ? (
        <Banner tone="error" action={<BannerAction onClick={() => void lines.refetch()}>Erneut versuchen</BannerAction>}>
          <p className="font-medium">{failureText(lines.error)}</p>
        </Banner>
      ) : lines.data.items.length === 0 ? (
        <EmptyHint>Keine offenen Positionen.</EmptyHint>
      ) : (
        <OrderItemList
          items={lines.data.items}
          expandedId={expandedId}
          onToggle={(itemId) => setExpandedId((current) => (current === itemId ? null : itemId))}
          readOnly
          onShowLines={() => undefined}
        />
      )}
    </ScannerScreen>
  )
}

/** Angenommene Etappe: Scans, «Zwischenspeichern» (nur Einlagern, WR-S37), Abschluss, «Löschen» = Abbrechen (WR-S38). */
function OrderDraftView({ initial, direction, onClose }: { initial: ScanDraft; direction: Direction; onClose: (message: PageMessage | null) => void }) {
  const questions = useQuestions()
  const scanner = useDraftScanner()
  const { draft, setDraft, message, setMessage, busy, submit, run, complete } = scanner
  const [expandedId, setExpandedId] = useState<string | null>(null)
  const [linesOf, setLinesOf] = useState<string | null>(null)
  const orderText = orderTexts[direction]
  const isReceipt = direction === directions.receipt

  useEffect(() => {
    setDraft(initial)
  }, [initial, setDraft])

  const current = draft ?? initial
  const taskId = current.taskId
  // WR-S37: Solange Zeilen ohne Fach bestehen, bleibt «Einlagern» gesperrt; der Hinweis sagt warum.
  const openLinesHint = isReceipt ? uncommittedHint(current.uncommittedCount) : null

  const finish = async () => {
    if (!(await questions.ask(texts.completeOrder.title, texts.completeOrder.text))) {
      return
    }
    const outcome = await complete()
    if (outcome) {
      onClose(completionMessage(orderText.success, outcome.issues))
    }
  }

  const cancel = async () => {
    if (!taskId || !(await questions.ask(texts.cancelOrder.title, texts.cancelOrder.text))) {
      return
    }
    if (await run(() => scannerApi.release(taskId, direction))) {
      onClose(null)
    }
  }

  const commitBatch = async () => {
    if (!(await questions.ask(texts.commitBatch.title, texts.commitBatch.text))) {
      return
    }
    if (await run(() => scannerApi.commitBatch(current.id))) {
      setMessage(null)
    }
  }

  const shownItem = linesOf ? current.items.find((item) => item.itemId === linesOf) : undefined
  if (shownItem) {
    return (
      <LinesView
        item={shownItem}
        busy={busy}
        onBack={() => setLinesOf(null)}
        onRemoveLine={(line) => void run(() => scannerApi.removeLine(current.id, line.id))}
        onRemoveItem={() => {
          void run(() => scannerApi.removeItem(current.id, shownItem.itemId)).then(() => setLinesOf(null))
        }}
      />
    )
  }

  return (
    <ScannerScreen
      title={current.title}
      onBack={() => onClose(null)}
      actions={
        <>
          <TouchButton variant="primary" className="flex-1" disabled={!current.canComplete || busy} onClick={() => void finish()}>
            {orderText.complete}
          </TouchButton>
          <TouchButton className="flex-1" disabled={busy} onClick={() => void cancel()}>
            Löschen
          </TouchButton>
        </>
      }
    >
      <ScanField onScan={submit} />
      <MessageLine message={message} onClose={() => setMessage(null)} />
      <div className="flex items-center gap-2 border-b border-line bg-surface px-3 py-2">
        <div className="min-w-0 flex-1 text-sm">
          <p className="truncate text-ink">{current.clientName}</p>
          {isReceipt && (
            <p className="text-base">
              <span className="text-ink-muted">Lagerplatz: </span>
              <span className="break-all font-semibold text-ink">{current.targetCode || '–'}</span>
            </p>
          )}
          {openLinesHint && (
            <p role="status" className="mt-0.5 text-sm font-medium text-warning-text">
              {openLinesHint}
            </p>
          )}
        </div>
        {isReceipt && (
          <TouchButton disabled={busy || !current.targetCode || current.uncommittedCount === 0} onClick={() => void commitBatch()}>
            Zwischenspeichern
          </TouchButton>
        )}
      </div>
      {current.items.length === 0 ? (
        <EmptyHint>Keine Positionen.</EmptyHint>
      ) : (
        <OrderItemList
          items={current.items}
          expandedId={expandedId}
          onToggle={(itemId) => setExpandedId((value) => (value === itemId ? null : itemId))}
          readOnly={false}
          onShowLines={setLinesOf}
        />
      )}
    </ScannerScreen>
  )
}
