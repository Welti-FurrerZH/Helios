import {
  type ChangeEvent,
  createElement,
  type FieldsetHTMLAttributes,
  type HTMLAttributes,
  type InputHTMLAttributes,
  type ReactNode,
  type Ref,
  type SelectHTMLAttributes,
  type TextareaHTMLAttributes,
  useEffect,
  useId,
  useRef,
} from 'react'
import { cx, hasClass } from './cx'
import { Icon } from './icons'

// Formular: Beschriftung, Feld mit Hilfe- und Fehlertext, Eingabeelemente, Raster, Abschnitt.
//
//   <FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit} className="max-w-3xl">
//     <Label htmlFor="custgrp-name" required>Name</Label>
//     <Field error={fieldError('Name')}>
//       <TextInput id="custgrp-name" maxLength={100} aria-required="true" invalid={fieldError('Name') !== undefined}
//         value={draft.name} onChange={(event) => set('name', event.target.value)} />
//     </Field>
//   </FormGrid>
//
// Die Eingabeelemente sind die gewohnten HTML-Elemente mit allen ihren Eigenschaften (`id`, `value`,
// `onChange(event)`, `maxLength`, `aria-*`, `ref` …). `className` ergänzt nur Breite und Ausrichtung
// (`max-w-64`, `w-28 shrink-0`, `uppercase`) – nie Farben, Ränder oder Abstände.
//
// Zustände ergeben sich aus den Eigenschaften des Elements:
//   normal · Fokus (Rand und Ring in der Markenfarbe) · gesperrt (`disabled`, auch über ein
//   gesperrtes `fieldset`) · nur lesen (`readOnly`) · fehlerhaft (`invalid` oder `aria-invalid`).
// Gesperrte und nur lesbare Felder bleiben gut lesbar: Wer nur Leserecht hat, liest darin den ganzen Tag.

const controlLook =
  'rounded-control border border-line-control bg-surface text-sm text-ink shadow-xs outline-none transition-[border-color,box-shadow] placeholder:text-ink-subtle hover:border-ink-subtle focus:border-focus focus:ring-2 focus:ring-focus/25 disabled:cursor-not-allowed disabled:border-line-strong disabled:bg-surface-muted disabled:text-ink-muted disabled:shadow-none aria-[invalid=true]:border-danger aria-[invalid=true]:focus:ring-danger/25 [&[readonly]]:border-line-strong [&[readonly]]:bg-surface-muted [&[readonly]]:text-ink-muted [&[readonly]]:shadow-none'

/**
 * Klassen eines Eingabeelements, für die seltenen Fälle, in denen keiner der Bausteine passt.
 * Gleicher Name wie die bisherige örtliche Konstante der Masken. Regelfall sind `TextInput`,
 * `NumberInput`, `Textarea`, `Select`.
 */
export const inputClass = `w-full min-h-8 px-2.5 py-[5px] ${controlLook}`

/** Volle Breite, solange die Maske keine eigene Breite (`w-…`) angibt. */
const widthOf = (className: string | undefined) => (hasClass(className, 'w-', 'size-') ? null : 'w-full')

// ---------------------------------------------------------------------------------------------
// Beschriftung, Feld, Hilfe- und Fehlertext
// ---------------------------------------------------------------------------------------------

export interface LabelProps extends HTMLAttributes<HTMLElement> {
  /** `id` des Eingabeelements. Ohne Angabe entsteht eine blosse Beschriftung (`span`), z. B. vor einer Gruppe von Kontrollkästchen. */
  htmlFor?: string
  /** Pflichtfeld: zeigt einen Stern. Das Eingabeelement trägt weiterhin selbst `aria-required`. */
  required?: boolean
  /** Beschriftung über dem Feld statt links daneben (Dialoge, Anmeldung). */
  stacked?: boolean
  /** Hervorgehoben: halbfett in der Schriftfarbe – für die Beschriftung über einem grossen Feld oder einer Gruppe. */
  strong?: boolean
  /** Nur für Vorlesehilfen: unsichtbar, bleibt aber mit dem Feld verbunden (Suchfeld mit Platzhalter, Feld in einer Tabellenzelle). */
  srOnly?: boolean
}

/** Beschriftung eines Felds. Links vom Feld auf dessen Zeile ausgerichtet, mit `stacked` darüber. */
export function Label({ htmlFor, required = false, stacked = false, strong = false, srOnly = false, className, children, ...rest }: LabelProps) {
  // Links vom Feld bleibt die Beschriftung einzeilig, ausser die Maske lässt sie ausdrücklich umbrechen (`whitespace-normal`).
  const classes = srOnly
    ? cx('sr-only', className)
    : cx(
        stacked ? 'mb-1 block' : 'py-1.5',
        !stacked && !hasClass(className, 'whitespace-') && 'whitespace-nowrap',
        'text-sm',
        strong ? 'font-semibold text-ink' : 'text-ink-muted',
        className,
      )
  const content = (
    <>
      {children}
      {required && (
        <span aria-hidden="true" className="ml-0.5 text-danger-text">
          *
        </span>
      )}
    </>
  )
  if (htmlFor === undefined) {
    return (
      <span className={classes} {...rest}>
        {content}
      </span>
    )
  }
  return (
    <label htmlFor={htmlFor} className={classes} {...rest}>
      {content}
    </label>
  )
}

/** Abstand zum Feld darüber, solange die Maske keinen eigenen Abstand angibt (z. B. `mb-1` für einen Text über dem Feld). */
const gapOf = (className: string | undefined) => (hasClass(className, 'mt-', 'mb-', 'my-', 'm-') ? null : 'mt-1')

/** Fehlertext unter einem Feld. */
export function FieldError({ className, ...rest }: HTMLAttributes<HTMLParagraphElement>) {
  return <p className={cx(gapOf(className), 'text-xs text-danger-text', className)} {...rest} />
}

export interface FieldHintProps extends HTMLAttributes<HTMLParagraphElement> {
  /**
   * `warning` für einen Hinweis, der auf eine Folge aufmerksam macht («Beim Speichern wird …»);
   * `error` für einen Hinweis, der etwas Fehlendes meldet, aber keine Eingabe beanstandet
   * («Die Preislisten konnten nicht geladen werden.»). Eine beanstandete Eingabe meldet `FieldError`.
   */
  tone?: 'subtle' | 'warning' | 'error'
}

const hintTones = { subtle: 'text-ink-subtle', warning: 'text-warning-text', error: 'text-danger-text' } as const

/** Hilfetext unter einem Feld. */
export function FieldHint({ tone = 'subtle', className, ...rest }: FieldHintProps) {
  return <p className={cx(gapOf(className), 'text-xs', hintTones[tone], className)} {...rest} />
}

export interface FieldProps {
  children: ReactNode
  /** Fehlertext; steht unter dem Feld und ersetzt dort den Hilfetext. */
  error?: string | undefined
  /** Hilfetext unter dem Feld. */
  hint?: ReactNode
  /** Beschriftung. Mit ihr gibt `Field` Beschriftung und Feld zusammen aus (zwei Zellen im `FormGrid`). */
  label?: ReactNode
  /** `id` des Eingabeelements, auf das sich die Beschriftung bezieht. */
  htmlFor?: string
  /** Pflichtfeld: Stern an der Beschriftung. */
  required?: boolean
  /** Mit `label`: `row` – Beschriftung links (Vorgabe); `stacked` – Beschriftung über dem Feld. */
  layout?: 'row' | 'stacked'
  /** Das Feld reicht im Raster über drei Spalten. */
  wide?: boolean
  className?: string
}

/**
 * Hülle eines Eingabeelements mit Fehler- oder Hilfetext darunter. Ohne `label` entspricht sie dem
 * bisherigen örtlichen Helfer `Field` (`children`, `error`); die Beschriftung steht dann als `Label` davor.
 */
export function Field({ children, error, hint, label, htmlFor, required, layout = 'row', wide = false, className }: FieldProps) {
  const body = (
    <>
      {children}
      {error ? <FieldError>{error}</FieldError> : hint ? <FieldHint>{hint}</FieldHint> : null}
    </>
  )
  if (label === undefined) {
    return <div className={cx(wide && 'col-span-3', className)}>{body}</div>
  }
  if (layout === 'stacked') {
    return (
      <div className={className}>
        <Label htmlFor={htmlFor} required={required} stacked>
          {label}
        </Label>
        {body}
      </div>
    )
  }
  return (
    <>
      <Label htmlFor={htmlFor} required={required}>
        {label}
      </Label>
      <div className={cx(wide && 'col-span-3', className)}>{body}</div>
    </>
  )
}

// ---------------------------------------------------------------------------------------------
// Raster, Feldgruppe, Abschnitt
// ---------------------------------------------------------------------------------------------

export interface FormGridProps extends HTMLAttributes<HTMLElement> {
  /** `fieldset`, wenn das Raster zugleich die sperrbare Gruppe ist; `form`, wenn es zugleich das Formular ist (`onSubmit`). */
  as?: 'div' | 'fieldset' | 'form'
  /** Nur mit `as="fieldset"`: sperrt alle Felder darin. */
  disabled?: boolean
  /** Nur mit `as="form"`. */
  noValidate?: boolean
}

/**
 * Raster eines Formulars: links die Beschriftungen, rechts die Felder. Andere Spalten gibt die Maske
 * über `className` an (z. B. `grid-cols-[9rem_1fr]`), ebenso eine andere Ausrichtung (`items-center`)
 * oder andere Abstände (dann beide: `gap-x-3 gap-y-1.5`).
 */
export function FormGrid({ as = 'div', className, ...rest }: FormGridProps) {
  return createElement(as, {
    className: cx(
      'grid',
      !hasClass(className, 'gap-') && 'gap-x-3 gap-y-2',
      !hasClass(className, 'grid-cols-') && 'grid-cols-[auto_1fr]',
      !hasClass(className, 'items-') && 'items-start',
      as === 'fieldset' && 'm-0 min-w-0 border-0 p-0',
      className,
    ),
    ...rest,
  })
}

export interface FieldsetProps extends FieldsetHTMLAttributes<HTMLFieldSetElement> {
  /** Legende der Gruppe («Absenz erfassen»). Sie bleibt auch in der gesperrten Gruppe gut lesbar. */
  legend?: ReactNode
  /** Umrandete Gruppe: feiner Rand, Radius der Karte, Innenabstand; die Legende steht auf dem Rand. */
  framed?: boolean
}

/**
 * Sperrbare Gruppe von Feldern; ohne `framed` ohne eigenes Aussehen. Gesperrt zeigen die Felder darin
 * ihren gesperrten Zustand. Die Anordnung der Felder gibt die Maske über `className` an (`flex flex-wrap items-end gap-2`).
 */
export function Fieldset({ legend, framed = false, className, children, ...rest }: FieldsetProps) {
  return (
    <fieldset className={cx('m-0 min-w-0', framed ? 'rounded-card border border-line bg-surface px-3 py-2' : 'border-0 p-0', className)} {...rest}>
      {legend !== undefined && <legend className="px-1 text-xs font-semibold text-ink-muted">{legend}</legend>}
      {children}
    </fieldset>
  )
}

export interface SectionTitleProps {
  children: ReactNode
  /** Stufe der Überschrift: 3 (Vorgabe) unter dem Titel des Formulars, 2 ohne einen solchen, 4 darunter. */
  level?: 2 | 3 | 4
  /** Zusatz neben dem Titel: Zähler (`Badge`), kurzer Hinweis («– aus Abacus, hier gesperrt»). Gehört nicht zur Überschrift. */
  addon?: ReactNode
  /** Feine Linie rechts vom Titel (Vorgabe). `false` in einer `Bar`, die selbst eine Linie hat. */
  rule?: boolean
  /** `id` der Überschrift, für `aria-labelledby`. */
  id?: string
  className?: string
}

const headingTags = { 2: 'h2', 3: 'h3', 4: 'h4' } as const

/**
 * Überschrift eines Abschnitts: klein, gross geschrieben, mit feiner Linie bis zum rechten Rand. Steht
 * sie in einem `FormGrid`, reicht sie über alle Spalten – so gliedert sie ein langes Raster, ohne es zu teilen.
 * Mit Inhalt darunter steht sie in einer `Section`.
 */
export function SectionTitle({ children, level = 3, addon, rule = true, id, className }: SectionTitleProps) {
  return (
    <div className={cx('col-span-full flex min-w-0 items-center gap-3', !hasClass(className, 'mb-', 'my-', 'm-') && 'mb-2', className)}>
      {createElement(headingTags[level], { id, className: 'text-xs font-semibold uppercase tracking-wide text-ink-subtle' }, children)}
      {addon !== undefined && addon !== null && addon !== false && <span className="-ml-1 min-w-0 text-xs text-ink-subtle">{addon}</span>}
      {rule && <span aria-hidden="true" className="h-px min-w-4 flex-1 bg-line" />}
    </div>
  )
}

export interface SectionProps extends Omit<HTMLAttributes<HTMLElement>, 'title'> {
  /** Überschrift des Abschnitts. */
  title: ReactNode
  /** Erläuterung unter der Überschrift. */
  hint?: ReactNode
  /** Stufe der Überschrift: 3 (Vorgabe) unter dem Titel des Formulars, 2 ohne einen solchen, 4 darunter. */
  level?: 2 | 3 | 4
  /** Zusatz neben dem Titel (siehe `SectionTitle`). */
  addon?: ReactNode
}

/** Abschnitt eines Formulars: kleine Überschrift mit feiner Linie, darunter der Inhalt. */
export function Section({ title, hint, level = 3, addon, className, children, ...rest }: SectionProps) {
  return (
    <section className={className} {...rest}>
      <SectionTitle level={level} addon={addon}>
        {title}
      </SectionTitle>
      {hint && <p className="-mt-1 mb-2 text-xs text-ink-subtle">{hint}</p>}
      {children}
    </section>
  )
}

// ---------------------------------------------------------------------------------------------
// Eingabeelemente
// ---------------------------------------------------------------------------------------------

export interface TextInputProps extends InputHTMLAttributes<HTMLInputElement> {
  /** Fehlerhaft: roter Rand; setzt `aria-invalid`. Gleichwertig zu einem eigenen `aria-invalid`. */
  invalid?: boolean
  /** Kennung in gleich breiter Schrift (IBAN, BIC, QR-IBAN, Pfade): Gruppen und Stellen lassen sich abzählen. */
  mono?: boolean
  ref?: Ref<HTMLInputElement>
}

/** Gleich breite Schrift für Kennungen – dieselbe an `TextInput mono` und `Td mono`. */
const monoClass = 'font-mono tracking-wide'

/** Einzeiliges Eingabefeld (`input`), auch für `type="date"`, `"password"`, `"tel"`. Für die Suche: `SearchInput`. */
export function TextInput({ invalid = false, mono = false, className, ...rest }: TextInputProps) {
  return <input aria-invalid={invalid || undefined} className={cx(widthOf(className), 'h-8 px-2.5', controlLook, mono && monoClass, className)} {...rest} />
}

/**
 * Eingabefeld für Zahlen und Beträge: rechtsbündig, Ziffern gleich breit. Bleibt ein Textfeld
 * (`inputMode="decimal"`), weil die Masken Zahlen in Schweizer Schreibweise selbst lesen und schreiben.
 */
export function NumberInput({ invalid = false, mono = false, className, inputMode = 'decimal', ...rest }: TextInputProps) {
  return (
    <input
      inputMode={inputMode}
      aria-invalid={invalid || undefined}
      className={cx(widthOf(className), 'h-8 px-2.5 text-right tabular-nums', controlLook, mono && monoClass, className)}
      {...rest}
    />
  )
}

export interface TextareaProps extends TextareaHTMLAttributes<HTMLTextAreaElement> {
  invalid?: boolean
  ref?: Ref<HTMLTextAreaElement>
}

/** Mehrzeiliges Eingabefeld. Die Höhe gibt die Maske über `className` an (`min-h-80`) oder über `rows`. */
export function Textarea({ invalid = false, className, ...rest }: TextareaProps) {
  return (
    <textarea
      aria-invalid={invalid || undefined}
      className={cx(widthOf(className), !hasClass(className, 'min-h-', 'h-') && rest.rows === undefined && 'min-h-20', 'px-2.5 py-[5px] leading-5', controlLook, className)}
      {...rest}
    />
  )
}

export interface SelectProps extends SelectHTMLAttributes<HTMLSelectElement> {
  invalid?: boolean
  ref?: Ref<HTMLSelectElement>
}

/** Auswahlfeld (`select`) mit den gewohnten `option`-Elementen als Inhalt. */
export function Select({ invalid = false, className, ...rest }: SelectProps) {
  return <select aria-invalid={invalid || undefined} className={cx('ui-select', widthOf(className), 'h-8 pl-2.5 pr-7', controlLook, className)} {...rest} />
}

/** Suchfeld mit Lupe. `className` gilt der Hülle und gibt die Breite an (`max-w-xs`). */
export function SearchInput({ className, type = 'search', invalid = false, mono = false, ...rest }: TextInputProps) {
  return (
    <span className={cx('relative inline-flex', widthOf(className), className)}>
      <Icon name="search" className="pointer-events-none absolute left-2.5 top-1/2 -translate-y-1/2 text-ink-subtle" />
      <input type={type} aria-invalid={invalid || undefined} className={cx('h-8 w-full pl-8 pr-2.5', controlLook, mono && monoClass)} {...rest} />
    </span>
  )
}

export interface CheckboxProps extends Omit<InputHTMLAttributes<HTMLInputElement>, 'type' | 'onChange' | 'children'> {
  /** Meldet den neuen Zustand – wie die bisherigen örtlichen Helfer `Check` und `Flag`. */
  onChange?: (checked: boolean, event: ChangeEvent<HTMLInputElement>) => void
  /** Beschriftung rechts vom Kästchen; alternativ als Inhalt (`children`). */
  label?: ReactNode
  children?: ReactNode
  /** Zeigt einen Strich statt Haken: «in einigen gesetzt». */
  indeterminate?: boolean
  /**
   * Erläuterung als zweite, kleinere Zeile unter der Beschriftung («Nicht gewählt: Es wird … erstellt.»).
   * Das Kästchen steht dann auf der ersten Zeile; Vorlesehilfen lesen die Erläuterung als Beschreibung.
   */
  hint?: ReactNode
  /** Ausrichtung des Kästchens: `center` (Vorgabe) oder `start` – auf der ersten Zeile einer mehrzeiligen Beschriftung. Mit `hint` immer `start`. */
  align?: 'center' | 'start'
  /**
   * So hoch wie ein Eingabefeld (32 px): steht das Kästchen als Feld in einem `FormGrid` oder in einer
   * Tabellenzeile mit Eingabefeldern, fluchtet es mit deren Mitte.
   */
  fieldHeight?: boolean
}

/**
 * Kontrollkästchen. Mit Beschriftung (`label` oder Inhalt) ist die ganze Zeile anklickbar; ohne
 * Beschriftung – etwa in einer Tabellenzelle – braucht es ein `aria-label`.
 */
export function Checkbox({
  label,
  children,
  onChange,
  indeterminate = false,
  hint,
  align = 'center',
  fieldHeight = false,
  className,
  title,
  disabled,
  'aria-describedby': describedBy,
  ...rest
}: CheckboxProps) {
  const box = useRef<HTMLInputElement>(null)
  const hintId = useId()
  useEffect(() => {
    if (box.current) {
      box.current.indeterminate = indeterminate
    }
  }, [indeterminate])

  const content = label ?? children
  const hasHint = hint !== undefined && hint !== null && hint !== false && hint !== ''
  const top = hasHint || align === 'start'
  const input = (
    <input
      ref={box}
      type="checkbox"
      disabled={disabled}
      title={content === undefined ? title : undefined}
      aria-describedby={cx(describedBy, hasHint && content !== undefined && hintId) || undefined}
      // Oben ausgerichtet steht das Kästchen auf der Mitte der ersten Textzeile (20 px).
      className={cx('size-4 shrink-0 accent-brand-600 disabled:cursor-not-allowed', top && content !== undefined && 'mt-0.5', content === undefined && !fieldHeight && className)}
      onChange={(event) => onChange?.(event.target.checked, event)}
      {...rest}
    />
  )
  if (content === undefined) {
    // Ohne Beschriftung steht das Kästchen für sich; mit `fieldHeight` in einer Hülle von der Höhe eines Felds.
    return fieldHeight ? <span className={cx('inline-flex h-8 items-center align-middle', className)}>{input}</span> : input
  }
  return (
    <label
      title={title}
      className={cx(
        'flex w-fit gap-2 text-sm',
        top ? 'items-start' : 'items-center',
        // Einzeilig steht die Beschriftung auf der Mitte eines Felds, mehrzeilig beginnt sie auf dessen Textzeile.
        fieldHeight && (top ? 'py-1.5' : 'min-h-8'),
        disabled ? 'text-ink-subtle' : 'text-ink',
        className,
      )}
    >
      {input}
      {hasHint ? (
        <span className="min-w-0">
          {content}
          <span id={hintId} className="block text-xs text-ink-subtle">
            {hint}
          </span>
        </span>
      ) : (
        content
      )}
    </label>
  )
}
