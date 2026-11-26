import { useIsFetching, useMutation, useQueryClient } from '@tanstack/react-query'
import { type ReactNode, useEffect, useId, useMemo, useRef, useState } from 'react'
import {
  Badge,
  Banner,
  BannerAction,
  Bar,
  Button,
  CellButton,
  cx,
  ListMessage,
  SectionTitle,
  Table,
  TableHead,
  Td,
  Th,
  ToolbarSeparator,
  ToolbarStatus,
  Tr,
} from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import { useAuth } from '../../../auth/authContext'
import { orderPermissions } from '../../../order/orders/orderApi'
import { DossierChecklistPanel } from '../checklist/DossierChecklistPanel'
import { type DossierStepRow, dossierAllStepsQueryKey } from '../checklist/dossierStepApi'
import { dossierClosingQueryKey, dossierDetailQueryKey, dossierPermissions, formatDossierNumber } from '../dossierApi'
import {
  ancestorsOf,
  childCounts,
  type DossierOrderRow,
  dossierOrderApi,
  dossierOrdersQueryKey,
  dossierOrdersRootKey,
  isRouteMissing,
  orderFailure,
  orderLabel,
  orderNumberText,
  orderRowKey,
  useDossierOrders,
} from './dossierOrderApi'
import { CopyOrderDialog, OrderChecklistDialog, TransferOrdersDialog } from './OrderDialogs'

// Bauteil «Aufträge» der Maske «Dossier» (Entwurf 8.4, Paket 6; Original `gbxProjectOrder` mit dem
// Raster aus `xsProjectManager`, PM:637-775): Baum der Aufträge mit Unteraufträgen zum Auf- und
// Zuklappen, Spalten Auftr.-Nr., «Öffnen», Checkliste, Kunde, Titel; Leiste Hinzufügen, Löschen,
// Kopieren, Transfer. Dazu die beiden Bereiche der Maske: `DossierOrdersArea` (die Liste, unten in der
// linken Spalte) und `DossierOrderChecklistArea` (die Auftrags-Checkliste des gewählten Auftrags, die
// rechte Spalte). Welcher Auftrag gewählt ist, führt die Maske.

export interface DossierOrdersPanelProps {
  dossierId: string
  /** Sparte des Dossiers: zur Wahl stehen die Auftrags-Checklisten dieser Sparte (R-11). */
  branchId: string | null
  /** Ohne Schreibrecht: die Leiste ist gesperrt, «Öffnen» bleibt. */
  readOnly: boolean
  /** R-24: Dossier inaktiv oder abgeschlossen, oder der Kunde ist gesperrt – die Leiste ist gesperrt. */
  locked: boolean
  /** Kennzeichen «Auftragstransfer» des Benutzers (R-23). */
  canTransfer: boolean
  selected: DossierOrderRow | null
  onSelect: (row: DossierOrderRow | null) => void
  /** Öffnet die Maske «Auftrag»; ohne Angabe ist «Öffnen» gesperrt. */
  onOpenOrder?: (orderId: string) => void
}

type DialogKind = 'none' | 'add' | 'copy' | 'transfer'

const noRows: DossierOrderRow[] = []

/** Einzug der Unteraufträge in der Spalte «Auftr.-Nr.» (wie im Original vor der Nummer). */
const indents = ['', 'ml-3', 'ml-6'] as const

const lockedTitle = 'Das Dossier ist inaktiv oder abgeschlossen, oder der Kunde ist gesperrt.'

export function DossierOrdersPanel({ dossierId, branchId, readOnly, locked, canTransfer, selected, onSelect, onOpenOrder }: DossierOrdersPanelProps) {
  const queryClient = useQueryClient()
  const headingId = useId()
  const { hasPermission } = useAuth()
  // Wer im Dossier Aufträge anlegt, kopiert, überträgt oder löscht, braucht auch das Recht der Maske
  // «Auftrag» (Vertrag M-9, Annahme N-1); der Server prüft beide Rechte.
  const canEditOrders = hasPermission(orderPermissions.edit)
  const canDelete = hasPermission(dossierPermissions.delete) && hasPermission(orderPermissions.delete)
  const { data, isLoading, error: loadError, refetch } = useDossierOrders(dossierId)
  const rows = data ?? noRows
  const [expanded, setExpanded] = useState<ReadonlySet<string>>(() => new Set())
  const [dialog, setDialog] = useState<DialogKind>('none')
  const [error, setError] = useState<ApiError | null>(null)
  const [notice, setNotice] = useState<string | null>(null)

  const counts = useMemo(() => childCounts(rows), [rows])
  // Unteraufträge sind wie im Original zugeklappt; sichtbar ist eine Zeile, deren übergeordnete Aufträge alle aufgeklappt sind.
  const visibleRows = useMemo(() => rows.filter((row) => ancestorsOf(rows, row).every((id) => expanded.has(id))), [rows, expanded])
  const selectedKey = selected === null ? null : orderRowKey(selected)

  /**
   * Nach einem Befehl: Liste, Schritte und Abschlussprüfung neu laden, dann den Auftrag wählen (neu
   * angelegt oder kopiert: der neue; sonst der bisherige, falls er noch da ist) und aufklappen, was ihn verbirgt.
   * Nach einem Transfer sind auch die Listen anderer Dossiers (des Ziels) veraltet.
   */
  const reloadAndSelect = async (orderId: string | null, allDossiers = false) => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: allDossiers ? dossierOrdersRootKey : dossierOrdersQueryKey(dossierId) }),
      queryClient.invalidateQueries({ queryKey: dossierAllStepsQueryKey(dossierId) }),
      queryClient.invalidateQueries({ queryKey: dossierClosingQueryKey(dossierId) }),
    ])
    const fresh = queryClient.getQueryData<DossierOrderRow[]>(dossierOrdersQueryKey(dossierId)) ?? noRows
    const row = orderId === null ? undefined : fresh.find((entry) => entry.orderId === orderId)
    if (row === undefined) {
      onSelect(null)
      return
    }
    const hidden = ancestorsOf(fresh, row)
    if (hidden.length > 0) {
      setExpanded((current) => new Set([...current, ...hidden]))
    }
    onSelect(row)
  }

  const remove = useMutation({
    mutationFn: (job: { orderId: string; version: number }) => dossierOrderApi.remove(dossierId, job.orderId, job.version),
    onSuccess: async () => {
      setError(null)
      await reloadAndSelect(null)
    },
    onError: (failure) => setError(orderFailure(failure)),
  })

  const busy = remove.isPending
  const barLocked = readOnly || locked
  const editLocked = barLocked || !canEditOrders
  const editReason = canEditOrders ? undefined : 'Ihnen fehlt das Recht, Aufträge zu bearbeiten.'
  const selectedOrderId = selected?.orderId ?? null

  const reasonOf = (needsSelection: boolean): string | undefined =>
    readOnly ? 'Sie dürfen im Dossier keine Aufträge bearbeiten.'
    : locked ? lockedTitle
    : needsSelection && selectedOrderId === null ? 'Zuerst einen Auftrag wählen.'
    : undefined

  const onDelete = () => {
    if (selected === null || selected.orderId === null || selected.orderVersion === null || barLocked || !canDelete || busy) {
      return
    }
    const children = counts.get(selected.orderId) ?? 0
    const question =
      children > 0
        ? `Soll der Auftrag ${orderLabel(selected)} gelöscht werden? Seine Unteraufträge bleiben bestehen.`
        : `Soll der Auftrag ${orderLabel(selected)} gelöscht werden?`
    if (!window.confirm(question)) {
      return
    }
    setNotice(null)
    remove.mutate({ orderId: selected.orderId, version: selected.orderVersion })
  }

  const toggle = (orderId: string) =>
    setExpanded((current) => {
      const next = new Set(current)
      if (next.has(orderId)) {
        next.delete(orderId)
      } else {
        next.add(orderId)
      }
      return next
    })

  const reload = () => {
    setError(null)
    void refetch()
  }

  const openDialog = (kind: DialogKind) => {
    setError(null)
    setNotice(null)
    setDialog(kind)
  }

  return (
    <section aria-labelledby={headingId} className="flex min-w-0 flex-col">
      {/* Leiste wie im Original: Hinzufügen | Löschen | Kopieren | Transfer. Sie bleibt beim Rollen oben stehen. */}
      <Bar className="sticky top-0 z-20 flex-wrap">
        <SectionTitle id={headingId} rule={false} className="mb-0 mr-1">
          Aufträge
        </SectionTitle>
        <div role="toolbar" aria-label="Aufträge" className="flex flex-wrap items-center">
          <Button variant="ghost" size="sm" icon="plus" disabled={editLocked || busy} title={reasonOf(false) ?? editReason} onClick={() => openDialog('add')}>
            Hinzufügen
          </Button>
          <ToolbarSeparator />
          <Button
            variant="ghost-danger"
            size="sm"
            icon="trash"
            disabled={barLocked || busy || !canDelete || selectedOrderId === null || selected?.orderVersion === null}
            title={reasonOf(true) ?? (canDelete ? undefined : 'Ihnen fehlt das Recht, Aufträge im Dossier zu löschen.')}
            onClick={onDelete}
          >
            {remove.isPending ? 'Löscht …' : 'Löschen'}
          </Button>
          <ToolbarSeparator />
          <Button
            variant="ghost"
            size="sm"
            icon="copy"
            disabled={editLocked || busy || selectedOrderId === null}
            title={reasonOf(true) ?? editReason}
            onClick={() => openDialog('copy')}
          >
            Kopieren
          </Button>
          <ToolbarSeparator />
          <Button
            variant="ghost"
            size="sm"
            disabled={editLocked || busy || !canTransfer || selectedOrderId === null}
            title={
              reasonOf(true) ??
              editReason ??
              (canTransfer ? 'Aufträge in ein anderes Dossier übertragen' : 'Nur Benutzer mit dem Kennzeichen «Auftragstransfer» übertragen Aufträge.')
            }
            onClick={() => openDialog('transfer')}
          >
            Transfer
          </Button>
        </div>
        {locked && (
          <ToolbarStatus icon="lock" title={lockedTitle}>
            gesperrt
          </ToolbarStatus>
        )}
      </Bar>

      {error && (
        <Banner tone="error" role="alert" card className="mx-4 my-2">
          <p className="font-medium">{error.message}</p>
          {error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {error.isConflict && <BannerAction onClick={reload}>Aktuellen Stand laden</BannerAction>}
        </Banner>
      )}

      {notice !== null && (
        <Banner tone="success" role="status" card className="mx-4 my-2" action={<BannerAction onClick={() => setNotice(null)}>Schliessen</BannerAction>}>
          <p>{notice}</p>
        </Banner>
      )}

      {loadError && !isRouteMissing(loadError) && (
        <Banner tone="error" role="alert" card className="mx-4 my-2" action={<BannerAction onClick={reload}>Erneut laden</BannerAction>}>
          <p className="font-medium">Die Aufträge konnten nicht geladen werden: {(loadError as Error).message}</p>
        </Banner>
      )}

      {visibleRows.length > 0 && (
        <Table dense singleLine aria-labelledby={headingId}>
          <TableHead sticky={false}>
            <tr>
              <Th className="w-36">Auftr.-Nr.</Th>
              <Th className="w-20">Aktion</Th>
              <Th>Checkliste</Th>
              <Th>Kunde</Th>
              <Th>Titel</Th>
            </tr>
          </TableHead>
          <tbody>
            {visibleRows.map((row) => {
              const key = orderRowKey(row)
              const isSelected = key === selectedKey
              const children = row.orderId === null ? 0 : (counts.get(row.orderId) ?? 0)
              const isExpanded = row.orderId !== null && expanded.has(row.orderId)
              const number = orderNumberText(row)
              return (
                <Tr key={key} selected={isSelected} muted={row.isOrderMissing} onClick={() => onSelect(row)}>
                  <Td>
                    <span className={cx('flex items-center gap-1', indents[Math.min(row.level, indents.length - 1)])}>
                      {children > 0 && row.orderId !== null ? (
                        <Button
                          variant="ghost"
                          size="sm"
                          icon={isExpanded ? 'chevronDown' : 'chevronRight'}
                          aria-expanded={isExpanded}
                          aria-label={`${isExpanded ? 'Unteraufträge ausblenden' : 'Unteraufträge zeigen'}: Auftrag ${number}`}
                          title={isExpanded ? 'Unteraufträge ausblenden' : `${children} ${children === 1 ? 'Unterauftrag' : 'Unteraufträge'} zeigen`}
                          onClick={(event) => {
                            // Auf- und Zuklappen wählt keine andere Zeile.
                            event.stopPropagation()
                            toggle(row.orderId ?? '')
                          }}
                        />
                      ) : (
                        <span aria-hidden="true" className="size-7 shrink-0" />
                      )}
                      <span className="tabular-nums">{number}</span>
                    </span>
                  </Td>
                  <Td>
                    <Button
                      size="sm"
                      disabled={row.orderId === null || onOpenOrder === undefined}
                      title={row.orderId === null ? 'Der Auftrag ist nicht übernommen.' : `Auftrag ${number} öffnen`}
                      onClick={() => {
                        if (row.orderId !== null) {
                          onOpenOrder?.(row.orderId)
                        }
                      }}
                    >
                      Öffnen
                    </Button>
                  </Td>
                  <Td>{row.dossierOrderId === null ? <span className="text-ink-subtle">ohne Checkliste</span> : row.checklistName}</Td>
                  <Td>{row.customerName}</Td>
                  <Td flush>
                    <CellButton selected={isSelected}>
                      {row.isOrderMissing ? (
                        <span className="text-ink-subtle">(Auftrag nicht übernommen)</span>
                      ) : (
                        row.title || <span className="text-ink-subtle">(ohne Titel)</span>
                      )}
                    </CellButton>
                  </Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
      )}
      {isLoading && (
        <ListMessage loading dense>
          Lädt …
        </ListMessage>
      )}
      {!isLoading && !loadError && rows.length === 0 && <ListMessage dense>Das Dossier hat noch keine Aufträge.</ListMessage>}

      {dialog === 'add' && (
        <OrderChecklistDialog
          title="Auftrag hinzufügen"
          intro="Der neue Auftrag erhält die Schritte der gewählten Auftrags-Checkliste."
          branchId={branchId}
          onClose={() => setDialog('none')}
          submit={async (checklistId) => {
            const orderId = await dossierOrderApi.add(dossierId, checklistId)
            setDialog('none')
            await reloadAndSelect(orderId)
          }}
        />
      )}
      {dialog === 'copy' && selected !== null && selected.orderId !== null && (
        <CopyOrderDialog
          source={selected}
          branchId={branchId}
          onClose={() => setDialog('none')}
          submit={async ({ checklistId, asSubOrder }) => {
            const orderId = await dossierOrderApi.copy(dossierId, selected.orderId ?? '', checklistId, asSubOrder)
            setDialog('none')
            await reloadAndSelect(orderId)
          }}
        />
      )}
      {dialog === 'transfer' && (
        <TransferOrdersDialog
          dossierId={dossierId}
          rows={rows}
          selected={selected}
          onClose={() => setDialog('none')}
          submit={async ({ orderIds, target }) => {
            await dossierOrderApi.transfer(dossierId, orderIds, target.id)
            setDialog('none')
            const targetLabel = formatDossierNumber(target.number) || target.name1
            setNotice(orderIds.length === 1 ? `Der Auftrag wurde ins Dossier ${targetLabel} übertragen.` : `${orderIds.length} Aufträge wurden ins Dossier ${targetLabel} übertragen.`)
            await reloadAndSelect(selectedOrderId, true)
          }}
        />
      )}
    </section>
  )
}

// ---------------------------------------------------------------------------------------------
// Bereich «Aufträge» (linke Spalte der Maske) und Auftrags-Checkliste (rechte Spalte)
// ---------------------------------------------------------------------------------------------

/** Angaben, die beide Bereiche brauchen. */
interface OrdersAreaBase {
  /** `capabilities.orders`: Ohne angeschlossenen Auftrag bleiben die Bereiche bei «folgt». */
  available: boolean
  /** Das geladene Dossier; `null` vor dem Aktivieren (Entwurf im Browser). */
  dossierId: string | null
  branchId: string | null
  /** Ohne Schreibrecht. */
  readOnly: boolean
  /** R-24 (siehe `DossierOrdersPanelProps.locked`). */
  locked: boolean
  /**
   * Schlüssel (`orderRowKey`) des in der Liste «Aufträge» gewählten Auftrags. Die Maske führt ihn, weil
   * die Liste in der linken und die Auftrags-Checkliste in der rechten Spalte steht.
   */
  selectedKey: string | null
}

export interface DossierOrdersAreaProps extends OrdersAreaBase {
  canTransfer: boolean
  onSelectKey: (key: string | null) => void
  onOpenOrder?: (orderId: string) => void
}

export interface DossierOrderChecklistAreaProps extends OrdersAreaBase {
  /** Schritte nur lesen (ohne Schreibrecht, inaktives Dossier); ein abgeschlossenes Dossier bleibt bearbeitbar (R-25). */
  stepsReadOnly: boolean
  /** Schritt-Aktion der Auftrags-Checkliste (Auftrag öffnen …), wie bei der Dossier-Checkliste. */
  onRunAction?: (step: DossierStepRow) => void
  /** Ein Schritt oder eine Checkliste wurde gespeichert. */
  onChanged?: () => void
}

/** Der Bereich, solange der Auftrag nicht angeschlossen ist – derselbe Hinweis wie bisher. */
function OrdersPending() {
  return (
    <section aria-label="Aufträge" className="border-t border-line pb-1">
      <SectionTitle className="mb-1 px-4 pt-3" addon={<Badge>folgt</Badge>}>
        Aufträge
      </SectionTitle>
      <ListMessage dense>Die Aufträge des Dossiers erscheinen hier, sobald die Maske «Auftrag» angeschlossen ist.</ListMessage>
    </section>
  )
}

/**
 * Bereich «Aufträge» (Original `gbxProjectOrder`): unten in der linken Spalte der Maske, unter der
 * Dossier-Checkliste. Die Checkliste des gewählten Auftrags zeigt `DossierOrderChecklistArea` in der
 * rechten Spalte.
 */
export function DossierOrdersArea(props: DossierOrdersAreaProps) {
  if (!props.available) {
    return <OrdersPending />
  }
  if (props.dossierId === null) {
    return (
      <section aria-label="Aufträge" className="border-t border-line pb-1">
        <SectionTitle className="mb-1 px-4 pt-3">Aufträge</SectionTitle>
        <ListMessage dense>Aufträge lassen sich nach dem Aktivieren des Dossiers hinzufügen.</ListMessage>
      </section>
    )
  }
  // Ein anderes Dossier beginnt mit zugeklappten Unteraufträgen.
  return <OrdersList key={props.dossierId} {...props} dossierId={props.dossierId} />
}

function OrdersList(props: DossierOrdersAreaProps & { dossierId: string }) {
  const { dossierId, branchId, readOnly, locked, canTransfer, selectedKey, onSelectKey, onOpenOrder } = props
  const queryClient = useQueryClient()
  const orders = useDossierOrders(dossierId)
  const rows = orders.data ?? noRows
  // Die Zeile kommt immer aus der aktuellen Liste: Nach dem Neuladen trägt sie die neue Versionsmarke.
  const selected = selectedKey === null ? null : (rows.find((row) => orderRowKey(row) === selectedKey) ?? null)

  // «Aktualisieren» der Maske lädt das Dossier neu; die Auftragsliste zieht danach nach.
  const detailFetching = useIsFetching({ queryKey: dossierDetailQueryKey(dossierId) }) > 0
  const wasFetching = useRef(detailFetching)
  useEffect(() => {
    if (wasFetching.current && !detailFetching) {
      void queryClient.invalidateQueries({ queryKey: dossierOrdersQueryKey(dossierId) })
    }
    wasFetching.current = detailFetching
  }, [detailFetching, dossierId, queryClient])

  // Die Route der Aufträge fehlt noch (Paket 3 nicht zusammengeführt): wie bisher «folgt».
  if (isRouteMissing(orders.error)) {
    return <OrdersPending />
  }

  return (
    <div className="border-t border-line pb-1">
      <DossierOrdersPanel
        dossierId={dossierId}
        branchId={branchId}
        readOnly={readOnly}
        locked={locked}
        canTransfer={canTransfer}
        selected={selected}
        onSelect={(row) => onSelectKey(row === null ? null : orderRowKey(row))}
        onOpenOrder={onOpenOrder}
      />
    </div>
  )
}

/** Die Auftrags-Checkliste ohne Schritte: Titel und ein Hinweis. */
function OrderChecklistNote({ pending = false, children }: { pending?: boolean; children: ReactNode }) {
  return (
    <section aria-label="Auftrags-Checkliste" className="pb-1">
      <SectionTitle className="mb-1 px-4 pt-3" addon={pending ? <Badge>folgt</Badge> : undefined}>
        Auftrags-Checkliste
      </SectionTitle>
      {children}
    </section>
  )
}

/**
 * Auftrags-Checkliste (Original `gbxProjectOrderChecklist`): die Schritte des Auftrags, der in der
 * Liste «Aufträge» gewählt ist. Sie füllt die rechte Spalte der Maske.
 */
export function DossierOrderChecklistArea(props: DossierOrderChecklistAreaProps) {
  if (!props.available) {
    return (
      <OrderChecklistNote pending>
        <ListMessage dense>Die Checkliste des gewählten Auftrags erscheint hier, sobald die Maske «Auftrag» angeschlossen ist.</ListMessage>
      </OrderChecklistNote>
    )
  }
  if (props.dossierId === null) {
    return (
      <OrderChecklistNote>
        <ListMessage dense>Kein Auftrag gewählt.</ListMessage>
      </OrderChecklistNote>
    )
  }
  return <OrderChecklist key={props.dossierId} {...props} dossierId={props.dossierId} />
}

function OrderChecklist(props: DossierOrderChecklistAreaProps & { dossierId: string }) {
  const { dossierId, branchId, readOnly, locked, stepsReadOnly, selectedKey, onRunAction, onChanged } = props
  const queryClient = useQueryClient()
  // Dieselbe Abfrage wie die Liste «Aufträge» in der linken Spalte.
  const orders = useDossierOrders(dossierId)
  const [linkDialog, setLinkDialog] = useState(false)
  const rows = orders.data ?? noRows
  const selected = selectedKey === null ? null : (rows.find((row) => orderRowKey(row) === selectedKey) ?? null)

  if (isRouteMissing(orders.error)) {
    return (
      <OrderChecklistNote pending>
        <ListMessage dense>Die Checkliste des gewählten Auftrags erscheint hier, sobald die Maske «Auftrag» angeschlossen ist.</ListMessage>
      </OrderChecklistNote>
    )
  }

  const canLink = !readOnly && !locked && selected !== null && selected.orderId !== null

  return (
    <>
      {selected !== null && selected.dossierOrderId !== null ? (
        <DossierChecklistPanel
          key={selected.dossierOrderId}
          dossierId={dossierId}
          dossierOrderId={selected.dossierOrderId}
          title="Auftrags-Checkliste"
          branchId={branchId}
          readOnly={stepsReadOnly}
          onRunAction={onRunAction}
          onChanged={onChanged}
        />
      ) : (
        <OrderChecklistNote>
          {selected === null ? (
            <ListMessage dense>Kein Auftrag gewählt.</ListMessage>
          ) : (
            <>
              <ListMessage dense>Dieser Auftrag hat keine Checkliste.</ListMessage>
              {selected.orderId !== null && (
                <div className="px-4 pb-2">
                  <Button
                    size="sm"
                    disabled={!canLink}
                    title={readOnly ? 'Sie dürfen im Dossier keine Aufträge bearbeiten.' : locked ? lockedTitle : undefined}
                    onClick={() => setLinkDialog(true)}
                  >
                    Checkliste nachtragen
                  </Button>
                </div>
              )}
            </>
          )}
        </OrderChecklistNote>
      )}

      {linkDialog && selected !== null && selected.orderId !== null && (
        <OrderChecklistDialog
          title="Auftrags-Checkliste"
          intro={`Checkliste für den Auftrag ${orderLabel(selected)}.`}
          branchId={branchId}
          onClose={() => setLinkDialog(false)}
          submit={async (checklistId) => {
            await dossierOrderApi.assignChecklist(dossierId, selected.orderId ?? '', checklistId)
            setLinkDialog(false)
            await Promise.all([
              queryClient.invalidateQueries({ queryKey: dossierOrdersQueryKey(dossierId) }),
              queryClient.invalidateQueries({ queryKey: dossierAllStepsQueryKey(dossierId) }),
            ])
            onChanged?.()
          }}
        />
      )}
    </>
  )
}
