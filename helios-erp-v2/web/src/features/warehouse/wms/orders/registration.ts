import { createElement } from 'react'
import type { OrderActionExtension, PositionTabExtension } from '../../../order/orders/extensions'
import { FurnitureTab } from './FurnitureTab'
import { WmsDeliveryNoteAction } from './WmsDeliveryNoteAction'
import { wmsOrderApi } from './wmsOrderApi'

// Einträge des WMS in der Maske «Auftrag» (Entwurf Teil 2 8.6, 8.8). Eingetragen in `extensions.ts` vom
// Koordinator: `positionTabs.push(...wmsPositionTabs)` und `orderActions.push(...wmsOrderActions)`.

/** Unterreiter «Möbel» der Positionen nach «Dienstleistung» (`WCTX/Order:1877-1935`); nur bei Lageraufträgen. */
export const wmsPositionTabs: PositionTabExtension[] = [
  {
    key: 'wmsFurniture',
    title: 'Möbel',
    appliesTo: (_orderId, taskId) => wmsOrderApi.isWmsTask(taskId),
    component: (props) => createElement(FurnitureTab, props),
  },
]

/** «Lieferschein WMS» in der Werkzeugleiste (`BLW/clsOrder.cs:1790-1898`); zeigt sich nur bei Lageraufträgen. */
export const wmsOrderActions: OrderActionExtension[] = [{ key: 'wmsDeliveryNote', component: (props) => createElement(WmsDeliveryNoteAction, props) }]
