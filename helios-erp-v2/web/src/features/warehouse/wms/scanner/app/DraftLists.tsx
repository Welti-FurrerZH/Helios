import type { ReactNode } from 'react'
import { cx, Icon } from '../../../../../components/ui'
import { ScannerScreen } from './frame'
import type { ScanDraftItem, ScanDraftLine } from './scannerApi'
import { formatQuantity, rowTone } from './scannerLogic'
import { IconButton, ItemPicture, LabelValue, TouchButton } from './ui'

// Listen einer Scanliste: Artikel je Zeile wie heute (`MoveInPage`, `MoveOutPage`, `OrderMoveOutPage`), aufklappen
// mit Tippen (eine Zeile zur Zeit, grau hinterlegt), Seriennummern einer Zeile als Unterseite (`SerialNoPage`).

const toneClass = {
  open: 'bg-surface',
  complete: 'bg-success-soft',
  over: 'bg-warning-soft',
} as const

function Row({ expanded, tone = 'open', onToggle, children, details }: { expanded: boolean; tone?: keyof typeof toneClass; onToggle: () => void; children: ReactNode; details: ReactNode }) {
  return (
    <li className={cx('border-b border-line', expanded && tone === 'open' ? 'bg-surface-hover' : toneClass[tone])}>
      <button
        type="button"
        aria-expanded={expanded}
        onClick={onToggle}
        className="flex min-h-12 w-full items-start gap-2 px-3 py-2 text-left focus-visible:outline-2 focus-visible:outline-offset-[-2px] focus-visible:outline-focus"
      >
        <div className="min-w-0 flex-1">{children}</div>
        <Icon name={expanded ? 'chevronUp' : 'chevronDown'} className="mt-1 text-ink-subtle" />
      </button>
      {expanded && <div className="px-3 pb-3">{details}</div>}
    </li>
  )
}

/** Hinweis über einer leeren Liste («Seriennummern scannen»). */
export function EmptyHint({ children }: { children: ReactNode }) {
  return <p className="px-4 py-8 text-center text-base text-ink-muted">{children}</p>
}

export interface FreeItemListProps {
  items: readonly ScanDraftItem[]
  expandedId: string | null
  onToggle: (itemId: string) => void
  /** Bild beim Aufklappen (Entsorgen, Umlagern Ausgang). */
  showsPicture: boolean
  onShowLines: (itemId: string) => void
  onRemoveItem: (itemId: string) => void
  busy: boolean
}

/** Einlagern, Entsorgen, Umlagern: «Artikel-Nr.», «Bezeichnung», «Anzahl»; aufgeklappt «B/L/H:», «Farbe:», «Material:». */
export function FreeItemList({ items, expandedId, onToggle, showsPicture, onShowLines, onRemoveItem, busy }: FreeItemListProps) {
  return (
    <ul>
      {items.map((item) => (
        <Row
          key={item.itemId}
          expanded={expandedId === item.itemId}
          onToggle={() => onToggle(item.itemId)}
          details={
            <div className="flex flex-col gap-2">
              {showsPicture && <ItemPicture itemId={item.itemId} />}
              <dl className="text-sm">
                <LabelValue label="B/L/H:">{item.dimensions}</LabelValue>
                <LabelValue label="Farbe:">{item.color}</LabelValue>
                <LabelValue label="Material:">{item.material}</LabelValue>
              </dl>
              <div className="flex gap-2">
                <TouchButton className="flex-1" onClick={() => onShowLines(item.itemId)}>
                  {item.isSerial ? 'Seriennummern' : 'Codes'}
                </TouchButton>
                <TouchButton variant="ghost-danger" icon="trash" className="flex-1" disabled={busy} onClick={() => onRemoveItem(item.itemId)}>
                  Löschen
                </TouchButton>
              </div>
            </div>
          }
        >
          <div className="flex items-baseline gap-2">
            <span className="min-w-0 flex-1 truncate font-semibold text-ink">{item.itemNumber}</span>
            <span className="shrink-0 text-base font-semibold tabular-nums text-ink">{formatQuantity(item.scanned)}</span>
          </div>
          <p className="truncate text-sm text-ink-muted">{item.itemName}</p>
        </Row>
      ))}
    </ul>
  )
}

export interface OrderItemListProps {
  items: readonly ScanDraftItem[]
  expandedId: string | null
  onToggle: (itemId: string) => void
  /** Nur Ansicht (ohne Annahme): keine Knöpfe. */
  readOnly: boolean
  onShowLines: (itemId: string) => void
}

/** Aufträge: «Artikel-Nr.», «Bezeichnung», Ist/Soll, «Fach (Menge)»; grün bei Ist = Soll, orange darüber und bei Fremdartikeln (WR-S32). */
export function OrderItemList({ items, expandedId, onToggle, readOnly, onShowLines }: OrderItemListProps) {
  return (
    <ul>
      {items.map((item) => (
        <Row
          key={item.itemId}
          tone={rowTone(item.state)}
          expanded={expandedId === item.itemId}
          onToggle={() => onToggle(item.itemId)}
          details={
            readOnly ? null : (
              <TouchButton className="w-full" disabled={item.lines.length === 0} onClick={() => onShowLines(item.itemId)}>
                SN Löschen
              </TouchButton>
            )
          }
        >
          <div className="flex items-baseline gap-2">
            <span className="min-w-0 flex-1 truncate font-semibold text-ink">{item.itemNumber}</span>
            <span className="shrink-0 text-base font-semibold tabular-nums text-ink">
              {formatQuantity(item.scanned)} / {item.ordered === null ? '–' : formatQuantity(item.ordered)}
            </span>
          </div>
          <p className="truncate text-sm text-ink-muted">{item.itemName}</p>
          {item.locationHints.length > 0 && <p className="mt-0.5 break-words text-sm text-ink">{item.locationHints.join(', ')}</p>}
        </Row>
      ))}
    </ul>
  )
}

export interface LinesViewProps {
  item: ScanDraftItem
  busy: boolean
  onRemoveLine: (line: ScanDraftLine) => void
  onRemoveItem: () => void
  onBack: () => void
}

/**
 * Seriennummern (bzw. Mengen-Codes) einer Zeile (`SerialNoPage`): einzelne Zeile oder den ganzen Artikel löschen
 * (WR-S26; heute nur der ganze Artikel, VF-S15).
 */
export function LinesView({ item, busy, onRemoveLine, onRemoveItem, onBack }: LinesViewProps) {
  return (
    <ScannerScreen
      title={item.itemName || item.itemNumber}
      onBack={onBack}
      actions={
        <TouchButton variant="ghost-danger" icon="trash" className="flex-1" disabled={busy || item.lines.length === 0} onClick={onRemoveItem}>
          Alle löschen
        </TouchButton>
      }
    >
      <p className="border-b border-line bg-surface px-3 py-2 text-sm text-ink-muted">
        {item.itemNumber} · {item.lines.length} {item.isSerial ? 'Seriennummern' : 'Codes'}
      </p>
      {item.lines.length === 0 ? (
        <EmptyHint>Keine Zeilen.</EmptyHint>
      ) : (
        <ul>
          {item.lines.map((line) => (
            <li key={line.id} className="flex min-h-12 items-center gap-2 border-b border-line bg-surface pl-3">
              <div className="min-w-0 flex-1 py-1.5">
                <p className="break-all font-medium text-ink">{line.code}</p>
                {(!item.isSerial || line.targetCode) && (
                  <p className="text-sm text-ink-muted">
                    {!item.isSerial && `${formatQuantity(line.quantity)}x`}
                    {!item.isSerial && line.sourceCode && ` · aus Fach ${line.sourceCode}`}
                    {!item.isSerial && line.targetCode && ' · '}
                    {line.targetCode && `Fach ${line.targetCode}`}
                    {line.isCommitted && ' · zwischengespeichert'}
                  </p>
                )}
              </div>
              <IconButton icon="trash" label={`${line.code} löschen`} className="text-danger-text" disabled={busy} onClick={() => onRemoveLine(line)} />
            </li>
          ))}
        </ul>
      )}
    </ScannerScreen>
  )
}
