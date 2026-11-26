import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Bar,
  Card,
  CardHeader,
  CellButton,
  Checkbox,
  Field,
  FieldError,
  FieldHint,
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
  SectionTitle,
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
import { type CountryOption, countriesQueryKey, countryApi } from '../../address/countries/countryApi'
import { type SalutationOption, salutationApi, salutationOptionsQueryKey } from '../../address/salutations/salutationApi'
import { useAuth } from '../../auth/authContext'
import { type DepartmentOption, departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { type TypeValueItem, typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import {
  type ResourceFunctionOption,
  resourceFunctionApi,
  resourceFunctionKinds,
  resourceFunctionOptionsQueryKey,
} from '../functions/resourceFunctionApi'
import {
  type Employee,
  type EmployeeData,
  employeeAdministratorPermission,
  employeeApi,
  employeeLanguages,
  employeeLimits,
  employeeLocallyManagedType,
  employeeOptionsQueryPrefix,
  employeeQualificationRules,
  employeeSalaryTypes,
  employeesQueryKey,
  employeeTypeGroups,
} from './employeeApi'
import { EmployeeLeavesPanel } from './EmployeeLeavesPanel'

// Maske «Mitarbeiter» (Stammdaten › Ressource; Original: Context «Employee»).
// Links die Liste aller Mitarbeiter, rechts das Formular des gewählten Mitarbeiters in
// Registerkarten: «Allgemein» (Mitarbeiter, Person, Kontakt, Führerscheine und Bewilligungen),
// «Bemerkungen», «Qualifikation» (Funktionen, Fähigkeiten, Beurteilungen mit Punkten) und
// «Verfügbarkeit» (Absenzen). Bereich, Anrede, Land, Funktionen und die Werte der Typenverwaltung
// (Typen 1012, 1031, 1047) kommen aus den Auswahllisten der anderen Masken; gespeichert wird ihre
// Id bzw. Nummer. Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S); Absenzen speichert
// ihre Registerkarte selbst.
//
// Drei Regeln setzt die API durch; die Maske zeigt sie nur an:
// - Die Personalien führt Abacus. Sie sind nur beim Typ 3 änderbar, sonst gesperrt («wird in Abacus
//   gepflegt»). Ein neuer Mitarbeiter wird einmal vollständig erfasst.
// - «Aktiv» und die Personalnummer ändert nur ein Administrator.
// - Heikle Angaben (Führungszeugnis, Lohnart, Feriensaldo, Grund einer Absenz) sieht und ändert nur
//   ein Administrator; allen anderen liefert die API sie nicht.

type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'employee'; id: string }

/** Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'employee'; record: Employee }

type Tab = 'general' | 'remarks' | 'qualification' | 'leaves'

// ---- Felder des Formulars -------------------------------------------------------------------

/** Texte: einzeilig, ausser den Bemerkungen. */
const textKeys = [
  'batchId',
  'title',
  'lastName',
  'firstName',
  'shortName',
  'addressSupplement',
  'street1',
  'street2',
  'street3',
  'street4',
  'zipCode',
  'city',
  'phonePrivate',
  'phoneBusiness',
  'fax',
  'mobile',
  'email',
  'designation',
  'remarks',
] as const

const dateKeys = ['dateOfBirth', 'dateOfJoining', 'dateOfLeaving'] as const

type TextKey = (typeof textKeys)[number]
type DateKey = (typeof dateKeys)[number]

/** Auswahlfelder: Id, Nummer oder Code als Text, leer ohne Auswahl. */
type SelectKey = 'departmentId' | 'employeeType' | 'salutationId' | 'language' | 'countryId'

/** Qualifikation im Formular; die Punkte stehen als Text, wie das Eingabefeld sie führt. */
interface QualificationDraft {
  functionId: string
  points: string
}

/**
 * Personalien, die Abacus führt (Original: Bedingungen «Address.Readonly» und «Address.Enabled» sowie
 * die immer gesperrte «Batch ID»). Mobilnummer, Bezeichnung und Bemerkungen gehören nicht dazu.
 */
const personKeys = [
  'batchId',
  'salutationId',
  'title',
  'lastName',
  'firstName',
  'shortName',
  'language',
  'addressSupplement',
  'street1',
  'street2',
  'street3',
  'street4',
  'zipCode',
  'city',
  'countryId',
  'phonePrivate',
  'phoneBusiness',
  'fax',
  'email',
  'dateOfBirth',
  'dateOfJoining',
  'dateOfLeaving',
] as const

const abacusHint = 'wird in Abacus gepflegt'
const administratorHint = 'ändert nur ein Administrator'

/** Der Typ, bei dem die Personalien in der Maske gepflegt werden, wie das Auswahlfeld ihn führt. */
const locallyManagedType = String(employeeLocallyManagedType)

/** Eingaben des Formulars. Zahlen, Daten und Auswahlfelder stehen als Text, wie die Eingabefelder sie führen. */
type Draft = Record<TextKey | DateKey | SelectKey | 'personnelNumber' | 'salaryType' | 'holidayBalance', string> & {
  isActive: boolean
  /** Heikle Angabe; nur für Administratoren sichtbar. */
  hasGoodConductCertificate: boolean
  licenseTypes: number[]
  allowanceTypes: number[]
  /** Nach der Id der Funktion sortiert, damit zwei Stände vergleichbar sind. */
  qualifications: QualificationDraft[]
}

type DraftKey = keyof Draft

const labels: Record<TextKey | DateKey | 'personnelNumber', string> = {
  personnelNumber: 'Personalnr. (Abacus)',
  batchId: 'Batch ID',
  title: 'Titel',
  lastName: 'Name',
  firstName: 'Vorname',
  shortName: 'Anrede (Abacus)',
  addressSupplement: 'Zusatz',
  street1: 'Strasse 1',
  street2: 'Strasse 2',
  street3: 'Strasse 3',
  street4: 'Strasse 4',
  zipCode: 'PLZ',
  city: 'Ort',
  phonePrivate: 'Telefon P',
  phoneBusiness: 'Telefon G',
  fax: 'Telefax',
  mobile: 'Mobil',
  email: 'E-Mail',
  designation: 'Bezeichnung',
  remarks: 'Bemerkungen',
  dateOfBirth: 'Geburtsdatum',
  dateOfJoining: 'Eintrittsdatum',
  dateOfLeaving: 'Austrittsdatum',
}

/** Grösste Länge eines Texts; ohne Eintrag gilt `employeeLimits.text`. */
const textLimits: Partial<Record<TextKey, number>> = {
  zipCode: employeeLimits.zipCode,
  phonePrivate: employeeLimits.phone,
  phoneBusiness: employeeLimits.phone,
  fax: employeeLimits.phone,
  mobile: employeeLimits.phone,
  designation: employeeLimits.designation,
  remarks: employeeLimits.remarks,
}

const tabOf = (key: string): Tab => (key === 'remarks' ? 'remarks' : key === 'qualifications' ? 'qualification' : 'general')

/** Feldname der API zu einem Feld des Formulars, z. B. «LastName». */
const propertyOf = (key: string): string => key.charAt(0).toUpperCase() + key.slice(1)

/** Feld des Formulars zu einem Feldnamen der API. */
const keyOfProperty = (property: string): string => property.charAt(0).toLowerCase() + property.slice(1)

const inputId = (key: string): string => `emp-${key}`

const emptyData = (): EmployeeData => ({
  departmentId: null,
  employeeType: null,
  isActive: true,
  personnelNumber: 0,
  batchId: '',
  salutationId: null,
  title: '',
  lastName: '',
  firstName: '',
  shortName: '',
  language: '',
  addressSupplement: '',
  street1: '',
  street2: '',
  street3: '',
  street4: '',
  zipCode: '',
  city: '',
  countryId: null,
  phonePrivate: '',
  phoneBusiness: '',
  fax: '',
  mobile: '',
  email: '',
  designation: '',
  dateOfBirth: null,
  dateOfJoining: null,
  dateOfLeaving: null,
  remarks: '',
  sensitive: null,
  licenseTypes: [],
  allowanceTypes: [],
  qualifications: [],
})

const byFunction = (a: QualificationDraft, b: QualificationDraft): number => (a.functionId < b.functionId ? -1 : a.functionId > b.functionId ? 1 : 0)

function draftOf(data: EmployeeData, isNew: boolean): Draft {
  const draft = {
    // Ein neuer Mitarbeiter beginnt ohne Nummer: die API vergibt dann die nächste freie.
    personnelNumber: isNew ? '' : String(data.personnelNumber),
    departmentId: data.departmentId ?? '',
    employeeType: data.employeeType === null ? '' : String(data.employeeType),
    salutationId: data.salutationId ?? '',
    language: data.language,
    countryId: data.countryId ?? '',
    isActive: data.isActive,
    // Ohne heikle Angaben (kein Administrator) bleiben diese Felder leer und werden nicht gesendet.
    hasGoodConductCertificate: data.sensitive?.hasGoodConductCertificate ?? false,
    salaryType: String(data.sensitive?.salaryType ?? ''),
    holidayBalance: String(data.sensitive?.holidayBalance ?? ''),
    licenseTypes: [...data.licenseTypes].sort((a, b) => a - b),
    allowanceTypes: [...data.allowanceTypes].sort((a, b) => a - b),
    qualifications: data.qualifications.map((entry) => ({ functionId: entry.functionId, points: String(entry.points) })).sort(byFunction),
  } as Draft
  for (const key of textKeys) {
    draft[key] = data[key]
  }
  for (const key of dateKeys) {
    draft[key] = data[key] ?? ''
  }
  return draft
}

const wholeNumber = /^\d{1,9}$/

/** Liest eine ganze Zahl; `null` für ein leeres Feld, `undefined`, wenn die Eingabe keine Zahl ist. */
function parseWhole(text: string): number | null | undefined {
  const value = text.replace(/['’\s]/g, '')
  if (value === '') {
    return null
  }
  return wholeNumber.test(value) ? Number(value) : undefined
}

const balanceNumber = /^-?\d{1,10}(\.\d{1,4})?$/

/** Liest den Feriensaldo; `null` für ein leeres Feld, `undefined`, wenn die Eingabe keine Zahl mit höchstens vier Nachkommastellen ist. */
function parseBalance(text: string): number | null | undefined {
  const value = text.replace(/['’\s]/g, '').replace(',', '.')
  if (value === '') {
    return null
  }
  return balanceNumber.test(value) ? Number(value) : undefined
}

/** Leer oder «name@domäne» ohne Leerraum, wie die API prüft. */
function isEmailPlausible(text: string): boolean {
  const value = text.trim()
  if (value === '') {
    return true
  }
  const at = value.indexOf('@')
  return at > 0 && at < value.length - 1 && at === value.lastIndexOf('@') && !/\s/.test(value)
}

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API (z. B. «LastName»). */
type FieldErrors = Partial<Record<string, string>>

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Der Name ist Pflicht, Zahlen sind
 * Zahlen, das Austrittsdatum liegt nicht vor dem Eintrittsdatum. Eindeutige Personalnummer und die
 * Funktionen prüft die API. Gesperrte Personalien (Abacus) werden nicht geprüft: Sie lassen sich
 * hier nicht berichtigen. Heikle Angaben prüft die Maske nur für Administratoren.
 */
function checkDraft(draft: Draft, personLocked: boolean, isAdministrator: boolean): FieldErrors {
  const errors: FieldErrors = {}
  if (!personLocked && draft.lastName.trim() === '') {
    errors.LastName = 'Bitte einen Namen eingeben.'
  }
  if (parseWhole(draft.personnelNumber) === undefined) {
    errors.PersonnelNumber = 'Bitte eine ganze Zahl ab 0 eingeben oder das Feld leer lassen.'
  }
  if (!personLocked && !isEmailPlausible(draft.email)) {
    errors.Email = 'Bitte eine gültige E-Mail-Adresse eingeben.'
  }
  // «JJJJ-MM-TT» lässt sich als Text vergleichen.
  if (!personLocked && draft.dateOfJoining !== '' && draft.dateOfLeaving !== '' && draft.dateOfLeaving < draft.dateOfJoining) {
    errors.DateOfLeaving = 'Das Austrittsdatum darf nicht vor dem Eintrittsdatum liegen.'
  }
  if (isAdministrator && parseBalance(draft.holidayBalance) === undefined) {
    errors.HolidayBalance = 'Bitte eine Zahl mit höchstens vier Nachkommastellen eingeben oder das Feld leer lassen.'
  }
  const invalidPoints = draft.qualifications.some((entry) => {
    const points = parseWhole(entry.points)
    return points === undefined || points === null || points > employeeLimits.pointsMax
  })
  if (invalidPoints) {
    errors.Qualifications = `Bitte bei jeder gewählten Zeile Punkte von 0 bis ${employeeLimits.pointsMax} eingeben.`
  }
  return errors
}

/**
 * Die geprüften Eingaben in der Form, die die API erwartet. Heikle Angaben sendet nur ein
 * Administrator; ohne sie (`null`) lässt die API die gespeicherten unverändert.
 */
function inputOf(draft: Draft, base: EmployeeData, isAdministrator: boolean): EmployeeData {
  const data: EmployeeData = {
    ...base,
    sensitive: isAdministrator
      ? {
          hasGoodConductCertificate: draft.hasGoodConductCertificate,
          salaryType: draft.salaryType === '' ? null : Number(draft.salaryType),
          holidayBalance: parseBalance(draft.holidayBalance) ?? null,
        }
      : null,
    personnelNumber: parseWhole(draft.personnelNumber) ?? 0,
    departmentId: draft.departmentId === '' ? null : draft.departmentId,
    employeeType: draft.employeeType === '' ? null : Number(draft.employeeType),
    salutationId: draft.salutationId === '' ? null : draft.salutationId,
    language: draft.language,
    countryId: draft.countryId === '' ? null : draft.countryId,
    isActive: draft.isActive,
    licenseTypes: draft.licenseTypes,
    allowanceTypes: draft.allowanceTypes,
    qualifications: draft.qualifications.map((entry) => ({ functionId: entry.functionId, points: parseWhole(entry.points) ?? 0 })),
  }
  for (const key of textKeys) {
    data[key] = draft[key].trim()
  }
  for (const key of dateKeys) {
    data[key] = draft[key] === '' ? null : draft[key]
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
  base: EmployeeData
  /** Inhalt beim Füllen; weicht `draft` davon ab, gibt es nicht gespeicherte Änderungen. */
  original: Draft
  draft: Draft
}

function resolve(selection: Selection, employees: readonly Employee[]): Selected {
  if (selection.kind !== 'employee') {
    return selection
  }
  const record = employees.find((entry) => entry.id === selection.id)
  return record ? { kind: 'employee', record } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'employee' ? `employee:${selected.record.id}` : selected.kind)

const versionOf = (selected: Selected): number => (selected.kind === 'employee' ? selected.record.version : 0)

function startEditing(selected: Selected): Editing {
  const base = selected.kind === 'employee' ? selected.record.data : emptyData()
  const draft = draftOf(base, selected.kind !== 'employee')
  return { key: keyOf(selected), version: versionOf(selected), base, original: draft, draft }
}

/** Beide Stände entstehen aus `draftOf` und tragen ihre Felder in derselben Reihenfolge. */
const hasChanges = (editing: Editing): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/** Reihenfolge der Liste wie in der API: nach Name, dann Vorname. */
const inDisplayOrder = (a: Employee, b: Employee): number =>
  a.data.lastName.localeCompare(b.data.lastName, 'de-CH', { sensitivity: 'accent' }) ||
  a.data.firstName.localeCompare(b.data.firstName, 'de-CH', { sensitivity: 'accent' }) ||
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

/** Ankreuzfelder aus der Typenverwaltung: die nicht gelöschten Werte und zusätzlich jeder gespeicherte. */
function checkOptions(values: readonly TypeValueItem[], chosen: readonly number[]): { number: number; label: string }[] {
  const options = values.filter((value) => !value.isDeleted).map((value) => ({ number: value.number, label: value.name }))
  for (const number of chosen) {
    if (!options.some((option) => option.number === number)) {
      const known = values.find((value) => value.number === number)
      options.push({ number, label: known ? `${known.name} (gelöscht)` : `Nr. ${number}` })
    }
  }
  return options
}

const salutationName = (entry: SalutationOption): string =>
  (entry.texts.find((text) => text.language === 'de') ?? entry.texts[0])?.name ?? '(ohne Text)'

interface SaveJob {
  /** Der Mitarbeiter, der geändert wird; `null` für einen neuen. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  data: EmployeeData
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const noEmployees: Employee[] = []
const noTypeValues: TypeValueItem[] = []
const noFunctions: ResourceFunctionOption[] = []
const noDepartments: DepartmentOption[] = []
const noSalutations: SalutationOption[] = []
const noCountries: CountryOption[] = []
const noFieldErrors: FieldErrors = {}

const typeLookup = { order: 'Number', includeDeleted: true } as const
const functionFilter = { target: 'Employee', includeInactive: true } as const
const departmentParams = { includeDeleted: true } as const
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', departmentParams] as const
const salutationsWithDeletedQueryKey = [...salutationOptionsQueryKey, 'includeDeleted'] as const

const qualificationRules: readonly string[] = employeeQualificationRules

/** Die drei Spalten der Registerkarte «Qualifikation», nach der Art der Funktion. */
const qualificationGroups = [
  { kind: resourceFunctionKinds.function, title: 'Funktion' },
  { kind: resourceFunctionKinds.skill, title: 'Fähigkeit' },
  { kind: resourceFunctionKinds.assessment, title: 'Beurteilung' },
] as const

const nameOfEmployee = (record: Employee): string => record.displayName || '(ohne Namen)'

export function EmployeesPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('employee.employees.edit')
  const canRemove = hasPermission('employee.employees.delete')
  // Das Kennzeichen «Administrator» ersetzt die Rechte der Maske nicht. Es gibt «Aktiv», die
  // Personalnummer und die heiklen Angaben frei; die API prüft und filtert dasselbe noch einmal.
  const isAdministrator = hasPermission(employeeAdministratorPermission)

  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({ queryKey: employeesQueryKey, queryFn: employeeApi.list })
  const employees = data ?? noEmployees

  // Auswahllisten der anderen Masken. Gelöschte und nicht aktive Einträge werden mitgelesen, damit
  // ein gespeicherter Verweis beschriftet bleibt.
  const employeeTypeQuery = useQuery({
    queryKey: typeLookupQueryKey(employeeTypeGroups.employeeType, typeLookup),
    queryFn: () => typesApi.lookup(employeeTypeGroups.employeeType, typeLookup),
  })
  const licenseQuery = useQuery({
    queryKey: typeLookupQueryKey(employeeTypeGroups.driverLicense, typeLookup),
    queryFn: () => typesApi.lookup(employeeTypeGroups.driverLicense, typeLookup),
  })
  const allowanceQuery = useQuery({
    queryKey: typeLookupQueryKey(employeeTypeGroups.allowance, typeLookup),
    queryFn: () => typesApi.lookup(employeeTypeGroups.allowance, typeLookup),
  })
  const functionQuery = useQuery({
    queryKey: resourceFunctionOptionsQueryKey(functionFilter),
    queryFn: () => resourceFunctionApi.options(functionFilter),
  })
  const departmentQuery = useQuery({ queryKey: departmentOptionsQueryKey, queryFn: () => departmentsApi.options(departmentParams) })
  const salutationQuery = useQuery({ queryKey: salutationsWithDeletedQueryKey, queryFn: () => salutationApi.options(true) })
  const countryQuery = useQuery({ queryKey: countriesQueryKey('de', true), queryFn: () => countryApi.list('de', true) })
  const employeeTypes = employeeTypeQuery.data ?? noTypeValues
  const licenseTypes = licenseQuery.data ?? noTypeValues
  const allowanceTypes = allowanceQuery.data ?? noTypeValues
  const functions = functionQuery.data ?? noFunctions
  const departments = departmentQuery.data ?? noDepartments
  const salutations = salutationQuery.data ?? noSalutations
  const countries = countryQuery.data ?? noCountries
  const listsFailed =
    employeeTypeQuery.isError ||
    licenseQuery.isError ||
    allowanceQuery.isError ||
    functionQuery.isError ||
    departmentQuery.isError ||
    salutationQuery.isError ||
    countryQuery.isError

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [tab, setTab] = useState<Tab>('general')
  const [filter, setFilter] = useState('')
  const [departmentFilter, setDepartmentFilter] = useState('')
  const [activeOnly, setActiveOnly] = useState(false)
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, employees), [selection, employees])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'employee' && selected.kind === 'none'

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
  /**
   * Die Personalien führt Abacus: Bei einem gespeicherten Mitarbeiter sind sie nur beim Typ 3
   * änderbar (wie im Original nach dem gerade gewählten Typ). Ein neuer Mitarbeiter wird einmal
   * vollständig erfasst.
   */
  const personLocked = selected.kind === 'employee' && draft.employeeType !== locallyManagedType
  /** Die Personalnummer vergibt Abacus; beim Anlegen wird sie erfasst, danach ändert sie nur ein Administrator. */
  const numberLocked = !isNew && !isAdministrator

  const departmentNames = useMemo(() => new Map(departments.map((entry) => [entry.id, entry.name])), [departments])
  const employeeTypeNames = useMemo(() => new Map(employeeTypes.map((entry) => [entry.number, entry.name])), [employeeTypes])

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

  const salutationOptions = useMemo(() => {
    const options: SelectOption[] = salutations.filter((entry) => !entry.isDeleted).map((entry) => ({ value: entry.id, label: salutationName(entry) }))
    const current = draft.salutationId
    if (current !== '' && !options.some((option) => option.value === current)) {
      const known = salutations.find((entry) => entry.id === current)
      options.push({ value: current, label: known ? `${salutationName(known)} (gelöscht)` : '(nicht mehr vorhanden)' })
    }
    return options
  }, [salutations, draft.salutationId])

  const countryOptions = useMemo(() => {
    const options: SelectOption[] = countries.filter((entry) => !entry.isDeleted).map((entry) => ({ value: entry.id, label: entry.name }))
    const current = draft.countryId
    if (current !== '' && !options.some((option) => option.value === current)) {
      const known = countries.find((entry) => entry.id === current)
      options.push({ value: current, label: known ? `${known.name} (gelöscht)` : '(nicht mehr vorhanden)' })
    }
    return options
  }, [countries, draft.countryId])

  const languageOptions = useMemo(() => {
    const options: SelectOption[] = employeeLanguages.map((entry) => ({ value: entry.code, label: entry.label }))
    if (draft.language !== '' && !options.some((option) => option.value === draft.language)) {
      options.push({ value: draft.language, label: draft.language })
    }
    return options
  }, [draft.language])

  // Lohnart: Monats- oder Stundenlohn; ein anderer gespeicherter Wert bleibt mit seiner Nummer wählbar.
  const salaryOptions = useMemo(() => {
    const options: SelectOption[] = employeeSalaryTypes.map((entry) => ({ value: String(entry.value), label: entry.label }))
    if (draft.salaryType !== '' && !options.some((option) => option.value === draft.salaryType)) {
      options.push({ value: draft.salaryType, label: `Nr. ${draft.salaryType}` })
    }
    return options
  }, [draft.salaryType])

  const licenseOptions = useMemo(() => checkOptions(licenseTypes, draft.licenseTypes), [licenseTypes, draft.licenseTypes])
  const allowanceOptions = useMemo(() => checkOptions(allowanceTypes, draft.allowanceTypes), [allowanceTypes, draft.allowanceTypes])

  // Qualifikation: je Art die aktiven Funktionen und zusätzlich jede gespeicherte. Gespeicherte
  // Zeilen, deren Funktion nicht (mehr) zu Mitarbeitern gehört, stehen unter «Übrige».
  const qualificationColumns = useMemo(() => {
    const chosen = new Set(draft.qualifications.map((entry) => entry.functionId))
    const columns = qualificationGroups.map((group) => ({
      title: group.title as string,
      rows: functions
        .filter((entry) => entry.kind === group.kind && (entry.isActive || chosen.has(entry.id)))
        .map((entry) => ({ functionId: entry.id, label: entry.isActive ? entry.name : `${entry.name} (nicht aktiv)` })),
    }))
    const known = new Set(columns.flatMap((column) => column.rows.map((row) => row.functionId)))
    const others = draft.qualifications
      .filter((entry) => !known.has(entry.functionId))
      .map((entry) => ({
        functionId: entry.functionId,
        label: functions.find((option) => option.id === entry.functionId)?.name ?? '(keine Funktion für Mitarbeiter oder nicht mehr vorhanden)',
      }))
    return others.length > 0 ? [...columns, { title: 'Übrige', rows: others }] : columns
  }, [functions, draft.qualifications])

  const visibleEmployees = useMemo(() => {
    const needle = filter.trim().toLocaleLowerCase('de-CH')
    return employees.filter((entry) => {
      if (departmentFilter !== '' && entry.data.departmentId !== departmentFilter) {
        return false
      }
      if (activeOnly && !entry.data.isActive) {
        return false
      }
      if (needle === '') {
        return true
      }
      const haystack = `${entry.data.lastName} ${entry.data.firstName} ${entry.data.personnelNumber}`
      return haystack.toLocaleLowerCase('de-CH').includes(needle)
    })
  }, [employees, filter, departmentFilter, activeOnly])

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
        // Ein neuer Mitarbeiter hat noch keine Absenzen; begonnen wird bei den Stammdaten.
        setTab('general')
      }
    },
    [isDirty, discardChanges],
  )

  /** Andere Masken lesen die Mitarbeiter als Auswahlliste; nach einer Änderung sind diese Listen veraltet. */
  const invalidateOptions = () => void queryClient.invalidateQueries({ queryKey: employeeOptionsQueryPrefix })

  const save = useMutation({
    mutationFn: ({ id, version, data: input }: SaveJob): Promise<Employee> =>
      id === null ? employeeApi.create(input) : employeeApi.update(id, version, input),
    onSuccess: (record) => {
      queryClient.setQueryData<Employee[]>(employeesQueryKey, (list = []) =>
        [...list.filter((entry) => entry.id !== record.id), record].sort(inDisplayOrder),
      )
      invalidateOptions()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'employee', id: record.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'employee', record }))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await employeeApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<Employee[]>(employeesQueryKey, (list = []) => list.filter((entry) => entry.id !== id))
      invalidateOptions()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'employee' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Mitarbeiter gewählt oder neu ist.
    if (!canSave) {
      return
    }
    const errors = checkDraft(editing.draft, personLocked, isAdministrator)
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
      id: selected.kind === 'employee' ? selected.record.id : null,
      version: editing.version,
      data: inputOf(editing.draft, editing.base, isAdministrator),
    })
  }, [canSave, selected, editing, startSave, personLocked, isAdministrator])

  const onDelete = () => {
    if (selected.kind !== 'employee' || !canDelete) {
      return
    }
    if (window.confirm(`Soll der Mitarbeiter «${nameOfEmployee(selected.record)}» gelöscht werden?`)) {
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
      // Ein neuer, noch nicht gespeicherter Mitarbeiter besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetch()
    void employeeTypeQuery.refetch()
    void licenseQuery.refetch()
    void allowanceQuery.refetch()
    void functionQuery.refetch()
    void departmentQuery.refetch()
    void salutationQuery.refetch()
    void countryQuery.refetch()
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
    setEditing((current) => {
      const next: Draft = { ...current.draft, [key]: value }
      // Wechselt ein gespeicherter Mitarbeiter auf einen Typ, dessen Personalien Abacus führt, gelten
      // wieder die gespeicherten Personalien: Eine Änderung daran würde die API ablehnen.
      if (key === 'employeeType' && !isNew && value !== locallyManagedType) {
        for (const personKey of personKeys) {
          next[personKey] = current.original[personKey]
        }
      }
      return { ...current, draft: next }
    })
    // Die eigene Meldung zu diesem Feld gilt für die alte Eingabe.
    const property = propertyOf(key)
    if (fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }

  const toggleNumber = (key: 'licenseTypes' | 'allowanceTypes', number: number, checked: boolean) => {
    const rest = draft[key].filter((entry) => entry !== number)
    set(
      key,
      (checked ? [...rest, number] : rest).sort((a, b) => a - b),
    )
  }

  const toggleQualification = (functionId: string, checked: boolean) => {
    const rest = draft.qualifications.filter((entry) => entry.functionId !== functionId)
    set('qualifications', (checked ? [...rest, { functionId, points: '0' }] : rest).sort(byFunction))
  }

  const setPoints = (functionId: string, points: string) =>
    set(
      'qualifications',
      draft.qualifications.map((entry) => (entry.functionId === functionId ? { functionId, points } : entry)),
    )

  const fieldError = (key: string): string | undefined => fieldErrors[propertyOf(key)] ?? error?.messageFor(propertyOf(key))
  // Die API lehnt eine Qualifikation mit einer Geschäftsregel ab; die Meldung gehört zur Registerkarte.
  const qualificationError =
    fieldError('qualifications') ??
    error?.details.find((detail) => detail.rule !== undefined && qualificationRules.includes(detail.rule))?.message

  const title =
    selected.kind === 'new' ? 'Neuer Mitarbeiter'
    : selected.kind === 'employee' ? nameOfEmployee(selected.record)
    : 'Kein Mitarbeiter gewählt'

  // ---- Bausteine des Formulars ----------------------------------------------------------------

  // Felder mit `abacus` gehören zu den Personalien: Führt Abacus sie, sind sie gesperrt und tragen
  // den Hinweis «wird in Abacus gepflegt».
  const textField = (key: TextKey, options: { readOnly?: boolean; type?: string; abacus?: boolean } = {}) => (
    <>
      <Label htmlFor={inputId(key)}>{labels[key]}</Label>
      <Field error={fieldError(key)}>
        <TextInput
          id={inputId(key)}
          type={options.type ?? 'text'}
          maxLength={textLimits[key] ?? employeeLimits.text}
          readOnly={options.readOnly === true || (options.abacus === true && personLocked)}
          title={options.abacus === true && personLocked ? abacusHint : undefined}
          aria-invalid={fieldError(key) !== undefined}
          value={draft[key]}
          onChange={(event) => set(key, event.target.value)}
        />
      </Field>
    </>
  )

  // Alle Daten (Geburt, Eintritt, Austritt) gehören zu den Personalien.
  const dateField = (key: DateKey) => (
    <>
      <Label htmlFor={inputId(key)}>{labels[key]}</Label>
      <Field error={fieldError(key)}>
        <TextInput
          id={inputId(key)}
          type="date"
          className="max-w-44"
          readOnly={personLocked}
          title={personLocked ? abacusHint : undefined}
          aria-invalid={fieldError(key) !== undefined}
          value={draft[key]}
          onChange={(event) => set(key, event.target.value)}
        />
      </Field>
    </>
  )

  const selectField = (key: SelectKey, label: string, options: readonly SelectOption[], abacus = false) => (
    <>
      <Label htmlFor={inputId(key)}>{label}</Label>
      <Field error={fieldError(key)}>
        <Select
          id={inputId(key)}
          disabled={abacus && personLocked}
          title={abacus && personLocked ? abacusHint : undefined}
          aria-invalid={fieldError(key) !== undefined}
          value={draft[key]}
          onChange={(event) => set(key, event.target.value)}
        >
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

  const checkList = (
    key: 'licenseTypes' | 'allowanceTypes',
    heading: string,
    hint: string,
    options: readonly { number: number; label: string }[],
    empty: string,
  ) => (
    <Section title={heading} hint={hint} className="mt-4">
      <div className="flex flex-wrap gap-x-6 gap-y-1">
        {options.map((option) => (
          <Checkbox key={option.number} checked={draft[key].includes(option.number)} onChange={(checked) => toggleNumber(key, option.number, checked)}>
            {option.label}
          </Checkbox>
        ))}
        {options.length === 0 && <span className="text-sm text-ink-subtle">{empty}</span>}
      </div>
    </Section>
  )

  // Raster des Formulars: Beschriftung und Feld, auf breitem Fenster zweimal nebeneinander.
  const gridClass = 'max-w-6xl lg:grid-cols-[auto_1fr_auto_1fr]'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Mitarbeiter</ScreenTitle>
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
          {error?.isConflict && !outdated && selected.kind === 'employee' && (
            <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>
          )}
        </Banner>
      )}

      {listsFailed && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Nicht alle Auswahllisten (Bereich, Anrede, Land, Funktionen, Typen) konnten geladen werden.</p>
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
          <Bar className="flex-wrap">
            <SearchInput
              type="text"
              className="min-w-40 flex-1"
              placeholder="Suchen (Name, Personalnr.)"
              aria-label="Mitarbeiter suchen"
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
            <Checkbox checked={activeOnly} onChange={(checked) => setActiveOnly(checked)}>
              nur aktive
            </Checkbox>
          </Bar>
          <ScrollArea>
            <Table singleLine>
              <TableHead>
                <tr>
                  <Th>Name</Th>
                  <Th className="w-28">Bereich</Th>
                  <Th className="w-28">Typ</Th>
                  <Th className="w-16">Aktiv</Th>
                </tr>
              </TableHead>
              <tbody>
                {visibleEmployees.map((record) => {
                  const isSelected = selected.kind === 'employee' && selected.record.id === record.id
                  return (
                    <Tr key={record.id} selected={isSelected} muted={!record.data.isActive}>
                      <Td flush>
                        {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                        <CellButton selected={isSelected} onClick={() => select({ kind: 'employee', id: record.id })}>
                          {record.displayName || <span className="text-ink-subtle">(ohne Namen)</span>}
                        </CellButton>
                      </Td>
                      <Td>{record.data.departmentId === null ? '' : (departmentNames.get(record.data.departmentId) ?? '')}</Td>
                      <Td>
                        {record.data.employeeType === null ? '' : (employeeTypeNames.get(record.data.employeeType) ?? `Nr. ${record.data.employeeType}`)}
                      </Td>
                      <Td>{record.data.isActive ? 'Ja' : 'Nein'}</Td>
                    </Tr>
                  )
                })}
              </tbody>
            </Table>
            {isLoading && <ListMessage loading>Lädt …</ListMessage>}
            {!isLoading && !loadError && employees.length === 0 && <ListMessage>Noch kein Mitarbeiter erfasst.</ListMessage>}
            {employees.length > 0 && visibleEmployees.length === 0 && <ListMessage>Kein Mitarbeiter entspricht dem Filter.</ListMessage>}
          </ScrollArea>
        </SidePane>

        {/* Formular */}
        <MainPane>
          <TabBar title={title}>
            <TabButton current={tab} tab="general" onSelect={setTab}>
              Allgemein
            </TabButton>
            <TabButton current={tab} tab="remarks" onSelect={setTab}>
              Bemerkungen
            </TabButton>
            <TabButton current={tab} tab="qualification" onSelect={setTab}>
              Qualifikation
            </TabButton>
            <TabButton current={tab} tab="leaves" onSelect={setTab}>
              Verfügbarkeit
            </TabButton>
          </TabBar>

          <ScrollArea className="px-4 py-3">
            {tab === 'leaves' ? (
              selected.kind === 'employee' ? (
                <EmployeeLeavesPanel key={selected.record.id} employeeId={selected.record.id} canEdit={canEdit} isAdministrator={isAdministrator} />
              ) : (
                <p className="text-sm text-ink-subtle">
                  {isNew ? 'Absenzen lassen sich erfassen, sobald der Mitarbeiter gespeichert ist.' : 'Kein Mitarbeiter gewählt.'}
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
                        {selectField('departmentId', 'Bereich', departmentOptions)}
                        {selectField('employeeType', 'Typ', typeOptions(employeeTypes, draft.employeeType))}
                        <Label htmlFor={inputId('personnelNumber')}>{labels.personnelNumber}</Label>
                        <Field error={fieldError('personnelNumber')}>
                          <NumberInput
                            id={inputId('personnelNumber')}
                            className="max-w-40"
                            inputMode="numeric"
                            maxLength={11}
                            placeholder={!isNew ? undefined : draft.employeeType === locallyManagedType ? 'wird vergeben' : 'aus Abacus'}
                            readOnly={numberLocked}
                            title={numberLocked ? `Die Personalnummer vergibt Abacus; sie ${administratorHint}.` : undefined}
                            aria-invalid={fieldError('personnelNumber') !== undefined}
                            value={draft.personnelNumber}
                            onChange={(event) => set('personnelNumber', event.target.value)}
                          />
                        </Field>
                        <span />
                        <Checkbox
                          fieldHeight
                          title={isAdministrator ? undefined : `«Aktiv» ${administratorHint}.`}
                          disabled={!isAdministrator}
                          checked={draft.isActive}
                          onChange={(checked) => set('isActive', checked)}
                        >
                          Aktiv
                          {!isAdministrator && <span className="text-xs">({administratorHint})</span>}
                        </Checkbox>

                        {/* Überschrift einer Gruppe von Feldern: reicht über die ganze Breite des Rasters; der Zusatz steht neben dem Titel. */}
                        <SectionTitle className="mt-3" addon={personLocked && <>– {abacusHint}, hier gesperrt</>}>
                          Person
                        </SectionTitle>
                        {selectField('salutationId', 'Anrede', salutationOptions, true)}
                        {textField('title', { abacus: true })}
                        {textField('lastName', { abacus: true })}
                        {textField('firstName', { abacus: true })}
                        {selectField('language', 'Sprache', languageOptions, true)}
                        {dateField('dateOfBirth')}
                        {textField('addressSupplement', { abacus: true })}
                        {textField('street1', { abacus: true })}
                        {textField('street2', { abacus: true })}
                        {textField('street3', { abacus: true })}
                        {textField('street4', { abacus: true })}
                        {selectField('countryId', 'Land', countryOptions, true)}
                        {textField('zipCode', { abacus: true })}
                        {textField('city', { abacus: true })}

                        <SectionTitle className="mt-3" addon={personLocked && <>– ausser Mobil und Bezeichnung: {abacusHint}</>}>
                          Kontakt und Anstellung
                        </SectionTitle>
                        {textField('mobile', { type: 'tel' })}
                        {textField('email', { type: 'email', abacus: true })}
                        {textField('phonePrivate', { type: 'tel', abacus: true })}
                        {textField('phoneBusiness', { type: 'tel', abacus: true })}
                        {textField('fax', { type: 'tel', abacus: true })}
                        {textField('designation')}
                        {dateField('dateOfJoining')}
                        {dateField('dateOfLeaving')}
                        {textField('shortName', { abacus: true })}
                        {textField('batchId', { readOnly: true })}

                        {isAdministrator && (
                          <>
                            <SectionTitle className="mt-3" addon="– nur für Administratoren sichtbar">
                              Heikle Angaben
                            </SectionTitle>
                            <Label htmlFor={inputId('salaryType')}>Lohnart</Label>
                            <Field error={fieldError('salaryType')}>
                              <Select
                                id={inputId('salaryType')}
                                className="max-w-44"
                                value={draft.salaryType}
                                onChange={(event) => set('salaryType', event.target.value)}
                              >
                                <option value="">(keine Angabe)</option>
                                {salaryOptions.map((option) => (
                                  <option key={option.value} value={option.value}>
                                    {option.label}
                                  </option>
                                ))}
                              </Select>
                            </Field>
                            <Label htmlFor={inputId('holidayBalance')}>Feriensaldo (Tage)</Label>
                            <Field error={fieldError('holidayBalance')}>
                              <NumberInput
                                id={inputId('holidayBalance')}
                                className="max-w-40"
                                inputMode="decimal"
                                maxLength={17}
                                aria-invalid={fieldError('holidayBalance') !== undefined}
                                value={draft.holidayBalance}
                                onChange={(event) => set('holidayBalance', event.target.value)}
                              />
                            </Field>
                            <span />
                            <Checkbox
                              fieldHeight
                              checked={draft.hasGoodConductCertificate}
                              onChange={(checked) => set('hasGoodConductCertificate', checked)}
                            >
                              Führungszeugnis
                            </Checkbox>
                          </>
                        )}
                      </FormGrid>
                      <div className="grid max-w-6xl gap-x-8 lg:grid-cols-2">
                        {checkList(
                          'licenseTypes',
                          'Führerschein',
                          'Kategorien, die der Mitarbeiter fahren darf.',
                          licenseOptions,
                          'Keine Führerschein-Kategorien vorhanden (Typ 1031).',
                        )}
                        {checkList(
                          'allowanceTypes',
                          'Bewilligung',
                          'Bewilligungen des Mitarbeiters.',
                          allowanceOptions,
                          'Keine Bewilligungen vorhanden (Typ 1047).',
                        )}
                      </div>
                    </>
                  )}

                  {tab === 'remarks' && (
                    <Field label="Bemerkungen" htmlFor={inputId('remarks')} layout="stacked" error={fieldError('remarks')} className="max-w-4xl">
                      <Textarea
                        id={inputId('remarks')}
                        className="min-h-80"
                        maxLength={employeeLimits.remarks}
                        aria-invalid={fieldError('remarks') !== undefined}
                        value={draft.remarks}
                        onChange={(event) => set('remarks', event.target.value)}
                      />
                    </Field>
                  )}

                  {tab === 'qualification' && (
                    <>
                      <FieldHint className="mb-2">
                        Ankreuzen, was der Mitarbeiter kann, und mit 0 bis {employeeLimits.pointsMax} Punkten bewerten.
                      </FieldHint>
                      {qualificationError && (
                        <FieldError id={inputId('qualifications')} tabIndex={-1} role="alert" className="mb-2">
                          {qualificationError}
                        </FieldError>
                      )}
                      <div className="grid max-w-6xl gap-4 lg:grid-cols-3">
                        {qualificationColumns.map((column) => (
                          <Card key={column.title} className="overflow-hidden">
                            <CardHeader level={3} title={column.title} />
                            <ul>
                              {column.rows.map((row) => {
                                const entry = draft.qualifications.find((candidate) => candidate.functionId === row.functionId)
                                return (
                                  <li key={row.functionId} className="flex items-center gap-2 border-b border-line px-4 py-1 last:border-b-0">
                                    <Checkbox
                                      className="min-w-0 flex-1"
                                      checked={entry !== undefined}
                                      onChange={(checked) => toggleQualification(row.functionId, checked)}
                                    >
                                      <span className="truncate">{row.label}</span>
                                    </Checkbox>
                                    {entry !== undefined && (
                                      <NumberInput
                                        className="w-14 shrink-0"
                                        inputMode="numeric"
                                        maxLength={2}
                                        aria-label={`Punkte ${row.label}`}
                                        value={entry.points}
                                        onChange={(event) => setPoints(row.functionId, event.target.value)}
                                      />
                                    )}
                                  </li>
                                )
                              })}
                            </ul>
                            {column.rows.length === 0 && <ListMessage>Keine Einträge in der Maske «Funktion».</ListMessage>}
                          </Card>
                        ))}
                      </div>
                    </>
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
