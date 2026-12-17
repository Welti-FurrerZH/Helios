import { useState } from 'react'
import type { ScreenProps } from '../../../../../app/screenProps'
import { Screen, TabBar, TabButton } from '../../../../../components/ui'
import { useAuth } from '../../../../auth/authContext'
import { BarcodeRulesTab } from './BarcodeRulesTab'
import { OpenScanDraftsTab } from './OpenScanDraftsTab'
import { ScannerUsersTab } from './ScannerUsersTab'

// Maske «Handscanner» (Teil 3 «WMS-Scanner», Paket S5; Menü «WMS»). Drei Registerkarten:
// - «Barcode-Regeln»: wie das Gerät aus einem Etikett die Artikelnummer liest (ersetzt die fest codierten Kennungen
//   «ima», «uzh», «87», «71» des Originals, AddViewModel.cs:297-341; F-S5: ohne Lagerkunde gelten sie für alle).
// - «Scanner-Benutzer»: Standort je Benutzer (Teil 1 WmsUserSetting; ersetzt tblUser.strOccupation, F-S7).
// - «Offene Scanlisten»: Zwischenstände am Gerät; «Löschen» gibt bei Aufträgen die Etappe frei (F-S9). Ansicht
//   «Gesperrte Etappen ohne Scanliste»: «Freigeben» hebt Sperren ohne Liste auf (F-S9, z. B. aus der Übernahme).
// Rechte warehouse.wms.scannersetup.view/.edit/.delete; der Server prüft sie.

export type ScannerSetupTab = 'rules' | 'users' | 'drafts'

export function ScannerSetupPage(_props: ScreenProps) {
  const { hasPermission } = useAuth()
  const [tab, setTab] = useState<ScannerSetupTab>('rules')
  const canEdit = hasPermission('warehouse.wms.scannersetup.edit')
  const canDelete = hasPermission('warehouse.wms.scannersetup.delete')

  const tabs = (
    <TabBar>
      <TabButton current={tab} tab="rules" onSelect={setTab}>
        Barcode-Regeln
      </TabButton>
      <TabButton current={tab} tab="users" onSelect={setTab}>
        Scanner-Benutzer
      </TabButton>
      <TabButton current={tab} tab="drafts" onSelect={setTab}>
        Offene Scanlisten
      </TabButton>
    </TabBar>
  )

  return (
    <Screen>
      {tab === 'rules' && <BarcodeRulesTab tabs={tabs} canEdit={canEdit} canDelete={canDelete} />}
      {tab === 'users' && <ScannerUsersTab tabs={tabs} canEdit={canEdit} />}
      {tab === 'drafts' && <OpenScanDraftsTab tabs={tabs} canDelete={canDelete} />}
    </Screen>
  )
}
