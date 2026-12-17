import { useState } from 'react'
import { scanFunctions } from '../scannerLogic'
import { TouchTabs } from '../ui'
import { FreeDraftPage } from './FreeDraftPage'

// «Umlagern» (Entwurf «Scanner-App» 5.9, WR-S43): Reiter «Auslagern» (Funktion 4) und «Einlagern» (Funktion 5), je
// eigene Liste; der Eingang zeigt die Anzahl der eigenen offenen Ausgänge.

type TransferTab = 'out' | 'in'

const tabs = [
  { key: 'out', title: 'Auslagern' },
  { key: 'in', title: 'Einlagern' },
] as const

export function TransferPage() {
  const [tab, setTab] = useState<TransferTab>('out')
  return (
    <FreeDraftPage
      key={tab}
      title="Umlagern"
      scanFunction={tab === 'out' ? scanFunctions.transferOut : scanFunctions.transferIn}
      tabs={<TouchTabs label="Umlagern" tabs={tabs} current={tab} onSelect={setTab} />}
    />
  )
}
