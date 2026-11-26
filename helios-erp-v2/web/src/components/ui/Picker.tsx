import type { ButtonHTMLAttributes, HTMLAttributes, ReactNode } from 'react'
import { cx, hasClass } from './cx'
import { Icon } from './icons'

// Bausteine einer Auswahl, die über ein einfaches Auswahlfeld hinausgeht.
//
// Mehrfachauswahl: die gewählten Einträge als entfernbare Marken, daneben das Feld zum Hinzufügen.
//
//   <div className="flex flex-wrap items-center gap-1.5">
//     {selectedIds.map((id) => (
//       <Chip key={id} removeLabel={`Filterbegriff «${labelOf(id)}» entfernen`} onRemove={() => remove(id)}>{labelOf(id)}</Chip>
//     ))}
//     <Select aria-label="Filterbegriff hinzufügen" className="w-auto max-w-56" …>…</Select>
//   </div>
//
// Suche auf dem Server mit Trefferliste unter dem Suchfeld:
//
//   <SearchInput … />
//   {term !== '' && (
//     <ResultList>
//       {isFetching && <ResultMessage>Sucht …</ResultMessage>}
//       {error && <ResultMessage tone="error">{error.message}</ResultMessage>}
//       {hits.map((hit) => <ResultItem key={hit.id} detail={hit.city} onClick={() => pick(hit)}>{hit.name}</ResultItem>)}
//     </ResultList>
//   )}

export interface ChipProps {
  children: ReactNode
  /** Entfernt die Marke. Ohne Angabe ist sie nicht entfernbar. */
  onRemove?: () => void
  /** Name der Entfernen-Schaltfläche für Vorlesehilfen und Hinweis unter dem Mauszeiger («Filterbegriff «Kunde» entfernen»). */
  removeLabel?: string
  /** Sperrt die Entfernen-Schaltfläche; in einem gesperrten `fieldset` ist sie ohnehin gesperrt. */
  disabled?: boolean
  title?: string
  /** Nur Platz und Anordnung. */
  className?: string
}

/** Marke eines gewählten Eintrags in einer Mehrfachauswahl, mit Schaltfläche zum Entfernen. */
export function Chip({ children, onRemove, removeLabel, disabled, title, className }: ChipProps) {
  return (
    <span
      title={title}
      className={cx('inline-flex h-7 max-w-full items-center gap-1 rounded-control border border-line-strong bg-surface pl-2 text-sm text-ink', onRemove ? 'pr-1' : 'pr-2', className)}
    >
      <span className="min-w-0 truncate">{children}</span>
      {onRemove && (
        <button
          type="button"
          aria-label={removeLabel ?? 'Entfernen'}
          title={removeLabel}
          disabled={disabled}
          onClick={onRemove}
          className="inline-flex size-5 shrink-0 items-center justify-center rounded-sm text-ink-subtle transition-colors hover:bg-danger-soft hover:text-danger-text focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-focus disabled:cursor-not-allowed disabled:bg-transparent disabled:text-ink-disabled"
        >
          <Icon name="close" size={14} />
        </button>
      )}
    </span>
  )
}

/** Kasten mit den Treffern einer Suche, direkt unter dem Suchfeld; rollt ab 12rem Höhe. */
export function ResultList({ className, ...rest }: HTMLAttributes<HTMLDivElement>) {
  return (
    <div
      className={cx(!hasClass(className, 'mt-', 'my-', 'm-') && 'mt-1', !hasClass(className, 'max-h-') && 'max-h-48', 'overflow-auto rounded-control border border-line bg-surface', className)}
      {...rest}
    />
  )
}

export interface ResultItemProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  /** Nebenangaben hinter dem Namen (Strasse, Ort, Nummer), klein und gedämpft. */
  detail?: ReactNode
}

/** Ein Treffer: Schaltfläche über die ganze Breite, mit der Tastatur erreichbar. */
export function ResultItem({ detail, className, children, type = 'button', ...rest }: ResultItemProps) {
  return (
    <button
      type={type}
      className={cx(
        'block w-full border-b border-line px-2.5 py-1.5 text-left text-sm text-ink last:border-b-0 hover:bg-surface-hover focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-focus',
        className,
      )}
      {...rest}
    >
      <span className="font-medium">{children}</span>
      {detail !== undefined && detail !== null && detail !== '' && <span className="ml-2 text-xs text-ink-subtle">{detail}</span>}
    </button>
  )
}

export interface ResultMessageProps extends HTMLAttributes<HTMLParagraphElement> {
  /** `error`, wenn die Suche fehlgeschlagen ist. */
  tone?: 'subtle' | 'error'
}

/** Meldung in der Trefferliste: «Sucht …», «Keine Adresse gefunden.», Fehler der Suche. */
export function ResultMessage({ tone = 'subtle', className, ...rest }: ResultMessageProps) {
  return <p className={cx('px-2.5 py-1.5 text-xs', tone === 'error' ? 'text-danger-text' : 'text-ink-subtle', className)} {...rest} />
}
