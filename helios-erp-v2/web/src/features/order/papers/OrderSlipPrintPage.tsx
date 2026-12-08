import type { ScreenProps } from '../../../app/screenProps'
import { paperListPermissions } from './paperListApi'
import { PaperPrintScreen, type PaperPrintScreenConfig } from './PaperPrintScreen'

// Maske «Auftragsscheine drucken» (Original: Context «PrintOrderPapers», Fenster «Auftragsscheine»;
// Entwurf «Materialschein» 2.4, 2.5). Liste der Bestellungen eines Tages, die in der Disposition
// stehen: ohne Haken die disponierten mit Zuteilung (neu zu drucken), mit «Kopie» die schon
// gedruckten, mit «nicht disponierte Auftragsscheine» die noch nicht disponierten. Gedruckt werden
// alle angehakten Auftragsscheine «Auftrag-A<Nr.>» in einem PDF; «Drucken» hebt disponierte
// Bestellungen auf 26. Der Bereich ist mit dem eigenen vorbelegt und ohne Administratorrecht gesperrt (L-12).

const config: PaperPrintScreenConfig = {
  kind: 'order-slips',
  title: 'Auftragsscheine drucken',
  viewPermission: paperListPermissions.orderSlipsView,
  editPermission: paperListPermissions.orderSlipsEdit,
  paperTitle: 'Auftragsscheine',
  taskPrefix: 'A',
  hasNotScheduled: true,
  extraColumn: 'time',
  usesOwnDepartment: true,
  copyHint: 'Nur Bestellungen, deren Auftragsschein schon gedruckt ist',
  emptyText: 'Für diese Auswahl gibt es keinen Auftragsschein.',
}

export function OrderSlipPrintPage({ active }: ScreenProps) {
  return <PaperPrintScreen active={active} config={config} />
}
