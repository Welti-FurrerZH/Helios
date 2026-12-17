import { type ButtonHTMLAttributes, type ReactNode, type Ref, useState } from 'react'
import { Banner, type BannerTone, cx, Icon, type IconName, inputClass, Spinner } from '../../../../../components/ui'
import { pictureUrl } from './scannerApi'

// Bausteine der Scanner-App für Touch-Bedienung (Entwurf «Scanner-App» 8.5: Ziele mindestens 48 px, einspaltig,
// 360 px breit). Farben, Ränder und Schrift wie `components/ui` (Button, Form); nur die Höhe ist grösser. Die
// Bausteine der Arbeitsplätze sind höchstens 36 px hoch und nehmen keine Höhe von aussen an.

export type TouchVariant = 'primary' | 'secondary' | 'danger' | 'ghost' | 'ghost-danger'

const touchBase =
  'inline-flex min-h-12 min-w-0 items-center justify-center gap-2 rounded-control px-3 text-base font-medium transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus disabled:cursor-not-allowed'

// Wie `components/ui/Button.tsx`.
const touchVariants: Record<TouchVariant, string> = {
  primary:
    'bg-brand-600 text-ink-on-color shadow-xs hover:bg-brand-700 active:bg-brand-800 disabled:bg-surface-hover disabled:text-ink-disabled disabled:shadow-none',
  secondary:
    'border border-line-strong bg-surface text-ink shadow-xs hover:bg-surface-hover active:bg-line disabled:bg-surface disabled:text-ink-disabled disabled:shadow-none',
  danger:
    'bg-danger text-ink-on-color shadow-xs hover:bg-danger-text active:bg-danger-text disabled:bg-surface-hover disabled:text-ink-disabled disabled:shadow-none',
  ghost: 'text-ink hover:bg-surface-hover active:bg-line disabled:bg-transparent disabled:text-ink-disabled',
  'ghost-danger': 'text-danger-text hover:bg-danger-soft active:bg-danger-line disabled:bg-transparent disabled:text-ink-disabled',
}

export interface TouchButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: TouchVariant
  /** Läuft die Aktion, zeigt der Knopf ein Ladezeichen und ist gesperrt. */
  busy?: boolean
  icon?: IconName
  ref?: Ref<HTMLButtonElement>
}

/** Knopf der Scanner-App: mindestens 48 px hoch; `className` gibt nur Breite und Lage (`flex-1`, `w-full`). */
export function TouchButton({ variant = 'secondary', busy = false, icon, className, children, disabled, type = 'button', ...rest }: TouchButtonProps) {
  return (
    <button type={type} disabled={disabled || busy} aria-busy={busy || undefined} className={cx(touchBase, touchVariants[variant], className)} {...rest}>
      {busy ? <Spinner size={18} /> : icon && <Icon name={icon} size={18} />}
      <span className="truncate">{children}</span>
    </button>
  )
}

export interface IconButtonProps extends Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'children'> {
  /** Sinnbild aus `components/ui`. */
  icon: IconName
  /** Name für Vorlesehilfen und Hinweis. */
  label: string
  /** Kantenlänge des Sinnbilds in Pixeln; 20, für Menü, Tastatur und Kamera 22. */
  iconSize?: number
  pressed?: boolean
}

/** Quadratischer Knopf (48 px) nur mit Sinnbild: Menü, Zurück, Tastatur, Kamera, Löschen einer Zeile. */
export function IconButton({ icon, label, iconSize = 20, pressed, className, type = 'button', ...rest }: IconButtonProps) {
  return (
    <button
      type={type}
      aria-label={label}
      title={label}
      aria-pressed={pressed}
      className={cx(
        'inline-flex size-12 shrink-0 items-center justify-center rounded-control transition-colors focus-visible:outline-2 focus-visible:outline-offset-[-2px] focus-visible:outline-focus disabled:cursor-not-allowed disabled:text-ink-disabled',
        pressed ? 'bg-brand-50 text-brand-700' : 'hover:bg-surface-hover active:bg-line',
        className,
      )}
      {...rest}
    >
      <Icon name={icon} size={iconSize} />
    </button>
  )
}

/** Eingabefeld der Scanner-App: Aussehen von `inputClass`, 48 px hoch, Schrift 16 px (kein Vergrössern beim Fokus). */
export const touchInputClass = inputClass.replace('min-h-8 px-2.5 py-[5px]', 'min-h-12 px-3 py-2').replace('text-sm', 'text-base')

/** Beschriftung über einem Eingabefeld. */
export function TouchLabel({ htmlFor, children }: { htmlFor: string; children: ReactNode }) {
  return (
    <label htmlFor={htmlFor} className="mb-1 block text-sm font-medium text-ink-muted">
      {children}
    </label>
  )
}

/** Zwei Reiter über die ganze Breite (Aufträge, Umlagern), 48 px hoch. */
export function TouchTabs<T extends string>({ tabs, current, onSelect, label }: { tabs: ReadonlyArray<{ key: T; title: string }>; current: T; onSelect: (tab: T) => void; label: string }) {
  return (
    <div role="tablist" aria-label={label} className="flex shrink-0 border-b border-line bg-surface">
      {tabs.map((tab) => {
        const selected = tab.key === current
        return (
          <button
            key={tab.key}
            type="button"
            role="tab"
            aria-selected={selected}
            onClick={() => onSelect(tab.key)}
            className={cx(
              '-mb-px min-h-12 flex-1 border-b-2 px-2 text-base font-medium transition-colors focus-visible:outline-2 focus-visible:outline-offset-[-2px] focus-visible:outline-focus',
              selected ? 'border-brand-600 text-ink' : 'border-transparent text-ink-muted hover:text-ink',
            )}
          >
            {tab.title}
          </button>
        )
      })}
    </div>
  )
}

/** Meldung der Seite unter dem Scanfeld; der Text bleibt bis zum nächsten Scan stehen. */
export interface PageMessage {
  tone: BannerTone
  text: string
  /** Einzelne Zeilen (abgewiesene Zeilen beim Abschluss). */
  lines?: string[]
}

export function MessageLine({ message, onClose }: { message: PageMessage | null; onClose?: () => void }) {
  if (!message) {
    return null
  }
  return (
    <Banner
      tone={message.tone}
      action={
        onClose && (
          <button type="button" onClick={onClose} aria-label="Meldung schliessen" className="-m-2 inline-flex size-10 items-center justify-center rounded-control hover:bg-surface-hover">
            <Icon name="close" />
          </button>
        )
      }
    >
      <p className="text-base font-medium">{message.text}</p>
      {message.lines && message.lines.length > 0 && (
        <ul className="mt-1 list-disc space-y-0.5 pl-5 text-sm">
          {message.lines.map((line, index) => (
            <li key={`${index}-${line}`}>{line}</li>
          ))}
        </ul>
      )}
    </Banner>
  )
}

/** Zeile «Beschriftung: Wert» (Lagerinformation, Artikeldetail, aufgeklappte Zeile). */
export function LabelValue({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex gap-2 py-0.5">
      <dt className="w-28 shrink-0 text-ink-muted">{label}</dt>
      <dd className="min-w-0 flex-1 break-words font-medium text-ink">{children || '–'}</dd>
    </div>
  )
}

/** Bild eines Kundenartikels; ohne Bild (oder 404) ein Platzhalter (WR-S45, heute die Bytes «0xFFD8FFE00010»). */
export function ItemPicture({ itemId, hasPicture = true, size = 'lg' }: { itemId: string; hasPicture?: boolean; size?: 'sm' | 'lg' }) {
  const [failed, setFailed] = useState(false)
  const box = size === 'sm' ? 'size-16' : 'h-48 w-full'
  if (!hasPicture || failed) {
    return (
      <div className={cx('flex shrink-0 items-center justify-center rounded-control border border-line bg-surface-muted text-ink-subtle', box)}>
        <Icon name="image" size={size === 'sm' ? 24 : 40} />
      </div>
    )
  }
  return (
    <img
      src={pictureUrl(itemId)}
      alt=""
      loading="lazy"
      onError={() => setFailed(true)}
      className={cx('shrink-0 rounded-control border border-line bg-surface-muted object-contain', box)}
    />
  )
}

/** Ladeanzeige mitten in der Seite. */
export function Loading({ text = 'Wird geladen …' }: { text?: string }) {
  return (
    <div className="flex items-center justify-center gap-2 p-6 text-ink-muted" role="status">
      <Spinner size={18} />
      <span>{text}</span>
    </div>
  )
}
