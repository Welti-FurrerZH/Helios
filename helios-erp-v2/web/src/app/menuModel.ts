import type { MenuNode } from './navigationApi'
import { isScreenAvailable } from './screens'

/** Wie ein Menüeintrag dargestellt wird. */
export type MenuItemKind =
  /** Öffnet ein Untermenü. */
  | 'submenu'
  /** Öffnet eine gebaute Maske. */
  | 'screen'
  /** Maske noch nicht gebaut: gesperrt mit Hinweis «folgt». */
  | 'pending'
  /** Von der API gesperrt (`enabled: false`). */
  | 'disabled'

export function kindOf(node: MenuNode): MenuItemKind {
  if (!node.enabled) {
    return 'disabled'
  }
  if (node.children.length > 0) {
    return 'submenu'
  }
  return isScreenAvailable(node.screenKey) ? 'screen' : 'pending'
}

/**
 * Räumt das Menü auf: Trennlinien am Anfang, am Ende und doppelte fallen weg. Sie entstehen,
 * wenn die API Einträge entfernt hat, die der Benutzer nicht sehen darf.
 */
export function tidyMenu(nodes: readonly MenuNode[]): MenuNode[] {
  const result: MenuNode[] = []
  for (const node of nodes) {
    if (node.separator) {
      const previous = result.at(-1)
      if (previous && !previous.separator) {
        result.push(node)
      }
      continue
    }
    result.push({ ...node, children: tidyMenu(node.children ?? []) })
  }
  while (result.at(-1)?.separator) {
    result.pop()
  }
  return result
}

/** Maske, die der Benutzer über das Menü öffnen kann. */
export interface ScreenLink {
  screenKey: string
  title: string
  /** Menüpfad zur Maske, z. B. «Stammdaten › Finanzen». */
  group: string
}

/** Alle gebauten Masken, die das Menü dem Benutzer freigibt, in Menüreihenfolge und je einmal. */
export function availableScreens(nodes: readonly MenuNode[]): ScreenLink[] {
  const found = new Map<string, ScreenLink>()
  const visit = (list: readonly MenuNode[], trail: readonly string[]) => {
    for (const node of list) {
      const kind = node.separator ? null : kindOf(node)
      if (kind === 'submenu') {
        visit(node.children, [...trail, node.title])
      } else if (kind === 'screen' && node.screenKey !== null && !found.has(node.screenKey)) {
        found.set(node.screenKey, { screenKey: node.screenKey, title: node.title, group: trail.join(' › ') })
      }
    }
  }
  visit(nodes, [])
  return [...found.values()]
}
