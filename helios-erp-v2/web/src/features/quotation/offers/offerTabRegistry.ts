import { createElement, Fragment } from 'react'
import { OfferCalculationTab } from './international/OfferCalculationTab'
import { OfferCarriersTab } from './international/OfferCarriersTab'
import { offerDossierToolbarAction } from './handover/offerHandoverParts'
import { OfferFollowUpTab } from './mail/OfferFollowUpTab'
import { OfferMailAction } from './mail/OfferMailDialog'
import { type OfferTabDefinition, offerTabOrder, type OfferToolbarAction } from './offerTypes'
import { offerPositionsStagePart, offerPricingHeaderPart } from './positions/offerPositionParts'
import { OfferPrintAction } from './print/OfferPrintAction'

// Register der Teile der Maske «Offerte» (Entwurf Offerte 8.1). Der Rahmen (`OffersPage`) zeigt,
// was hier steht, in der Reihenfolge von `order`. Jedes Paket nennt seine Einträge in seinem
// Bericht; eingetragen werden sie bei der Zusammenführung (die Datei ist danach gemeinsam):
//
//   Paket 2 (Positionen):    offerHeaderParts  «Währung und Beträge»   (positions/OfferPricingBox.tsx)
//                            offerStageParts   «Details»               (positions/OfferPositionsPanel.tsx)
//   Paket 3 (International): offerTabs         «International»          (international/OfferCarriersTab.tsx)
//                            offerTabs         «International Kalkulation» (international/OfferCalculationTab.tsx)
//   Paket 4 (Druck):         offerToolbarActions «PDF»                 (print/OfferPrintAction.tsx)
//   Paket 5 (Mail):          offerToolbarActions «Mailen», offerTabs «Nachfassen» (mail/…)
//
// Der Reiter «Anhänge / Dokumente» (Platz offerTabOrder.documents) bleibt ausgeblendet, bis die
// Dokumentablage gebaut ist (Vertrag 5, V-12); die obere Liste «Anhänge» entfällt (Entwurf 2.5).

/**
 * Leerer Inhalt für die eigenen Reiter des Kerns: «Allgemein» und «Textinhalte» zeichnet der
 * Rahmen selbst, weil sie die Eingaben des Kopfs (Entwurf) brauchen, die er führt.
 */
const drawnByFrame = () => createElement(Fragment)

/** Schlüssel der beiden Reiter, die der Rahmen selbst zeichnet. */
export const offerFrameTabKeys = { general: 'general', texts: 'texts' } as const

/** Reiter der Maske. */
export const offerTabs: OfferTabDefinition[] = [
  { key: offerFrameTabKeys.general, label: 'Allgemein', order: offerTabOrder.general, render: drawnByFrame },
  { key: offerFrameTabKeys.texts, label: 'Textinhalte', order: offerTabOrder.texts, render: drawnByFrame },
  { key: 'international', label: 'International', order: offerTabOrder.international, render: (props) => createElement(OfferCarriersTab, props) },
  {
    key: 'internationalCalculation',
    label: 'International Kalkulation',
    order: offerTabOrder.internationalCalculation,
    render: (props) => createElement(OfferCalculationTab, props),
  },
  { key: 'followUp', label: 'Nachfassen', order: offerTabOrder.followUp, render: (props) => createElement(OfferFollowUpTab, props) },
]

/** Teile unter der gewählten Etappe (Paket 2: «Details» mit den Positionen). */
export const offerStageParts: OfferTabDefinition[] = [offerPositionsStagePart]

/** Kästen neben dem Kopf (Paket 2: «Währung und Beträge»). */
export const offerHeaderParts: OfferTabDefinition[] = [offerPricingHeaderPart]

/** Aktionen der Werkzeugleiste (Paket 4: «PDF»; Paket 5: «Mailen»). */
export const offerToolbarActions: OfferToolbarAction[] = [
  { key: 'print', label: 'Drucken', order: 10, render: (props) => createElement(OfferPrintAction, props) },
  { key: 'mail', label: 'Mailen', order: 20, render: (props) => createElement(OfferMailAction, props) },
  offerDossierToolbarAction,
]

/** Die Einträge eines Registers nach `order`, bei gleichem Platz nach Schlüssel. */
export function byOrder<T extends { order: number; key: string }>(entries: readonly T[]): T[] {
  return [...entries].sort((a, b) => a.order - b.order || a.key.localeCompare(b.key))
}
