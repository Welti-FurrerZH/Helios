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
import {
  type Agency,
  type AgencyInput,
  agenciesQueryKey,
  agencyApi,
  agencyContactQueryPrefix,
  agencyLimits,
  agencyOptionsQueryPrefix,
} from './agencyApi'

// Maske «Agentur Kontakt» (Original: Context «TmpResourceGroup», Fenster «Agentur»).
// Oben das Formular der gewählten Agentur (links Anschrift und Kontakt, rechts der Text der
// Bestell-Mail), darunter die Liste, wie im Original. Gespeichert wird ausdrücklich
// (Schaltfläche oder Ctrl+S).
//
// Bereich: Das Original zeigt nur die Agenturen des Bereichs des Benutzers und trägt diesen bei
// einer neuen Agentur still ein. Hier ist der Bereich ein Feld der Agentur; die Liste ist auf den
// eigenen Bereich voreingestellt und lässt sich auf einen anderen oder auf alle umstellen.
// Land: aus den Ländern des Moduls Adresse; gespeichert wird die Id.
// E-Mail Text: im Original formatierter Text (RTF), hier reiner Text.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'agency'; id: string }

/**
 * Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. Fehlt der Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt nichts als gewählt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'agency'; agency: Agency }

interface Draft {
  name: string
  contactName: string
  street: string
  postalCode: string
  city: string
  /** Id des Landes; leer = kein Land. */
  countryId: string
  phone: string
  fax: string
  email: string
  mailText: string
  /** «HH:mm»; leer = keine Versandzeit. */
  sendTime: string
  isActive: boolean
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

const noAgencies: Agency[] = []
const noDepartments: DepartmentOption[] = []
const noCountries: CountryOption[] = []
const noFieldErrors: FieldErrors = {}

/** Auch gelöschte Bereiche, damit der Verweis einer bestehenden Agentur beschriftet werden kann. */
const departmentOptionsParams = { includeDeleted: true } as const
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', departmentOptionsParams] as const

/** Auch gelöschte Länder, damit der Verweis einer bestehenden Agentur beschriftet werden kann. */
const countryListKey = countriesQueryKey('de', true)

/** Wert des Filters «Bereich» für «alle Bereiche». */
const allDepartments = ''

/** Versandzeiten zur Auswahl: wie im Original in Schritten von einer Viertelstunde. */
const sendTimes: readonly string[] = Array.from({ length: 96 }, (_, index) => {
  const hours = String(Math.floor(index / 4)).padStart(2, '0')
  const minutes = String((index % 4) * 15).padStart(2, '0')
  return `${hours}:${minutes}`
})

const emptyDraft = (departmentId: string): Draft => ({
  name: '',
  contactName: '',
  street: '',
  postalCode: '',
  city: '',
  countryId: '',
  phone: '',
  fax: '',
  email: '',
  mailText: '',
  sendTime: '',
  isActive: true,
  departmentId,
})

const draftOf = (agency: Agency): Draft => ({
  name: agency.name,
  contactName: agency.contactName,
  street: agency.street,
  postalCode: agency.postalCode,
  city: agency.city,
  countryId: agency.countryId ?? '',
  phone: agency.phone,
  fax: agency.fax,
  email: agency.email,
  mailText: agency.mailText,
  sendTime: agency.sendTime ?? '',
  isActive: agency.isActive,
  departmentId: agency.departmentId ?? '',
})

function resolve(selection: Selection, agencies: readonly Agency[]): Selected {
  if (selection.kind !== 'agency') {
    return selection
  }
  const agency = agencies.find((entry) => entry.id === selection.id)
  return agency ? { kind: 'agency', agency } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'agency' ? `agency:${selected.agency.id}` : selected.kind)

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'agency' ? selected.agency.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag; eine neue Agentur erhält den vorgegebenen Bereich. */
function startEditing(selected: Selected, newDepartmentId: string): Editing {
  const draft = selected.kind === 'agency' ? draftOf(selected.agency) : emptyDraft(newDepartmentId)
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const draftKeys = [
  'name',
  'contactName',
  'street',
  'postalCode',
  'city',
  'countryId',
  'phone',
  'fax',
  'email',
  'mailText',
  'sendTime',
  'isActive',
  'departmentId',
] as const satisfies readonly (keyof Draft)[]

const hasChanges = (editing: Editing): boolean => draftKeys.some((key) => editing.draft[key] !== editing.original[key])

/** Prüft die Form einer Adresse wie die API: `name@domäne.tld`, ohne Leerraum und ohne Namenszusatz. */
function isEmailAddress(address: string): boolean {
  const at = address.indexOf('@')
  if (at <= 0 || at !== address.lastIndexOf('@') || at === address.length - 1) {
    return false
  }
  const domain = address.slice(at + 1)
  if (domain.startsWith('.') || domain.endsWith('.') || !domain.includes('.')) {
    return false
  }
  return !/[\s<>()":]/.test(address)
}

/** Die einzelnen Empfänger eines Eingabetexts (getrennt mit Strichpunkt oder Komma). */
const recipientsOf = (email: string): string[] =>
  email
    .split(/[;,]/)
    .map((address) => address.trim())
    .filter((address) => address !== '')

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Name und Bereich sind Pflicht,
 * die Empfänger müssen wie E-Mail-Adressen aussehen. Die Längen begrenzen die Eingabefelder; den
 * eindeutigen Namen prüft die API.
 */
function checkDraft(draft: Draft): FieldErrors {
  const errors: FieldErrors = {}
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte den Namen der Agentur eingeben.'
  }
  if (draft.departmentId === '') {
    errors.DepartmentId = 'Bitte einen Bereich wählen.'
  }
  if (!recipientsOf(draft.email).every(isEmailAddress)) {
    errors.Email = 'Die E-Mail-Adresse ist ungültig. Mehrere Adressen werden mit Strichpunkt getrennt.'
  }
  return errors
}

/** Feldname der API (ohne «Data.») zu einem Feld des Formulars. */
const propertyOf: Record<keyof Draft, string> = {
  name: 'Name',
  contactName: 'ContactName',
  street: 'Street',
  postalCode: 'PostalCode',
  city: 'City',
  countryId: 'CountryId',
  phone: 'Phone',
  fax: 'Fax',
  email: 'Email',
  mailText: 'MailText',
  sendTime: 'SendTime',
  isActive: 'IsActive',
  departmentId: 'DepartmentId',
}

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = {
  Name: 'agency-name',
  DepartmentId: 'agency-department',
  Email: 'agency-email',
}

/** Reihenfolge der Liste wie in der API: nach Name. */
const inListOrder = (a: Agency, b: Agency): number => a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'accent' })

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Die Agentur, die geändert wird; `null` für eine neue. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: AgencyInput
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

export function AgenciesPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission, session } = useAuth()
  const canEdit = hasPermission('employee.agencies.edit')
  const canRemove = hasPermission('employee.agencies.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: agenciesQueryKey,
    queryFn: agencyApi.list,
  })
  const agencies = data ?? noAgencies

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
  const countriesById = useMemo(() => new Map(countries.map((country) => [country.id, country])), [countries])

  const countryLabel = (countryId: string): string => {
    if (countryId === '') {
      return ''
    }
    const country = countriesById.get(countryId)
    if (!country) {
      return countryData === undefined ? '…' : '(unbekanntes Land)'
    }
    return country.isDeleted ? `${country.name} (gelöscht)` : country.name
  }

  // Die Liste zeigt wie im Original zuerst die Agenturen des eigenen Bereichs.
  const ownDepartmentId = session?.department?.id ?? allDepartments
  const [departmentFilter, setDepartmentFilter] = useState<string>(ownDepartmentId)
  /** Bereich, den eine neue Agentur erhält: der gefilterte, sonst der eigene. */
  const newDepartmentId = departmentFilter !== allDepartments ? departmentFilter : ownDepartmentId

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }, ''))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, agencies), [selection, agencies])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'agency' && selected.kind === 'none'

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
        // Eine neue Agentur beginnt immer leer, mit dem jetzt geltenden Bereich.
        setEditing(startEditing({ kind: 'new' }, newDepartmentId))
      } else {
        // Auch wenn derselbe Eintrag erneut gewählt wird, sind die Eingaben damit verworfen.
        discardChanges()
      }
      setSelection(next)
    },
    [isDirty, discardChanges, newDepartmentId],
  )

  /** Auswahllisten und Kontakte anderer Masken beruhen auf denselben Agenturen und gelten nach einer Änderung als veraltet. */
  const invalidateDerived = () => {
    void queryClient.invalidateQueries({ queryKey: agencyOptionsQueryPrefix })
    void queryClient.invalidateQueries({ queryKey: agencyContactQueryPrefix })
  }

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob): Promise<Agency> =>
      id === null ? agencyApi.create(input) : agencyApi.update(id, version, input),
    onSuccess: (agency) => {
      queryClient.setQueryData<Agency[]>(agenciesQueryKey, (list = []) =>
        [...list.filter((entry) => entry.id !== agency.id), agency].sort(inListOrder),
      )
      invalidateDerived()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'agency', id: agency.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'agency', agency }, ''))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await agencyApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<Agency[]>(agenciesQueryKey, (list = []) => list.filter((entry) => entry.id !== id))
      invalidateDerived()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'agency' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass eine Agentur gewählt oder neu ist.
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
      id: selected.kind === 'agency' ? selected.agency.id : null,
      version: editing.version,
      input: {
        name: values.name.trim(),
        contactName: values.contactName.trim(),
        street: values.street.trim(),
        postalCode: values.postalCode.trim(),
        city: values.city.trim(),
        countryId: values.countryId === '' ? null : values.countryId,
        phone: values.phone.trim(),
        fax: values.fax.trim(),
        email: recipientsOf(values.email).join('; '),
        mailText: values.mailText,
        sendTime: values.sendTime === '' ? null : values.sendTime,
        isActive: values.isActive,
        departmentId: values.departmentId === '' ? null : values.departmentId,
      },
    })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'agency' || !canDelete) {
      return
    }
    const label = selected.agency.name || '(ohne Namen)'
    if (window.confirm(`Soll die Agentur «${label}» gelöscht werden?`)) {
      remove.mutate({ id: selected.agency.id, version: editing.version })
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
      // Eine neue, noch nicht gespeicherte Agentur besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetch()
    void refetchDepartments()
    void refetchCountries()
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
  /** Meldung zu einem Feld: die eigene Prüfung, sonst die der API (dort beginnt der Feldname mit «Data.»). */
  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(`Data.${property}`) ?? error?.messageFor(property)

  // Auswahl des Bereichs: die aktiven Bereiche. Verweist die Agentur auf einen Bereich, den es dort
  // nicht (mehr) gibt, bleibt er als eigener Eintrag wählbar – sonst ginge er beim Speichern still verloren.
  const activeDepartments = departments.filter((department) => !department.isDeleted)
  const draftDepartmentListed = draft.departmentId === '' || activeDepartments.some((department) => department.id === draft.departmentId)
  const filterDepartmentListed = departmentFilter === allDepartments || activeDepartments.some((department) => department.id === departmentFilter)

  // Dasselbe für das Land und die Versandzeit (Altdaten können eine Zeit ausserhalb des Rasters tragen).
  const activeCountries = countries.filter((country) => !country.isDeleted)
  const draftCountryListed = draft.countryId === '' || activeCountries.some((country) => country.id === draft.countryId)
  const draftSendTimeListed = draft.sendTime === '' || sendTimes.includes(draft.sendTime)

  const visibleAgencies = useMemo(
    () => (departmentFilter === allDepartments ? agencies : agencies.filter((agency) => agency.departmentId === departmentFilter)),
    [agencies, departmentFilter],
  )
  const showDepartmentColumn = departmentFilter === allDepartments
  /** Die gewählte Agentur gehört nicht zum gefilterten Bereich und steht deshalb nicht in der Liste. */
  const hiddenAgency =
    selected.kind === 'agency' && !visibleAgencies.some((agency) => agency.id === selected.agency.id) ? selected.agency : null

  const title =
    selected.kind === 'new' ? 'Neue Agentur'
    : selected.kind === 'agency' ? selected.agency.name || '(ohne Namen)'
    : 'Keine Agentur gewählt'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Agentur Kontakt</ScreenTitle>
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
        <Label htmlFor="agency-filter-department" className="ml-4 mr-1">
          Bereich
        </Label>
        <Select
          id="agency-filter-department"
          className="w-56"
          title="Liste auf die Agenturen eines Bereichs beschränken"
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
          {error?.isConflict && !outdated && selected.kind === 'agency' && (
            <BannerAction onClick={reload}>
              Aktuellen Stand laden (Eingaben verwerfen)
            </BannerAction>
          )}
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

      <Panel
        as="form"
        onSubmit={(event) => {
          event.preventDefault()
          onSave()
        }}
      >
        <PaneTitle>{title}</PaneTitle>
        <Fieldset disabled={!isEditing || busy || !canEdit} className="grid grid-cols-1 gap-x-8 gap-y-3 lg:grid-cols-[minmax(0,28rem)_minmax(0,1fr)]">
          <FormGrid>
            <Label htmlFor="agency-name" required>Agentur</Label>
            <Field error={fieldError('Name')}>
              <TextInput
                id="agency-name"
                maxLength={agencyLimits.name}
                aria-required="true"
                aria-invalid={fieldError('Name') !== undefined}
                value={draft.name}
                onChange={(event) => set('name', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-contact">Name</Label>
            <Field error={fieldError('ContactName')}>
              <TextInput
                id="agency-contact"
                maxLength={agencyLimits.contactName}
                aria-invalid={fieldError('ContactName') !== undefined}
                value={draft.contactName}
                onChange={(event) => set('contactName', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-street">Strasse</Label>
            <Field error={fieldError('Street')}>
              <TextInput
                id="agency-street"
                maxLength={agencyLimits.street}
                aria-invalid={fieldError('Street') !== undefined}
                value={draft.street}
                onChange={(event) => set('street', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-postal-code">PLZ</Label>
            <Field error={fieldError('PostalCode')}>
              <TextInput
                id="agency-postal-code"
                className="max-w-32"
                maxLength={agencyLimits.postalCode}
                aria-invalid={fieldError('PostalCode') !== undefined}
                value={draft.postalCode}
                onChange={(event) => set('postalCode', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-city">Ort</Label>
            <Field error={fieldError('City')}>
              <TextInput
                id="agency-city"
                maxLength={agencyLimits.city}
                aria-invalid={fieldError('City') !== undefined}
                value={draft.city}
                onChange={(event) => set('city', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-country">Land</Label>
            <Field error={fieldError('CountryId')}>
              <Select id="agency-country" value={draft.countryId} onChange={(event) => set('countryId', event.target.value)}>
                <option value="">(kein Land)</option>
                {!draftCountryListed && <option value={draft.countryId}>{countryLabel(draft.countryId)}</option>}
                {activeCountries.map((country) => (
                  <option key={country.id} value={country.id}>
                    {country.isoAlpha2 === '' ? country.name : `${country.name} (${country.isoAlpha2})`}
                  </option>
                ))}
              </Select>
            </Field>
            <Label htmlFor="agency-phone">Telefon G</Label>
            <Field error={fieldError('Phone')}>
              <TextInput
                id="agency-phone"
                type="tel"
                className="max-w-64"
                maxLength={agencyLimits.phone}
                aria-invalid={fieldError('Phone') !== undefined}
                value={draft.phone}
                onChange={(event) => set('phone', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-fax">Telefax</Label>
            <Field error={fieldError('Fax')}>
              <TextInput
                id="agency-fax"
                type="tel"
                className="max-w-64"
                maxLength={agencyLimits.fax}
                aria-invalid={fieldError('Fax') !== undefined}
                value={draft.fax}
                onChange={(event) => set('fax', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-email">E-Mail</Label>
            <Field error={fieldError('Email')}>
              <TextInput
                id="agency-email"
                maxLength={agencyLimits.email}
                inputMode="email"
                autoComplete="off"
                title="Empfänger der Bestellungen; mehrere Adressen mit Strichpunkt trennen"
                aria-invalid={fieldError('Email') !== undefined}
                value={draft.email}
                onChange={(event) => set('email', event.target.value)}
              />
            </Field>
            <Label htmlFor="agency-send-time">Versandzeit</Label>
            <Field error={fieldError('SendTime')}>
              <Select
                id="agency-send-time"
                className="max-w-32"
                value={draft.sendTime}
                onChange={(event) => set('sendTime', event.target.value)}
              >
                <option value="">(keine)</option>
                {!draftSendTimeListed && <option value={draft.sendTime}>{draft.sendTime}</option>}
                {sendTimes.map((time) => (
                  <option key={time} value={time}>
                    {time}
                  </option>
                ))}
              </Select>
            </Field>
            <Label htmlFor="agency-department" required>Bereich</Label>
            <Field error={fieldError('DepartmentId')}>
              <Select
                id="agency-department"
                aria-required="true"
                aria-invalid={fieldError('DepartmentId') !== undefined}
                value={draft.departmentId}
                onChange={(event) => set('departmentId', event.target.value)}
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
            <span />
            <Checkbox id="agency-active" fieldHeight checked={draft.isActive} onChange={(checked) => set('isActive', checked)}>
              Aktiv
            </Checkbox>
          </FormGrid>
          <div className="flex min-h-48 flex-col">
            <Label htmlFor="agency-mail-text" stacked strong>
              E-Mail Text
            </Label>
            <Textarea
              id="agency-mail-text"
              className="min-h-40 flex-1 resize-y"
              maxLength={agencyLimits.mailText}
              aria-invalid={fieldError('MailText') !== undefined}
              value={draft.mailText}
              onChange={(event) => set('mailText', event.target.value)}
            />
            {fieldError('MailText') && <FieldError>{fieldError('MailText')}</FieldError>}
          </div>
        </Fieldset>
        {/* Die sichtbare Schaltfläche zum Speichern steht in der Leiste oben. */}
        <button type="submit" hidden disabled={!canSave} />
      </Panel>

      {hiddenAgency && (
        <Banner tone="neutral" role="status">
          <p className="text-xs">
            Die gewählte Agentur gehört zu einem anderen Bereich ({departmentLabel(hiddenAgency.departmentId) || 'kein Bereich'}) und steht deshalb
            nicht in der Liste.
          </p>
        </Banner>
      )}

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th>Agentur</Th>
              <Th>Name</Th>
              <Th>Strasse</Th>
              <Th className="w-20">PLZ</Th>
              <Th className="w-36">Ort</Th>
              <Th className="w-36">Telefon G</Th>
              <Th>E-Mail</Th>
              <Th className="w-24">Versandzeit</Th>
              {showDepartmentColumn && <Th>Bereich</Th>}
              <Th className="w-16">Aktiv</Th>
            </tr>
          </TableHead>
          <tbody>
            {visibleAgencies.map((agency) => {
              const isSelected = selected.kind === 'agency' && selected.agency.id === agency.id
              return (
                <Tr key={agency.id} selected={isSelected} muted={!agency.isActive}>
                  <Td flush>
                    {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                    <CellButton selected={isSelected} onClick={() => select({ kind: 'agency', id: agency.id })}>
                      {agency.name || <span className="text-ink-subtle">(ohne Namen)</span>}
                    </CellButton>
                  </Td>
                  <Td>{agency.contactName}</Td>
                  <Td>{agency.street}</Td>
                  <Td>{agency.postalCode}</Td>
                  <Td>{agency.city}</Td>
                  <Td>{agency.phone}</Td>
                  <Td>{agency.email}</Td>
                  <Td>{agency.sendTime ?? ''}</Td>
                  {showDepartmentColumn && <Td>{departmentLabel(agency.departmentId)}</Td>}
                  <Td>{agency.isActive ? 'Ja' : 'Nein'}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && !loadError && visibleAgencies.length === 0 && (
          <ListMessage>
            {agencies.length === 0 ? 'Noch keine Agentur erfasst.' : 'In diesem Bereich ist keine Agentur erfasst.'}
          </ListMessage>
        )}
      </ScrollArea>
    </Screen>
  )
}
