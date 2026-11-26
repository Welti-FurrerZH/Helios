import { api } from '../lib/api'

/**
 * Eintrag des Hauptmenüs. Die API liefert nur, was der Benutzer sehen darf;
 * `enabled: false` heisst: anzeigen, aber gesperrt.
 */
export interface MenuNode {
  title: string
  /** Schlüssel der Maske, die der Eintrag öffnet; `null` bei Untermenüs und Trennlinien. */
  screenKey: string | null
  enabled: boolean
  separator: boolean
  children: MenuNode[]
}

export const menuQueryKey = ['navigation', 'menu'] as const

export const navigationApi = {
  menu: () => api<{ menu: MenuNode[] }>('/navigation/menu'),
}
