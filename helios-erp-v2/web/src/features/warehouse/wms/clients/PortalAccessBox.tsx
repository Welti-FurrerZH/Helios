import type { JSX } from 'react'
import { useAuth } from '../../../auth/authContext'

// Bereich «Portal» der Maske «Lagerkunde» (Entwurf Teil 2 2.12, 8.5; Teil 4 B-9, WR-P22): Empfänger und Text der
// Bestätigungs-Mail, «alle Preise im Webshop anzeigen» und die Portal-Konten gehören dem WMS-Portal (Teil 4). Kein
// Token in der Maske (WR-M09, W-WM-01). Der Bereich hat eigene Rechte (`warehouse.wms.portalaccess.*`) und steht
// darum ausserhalb des gesperrten Feldsatzes der Maske. Bis Teil 4 seinen Baustein liefert (WP5, Welle W7), zeigt
// der Kasten nichts; `panel` hält die Angaben für `PortalClientPanel` bereit (B-9: `clientId`, `canEdit`, `canDelete`).

export interface PortalAccessBoxProps {
  /** Der gespeicherte Lagerkunde; `null` bei einem neuen. */
  clientId: string | null
}

/** Angaben für `PortalClientPanel` (Teil 4 B-9). */
export interface PortalPanelProps {
  clientId: string
  canEdit: boolean
  canDelete: boolean
}

export function PortalAccessBox({ clientId }: PortalAccessBoxProps): JSX.Element | null {
  const { hasPermission } = useAuth()
  const panel: PortalPanelProps | null =
    clientId === null || !hasPermission('warehouse.wms.portalaccess.view')
      ? null
      : { clientId, canEdit: hasPermission('warehouse.wms.portalaccess.edit'), canDelete: hasPermission('warehouse.wms.portalaccess.delete') }
  if (panel === null) {
    return null
  }
  return (
    <>
      {/* WMS-Portal: PortalClientPanel (WP5) – einsetzen als <PortalClientPanel {...panel} /> */}
    </>
  )
}
