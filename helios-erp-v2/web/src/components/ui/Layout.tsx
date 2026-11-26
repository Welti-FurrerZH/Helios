import { createElement, type HTMLAttributes, type ReactNode } from 'react'
import { cx, hasClass } from './cx'

// Aufbau einer Maske. Die Bausteine legen nur fest, wie die Bereiche aussehen und sich den Platz
// teilen; was wo steht, bestimmt weiterhin die Maske – in der bisherigen Anordnung.
//
//   <Screen>
//     <Toolbar>…</Toolbar>                      Werkzeugleiste
//     <Banner tone="error">…</Banner>           Meldungen, soweit vorhanden
//     <Split>                                   Inhalt: links Liste, rechts Formular
//       <SidePane className="w-[30rem]">
//         <Bar>…Suche…</Bar>
//         <ScrollArea>…Tabelle…</ScrollArea>
//         <Bar position="bottom">…Blättern…</Bar>
//       </SidePane>
//       <MainPane as="form" scroll padded onSubmit={…}>
//         <PaneTitle>{title}</PaneTitle>
//         …Formular…
//       </MainPane>
//     </Split>
//   </Screen>
//
// Masken mit dem Formular oben und der Liste darunter verwenden statt `Split`:
//   <Panel as="form" onSubmit={…}>…Formular…</Panel>          (langes Formular: <Panel scroll …>)
//   <ScrollArea>…Tabelle…</ScrollArea>
//
// Eine feste Spalte rechts (Formular neben einer breiten Liste): <SidePane side="right" …> nach dem `MainPane`.

type BoxTag = 'div' | 'section' | 'nav' | 'form' | 'aside' | 'header' | 'footer'

export interface BoxProps extends HTMLAttributes<HTMLElement> {
  /** HTML-Element des Bereichs; die Maske behält das Element, das sie heute verwendet (`form`, `nav`, `section`). */
  as?: BoxTag
  /** Nur mit `as="form"`. */
  noValidate?: boolean
}

function box(classes: string, { as = 'div', className, ...rest }: BoxProps) {
  return createElement(as, { className: cx(classes, className), ...rest })
}

/** Rahmen einer Maske: füllt die Registerkarte, die Bereiche stehen untereinander. */
export function Screen(props: BoxProps) {
  return box('flex h-full flex-col bg-surface', props)
}

/** Zweigeteilter Inhalt: links `SidePane` (Liste, Baum), rechts `MainPane` (Formular). Füllt den Rest der Maske. */
export function Split(props: BoxProps) {
  return box('flex min-h-0 flex-1', props)
}

export interface PaneProps extends BoxProps {
  /** Der Bereich rollt als Ganzes. Ohne Angabe stehen seine Teile untereinander, und einer davon rollt (`ScrollArea`). */
  scroll?: boolean
  /** Innenabstand für Formulare. */
  padded?: boolean
}

export interface SidePaneProps extends PaneProps {
  /** `left` (Vorgabe): Spalte links, Linie rechts. `right`: Spalte rechts (nach dem `MainPane`), Linie links. */
  side?: 'left' | 'right'
}

/**
 * Spalte mit fester Breite, links (Liste, Baum) oder mit `side="right"` rechts (Formular neben einer
 * breiten Liste). Die Breite gibt die Maske über `className` an (`w-72`, `w-[30rem]`); ohne Angabe 20rem.
 */
export function SidePane({ side = 'left', scroll = false, padded = false, className, ...rest }: SidePaneProps) {
  return box(
    cx(
      'shrink-0 border-line bg-surface',
      side === 'right' ? 'border-l' : 'border-r',
      !hasClass(className, 'w-') && 'w-80',
      scroll ? 'overflow-auto' : 'flex min-h-0 flex-col',
      padded && 'px-4 py-3',
    ),
    { className, ...rest },
  )
}

/** Rechter Bereich: nimmt die übrige Breite. */
export function MainPane({ scroll = false, padded = false, className, ...rest }: PaneProps) {
  return box(cx('min-h-0 min-w-0 flex-1 bg-surface', scroll ? 'overflow-auto' : 'flex flex-col', padded && 'px-4 py-3'), { className, ...rest })
}

export interface PanelProps extends BoxProps {
  /**
   * Das Formular rollt für sich und nimmt höchstens 65 % der Höhe ein, damit die Liste darunter sichtbar
   * bleibt. Eine andere Grenze gibt die Maske über `className` an (`max-h-96`).
   */
  scroll?: boolean
}

/** Bereich mit Innenabstand und Linie darunter – das Formular über einer Liste. */
export function Panel({ scroll = false, className, ...rest }: PanelProps) {
  return box(cx('shrink-0 border-b border-line bg-surface px-4 py-3', scroll && 'min-h-0 overflow-auto', scroll && !hasClass(className, 'max-h-') && 'max-h-[65%]'), {
    className,
    ...rest,
  })
}

/** Rollender Bereich, der den übrigen Platz füllt – darin steht die Tabelle. */
export function ScrollArea(props: BoxProps) {
  return box('min-h-0 flex-1 overflow-auto bg-surface', props)
}

export interface BarProps extends BoxProps {
  /** `top` – Linie darunter (Vorgabe: Such- und Filterzeile); `bottom` – Linie darüber (Fusszeile mit Blättern). */
  position?: 'top' | 'bottom'
}

/**
 * Schmale Zeile innerhalb eines Bereichs: Suche und Filter über einer Liste, Zähler und Blättern darunter.
 * Die Teile stehen nebeneinander und teilen sich die Breite; `className="flex-wrap"` lässt eine Zeile mit
 * vielen Teilen umbrechen.
 */
export function Bar({ position = 'top', className, ...rest }: BarProps) {
  return box(cx('flex shrink-0 items-center gap-2 border-line bg-surface px-4 py-2', position === 'top' ? 'border-b' : 'border-t'), {
    className,
    ...rest,
  })
}

const headingTags = { 2: 'h2', 3: 'h3' } as const

export interface PaneTitleProps extends HTMLAttributes<HTMLHeadingElement> {
  /** Stufe: 2 (Vorgabe) Titel des Formulars oder Bereichs; 3 Zwischenüberschrift darunter («Details», «Textblöcke»). */
  level?: 2 | 3
}

/**
 * Titel eines Formulars oder Bereichs (`h2`), z. B. der Name des gewählten Datensatzes; mit `level={3}`
 * eine Zwischenüberschrift im selben Aussehen. Steht er in einer Zeile neben anderem (in einer `Bar`),
 * nimmt `className="mb-0 mr-2"` den Abstand nach unten weg.
 */
export function PaneTitle({ level = 2, className, ...rest }: PaneTitleProps) {
  return createElement(headingTags[level], {
    className: cx(!hasClass(className, 'mb-', 'my-', 'm-') && 'mb-2', 'text-sm font-semibold text-ink', className),
    ...rest,
  })
}

export interface CardProps extends BoxProps {
  /** Innenabstand für Inhalt ohne eigenen Kopf (Formular, Text). Mit `CardHeader` und Tabelle bleibt die Karte ohne. */
  padded?: boolean
}

/**
 * Karte: Fläche mit feinem Rand – für Blöcke auf dem Grund der Anwendung (Startseite, Anmeldung) und für
 * einen umrandeten Kasten in einem Formular (Liste, Textblock).
 */
export function Card({ padded = false, className, ...rest }: CardProps) {
  return box(cx('rounded-card border border-line bg-surface', padded && 'px-4 py-3'), { className, ...rest })
}

export interface CardHeaderProps {
  title: ReactNode
  /** `id` der Überschrift, damit die Karte sich mit `aria-labelledby` darauf beziehen kann. */
  id?: string
  /** Aktionen am rechten Rand. */
  actions?: ReactNode
  /** Stufe der Überschrift: 2 (Vorgabe) auf dem Grund der Anwendung, 3 in einer Maske unter deren Titel. */
  level?: 2 | 3
  /** Zusatz neben dem Titel, z. B. ein Zähler (`<Badge>{count}</Badge>`). Gehört nicht zur Überschrift. */
  addon?: ReactNode
  className?: string
}

/** Kopf einer Karte: Überschrift (`h2`) mit Zusatz, Aktionen am rechten Rand, darunter eine feine Linie. */
export function CardHeader({ title, id, actions, level = 2, addon, className }: CardHeaderProps) {
  return (
    <div className={cx('flex items-center justify-between gap-4 border-b border-line px-4 py-2.5', className)}>
      <div className="flex min-w-0 items-center gap-2">
        {createElement(headingTags[level], { id, className: 'text-sm font-semibold text-ink' }, title)}
        {addon}
      </div>
      {actions}
    </div>
  )
}
