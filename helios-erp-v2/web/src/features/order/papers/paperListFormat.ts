import type { AddressOption } from '../../address/addresses/addressApi'
import type { DepartmentOption } from '../../systemadmin/departments/departmentsApi'

// Reine Hilfen der Materialschein-Masken: Schreibweisen der Listen und die Auswahl der Bereiche.

/** Rückfrage vor dem Verwerfen nicht gespeicherter Änderungen (Wortlaut wie in den übrigen Masken). */
export const discardQuestion = 'Die Änderungen sind noch nicht gespeichert. Verwerfen?'

/** Schlüssel der gemeinsamen Abfrage «alle nicht gelöschten Bereiche» (wie die Maske «Planung»). */
export const paperDepartmentsQueryKey = ['systemadmin', 'departments', 'options', 'active'] as const

export const isIsoDate = (value: string): boolean => /^\d{4}-\d{2}-\d{2}$/.test(value) && !Number.isNaN(Date.parse(`${value}T00:00:00Z`))

/** Anzahl Tage von `from` bis `to` («JJJJ-MM-TT»), beide Tage eingeschlossen. */
export function inclusiveDays(from: string, to: string): number {
  return Math.round((Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / 86_400_000) + 1
}

/** Zeit «hh:mm:ss» des Servers als «hh:mm»; ohne Zeit leer. */
export function formatPaperTime(value: string | null): string {
  return value === null ? '' : value.slice(0, 5)
}

/** Jede Id einmal, sortiert – so bleibt der Schlüssel der gebündelten Abfrage gleich, wenn sich nur die Reihenfolge ändert. */
export function distinctIds(values: readonly (string | null)[]): string[] {
  return [...new Set(values.filter((value): value is string => value !== null && value !== ''))].sort()
}

/**
 * Spalte «Kunde» der Druckmasken: Name, Vorname, Adresse, PLZ und Ort der Auftragsadresse
 * (Original: `strName + strFirstName + strAddress1 + strZip + strCity`).
 */
export function addressLineOf(address: AddressOption): string {
  const street = address.streetAndNumber.trim() || address.addressLine1.trim()
  const place = `${address.zip} ${address.city}`.trim()
  return [address.displayName.trim(), street, place].filter((part) => part !== '').join(', ')
}

/**
 * Die Bereiche der Auswahl: nur Dispositionsbereiche (Entwurf 2.5, An-06). `keepId` bleibt in der
 * Liste, auch wenn der Bereich kein Dispositionsbereich ist – der feste eigene Bereich (L-12) oder ein
 * schon gewählter.
 */
export function schedulingDepartments(departments: readonly DepartmentOption[], keepId: string): DepartmentOption[] {
  return departments.filter((department) => (department.isSchedulingDepartment && !department.isDeleted) || department.id === keepId)
}
