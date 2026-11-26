import type { HTMLAttributes, ReactNode } from 'react'
import { cx } from './cx'

// Registerkarten innerhalb einer Maske («Allgemein», «Technische Daten», «Bemerkungen» …).
// Die Registerkarten der geöffneten Masken gehören dem Rahmen (`app/Shell.tsx`), nicht hierher.
//
//   <TabBar title={title}>
//     <TabButton current={tab} tab="general" onSelect={setTab}>Allgemein</TabButton>
//     <TabButton current={tab} tab="remarks" onSelect={setTab}>Bemerkungen</TabButton>
//   </TabBar>

export interface TabBarProps extends Omit<HTMLAttributes<HTMLDivElement>, 'title'> {
  /** Titel des Formulars links vor den Registerkarten (`h2`), wie bisher. */
  title?: ReactNode
}

/** Leiste der Registerkarten mit feiner Linie darunter. Wird sie zu eng, bricht sie um, statt Registerkarten abzuschneiden. */
export function TabBar({ title, className, children, ...rest }: TabBarProps) {
  return (
    <div className={cx('flex shrink-0 flex-wrap items-end gap-x-5 border-b border-line bg-surface px-4', className)} {...rest}>
      {title !== undefined && <h2 className="mr-1 min-w-0 truncate pb-2 pt-3 text-sm font-semibold text-ink">{title}</h2>}
      {children}
    </div>
  )
}

export interface TabButtonProps<T extends string> {
  children: ReactNode
  /** Diese Registerkarte. */
  tab: T
  /** Die gerade gezeigte Registerkarte. */
  current: T
  onSelect: (tab: T) => void
  disabled?: boolean
  title?: string
}

/**
 * Registerkarte: gleiche Eigenschaften wie der bisherige örtliche Helfer (`tab`, `current`,
 * `onSelect`). Die gezeigte trägt `aria-current="page"` und die Akzentlinie.
 */
export function TabButton<T extends string>({ children, tab, current, onSelect, disabled, title }: TabButtonProps<T>) {
  const isCurrent = tab === current
  return (
    <button
      type="button"
      title={title}
      disabled={disabled}
      aria-current={isCurrent ? 'page' : undefined}
      onClick={() => onSelect(tab)}
      className={cx(
        '-mb-px border-b-2 px-0.5 pb-2 pt-3 text-sm font-medium whitespace-nowrap transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus disabled:cursor-not-allowed disabled:text-ink-disabled',
        isCurrent ? 'border-brand-600 text-ink' : 'border-transparent text-ink-muted hover:border-line-strong hover:text-ink',
      )}
    >
      {children}
    </button>
  )
}
