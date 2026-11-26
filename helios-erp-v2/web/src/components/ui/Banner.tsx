import type { ButtonHTMLAttributes, ReactNode } from 'react'
import { cx } from './cx'
import { Icon, type IconName } from './icons'

// Meldungen einer Maske: Fehler, Warnung, Hinweis, Erfolg. Sie stehen direkt unter der
// Werkzeugleiste, in der bisherigen Reihenfolge und mit dem bisherigen Wortlaut.
//
//   <Banner tone="error" role="alert">
//     <p className="font-medium">{error.message}</p>
//     <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>
//   </Banner>
//
//   <Banner tone="warning" role="status" action={<BannerAction onClick={close}>Schliessen</BannerAction>}>
//     <p className="font-medium">Der gewählte Datensatz ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
//   </Banner>

/**
 * `error` Fehler · `warning` Warnung und Konflikt · `info` Hinweis · `success` Erfolg ·
 * `neutral` sachlicher Hinweis ohne Zustandsfarbe (Erläuterung über einer Liste, «Angaben aus Abacus»).
 */
export type BannerTone = 'error' | 'warning' | 'info' | 'success' | 'neutral'

const tones: Record<BannerTone, { box: string; icon: IconName }> = {
  error: { box: 'border-danger-line bg-danger-soft text-danger-text', icon: 'error' },
  warning: { box: 'border-warning-line bg-warning-soft text-warning-text', icon: 'warning' },
  info: { box: 'border-info-line bg-info-soft text-info-text', icon: 'info' },
  success: { box: 'border-success-line bg-success-soft text-success-text', icon: 'success' },
  neutral: { box: 'border-line bg-surface-muted text-ink-muted', icon: 'info' },
}

export interface BannerProps {
  tone: BannerTone
  /**
   * `alert` unterbricht Vorlesehilfen sofort, `status` meldet bei Gelegenheit. Beim Umstellen einer
   * Maske gilt die Rolle, die dort heute steht. Ohne Angabe: `alert` bei `error`, sonst `status`.
   */
  role?: 'alert' | 'status'
  /** Aktion am rechten Rand (meist eine `BannerAction`). Aktionen unter dem Text stehen im Inhalt. */
  action?: ReactNode
  /** Als Karte mit Rand ringsum – für Meldungen im Inhalt (Startseite, Anmeldung) statt als Streifen über die Breite. */
  card?: boolean
  className?: string
  children: ReactNode
}

export function Banner({ tone, role, action, card = false, className, children }: BannerProps) {
  const { box, icon } = tones[tone]
  return (
    <div
      role={role ?? (tone === 'error' ? 'alert' : 'status')}
      className={cx('flex items-start gap-2.5', card ? 'rounded-card border px-4 py-3' : 'shrink-0 border-b px-4 py-2', box, className)}
    >
      <Icon name={icon} className="mt-0.5" />
      {/* Eine Aktion unter dem Text erhält ihren Abstand hier, damit die Maske ihn nicht setzen muss. */}
      <div className="min-w-0 flex-1 [&>button]:mt-1">{children}</div>
      {action !== undefined && <div className="shrink-0 self-center">{action}</div>}
    </div>
  )
}

/** Aktion einer Meldung («Erneut laden», «Aktuellen Stand laden», «Schliessen»): unterstrichen, in der Farbe der Meldung. */
export function BannerAction({ className, type = 'button', ...rest }: ButtonHTMLAttributes<HTMLButtonElement>) {
  return (
    <button
      type={type}
      className={cx(
        'rounded-sm text-xs font-medium underline underline-offset-2 hover:no-underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-current disabled:cursor-not-allowed disabled:opacity-60',
        className,
      )}
      {...rest}
    />
  )
}
