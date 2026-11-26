import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  CellButton,
  Checkbox,
  Field,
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
import { type AgencyOption, agencyApi, agencyOptionsQueryKey } from '../agencies/agencyApi'
import { type ResourceFunctionOption, resourceFunctionApi, resourceFunctionOptionsQueryKey } from '../functions/resourceFunctionApi'
import { AgencyVehiclePeriodsPanel } from './AgencyVehiclePeriodsPanel'
import {
  type AgencyVehicle,
  type AgencyVehicleInput,
  agencyVehicleAgencyRules,
  agencyVehicleApi,
  agencyVehicleFunctionRules,
  agencyVehicleLimits,
  agencyVehicleOptionsQueryPrefix,
  agencyVehiclePeriodsQueryKey,
  agencyVehiclePeriodsQueryPrefix,
  agencyVehiclesQueryKey,
  agencyVehicleTypeGroups,
} from './agencyVehicleApi'

// Maske «Agenturfahrzeug» (Original: Context «TmpVehicle», Fenster «Agenturfahrzeug»).
// Oben links das Formular des gewählten Fahrzeugs, rechts seine Zeiträume (Liste «Detail»),
// darunter die Liste, wie im Original. Das Fahrzeug wird ausdrücklich gespeichert (Schaltfläche
// oder Ctrl+S); die Zeiträume speichert ihre eigene Liste sofort.
//
// Bereich: Das Original zeigt nur die Fahrzeuge des Bereichs des Benutzers und trägt diesen bei
// einem neuen Fahrzeug still ein (das Feld ist dort gesperrt). Hier ist der Bereich ein Feld des
// Fahrzeugs; die Liste ist auf den eigenen Bereich voreingestellt.
// Agentur: aus der Maske «Agentur Kontakt», nur Agenturen desselben Bereichs. Der freie
// Agenturname des Originals bleibt als eigenes Feld für Fahrzeuge ohne Agentur.
// Aktiv: Wie im Original ändert nur ein Administrator das Kennzeichen; für alle anderen ist das
// Feld gesperrt, ein neues Fahrzeug legen sie aktiv an.
// Nummer und Zeiträume: Die Nummer stammt aus derselben Folge wie die der Agenturmitarbeiter, und
// die Zeiträume werden in beiden Masken gleich bedient.

/** Berechtigung, die das Kennzeichen «Administrator» verleiht (wie in der Systemverwaltung). */
const administratorPermission = 'system.administrator'

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'vehicle'; id: string }

/**
 * Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. Fehlt der Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt nichts als gewählt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'vehicle'; vehicle: AgencyVehicle }

interface Draft {
  name: string
  /** Id der Agentur; leer = keine. */
  agencyId: string
  agencyName: string
  /** Id der Funktion (Fahrzeugtyp); leer = keine. */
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

const noVehicles: AgencyVehicle[] = []
const noDepartments: DepartmentOption[] = []
const noAgencies: AgencyOption[] = []
const noFunctions: ResourceFunctionOption[] = []
const noTypeValues: TypeValueItem[] = []
const noFieldErrors: FieldErrors = {}

/** Auch gelöschte Bereiche, damit der Verweis eines bestehenden Fahrzeugs beschriftet werden kann. */
const departmentOptionsParams = { includeDeleted: true } as const
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', departmentOptionsParams] as const

/** Auch nicht aktive Agenturen und Funktionen sowie gelöschte Typwerte, damit bestehende Verweise beschriftet bleiben. */
const agencyFilter = { includeInactive: true } as const
const functionFilter = { target: 'Vehicle', includeInactive: true } as const
const typeLookup = { order: 'Number', includeDeleted: true } as const

const functionRules: readonly string[] = agencyVehicleFunctionRules
const agencyRules: readonly string[] = agencyVehicleAgencyRules

/** Wert des Filters «Bereich» für «alle Bereiche». */
const allDepartments = ''

const emptyDraft = (departmentId: string): Draft => ({
  name: '',
  agencyId: '',
  agencyName: '',
  functionId: '',
  licenseType: '',
  isActive: true,
  isInternal: false,
  departmentId,
})

const draftOf = (vehicle: AgencyVehicle): Draft => ({
  name: vehicle.name,
  agencyId: vehicle.agencyId ?? '',
  agencyName: vehicle.agencyName,
  functionId: vehicle.functionId ?? '',
  licenseType: vehicle.licenseType === null ? '' : String(vehicle.licenseType),
  isActive: vehicle.isActive,
  isInternal: vehicle.isInternal,
  departmentId: vehicle.departmentId ?? '',
})

function resolve(selection: Selection, vehicles: readonly AgencyVehicle[]): Selected {
  if (selection.kind !== 'vehicle') {
    return selection
  }
  const vehicle = vehicles.find((entry) => entry.id === selection.id)
  return vehicle ? { kind: 'vehicle', vehicle } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'vehicle' ? `vehicle:${selected.vehicle.id}` : selected.kind)

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'vehicle' ? selected.vehicle.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag; ein neues Fahrzeug erhält den vorgegebenen Bereich. */
function startEditing(selected: Selected, newDepartmentId: string): Editing {
  const draft = selected.kind === 'vehicle' ? draftOf(selected.vehicle) : emptyDraft(newDepartmentId)
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const draftKeys = [
  'name',
  'agencyId',
  'agencyName',
  'functionId',
  'licenseType',
  'isActive',
  'isInternal',
  'departmentId',
] as const satisfies readonly (keyof Draft)[]

const hasChanges = (editing: Editing): boolean => draftKeys.some((key) => editing.draft[key] !== editing.original[key])

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Name und Bereich sind Pflicht,
 * eine neu gewählte Agentur gehört zum Bereich des Fahrzeugs. Die Längen begrenzen die
 * Eingabefelder.
 */
function checkDraft(editing: Editing, agenciesById: ReadonlyMap<string, AgencyOption>): FieldErrors {
  const { draft, original } = editing
  const errors: FieldErrors = {}
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte den Namen des Agenturfahrzeugs eingeben.'
  }
  if (draft.departmentId === '') {
    errors.DepartmentId = 'Bitte einen Bereich wählen.'
  }
  // Wie die API: geprüft wird nur, wenn sich Agentur oder Bereich ändern.
  const agencyOrDepartmentChanged = draft.agencyId !== original.agencyId || draft.departmentId !== original.departmentId
  const agency = draft.agencyId === '' ? undefined : agenciesById.get(draft.agencyId)
  if (agencyOrDepartmentChanged && agency && agency.departmentId !== null && draft.departmentId !== '' && agency.departmentId !== draft.departmentId) {
    errors.AgencyId = 'Die gewählte Agentur gehört zu einem anderen Bereich als das Agenturfahrzeug.'
  }
  return errors
}

/** Feldname der API (ohne «Data.») zu einem Feld des Formulars. */
const propertyOf: Record<keyof Draft, string> = {
  name: 'Name',
  agencyId: 'AgencyId',
  agencyName: 'AgencyName',
  functionId: 'FunctionId',
  licenseType: 'LicenseType',
  isActive: 'IsActive',
  isInternal: 'IsInternal',
  departmentId: 'DepartmentId',
}

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = {
  Name: 'agency-vehicle-name',
  DepartmentId: 'agency-vehicle-department',
  AgencyId: 'agency-vehicle-agency',
}

/** Reihenfolge der Liste wie in der API: nach Name, dann nach Nummer. */
const inListOrder = (a: AgencyVehicle, b: AgencyVehicle): number =>
  a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'accent' }) || a.number - b.number

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Das Fahrzeug, das geändert wird; `null` für ein neues. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: AgencyVehicleInput
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const nameOf = (vehicle: AgencyVehicle): string => vehicle.name || '(ohne Namen)'

export function AgencyVehiclesPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission, session } = useAuth()
  const canEdit = hasPermission('employee.agencyvehicles.edit')
  const canRemove = hasPermission('employee.agencyvehicles.delete')
  // «Aktiv» schaltet wie im Original nur ein Administrator; die API lehnt es von anderen ab.
  const isAdministrator = hasPermission(administratorPermission)
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: agencyVehiclesQueryKey,
    queryFn: agencyVehicleApi.list,
  })
  const vehicles = data ?? noVehicles

  // Auswahllisten der anderen Masken; sie verlangen nur eine Anmeldung.
  const departmentQuery = useQuery({
    queryKey: departmentOptionsQueryKey,
    queryFn: () => departmentsApi.options(departmentOptionsParams),
  })
  const agencyQuery = useQuery({
    queryKey: agencyOptionsQueryKey(agencyFilter),
    queryFn: () => agencyApi.options(agencyFilter),
  })
  const functionQuery = useQuery({
    queryKey: resourceFunctionOptionsQueryKey(functionFilter),
    queryFn: () => resourceFunctionApi.options(functionFilter),
  })
  const licenseQuery = useQuery({
    queryKey: typeLookupQueryKey(agencyVehicleTypeGroups.driverLicense, typeLookup),
    queryFn: () => typesApi.lookup(agencyVehicleTypeGroups.driverLicense, typeLookup),
  })
  const departments = departmentQuery.data ?? noDepartments
  const agencies = agencyQuery.data ?? noAgencies
  const functions = functionQuery.data ?? noFunctions
  const licenseTypes = licenseQuery.data ?? noTypeValues
  const listsFailed = departmentQuery.isError || agencyQuery.isError || functionQuery.isError || licenseQuery.isError

  const departmentsById = useMemo(() => new Map(departments.map((department) => [department.id, department])), [departments])
  const agenciesById = useMemo(() => new Map(agencies.map((agency) => [agency.id, agency])), [agencies])
  const functionsById = useMemo(() => new Map(functions.map((entry) => [entry.id, entry])), [functions])

  /** Beschriftung eines Bereichs; ein Verweis ohne Bereich in der Maske «Bereich» bleibt als solcher sichtbar. */
  const departmentLabel = (departmentId: string | null): string => {
    if (departmentId === null || departmentId === '') {
      return ''
    }
    const department = departmentsById.get(departmentId)
    if (!department) {
      return departmentQuery.data === undefined ? '…' : '(unbekannter Bereich)'
    }
    return department.isDeleted ? `${department.name} (gelöscht)` : department.name
  }

  /** Beschriftung einer Agentur; eine gelöschte Agentur steht nicht mehr in der Auswahlliste. */
  const agencyLabel = (agencyId: string): string => {
    if (agencyId === '') {
      return ''
    }
    const agency = agenciesById.get(agencyId)
    if (!agency) {
      return agencyQuery.data === undefined ? '…' : '(unbekannte Agentur)'
    }
    const name = agency.name || '(ohne Namen)'
    return agency.isActive ? name : `${name} (nicht aktiv)`
  }

  const functionLabel = (functionId: string | null): string => {
    if (functionId === null || functionId === '') {
      return ''
    }
    const entry = functionsById.get(functionId)
    if (!entry) {
      return functionQuery.data === undefined ? '…' : '(unbekannte Funktion)'
    }
    return entry.isActive ? entry.name : `${entry.name} (nicht aktiv)`
  }

  /** Spalte «Agentur» der Liste: die Agentur, sonst der freie Agenturname des Altsystems. */
  const agencyColumn = (vehicle: AgencyVehicle): string => (vehicle.agencyId === null ? vehicle.agencyName : agencyLabel(vehicle.agencyId))

  // Die Liste zeigt wie im Original zuerst die Fahrzeuge des eigenen Bereichs.
  const ownDepartmentId = session?.department?.id ?? allDepartments
  const [departmentFilter, setDepartmentFilter] = useState<string>(ownDepartmentId)
  /** Bereich, den ein neues Fahrzeug erhält: der gefilterte, sonst der eigene. */
  const newDepartmentId = departmentFilter !== allDepartments ? departmentFilter : ownDepartmentId

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }, ''))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, vehicles), [selection, vehicles])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'vehicle' && selected.kind === 'none'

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

  const isEditing = selected.kind !== 'none'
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
        // Ein neues Fahrzeug beginnt immer leer, mit dem jetzt geltenden Bereich.
        setEditing(startEditing({ kind: 'new' }, newDepartmentId))
      } else {
        // Auch wenn derselbe Eintrag erneut gewählt wird, sind die Eingaben damit verworfen.
        discardChanges()
      }
      setSelection(next)
    },
    [isDirty, discardChanges, newDepartmentId],
  )

  /** Auswahllisten anderer Masken beruhen auf denselben Fahrzeugen und gelten nach einer Änderung als veraltet. */
  const invalidateDerived = () => {
    void queryClient.invalidateQueries({ queryKey: agencyVehicleOptionsQueryPrefix })
    void queryClient.invalidateQueries({ queryKey: [...agencyVehiclePeriodsQueryPrefix, 'range'] })
  }

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob): Promise<AgencyVehicle> =>
      id === null ? agencyVehicleApi.create(input) : agencyVehicleApi.update(id, version, input),
    onSuccess: (vehicle) => {
      queryClient.setQueryData<AgencyVehicle[]>(agencyVehiclesQueryKey, (list = []) =>
        [...list.filter((entry) => entry.id !== vehicle.id), vehicle].sort(inListOrder),
      )
      invalidateDerived()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'vehicle', id: vehicle.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'vehicle', vehicle }, ''))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await agencyVehicleApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<AgencyVehicle[]>(agencyVehiclesQueryKey, (list = []) => list.filter((entry) => entry.id !== id))
      queryClient.removeQueries({ queryKey: agencyVehiclePeriodsQueryKey(id) })
      invalidateDerived()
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
    const values = editing.draft
    const errors = checkDraft(editing, agenciesById)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
      return
    }
    startSave({
      id: selected.kind === 'vehicle' ? selected.vehicle.id : null,
      version: editing.version,
      input: {
        name: values.name.trim(),
        agencyId: values.agencyId === '' ? null : values.agencyId,
        agencyName: values.agencyName.trim(),
        functionId: values.functionId === '' ? null : values.functionId,
        licenseType: values.licenseType === '' ? null : Number(values.licenseType),
        isActive: values.isActive,
        isInternal: values.isInternal,
        departmentId: values.departmentId === '' ? null : values.departmentId,
      },
    })
  }, [canSave, selected, editing, agenciesById, startSave])

  const onDelete = () => {
    if (selected.kind !== 'vehicle' || !canDelete) {
      return
    }
    if (window.confirm(`Soll das Agenturfahrzeug «${nameOf(selected.vehicle)}» gelöscht werden?`)) {
      remove.mutate({ id: selected.vehicle.id, version: editing.version })
    }
  }

  const refetchLists = () => {
    void departmentQuery.refetch()
    void agencyQuery.refetch()
    void functionQuery.refetch()
    void licenseQuery.refetch()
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
    refetchLists()
    if (selected.kind === 'vehicle') {
      void queryClient.invalidateQueries({ queryKey: agencyVehiclePeriodsQueryKey(selected.vehicle.id) })
    }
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

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, [key]: value } }))
    // Die eigene Meldung zu diesem Feld gilt für die alte Eingabe.
    const property = propertyOf[key]
    if (fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }

  /** Meldung der API zu einer Geschäftsregel, die zu einem Feld gehört. */
  const ruleMessage = (rules: readonly string[]): string | undefined =>
    error?.details.find((detail) => detail.rule !== undefined && rules.includes(detail.rule))?.message
  /** Meldung zu einem Feld: die eigene Prüfung, sonst die der API (dort beginnt der Feldname mit «Data.»). */
  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(`Data.${property}`) ?? error?.messageFor(property)
  const agencyError = fieldError('AgencyId') ?? ruleMessage(agencyRules)
  const functionError = fieldError('FunctionId') ?? ruleMessage(functionRules)

  // Auswahl des Bereichs: wie im Original die aktiven Bereiche, die disponieren. Verweist das
  // Fahrzeug auf einen anderen Bereich, bleibt er als eigener Eintrag wählbar – sonst ginge er beim
  // Speichern still verloren. Der Filter der Liste bietet alle aktiven Bereiche an.
  const activeDepartments = departments.filter((department) => !department.isDeleted)
  const schedulingDepartments = activeDepartments.filter((department) => department.isSchedulingDepartment)
  const draftDepartmentListed = draft.departmentId === '' || schedulingDepartments.some((department) => department.id === draft.departmentId)
  const filterDepartmentListed = departmentFilter === allDepartments || activeDepartments.some((department) => department.id === departmentFilter)

  // Agentur: die aktiven Agenturen des Bereichs des Fahrzeugs (und solche ohne Bereich); die
  // gespeicherte bleibt wählbar. Dasselbe gilt für Funktion und Führerschein.
  const offeredAgencies = agencies.filter(
    (agency) => agency.isActive && (draft.departmentId === '' || agency.departmentId === null || agency.departmentId === draft.departmentId),
  )
  const draftAgencyListed = draft.agencyId === '' || offeredAgencies.some((agency) => agency.id === draft.agencyId)
  const offeredFunctions = functions.filter((entry) => entry.isActive)
  const draftFunctionListed = draft.functionId === '' || offeredFunctions.some((entry) => entry.id === draft.functionId)
  const offeredLicenseTypes = licenseTypes.filter((value) => !value.isDeleted)
  const draftLicenseListed = draft.licenseType === '' || offeredLicenseTypes.some((value) => String(value.number) === draft.licenseType)
  const draftLicenseLabel = (): string => {
    const known = licenseTypes.find((value) => String(value.number) === draft.licenseType)
    if (known) {
      return `${known.name} (gelöscht)`
    }
    return licenseQuery.data === undefined ? '…' : `(unbekannter Wert ${draft.licenseType})`
  }

  const visibleVehicles = useMemo(
    () => (departmentFilter === allDepartments ? vehicles : vehicles.filter((vehicle) => vehicle.departmentId === departmentFilter)),
    [vehicles, departmentFilter],
  )
  const showDepartmentColumn = departmentFilter === allDepartments
  /** Das gewählte Fahrzeug gehört nicht zum gefilterten Bereich und steht deshalb nicht in der Liste. */
  const hiddenVehicle =
    selected.kind === 'vehicle' && !visibleVehicles.some((vehicle) => vehicle.id === selected.vehicle.id) ? selected.vehicle : null

  const title =
    selected.kind === 'new' ? 'Neues Agenturfahrzeug'
    : selected.kind === 'vehicle' ? `${selected.vehicle.number} ${nameOf(selected.vehicle)}`
    : 'Kein Agenturfahrzeug gewählt'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Agenturfahrzeug</ScreenTitle>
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
        <Label htmlFor="agency-vehicle-filter-department" className="ml-4 mr-1">
          Bereich
        </Label>
        <Select
          id="agency-vehicle-filter-department"
          className="w-56"
          title="Liste auf die Agenturfahrzeuge eines Bereichs beschränken"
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
          {error?.isConflict && !outdated && selected.kind === 'vehicle' && (
            <BannerAction onClick={reload}>
              Aktuellen Stand laden (Eingaben verwerfen)
            </BannerAction>
          )}
        </Banner>
      )}

      {listsFailed && (
        <Banner tone="warning" role="alert" action={<BannerAction onClick={refetchLists}>Erneut laden</BannerAction>}>
          <p>
            <span className="font-medium">Nicht alle Auswahllisten (Bereich, Agentur, Funktion, Führerschein) konnten geladen werden.</span>{' '}
            Die Auswahl ist unvollständig.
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
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => setSelection({ kind: 'none' })}>Schliessen</BannerAction>}>
          <p className="font-medium">Der gewählte Datensatz ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      <Panel className="grid grid-cols-1 gap-x-8 gap-y-3 lg:grid-cols-[minmax(0,28rem)_minmax(0,1fr)]">
        <form
          onSubmit={(event) => {
            event.preventDefault()
            onSave()
          }}
        >
          <PaneTitle>{title}</PaneTitle>
          <FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit}>
            <Label htmlFor="agency-vehicle-department" required>Bereich</Label>
            <Field error={fieldError('DepartmentId')}>
              <Select
                id="agency-vehicle-department"
                aria-required="true"
                aria-invalid={fieldError('DepartmentId') !== undefined}
                value={draft.departmentId}
                onChange={(event) => set('departmentId', event.target.value)}
              >
                <option value="">(kein Bereich)</option>
                {!draftDepartmentListed && <option value={draft.departmentId}>{departmentLabel(draft.departmentId)}</option>}
                {schedulingDepartments.map((department) => (
                  <option key={department.id} value={department.id}>
                    {department.name}
                  </option>
                ))}
              </Select>
            </Field>
            <Label htmlFor="agency-vehicle-agency">Agentur</Label>
            <Field error={agencyError}>
              <Select
                id="agency-vehicle-agency"
                aria-invalid={agencyError !== undefined}
                value={draft.agencyId}
                onChange={(event) => set('agencyId', event.target.value)}
              >
                <option value="">(keine Agentur)</option>
                {!draftAgencyListed && <option value={draft.agencyId}>{agencyLabel(draft.agencyId)}</option>}
                {offeredAgencies.map((agency) => (
                  <option key={agency.id} value={agency.id}>
                    {agency.name || '(ohne Namen)'}
                  </option>
                ))}
              </Select>
            </Field>
            <Label htmlFor="agency-vehicle-agency-name">Agenturname</Label>
            <Field error={fieldError('AgencyName')}>
              <TextInput
                id="agency-vehicle-agency-name"
                maxLength={agencyVehicleLimits.agencyName}
                title="Freier Agenturname für Fahrzeuge ohne Agentur aus der Maske «Agentur Kontakt»"
                aria-invalid={fieldError('AgencyName') !== undefined}
                value={draft.agencyName}
                onChange={(event) => set('agencyName', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-vehicle-name" required>Name</Label>
            <Field error={fieldError('Name')}>
              <TextInput
                id="agency-vehicle-name"
                maxLength={agencyVehicleLimits.name}
                aria-required="true"
                aria-invalid={fieldError('Name') !== undefined}
                value={draft.name}
                onChange={(event) => set('name', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-vehicle-function">Funktion</Label>
            <Field error={functionError}>
              <Select
                id="agency-vehicle-function"
                aria-invalid={functionError !== undefined}
                value={draft.functionId}
                onChange={(event) => set('functionId', event.target.value)}
              >
                <option value="">(keine Funktion)</option>
                {!draftFunctionListed && <option value={draft.functionId}>{functionLabel(draft.functionId)}</option>}
                {offeredFunctions.map((entry) => (
                  <option key={entry.id} value={entry.id}>
                    {entry.name}
                  </option>
                ))}
              </Select>
            </Field>
            <Label htmlFor="agency-vehicle-license">Führerschein</Label>
            <Field error={fieldError('LicenseType')}>
              <Select
                id="agency-vehicle-license"
                aria-invalid={fieldError('LicenseType') !== undefined}
                value={draft.licenseType}
                onChange={(event) => set('licenseType', event.target.value)}
              >
                <option value="">(kein Führerschein)</option>
                {!draftLicenseListed && <option value={draft.licenseType}>{draftLicenseLabel()}</option>}
                {offeredLicenseTypes.map((value) => (
                  <option key={value.id} value={String(value.number)}>
                    {value.name}
                  </option>
                ))}
              </Select>
            </Field>
            <span />
            <Checkbox
              id="agency-vehicle-active"
              fieldHeight
              title={isAdministrator ? undefined : '«Aktiv» schaltet nur ein Administrator.'}
              checked={draft.isActive}
              disabled={!isAdministrator}
              onChange={(checked) => set('isActive', checked)}
            >
              Aktiv
              {canEdit && !isAdministrator && <span className="text-xs text-ink-subtle">(nur Administrator)</span>}
            </Checkbox>
            <span />
            <Checkbox id="agency-vehicle-internal" fieldHeight checked={draft.isInternal} onChange={(checked) => set('isInternal', checked)}>
              Agentur intern
            </Checkbox>
          </FormGrid>
          {/* Die sichtbare Schaltfläche zum Speichern steht in der Leiste oben. */}
          <button type="submit" hidden disabled={!canSave} />
        </form>

        {/* Die Zeiträume stehen ausserhalb des Formulars: Sie werden für sich gespeichert. */}
        {selected.kind === 'vehicle' ? (
          <AgencyVehiclePeriodsPanel key={selected.vehicle.id} vehicleId={selected.vehicle.id} canEdit={canEdit} />
        ) : (
          <section className="flex min-h-48 flex-col" aria-label="Zeiträume">
            <PaneTitle level={3} className="mb-1">
              Detail: verfügbar von – bis
            </PaneTitle>
            <p className="text-sm text-ink-subtle">
              {selected.kind === 'new'
                ? 'Die Zeiträume lassen sich erfassen, sobald das Agenturfahrzeug gespeichert ist.'
                : 'Kein Agenturfahrzeug gewählt.'}
            </p>
          </section>
        )}
      </Panel>

      {hiddenVehicle && (
        <Banner tone="neutral" role="status">
          <p className="text-xs">
            Das gewählte Agenturfahrzeug gehört zu einem anderen Bereich ({departmentLabel(hiddenVehicle.departmentId) || 'kein Bereich'}) und steht
            deshalb nicht in der Liste.
          </p>
        </Banner>
      )}

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th className="w-28">Nummer</Th>
              <Th>Agentur</Th>
              <Th>Name</Th>
              <Th>Funktion</Th>
              {showDepartmentColumn && <Th>Bereich</Th>}
              <Th className="w-28">Agentur intern</Th>
              <Th className="w-16">Aktiv</Th>
            </tr>
          </TableHead>
          <tbody>
            {visibleVehicles.map((vehicle) => {
              const isSelected = selected.kind === 'vehicle' && selected.vehicle.id === vehicle.id
              return (
                <Tr key={vehicle.id} selected={isSelected} muted={!vehicle.isActive}>
                  <Td flush>
                    {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                    <CellButton selected={isSelected} onClick={() => select({ kind: 'vehicle', id: vehicle.id })}>
                      {vehicle.number}
                    </CellButton>
                  </Td>
                  <Td>{agencyColumn(vehicle)}</Td>
                  <Td>{vehicle.name || <span className="text-ink-subtle">(ohne Namen)</span>}</Td>
                  <Td>{functionLabel(vehicle.functionId)}</Td>
                  {showDepartmentColumn && <Td>{departmentLabel(vehicle.departmentId)}</Td>}
                  <Td>{vehicle.isInternal ? 'Ja' : 'Nein'}</Td>
                  <Td>{vehicle.isActive ? 'Ja' : 'Nein'}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && !loadError && visibleVehicles.length === 0 && (
          <ListMessage>
            {vehicles.length === 0 ? 'Noch kein Agenturfahrzeug erfasst.' : 'In diesem Bereich ist kein Agenturfahrzeug erfasst.'}
          </ListMessage>
        )}
      </ScrollArea>
    </Screen>
  )
}
