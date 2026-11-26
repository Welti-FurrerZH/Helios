import { useQuery } from '@tanstack/react-query'
import { useMemo } from 'react'
import { agencyEmployeeApi, agencyEmployeeOptionsQueryKey, type AgencyEmployeeOptionsFilter } from '../../../employee/agencyemployees/agencyEmployeeApi'
import { agencyVehicleApi, agencyVehicleOptionsQueryKey, type AgencyVehicleOptionsFilter } from '../../../employee/agencyvehicles/agencyVehicleApi'
import { employeeApi, employeeOptionsQueryKey, type EmployeeOptionsFilter } from '../../../employee/employees/employeeApi'
import {
  resourceFunctionApi,
  resourceFunctionKinds,
  type ResourceFunctionOption,
  resourceFunctionOptionsQueryKey,
  type ResourceFunctionOptionsFilter,
} from '../../../employee/functions/resourceFunctionApi'
import { vehicleApi, vehicleOptionsQueryKey, type VehicleOptionsFilter } from '../../../employee/vehicles/vehicleApi'
import { feedbackResourceKinds } from '../feedbackApi'

// Ressourcen und Funktionen des Reiters «Arbeitszeiten» über die Auswahllisten des Moduls Mitarbeiter
// (Entwurf Rückmeldung 6.2: der Auftrag liefert nur Ids). Geladen werden auch nicht aktive Einträge,
// damit gespeicherte Zeilen beschriftet bleiben; zur Wahl stehen in neuen Zeilen nur aktive.
// Original: Mitarbeiter samt Agenturmitarbeitern, Fahrzeuge, Funktionen der Art 1 (Mitarbeiter) und
// der Art 4 (Fahrzeuge), PostOrder.resolved.xml:19-62, :296, :299.

/** Eintrag der Auswahl «Mitarbeiter» bzw. «Fahrzeug». */
export interface ResourceChoice {
  /** Wert im Auswahlfeld: Art und Id («1:…»). */
  value: string
  kind: number
  id: string
  label: string
  isActive: boolean
  /** Überschrift der Gruppe im Auswahlfeld. */
  group: string
  /** Funktion der Ressource, falls sie genau eine trägt (Fahrzeugtyp, Funktion des Agenturmitarbeiters). */
  functionId: string | null
}

export interface FeedbackResources {
  persons: ResourceChoice[]
  vehicles: ResourceChoice[]
  /** Funktionen der Art 1 (Mitarbeiter). */
  personFunctions: ResourceFunctionOption[]
  /** Funktionen der Art 4 (Fahrzeugtyp). */
  vehicleFunctions: ResourceFunctionOption[]
  /** Beschriftung einer Ressource je Art und Id. */
  label: (kind: number, id: string) => string
  /** Eine der Listen konnte nicht geladen werden. */
  failed: boolean
}

const allEmployees: EmployeeOptionsFilter = { includeInactive: true }
const allVehicles: VehicleOptionsFilter = { includeInactive: true }
const allAgencyEmployees: AgencyEmployeeOptionsFilter = { includeInactive: true }
const allAgencyVehicles: AgencyVehicleOptionsFilter = { includeInactive: true }
const personFunctionFilter: ResourceFunctionOptionsFilter = { kind: resourceFunctionKinds.function, includeInactive: true }
const vehicleFunctionFilter: ResourceFunctionOptionsFilter = { kind: resourceFunctionKinds.vehicleType, includeInactive: true }

const fiveMinutes = 5 * 60_000
const noFunctions: ResourceFunctionOption[] = []

/** Wert eines Eintrags im Auswahlfeld. */
export const choiceValue = (kind: number, id: string): string => (id === '' ? '' : `${kind}:${id}`)

const byLabel = (a: ResourceChoice, b: ResourceChoice) => a.label.localeCompare(b.label, 'de-CH', { numeric: true })

export function useFeedbackResources(): FeedbackResources {
  const employees = useQuery({ queryKey: employeeOptionsQueryKey(allEmployees), queryFn: () => employeeApi.options(allEmployees), staleTime: fiveMinutes })
  const vehicles = useQuery({ queryKey: vehicleOptionsQueryKey(allVehicles), queryFn: () => vehicleApi.options(allVehicles), staleTime: fiveMinutes })
  const agencyEmployees = useQuery({
    queryKey: agencyEmployeeOptionsQueryKey(allAgencyEmployees),
    queryFn: () => agencyEmployeeApi.options(allAgencyEmployees),
    staleTime: fiveMinutes,
  })
  const agencyVehicles = useQuery({
    queryKey: agencyVehicleOptionsQueryKey(allAgencyVehicles),
    queryFn: () => agencyVehicleApi.options(allAgencyVehicles),
    staleTime: fiveMinutes,
  })
  const personFunctions = useQuery({
    queryKey: resourceFunctionOptionsQueryKey(personFunctionFilter),
    queryFn: () => resourceFunctionApi.options(personFunctionFilter),
    staleTime: fiveMinutes,
  })
  const vehicleFunctions = useQuery({
    queryKey: resourceFunctionOptionsQueryKey(vehicleFunctionFilter),
    queryFn: () => resourceFunctionApi.options(vehicleFunctionFilter),
    staleTime: fiveMinutes,
  })

  const loading = employees.isLoading || vehicles.isLoading || agencyEmployees.isLoading || agencyVehicles.isLoading
  const failed = employees.isError || vehicles.isError || agencyEmployees.isError || agencyVehicles.isError || personFunctions.isError || vehicleFunctions.isError

  return useMemo(() => {
    const persons: ResourceChoice[] = [
      ...(employees.data ?? [])
        .map((entry): ResourceChoice => {
          const kind = feedbackResourceKinds.employee
          return { value: choiceValue(kind, entry.id), kind, id: entry.id, label: entry.displayName, isActive: entry.isActive, group: 'Mitarbeiter', functionId: null }
        })
        .sort(byLabel),
      ...(agencyEmployees.data ?? [])
        .map((entry): ResourceChoice => {
          const kind = feedbackResourceKinds.agencyEmployee
          const label = entry.agencyName === '' ? entry.name : `${entry.name} (${entry.agencyName})`
          return { value: choiceValue(kind, entry.id), kind, id: entry.id, label, isActive: entry.isActive, group: 'Agenturmitarbeiter', functionId: entry.functionId }
        })
        .sort(byLabel),
    ]
    const vehicleChoices: ResourceChoice[] = [
      ...(vehicles.data ?? [])
        .map((entry): ResourceChoice => {
          const kind = feedbackResourceKinds.vehicle
          return { value: choiceValue(kind, entry.id), kind, id: entry.id, label: entry.displayName, isActive: entry.isActive, group: 'Fahrzeuge', functionId: entry.functionId }
        })
        .sort(byLabel),
      ...(agencyVehicles.data ?? [])
        .map((entry): ResourceChoice => {
          const kind = feedbackResourceKinds.agencyVehicle
          const label = entry.agencyName === '' ? entry.displayName : `${entry.displayName} (${entry.agencyName})`
          return { value: choiceValue(kind, entry.id), kind, id: entry.id, label, isActive: entry.isActive, group: 'Agenturfahrzeuge', functionId: entry.functionId }
        })
        .sort(byLabel),
    ]
    const names = new Map([...persons, ...vehicleChoices].map((choice) => [choice.value, choice.isActive ? choice.label : `${choice.label} (inaktiv)`]))
    return {
      persons,
      vehicles: vehicleChoices,
      personFunctions: personFunctions.data ?? noFunctions,
      vehicleFunctions: vehicleFunctions.data ?? noFunctions,
      label: (kind: number, id: string) => (id === '' ? '(ohne Ressource)' : (names.get(choiceValue(kind, id)) ?? (loading ? '…' : '(nicht mehr vorhanden)'))),
      failed,
    }
  }, [employees.data, vehicles.data, agencyEmployees.data, agencyVehicles.data, personFunctions.data, vehicleFunctions.data, loading, failed])
}
