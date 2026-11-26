import { createElement } from 'react'
import type { OfferTabDefinition } from '../offerTypes'
import { OfferPositionsPanel } from './OfferPositionsPanel'
import { OfferPricingBox } from './OfferPricingBox'

// Einträge des Pakets 2 für `offerTabRegistry.ts` (Entwurf Offerte 8.1). Bei der Zusammenführung:
//
//   import { offerPositionsStagePart, offerPricingHeaderPart } from './positions/offerPositionParts'
//   export const offerStageParts: OfferTabDefinition[] = [offerPositionsStagePart]
//   export const offerHeaderParts: OfferTabDefinition[] = [offerPricingHeaderPart]

/** Kasten «Währung und Beträge» neben dem Kopf. */
export const offerPricingHeaderPart: OfferTabDefinition = {
  key: 'pricing',
  label: 'Währung und Beträge',
  order: 10,
  render: (props) => createElement(OfferPricingBox, props),
}

/** Teil «Details» unter der gewählten Etappe: die Positionen je Art. */
export const offerPositionsStagePart: OfferTabDefinition = {
  key: 'details',
  label: 'Details',
  order: 10,
  render: (props) => createElement(OfferPositionsPanel, props),
}
