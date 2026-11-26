import { useQuery } from '@tanstack/react-query'
import { useMemo } from 'react'
import { agencyEmployeeApi, agencyEmployeeOptionsQueryKey, type AgencyEmployeeOptionsFilter } from '../../../employee/agencyemployees/agencyEmployeeApi'
import { agencyVehicleApi, agencyVehicleOptionsQueryKey, type AgencyVehicleOptionsFilter } from '../../../employee/agencyvehicles/agencyVehicleApi'
import { employeeApi, employeeOptionsQueryKey, type EmployeeOptionsFilter } from '../../../employee/employees/employeeApi'
import { resourceFunctionApi, resourceFunctionKinds, resourceFunctionOptionsQueryKey, type ResourceFunctionOption } from '../../../employee/functions/resourceFunctionApi'
import { vehicleApi, vehicleOptionsQueryKey, type VehicleOptionsFilter } from '../../../employee/vehicles/vehicleApi'
import type { SelectOption } from '../../../quotation/offers/offerDrafts'
import { resourceKinds } from './assignmentApi'

// Namen der Ressourcen über die Auswahllisten des Moduls Mitarbeiter (Vertrag 2.1: der Auftrag liefert
// nur Ids). Auch nicht aktive Einträge, damit bestehende Zuteilungen beschriftet bleiben.

const allEmployees: EmployeeOptionsFilter = { includeInactive: true }
const allVehicles: VehicleOptionsFilter = { includeInactive: true }
const allAgencyEmployees: AgencyEmployeeOptionsFilter = { includeInactive: true }
const allAgencyVehicles: AgencyVehicleOptionsFilter = { includeInactive: true }

/** Fähigkeiten (Funktionen der Art 2), auch nicht aktive; wie «Fähigkeit/Bewilligung» (`RequirementGrid`). */
export const skillFilter = { kind: resourceFunctionKinds.skill, includeInactive: true } as const

const fiveMinutes = 5 * 60_000

export function useSkills(): ResourceFunctionOption[] {
  const query = useQuery({ queryKey: resourceFunctionOptionsQueryKey(skillFilter), queryFn: () => resourceFunctionApi.options(skillFilter), staleTime: fiveMinutes })
  return query.data ?? noSkills
}

const noSkills: ResourceFunctionOption[] = []

/** Fähigkeiten zur Wahl: aktive; eine gespeicherte inaktive bleibt beschriftet. */
export function skillOptions(skills: readonly ResourceFunctionOption[], current: string | null): SelectOption[] {
  const options = skills.filter((entry) => entry.isActive).map((entry) => ({ value: entry.id, label: entry.name }))
  if (current !== null && !options.some((option) => option.value === current)) {
    const known = skills.find((entry) => entry.id === current)
    options.push({ value: current, label: known ? `${known.name} (inaktiv)` : '…' })
  }
  return options
}

/**
 * Beschriftung einer Ressource je Art und Id. Agentur-Ressourcen lädt die Maske nur, wenn eine
 * Zuteilung sie braucht (`withAgency`).
 */
export function useResourceLabels(withAgency: boolean): (kind: number, id: string) => string {
  const employees = useQuery({ queryKey: employeeOptionsQueryKey(allEmployees), queryFn: () => employeeApi.options(allEmployees), staleTime: fiveMinutes })
  const vehicles = useQuery({ queryKey: vehicleOptionsQueryKey(allVehicles), queryFn: () => vehicleApi.options(allVehicles), staleTime: fiveMinutes })
  const agencyEmployees = useQuery({
    queryKey: agencyEmployeeOptionsQueryKey(allAgencyEmployees),
    queryFn: () => agencyEmployeeApi.options(allAgencyEmployees),
    staleTime: fiveMinutes,
    enabled: withAgency,
  })
  const agencyVehicles = useQuery({
    queryKey: agencyVehicleOptionsQueryKey(allAgencyVehicles),
    queryFn: () => agencyVehicleApi.options(allAgencyVehicles),
    staleTime: fiveMinutes,
    enabled: withAgency,
  })

  return useMemo(() => {
    const names = new Map<string, string>()
    for (const entry of employees.data ?? []) {
      names.set(`${resourceKinds.employee}:${entry.id}`, entry.isActive ? entry.displayName : `${entry.displayName} (inaktiv)`)
    }
    for (const entry of vehicles.data ?? []) {
      names.set(`${resourceKinds.vehicle}:${entry.id}`, entry.isActive ? entry.displayName : `${entry.displayName} (inaktiv)`)
    }
    for (const entry of agencyEmployees.data ?? []) {
      names.set(`${resourceKinds.agencyEmployee}:${entry.id}`, entry.agencyName === '' ? entry.name : `${entry.name} (${entry.agencyName})`)
    }
    for (const entry of agencyVehicles.data ?? []) {
      names.set(`${resourceKinds.agencyVehicle}:${entry.id}`, entry.agencyName === '' ? entry.displayName : `${entry.displayName} (${entry.agencyName})`)
    }
    const loading = employees.isFetching || vehicles.isFetching || agencyEmployees.isFetching || agencyVehicles.isFetching
    return (kind: number, id: string) => names.get(`${kind}:${id}`) ?? (loading ? '…' : '(nicht mehr vorhanden)')
  }, [employees.data, vehicles.data, agencyEmployees.data, agencyVehicles.data, employees.isFetching, vehicles.isFetching, agencyEmployees.isFetching, agencyVehicles.isFetching])
}
