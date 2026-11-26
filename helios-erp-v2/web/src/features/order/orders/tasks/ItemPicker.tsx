import { OfferItemPicker } from '../../../quotation/offers/positions/OfferItemPicker'
import { type PositionKind, type PositionTab as OfferPositionTab } from '../../../quotation/offers/positions/offerPositionApi'
import type { PositionTab } from './orderTaskApi'

// Artikelauswahl je Positionsart (Original: Dialoge der Artikelauswahl, Order.resolved.xml:1418-1473):
// mehrere Artikel ankreuzen und übernehmen; nur aktive Artikel der Art ohne Hilfsartikel, mit
// Bezeichnung in der Sprache des Auftrags. Es ist derselbe Dialog wie in der Offerte (gleiche
// Auswahl, gleiche Grenzen); hier nur auf die Reiter des Auftrags abgebildet.

interface Props {
  tab: PositionTab
  language: string
  /** Artikel, die in der Etappe mit dieser Art schon stehen (angekreuzt und gesperrt). */
  presentItemIds: ReadonlySet<string>
  busy: boolean
  onCancel: () => void
  onConfirm: (itemIds: string[]) => void
}

export function ItemPicker({ tab, language, presentItemIds, busy, onCancel, onConfirm }: Props) {
  const offerTab: OfferPositionTab = {
    key: tab.key,
    label: tab.label,
    addKind: (tab.groupTypeNumber ?? 0) as PositionKind,
    groupTypeNumber: tab.groupTypeNumber,
    kinds: tab.groupTypeNumber === null ? [] : [tab.groupTypeNumber],
    factor: tab.factor,
    hasDiscount: tab.hasDiscount,
  }
  return <OfferItemPicker tab={offerTab} language={language} presentItemIds={presentItemIds} busy={busy} onCancel={onCancel} onConfirm={onConfirm} />
}
