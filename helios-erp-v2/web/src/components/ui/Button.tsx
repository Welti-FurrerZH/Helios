import type { ButtonHTMLAttributes, Ref } from 'react'
import { cx } from './cx'
import { Icon, type IconName } from './icons'

// Schaltflächen ausserhalb der Werkzeugleiste: in Dialogen, Formularen, Tabellenzeilen, Fusszeilen.
// In der Werkzeugleiste einer Maske steht `ToolbarButton`.

/**
 * `primary` Hauptaktion · `secondary` normal · `ghost` zart (ohne Rand) · `danger` heikel ·
 * `ghost-danger` zart und heikel (rote Schrift, rote Fläche unter dem Mauszeiger) – «Entfernen» in einer Zeile.
 */
export type ButtonVariant = 'primary' | 'secondary' | 'ghost' | 'danger' | 'ghost-danger'
/** `sm` 28 px (Tabellenzeilen, Fusszeilen) · `md` 32 px (Regelfall) · `lg` 36 px. */
export type ButtonSize = 'sm' | 'md' | 'lg'

const base =
  'inline-flex shrink-0 items-center justify-center gap-1.5 whitespace-nowrap rounded-control font-medium transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus disabled:cursor-not-allowed'

const sizes: Record<ButtonSize, string> = {
  sm: 'h-7 px-2 text-xs',
  md: 'h-8 px-3 text-sm',
  lg: 'h-9 px-4 text-sm',
}

/** Nur Sinnbild, ohne Text: quadratisch in der Höhe der Grösse. */
const squares: Record<ButtonSize, string> = {
  sm: 'size-7 text-xs',
  md: 'size-8 text-sm',
  lg: 'size-9 text-sm',
}

const variants: Record<ButtonVariant, string> = {
  primary:
    'bg-brand-600 text-ink-on-color shadow-xs hover:bg-brand-700 active:bg-brand-800 disabled:bg-surface-hover disabled:text-ink-disabled disabled:shadow-none',
  secondary:
    'border border-line-strong bg-surface text-ink shadow-xs hover:bg-surface-hover active:bg-line disabled:bg-surface disabled:text-ink-disabled disabled:shadow-none',
  ghost: 'text-ink hover:bg-surface-hover active:bg-line disabled:bg-transparent disabled:text-ink-disabled',
  danger:
    'bg-danger text-ink-on-color shadow-xs hover:bg-danger-text active:bg-danger-text disabled:bg-surface-hover disabled:text-ink-disabled disabled:shadow-none',
  'ghost-danger': 'text-danger-text hover:bg-danger-soft active:bg-danger-line disabled:bg-transparent disabled:text-ink-disabled',
}

export interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: ButtonVariant
  size?: ButtonSize
  /**
   * Sinnbild vor dem Text. Ohne Text ist die Schaltfläche quadratisch (reine Sinnbild-Schaltfläche);
   * sie braucht dann `aria-label` (Name für Vorlesehilfen) und `title` (Hinweis unter dem Mauszeiger).
   */
  icon?: IconName
  ref?: Ref<HTMLButtonElement>
}

/** Schaltfläche. Ohne Angabe: `variant="secondary"`, `size="md"`, `type="button"`. */
export function Button({ variant = 'secondary', size = 'md', icon, className, children, type = 'button', ...rest }: ButtonProps) {
  const iconOnly = icon !== undefined && (children === undefined || children === null || children === false)
  return (
    <button type={type} className={cx(base, iconOnly ? squares[size] : sizes[size], variants[variant], className)} {...rest}>
      {icon && <Icon name={icon} size={size === 'sm' ? 14 : 16} />}
      {children}
    </button>
  )
}

export interface LinkButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  /** `brand` (Vorgabe) oder `danger` für heikle Aktionen wie «Löschen» in einer Tabellenzeile. */
  tone?: 'brand' | 'danger'
  /** Übernimmt die Schriftgrösse der Umgebung statt der kleinen Schrift (im Fliesstext). */
  inline?: boolean
}

/**
 * Schaltfläche, die wie ein Verweis aussieht: für Nebenaktionen im Text und in Tabellenzeilen
 * («Erneut laden», «Aktuellen Stand laden», «Löschen»). In einer Meldung steht `BannerAction`.
 */
export function LinkButton({ tone = 'brand', inline = false, className, type = 'button', ...rest }: LinkButtonProps) {
  return (
    <button
      type={type}
      className={cx(
        'rounded-sm font-medium underline underline-offset-2 transition-colors disabled:cursor-not-allowed disabled:text-ink-disabled disabled:no-underline',
        !inline && 'text-xs',
        tone === 'danger' ? 'text-danger-text hover:text-danger' : 'text-brand-700 hover:text-brand-900',
        className,
      )}
      {...rest}
    />
  )
}
