import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import type { ScreenRequest } from '../../../../app/screenProps'
import { Badge, Bar, Button, ToolbarSeparator } from '../../../../components/ui'
import { useAuth } from '../../../auth/authContext'
import { invoiceApi, invoiceCapabilitiesQueryKey } from '../../../invoice/invoices/invoiceApi'
import { invoicePermissions } from '../../../invoice/invoices/invoiceTypes'
import type { Dossier } from '../dossierApi'
import { orderRowKey, useDossierOrders } from '../orders/dossierOrderApi'
import { CloseTasksDialog } from './CloseTasksDialog'
import { OpenInvoiceDialog } from './OpenInvoiceDialog'

// Leiste «Rechnung» im Dossier (Original `ProjectStrip`, Project.resolved.xml:1557-1562; Entwurf
// Rechnung 5.11, Dossier 2.4): «Neue Rechnung» öffnet die Maske «Rechnung» mit einem Vorschlag zum
// Dossier und zum in «Aufträge» gewählten Auftrag (W-1, W-2); «Rechnung öffnen» zeigt die Rechnungen
// des Dossiers und öffnet die gewählte; «Aufträge schliessen» markiert Etappen ohne Rechnung (W-9).
// Ohne Server der Rechnung bleiben die Knöpfe gesperrt mit Hinweis. «Neue Rechnung» ist zusätzlich
// gesperrt bei gesperrtem Dossier oder Kunden (DE R-24).

interface Props {
  /** Das Dossier meldet die Rechnung als angeschlossen (`capabilities.invoices`). */
  dossierReportsInvoices: boolean
  /** Hinweis, solange die Rechnung nicht angeschlossen ist. */
  unavailableTitle: string | undefined
  dossier: Dossier | undefined
  /** In «Aufträge» gewählte Zeile (`orderRowKey`). */
  selectedOrderKey: string | null
  /** DE R-24: inaktiv, abgeschlossen oder Kunde gesperrt. */
  locked: boolean
  /** Öffnet die Maske «Rechnung» mit der Anfrage; meldet selbst, wenn sie nicht aufgeht. */
  onOpenInvoiceScreen: (request: Omit<ScreenRequest, 'nonce'>) => void
}

type DialogKind = 'none' | 'open' | 'close'

export function DossierInvoiceBar({ dossierReportsInvoices, unavailableTitle, dossier, selectedOrderKey, locked, onOpenInvoiceScreen }: Props) {
  const { hasPermission } = useAuth()
  const canView = hasPermission(invoicePermissions.view)
  const canEdit = hasPermission(invoicePermissions.edit)
  const [dialog, setDialog] = useState<DialogKind>('none')
  const capabilities = useQuery({ queryKey: invoiceCapabilitiesQueryKey, queryFn: invoiceApi.capabilities, staleTime: 5 * 60_000 })
  // Verfügbar, sobald der Server der Rechnung antwortet; fällt die Abfrage aus anderem Grund aus, gilt die Meldung des Dossiers.
  const available = capabilities.data !== undefined ? capabilities.data.server : capabilities.isError && dossierReportsInvoices
  const ordersAvailable = capabilities.data?.orders ?? false

  // Der gewählte Auftrag: Kunde des Auftrags für den Vorschlag (sonst der des Dossiers).
  const orders = useDossierOrders(dossier?.id ?? null, selectedOrderKey !== null)
  const selectedRow = selectedOrderKey === null ? undefined : (orders.data ?? []).find((row) => orderRowKey(row) === selectedOrderKey)
  const selectedOrderId = selectedRow?.orderId ?? null

  const missingTitle = unavailableTitle ?? 'Folgt mit der Maske «Rechnung»'
  const newTitle =
    !available ? missingTitle
    : !canEdit ? 'Sie dürfen keine Rechnungen erfassen.'
    : dossier === undefined ? 'Zuerst das Dossier aktivieren.'
    : locked ? 'Das Dossier ist inaktiv oder abgeschlossen, oder der Kunde ist gesperrt.'
    : selectedOrderId !== null ? 'Neue Rechnung zum gewählten Auftrag'
    : 'Neue Rechnung zu allen Aufträgen des Dossiers'
  const openTitle = !available ? missingTitle : !canView ? 'Sie dürfen keine Rechnungen lesen.' : dossier === undefined ? 'Zuerst das Dossier aktivieren.' : 'Rechnungen des Dossiers'
  const closeTitle =
    !available ? missingTitle
    : !canEdit ? 'Sie dürfen keine Aufträge schliessen.'
    : !ordersAvailable ? 'Der Auftrag ist an die Rechnung noch nicht angeschlossen.'
    : dossier === undefined ? 'Zuerst das Dossier aktivieren.'
    : 'Etappen ohne Rechnung als fakturiert markieren'

  const onNewInvoice = () => {
    if (dossier === undefined) {
      return
    }
    onOpenInvoiceScreen({
      action: 'newForDossier',
      payload: {
        dossierId: dossier.id,
        ...(selectedOrderId !== null ? { orderId: selectedOrderId } : {}),
        customerId: selectedRow?.customerId ?? dossier.customerId,
        departmentId: dossier.departmentId,
        branchId: dossier.branchId,
      },
    })
  }

  return (
    <>
      <Bar role="toolbar" aria-label="Rechnung" className="flex-wrap">
        <Button variant="ghost" size="sm" icon="plus" disabled={!available || !canEdit || dossier === undefined || locked} title={newTitle} onClick={onNewInvoice}>
          Neue Rechnung
        </Button>
        <ToolbarSeparator />
        <Button variant="ghost" size="sm" icon="document" disabled={!available || !canView || dossier === undefined} title={openTitle} onClick={() => setDialog('open')}>
          Rechnung öffnen
        </Button>
        <ToolbarSeparator />
        <Button variant="ghost" size="sm" icon="check" disabled={!available || !canEdit || !ordersAvailable || dossier === undefined} title={closeTitle} onClick={() => setDialog('close')}>
          Aufträge schliessen
        </Button>
        {!available && <Badge className="ml-1">folgt</Badge>}
      </Bar>

      {dialog === 'open' && dossier !== undefined && (
        <OpenInvoiceDialog
          dossierId={dossier.id}
          onClose={() => setDialog('none')}
          onOpen={(invoiceId) => {
            setDialog('none')
            onOpenInvoiceScreen({ recordId: invoiceId })
          }}
        />
      )}
      {dialog === 'close' && dossier !== undefined && <CloseTasksDialog dossierId={dossier.id} onClose={() => setDialog('none')} />}
    </>
  )
}
