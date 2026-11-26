import { cx } from './cx'

export interface SpinnerProps {
  /** Kantenlänge in Pixeln. */
  size?: number
  /**
   * Beschriftung für Vorlesehilfen. Ohne sie ist das Zeichen Schmuck – der Regelfall, weil
   * daneben «Lädt …» steht.
   */
  label?: string
  className?: string
}

/** Ladezeichen: drehender Kreisbogen in der Schriftfarbe der Umgebung. */
export function Spinner({ size = 16, label, className }: SpinnerProps) {
  return (
    <svg
      viewBox="0 0 24 24"
      width={size}
      height={size}
      fill="none"
      stroke="currentColor"
      strokeWidth={2.5}
      strokeLinecap="round"
      focusable="false"
      role={label ? 'img' : undefined}
      aria-label={label}
      aria-hidden={label ? undefined : true}
      className={cx('shrink-0 animate-spin', className)}
    >
      <circle cx="12" cy="12" r="9" opacity="0.2" />
      <path d="M21 12a9 9 0 0 0-9-9" />
    </svg>
  )
}
