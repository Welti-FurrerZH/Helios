import { createElement } from 'react'
import type { OfferToolbarAction } from '../offerTypes'
import { OfferDossierAction } from './OfferDossierAction'

// Eintrag des Pakets V3-O für `offerTabRegistry.ts` (Entwurf Offerte 8.1; Geschäftskern-Vertrag 2.8).
// Bei der Zusammenführung:
//
//   import { offerDossierToolbarAction } from './handover/offerHandoverParts'
//   export const offerToolbarActions: OfferToolbarAction[] = [ …, offerDossierToolbarAction ]
//
// Der Eintrag braucht `openScreen` vom Rahmen (Ergänzung zu `OfferPartProps`, siehe
// `OfferHandoverPartProps` in `offerHandoverApi.ts`); ohne blendet er sich aus.

/** «Dossier anlegen» bzw. «Zum Dossier» / «Verweise», nach «Drucken» und «Mailen». */
export const offerDossierToolbarAction: OfferToolbarAction = {
  key: 'dossier',
  label: 'Dossier anlegen',
  order: 30,
  render: (props) => createElement(OfferDossierAction, props),
}
