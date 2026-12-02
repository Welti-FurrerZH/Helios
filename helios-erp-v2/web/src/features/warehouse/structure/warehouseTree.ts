import type { LocationNode } from './structureApi'
import { canContain, type LocationKind } from './warehouseTypes'

// Baum der Lagerorte auf dem Gerät: Kinder je Ort in der Reihenfolge des Servers (R-L09), Pfad nach
// R-L10, Nachkommen (R-L03). Der Baum zeigt nur Orte unter einem Lagerhaus; Container und Liftvans
// «nicht im Lager» stehen in den Listen der Reiter (wie im Original).

export interface LocationIndex {
  byId: Map<string, LocationNode>
  children: Map<string, LocationNode[]>
  /** Lagerhäuser in der Reihenfolge des Servers. */
  roots: LocationNode[]
}

export function buildIndex(nodes: readonly LocationNode[]): LocationIndex {
  const byId = new Map<string, LocationNode>()
  const children = new Map<string, LocationNode[]>()
  const roots: LocationNode[] = []
  for (const node of nodes) {
    byId.set(node.id, node)
  }
  for (const node of nodes) {
    if (node.parentId === null) {
      if (node.kind === 1) {
        roots.push(node)
      }
      continue
    }
    const list = children.get(node.parentId)
    if (list) {
      list.push(node)
    } else {
      children.set(node.parentId, [node])
    }
  }
  return { byId, children, roots }
}

/** Der Ort und seine Vorfahren, vom Ort nach oben; bricht bei einem unbekannten Ort oder einem Kreis ab. */
function chain(index: LocationIndex, id: string): LocationNode[] {
  const result: LocationNode[] = []
  const seen = new Set<string>()
  let current = index.byId.get(id)
  while (current && !seen.has(current.id)) {
    seen.add(current.id)
    result.push(current)
    current = current.parentId === null ? undefined : index.byId.get(current.parentId)
  }
  return result
}

/** Der Ort liegt unter einem Lagerhaus (der Baum zeigt ihn). */
export function isInWarehouse(index: LocationIndex, id: string): boolean {
  return chain(index, id).some((node) => node.kind === 1)
}

const suffixes = [' (OZL)', ' (ZFL)']

/** Element des Pfads: die Bezeichnung ohne den Zusatz des Fachs (R-L10). */
export function pathElement(node: LocationNode): string {
  if (node.kind !== 4) {
    return node.label
  }
  const suffix = suffixes.find((text) => node.label.endsWith(text))
  return suffix ? node.label.slice(0, -suffix.length) : node.label
}

/** Pfad vom Lagerhaus bis zum Ort, mit «/» verbunden (R-L10); leer, wenn der Ort fehlt. */
export function pathOf(index: LocationIndex, id: string): string {
  return chain(index, id)
    .reverse()
    .map(pathElement)
    .filter((element) => element.trim() !== '')
    .join('/')
}

/** Alle Orte unter dem Ort (ohne ihn selbst). */
export function descendantsOf(index: LocationIndex, id: string): Set<string> {
  const result = new Set<string>()
  const pending = [id]
  while (pending.length > 0) {
    const current = pending.pop() as string
    for (const child of index.children.get(current) ?? []) {
      if (child.id !== id && !result.has(child.id)) {
        result.add(child.id)
        pending.push(child.id)
      }
    }
  }
  return result
}

/** Ziele für «Verschieben nach…» und das Ziehen: erlaubte Art (R-L01), nicht der Ort selbst oder darunter (R-L03), im Baum. */
export function moveTargets(index: LocationIndex, id: string, kind: LocationKind): LocationNode[] {
  const excluded = descendantsOf(index, id)
  excluded.add(id)
  const result: LocationNode[] = []
  for (const node of index.byId.values()) {
    if (!excluded.has(node.id) && canContain(node.kind, kind) && isInWarehouse(index, node.id)) {
      result.push(node)
    }
  }
  return result
}

/** Darf `kind` unter den Ort `targetId` gezogen werden? */
export function canDropOn(index: LocationIndex, sourceId: string, kind: LocationKind, targetId: string): boolean {
  const target = index.byId.get(targetId)
  if (!target || target.id === sourceId || !canContain(target.kind, kind) || !isInWarehouse(index, target.id)) {
    return false
  }
  const source = index.byId.get(sourceId)
  if (source && source.parentId === target.id) {
    return false
  }
  return !descendantsOf(index, sourceId).has(targetId)
}

/** Alle Orte mit Kindern (für «Expandieren»); mit `rootId` nur dieser und seine Nachkommen. */
export function expandableIds(index: LocationIndex, rootId: string | null): Set<string> {
  const scope = rootId === null ? null : new Set([rootId, ...descendantsOf(index, rootId)])
  const result = new Set<string>()
  for (const [parentId, list] of index.children) {
    if (list.length > 0 && index.byId.has(parentId) && (scope === null || scope.has(parentId))) {
      result.add(parentId)
    }
  }
  return result
}
