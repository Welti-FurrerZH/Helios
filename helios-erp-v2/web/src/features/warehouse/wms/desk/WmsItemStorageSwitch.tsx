import { useQuery, useQueryClient } from '@tanstack/react-query'
import { type JSX, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Banner } from '../../../../components/ui'
import { useAuth } from '../../../auth/authContext'
import { itemApi, itemOptionQueryKey } from '../../../item/items/itemApi'
import { ItemStorageTab, type ItemStorageTabProps } from '../../bookings/ItemStorageTab'
import type { WarehouseDrop, WarehouseNodeRef } from '../../structure/warehouseTypes'
import { ClientFilter } from '../shared/ClientFilter'
import { useLastClient } from '../shared/useLastClient'
import { wmsClientLabel } from '../shared/wmsFormat'
import { WmsDeskBookingTab } from './WmsDeskBookingTab'
import { deskPermissions, type WmsDeskItem, wmsDeskApi, wmsDeskClientsQueryKey } from './wmsDeskApi'

// Hülle um den Reiter «Artikel-Lagerung» der Maske «Lager» (Entwurf Teil 2 2.12, 4.8 WR-M75, 6.5, 8.6;
// Einsatzstelle `WarehousePage.tsx` an Stelle von `ItemStorageTab`, eingetragen vom Koordinator).
// Ohne `warehouse.wms.deskbookings.view` ist sie nur der Reiter von LB. Sonst bildet sie die Zeile
// «Lagerkunde» (Platz von «Mandant Filter», `WCTX/Warehouse:1362-1363`) einmal und reicht sie als
// `filterRow` an beide Erfassungen, die eingehängt bleiben: «– (Artikel)» zeigt den Reiter von LB,
// ein Lagerkunde die Erfassung der Kundenartikel. Ein gezogener Bestandsknoten wird zuerst geprüft.

/** Schlüssel der gemerkten Wahl (`useLastClient`). */
const lastClientKey = 'Warehouse.ItemStorage'

const messageOf = (failure: unknown) => (failure instanceof Error ? failure.message : 'Der Aufruf ist gescheitert.')

type DroppedNode = WarehouseDrop | WarehouseNodeRef

export function WmsItemStorageSwitch(props: ItemStorageTabProps): JSX.Element {
  const { hasPermission } = useAuth()
  if (!hasPermission(deskPermissions.stockView) || !hasPermission(deskPermissions.view)) {
    return <ItemStorageTab {...props} />
  }
  return <DeskSwitch {...props} />
}

function DeskSwitch({ selectedNode, droppedNode, onBooked }: ItemStorageTabProps) {
  const queryClient = useQueryClient()
  const [remembered, remember] = useLastClient(lastClientKey)
  const clients = useQuery({ queryKey: wmsDeskClientsQueryKey, queryFn: wmsDeskApi.clients, staleTime: 60_000 })
  const options = useMemo(() => (clients.data ?? []).map((client) => ({ id: client.clientId, label: wmsClientLabel(client) })), [clients.data])
  // Die gemerkte Wahl gilt nur, solange der Lagerkunde in der Liste steht (Sichtbereich, aktiv).
  const clientId = remembered !== null && options.some((option) => option.id === remembered) ? remembered : null

  // Lagerkunde der Erfassung der Kundenartikel: bleibt eingehängt, auch während «–» gewählt ist.
  const [deskClient, setDeskClient] = useState<string | null>(null)
  if (clientId !== null && clientId !== deskClient) {
    setDeskClient(clientId)
  }
  const deskClientName = options.find((option) => option.id === deskClient)?.label ?? ''

  const [deskLines, setDeskLines] = useState(0)
  const [deskDrop, setDeskDrop] = useState<{ node: DroppedNode; item: WmsDeskItem | null } | null>(null)
  const [articleDrop, setArticleDrop] = useState<DroppedNode | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const onLineCountChange = useCallback((count: number) => setDeskLines(count), [])

  /** Wechsel des Lagerkunden; liegen Zeilen eines anderen Lagerkunden in der Liste, erst nach Rückfrage (4.8). */
  const choose = (next: string | null): boolean => {
    if (next === clientId) {
      return true
    }
    if (next !== null && deskClient !== null && next !== deskClient && deskLines > 0 && !window.confirm(`Die erfasste Liste von ${deskClientName} wird geleert. Fortfahren?`)) {
      return false
    }
    remember(next)
    setNotice(null)
    return true
  }

  // Gezogene Knoten: ein Bestand wird geprüft (Kundenartikel?), alles andere geht an die sichtbare Erfassung.
  const lastDrop = useRef<WarehouseNodeRef | null>(null)
  useEffect(() => {
    if (droppedNode === null || droppedNode === lastDrop.current) {
      return undefined
    }
    lastDrop.current = droppedNode
    const node = droppedNode
    if (node.kind !== 'stock' || !node.itemId) {
      if (clientId === null) {
        setArticleDrop(node)
      } else {
        setDeskDrop({ node, item: null })
      }
      return undefined
    }
    const itemId = node.itemId
    let cancelled = false
    void wmsDeskApi
      .item(itemId)
      .then(async (item) => {
        if (cancelled) {
          return
        }
        if (item !== null) {
          // Ein Kundenartikel: sein Lagerkunde wird gewählt, Artikel und Quelle vorbelegt.
          if (choose(item.clientId)) {
            setDeskDrop({ node, item })
          }
          return
        }
        if (clientId === null) {
          setArticleDrop(node)
          return
        }
        const option = await queryClient.fetchQuery({ queryKey: itemOptionQueryKey(itemId), queryFn: () => itemApi.option(itemId) }).catch(() => null)
        const label = option === null ? 'Der Artikel' : `${option.number} ${option.name}`.trim()
        setNotice(`${label} ist kein Kundenartikel. Wählen Sie im Feld „Lagerkunde" den Eintrag „–", um ihn zu buchen.`)
      })
      .catch((error: unknown) => setNotice(messageOf(error)))
    return () => {
      cancelled = true
    }
    // Abhängig nur vom Wurf: Jeder Wurf ist ein neues Objekt.
  }, [droppedNode])

  const filterRow = (
    <div className="flex shrink-0 flex-col gap-1 border-b border-line bg-surface px-4 py-1.5">
      <ClientFilter value={clientId} onChange={(next) => void choose(next)} allowAll allLabel="– (Artikel)" options={options} disabled={clients.isLoading} />
      {clients.error && <p className="text-xs text-danger-text">{messageOf(clients.error)}</p>}
      {notice !== null && (
        <Banner tone="warning" role="status">
          {notice}
        </Banner>
      )}
    </div>
  )

  // Beide Erfassungen bleiben eingehängt; Auswahl, Wurf und «gebucht» gehen nur an die sichtbare (WR-M75).
  // `filterRow` erreicht den Reiter von LB über die Ergänzung seiner Eigenschaften (Einsatzstelle 6.5, 8.8).
  const articleVisible = clientId === null
  const articleProps = {
    selectedNode: articleVisible ? selectedNode : null,
    droppedNode: articleVisible ? articleDrop : null,
    onBooked: articleVisible ? onBooked : () => undefined,
    filterRow,
  }
  return (
    <div className="flex min-h-0 flex-1 flex-col">
      <div className={articleVisible ? 'flex min-h-0 flex-1 flex-col' : 'hidden'}>
        <ItemStorageTab {...articleProps} />
      </div>
      {deskClient !== null && (
        <div className={articleVisible ? 'hidden' : 'flex min-h-0 flex-1 flex-col'}>
          <WmsDeskBookingTab
            clientId={deskClient}
            clientName={deskClientName}
            presetItem={deskDrop?.item ?? null}
            selectedNode={articleVisible ? null : selectedNode}
            droppedNode={articleVisible ? null : (deskDrop?.node ?? null)}
            onBooked={articleVisible ? () => undefined : onBooked}
            filterRow={filterRow}
            onLineCountChange={onLineCountChange}
          />
        </div>
      )}
    </div>
  )
}
