import { type KeyboardEvent, type ReactNode, useRef } from 'react'
import { cx } from './cx'

// Umschalter innerhalb einer Maske: Sprache der Texte, Textblock, Sicht («je Rolle» / «je Maske»).
// Er wählt, welcher Inhalt darunter gezeigt wird – für Vorlesehilfen darum Registerkarten
// (`role="tablist"`, `role="tab"`, `aria-selected`) und bedient wie Registerkarten: Tab springt auf den
// gewählten Eintrag, Pfeil links/rechts wählt den vorigen/nächsten, Pos1/Ende den ersten/letzten,
// Enter und Leertaste den Eintrag mit dem Fokus.
//
// Die Einträge sind keine Formularfelder (kein `button`): Der Umschalter bleibt auch in einem gesperrten
// `fieldset` bedienbar. Wer nur lesen darf, wechselt die Sprache weiterhin; die Felder bleiben gesperrt.
//
//   <SegmentedControl
//     aria-label="Sprache der Texte"
//     value={language}
//     onChange={setLanguage}
//     items={languages.map((entry) => ({ value: entry, label: languageLabels[entry], mark: filled(entry) ? 'filled' : 'empty' }))}
//   />
//
// Registerkarten eines Formulars («Allgemein», «Bemerkungen») sind `TabBar` und `TabButton`.

/** Punkt nach dem Text: `filled` erfasst, `empty` leer, `error` fehlerhaft. */
export type SegmentMark = 'filled' | 'empty' | 'error'

const markTones: Record<SegmentMark, string> = {
  filled: 'bg-brand-600',
  empty: 'bg-line-strong',
  error: 'bg-danger',
}

const markLabels: Record<SegmentMark, string> = {
  filled: 'erfasst',
  empty: 'leer',
  error: 'fehlerhaft',
}

export interface SegmentItem<T extends string> {
  value: T
  label: ReactNode
  /** Hinweis unter dem Mauszeiger («Deutsch: erfasst»). */
  title?: string
  /** Punkt nach dem Text: `filled` erfasst (Markenfarbe), `empty` leer (blass), `error` fehlerhaft (rot). Ohne Angabe kein Punkt. */
  mark?: SegmentMark
  /** Text des Punkts für Vorlesehilfen; ohne Angabe «erfasst», «leer» oder «fehlerhaft». */
  markLabel?: string
  disabled?: boolean
  /** `id` des Eintrags, z. B. für `aria-labelledby` des gezeigten Bereichs. */
  id?: string
  /** `id` des Bereichs, den der Eintrag zeigt (`aria-controls`). */
  controls?: string
}

export interface SegmentedControlProps<T extends string> {
  items: readonly SegmentItem<T>[]
  /** Der gewählte Eintrag. */
  value: T | null | undefined
  /**
   * Meldet den gewählten Eintrag. Ein Klick meldet auch den schon gewählten – wie die bisherige
   * Schaltfläche –, die Pfeiltasten nur einen Wechsel.
   */
  onChange: (value: T) => void
  /** Name der Gruppe für Vorlesehilfen («Sprache der Texte»); alternativ `aria-labelledby`. */
  'aria-label'?: string
  'aria-labelledby'?: string
  id?: string
  /** `md` (Vorgabe) 32 px wie Eingabefelder und Schaltflächen; `sm` 28 px mit kleiner Schrift. */
  size?: 'sm' | 'md'
  /** Sperrt alle Einträge, z. B. solange kein Datensatz gewählt ist. Der gewählte bleibt gut lesbar. */
  disabled?: boolean
  /** Nur Platz und Anordnung (`ml-4`, `shrink-0`). */
  className?: string
}

/**
 * Umschalter mit Einträgen nebeneinander auf einer gemeinsamen Leiste; der gewählte trägt die zarte
 * Markenfläche und eine Linie in der Markenfarbe. Bricht um, wenn der Platz nicht reicht.
 */
export function SegmentedControl<T extends string>({
  items,
  value,
  onChange,
  'aria-label': ariaLabel,
  'aria-labelledby': ariaLabelledBy,
  id,
  size = 'md',
  disabled = false,
  className,
}: SegmentedControlProps<T>) {
  const refs = useRef<(HTMLDivElement | null)[]>([])
  const isOff = (item: SegmentItem<T>) => disabled || item.disabled === true
  const usable = items.flatMap((item, index) => (isOff(item) ? [] : [index]))
  // Mit Tab erreichbar ist der gewählte Eintrag; ist keiner gewählt, der erste wählbare.
  const selectedIndex = items.findIndex((item) => item.value === value && !isOff(item))
  const tabStop = selectedIndex >= 0 ? selectedIndex : (usable[0] ?? -1)

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>, index: number) => {
    const item = items[index]
    if (item === undefined || usable.length === 0) {
      return
    }
    if (event.key === 'Enter' || event.key === ' ') {
      event.preventDefault()
      if (!isOff(item)) {
        onChange(item.value)
      }
      return
    }
    const position = usable.indexOf(index)
    let target: number | undefined
    if (event.key === 'ArrowRight') {
      target = usable[position < 0 ? 0 : (position + 1) % usable.length]
    } else if (event.key === 'ArrowLeft') {
      target = usable[position <= 0 ? usable.length - 1 : position - 1]
    } else if (event.key === 'Home') {
      target = usable[0]
    } else if (event.key === 'End') {
      target = usable[usable.length - 1]
    } else {
      return
    }
    event.preventDefault()
    const next = target === undefined ? undefined : items[target]
    if (target === undefined || next === undefined) {
      return
    }
    refs.current[target]?.focus()
    if (next.value !== value) {
      onChange(next.value)
    }
  }

  return (
    <div
      role="tablist"
      id={id}
      aria-label={ariaLabel}
      aria-labelledby={ariaLabelledBy}
      className={cx('flex w-fit max-w-full flex-wrap items-center gap-0.5 rounded-control border border-line-strong bg-surface p-0.5', className)}
    >
      {items.map((item, index) => {
        const isSelected = item.value === value
        const off = isOff(item)
        return (
          <div
            key={item.value}
            ref={(element) => {
              refs.current[index] = element
            }}
            role="tab"
            id={item.id}
            aria-controls={item.controls}
            aria-selected={isSelected}
            aria-disabled={off || undefined}
            tabIndex={index === tabStop ? 0 : -1}
            title={item.title}
            onClick={() => {
              if (!off) {
                onChange(item.value)
              }
            }}
            onKeyDown={(event) => onKeyDown(event, index)}
            className={cx(
              // Das Feld ist 32 px (bzw. 28 px) hoch: Rand und Innenabstand der Leiste gehören dazu.
              'inline-flex shrink-0 select-none items-center gap-1.5 whitespace-nowrap rounded-[0.25rem] font-medium transition-colors focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-focus',
              size === 'sm' ? 'h-[1.375rem] px-2 text-xs' : 'h-[1.625rem] px-2.5 text-sm',
              // Der gewählte Eintrag bleibt auch gesperrt gut lesbar; gesperrt zurückgenommen werden nur die übrigen.
              isSelected ? 'bg-brand-50 text-brand-900 ring-1 ring-inset ring-brand-600'
              : off ? 'text-ink-disabled'
              : 'cursor-pointer text-ink-muted hover:bg-surface-hover hover:text-ink',
              off && 'cursor-not-allowed',
            )}
          >
            {item.label}
            {item.mark !== undefined && (
              <span role="img" aria-label={item.markLabel ?? markLabels[item.mark]} className={cx('size-1.5 shrink-0 rounded-full', markTones[item.mark])} />
            )}
          </div>
        )
      })}
    </div>
  )
}
