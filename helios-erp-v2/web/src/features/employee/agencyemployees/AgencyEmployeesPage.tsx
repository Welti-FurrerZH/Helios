import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  CellButton,
  Checkbox,
  Field,
  FieldError,
  Fieldset,
  FormGrid,
  Label,
  ListMessage,
  Panel,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
  Select,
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
import { useAuth } from '../../auth/authContext'
import { type DepartmentOption, departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { type TypeValueItem, typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import { type AgencyOption, agencyApi, agencyOptionsQueryKey } from '../agencies/agencyApi'
import {
  type ResourceFunctionOption,
  resourceFunctionApi,
  resourceFunctionKinds,
  resourceFunctionOptionsQueryKey,
} from '../functions/resourceFunctionApi'
import { AgencyEmployeePeriodsPanel } from './AgencyEmployeePeriodsPanel'
import {
  type AgencyEmployee,
  type AgencyEmployeeInput,
  type AgencyEmployeeListItem,
  agencyEmployeeApi,
  agencyEmployeeDriverLicenseTypeGroup,
  agencyEmployeeLimits,
  agencyEmployeeOptionsQueryPrefix,
  agencyEmployeeQueryKey,
  agencyEmployeesQueryKey,
} from './agencyEmployeeApi'

// Maske «Agenturmitarbeiter» (Original: Context «TmpEmployee», Fenster «Agenturmitarbeiter»).
// Oben das Formular des gewählten Mitarbeiters (links die Angaben, in der Mitte die Bemerkung,
// rechts die Liste «Detail» mit den Zeiträumen, in denen er zur Verfügung steht), darunter die
// Liste, wie im Original. Die Angaben des Mitarbeiters werden ausdrücklich gespeichert
// (Schaltfläche oder Ctrl+S). Die Zeiträume werden wie in der Maske «Agenturfahrzeug» bedient:
// jeder für sich und sofort (AgencyEmployeePeriodsPanel); sie gehören nicht zu «Speichern».
//
// Bereich: Das Original zeigt nur die Mitarbeiter des Bereichs des Benutzers und trägt diesen bei
// einem neuen still ein. Hier ist der Bereich ein Feld; die Liste ist auf den eigenen Bereich
// voreingestellt und lässt sich auf einen anderen oder auf alle umstellen.
// Agentur: Auswahl aus der Maske «Agentur Kontakt» (die des Bereichs), dazu wie im Original ein
// freier Text. Fähigkeit: Funktionen der Auswahl «Fähigkeit» aus der Maske «Funktion».
// Führerschein: Werte des Typs 1031. Land: aus den Ländern des Moduls Adresse.
// Bemerkung: im Original formatierter Text (RTF), hier reiner Text.
// Aktiv: wie im Original nur für Administratoren änderbar; für alle anderen ist das Feld gesperrt,
// einen neuen Mitarbeiter legen sie aktiv an.
// Mitarbeiter Nr.: aus derselben Nummernfolge wie die Nummern der Agenturfahrzeuge.

/** Berechtigung, die das Kennzeichen «Administrator» verleiht (wie in der Systemverwaltung). */
const administratorPermission = 'system.administrator'

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu wird einzeln geladen. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'employee'; id: string }

/** Die Auswahl zusammen mit ihrem geladenen Datensatz; `loading`, solange er noch fehlt. */
type Selected =
  | { kind: 'none' }
  | { kind: 'new' }
  | { kind: 'loading'; id: string }
  | { kind: 'employee'; employee: AgencyEmployee }

interface Draft {
  name: string
  /** Id der Agentur; leer = keine. */
  agencyId: string
  agencyName: string
  street: string
  postalCode: string
  city: string
  /** Id des Landes; leer = kein Land. */
  countryId: string
  phonePrivate: string
  phoneBusiness: string
  remarks: string
  /** Id der Funktion; leer = keine Fähigkeit. */
  functionId: string
  /** Nummer des Führerscheins als Text; leer = keiner. */
  licenseType: string
  isActive: boolean
  isInternal: boolean
  /** Id des Bereichs; leer = kein Bereich. */
  departmentId: string
}

/** Stand des Formulars: worauf er beruht und was der Benutzer daraus gemacht hat. */
interface Editing {
  /** Auswahl, zu der das Formular gehört (`keyOf`). */
  key: string
  /** Versionsmarke des Datensatzes, aus dem das Formular gefüllt wurde; 0 ohne Datensatz. */
  version: number
  /** Inhalt beim Füllen; weicht `draft` davon ab, gibt es nicht gespeicherte Änderungen. */
  original: Draft
  draft: Draft
}

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API ohne «Data.» (z. B. «Name»). */
type FieldErrors = Partial<Record<string, string>>

const noEmployees: AgencyEmployeeListItem[] = []
const noDepartments: DepartmentOption[] = []
const noCountries: CountryOption[] = []
const noAgencies: AgencyOption[] = []
const noFunctions: ResourceFunctionOption[] = []
const noTypeValues: TypeValueItem[] = []
const noFieldErrors: FieldErrors = {}

/** Auch gelöschte Bereiche, damit der Verweis eines bestehenden Mitarbeiters beschriftet werden kann. */
const departmentOptionsParams = { includeDeleted: true } as const
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', departmentOptionsParams] as const

/** Auch gelöschte Länder, aus demselben Grund. */
const countryListKey = countriesQueryKey('de', true)

/** Auch nicht aktive Agenturen und Funktionen sowie gelöschte Typwerte, aus demselben Grund. */
const agencyFilter = { includeInactive: true } as const
const functionFilter = { target: 'Employee', includeInactive: true } as const
const typeLookup = { order: 'Number', includeDeleted: true } as const

/** Wert des Filters «Bereich» für «alle Bereiche». */
const allDepartments = ''

const emptyDraft = (departmentId: string): Draft => ({
  name: '',
  agencyId: '',
  agencyName: '',
  street: '',
  postalCode: '',
  city: '',
  countryId: '',
  phonePrivate: '',
  phoneBusiness: '',
  remarks: '',
  functionId: '',
  licenseType: '',
  isActive: true,
  isInternal: false,
  departmentId,
})

const draftOf = (employee: AgencyEmployee): Draft => ({
  name: employee.name,
  agencyId: employee.agencyId ?? '',
  agencyName: employee.agencyName,
  street: employee.street,
  postalCode: employee.postalCode,
  city: employee.city,
  countryId: employee.countryId ?? '',
  phonePrivate: employee.phonePrivate,
  phoneBusiness: employee.phoneBusiness,
  remarks: employee.remarks,
  functionId: employee.functionId ?? '',
  licenseType: employee.licenseType === null ? '' : String(employee.licenseType),
  isActive: employee.isActive,
  isInternal: employee.isInternal,
  departmentId: employee.departmentId ?? '',
})

function resolve(selection: Selection, employee: AgencyEmployee | undefined): Selected {
  if (selection.kind !== 'employee') {
    return selection
  }
  return employee !== undefined && employee.id === selection.id ? { kind: 'employee', employee } : { kind: 'loading', id: selection.id }
}

function keyOf(selected: Selected): string {
  switch (selected.kind) {
    case 'employee':
      return `employee:${selected.employee.id}`
    case 'loading':
      return `loading:${selected.id}`
    default:
      return selected.kind
  }
}

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'employee' ? selected.employee.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag; ein neuer Mitarbeiter erhält den vorgegebenen Bereich. */
function startEditing(selected: Selected, newDepartmentId: string): Editing {
  const draft = selected.kind === 'employee' ? draftOf(selected.employee) : emptyDraft(newDepartmentId)
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const scalarKeys = [
  'name',
  'agencyId',
  'agencyName',
  'street',
  'postalCode',
  'city',
  'countryId',
  'phonePrivate',
  'phoneBusiness',
  'remarks',
  'functionId',
  'licenseType',
  'isActive',
  'isInternal',
  'departmentId',
] as const satisfies readonly (keyof Draft)[]

type ScalarKey = (typeof scalarKeys)[number]

const hasChanges = (editing: Editing): boolean => scalarKeys.some((key) => editing.draft[key] !== editing.original[key])

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Name und Bereich sind Pflicht.
 * Die Längen begrenzen die Eingabefelder; Agentur und Fähigkeit prüft die API.
 */
function checkDraft(draft: Draft): FieldErrors {
  const errors: FieldErrors = {}
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte den Namen eingeben.'
  }
  if (draft.departmentId === '') {
    errors.DepartmentId = 'Bitte einen Bereich wählen.'
  }
  return errors
}

/** Feldname der API (ohne «Data.») zu einem Feld des Formulars. */
const propertyOf: Record<keyof Draft, string> = {
  name: 'Name',
  agencyId: 'AgencyId',
  agencyName: 'AgencyName',
  street: 'Street',
  postalCode: 'PostalCode',
  city: 'City',
  countryId: 'CountryId',
  phonePrivate: 'PhonePrivate',
  phoneBusiness: 'PhoneBusiness',
  remarks: 'Remarks',
  functionId: 'FunctionId',
  licenseType: 'LicenseType',
  isActive: 'IsActive',
  isInternal: 'IsInternal',
  departmentId: 'DepartmentId',
}

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = {
  Name: 'agency-employee-name',
  DepartmentId: 'agency-employee-department',
}

/** Reihenfolge der Liste wie in der API: nach Name, dann nach Nummer. */
const inListOrder = (a: AgencyEmployeeListItem, b: AgencyEmployeeListItem): number =>
  a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'accent' }) || a.employeeNumber - b.employeeNumber

const toListItem = (employee: AgencyEmployee): AgencyEmployeeListItem => ({
  id: employee.id,
  employeeNumber: employee.employeeNumber,
  agencyId: employee.agencyId,
  agencyDisplayName: employee.agencyDisplayName,
  name: employee.name,
  functionId: employee.functionId,
  isActive: employee.isActive,
  isInternal: employee.isInternal,
  departmentId: employee.departmentId,
})

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Der Mitarbeiter, der geändert wird; `null` für einen neuen. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: AgencyEmployeeInput
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

export function AgencyEmployeesPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission, session } = useAuth()
  const canEdit = hasPermission('employee.agencyemployees.edit')
  const canRemove = hasPermission('employee.agencyemployees.delete')
  // «Aktiv» schaltet wie im Original nur ein Administrator; die API lehnt es von anderen ab.
  const isAdministrator = hasPermission(administratorPermission)
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: agencyEmployeesQueryKey,
    queryFn: agencyEmployeeApi.list,
  })
  const employees = data ?? noEmployees

  // Bereiche aus der Maske «Bereich»; verlangt nur eine Anmeldung.
  const {
    data: departmentData,
    error: departmentError,
    refetch: refetchDepartments,
  } = useQuery({
    queryKey: departmentOptionsQueryKey,
    queryFn: () => departmentsApi.options(departmentOptionsParams),
  })
  const departments = departmentData ?? noDepartments
  const departmentsById = useMemo(() => new Map(departments.map((department) => [department.id, department])), [departments])

  /** Beschriftung eines Bereichs; ein Verweis ohne Bereich in der Maske «Bereich» bleibt als solcher sichtbar. */
  const departmentLabel = (departmentId: string | null): string => {
    if (departmentId === null || departmentId === '') {
      return ''
    }
    const department = departmentsById.get(departmentId)
    if (!department) {
      return departmentData === undefined ? '…' : '(unbekannter Bereich)'
    }
    return department.isDeleted ? `${department.name} (gelöscht)` : department.name
  }

  // Länder des Moduls Adresse; verlangt nur eine Anmeldung.
  const {
    data: countryData,
    error: countryError,
    refetch: refetchCountries,
  } = useQuery({
    queryKey: countryListKey,
    queryFn: () => countryApi.list('de', true),
  })
  const countries = countryData ?? noCountries

  // Agenturen (Maske «Agentur Kontakt»), Fähigkeiten (Maske «Funktion») und Führerscheine (Typ 1031);
  // alle drei verlangen nur eine Anmeldung.
  const agencyQuery = useQuery({
    queryKey: agencyOptionsQueryKey(agencyFilter),
    queryFn: () => agencyApi.options(agencyFilter),
  })
  const functionQuery = useQuery({
    queryKey: resourceFunctionOptionsQueryKey(functionFilter),
    queryFn: () => resourceFunctionApi.options(functionFilter),
  })
  const licenseQuery = useQuery({
    queryKey: typeLookupQueryKey(agencyEmployeeDriverLicenseTypeGroup, typeLookup),
    queryFn: () => typesApi.lookup(agencyEmployeeDriverLicenseTypeGroup, typeLookup),
  })
  const agencies = agencyQuery.data ?? noAgencies
  const functions = functionQuery.data ?? noFunctions
  const licenseTypes = licenseQuery.data ?? noTypeValues
  const lookupError = agencyQuery.error ?? functionQuery.error ?? licenseQuery.error
  const functionsById = useMemo(() => new Map(functions.map((entry) => [entry.id, entry])), [functions])

  const functionLabel = (functionId: string | null): string => {
    if (functionId === null || functionId === '') {
      return ''
    }
    const found = functionsById.get(functionId)
    if (!found) {
      return functionQuery.data === undefined ? '…' : '(unbekannte Fähigkeit)'
    }
    return found.isActive ? found.name : `${found.name} (nicht aktiv)`
  }

  // Die Liste zeigt wie im Original zuerst die Mitarbeiter des eigenen Bereichs.
  const ownDepartmentId = session?.department?.id ?? allDepartments
  const [departmentFilter, setDepartmentFilter] = useState<string>(ownDepartmentId)
  /** Bereich, den ein neuer Mitarbeiter erhält: der gefilterte, sonst der eigene. */
  const newDepartmentId = departmentFilter !== allDepartments ? departmentFilter : ownDepartmentId

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }, ''))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  // Der gewählte Mitarbeiter wird einzeln geladen: Die Liste trägt nicht alle Angaben.
  const detailId = selection.kind === 'employee' ? selection.id : ''
  const {
    data: detailData,
    error: detailError,
    isFetching: detailFetching,
    refetch: refetchDetail,
  } = useQuery({
    queryKey: agencyEmployeeQueryKey(detailId),
    queryFn: () => agencyEmployeeApi.get(detailId),
    enabled: detailId !== '',
  })

  const selected = useMemo(() => resolve(selection, detailData), [selection, detailData])
  // Den gewählten Datensatz gibt es nicht mehr: Jemand anderes hat ihn gelöscht.
  const recordGone = selection.kind === 'employee' && detailError instanceof ApiError && detailError.status === 404
  const detailFailed = selection.kind === 'employee' && selected.kind === 'loading' && detailError !== null && !recordGone

  // Das Formular folgt der Auswahl und dem geladenen Stand – ausser es enthält Änderungen: Die
  // überschreibt ein neu geladener Stand nie; stattdessen erscheint unten ein Hinweis. Das wird
  // beim Rendern selbst nachgeführt, damit Formular und Auswahl keinen Durchgang lang auseinanderfallen.
  const loadedVersion = versionOf(selected)
  let editing = storedEditing
  if (editing.key !== keyOf(selected) || (editing.version !== loadedVersion && !hasChanges(editing))) {
    editing = startEditing(selected, newDepartmentId)
    setEditing(editing)
  }
  const draft = editing.draft

  const isEditing = selected.kind === 'new' || selected.kind === 'employee'
  const isNew = selected.kind === 'new'
  const isDirty = isEditing && (isNew || hasChanges(editing))
  /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = editing.version !== loadedVersion

  /** Verwirft die Eingaben: Das Formular zeigt wieder, womit es gefüllt wurde. */
  const discardChanges = useCallback(() => setEditing((current) => ({ ...current, draft: current.original })), [])

  const select = useCallback(
    (next: Selection) => {
      if (isDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
        return
      }
      setError(null)
      setFieldErrors(noFieldErrors)
      if (next.kind === 'new') {
        // Ein neuer Mitarbeiter beginnt immer leer, mit dem jetzt geltenden Bereich.
        setEditing(startEditing({ kind: 'new' }, newDepartmentId))
      } else {
        // Auch wenn derselbe Eintrag erneut gewählt wird, sind die Eingaben damit verworfen.
        discardChanges()
      }
      setSelection(next)
    },
    [isDirty, discardChanges, newDepartmentId],
  )

  /** Auswahllisten anderer Masken beruhen auf denselben Mitarbeitern und gelten nach einer Änderung als veraltet. */
  const invalidateDerived = () => {
    void queryClient.invalidateQueries({ queryKey: agencyEmployeeOptionsQueryPrefix })
  }

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob): Promise<AgencyEmployee> =>
      id === null ? agencyEmployeeApi.create(input) : agencyEmployeeApi.update(id, version, input),
    onSuccess: (employee) => {
      queryClient.setQueryData<AgencyEmployee>(agencyEmployeeQueryKey(employee.id), employee)
      queryClient.setQueryData<AgencyEmployeeListItem[]>(agencyEmployeesQueryKey, (list = []) =>
        [...list.filter((entry) => entry.id !== employee.id), toListItem(employee)].sort(inListOrder),
      )
      invalidateDerived()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'employee', id: employee.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'employee', employee }, ''))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await agencyEmployeeApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<AgencyEmployeeListItem[]>(agencyEmployeesQueryKey, (list = []) => list.filter((entry) => entry.id !== id))
      queryClient.removeQueries({ queryKey: agencyEmployeeQueryKey(id) })
      invalidateDerived()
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
    const values = editing.draft
    const errors = checkDraft(values)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
      return
    }
    startSave({
      id: selected.kind === 'employee' ? selected.employee.id : null,
      version: editing.version,
      input: {
        name: values.name.trim(),
        agencyId: values.agencyId === '' ? null : values.agencyId,
        agencyName: values.agencyName.trim(),
        street: values.street.trim(),
        postalCode: values.postalCode.trim(),
        city: values.city.trim(),
        countryId: values.countryId === '' ? null : values.countryId,
        phonePrivate: values.phonePrivate.trim(),
        phoneBusiness: values.phoneBusiness.trim(),
        remarks: values.remarks,
        functionId: values.functionId === '' ? null : values.functionId,
        licenseType: values.licenseType === '' ? null : Number(values.licenseType),
        isActive: values.isActive,
        isInternal: values.isInternal,
        departmentId: values.departmentId === '' ? null : values.departmentId,
      },
    })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'employee' || !canDelete) {
      return
    }
    const label = selected.employee.name || '(ohne Namen)'
    if (window.confirm(`Soll der Agenturmitarbeiter «${label}» gelöscht werden?`)) {
      remove.mutate({ id: selected.employee.id, version: editing.version })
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
    if (selection.kind === 'employee') {
      void refetchDetail()
    }
    void refetchDepartments()
    void refetchCountries()
    void agencyQuery.refetch()
    void functionQuery.refetch()
    void licenseQuery.refetch()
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

  /** Die eigene Meldung zu einem Feld gilt für die alte Eingabe. */
  const clearFieldError = (property: string) => {
    if (fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }

  const set = <K extends ScalarKey>(key: K, value: Draft[K]) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, [key]: value } }))
    clearFieldError(propertyOf[key])
  }

  /** Der Bereich bestimmt, welche Agenturen zur Wahl stehen; eine Agentur eines anderen Bereichs bleibt sichtbar, bis sie abgewählt wird. */
  const setDepartment = (departmentId: string) => set('departmentId', departmentId)

  /** Meldung zu einem Feld: die eigene Prüfung, sonst die der API (dort beginnt der Feldname mit «Data.»). */
  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(`Data.${property}`) ?? error?.messageFor(property)

  // Auswahl des Bereichs: die aktiven Bereiche. Verweist der Mitarbeiter auf einen Bereich, den es
  // dort nicht (mehr) gibt, bleibt er als eigener Eintrag wählbar – sonst ginge er beim Speichern
  // still verloren. Dasselbe gilt für Land, Agentur, Fähigkeit und Führerschein.
  const activeDepartments = departments.filter((department) => !department.isDeleted)
  const draftDepartmentListed = draft.departmentId === '' || activeDepartments.some((department) => department.id === draft.departmentId)
  const filterDepartmentListed = departmentFilter === allDepartments || activeDepartments.some((department) => department.id === departmentFilter)

  const activeCountries = countries.filter((country) => !country.isDeleted)
  const draftCountryListed = draft.countryId === '' || activeCountries.some((country) => country.id === draft.countryId)
  const currentCountry = countries.find((country) => country.id === draft.countryId)
  const currentCountryLabel =
    currentCountry === undefined ? (countryData === undefined ? '…' : '(unbekanntes Land)') : `${currentCountry.name} (gelöscht)`

  // Wie im Original stehen die aktiven Agenturen des Bereichs zur Wahl.
  const offeredAgencies = agencies.filter((agency) => agency.isActive && (draft.departmentId === '' || agency.departmentId === draft.departmentId))
  const draftAgencyListed = draft.agencyId === '' || offeredAgencies.some((agency) => agency.id === draft.agencyId)
  const currentAgency = agencies.find((agency) => agency.id === draft.agencyId)
  const currentAgencyLabel =
    currentAgency === undefined
      ? agencyQuery.data === undefined
        ? '…'
        : '(unbekannte Agentur)'
      : !currentAgency.isActive
        ? `${currentAgency.name} (nicht aktiv)`
        : `${currentAgency.name} (anderer Bereich)`

  // Wie im Original stehen die Funktionen der Auswahl «Fähigkeit» zur Wahl.
  const offeredFunctions = functions.filter((entry) => entry.isActive && entry.kind === resourceFunctionKinds.skill)
  const draftFunctionListed = draft.functionId === '' || offeredFunctions.some((entry) => entry.id === draft.functionId)

  const offeredLicenseTypes = licenseTypes.filter((value) => !value.isDeleted)
  const draftLicenseListed = draft.licenseType === '' || offeredLicenseTypes.some((value) => String(value.number) === draft.licenseType)
  const currentLicense = licenseTypes.find((value) => String(value.number) === draft.licenseType)
  const currentLicenseLabel =
    currentLicense === undefined
      ? licenseQuery.data === undefined
        ? '…'
        : `(unbekannter Wert ${draft.licenseType})`
      : `${currentLicense.name} (gelöscht)`

  const visibleEmployees = useMemo(
    () => (departmentFilter === allDepartments ? employees : employees.filter((employee) => employee.departmentId === departmentFilter)),
    [employees, departmentFilter],
  )
  const showDepartmentColumn = departmentFilter === allDepartments
  /** Der gewählte Mitarbeiter gehört nicht zum gefilterten Bereich und steht deshalb nicht in der Liste. */
  const hiddenEmployee =
    selected.kind === 'employee' && !visibleEmployees.some((employee) => employee.id === selected.employee.id) ? selected.employee : null

  const title =
    selected.kind === 'new' ? 'Neuer Agenturmitarbeiter'
    : selected.kind === 'employee' ? selected.employee.name || '(ohne Namen)'
    : selected.kind === 'loading' && !recordGone && !detailFailed ? 'Lädt …'
    : 'Kein Agenturmitarbeiter gewählt'

  const employeeNumberText =
    selected.kind === 'employee'
      ? selected.employee.employeeNumber > 0
        ? String(selected.employee.employeeNumber)
        : '(keine)'
      : selected.kind === 'new'
        ? '(wird beim Speichern vergeben)'
        : ''

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Agenturmitarbeiter</ScreenTitle>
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
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || isFetching || detailFetching}>
          {isFetching || detailFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        <Label htmlFor="agency-employee-filter-department" className="ml-4 mr-1">
          Bereich
        </Label>
        <Select
          id="agency-employee-filter-department"
          className="w-56"
          title="Liste auf die Agenturmitarbeiter eines Bereichs beschränken"
          value={departmentFilter}
          onChange={(event) => setDepartmentFilter(event.target.value)}
        >
          <option value={allDepartments}>(alle Bereiche)</option>
          {!filterDepartmentListed && <option value={departmentFilter}>{departmentLabel(departmentFilter)}</option>}
          {activeDepartments.map((department) => (
            <option key={department.id} value={department.id}>
              {department.name}
            </option>
          ))}
        </Select>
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
            <BannerAction onClick={reload}>
              Aktuellen Stand laden (Eingaben verwerfen)
            </BannerAction>
          )}
        </Banner>
      )}

      {detailFailed && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={() => void refetchDetail()}>Erneut laden</BannerAction>}>
          <p className="font-medium">Der Agenturmitarbeiter konnte nicht geladen werden.</p>
        </Banner>
      )}

      {departmentError && (
        <Banner tone="warning" role="alert" action={<BannerAction onClick={() => void refetchDepartments()}>Erneut laden</BannerAction>}>
          <p>
            <span className="font-medium">Die Bereiche konnten nicht geladen werden.</span> Die Auswahl des Bereichs ist unvollständig.
          </p>
        </Banner>
      )}

      {countryError && (
        <Banner tone="warning" role="alert" action={<BannerAction onClick={() => void refetchCountries()}>Erneut laden</BannerAction>}>
          <p>
            <span className="font-medium">Die Länder konnten nicht geladen werden.</span> Die Auswahl des Landes ist unvollständig.
          </p>
        </Banner>
      )}

      {lookupError && (
        <Banner
          tone="warning"
          role="alert"
          action={
            <BannerAction
              onClick={() => {
                void agencyQuery.refetch()
                void functionQuery.refetch()
                void licenseQuery.refetch()
              }}
            >
              Erneut laden
            </BannerAction>
          }
        >
          <p>
            <span className="font-medium">Agenturen, Fähigkeiten oder Führerscheine konnten nicht geladen werden.</span> Die Auswahl ist
            unvollständig.
          </p>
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
        <Banner
          tone="warning"
          role="status"
          action={
            <BannerAction
              onClick={() => {
                setSelection({ kind: 'none' })
                void refetch()
              }}
            >
              Schliessen
            </BannerAction>
          }
        >
          <p className="font-medium">Der gewählte Datensatz ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      <Panel className="grid grid-cols-1 gap-x-8 gap-y-3 xl:grid-cols-[minmax(0,1fr)_minmax(0,26rem)]">
      <form
        onSubmit={(event) => {
          event.preventDefault()
          onSave()
        }}
      >
        <PaneTitle>{title}</PaneTitle>
        <Fieldset
          disabled={!isEditing || busy || !canEdit}
          className="grid grid-cols-1 gap-x-8 gap-y-3 lg:grid-cols-[minmax(0,26rem)_minmax(0,1fr)]"
        >
          <FormGrid>
            <Label htmlFor="agency-employee-department" required>Bereich</Label>
            <Field error={fieldError('DepartmentId')}>
              <Select
                id="agency-employee-department"
                aria-required="true"
                aria-invalid={fieldError('DepartmentId') !== undefined}
                value={draft.departmentId}
                onChange={(event) => setDepartment(event.target.value)}
              >
                <option value="">(kein Bereich)</option>
                {!draftDepartmentListed && <option value={draft.departmentId}>{departmentLabel(draft.departmentId)}</option>}
                {activeDepartments.map((department) => (
                  <option key={department.id} value={department.id}>
                    {department.name}
                  </option>
                ))}
              </Select>
            </Field>
            <Label htmlFor="agency-employee-agency">Agentur</Label>
            <Field error={fieldError('AgencyId')}>
              <Select
                id="agency-employee-agency"
                aria-invalid={fieldError('AgencyId') !== undefined}
                value={draft.agencyId}
                onChange={(event) => set('agencyId', event.target.value)}
              >
                <option value="">(keine Agentur)</option>
                {!draftAgencyListed && <option value={draft.agencyId}>{currentAgencyLabel}</option>}
                {offeredAgencies.map((agency) => (
                  <option key={agency.id} value={agency.id}>
                    {agency.name || '(ohne Namen)'}
                  </option>
                ))}
              </Select>
            </Field>
            <Label htmlFor="agency-employee-agency-name">Agentur (Text)</Label>
            <Field error={fieldError('AgencyName')}>
              <TextInput
                id="agency-employee-agency-name"
                maxLength={agencyEmployeeLimits.agencyName}
                title="Freier Text zur Agentur; gilt in Listen, solange keine Agentur gewählt ist"
                aria-invalid={fieldError('AgencyName') !== undefined}
                value={draft.agencyName}
                onChange={(event) => set('agencyName', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-employee-name" required>Name</Label>
            <Field error={fieldError('Name')}>
              <TextInput
                id="agency-employee-name"
                maxLength={agencyEmployeeLimits.name}
                aria-required="true"
                aria-invalid={fieldError('Name') !== undefined}
                value={draft.name}
                onChange={(event) => set('name', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-employee-street">Strasse</Label>
            <Field error={fieldError('Street')}>
              <TextInput
                id="agency-employee-street"
                maxLength={agencyEmployeeLimits.street}
                aria-invalid={fieldError('Street') !== undefined}
                value={draft.street}
                onChange={(event) => set('street', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-employee-postal-code">PLZ</Label>
            <Field error={fieldError('PostalCode')}>
              <TextInput
                id="agency-employee-postal-code"
                className="max-w-32"
                maxLength={agencyEmployeeLimits.postalCode}
                aria-invalid={fieldError('PostalCode') !== undefined}
                value={draft.postalCode}
                onChange={(event) => set('postalCode', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-employee-city">Ort</Label>
            <Field error={fieldError('City')}>
              <TextInput
                id="agency-employee-city"
                maxLength={agencyEmployeeLimits.city}
                aria-invalid={fieldError('City') !== undefined}
                value={draft.city}
                onChange={(event) => set('city', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-employee-country">Land</Label>
            <Field error={fieldError('CountryId')}>
              <Select
                id="agency-employee-country"
                value={draft.countryId}
                onChange={(event) => set('countryId', event.target.value)}
              >
                <option value="">(kein Land)</option>
                {!draftCountryListed && <option value={draft.countryId}>{currentCountryLabel}</option>}
                {activeCountries.map((country) => (
                  <option key={country.id} value={country.id}>
                    {country.isoAlpha2 === '' ? country.name : `${country.name} (${country.isoAlpha2})`}
                  </option>
                ))}
              </Select>
            </Field>
            <Label htmlFor="agency-employee-phone-private">Telefon P</Label>
            <Field error={fieldError('PhonePrivate')}>
              <TextInput
                id="agency-employee-phone-private"
                type="tel"
                className="max-w-64"
                maxLength={agencyEmployeeLimits.phone}
                aria-invalid={fieldError('PhonePrivate') !== undefined}
                value={draft.phonePrivate}
                onChange={(event) => set('phonePrivate', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-employee-phone-business">Telefon G</Label>
            <Field error={fieldError('PhoneBusiness')}>
              <TextInput
                id="agency-employee-phone-business"
                type="tel"
                className="max-w-64"
                maxLength={agencyEmployeeLimits.phone}
                aria-invalid={fieldError('PhoneBusiness') !== undefined}
                value={draft.phoneBusiness}
                onChange={(event) => set('phoneBusiness', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-employee-function">Fähigkeit</Label>
            <Field error={fieldError('FunctionId')}>
              <Select
                id="agency-employee-function"
                aria-invalid={fieldError('FunctionId') !== undefined}
                value={draft.functionId}
                onChange={(event) => set('functionId', event.target.value)}
              >
                <option value="">(keine)</option>
                {!draftFunctionListed && <option value={draft.functionId}>{functionLabel(draft.functionId)}</option>}
                {offeredFunctions.map((entry) => (
                  <option key={entry.id} value={entry.id}>
                    {entry.name}
                  </option>
                ))}
              </Select>
            </Field>
            <Label htmlFor="agency-employee-license">Führerschein</Label>
            <Field error={fieldError('LicenseType')}>
              <Select
                id="agency-employee-license"
                aria-invalid={fieldError('LicenseType') !== undefined}
                value={draft.licenseType}
                onChange={(event) => set('licenseType', event.target.value)}
              >
                <option value="">(keiner)</option>
                {!draftLicenseListed && <option value={draft.licenseType}>{currentLicenseLabel}</option>}
                {offeredLicenseTypes.map((value) => (
                  <option key={value.id} value={String(value.number)}>
                    {value.name}
                  </option>
                ))}
              </Select>
            </Field>
            <span />
            <Checkbox
              id="agency-employee-active"
              fieldHeight
              title={isAdministrator ? undefined : '«Aktiv» schaltet nur ein Administrator.'}
              checked={draft.isActive}
              disabled={!isAdministrator}
              onChange={(checked) => set('isActive', checked)}
            >
              Aktiv
              {canEdit && !isAdministrator && <span className="text-xs text-ink-subtle">(nur Administrator)</span>}
            </Checkbox>
            <Label htmlFor="agency-employee-number">Mitarbeiter Nr.</Label>
            <TextInput id="agency-employee-number" className="max-w-64" readOnly value={employeeNumberText} />
            <span />
            <Checkbox id="agency-employee-internal" fieldHeight checked={draft.isInternal} onChange={(checked) => set('isInternal', checked)}>
              Agentur Intern
            </Checkbox>
          </FormGrid>
          <div className="flex min-h-48 flex-col">
            <Label htmlFor="agency-employee-remarks" stacked strong>
              Bemerkung
            </Label>
            <Textarea
              id="agency-employee-remarks"
              className="min-h-40 flex-1 resize-y"
              maxLength={agencyEmployeeLimits.remarks}
              aria-invalid={fieldError('Remarks') !== undefined}
              value={draft.remarks}
              onChange={(event) => set('remarks', event.target.value)}
            />
            {fieldError('Remarks') && <FieldError>{fieldError('Remarks')}</FieldError>}
          </div>
        </Fieldset>
        {/* Die sichtbare Schaltfläche zum Speichern steht in der Leiste oben. */}
        <button type="submit" hidden disabled={!canSave} />
      </form>

        {/* Die Zeiträume stehen ausserhalb des Formulars: Sie werden für sich gespeichert, wie beim Agenturfahrzeug. */}
        {selected.kind === 'employee' ? (
          <AgencyEmployeePeriodsPanel key={selected.employee.id} employeeId={selected.employee.id} canEdit={canEdit} />
        ) : (
          <section className="flex min-h-48 flex-col" aria-label="Zeiträume">
            <PaneTitle level={3} className="mb-1">
              Detail: verfügbar von – bis
            </PaneTitle>
            <p className="text-sm text-ink-subtle">
              {selected.kind === 'new'
                ? 'Die Zeiträume lassen sich erfassen, sobald der Agenturmitarbeiter gespeichert ist.'
                : selected.kind === 'loading' && !recordGone && !detailFailed
                  ? 'Lädt …'
                  : 'Kein Agenturmitarbeiter gewählt.'}
            </p>
          </section>
        )}
      </Panel>

      {hiddenEmployee && (
        <Banner tone="neutral" role="status">
          <p className="text-xs">
            Der gewählte Agenturmitarbeiter gehört zu einem anderen Bereich ({departmentLabel(hiddenEmployee.departmentId) || 'kein Bereich'}) und
            steht deshalb nicht in der Liste.
          </p>
        </Banner>
      )}

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th>Agentur</Th>
              <Th>Name</Th>
              <Th>Fähigkeit</Th>
              <Th className="w-28">Mitarbeiter Nr.</Th>
              {showDepartmentColumn && <Th>Bereich</Th>}
              <Th className="w-16">Aktiv</Th>
            </tr>
          </TableHead>
          <tbody>
            {visibleEmployees.map((employee) => {
              const isSelected = selection.kind === 'employee' && selection.id === employee.id
              return (
                <Tr key={employee.id} selected={isSelected} muted={!employee.isActive}>
                  <Td>{employee.agencyDisplayName}</Td>
                  <Td flush>
                    {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                    <CellButton selected={isSelected} onClick={() => select({ kind: 'employee', id: employee.id })}>
                      {employee.name || <span className="text-ink-subtle">(ohne Namen)</span>}
                    </CellButton>
                  </Td>
                  <Td>{functionLabel(employee.functionId)}</Td>
                  <Td>{employee.employeeNumber > 0 ? employee.employeeNumber : ''}</Td>
                  {showDepartmentColumn && <Td>{departmentLabel(employee.departmentId)}</Td>}
                  <Td>{employee.isActive ? 'Ja' : 'Nein'}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && !loadError && visibleEmployees.length === 0 && (
          <ListMessage>
            {employees.length === 0 ? 'Noch kein Agenturmitarbeiter erfasst.' : 'In diesem Bereich ist kein Agenturmitarbeiter erfasst.'}
          </ListMessage>
        )}
      </ScrollArea>
    </Screen>
  )
}
