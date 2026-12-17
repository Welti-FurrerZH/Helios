import { createElement, type JSX } from 'react'
import { ClaimsTab } from './claims/ClaimsTab'
import { CalculationTab } from './international/CalculationTab'
import { InternationalTab } from './international/InternationalTab'
import { PaperMenu } from './papers/PaperMenu'
import { resourceTaskActions, resourceTaskTabs } from './resources/registration'
import { wmsOrderActions, wmsPositionTabs } from '../../warehouse/wms/orders/registration'

// Register der Teile anderer Pakete in der Maske «Auftrag» (Entwurf Auftrag 8.3, Paket 5). Die
// Pakete 6 und 7 hängen ihre Reiter und Aktionen hier ein, ohne dass der Rahmen ihre Dateien kennt;
// jedes Paket nennt seine Einträge im Bericht, eingetragen werden sie bei der Zusammenführung.
//
// Platz eines Eintrags: Der Rahmen zeigt die Reiter des Originals an ihrem Platz und füllt sie mit
// dem Eintrag desselben Schlüssels. Fehlt er, steht der Reiter mit «folgt» da. Einträge mit einem
// anderen Schlüssel kommen hinten an.
//
//   orderTabs  (Hauptreiter nach «Allgemein», «Textinhalte»):
//     'documents'                «Dokumente»                 (Dokumentablage, Vertrag 5 V-12)
//     'claims'                   «Schadenfall»               (Paket 7, claims/ClaimsTab.tsx)
//     'international'            «International»             (Paket 7, international/InternationalTab.tsx)
//     'internationalCalculation' «International Kalkulation» (Paket 7, international/CalculationTab.tsx)
//   taskTabs   (Reiter der gewählten Etappe):
//     'resources'                «Ressource» – Unterreiter von «Allgemein» nach «Fähigkeit/Bewilligung» (Paket 6)
//     'documents'                «Dokumente» – nach «weitere Angaben» (Dokumentablage)
//   taskActions (Schaltflächen der Etappe):
//     'series'                   «Serie» in der Leiste der Etappenliste (Paket 6, SeriesDialog.tsx)
//     'schedule'                 «Disponieren» unter den Zeiten der Etappe (Paket 6)
//   orderActions (Werkzeugleiste der Maske, nach «Löschen»):
//     'papers'                   Auftragspapiere (Paket 7, papers/PaperMenu.tsx)
//   positionTabs (Unterreiter der Positionen einer Etappe, nach «Dienstleistung»; nur wo `appliesTo` ja sagt):
//     'wmsFurniture'             «Möbel» (WMS-Welle W6, Paket OA, warehouse/wms/orders/registration.ts)
//
// Beispiel (Paket 6): `taskTabs.push({ key: 'resources', title: 'Ressource', component: (props) => createElement(AssignmentPanel, props) })`.

/** Eigenschaften eines Hauptreiters. */
export interface OrderTabProps {
  orderId: string
  /** Kein Änderungsrecht, Auftrag gesperrt (Dossier oder Kunde, R-33/R-34) oder die Maske arbeitet. */
  readOnly: boolean
  /** Der Reiter hat etwas gespeichert: Der Rahmen liest Kopf, Etappen und Summen neu. */
  onChanged: () => void
  /** Versionsmarke des Kopfs, auf der die Eingaben der Maske beruhen (für Befehle, die den Kopf ändern). */
  headerVersion?: number
  /** Sprache des Auftrags (de, fr, it, en). */
  language?: string
  /** Die Maske ist die sichtbare Registerkarte (Tastenkürzel nur dann). */
  active?: boolean
}

/** Eigenschaften eines Reiters der gewählten Etappe. */
export interface TaskTabProps {
  orderId: string
  taskId: string
  /** Status der Etappe (Liste 1092); bearbeitbar bei 15 bis 24 (R-36). */
  taskStatus: number
  /** Kein Recht, Auftrag gesperrt oder Etappe nicht bearbeitbar. */
  readOnly: boolean
  /** Der Reiter hat etwas gespeichert: Der Rahmen liest Etappe, Positionen und Summen neu. */
  onChanged: () => void
  /** Versionsmarke der Etappe, auf der die Eingaben der Maske beruhen. */
  taskVersion?: number
  /** Die Etappe hat ungespeicherte Eingaben in der Maske (z. B. Datum oder Zeiten). */
  taskDirty?: boolean
}

export interface OrderTabExtension {
  key: string
  title: string
  component: (props: OrderTabProps) => JSX.Element
}

export interface TaskTabExtension {
  key: string
  title: string
  component: (props: TaskTabProps) => JSX.Element
}

/** Schaltfläche zur gewählten Etappe (`series` in der Leiste der Etappenliste, `schedule` im Reiter «Allgemein»). */
export interface TaskActionExtension {
  key: string
  component: (props: TaskTabProps) => JSX.Element
}

/** Eigenschaften einer Aktion der Werkzeugleiste. */
export interface OrderActionProps extends OrderTabProps {
  /** Die gewählte Etappe; `null` ohne Etappe. */
  taskId: string | null
}

export interface OrderActionExtension {
  key: string
  component: (props: OrderActionProps) => JSX.Element
}

/**
 * Eigenschaften eines Unterreiters der Positionen (WMS-Welle W6, Paket OA: «Möbel»). Die Positionstabelle kennt
 * den Status der Etappe nicht; `readOnly` sagt schon, ob sie bearbeitbar ist.
 */
export type PositionTabProps = Pick<TaskTabProps, 'orderId' | 'taskId' | 'readOnly' | 'onChanged'>

/**
 * Unterreiter der Positionen einer Etappe, hinter «Dienstleistung» (Entwurf WMS Teil 2 2.7, 8.6). `appliesTo`
 * sagt, ob der Reiter bei dieser Etappe erscheint (z. B. nur bei Lageraufträgen); ein Fehler gilt als «nein».
 */
export interface PositionTabExtension {
  key: string
  title: string
  appliesTo: (orderId: string, taskId: string) => boolean | Promise<boolean>
  component: (props: PositionTabProps) => JSX.Element
}

/** Schlüssel der Plätze, die der Rahmen für die anderen Pakete freihält. */
export const extensionSlots = {
  orderDocuments: 'documents',
  claims: 'claims',
  international: 'international',
  internationalCalculation: 'internationalCalculation',
  taskResources: 'resources',
  taskDocuments: 'documents',
  taskSeries: 'series',
  taskSchedule: 'schedule',
  papers: 'papers',
} as const

export const orderTabs: OrderTabExtension[] = []
export const taskTabs: TaskTabExtension[] = []
export const taskActions: TaskActionExtension[] = []
export const orderActions: OrderActionExtension[] = []
export const positionTabs: PositionTabExtension[] = []

// Eingetragene Pakete (Zusammenführung): Paket 6 «Ressourcen und Disposition».
taskTabs.push(...resourceTaskTabs)
taskActions.push(...resourceTaskActions)

// Paket 7 «Zusatzreiter und Papiere».
orderTabs.push({ key: extensionSlots.claims, title: 'Schadenfall', component: (props) => createElement(ClaimsTab, props) })
orderTabs.push({ key: extensionSlots.international, title: 'International', component: (props) => createElement(InternationalTab, props) })
orderTabs.push({ key: extensionSlots.internationalCalculation, title: 'International Kalkulation', component: (props) => createElement(CalculationTab, props) })
orderActions.push({ key: extensionSlots.papers, component: (props) => createElement(PaperMenu, props) })

// WMS-Welle W6, Paket OA: Unterreiter «Möbel» und «Lieferschein WMS».
positionTabs.push(...wmsPositionTabs)
orderActions.push(...wmsOrderActions)
