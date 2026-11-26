import type { HTMLAttributes } from 'react'
import { cx } from './cx'
import wordmark from '../../assets/welti-furrer-schrift.png'

export interface AppBarProps extends HTMLAttributes<HTMLElement> {
  /**
   * Die Anwendung läuft nicht auf dem Produktivsystem: Die Kopfleiste trägt zusätzlich einen
   * durchgehenden Streifen in der Signalfarbe.
   */
  signal?: boolean
}

/**
 * Kopfleiste der Anwendung – ihr Erkennungszeichen: schlank (48 px), weiss mit dunkler Schrift und
 * einem feinen Schatten; der Akzent (Bordeauxrot) zeigt die Auswahl. Der Rahmen setzt Menü und Benutzer hinein; Anmeldung und Ladeseite nur den Produktnamen.
 */
export function AppBar({ signal = false, className, ...rest }: AppBarProps) {
  return <header className={cx('relative z-10 flex h-12 shrink-0 items-center gap-3 bg-header px-4 text-header-ink shadow-header', signal && 'border-b-[3px] border-signal', className)} {...rest} />
}

/**
 * Schriftzug der Firma und Produktname links in der Kopfleiste. Der Schriftzug ist das Logo der
 * Firma (Bordeauxrot #942642, freigestellt aus dem gelieferten Logo, `assets/branding/`).
 */
export function ProductName() {
  return (
    <span className="mr-2 flex shrink-0 items-center gap-2.5 whitespace-nowrap text-base tracking-tight">
      <img src={wordmark} alt="welti-furrer" className="h-3.5 w-auto" draggable={false} />
      <span aria-hidden="true" className="h-5 w-px bg-line" />
      <span>
        <span className="font-semibold">Helios</span> <span className="font-semibold text-brand-600">ERP</span>
      </span>
    </span>
  )
}
