import { useQuery, useQueryClient } from '@tanstack/react-query'
import { type KeyboardEvent, type PointerEvent as ReactPointerEvent, useCallback, useEffect, useMemo, useState } from 'react'
import {
  Banner,
  MainPane,
  Screen,
  SidePane,
  Split,
  TabBar,
  TabButton,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
} from '../../../components/ui'
import type { ScreenProps } from '../../../app/screenProps'
import { useAuth } from '../../auth/authContext'
import { ContainerList } from './ContainerList'
import { ContentList } from './ContentList'
import { WmsItemStorageSwitch } from '../wms/desk/WmsItemStorageSwitch'
import { WmsWarehouseMenu } from '../wms/structure/WmsWarehouseMenu'
import { WarehousePrintDialog } from '../print/WarehousePrintDialog'
import { LocationDialog } from './LocationDialog'
import { type StructureSelection, LocationTreePane } from './LocationTreePane'
import { NewLocationMenu } from './NewLocationMenu'
import {
  type ContainerRow,
  type ContentRow,
  type LocationDetail,
  type LocationNode,
  locationDetailQueryKey,
  locationTreeQueryKey,
  structureApi,
  structureQueryKey,
  warehouseCapabilitiesQueryKey,
} from './structureApi'
import { ConfirmDialog, MoveDialog, RenameDialog, SharesDialog } from './StructureDialogs'
import { type DragSource, type DropTarget, useStructureDrag } from './useStructureDrag'
import { buildIndex, canDropOn, expandableIds, type LocationIndex, pathOf } from './warehouseTree'
import { canContain, isMovableKind, type LocationKind, locationKindNames, type WarehouseDrop, type WarehouseNodeRef } from './warehouseTypes'

// Maske «Lager» (Context `Warehouse`; Entwurf «Lager» 2.1, 8.5): links der Baum, rechts oben die
// Inhaltsliste des gewählten Orts, darunter die Reiter «Container», «Palettenplatz/Liftvan» und
// «Artikel-Lagerung». Jede Änderung der Struktur ist ein eigener Befehl und sofort gespeichert
// (A-L04, W-L19); Rechte und Sichtbereich (R-L05) prüft der Server.

const permissions = {
  edit: 'warehouse.stock.edit',
  remove: 'warehouse.stock.delete',
  administrator: 'system.administrator',
} as const

type Tab = 'containers' | 'liftvans' | 'items'

type DialogState =
  | { type: 'create'; kind: LocationKind; parent: LocationNode | null }
  | { type: 'edit'; detail: LocationDetail }
  | { type: 'shares'; detail: LocationDetail }
  | { type: 'rename'; node: LocationNode }
  | { type: 'move'; node: LocationNode }
  | { type: 'delete'; node: LocationNode }
  | { type: 'dropMove'; node: LocationNode; targetId: string | null }

/** Ort und alle Vorfahren (zum Aufklappen bis zu einem Ort). */
function ancestorsOf(index: LocationIndex, id: string): string[] {
  const result: string[] = []
  const seen = new Set<string>()
  let current = index.byId.get(id)
  while (current?.parentId && !seen.has(current.parentId)) {
    seen.add(current.parentId)
    result.push(current.parentId)
    current = index.byId.get(current.parentId)
  }
  return result
}

function toNodeRef(index: LocationIndex, selection: StructureSelection): WarehouseNodeRef | null {
  if (selection.type === 'location') {
    const node = index.byId.get(selection.id)
    return node ? { kind: node.kind, locationId: node.id, path: pathOf(index, node.id) } : null
  }
  return {
    kind: selection.type,
    locationId: selection.locationId,
    itemId: selection.itemId ?? undefined,
    quantity: selection.quantity ?? undefined,
    path: pathOf(index, selection.locationId),
  }
}

export function WarehousePage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  const canEdit = hasPermission(permissions.edit)
  const canDelete = hasPermission(permissions.remove)
  const isAdministrator = hasPermission(permissions.administrator)

  const tree = useQuery({ queryKey: locationTreeQueryKey, queryFn: structureApi.tree })
  const capabilities = useQuery({ queryKey: warehouseCapabilitiesQueryKey, queryFn: structureApi.capabilities })
  const index = useMemo(() => buildIndex(tree.data ?? []), [tree.data])

  // Auswahl im Baum (bestimmt die Inhaltsliste) und die gewählte Zeile der Inhaltsliste.
  const [selection, setSelection] = useState<StructureSelection | null>(null)
  const [row, setRow] = useState<ContentRow | null>(null)
  const [expanded, setExpanded] = useState<ReadonlySet<string>>(() => new Set())
  const [contentOpen, setContentOpen] = useState<ReadonlySet<string>>(() => new Set())
  const [showTree, setShowTree] = useState(true)
  const [tab, setTab] = useState<Tab>('containers')
  const [dialog, setDialog] = useState<DialogState | null>(null)
  const [dialogKey, setDialogKey] = useState(0)
  const [dialogDirty, setDialogDirty] = useState(false)
  const [notice, setNotice] = useState<string | null>(null)
  const [droppedNode, setDroppedNode] = useState<WarehouseDrop | null>(null)
  const [printOpen, setPrintOpen] = useState(false)

  useEffect(() => {
    onDirtyChange?.(dialogDirty)
  }, [dialogDirty, onDirtyChange])

  const refresh = useCallback(() => queryClient.invalidateQueries({ queryKey: structureQueryKey }), [queryClient])

  // Gilt für Leiste und Reiter «Artikel-Lagerung»: die gewählte Zeile, sonst der Knoten im Baum.
  const current: StructureSelection | null = row
    ? row.rowKind === 'location'
      ? { type: 'location', id: row.id }
      : { type: row.rowKind, id: row.id, locationId: row.locationId ?? '', itemId: row.itemId, quantity: row.quantity, name: row.name }
    : selection
  const currentLocationId = current?.type === 'location' ? current.id : null
  const currentNode = currentLocationId ? (index.byId.get(currentLocationId) ?? null) : null
  const contentLocationId = selection === null ? null : selection.type === 'location' ? selection.id : selection.locationId
  const selectedRef = current ? toNodeRef(index, current) : null

  const select = (next: StructureSelection | null) => {
    setSelection(next)
    setRow(null)
    setNotice(null)
  }

  const reveal = (id: string) => {
    setExpanded((open) => new Set([...open, ...ancestorsOf(index, id)]))
  }

  const toggle = (node: LocationNode) => {
    const open = expanded.has(node.id)
    setExpanded((current) => {
      const next = new Set(current)
      if (open) {
        next.delete(node.id)
      } else {
        next.add(node.id)
      }
      return next
    })
    setContentOpen((current) => {
      const next = new Set(current)
      if (open || !node.hasContent) {
        next.delete(node.id)
      } else {
        next.add(node.id)
      }
      return next
    })
  }

  const openProperties = async (id: string) => {
    setNotice(null)
    try {
      const detail = await queryClient.fetchQuery({ queryKey: locationDetailQueryKey(id), queryFn: () => structureApi.get(id), staleTime: 0 })
      setDialogKey((key) => key + 1)
      setDialog({ type: 'edit', detail })
    } catch (error) {
      setNotice((error as Error).message)
    }
  }

  const afterChange = (detail: LocationDetail | null) => {
    setDialog(null)
    setDialogDirty(false)
    void refresh()
    if (detail) {
      reveal(detail.id)
    }
  }

  // ---- Neu ------------------------------------------------------------------------------------

  const isAllowed = (kind: LocationKind): boolean => {
    if (kind === 1 || isMovableKind(kind)) {
      return true
    }
    return currentNode !== null && canContain(currentNode.kind, kind)
  }

  const create = (kind: LocationKind) => {
    const parent = kind !== 1 && currentNode !== null && canContain(currentNode.kind, kind) ? currentNode : null
    setDialogKey((key) => key + 1)
    setDialog({ type: 'create', kind, parent })
  }

  // ---- Ziehen ---------------------------------------------------------------------------------

  const onDrop = (source: DragSource, target: DropTarget) => {
    if (target.type === 'booking') {
      setTab('items')
      setDroppedNode({ ...source.node, dropTarget: target.field })
      return
    }
    const kind = source.node.kind
    if (!canEdit || kind === 'stock' || kind === 'occupancy' || source.version === null) {
      return
    }
    const node: LocationNode = index.byId.get(source.node.locationId) ?? {
      id: source.node.locationId,
      parentId: null,
      kind,
      label: source.label,
      isCheckedIn: false,
      hasContent: false,
      version: source.version,
    }
    if (target.type === 'checkout') {
      if (isMovableKind(kind) && node.parentId !== null) {
        setDialog({ type: 'dropMove', node, targetId: null })
      }
      return
    }
    if (canDropOn(index, node.id, kind, target.id)) {
      setDialog({ type: 'dropMove', node, targetId: target.id })
    }
  }

  const { drag, start } = useStructureDrag(onDrop)

  const dragLocation = (event: ReactPointerEvent<Element>, node: LocationNode) =>
    start(event, { node: { kind: node.kind, locationId: node.id, path: pathOf(index, node.id) }, label: node.label, version: node.version })

  const dragContent = (event: ReactPointerEvent<Element>, content: ContentRow) => {
    if (content.rowKind === 'location') {
      const node = index.byId.get(content.id)
      if (node) {
        dragLocation(event, node)
      }
      return
    }
    const locationId = content.locationId ?? ''
    start(event, {
      node: {
        kind: content.rowKind,
        locationId,
        itemId: content.itemId ?? undefined,
        quantity: content.quantity ?? undefined,
        path: pathOf(index, locationId),
      },
      label: content.name,
      version: null,
    })
  }

  const dragContainer = (event: ReactPointerEvent<Element>, container: ContainerRow) =>
    start(event, {
      node: { kind: container.kind, locationId: container.id, path: container.path },
      label: container.number || container.name,
      version: container.version,
    })

  const dragKind = drag && typeof drag.source.node.kind === 'number' ? drag.source.node.kind : null
  const dropAllowed = (targetId: string) => dragKind !== null && canDropOn(index, drag?.source.node.locationId ?? '', dragKind, targetId)
  const checkOutTarget =
    drag?.target?.type === 'checkout' && dragKind !== null && isMovableKind(dragKind) && (index.byId.get(drag.source.node.locationId)?.parentId ?? null) !== null

  // ---- Tasten ---------------------------------------------------------------------------------

  const onKeyDown = (event: KeyboardEvent<HTMLElement>) => {
    if (event.key === 'F2' && active && canEdit && currentNode && dialog === null) {
      event.preventDefault()
      setDialog({ type: 'rename', node: currentNode })
    }
  }

  const dropMoveText = (node: LocationNode, targetId: string | null) =>
    targetId === null
      ? `«${node.label}» auschecken (nicht im Lager)? Der Bestand bleibt am ${locationKindNames[node.kind]}.`
      : `«${node.label}» nach «${pathOf(index, targetId)}» verschieben?`

  return (
    <Screen onKeyDown={onKeyDown}>
      <Toolbar>
        <NewLocationMenu disabled={!canEdit} isAllowed={isAllowed} onSelect={create} />
        <ToolbarButton icon="edit" disabled={currentLocationId === null} onClick={() => currentLocationId && void openProperties(currentLocationId)}>
          Eigenschaften
        </ToolbarButton>
        <ToolbarButton disabled={!canEdit || currentNode === null} title="F2" onClick={() => currentNode && setDialog({ type: 'rename', node: currentNode })}>
          Umbenennen
        </ToolbarButton>
        <ToolbarButton
          icon="arrowRight"
          disabled={!canEdit || currentNode === null || currentNode.kind === 1}
          onClick={() => currentNode && setDialog({ type: 'move', node: currentNode })}
        >
          Verschieben nach …
        </ToolbarButton>
        <ToolbarButton icon="trash" danger disabled={!canDelete || currentNode === null} onClick={() => currentNode && setDialog({ type: 'delete', node: currentNode })}>
          Löschen
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="print" onClick={() => setPrintOpen(true)}>
          Drucken
        </ToolbarButton>
        <WmsWarehouseMenu selectedNode={selectedRef} onChanged={() => void refresh()} />
        <ToolbarButton icon="refresh" onClick={() => void refresh()}>
          Aktualisieren
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton aria-pressed={showTree} onClick={() => setShowTree((value) => !value)}>
          Baumansicht
        </ToolbarButton>
        <ToolbarButton icon="chevronDown" disabled={!showTree} onClick={() => setExpanded(expandableIds(index, null))}>
          Expandieren
        </ToolbarButton>
        <ToolbarButton
          icon="chevronUp"
          disabled={!showTree}
          onClick={() => {
            setExpanded(new Set())
            setContentOpen(new Set())
          }}
        >
          Kollabieren
        </ToolbarButton>
      </Toolbar>
      {tree.error && (
        <Banner tone="error" role="alert" className="mx-4 mt-2">
          {(tree.error as Error).message}
        </Banner>
      )}
      {notice && (
        <Banner tone="error" role="alert" className="mx-4 mt-2">
          {notice}
        </Banner>
      )}
      {capabilities.data && !capabilities.data.names && (
        <Banner tone="neutral" className="mx-4 mt-2">
          Namen von Kunden und Bereichen sind nicht angeschlossen; die Maske zeigt sie leer.
        </Banner>
      )}
      <Split>
        {showTree && (
          <SidePane className="w-80">
            <LocationTreePane
              index={index}
              loading={tree.isLoading}
              selection={selection}
              onSelect={select}
              expanded={expanded}
              contentOpen={contentOpen}
              onToggle={toggle}
              onOpenContent={(id) => setContentOpen((open) => new Set([...open, id]))}
              drag={drag}
              canDropOn={dropAllowed}
              onDragLocation={canEdit ? dragLocation : null}
              onDragContent={canEdit ? dragContent : null}
            />
          </SidePane>
        )}
        <MainPane>
          <div className="flex h-[30%] min-h-40 shrink-0 flex-col border-b border-line">
            <ContentList
              locationId={contentLocationId}
              index={index}
              selectedRowId={row?.id ?? (selection && selection.type !== 'location' ? selection.id : null)}
              onSelectRow={setRow}
              onOpenLocation={(id) => {
                select({ type: 'location', id })
                reveal(id)
              }}
              onDragRow={canEdit ? dragContent : null}
            />
          </div>
          <TabBar>
            <TabButton tab="containers" current={tab} onSelect={setTab}>
              Container
            </TabButton>
            <TabButton tab="liftvans" current={tab} onSelect={setTab}>
              Palettenplatz/Liftvan
            </TabButton>
            <TabButton tab="items" current={tab} onSelect={setTab}>
              Artikel-Lagerung
            </TabButton>
          </TabBar>
          {(tab === 'containers' || tab === 'liftvans') && (
            <ContainerList
              key={tab}
              kind={tab === 'containers' ? 5 : 6}
              selectedId={contentLocationId}
              onSelect={(container) => select({ type: 'location', id: container.id })}
              onOpen={(container) => void openProperties(container.id)}
              onAdd={canEdit ? () => create(tab === 'containers' ? 5 : 6) : null}
              onDragRow={canEdit ? dragContainer : null}
              checkOutTarget={checkOutTarget}
            />
          )}
          {tab === 'items' && (
            <div className="flex min-h-0 flex-1 flex-col" data-warehouse-booking="">
              <WmsItemStorageSwitch selectedNode={selectedRef} droppedNode={droppedNode} onBooked={() => void refresh()} />
            </div>
          )}
        </MainPane>
      </Split>

      {drag && (
        <div
          className="pointer-events-none fixed z-50 max-w-64 truncate rounded-control border border-line bg-surface-raised px-2 py-1 text-xs shadow-overlay"
          style={{ left: drag.x + 12, top: drag.y + 12 }}
          aria-hidden="true"
        >
          {drag.source.label}
        </div>
      )}

      {(dialog?.type === 'create' || dialog?.type === 'edit') && (
        <LocationDialog
          key={dialogKey}
          mode={
            dialog.type === 'create'
              ? { type: 'create', kind: dialog.kind, parent: dialog.parent }
              : { type: 'edit', detail: dialog.detail }
          }
          isAdministrator={isAdministrator}
          onClose={() => {
            setDialog(null)
            setDialogDirty(false)
          }}
          onSaved={(detail) => {
            if (dialog.type === 'create') {
              select({ type: 'location', id: detail.id })
            }
            afterChange(detail)
          }}
          onEditShares={(detail) => setDialog({ type: 'shares', detail })}
          onDirtyChange={setDialogDirty}
        />
      )}
      {dialog?.type === 'shares' && (
        <SharesDialog
          detail={dialog.detail}
          onClose={() => setDialog({ type: 'edit', detail: dialog.detail })}
          onDone={(detail) => {
            void refresh()
            setDialog({ type: 'edit', detail })
          }}
        />
      )}
      {dialog?.type === 'rename' && <RenameDialog node={dialog.node} onClose={() => setDialog(null)} onDone={afterChange} />}
      {dialog?.type === 'move' && <MoveDialog node={dialog.node} index={index} onClose={() => setDialog(null)} onDone={afterChange} />}
      {dialog?.type === 'delete' && (
        <ConfirmDialog
          title={`${locationKindNames[dialog.node.kind]} löschen`}
          message={`«${dialog.node.label}» löschen? Das geht nur ohne untergeordnete Orte, ohne Bestand und ohne Belegung.`}
          confirmLabel="Löschen"
          danger
          run={() => structureApi.remove(dialog.node.id, dialog.node.version)}
          onClose={() => setDialog(null)}
          onDone={() => {
            select(null)
            afterChange(null)
          }}
        />
      )}
      {dialog?.type === 'dropMove' && (
        <ConfirmDialog
          title={dialog.targetId === null ? 'Auschecken' : 'Verschieben'}
          message={dropMoveText(dialog.node, dialog.targetId)}
          confirmLabel={dialog.targetId === null ? 'Auschecken' : 'Verschieben'}
          run={() => structureApi.move(dialog.node.id, dialog.node.version, dialog.targetId)}
          onClose={() => setDialog(null)}
          onDone={() => afterChange(null)}
        />
      )}
      <WarehousePrintDialog open={printOpen} onClose={() => setPrintOpen(false)} locationId={currentLocationId ?? undefined} />
    </Screen>
  )
}
