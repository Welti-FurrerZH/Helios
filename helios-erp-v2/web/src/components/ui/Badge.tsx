import type { HTMLAttributes } from 'react'
import { cx } from './cx'

/** `neutral` Nebenangabe · `brand` Auswahl, Zähler · `success` · `warning` · `danger` · `info`. */
export type BadgeTone = 'neutral' | 'brand' | 'success' | 'warning' | 'danger' | 'info'

const tones: Record<BadgeTone, string> = {
  neutral: 'bg-surface-hover text-ink-muted',
  brand: 'bg-brand-50 text-brand-700',
  success: 'bg-success-soft text-success-text',
  warning: 'bg-warning-soft text-warning-text',
  danger: 'bg-danger-soft text-danger-text',
  info: 'bg-info-soft text-info-text',
}

export interface BadgeProps extends HTMLAttributes<HTMLSpanElement> {
  tone?: BadgeTone
}

/** Kleine Marke für Zustände und Zähler: «folgt», «inaktiv», «geändert», «3». */
export function Badge({ tone = 'neutral', className, ...rest }: BadgeProps) {
  return <span className={cx('inline-flex shrink-0 items-center rounded-full px-2 py-px text-xs font-medium whitespace-nowrap tabular-nums', tones[tone], className)} {...rest} />
}
