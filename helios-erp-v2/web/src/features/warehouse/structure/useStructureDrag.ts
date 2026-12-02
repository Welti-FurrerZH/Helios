import { type PointerEvent as ReactPointerEvent, useCallback, useEffect, useRef, useState } from 'react'
import { beginPointerDrag } from '../../disposition/timeline/pointerDrag'
import { type WarehouseNodeRef, warehouseDropAttribute } from './warehouseTypes'

// Ziehen in der Maske «Lager» mit Zeiger-Ereignissen (Entwurf «Lager» 8.5, ohne neue Abhängigkeit;
// Helfer der Disposition): Orte im Baum umhängen, Container/Liftvans aus der Liste in den Baum
// einchecken bzw. auf die Liste auschecken, Knoten auf den Reiter «Artikel-Lagerung» ziehen.
// Die Ablageflächen tragen Attribute: `data-warehouse-location` (Ort im Baum),
// `data-warehouse-checkout` (Listen der Reiter), `data-warehouse-booking` (Reiter «Artikel-Lagerung»).

/** Was gezogen wird. */
export interface DragSource {
  node: WarehouseNodeRef
  /** Text am Zeiger. */
  label: string
  /** Versionsmarke eines Orts; leer bei Bestand und Belegung. */
  version: number | null
}

export type DropTarget = { type: 'location'; id: string } | { type: 'checkout' } | { type: 'booking'; field: string | null }

export interface DragState {
  source: DragSource
  x: number
  y: number
  target: DropTarget | null
}

/** Ablagefläche unter dem Zeiger. */
export function findDropTarget(x: number, y: number): DropTarget | null {
  const element = document.elementFromPoint(x, y)
  if (!element) {
    return null
  }
  const location = element.closest('[data-warehouse-location]')
  if (location) {
    const id = location.getAttribute('data-warehouse-location')
    return id ? { type: 'location', id } : null
  }
  if (element.closest('[data-warehouse-checkout]')) {
    return { type: 'checkout' }
  }
  if (element.closest('[data-warehouse-booking]')) {
    const field = element.closest(`[${warehouseDropAttribute}]`)?.getAttribute(warehouseDropAttribute) ?? null
    return { type: 'booking', field }
  }
  return null
}

export function useStructureDrag(onDrop: (source: DragSource, target: DropTarget) => void) {
  const [drag, setDrag] = useState<DragState | null>(null)
  const onDropRef = useRef(onDrop)
  useEffect(() => {
    onDropRef.current = onDrop
  }, [onDrop])

  const start = useCallback((event: ReactPointerEvent<Element>, source: DragSource) => {
    beginPointerDrag(event, {
      onStart: (pointer) => setDrag({ source, x: pointer.clientX, y: pointer.clientY, target: findDropTarget(pointer.clientX, pointer.clientY) }),
      onMove: (_dx, _dy, pointer) =>
        setDrag({ source, x: pointer.clientX, y: pointer.clientY, target: findDropTarget(pointer.clientX, pointer.clientY) }),
      onEnd: (_dx, _dy, pointer) => {
        setDrag(null)
        const target = findDropTarget(pointer.clientX, pointer.clientY)
        if (target) {
          onDropRef.current(source, target)
        }
      },
      onCancel: () => setDrag(null),
    })
  }, [])

  return { drag, start }
}
