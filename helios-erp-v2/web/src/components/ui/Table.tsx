import { createContext, useContext } from 'react'
import type { ButtonHTMLAttributes, HTMLAttributes, KeyboardEvent, ReactNode, TableHTMLAttributes, TdHTMLAttributes, ThHTMLAttributes } from 'react'
import { cx } from './cx'
import { Spinner } from './Spinner'

// Listen und Tabellen. Die Bausteine sind die gewohnten Tabellenelemente (`table`, `thead`, `tr`,
// `th`, `td`) im einheitlichen Aussehen; Aufbau, Spalten und Reihenfolge bestimmt weiterhin die Maske.
//
//   <ScrollArea>
//     <Table>
//       <TableHead>
//         <tr>
//           <Th>Name</Th>
//           <Th className="w-28" numeric>Kurs</Th>
//         </tr>
//       </TableHead>
//       <tbody>
//         {groups.map((group) => (
//           <Tr key={group.id} selected={isSelected}>
//             <Td flush>
//               <CellButton selected={isSelected} onClick={() => select(group.id)}>{group.name}</CellButton>
//             </Td>
//             <Td numeric>{formatRate(group.rate)}</Td>
//           </Tr>
//         ))}
//       </tbody>
//     </Table>
//     {isLoading && <ListMessage loading>Lädt …</ListMessage>}
//     {!isLoading && groups.length === 0 && <ListMessage>Noch keine Kundengruppe erfasst.</ListMessage>}
//   </ScrollArea>
//
// Liste mit einer Zeile je Eintrag (`singleLine`): Die kurzen Spalten erhalten eine feste, knappe Breite,
// die übrigen teilen sich den Rest; was nicht passt, endet mit «…». Den ganzen Text zeigt der Rahmen beim
// Darüberfahren (`app/truncationTitles.ts`) – die Maske setzt dafür kein `title`.
//
//   <Table dense singleLine>
//     <TableHead>
//       <tr>
//         <Th className="w-16">Nr.</Th>
//         <Th>Name</Th>
//         <Th className="w-32">PLZ / Ort</Th>
//         <Th className="w-16">Aktiv</Th>
//       </tr>
//     </TableHead>
//     …
//   </Table>

/** Ob die Zellen der umgebenden Tabelle einzeilig sind (`Table singleLine`). */
const SingleLineContext = createContext(false)

// Zelle einer einzeiligen Tabelle: eine Zeile, Überlänge endet mit «…». Zellen mit einem Bedienelement
// (Kästchen, Schaltfläche, Feld) werden nicht gekürzt und bleiben sichtbar wie heute; eine `CellButton`
// kürzt ihren Text selbst.
const singleLineCell = 'truncate [&:has(input,select,textarea,button)]:overflow-visible [&:has(input,select,textarea,button)]:whitespace-normal'

export interface TableProps extends TableHTMLAttributes<HTMLTableElement> {
  /**
   * Engere Zellen – für Tabellen mit Eingabefeldern in den Zellen und für schmale Listen. Enger wird nur
   * der Abstand zwischen den Zellen; der Abstand zum Rand bleibt (16 px), damit die Liste mit der Suchzeile
   * (`Bar`), der Werkzeugleiste und `ListMessage` fluchtet.
   */
  dense?: boolean
  /**
   * Eine Zeile je Eintrag – für Listen ohne Eingabefelder in den Zellen: feste Spaltenaufteilung
   * (`table-fixed`, die Breiten geben die `Th` an), Kopf und Zellen einzeilig; was nicht passt, endet mit «…».
   * Zellen mit Kästchen, Schaltflächen oder Feldern bleiben sichtbar wie heute.
   */
  singleLine?: boolean
}

export function Table({ dense = false, singleLine = false, className, ...rest }: TableProps) {
  const table = (
    <table
      className={cx('w-full border-collapse text-sm', singleLine && 'table-fixed', dense && '[--table-cell-px:0.5rem] [--table-cell-py:0.25rem]', className)}
      {...rest}
    />
  )
  return singleLine ? <SingleLineContext.Provider value={true}>{table}</SingleLineContext.Provider> : table
}

// Abstand der Zellen nach links und rechts. Die erste und die letzte Zelle einer Zeile halten zum Rand
// denselben Abstand wie Werkzeugleiste, Meldungen, `Bar` und Formular (`--table-edge-px`, 16 px, auch in
// `Table dense`); eine `CellButton` darin übernimmt ihn.
const cellEdges = 'first:[--cell-pl:var(--table-edge-px)] last:[--cell-pr:var(--table-edge-px)]'
const cellPaddingX = 'pl-[var(--cell-pl,var(--table-cell-px))] pr-[var(--cell-pr,var(--table-cell-px))]'

export interface TableHeadProps extends HTMLAttributes<HTMLTableSectionElement> {
  /** Der Kopf bleibt beim Rollen oben stehen (Vorgabe). `false` für Tabellen, die nicht selbst rollen. */
  sticky?: boolean
}

/** Tabellenkopf (`thead`): zurückgenommene Fläche, kleine gedämpfte Schrift. */
export function TableHead({ sticky = true, className, ...rest }: TableHeadProps) {
  return <thead className={cx(sticky && 'sticky top-0 z-10', 'bg-surface-muted text-left text-xs text-ink-muted', className)} {...rest} />
}

export interface ThProps extends ThHTMLAttributes<HTMLTableCellElement> {
  /** Zahlenspalte: rechtsbündig. */
  numeric?: boolean
}

/** Spaltenkopf. Die Breite gibt die Maske über `className` an (`w-28`). */
export function Th({ numeric = false, className, ...rest }: ThProps) {
  const singleLine = useContext(SingleLineContext)
  // Die Linie ist ein Schatten und kein Rand: So bleibt sie auch unter einem haftenden Kopf stehen.
  return (
    <th
      className={cx(
        cellEdges,
        cellPaddingX,
        'py-2 font-semibold whitespace-nowrap shadow-[inset_0_-1px_0_var(--color-line-strong)]',
        singleLine && singleLineCell,
        numeric && 'text-right',
        className,
      )}
      {...rest}
    />
  )
}

export interface TrProps extends HTMLAttributes<HTMLTableRowElement> {
  /** Gewählte Zeile: zarte Markenfläche und Akzentlinie links. */
  selected?: boolean
  /** Zurückgenommene Zeile, z. B. ein inaktiver Datensatz. */
  muted?: boolean
  /** `changed`: Zeile mit nicht gespeicherter Änderung; `invalid`: Zeile mit Fehler. */
  tone?: 'changed' | 'invalid'
  /** Ohne Hervorhebung unter dem Mauszeiger – für Zeilen, die sich nicht wählen lassen. */
  plain?: boolean
  /** Gruppenzeile: zurückgenommene Fläche, ohne Hervorhebung; ihr Kopf ist eine `RowHeader group`. */
  group?: boolean
  /**
   * Die Zeile ist mit der Tastatur erreichbar (Tab) und wird mit Enter oder Leertaste gewählt – wie mit
   * einem Klick (`onClick`). Für wählbare Zeilen ohne eigene Schaltfläche (`CellButton`) in einer Zelle.
   * Enter und Leertaste in einem Feld der Zeile bleiben beim Feld.
   */
  focusable?: boolean
}

/** Tabellenzeile mit Trennlinie, Hervorhebung unter dem Mauszeiger und Auswahl. */
export function Tr({ selected = false, muted = false, tone, plain = false, group = false, focusable = false, className, onClick, onKeyDown, tabIndex, ...rest }: TrProps) {
  const fill =
    selected ? 'bg-brand-50 [&>*:first-child]:shadow-[inset_3px_0_0_var(--color-brand-600)]'
    : tone === 'changed' ? 'bg-warning-soft'
    : tone === 'invalid' ? 'bg-danger-soft'
    : group ? 'bg-surface-muted'
    : plain ? null
    : 'hover:bg-surface-hover'
  const handleKeyDown = (event: KeyboardEvent<HTMLTableRowElement>) => {
    onKeyDown?.(event)
    if (focusable && !event.defaultPrevented && event.target === event.currentTarget && (event.key === 'Enter' || event.key === ' ')) {
      event.preventDefault()
      // Ein echter Klick: so gilt für die Tastatur genau dasselbe wie für die Maus.
      event.currentTarget.click()
    }
  }
  return (
    <tr
      onClick={onClick}
      onKeyDown={focusable || onKeyDown !== undefined ? handleKeyDown : undefined}
      tabIndex={tabIndex ?? (focusable ? 0 : undefined)}
      className={cx(
        'border-b border-line',
        fill,
        muted && 'text-ink-subtle',
        onClick !== undefined && 'cursor-pointer',
        focusable && 'focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-focus',
        className,
      )}
      {...rest}
    />
  )
}

/** Gemeinsame Eigenschaften der Zellen `Td` und `RowHeader`. */
interface CellLook {
  /** Zahl oder Betrag: rechtsbündig, Ziffern gleich breit. */
  numeric?: boolean
  /** Gedämpfte Schrift für Nebenangaben (Brief-Anrede, Sprachen, «Ja»). */
  muted?: boolean
  /** Kleine Schrift (12 px) für Kennzeichen und Aufzählungen in einer Zelle. */
  small?: boolean
  /** Kennung in gleich breiter Schrift (IBAN, BIC, Pfad). */
  mono?: boolean
  /** Zellton: `changed` – dieser Wert ist geändert und nicht gespeichert (kräftiger als die Zeile mit `tone="changed"`); `invalid` – dieser Wert ist fehlerhaft. */
  tone?: 'changed' | 'invalid'
}

const cellLook = ({ numeric = false, muted = false, small = false, mono = false, tone }: CellLook) =>
  cx(
    numeric && 'text-right tabular-nums',
    muted && 'text-ink-muted',
    small && 'text-xs',
    mono && 'font-mono tracking-wide',
    tone === 'changed' && 'bg-warning/15',
    tone === 'invalid' && 'bg-danger/10',
  )

export interface TdProps extends TdHTMLAttributes<HTMLTableCellElement>, CellLook {
  /** Ohne Innenabstand – für die Zelle, die eine `CellButton` ganz ausfüllt. */
  flush?: boolean
}

export function Td({ numeric, muted, small, mono, tone, flush = false, className, ...rest }: TdProps) {
  const singleLine = useContext(SingleLineContext)
  return (
    <td
      className={cx(
        cellEdges,
        flush ? 'p-0' : cx(cellPaddingX, 'py-[var(--table-cell-py)]'),
        singleLine && singleLineCell,
        cellLook({ numeric, muted, small, mono, tone }),
        className,
      )}
      {...rest}
    />
  )
}

export interface RowHeaderProps extends ThHTMLAttributes<HTMLTableCellElement>, CellLook {
  /** Kopf einer Gruppe von Zeilen (`scope="rowgroup"`) in einer `Tr group`: klein, halbfett, gedämpft. */
  group?: boolean
}

/**
 * Zeilenkopf (`th scope="row"`): die Zelle, die eine Zeile benennt – Vorlesehilfen nennen sie bei jeder
 * Zelle der Zeile mit. Sieht aus wie eine `Td`; mit `group` der Kopf einer Gruppenzeile (`scope="rowgroup"`).
 */
export function RowHeader({ group = false, numeric, muted, small, mono, tone, scope, className, ...rest }: RowHeaderProps) {
  const singleLine = useContext(SingleLineContext)
  return (
    <th
      scope={scope ?? (group ? 'rowgroup' : 'row')}
      className={cx(
        cellEdges,
        cellPaddingX,
        'py-[var(--table-cell-py)] text-left',
        singleLine && singleLineCell,
        group ? 'text-xs font-semibold text-ink-muted' : 'font-normal',
        cellLook({ numeric, muted, small, mono, tone }),
        className,
      )}
      {...rest}
    />
  )
}

export interface CellButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  /** Die Zeile ist gewählt; setzt `aria-current`. */
  selected?: boolean
}

/**
 * Schaltfläche, die eine Zelle ganz ausfüllt und die Zeile wählt – damit ist die Liste auch mit der
 * Tastatur bedienbar. Steht in einer `Td flush`. In einer `Table singleLine` bleibt ihr Text einzeilig
 * und endet mit «…».
 */
export function CellButton({ selected = false, className, type = 'button', ...rest }: CellButtonProps) {
  const singleLine = useContext(SingleLineContext)
  return (
    <button
      type={type}
      aria-current={selected ? 'true' : undefined}
      className={cx(
        cellPaddingX,
        'block w-full py-[var(--table-cell-py)] text-left focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-focus',
        singleLine && 'truncate',
        className,
      )}
      {...rest}
    />
  )
}

export interface ListMessageProps extends HTMLAttributes<HTMLParagraphElement> {
  /** Zeigt das Ladezeichen vor dem Text («Lädt …»). */
  loading?: boolean
  /** Unter einer `Table dense`: so hoch wie deren Zeilen. Der Abstand zum Rand bleibt derselbe (16 px). */
  dense?: boolean
  children: ReactNode
}

/** Text an Stelle der Zeilen: leere Liste, kein Treffer, «Lädt …». Fluchtet mit der ersten Spalte der Tabelle. */
export function ListMessage({ loading = false, dense = false, className, children, ...rest }: ListMessageProps) {
  return (
    <p className={cx(loading && 'flex items-center gap-2', 'px-[var(--table-edge-px)] text-ink-subtle', dense ? 'py-1.5' : 'py-3', className)} {...rest}>
      {loading && <Spinner />}
      {children}
    </p>
  )
}
