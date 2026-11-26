import type { ButtonHTMLAttributes, HTMLAttributes, ReactNode } from 'react'
import { cx } from './cx'
import { Icon, type IconName } from './icons'

// Werkzeugleiste einer Maske: Titel, Schaltflächen in ihrer gewohnten Reihenfolge, rechts der Status.
//
//   <Toolbar>
//     <ScreenTitle>Kundengruppe</ScreenTitle>
//     <ToolbarButton icon="plus" onClick={…}>Neu</ToolbarButton>
//     <ToolbarSeparator />
//     <ToolbarButton icon="save" primary title="Speichern (Ctrl+S)" onClick={…}>Speichern</ToolbarButton>
//     <ToolbarButton icon="trash" danger onClick={…}>Löschen</ToolbarButton>
//     <ToolbarSeparator />
//     <ToolbarButton icon="refresh" onClick={…}>Aktualisieren</ToolbarButton>
//     {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
//     {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
//   </Toolbar>

/** Leiste oben in der Maske. Wird sie zu eng, bricht sie um, statt Schaltflächen abzuschneiden. */
export function Toolbar({ className, ...rest }: HTMLAttributes<HTMLDivElement>) {
  return <div className={cx('flex min-h-11 shrink-0 flex-wrap items-center gap-x-1 gap-y-1 border-b border-line bg-surface px-4 py-1.5', className)} {...rest} />
}

/** Titel der Maske (`h1`), ganz links in der Werkzeugleiste. */
export function ScreenTitle({ className, ...rest }: HTMLAttributes<HTMLHeadingElement>) {
  return <h1 className={cx('mr-3 text-base font-semibold tracking-tight text-ink', className)} {...rest} />
}

export interface ToolbarButtonProps extends Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'children'> {
  children: ReactNode
  /** Hauptaktion der Maske (Speichern): gefüllt in der Markenfarbe. Höchstens eine je Leiste. */
  primary?: boolean
  /** Heikle Aktion (Löschen): rote Schrift, rote Fläche unter dem Mauszeiger. */
  danger?: boolean
  /** Sinnbild vor dem Text. */
  icon?: IconName
}

const toolbarButtonTone = {
  primary:
    'bg-brand-600 text-ink-on-color shadow-xs hover:bg-brand-700 active:bg-brand-800 disabled:bg-surface-hover disabled:text-ink-disabled disabled:shadow-none',
  danger: 'text-danger-text hover:bg-danger-soft active:bg-danger-line disabled:bg-transparent disabled:text-ink-disabled',
  normal: 'text-ink hover:bg-surface-hover active:bg-line disabled:bg-transparent disabled:text-ink-disabled',
} as const

/**
 * Schaltfläche der Werkzeugleiste. Gleiche Eigenschaften wie der bisherige örtliche Helfer
 * (`onClick`, `disabled`, `primary`, `title`), dazu `icon` und `danger`.
 */
export function ToolbarButton({ primary = false, danger = false, icon, className, children, type = 'button', ...rest }: ToolbarButtonProps) {
  const tone = primary ? toolbarButtonTone.primary : danger ? toolbarButtonTone.danger : toolbarButtonTone.normal
  return (
    <button
      type={type}
      className={cx(
        'inline-flex h-8 shrink-0 items-center gap-1.5 whitespace-nowrap rounded-control text-sm font-medium transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus disabled:cursor-not-allowed',
        primary ? 'px-3' : 'px-2.5',
        tone,
        className,
      )}
      {...rest}
    >
      {icon && <Icon name={icon} />}
      {children}
    </button>
  )
}

/** Feine senkrechte Linie zwischen Gruppen von Schaltflächen. */
export function ToolbarSeparator({ className }: { className?: string }) {
  return <span aria-hidden="true" className={cx('mx-1.5 h-5 w-px shrink-0 bg-line-strong', className)} />
}

export interface ToolbarStatusProps extends HTMLAttributes<HTMLSpanElement> {
  /** `muted` für Angaben wie «Nur Lesen» (Vorgabe), `warning` für «Nicht gespeicherte Änderungen». */
  tone?: 'muted' | 'warning'
  /** Sinnbild vor dem Text; bei `warning` steht ohne Angabe ein Punkt. */
  icon?: IconName
}

/** Statustext am rechten Rand der Werkzeugleiste. */
export function ToolbarStatus({ tone = 'muted', icon, className, children, ...rest }: ToolbarStatusProps) {
  return (
    <span className={cx('ml-auto inline-flex items-center gap-1.5 text-xs', tone === 'warning' ? 'font-medium text-warning-text' : 'text-ink-subtle', className)} {...rest}>
      {icon ? <Icon name={icon} size={14} /> : tone === 'warning' && <span aria-hidden="true" className="size-1.5 shrink-0 rounded-full bg-warning" />}
      {children}
    </span>
  )
}
