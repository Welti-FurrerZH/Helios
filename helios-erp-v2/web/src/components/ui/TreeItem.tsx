import type { ReactNode } from 'react'
import { cx } from './cx'

export interface TreeItemProps {
  label: ReactNode
  /**
   * Kurze Angabe vor dem Text (Nummer, Sortierung): klein, gedämpft, rechtsbündig in einer Spalte fester
   * Breite (2.5rem), damit die Angaben aller Einträge untereinander stehen – auch eine leere Angabe hält die Spalte frei.
   */
  leading?: ReactNode
  /** Kurze Angabe am rechten Rand (Code, Kurs, Anzahl). */
  hint?: ReactNode
  /** Einrückung: 0 Wurzel, 1 darunter, 2 … */
  level?: number
  selected: boolean
  /** Fett, z. B. für die Wurzel. */
  bold?: boolean
  onClick: () => void
  /** Zusatz ganz rechts, z. B. eine `Badge` mit der Zahl der Änderungen. */
  trailing?: ReactNode
  title?: string
}

/**
 * Eintrag eines Baums oder einer Auswahlliste in der linken Spalte. Gleiche Eigenschaften wie der
 * bisherige örtliche Helfer `TreeItem` (`label`, `hint`, `level`, `selected`, `bold`, `onClick`).
 */
export function TreeItem({ label, leading, hint, level = 0, selected, bold = false, onClick, trailing, title }: TreeItemProps) {
  return (
    <button
      type="button"
      title={title}
      onClick={onClick}
      aria-current={selected ? 'true' : undefined}
      style={{ paddingLeft: `${1 + level}rem` }}
      className={cx(
        'flex w-full items-center justify-between gap-2 py-1.5 pr-3 text-left focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-focus',
        selected ? 'bg-brand-50 text-brand-900 shadow-[inset_3px_0_0_var(--color-brand-600)]' : 'hover:bg-surface-hover',
        bold && 'font-semibold',
      )}
    >
      {leading !== undefined && leading !== null ? (
        <span className="flex min-w-0 flex-1 items-center gap-3">
          <span className="w-10 shrink-0 text-right text-xs font-normal tabular-nums text-ink-subtle">{leading}</span>
          <span className="min-w-0 flex-1 truncate">{label}</span>
        </span>
      ) : (
        <span className="truncate">{label}</span>
      )}
      {hint !== undefined && hint !== '' && <span className="shrink-0 text-xs font-normal tabular-nums text-ink-subtle">{hint}</span>}
      {trailing}
    </button>
  )
}
