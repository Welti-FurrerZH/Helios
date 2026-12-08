import type { ScreenProps } from '../../../app/screenProps'
import { paperListPermissions } from './paperListApi'
import { PaperPrintScreen, type PaperPrintScreenConfig } from './PaperPrintScreen'

// Maske «Materialschein drucken» (Original: Context «PrintNoteOfMaterial»; Entwurf «Materialschein»
// 2.2, 2.5). Liste der Bestellungen eines Tages mit Material (Verkauf und Miete ohne Lagermiete);
// gedruckt wird je angehakter Bestellung der Lieferschein «Auftrag-M<Nr.>», alle in einem PDF.
// «Drucken» hebt die gedruckten Materialpositionen und die Bestellung auf 22; «Kopie» zeigt nur
// Bestellungen, deren Lieferschein schon gedruckt ist. Die Spalte «gedruckt» ist neu (L-08).

const config: PaperPrintScreenConfig = {
  kind: 'delivery-notes',
  title: 'Materialschein drucken',
  viewPermission: paperListPermissions.deliveryNotesView,
  editPermission: paperListPermissions.deliveryNotesEdit,
  paperTitle: 'Lieferscheine',
  taskPrefix: 'M',
  hasNotScheduled: false,
  extraColumn: 'printed',
  usesOwnDepartment: false,
  copyHint: 'Nur Bestellungen, deren Lieferschein schon gedruckt ist',
  emptyText: 'Für diese Auswahl gibt es keine Bestellung mit Material.',
}

export function DeliveryNotePrintPage({ active }: ScreenProps) {
  return <PaperPrintScreen active={active} config={config} />
}
