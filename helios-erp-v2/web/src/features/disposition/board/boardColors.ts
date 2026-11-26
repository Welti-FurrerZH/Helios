import { resourceGroups, transferStatus } from '../api/boardApi'

// Farbtafel der Tafel (Entwurf Disposition 2.3; Legende des Originals Scheduling.resolved.xml:506-556).
// Die Farbfamilien folgen dem Original (Tagesauftrag hellgrün, temp. disponiert kräftiges Grün,
// Disponiert hellblau, Unvollständig rötlich, Ausfälle grau), ausgedrückt in den benannten Werten der
// Gestaltungsgrundlage statt in festen Farben. Farbe ist nie das einzige Merkmal: Jeder Eintrag trägt
// ein Kürzel oder Sinnbild, und die Legende nennt den Text.

/** Wert der Legende für den Zustand einer Etappe (Regel R-06). */
export type TaskToneValue = 1 | 5 | 24 | 25

export interface ToneEntry {
  /** Wert der Legende im Original. */
  value: number
  /** Text der Legende. */
  label: string
  /** Kürzel im Farbfeld, im Balken oder in der Zelle. */
  code: string
  /** Klassen für Fläche, Rand und Schrift. */
  className: string
}

export const taskTones: Record<TaskToneValue, ToneEntry> = {
  1: { value: 1, label: 'Tagesauftrag', code: 'TA', className: 'border-success-line bg-success-soft text-success-text' },
  5: { value: 5, label: 'Unvollständig', code: 'UV', className: 'border-danger-line bg-danger-soft text-danger-text' },
  24: { value: 24, label: 'temp. disponiert', code: 'Tmp', className: 'border-dashed border-success bg-success-line text-success-text' },
  25: { value: 25, label: 'Disponiert', code: 'Dis', className: 'border-info bg-info-soft text-info-text' },
}

/** Reihenfolge der Gruppe «Auftrag» in der Legende (ohne die nie erreichten Einträge, Entwurf 9.1 W-04). */
export const taskToneOrder: readonly TaskToneValue[] = [1, 5, 25, 24]

/** Gruppe «Status Mobiletransfer» (Legende 5001 bis 5054) nach dem Übertragungsstatus der Etappe. */
export const transferTones: Record<number, ToneEntry> = {
  [transferStatus.marked]: { value: 5001, label: 'Transfer', code: 'T', className: 'border-info-line bg-info-soft text-info-text' },
  [transferStatus.autoClosed]: { value: 5009, label: 'automatisch geschlossen', code: 'G', className: 'border-warning-line bg-warning-soft text-warning-text' },
  [transferStatus.rejected]: { value: 5010, label: 'Abgelehnt', code: 'X', className: 'border-danger-line bg-danger-soft text-danger-text' },
  [transferStatus.inPortal]: { value: 5005, label: 'in Portal', code: 'P', className: 'border-success-line bg-success-soft text-success-text' },
  [transferStatus.running]: { value: 5050, label: 'wird ausgeführt', code: 'A', className: 'border-success bg-success text-ink-on-color' },
  [transferStatus.finished]: { value: 5054, label: 'Abgeschlossen', code: 'F', className: 'border-brand-900 bg-brand-900 text-ink-on-color' },
}

/** Reihenfolge wie in der Legende des Originals. */
export const transferToneOrder: readonly number[] = [
  transferStatus.marked,
  transferStatus.autoClosed,
  transferStatus.rejected,
  transferStatus.inPortal,
  transferStatus.running,
  transferStatus.finished,
]

/** Gruppe «Ressource» (Legende 101 bis 106): Kürzel im Zeilenkopf der Ressource. */
export const resourceTones: Record<number, ToneEntry> = {
  [resourceGroups.employeeFix]: { value: 101, label: 'Mitarbeiter (fix)', code: 'MA', className: 'border-line-strong bg-surface-hover text-ink-muted' },
  [resourceGroups.vehicleFix]: { value: 102, label: 'Fahrzeug', code: 'FZ', className: 'border-brand-200 bg-brand-50 text-brand-700' },
  [resourceGroups.employeeTemp]: { value: 103, label: 'Mitarbeiter (tmp)', code: 'MT', className: 'border-info-line bg-info-soft text-info-text' },
  [resourceGroups.partner]: { value: 104, label: 'Partner', code: 'PA', className: 'border-warning-line bg-warning-soft text-warning-text' },
  [resourceGroups.agencyEmployee]: { value: 105, label: 'Agenturmitarbeiter', code: 'AM', className: 'border-success-line bg-success-soft text-success-text' },
  [resourceGroups.agencyVehicle]: { value: 106, label: 'Agenturfahrzeug', code: 'AF', className: 'border-warning bg-warning-line text-warning-text' },
}

export const resourceToneOrder: readonly number[] = [
  resourceGroups.employeeFix,
  resourceGroups.vehicleFix,
  resourceGroups.employeeTemp,
  resourceGroups.partner,
  resourceGroups.agencyEmployee,
  resourceGroups.agencyVehicle,
]

export const resourceToneOf = (group: number): ToneEntry => resourceTones[group] ?? { value: group, label: 'Ressource', code: 'RE', className: 'border-line-strong bg-surface-hover text-ink-muted' }

/** Ausfall (Legende 200 und die Ausfallarten): grau, mit dem Kürzel der Art im Balken. */
export const absenceTone: ToneEntry = { value: 200, label: 'Ausfall', code: 'Ausfall', className: 'border-line-control bg-surface-hover text-ink-muted' }

/** «Einsatz in Auftrag» (Legende 1099 und 2099, Kürzel «DA»): Zuteilung auf einer Etappe ausserhalb der Tafel. */
export const outsideJobTone: ToneEntry = { value: 1099, label: 'Einsatz in Auftrag', code: 'DA', className: 'border-line-control bg-surface-muted text-ink-muted' }

/** SMS-Status der Zuteilung 1 bis 5 (Farben des Originals: hellblau, gelbgrün, grün, dunkelblau, rot). */
export const smsTones: Record<number, string> = {
  1: 'border-info-line bg-info-soft text-info-text',
  2: 'border-warning-line bg-warning-soft text-warning-text',
  3: 'border-success-line bg-success-soft text-success-text',
  4: 'border-brand-900 bg-brand-900 text-ink-on-color',
  5: 'border-danger-line bg-danger-soft text-danger-text',
}

/** «GS» (Gelegenheitsschein) gesetzt: im Original rosa. */
export const slipTone = 'border-danger-line bg-danger-soft text-danger-text'
