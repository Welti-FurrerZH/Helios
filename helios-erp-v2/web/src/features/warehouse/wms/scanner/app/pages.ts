import type { ComponentType } from 'react'
import { AddPage } from './pages/AddPage'
import { DisposePage, StoreInPage } from './pages/FreeDraftPage'
import { InfoPage } from './pages/InfoPage'
import { OrdersPage } from './pages/OrdersPage'
import { TransferPage } from './pages/TransferPage'
import { type ScannerMenuEntry, scannerPermissions } from './scannerLogic'

// Seitenregister der Scanner-App (Entwurf «Scanner-App» 6.2): Menü, Rechte und Seiten an einer Stelle. Die Wurzel
// (`ScannerApp`) zeigt die Einträge mit Recht in dieser Reihenfolge (WR-S06) und öffnet die Seite des Eintrags. Eine
// weitere Seite (Teil 5) kommt als eine Zeile hinzu (Koordinator); sonst ändert sich nichts.

/** Was die Wurzel jeder Seite mitgibt. */
export interface ScannerPageProps {
  /** Titel des Eintrags (Kopfzeile). */
  title: string
}

export interface ScannerPage extends ScannerMenuEntry {
  component: ComponentType<ScannerPageProps>
}

/** Einträge in der heutigen Reihenfolge (`APP/AppShell.cs`); Verfügbarkeit, Lagerumstrukturierung, Palette entfallen (W-S05). */
export const scannerPages: readonly ScannerPage[] = [
  { key: 'orders', title: 'Aufträge', permission: scannerPermissions.view, component: OrdersPage },
  { key: 'add', title: 'Hinzufügen', permission: scannerPermissions.edit, component: AddPage },
  { key: 'storeIn', title: 'Einlagern', permission: scannerPermissions.edit, component: StoreInPage },
  { key: 'dispose', title: 'Entsorgen', permission: scannerPermissions.delete, component: DisposePage },
  { key: 'transfer', title: 'Umlagern', permission: scannerPermissions.edit, component: TransferPage },
  { key: 'info', title: 'Lagerinformation', permission: scannerPermissions.view, component: InfoPage },
]

/** Eintrag zum Schlüssel; unbekannt → `undefined`. */
export const pageOf = (key: string): ScannerPage | undefined => scannerPages.find((page) => page.key === key)
