import { useQuery } from '@tanstack/react-query'
import type { KeyboardEvent, PointerEvent as ReactPointerEvent } from 'react'
import { cx, Icon, ListMessage, ScrollArea, TreeItem } from '../../../components/ui'
import { LocationKindIcon } from './LocationKindIcon'
import { type ContentRow, type LocationNode, locationContentQueryKey, structureApi } from './structureApi'
import { formatQuantity } from './structureFormat'
import type { DragState } from './useStructureDrag'
import type { LocationIndex } from './warehouseTree'

// Baum der Maske «Lager» (Entwurf «Lager» 8.5): Lagerhäuser mit ihren Orten, je Ebene eingerückt, mit
// Sinnbild je Art. Bestand und Belegung eines Orts stehen als Knoten darunter und werden erst beim
// Aufklappen dieses Orts geladen (R-L11). Das Dreieck in der Einrückung klappt auf und zu; mit der
// Tastatur Pfeil rechts/links.

/** Gewählter Knoten: ein Ort oder ein Bestand/eine Belegung an einem Ort. */
export type StructureSelection =
  | { type: 'location'; id: string }
  | { type: 'stock' | 'occupancy'; id: string; locationId: string; itemId: string | null; quantity: number | null; name: string }

export interface LocationTreePaneProps {
  index: LocationIndex
  loading: boolean
  selection: StructureSelection | null
  onSelect: (selection: StructureSelection) => void
  /** Aufgeklappte Orte (Unterorte sichtbar). */
  expanded: ReadonlySet<string>
  /** Orte, deren Bestand und Belegung im Baum stehen. */
  contentOpen: ReadonlySet<string>
  onToggle: (node: LocationNode) => void
  onOpenContent: (id: string) => void
  drag: DragState | null
  /** Ob der gezogene Knoten auf diesen Ort fallen darf. */
  canDropOn: (targetId: string) => boolean
  /** `null`: Ziehen gesperrt (ohne Recht). */
  onDragLocation: ((event: ReactPointerEvent<Element>, node: LocationNode) => void) | null
  /** Bestand ziehen (Umlagern, Reiter «Artikel-Lagerung»); `null`: gesperrt (ohne Recht), wie in der Inhaltsliste. */
  onDragContent: ((event: ReactPointerEvent<Element>, row: ContentRow) => void) | null
}

export function LocationTreePane(props: LocationTreePaneProps) {
  const { index, loading } = props
  return (
    <ScrollArea as="nav" className="py-1" aria-label="Lagerorte">
      {loading && <ListMessage loading>Lädt …</ListMessage>}
      {!loading && index.roots.length === 0 && <ListMessage>Kein Lagerhaus.</ListMessage>}
      {index.roots.map((root) => (
        <Branch key={root.id} node={root} level={0} {...props} />
      ))}
    </ScrollArea>
  )
}

function Branch(props: LocationTreePaneProps & { node: LocationNode; level: number }) {
  const { node, level, index, selection, expanded, contentOpen, drag } = props
  const children = index.children.get(node.id) ?? []
  const isOpen = expanded.has(node.id)
  const canOpen = children.length > 0 || node.hasContent
  const selected = selection?.type === 'location' && selection.id === node.id
  const isDropTarget = drag?.target?.type === 'location' && drag.target.id === node.id && props.canDropOn(node.id)

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.key === 'ArrowRight' && canOpen && !isOpen) {
      event.preventDefault()
      props.onToggle(node)
    } else if (event.key === 'ArrowLeft' && isOpen) {
      event.preventDefault()
      props.onToggle(node)
    }
  }

  return (
    <div>
      <div
        className={cx('relative', isDropTarget && 'outline outline-2 -outline-offset-2 outline-focus')}
        data-warehouse-location={node.id}
        onKeyDown={onKeyDown}
        onPointerDown={props.onDragLocation && node.kind !== 1 ? (event) => props.onDragLocation?.(event, node) : undefined}
      >
        {canOpen && (
          <button
            type="button"
            tabIndex={-1}
            aria-expanded={isOpen}
            aria-label={isOpen ? 'Zuklappen' : 'Aufklappen'}
            title={isOpen ? 'Zuklappen' : 'Aufklappen'}
            onClick={() => props.onToggle(node)}
            className="absolute top-1/2 z-10 flex size-4 -translate-y-1/2 items-center justify-center rounded-sm text-ink-subtle hover:bg-surface-hover"
            style={{ left: `${level}rem` }}
          >
            <Icon name={isOpen ? 'chevronDown' : 'chevronRight'} size={12} />
          </button>
        )}
        <TreeItem
          level={level}
          selected={selected}
          bold={node.kind === 1}
          title={node.label}
          onClick={() => props.onSelect({ type: 'location', id: node.id })}
          label={
            <span className="flex min-w-0 items-center gap-1.5">
              <LocationKindIcon glyph={node.kind} />
              <span className="truncate">{node.label}</span>
            </span>
          }
        />
      </div>
      {isOpen && (
        <div>
          {children.map((child) => (
            <Branch key={child.id} {...props} node={child} level={level + 1} />
          ))}
          {node.hasContent &&
            (contentOpen.has(node.id) ? (
              <ContentBranch {...props} locationId={node.id} level={level + 1} />
            ) : (
              <TreeItem
                level={level + 1}
                selected={false}
                onClick={() => props.onOpenContent(node.id)}
                label={<span className="text-xs text-ink-subtle">Bestand und Belegung zeigen</span>}
              />
            ))}
        </div>
      )}
    </div>
  )
}

function ContentBranch(props: LocationTreePaneProps & { locationId: string; level: number }) {
  const { locationId, level, selection } = props
  const { data, isLoading, error } = useQuery({
    queryKey: locationContentQueryKey(locationId),
    queryFn: () => structureApi.content(locationId),
  })
  if (isLoading) {
    return <ListMessage loading>Lädt …</ListMessage>
  }
  if (error) {
    return <ListMessage>{(error as Error).message}</ListMessage>
  }
  const rows = (data ?? []).filter((row) => row.rowKind !== 'location')
  return (
    <>
      {rows.map((row) => (
        <div
          key={row.id}
          onPointerDown={props.onDragContent && row.rowKind === 'stock' ? (event) => props.onDragContent?.(event, row) : undefined}
        >
          <TreeItem
            level={level}
            selected={selection?.type !== 'location' && selection?.id === row.id}
            title={row.name}
            onClick={() =>
              props.onSelect({
                type: row.rowKind === 'stock' ? 'stock' : 'occupancy',
                id: row.id,
                locationId,
                itemId: row.itemId,
                quantity: row.quantity,
                name: row.name,
              })
            }
            label={
              <span className="flex min-w-0 items-center gap-1.5">
                <LocationKindIcon glyph={row.rowKind === 'stock' ? 'stock' : 'occupancy'} />
                <span className="truncate">{row.name}</span>
              </span>
            }
            hint={row.quantity === null ? undefined : formatQuantity(row.quantity)}
          />
        </div>
      ))}
    </>
  )
}
