import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Bar,
  CellButton,
  Checkbox,
  Field,
  Fieldset,
  FormGrid,
  Label,
  ListMessage,
  MainPane,
  NumberInput,
  Screen,
  ScreenTitle,
  ScrollArea,
  SearchInput,
  Section,
  Select,
  SidePane,
  Split,
  TabBar,
  TabButton,
  Table,
  TableHead,
  Td,
  Textarea,
  TextInput,
  Th,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  ToolbarStatus,
  Tr,
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import { type DepartmentOption, departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { type TypeValueItem, typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import { type EmployeeOption, employeeApi, employeeOptionsQueryKey } from '../employees/employeeApi'
import { type ResourceFunctionOption, resourceFunctionApi, resourceFunctionOptionsQueryKey } from '../functions/resourceFunctionApi'
import {
  type Vehicle,
  type VehicleData,
  vehicleApi,
  vehicleFunctionRules,
  vehicleLimits,
  vehicleOptionsQueryPrefix,
  vehiclesQueryKey,
  vehicleTrailerRules,
  vehicleTypeGroups,
} from './vehicleApi'
import { VehicleLeavesPanel } from './VehicleLeavesPanel'

// Maske «Fahrzeug» (Stammdaten › Ressource; Original: Context «Vehicle»).
// Links die Liste aller Fahrzeuge, rechts das Formular des gewählten Fahrzeugs in Registerkarten:
// «Allgemein» (Fahrzeug und Führerscheine), «Technische Daten», «Bemerkungen» und «Verfügbarkeit»
// (Ausfälle). Bereich, Fahrzeugtyp, Fahrer und die Werte der Typenverwaltung (Typen 1031, 1132, 1155)
// kommen aus den Auswahllisten der anderen Masken; gespeichert wird ihre Id bzw. Nummer.
// Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S); Ausfälle speichert ihre Registerkarte selbst.
// Aktiv: wie im Original nur für Administratoren änderbar; für alle anderen ist das Feld gesperrt,
// ein neues Fahrzeug legen sie aktiv an.

/** Berechtigung, die das Kennzeichen «Administrator» verleiht (wie in der Systemverwaltung). */
const administratorPermission = 'system.administrator'

type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'vehicle'; id: string }

/** Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'vehicle'; record: Vehicle }

type Tab = 'general' | 'specs' | 'remarks' | 'leaves'

// ---- Felder des Formulars -------------------------------------------------------------------

/** Texte: einzeilig, ausser den Bemerkungen. */
const textKeys = [
  'identityNumber',
  'description',
  'vehicleSetup',
  'insurance',
  'licensePlate',
  'remarks',
  'seats',
  'emissionStandard',
  'suspension',
  'payload',
  'trailerLoad',
  'liftingPlatform',
  'airCoupling',
  'specialEquipment',
  'compatibleTrailer',
  'chassisHeight',
  'tyreFrontWinter',
  'tyreFrontSummer',
  'tyreRearWinter',
  'tyreRearSummer',
] as const

/** Masse: Dezimalzahlen mit höchstens zwei Nachkommastellen, leer heisst «nicht erfasst». */
const decimalKeys = [
  'mileage',
  'horsePower',
  'tareWeight',
  'totalWeight',
  'trainWeight',
  'externalLength',
  'externalWidth',
  'externalHeight',
  'internalLength',
  'internalWidth',
  'internalHeight',
  'volume',
  'hatchbackHeight',
  'liftingPlateLength',
] as const

const countKeys = ['palletCount', 'containerCount'] as const
const dateKeys = ['purchaseDate', 'inspectionDate'] as const
const flagKeys = ['isActive', 'hasTrailerPowerOutlet', 'hasMotorwaySticker'] as const

type TextKey = (typeof textKeys)[number]
type DecimalKey = (typeof decimalKeys)[number]
type CountKey = (typeof countKeys)[number]
type DateKey = (typeof dateKeys)[number]
type FlagKey = (typeof flagKeys)[number]

/** Auswahlfelder: Id bzw. Nummer als Text, leer ohne Auswahl. */
type SelectKey = 'departmentId' | 'functionId' | 'driverEmployeeId' | 'deputyDriverEmployeeId' | 'defaultTrailerId' | 'trailerCouplingType'

/** Eingaben des Formulars. Zahlen, Daten und Auswahlfelder stehen als Text, wie die Eingabefelder sie führen. */
type Draft = Record<TextKey | DecimalKey | CountKey | DateKey | SelectKey | 'vehicleNumber', string> &
  Record<FlagKey, boolean> & { licenseTypes: number[] }

type DraftKey = keyof Draft

const labels: Record<TextKey | DecimalKey | CountKey | DateKey | 'vehicleNumber', string> = {
  vehicleNumber: 'Fahrzeugnr.',
  identityNumber: 'Stamm-Nr.',
  description: 'Bezeichnung',
  vehicleSetup: 'Art und Aufbau',
  insurance: 'Versicherung',
  licensePlate: 'Nummernschild',
  remarks: 'Bemerkungen',
  mileage: 'Kilometerstand',
  purchaseDate: 'Datum (Jahrgang)',
  inspectionDate: 'Datum (tech. Überprüfung)',
  seats: 'Sitzplätze / Liegen',
  horsePower: 'Motorisierung PS / kW',
  emissionStandard: 'Abgasnorm',
  suspension: 'Federung',
  tareWeight: 'Leergewicht (kg)',
  payload: 'Nutz- / Sattellast (kg)',
  totalWeight: 'Gesamtgewicht (kg)',
  trailerLoad: 'Anhängerlast (kg)',
  trainWeight: 'Gewicht des Zuges (kg)',
  externalLength: 'Länge aussen (m)',
  externalWidth: 'Breite aussen (m)',
  externalHeight: 'Höhe aussen (m)',
  internalLength: 'Länge innen (m)',
  internalWidth: 'Breite innen (m)',
  internalHeight: 'Höhe innen (m)',
  volume: 'Volumen (m³)',
  hatchbackHeight: 'Heckklappenhöhe (m)',
  liftingPlatform: 'Hebebühne Traglast (kg)',
  liftingPlateLength: 'Hebebühnenblatt (m)',
  airCoupling: 'Luftkupplung',
  specialEquipment: 'Spezialausrüstung',
  compatibleTrailer: 'Dazugehöriger Anhänger',
  chassisHeight: 'Chassishöhe (m)',
  palletCount: 'Anzahl Paletten',
  containerCount: 'Anzahl Container',
  tyreFrontWinter: 'Vorderräder Winter',
  tyreFrontSummer: 'Vorderräder Sommer',
  tyreRearWinter: 'Hinterräder Winter',
  tyreRearSummer: 'Hinterräder Sommer',
}

/** Grösste Länge eines Texts; ohne Eintrag gilt `vehicleLimits.text`. */
const textLimits: Partial<Record<TextKey, number>> = {
  identityNumber: vehicleLimits.identityNumber,
  description: vehicleLimits.description,
  insurance: vehicleLimits.insurance,
  licensePlate: vehicleLimits.licensePlate,
  remarks: vehicleLimits.remarks,
}

/** Felder der Registerkarte «Allgemein»; «Bemerkungen» hat eine eigene, alle übrigen stehen in «Technische Daten». */
const generalKeys: readonly string[] = [
  'vehicleNumber',
  'identityNumber',
  'description',
  'vehicleSetup',
  'insurance',
  'licensePlate',
  'mileage',
  'purchaseDate',
  'inspectionDate',
  'departmentId',
  'functionId',
  'driverEmployeeId',
  'deputyDriverEmployeeId',
  'defaultTrailerId',
]

const tabOf = (key: string): Tab => (key === 'remarks' ? 'remarks' : generalKeys.includes(key) ? 'general' : 'specs')

/** Feldname der API zu einem Feld des Formulars, z. B. «Description». */
const propertyOf = (key: string): string => key.charAt(0).toUpperCase() + key.slice(1)

/** Feld des Formulars zu einem Feldnamen der API. */
const keyOfProperty = (property: string): string => property.charAt(0).toLowerCase() + property.slice(1)

const inputId = (key: string): string => `veh-${key}`

const emptyData = (): VehicleData => ({
  vehicleNumber: 0,
  identityNumber: '',
  description: '',
  vehicleSetup: '',
  isActive: true,
  departmentId: null,
  functionId: null,
  driverEmployeeId: null,
  deputyDriverEmployeeId: null,
  defaultTrailerId: null,
  insurance: '',
  licensePlate: '',
  mileage: null,
  purchaseDate: null,
  inspectionDate: null,
  remarks: '',
  licenseTypes: [],
  seats: '',
  horsePower: null,
  emissionStandard: '',
  suspension: '',
  tareWeight: null,
  payload: '',
  totalWeight: null,
  trailerLoad: '',
  trainWeight: null,
  externalLength: null,
  externalWidth: null,
  externalHeight: null,
  internalLength: null,
  internalWidth: null,
  internalHeight: null,
  volume: null,
  hatchbackHeight: null,
  liftingPlatform: '',
  liftingPlateLength: null,
  trailerCouplingType: null,
  airCoupling: '',
  hasTrailerPowerOutlet: false,
  specialEquipment: '',
  compatibleTrailer: '',
  chassisHeight: '',
  hasMotorwaySticker: false,
  palletCount: null,
  containerCount: null,
  tyreFrontWinter: '',
  tyreFrontSummer: '',
  tyreRearWinter: '',
  tyreRearSummer: '',
})

const numberText = (value: number | null): string => (value === null ? '' : String(value))

function draftOf(data: VehicleData, isNew: boolean): Draft {
  const draft = {
    // Eine neue Zeile beginnt ohne Nummer; 0 heisst bei einem gespeicherten Fahrzeug «keine Nummer».
    vehicleNumber: isNew ? '' : String(data.vehicleNumber),
    departmentId: data.departmentId ?? '',
    functionId: data.functionId ?? '',
    driverEmployeeId: data.driverEmployeeId ?? '',
    deputyDriverEmployeeId: data.deputyDriverEmployeeId ?? '',
    defaultTrailerId: data.defaultTrailerId ?? '',
    trailerCouplingType: numberText(data.trailerCouplingType),
    licenseTypes: [...data.licenseTypes].sort((a, b) => a - b),
  } as Draft
  for (const key of textKeys) {
    draft[key] = data[key]
  }
  for (const key of decimalKeys) {
    draft[key] = numberText(data[key])
  }
  for (const key of countKeys) {
    draft[key] = numberText(data[key])
  }
  for (const key of dateKeys) {
    draft[key] = data[key] ?? ''
  }
  for (const key of flagKeys) {
    draft[key] = data[key]
  }
  return draft
}

const wholeNumber = /^\d{1,9}$/
const decimalNumber = /^\d{1,8}([.,]\d{1,2})?$/

/** Entfernt Tausendertrennzeichen und Leerraum, wie sie beim Abschreiben einer Zahl entstehen. */
const compact = (text: string): string => text.replace(/['’\s]/g, '')

/** Liest ein Mass; `undefined`, wenn die Eingabe keine gültige Zahl ist. */
function parseDecimal(text: string): number | null | undefined {
  const value = compact(text)
  if (value === '') {
    return null
  }
  return decimalNumber.test(value) ? Number(value.replace(',', '.')) : undefined
}

/** Liest eine ganze Zahl; `undefined`, wenn die Eingabe keine ist. */
function parseWhole(text: string): number | null | undefined {
  const value = compact(text)
  if (value === '') {
    return null
  }
  return wholeNumber.test(value) ? Number(value) : undefined
}

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API (z. B. «Description»). */
type FieldErrors = Partial<Record<string, string>>

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Die Bezeichnung ist Pflicht,
 * Zahlen sind Zahlen. Eindeutige Nummer, Fahrzeugtyp und Anhänger prüft die API.
 */
function checkDraft(draft: Draft): FieldErrors {
  const errors: FieldErrors = {}
  if (parseWhole(draft.vehicleNumber) === undefined) {
    errors.VehicleNumber = 'Bitte eine ganze Zahl ab 0 eingeben oder das Feld leer lassen.'
  }
  if (draft.description.trim() === '') {
    errors.Description = 'Bitte eine Bezeichnung eingeben.'
  }
  for (const key of decimalKeys) {
    if (parseDecimal(draft[key]) === undefined) {
      errors[propertyOf(key)] = 'Bitte eine Zahl ab 0 mit höchstens zwei Nachkommastellen eingeben.'
    }
  }
  for (const key of countKeys) {
    const value = parseWhole(draft[key])
    if (value === undefined || (value !== null && value > vehicleLimits.countMax)) {
      errors[propertyOf(key)] = `Bitte eine ganze Zahl von 0 bis ${vehicleLimits.countMax} eingeben.`
    }
  }
  return errors
}

/**
 * Die geprüften Eingaben in der Form, die die API erwartet. Angaben, die das Formular nicht zeigt,
 * kämen unverändert aus dem gelesenen Stand.
 */
function inputOf(draft: Draft, base: VehicleData): VehicleData {
  const data: VehicleData = {
    ...base,
    vehicleNumber: parseWhole(draft.vehicleNumber) ?? 0,
    departmentId: draft.departmentId === '' ? null : draft.departmentId,
    functionId: draft.functionId === '' ? null : draft.functionId,
    driverEmployeeId: draft.driverEmployeeId === '' ? null : draft.driverEmployeeId,
    deputyDriverEmployeeId: draft.deputyDriverEmployeeId === '' ? null : draft.deputyDriverEmployeeId,
    defaultTrailerId: draft.defaultTrailerId === '' ? null : draft.defaultTrailerId,
    trailerCouplingType: draft.trailerCouplingType === '' ? null : Number(draft.trailerCouplingType),
    licenseTypes: draft.licenseTypes,
  }
  for (const key of textKeys) {
    data[key] = draft[key].trim()
  }
  for (const key of decimalKeys) {
    data[key] = parseDecimal(draft[key]) ?? null
  }
  for (const key of countKeys) {
    data[key] = parseWhole(draft[key]) ?? null
  }
  for (const key of dateKeys) {
    data[key] = draft[key] === '' ? null : draft[key]
  }
  for (const key of flagKeys) {
    data[key] = draft[key]
  }
  return data
}

/** Stand des Formulars: worauf er beruht und was der Benutzer daraus gemacht hat. */
interface Editing {
  /** Auswahl, zu der das Formular gehört (`keyOf`). */
  key: string
  /** Versionsmarke des Datensatzes, aus dem das Formular gefüllt wurde; 0 ohne Datensatz. */
  version: number
  /** Gelesener Stand, aus dem das Formular gefüllt wurde. */
  base: VehicleData
  /** Inhalt beim Füllen; weicht `draft` davon ab, gibt es nicht gespeicherte Änderungen. */
  original: Draft
  draft: Draft
}

function resolve(selection: Selection, vehicles: readonly Vehicle[]): Selected {
  if (selection.kind !== 'vehicle') {
    return selection
  }
  const record = vehicles.find((entry) => entry.id === selection.id)
  return record ? { kind: 'vehicle', record } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'vehicle' ? `vehicle:${selected.record.id}` : selected.kind)

const versionOf = (selected: Selected): number => (selected.kind === 'vehicle' ? selected.record.version : 0)

function startEditing(selected: Selected): Editing {
  const base = selected.kind === 'vehicle' ? selected.record.data : emptyData()
  const draft = draftOf(base, selected.kind !== 'vehicle')
  return { key: keyOf(selected), version: versionOf(selected), base, original: draft, draft }
}

/** Beide Stände entstehen aus `draftOf` und tragen ihre Felder in derselben Reihenfolge. */
const hasChanges = (editing: Editing): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/** Reihenfolge der Liste wie in der API: nach Fahrzeugnummer, dann Bezeichnung. */
const inDisplayOrder = (a: Vehicle, b: Vehicle): number =>
  a.data.vehicleNumber - b.data.vehicleNumber ||
  a.data.description.localeCompare(b.data.description, 'de-CH', { sensitivity: 'accent' }) ||
  a.id.localeCompare(b.id)

interface SelectOption {
  value: string
  label: string
}

/**
 * Einträge eines Auswahlfelds aus der Typenverwaltung: die nicht gelöschten Werte und zusätzlich der
 * gerade gespeicherte, auch wenn er gelöscht oder (noch) nicht geladen ist.
 */
function typeOptions(values: readonly TypeValueItem[], current: string): SelectOption[] {
  const options = values.filter((value) => !value.isDeleted).map((value) => ({ value: String(value.number), label: value.name }))
  if (current !== '' && !options.some((option) => option.value === current)) {
    const known = values.find((value) => String(value.number) === current)
    options.push({ value: current, label: known ? `${known.name} (gelöscht)` : `Nr. ${current}` })
  }
  return options
}

interface SaveJob {
  /** Das Fahrzeug, das geändert wird; `null` für ein neues. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  data: VehicleData
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const noVehicles: Vehicle[] = []
const noTypeValues: TypeValueItem[] = []
const noFunctions: ResourceFunctionOption[] = []
const noDepartments: DepartmentOption[] = []
const noEmployees: EmployeeOption[] = []
const noFieldErrors: FieldErrors = {}

const typeLookup = { order: 'Number', includeDeleted: true } as const
const functionFilter = { target: 'Vehicle', includeInactive: true } as const
// Auch nicht aktive Mitarbeiter, damit ein gespeicherter Fahrer beschriftet bleibt.
const employeeFilter = { includeInactive: true } as const
const departmentParams = { includeDeleted: true } as const
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', departmentParams] as const

const functionRules: readonly string[] = vehicleFunctionRules
const trailerRules: readonly string[] = vehicleTrailerRules

const nameOfVehicle = (record: Vehicle): string => record.displayName || '(ohne Bezeichnung)'

export function VehiclesPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('employee.vehicles.edit')
  const canRemove = hasPermission('employee.vehicles.delete')
  // «Aktiv» schaltet wie im Original nur ein Administrator; die API lehnt es von anderen ab.
  const isAdministrator = hasPermission(administratorPermission)

  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({ queryKey: vehiclesQueryKey, queryFn: vehicleApi.list })
  const vehicles = data ?? noVehicles

  // Auswahllisten der anderen Masken. Gelöschte und nicht aktive Einträge werden mitgelesen, damit
  // ein gespeicherter Verweis beschriftet bleibt.
  const licenseQuery = useQuery({
    queryKey: typeLookupQueryKey(vehicleTypeGroups.driverLicense, typeLookup),
    queryFn: () => typesApi.lookup(vehicleTypeGroups.driverLicense, typeLookup),
  })
  const couplingQuery = useQuery({
    queryKey: typeLookupQueryKey(vehicleTypeGroups.trailerCoupling, typeLookup),
    queryFn: () => typesApi.lookup(vehicleTypeGroups.trailerCoupling, typeLookup),
  })
  const leaveTypeQuery = useQuery({
    queryKey: typeLookupQueryKey(vehicleTypeGroups.leave, typeLookup),
    queryFn: () => typesApi.lookup(vehicleTypeGroups.leave, typeLookup),
  })
  const functionQuery = useQuery({
    queryKey: resourceFunctionOptionsQueryKey(functionFilter),
    queryFn: () => resourceFunctionApi.options(functionFilter),
  })
  const departmentQuery = useQuery({ queryKey: departmentOptionsQueryKey, queryFn: () => departmentsApi.options(departmentParams) })
  // Fahrer und stellvertretender Fahrer: Auswahlliste der Maske «Mitarbeiter» (verlangt nur eine Anmeldung).
  const employeeQuery = useQuery({ queryKey: employeeOptionsQueryKey(employeeFilter), queryFn: () => employeeApi.options(employeeFilter) })
  const licenseTypes = licenseQuery.data ?? noTypeValues
  const couplings = couplingQuery.data ?? noTypeValues
  const leaveTypes = leaveTypeQuery.data ?? noTypeValues
  const functions = functionQuery.data ?? noFunctions
  const departments = departmentQuery.data ?? noDepartments
  const employeeOptions = employeeQuery.data ?? noEmployees
  const listsFailed =
    licenseQuery.isError ||
    couplingQuery.isError ||
    leaveTypeQuery.isError ||
    functionQuery.isError ||
    departmentQuery.isError ||
    employeeQuery.isError

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [tab, setTab] = useState<Tab>('general')
  const [filter, setFilter] = useState('')
  const [departmentFilter, setDepartmentFilter] = useState('')
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, vehicles), [selection, vehicles])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'vehicle' && selected.kind === 'none'

  // Das Formular folgt der Auswahl und dem geladenen Stand – ausser es enthält Änderungen: Die
  // überschreibt ein neu geladener Stand nie; stattdessen erscheint ein Hinweis. Das wird beim
  // Rendern selbst nachgeführt, damit Formular und Auswahl keinen Durchgang lang auseinanderfallen.
  const loadedVersion = versionOf(selected)
  let editing = storedEditing
  if (editing.key !== keyOf(selected) || (editing.version !== loadedVersion && !hasChanges(editing))) {
    editing = startEditing(selected)
    setEditing(editing)
  }
  const draft = editing.draft

  const isEditing = selected.kind !== 'none'
  const isNew = selected.kind === 'new'
  const isDirty = isEditing && (isNew || hasChanges(editing))
  /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = editing.version !== loadedVersion
  const selectedId = selected.kind === 'vehicle' ? selected.record.id : null

  const functionNames = useMemo(() => new Map(functions.map((entry) => [entry.id, entry.name])), [functions])

  // Bereich: wie im Original nur Bereiche der Einsatzplanung; ein gespeicherter Bereich bleibt wählbar.
  const departmentOptions = useMemo(() => {
    const options: SelectOption[] = departments
      .filter((entry) => entry.isSchedulingDepartment && !entry.isDeleted)
      .map((entry) => ({ value: entry.id, label: entry.name }))
    const current = draft.departmentId
    if (current !== '' && !options.some((option) => option.value === current)) {
      const known = departments.find((entry) => entry.id === current)
      options.push({ value: current, label: known ? `${known.name}${known.isDeleted ? ' (gelöscht)' : ''}` : '(nicht mehr vorhanden)' })
    }
    return options
  }, [departments, draft.departmentId])

  // Fahrzeugtyp: aktive Funktionen der Art «Fahrzeugtyp»; ein gespeicherter Typ bleibt wählbar.
  const functionOptions = useMemo(() => {
    const options: SelectOption[] = functions.filter((entry) => entry.isActive).map((entry) => ({ value: entry.id, label: entry.name }))
    const current = draft.functionId
    if (current !== '' && !options.some((option) => option.value === current)) {
      const known = functions.find((entry) => entry.id === current)
      options.push({ value: current, label: known ? `${known.name} (nicht aktiv)` : '(kein Fahrzeugtyp oder nicht mehr vorhanden)' })
    }
    return options
  }, [functions, draft.functionId])

  // Fahrer und stellvertretender Fahrer: aktive Mitarbeiter; ein gespeicherter Mitarbeiter bleibt wählbar.
  const driverOptionsFor = useCallback(
    (current: string): SelectOption[] => {
      const options: SelectOption[] = employeeOptions
        .filter((entry) => entry.isActive)
        .map((entry) => ({ value: entry.id, label: entry.displayName || '(ohne Namen)' }))
      if (current !== '' && !options.some((option) => option.value === current)) {
        const known = employeeOptions.find((entry) => entry.id === current)
        options.push({ value: current, label: known ? `${known.displayName || '(ohne Namen)'} (nicht aktiv)` : '(nicht mehr vorhanden)' })
      }
      return options
    },
    [employeeOptions],
  )
  const driverOptions = useMemo(() => driverOptionsFor(draft.driverEmployeeId), [driverOptionsFor, draft.driverEmployeeId])
  const deputyDriverOptions = useMemo(() => driverOptionsFor(draft.deputyDriverEmployeeId), [driverOptionsFor, draft.deputyDriverEmployeeId])

  // Standard-Anhänger: jedes andere Fahrzeug.
  const trailerOptions = useMemo(() => {
    const options: SelectOption[] = vehicles
      .filter((entry) => entry.id !== selectedId)
      .map((entry) => ({ value: entry.id, label: entry.data.isActive ? nameOfVehicle(entry) : `${nameOfVehicle(entry)} (nicht aktiv)` }))
    const current = draft.defaultTrailerId
    if (current !== '' && !options.some((option) => option.value === current)) {
      options.push({ value: current, label: '(nicht mehr vorhanden)' })
    }
    return options
  }, [vehicles, selectedId, draft.defaultTrailerId])

  // Führerscheine: die nicht gelöschten Kategorien und zusätzlich jede gespeicherte.
  const licenseOptions = useMemo(() => {
    const options = licenseTypes.filter((value) => !value.isDeleted).map((value) => ({ number: value.number, label: value.name }))
    for (const number of draft.licenseTypes) {
      if (!options.some((option) => option.number === number)) {
        const known = licenseTypes.find((value) => value.number === number)
        options.push({ number, label: known ? `${known.name} (gelöscht)` : `Nr. ${number}` })
      }
    }
    return options
  }, [licenseTypes, draft.licenseTypes])

  const visibleVehicles = useMemo(() => {
    const needle = filter.trim().toLocaleLowerCase('de-CH')
    return vehicles.filter((entry) => {
      if (departmentFilter !== '' && entry.data.departmentId !== departmentFilter) {
        return false
      }
      if (needle === '') {
        return true
      }
      const haystack = `${entry.data.vehicleNumber} ${entry.data.description} ${entry.data.licensePlate} ${entry.data.identityNumber}`
      return haystack.toLocaleLowerCase('de-CH').includes(needle)
    })
  }, [vehicles, filter, departmentFilter])

  /** Verwirft die Eingaben: Das Formular zeigt wieder, womit es gefüllt wurde. */
  const discardChanges = useCallback(() => setEditing((current) => ({ ...current, draft: current.original })), [])

  const select = useCallback(
    (next: Selection) => {
      if (isDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
        return
      }
      setError(null)
      setFieldErrors(noFieldErrors)
      // Auch wenn derselbe Eintrag erneut gewählt wird, sind die Eingaben damit verworfen.
      discardChanges()
      setSelection(next)
      if (next.kind === 'new') {
        // Ein neues Fahrzeug hat noch keine Ausfälle; begonnen wird bei den Stammdaten.
        setTab('general')
      }
    },
    [isDirty, discardChanges],
  )

  /** Andere Masken lesen die Fahrzeuge als Auswahlliste; nach einer Änderung sind diese Listen veraltet. */
  const invalidateOptions = () => void queryClient.invalidateQueries({ queryKey: vehicleOptionsQueryPrefix })

  const save = useMutation({
    mutationFn: ({ id, version, data: input }: SaveJob): Promise<Vehicle> =>
      id === null ? vehicleApi.create(input) : vehicleApi.update(id, version, input),
    onSuccess: (record) => {
      queryClient.setQueryData<Vehicle[]>(vehiclesQueryKey, (list = []) =>
        [...list.filter((entry) => entry.id !== record.id), record].sort(inDisplayOrder),
      )
      invalidateOptions()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'vehicle', id: record.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'vehicle', record }))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await vehicleApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<Vehicle[]>(vehiclesQueryKey, (list = []) => list.filter((entry) => entry.id !== id))
      invalidateOptions()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'vehicle' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Fahrzeug gewählt oder neu ist.
    if (!canSave) {
      return
    }
    const errors = checkDraft(editing.draft)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      const key = keyOfProperty(firstInvalid)
      setTab(tabOf(key))
      // Das Feld liegt vielleicht auf einer anderen Registerkarte und ist erst nach dem Umschalten vorhanden.
      window.setTimeout(() => document.getElementById(inputId(key))?.focus(), 0)
      return
    }
    startSave({
      id: selected.kind === 'vehicle' ? selected.record.id : null,
      version: editing.version,
      data: inputOf(editing.draft, editing.base),
    })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'vehicle' || !canDelete) {
      return
    }
    if (window.confirm(`Soll das Fahrzeug «${nameOfVehicle(selected.record)}» gelöscht werden?`)) {
      remove.mutate({ id: selected.record.id, version: editing.version })
    }
  }

  /**
   * Lädt den aktuellen Stand und verwirft die Eingaben. Die Eingaben werden zuerst verworfen; ein
   * Formular ohne Änderungen übernimmt den neu geladenen Stand von selbst (siehe oben).
   */
  const reload = () => {
    setError(null)
    setFieldErrors(noFieldErrors)
    discardChanges()
    if (selection.kind === 'new') {
      // Ein neues, noch nicht gespeichertes Fahrzeug besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetch()
    void licenseQuery.refetch()
    void couplingQuery.refetch()
    void leaveTypeQuery.refetch()
    void functionQuery.refetch()
    void departmentQuery.refetch()
    void employeeQuery.refetch()
  }

  const onRefresh = () => {
    if (isDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
      return
    }
    reload()
  }

  // Ctrl+S speichert wie im Original – nur in der sichtbaren Maske, nicht in ausgeblendeten Registerkarten.
  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
        event.preventDefault()
        onSave()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active, onSave])

  // Dem Rahmen melden, ob es nicht gespeicherte Änderungen gibt: Er fragt damit vor dem
  // Schliessen der Registerkarte und vor dem Abmelden nach.
  useEffect(() => {
    onDirtyChange?.(isDirty)
  }, [isDirty, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])

  // Das Original speichert beim Schliessen der Maske (Aktion «Closing»). Hier fragt der Rahmen
  // nach; beim Verlassen oder Schliessen der Seite übernimmt das die Rückfrage des Browsers.
  useEffect(() => {
    if (!isDirty) {
      return
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [isDirty])

  const set = <K extends DraftKey>(key: K, value: Draft[K]) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, [key]: value } }))
    // Die eigene Meldung zu diesem Feld gilt für die alte Eingabe.
    const property = propertyOf(key)
    if (fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }

  const toggleLicense = (number: number, checked: boolean) => {
    const next = checked ? [...draft.licenseTypes.filter((entry) => entry !== number), number] : draft.licenseTypes.filter((entry) => entry !== number)
    set(
      'licenseTypes',
      next.sort((a, b) => a - b),
    )
  }

  const fieldError = (key: string): string | undefined => fieldErrors[propertyOf(key)] ?? error?.messageFor(propertyOf(key))
  const ruleError = (rules: readonly string[]): string | undefined =>
    error?.details.find((detail) => detail.rule !== undefined && rules.includes(detail.rule))?.message
  // Die API lehnt Fahrzeugtyp und Anhänger mit einer Geschäftsregel ab; die Meldung gehört zum Feld.
  const functionError = fieldError('functionId') ?? ruleError(functionRules)
  const trailerError = fieldError('defaultTrailerId') ?? ruleError(trailerRules)

  const title =
    selected.kind === 'new' ? 'Neues Fahrzeug'
    : selected.kind === 'vehicle' ? nameOfVehicle(selected.record)
    : 'Kein Fahrzeug gewählt'

  // ---- Bausteine des Formulars ----------------------------------------------------------------

  const textField = (key: TextKey) => (
    <>
      <Label htmlFor={inputId(key)}>{labels[key]}</Label>
      <Field error={fieldError(key)}>
        <TextInput
          id={inputId(key)}
          maxLength={textLimits[key] ?? vehicleLimits.text}
          aria-invalid={fieldError(key) !== undefined}
          value={draft[key]}
          onChange={(event) => set(key, event.target.value)}
        />
      </Field>
    </>
  )

  const numberField = (key: DecimalKey | CountKey | 'vehicleNumber') => (
    <>
      <Label htmlFor={inputId(key)}>{labels[key]}</Label>
      <Field error={fieldError(key)}>
        <NumberInput
          id={inputId(key)}
          className="max-w-40"
          inputMode="decimal"
          maxLength={14}
          aria-invalid={fieldError(key) !== undefined}
          value={draft[key]}
          onChange={(event) => set(key, event.target.value)}
        />
      </Field>
    </>
  )

  const dateField = (key: DateKey) => (
    <>
      <Label htmlFor={inputId(key)}>{labels[key]}</Label>
      <Field error={fieldError(key)}>
        <TextInput
          id={inputId(key)}
          type="date"
          className="max-w-44"
          aria-invalid={fieldError(key) !== undefined}
          value={draft[key]}
          onChange={(event) => set(key, event.target.value)}
        />
      </Field>
    </>
  )

  const selectField = (key: SelectKey, label: string, options: readonly SelectOption[], problem: string | undefined) => (
    <>
      <Label htmlFor={inputId(key)}>{label}</Label>
      <Field error={problem}>
        <Select id={inputId(key)} aria-invalid={problem !== undefined} value={draft[key]} onChange={(event) => set(key, event.target.value)}>
          <option value="">(keine Auswahl)</option>
          {options.map((option) => (
            <option key={option.value} value={option.value}>
              {option.label}
            </option>
          ))}
        </Select>
      </Field>
    </>
  )

  /** `administratorOnly`: Das Feld schaltet nur ein Administrator; für alle anderen ist es gesperrt. */
  const flagField = (key: FlagKey, label: string, administratorOnly = false) => {
    const locked = administratorOnly && !isAdministrator
    return (
      <>
        <span />
        <Checkbox
          fieldHeight
          title={locked ? `«${label}» schaltet nur ein Administrator.` : undefined}
          checked={draft[key]}
          disabled={locked}
          onChange={(checked) => set(key, checked)}
        >
          {label}
          {locked && canEdit && <span className="text-xs text-ink-subtle">(nur Administrator)</span>}
        </Checkbox>
      </>
    )
  }

  // Raster der Formulare: Beschriftung und Feld, auf breitem Fenster zweimal nebeneinander.
  const gridClass = 'max-w-6xl lg:grid-cols-[auto_1fr_auto_1fr]'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Fahrzeug</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => select({ kind: 'new' })} disabled={busy || !canEdit}>
          Neu
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="save" onClick={onSave} disabled={!canSave} primary title="Speichern (Ctrl+S)">
          {save.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarButton icon="trash" danger onClick={onDelete} disabled={!canDelete}>
          {remove.isPending ? 'Löscht …' : 'Löschen'}
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || isFetching}>
          {isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      {(error ?? loadError) && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(error ?? (loadError as Error)).message}</p>
          {error && error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {error?.isConflict && !outdated && selected.kind === 'vehicle' && (
            <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>
          )}
        </Banner>
      )}

      {listsFailed && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Nicht alle Auswahllisten (Bereich, Fahrzeugtyp, Fahrer, Typen) konnten geladen werden.</p>
          <p className="text-xs">Gespeicherte Werte erscheinen mit ihrer Nummer oder ohne Namen. «Aktualisieren» lädt sie erneut.</p>
        </Banner>
      )}

      {outdated && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Der Datensatz wurde inzwischen geändert.</p>
          <p className="text-xs">Die eigenen Eingaben beruhen auf dem früheren Stand und sind nicht überschrieben worden.</p>
          <BannerAction onClick={reload} disabled={busy}>
            Aktuellen Stand laden (Eingaben verwerfen)
          </BannerAction>
        </Banner>
      )}

      {recordGone && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => setSelection({ kind: 'none' })}>Schliessen</BannerAction>}>
          <p className="font-medium">Der gewählte Datensatz ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      <Split>
        {/* Liste */}
        <SidePane className="w-[30rem]">
          <Bar>
            <SearchInput
              type="text"
              placeholder="Suchen (Nummer, Bezeichnung, Schild)"
              aria-label="Fahrzeuge suchen"
              value={filter}
              onChange={(event) => setFilter(event.target.value)}
            />
            <Select className="max-w-44" aria-label="Nach Bereich filtern" value={departmentFilter} onChange={(event) => setDepartmentFilter(event.target.value)}>
              <option value="">Alle Bereiche</option>
              {departments
                .filter((entry) => !entry.isDeleted)
                .map((entry) => (
                  <option key={entry.id} value={entry.id}>
                    {entry.name}
                  </option>
                ))}
            </Select>
          </Bar>
          <ScrollArea>
            <Table singleLine>
              <TableHead>
                <tr>
                  <Th className="w-14" numeric>
                    Nr.
                  </Th>
                  <Th>Bezeichnung</Th>
                  <Th className="w-30">Nummernschild</Th>
                  <Th className="w-28">Fahrzeugtyp</Th>
                  <Th className="w-16">Aktiv</Th>
                </tr>
              </TableHead>
              <tbody>
                {visibleVehicles.map((record) => {
                  const isSelected = selected.kind === 'vehicle' && selected.record.id === record.id
                  return (
                    <Tr key={record.id} selected={isSelected} muted={!record.data.isActive}>
                      <Td numeric>{record.data.vehicleNumber}</Td>
                      <Td flush>
                        {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                        <CellButton selected={isSelected} onClick={() => select({ kind: 'vehicle', id: record.id })}>
                          {record.data.description || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}
                        </CellButton>
                      </Td>
                      <Td>{record.data.licensePlate}</Td>
                      <Td>{record.data.functionId === null ? '' : (functionNames.get(record.data.functionId) ?? '')}</Td>
                      <Td>{record.data.isActive ? 'Ja' : 'Nein'}</Td>
                    </Tr>
                  )
                })}
              </tbody>
            </Table>
            {isLoading && <ListMessage loading>Lädt …</ListMessage>}
            {!isLoading && !loadError && vehicles.length === 0 && <ListMessage>Noch kein Fahrzeug erfasst.</ListMessage>}
            {vehicles.length > 0 && visibleVehicles.length === 0 && <ListMessage>Kein Fahrzeug entspricht dem Filter.</ListMessage>}
          </ScrollArea>
        </SidePane>

        {/* Formular */}
        <MainPane>
          <TabBar title={title}>
            <TabButton current={tab} tab="general" onSelect={setTab}>
              Allgemein
            </TabButton>
            <TabButton current={tab} tab="specs" onSelect={setTab}>
              Technische Daten
            </TabButton>
            <TabButton current={tab} tab="remarks" onSelect={setTab}>
              Bemerkungen
            </TabButton>
            <TabButton current={tab} tab="leaves" onSelect={setTab}>
              Verfügbarkeit
            </TabButton>
          </TabBar>

          <ScrollArea className="px-4 py-3">
            {tab === 'leaves' ? (
              selected.kind === 'vehicle' ? (
                <VehicleLeavesPanel key={selected.record.id} vehicleId={selected.record.id} canEdit={canEdit} leaveTypes={leaveTypes} />
              ) : (
                <p className="text-sm text-ink-subtle">
                  {isNew ? 'Ausfälle lassen sich erfassen, sobald das Fahrzeug gespeichert ist.' : 'Kein Fahrzeug gewählt.'}
                </p>
              )
            ) : (
              <form
                onSubmit={(event) => {
                  event.preventDefault()
                  onSave()
                }}
              >
                <Fieldset disabled={!isEditing || busy || !canEdit}>
                  {tab === 'general' && (
                    <>
                      <FormGrid className={gridClass}>
                        {selectField('departmentId', 'Bereich', departmentOptions, fieldError('departmentId'))}
                        {selectField('functionId', 'Fahrzeugtyp', functionOptions, functionError)}
                        {numberField('vehicleNumber')}
                        {flagField('isActive', 'Aktiv', true)}
                        {textField('identityNumber')}
                        {textField('licensePlate')}
                        {textField('description')}
                        {textField('vehicleSetup')}
                        {selectField('driverEmployeeId', 'Fahrer', driverOptions, fieldError('driverEmployeeId'))}
                        {selectField('deputyDriverEmployeeId', 'Stlv. Fahrer', deputyDriverOptions, fieldError('deputyDriverEmployeeId'))}
                        {selectField('defaultTrailerId', 'Standard Anhänger', trailerOptions, trailerError)}
                        {textField('insurance')}
                        {numberField('mileage')}
                        <span className="hidden lg:block" />
                        <span className="hidden lg:block" />
                        {dateField('purchaseDate')}
                        {dateField('inspectionDate')}
                      </FormGrid>
                      <Section title="Führerschein" hint="Kategorien, die der Fahrer für dieses Fahrzeug braucht." className="mt-4 max-w-6xl">
                        <div className="flex flex-wrap gap-x-6 gap-y-1">
                          {licenseOptions.map((option) => (
                            <Checkbox
                              key={option.number}
                              checked={draft.licenseTypes.includes(option.number)}
                              onChange={(checked) => toggleLicense(option.number, checked)}
                            >
                              {option.label}
                            </Checkbox>
                          ))}
                          {licenseOptions.length === 0 && <span className="text-sm text-ink-subtle">Keine Führerschein-Kategorien vorhanden (Typ 1031).</span>}
                        </div>
                      </Section>
                    </>
                  )}

                  {tab === 'specs' && (
                    <FormGrid className={gridClass}>
                      {textField('seats')}
                      {textField('payload')}
                      {numberField('horsePower')}
                      {numberField('totalWeight')}
                      {textField('emissionStandard')}
                      {textField('trailerLoad')}
                      {textField('suspension')}
                      {numberField('trainWeight')}
                      {numberField('tareWeight')}
                      {numberField('volume')}
                      {numberField('externalLength')}
                      {numberField('internalLength')}
                      {numberField('externalWidth')}
                      {numberField('internalWidth')}
                      {numberField('externalHeight')}
                      {numberField('internalHeight')}
                      {numberField('hatchbackHeight')}
                      {textField('chassisHeight')}
                      {textField('liftingPlatform')}
                      {numberField('liftingPlateLength')}
                      {selectField('trailerCouplingType', 'Anhängerkupplung', typeOptions(couplings, draft.trailerCouplingType), fieldError('trailerCouplingType'))}
                      {textField('airCoupling')}
                      {textField('compatibleTrailer')}
                      {textField('specialEquipment')}
                      {numberField('palletCount')}
                      {numberField('containerCount')}
                      {flagField('hasTrailerPowerOutlet', 'Ladedose Anhänger')}
                      {flagField('hasMotorwaySticker', 'Vignette')}
                      {textField('tyreFrontWinter')}
                      {textField('tyreFrontSummer')}
                      {textField('tyreRearWinter')}
                      {textField('tyreRearSummer')}
                    </FormGrid>
                  )}

                  {tab === 'remarks' && (
                    <Field label="Bemerkungen" htmlFor={inputId('remarks')} layout="stacked" error={fieldError('remarks')} className="max-w-4xl">
                      <Textarea
                        id={inputId('remarks')}
                        className="min-h-80"
                        maxLength={vehicleLimits.remarks}
                        aria-invalid={fieldError('remarks') !== undefined}
                        value={draft.remarks}
                        onChange={(event) => set('remarks', event.target.value)}
                      />
                    </Field>
                  )}
                </Fieldset>
                {/* Enter in einem Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
                <button type="submit" hidden disabled={!canSave} />
              </form>
            )}
          </ScrollArea>
        </MainPane>
      </Split>
    </Screen>
  )
}
