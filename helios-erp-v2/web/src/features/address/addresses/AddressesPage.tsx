import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { type ReactNode, useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Badge,
  Banner,
  BannerAction,
  Bar,
  Button,
  Card,
  CardHeader,
  CellButton,
  Checkbox,
  Chip,
  Field,
  FieldError,
  FieldHint,
  Fieldset,
  FormGrid,
  Label,
  ListMessage,
  MainPane,
  Pager,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
  SearchInput,
  Select,
  SidePane,
  Split,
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
import { type UserOption, userOptionName, userOptionsQueryKey, usersApi } from '../../systemadmin/users/usersApi'
import { type CountryOption, countriesQueryKey, countryApi } from '../countries/countryApi'
import { type FilterTermGroupOption, type FilterTermOption, filterTermsApi } from '../filterterms/filterTermsApi'
import { type SalutationOption, salutationApi, salutationOptionsQueryKey } from '../salutations/salutationApi'
import {
  type Address,
  type AddressContact,
  type AddressInput,
  type AddressListParams,
  type AddressPage,
  addressApi,
  addressDetailQueryKey,
  addressesQueryKey,
  addressLanguages,
  addressLimits,
  addressListQueryKey,
} from './addressApi'

// Maske «Adresse» (Original: Context «Address»).
// Links die Suche und die Liste – der Server sucht und blättert, es werden nie alle Adressen
// geladen. Rechts das Formular der gewählten Adresse mit ihren Kontaktpersonen. Gespeichert wird
// ausdrücklich (Schaltfläche oder Ctrl+S), die Adresse mit ihren Kontaktpersonen als Ganzes.
// Anrede, Land und Filterbegriffe kommen aus demselben Modul, der Bereich aus der Maske «Bereich»,
// der Verantwortliche aus der Auswahlliste der Benutzer.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu wird einzeln geladen. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'address'; id: string }

/** Die Auswahl zusammen mit dem Stand ihres Datensatzes. */
type Selected =
  | { kind: 'none' }
  | { kind: 'new' }
  | { kind: 'loading'; id: string }
  | { kind: 'missing'; id: string }
  | { kind: 'address'; address: Address }

interface ContactDraft {
  /** Schlüssel der Zeile im Formular: die Id oder ein vorläufiger Schlüssel einer neuen Kontaktperson. */
  key: string
  id: string | null
  /** Kontaktnummer; eine neue Kontaktperson erhält sie beim Speichern. */
  number: number | null
  salutationId: string
  title: string
  name: string
  firstName: string
  phone: string
  mobile: string
  fax: string
  email: string
  department: string
  function: string
  categoryTermIds: string[]
  isActive: boolean
  isMainContact: boolean
}

interface Draft {
  salutationId: string
  title: string
  name: string
  firstName: string
  addressLine1: string
  addressLine2: string
  street: string
  houseNumber: string
  postBox: string
  zip: string
  city: string
  countryId: string
  language: string
  phone1: string
  phone2: string
  fax: string
  mobile: string
  email: string
  web: string
  remarks: string
  isActive: boolean
  isBusiness: boolean
  isCreditor: boolean
  isAgent: boolean
  isCleaningCompany: boolean
  isShippingCompany: boolean
  isAirline: boolean
  isExcludedFromTransfer: boolean
  isAddressCorrected: boolean
  categoryTermIds: string[]
  lineOfBusinessTermIds: string[]
  departmentId: string
  /** «Verantwortlich»: Id eines Benutzers der Firma oder `null`. */
  responsibleUserId: string | null
  contacts: ContactDraft[]
  // Ohne Feld in der Maske; werden unverändert zurückgegeben.
  shortName: string
  addressLine5: string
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

/** Eingaben der Suche über der Liste. */
interface Criteria {
  search: string
  street: string
  phone: string
  email: string
  departmentId: string
  categoryTermId: string
  lineOfBusinessTermId: string
  activeOnly: boolean
  businessOnly: boolean
}

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API ohne den Vorsatz «Data.». */
type FieldErrors = Partial<Record<string, string>>

/** Felder des Formulars, die Text tragen. */
type TextKey = {
  [K in keyof Draft]: Draft[K] extends string ? K : never
}[keyof Draft]

type ContactTextKey = 'salutationId' | 'title' | 'name' | 'firstName' | 'phone' | 'mobile' | 'fax' | 'email' | 'department' | 'function'

const pageSize = 50

const noSalutations: SalutationOption[] = []
const noCountries: CountryOption[] = []
const noTermGroups: FilterTermGroupOption[] = []
const noTerms: FilterTermOption[] = []
const noDepartments: DepartmentOption[] = []
const noUsers: UserOption[] = []
const noFieldErrors: FieldErrors = {}

const emptyCriteria: Criteria = {
  search: '',
  street: '',
  phone: '',
  email: '',
  departmentId: '',
  categoryTermId: '',
  lineOfBusinessTermId: '',
  activeOnly: false,
  businessOnly: false,
}

/** Nummern der Gruppen der Filterbegriffe, auf die sich die Adresse fest bezieht. */
const categoryGroupNumber = 1
const lineOfBusinessGroupNumber = 2

/** Auch gelöschte Bereiche, damit der Bereich einer bestehenden Adresse beschriftet werden kann. */
const departmentOptionsParams = { includeDeleted: true } as const
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', 'includeDeleted'] as const
const filterTermOptionsQueryKey = ['address', 'filter-terms', 'options', 'includeDeleted'] as const

let nextContactKey = 0

const emptyContact = (): ContactDraft => ({
  key: `new-${++nextContactKey}`,
  id: null,
  number: null,
  salutationId: '',
  title: '',
  name: '',
  firstName: '',
  phone: '',
  mobile: '',
  fax: '',
  email: '',
  department: '',
  function: '',
  categoryTermIds: [],
  isActive: true,
  isMainContact: false,
})

const contactDraftOf = (contact: AddressContact): ContactDraft => ({
  key: contact.id,
  id: contact.id,
  number: contact.number,
  salutationId: contact.salutationId ?? '',
  title: contact.title,
  name: contact.name,
  firstName: contact.firstName,
  phone: contact.phone,
  mobile: contact.mobile,
  fax: contact.fax,
  email: contact.email,
  department: contact.department,
  function: contact.function,
  categoryTermIds: contact.categoryTermIds,
  isActive: contact.isActive,
  isMainContact: contact.isMainContact,
})

/** Vorgaben einer neuen Adresse wie im Original: Land Schweiz, Sprache Deutsch; dazu «Aktiv». */
const emptyDraft = (defaultCountryId: string): Draft => ({
  salutationId: '',
  title: '',
  name: '',
  firstName: '',
  addressLine1: '',
  addressLine2: '',
  street: '',
  houseNumber: '',
  postBox: '',
  zip: '',
  city: '',
  countryId: defaultCountryId,
  language: 'de',
  phone1: '',
  phone2: '',
  fax: '',
  mobile: '',
  email: '',
  web: '',
  remarks: '',
  isActive: true,
  isBusiness: false,
  isCreditor: false,
  isAgent: false,
  isCleaningCompany: false,
  isShippingCompany: false,
  isAirline: false,
  isExcludedFromTransfer: false,
  isAddressCorrected: false,
  categoryTermIds: [],
  lineOfBusinessTermIds: [],
  departmentId: '',
  contacts: [],
  shortName: '',
  addressLine5: '',
  responsibleUserId: null,
})

const draftOf = (address: Address): Draft => ({
  salutationId: address.salutationId ?? '',
  title: address.title,
  name: address.name,
  firstName: address.firstName,
  addressLine1: address.addressLine1,
  addressLine2: address.addressLine2,
  street: address.street,
  houseNumber: address.houseNumber,
  postBox: address.postBox,
  zip: address.zip,
  city: address.city,
  countryId: address.countryId ?? '',
  language: address.language,
  phone1: address.phone1,
  phone2: address.phone2,
  fax: address.fax,
  mobile: address.mobile,
  email: address.email,
  web: address.web,
  remarks: address.remarks,
  isActive: address.isActive,
  isBusiness: address.isBusiness,
  isCreditor: address.isCreditor,
  isAgent: address.isAgent,
  isCleaningCompany: address.isCleaningCompany,
  isShippingCompany: address.isShippingCompany,
  isAirline: address.isAirline,
  isExcludedFromTransfer: address.isExcludedFromTransfer,
  isAddressCorrected: address.isAddressCorrected,
  categoryTermIds: address.categoryTermIds,
  lineOfBusinessTermIds: address.lineOfBusinessTermIds,
  departmentId: address.departmentId ?? '',
  contacts: address.contacts.map(contactDraftOf),
  shortName: address.shortName,
  addressLine5: address.addressLine5,
  responsibleUserId: address.responsibleUserId,
})

const inputOf = (draft: Draft): AddressInput => ({
  salutationId: draft.salutationId === '' ? null : draft.salutationId,
  title: draft.title.trim(),
  name: draft.name.trim(),
  firstName: draft.firstName.trim(),
  shortName: draft.shortName,
  addressLine1: draft.addressLine1.trim(),
  addressLine2: draft.addressLine2.trim(),
  street: draft.street.trim(),
  houseNumber: draft.houseNumber.trim(),
  postBox: draft.postBox.trim(),
  addressLine5: draft.addressLine5,
  zip: draft.zip.trim(),
  city: draft.city.trim(),
  countryId: draft.countryId === '' ? null : draft.countryId,
  language: draft.language,
  phone1: draft.phone1.trim(),
  phone2: draft.phone2.trim(),
  fax: draft.fax.trim(),
  mobile: draft.mobile.trim(),
  email: draft.email.trim(),
  web: draft.web.trim(),
  remarks: draft.remarks.trim(),
  isActive: draft.isActive,
  isBusiness: draft.isBusiness,
  isCreditor: draft.isCreditor,
  isAgent: draft.isAgent,
  isCleaningCompany: draft.isCleaningCompany,
  isShippingCompany: draft.isShippingCompany,
  isAirline: draft.isAirline,
  isExcludedFromTransfer: draft.isExcludedFromTransfer,
  isAddressCorrected: draft.isAddressCorrected,
  categoryTermIds: draft.categoryTermIds,
  lineOfBusinessTermIds: draft.lineOfBusinessTermIds,
  responsibleUserId: draft.responsibleUserId,
  departmentId: draft.departmentId === '' ? null : draft.departmentId,
  contacts: draft.contacts.map((contact) => ({
    id: contact.id,
    salutationId: contact.salutationId === '' ? null : contact.salutationId,
    title: contact.title.trim(),
    name: contact.name.trim(),
    firstName: contact.firstName.trim(),
    phone: contact.phone.trim(),
    mobile: contact.mobile.trim(),
    fax: contact.fax.trim(),
    email: contact.email.trim(),
    department: contact.department.trim(),
    function: contact.function.trim(),
    categoryTermIds: contact.categoryTermIds,
    isActive: contact.isActive,
    isMainContact: contact.isMainContact,
  })),
})

const keyOf = (selected: Selected): string => {
  switch (selected.kind) {
    case 'address':
      return `address:${selected.address.id}`
    case 'loading':
      return `loading:${selected.id}`
    case 'missing':
      return `missing:${selected.id}`
    default:
      return selected.kind
  }
}

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'address' ? selected.address.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected, defaultCountryId: string): Editing {
  const draft = selected.kind === 'address' ? draftOf(selected.address) : emptyDraft(selected.kind === 'new' ? defaultCountryId : '')
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

/** Der Entwurf besteht nur aus Texten, Kennzeichen und Listen davon; der Vergleich als Text ist vollständig. */
const hasChanges = (editing: Editing): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/** Feldname der API für ein Feld einer Kontaktperson. */
const contactProperty = (index: number, name: string): string => `Contacts[${index}].${name}`

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Der Name der Adresse und jeder
 * Kontaktperson ist Pflicht, höchstens eine Kontaktperson ist «Hauptperson». Die Längen
 * begrenzen die Eingabefelder; alle übrigen Regeln prüft die API.
 */
function checkDraft(draft: Draft): FieldErrors {
  const errors: FieldErrors = {}
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte einen Namen eingeben.'
  }
  draft.contacts.forEach((contact, index) => {
    if (contact.name.trim() === '') {
      errors[contactProperty(index, 'Name')] = 'Bitte den Namen der Kontaktperson eingeben.'
    }
  })
  if (draft.contacts.filter((contact) => contact.isMainContact).length > 1) {
    errors.Contacts = 'Nur eine Kontaktperson kann «Hauptperson» sein.'
  }
  return errors
}

const listParamsOf = (criteria: Criteria, page: number): AddressListParams => ({
  search: criteria.search,
  street: criteria.street,
  phone: criteria.phone,
  email: criteria.email,
  departmentId: criteria.departmentId,
  categoryTermId: criteria.categoryTermId,
  lineOfBusinessTermId: criteria.lineOfBusinessTermId,
  activeOnly: criteria.activeOnly,
  businessOnly: criteria.businessOnly,
  page,
  pageSize,
})

const criteriaActive = (criteria: Criteria): boolean => JSON.stringify(criteria) !== JSON.stringify(emptyCriteria)

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Die Adresse, die geändert wird; `null` für eine neue. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: AddressInput
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const salutationName = (salutation: SalutationOption): string => salutation.texts[0]?.name ?? ''

const displayName = (name: string, firstName: string): string => [name, firstName].filter((part) => part !== '').join(' ')

export function AddressesPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('address.addresses.edit')
  const canRemove = hasPermission('address.addresses.delete')
  // «Aktiv» der Adresse und der Kontaktperson ändert wie im Original nur ein Administrator;
  // die API prüft es ebenfalls. Neue Adressen und Kontaktpersonen sind aktiv.
  const isAdministrator = hasPermission('system.administrator')
  const activeTitle = isAdministrator ? undefined : 'Nur ein Administrator ändert dieses Kennzeichen'

  // ---- Liste: Suche und Blättern auf dem Server ------------------------------
  const [searchDraft, setSearchDraft] = useState<Criteria>(emptyCriteria)
  const [criteria, setCriteria] = useState<Criteria>(emptyCriteria)
  const [page, setPage] = useState(1)
  const listParams = useMemo(() => listParamsOf(criteria, page), [criteria, page])
  const {
    data: listData,
    isLoading: listLoading,
    isFetching: listFetching,
    error: listError,
    refetch: refetchList,
  } = useQuery({
    queryKey: [...addressListQueryKey, listParams],
    queryFn: () => addressApi.list(listParams),
    // Beim Blättern bleibt die bisherige Seite stehen, bis die nächste da ist.
    placeholderData: keepPreviousData,
  })
  const listPage: AddressPage | undefined = listData
  const totalPages = Math.max(1, listPage?.totalPages ?? 1)

  // ---- Auswahllisten; sie verlangen nur eine Anmeldung ------------------------
  const { data: salutationData, error: salutationError, refetch: refetchSalutations } = useQuery({
    queryKey: [...salutationOptionsQueryKey, 'includeDeleted'],
    queryFn: () => salutationApi.options(true),
  })
  const { data: countryData, error: countryError, refetch: refetchCountries } = useQuery({
    queryKey: countriesQueryKey('de', true),
    queryFn: () => countryApi.list('de', true),
  })
  const { data: termData, error: termError, refetch: refetchTerms } = useQuery({
    queryKey: filterTermOptionsQueryKey,
    queryFn: () => filterTermsApi.options(true),
  })
  const { data: departmentData, error: departmentError, refetch: refetchDepartments } = useQuery({
    queryKey: departmentOptionsQueryKey,
    queryFn: () => departmentsApi.options(departmentOptionsParams),
  })
  // Auch gesperrte Benutzer, damit der Verantwortliche einer bestehenden Adresse beschriftet werden kann.
  const { data: userData, error: userError, refetch: refetchUsers } = useQuery({
    queryKey: userOptionsQueryKey(true),
    queryFn: () => usersApi.options(true),
  })
  const salutations = salutationData ?? noSalutations
  const countries = countryData ?? noCountries
  const termGroups = termData ?? noTermGroups
  const departments = departmentData ?? noDepartments
  const users = userData ?? noUsers
  const optionsError = salutationError ?? countryError ?? termError ?? departmentError ?? userError

  const categoryTerms = useMemo(() => termGroups.find((group) => group.number === categoryGroupNumber)?.terms ?? noTerms, [termGroups])
  const lineOfBusinessTerms = useMemo(
    () => termGroups.find((group) => group.number === lineOfBusinessGroupNumber)?.terms ?? noTerms,
    [termGroups],
  )
  const countryById = useMemo(() => new Map(countries.map((country) => [country.id, country])), [countries])

  /** Land einer neuen Adresse: die Schweiz (im Original fest die Nummer 756). */
  const defaultCountryId = useMemo(
    () => countries.find((country) => !country.isDeleted && (country.isoNumeric === 756 || country.isoAlpha2 === 'CH'))?.id ?? '',
    [countries],
  )

  // ---- Auswahl und Formular ---------------------------------------------------
  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const selectedId = selection.kind === 'address' ? selection.id : ''
  const {
    data: detailData,
    error: detailError,
    isFetching: detailFetching,
    refetch: refetchDetail,
  } = useQuery({
    queryKey: addressDetailQueryKey(selectedId),
    queryFn: () => addressApi.get(selectedId),
    enabled: selectedId !== '',
  })

  const selected = useMemo((): Selected => {
    if (selection.kind !== 'address') {
      return selection
    }
    if (detailData && detailData.id === selection.id) {
      return { kind: 'address', address: detailData }
    }
    // Die Adresse gibt es nicht mehr: Jemand anderes hat sie gelöscht.
    if (detailError instanceof ApiError && detailError.status === 404) {
      return { kind: 'missing', id: selection.id }
    }
    return { kind: 'loading', id: selection.id }
  }, [selection, detailData, detailError])

  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }, ''))
  const [selectedContactKey, setSelectedContactKey] = useState<string | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  // Das Formular folgt der Auswahl und dem geladenen Stand – ausser es enthält Änderungen: Die
  // überschreibt ein neu geladener Stand nie; stattdessen erscheint unten ein Hinweis. Das wird
  // beim Rendern selbst nachgeführt, damit Formular und Auswahl keinen Durchgang lang auseinanderfallen.
  const loadedVersion = versionOf(selected)
  let editing = storedEditing
  if (editing.key !== keyOf(selected) || (editing.version !== loadedVersion && !hasChanges(editing))) {
    editing = startEditing(selected, defaultCountryId)
    setEditing(editing)
  }
  const draft = editing.draft

  const isEditing = selected.kind === 'new' || selected.kind === 'address'
  const isNew = selected.kind === 'new'
  const isDirty = isEditing && (isNew || hasChanges(editing))
  /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = selected.kind === 'address' && editing.version !== loadedVersion

  const selectedContactIndex = draft.contacts.findIndex((contact) => contact.key === selectedContactKey)
  const selectedContact = selectedContactIndex >= 0 ? draft.contacts[selectedContactIndex] : undefined

  /** Verwirft die Eingaben: Das Formular zeigt wieder, womit es gefüllt wurde. */
  const discardChanges = useCallback(() => setEditing((current) => ({ ...current, draft: current.original })), [])

  const confirmDiscard = useCallback(
    () => !isDirty || window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?'),
    [isDirty],
  )

  const select = useCallback(
    (next: Selection) => {
      if (!confirmDiscard()) {
        return
      }
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelectedContactKey(null)
      // Auch wenn derselbe Eintrag erneut gewählt wird, sind die Eingaben damit verworfen.
      discardChanges()
      setSelection(next)
    },
    [confirmDiscard, discardChanges],
  )

  /** Liste und Auswahl anderer Masken beruhen auf denselben Adressen und gelten nach einer Änderung als veraltet. */
  const invalidateLists = () => {
    void queryClient.invalidateQueries({ queryKey: addressListQueryKey })
    void queryClient.invalidateQueries({ queryKey: [...addressesQueryKey, 'options'] })
  }

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob): Promise<Address> =>
      id === null ? addressApi.create(input) : addressApi.update(id, version, input),
    onSuccess: (address) => {
      queryClient.setQueryData<Address>(addressDetailQueryKey(address.id), address)
      invalidateLists()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelectedContactKey(null)
      setSelection({ kind: 'address', id: address.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'address', address }, defaultCountryId))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await addressApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.removeQueries({ queryKey: addressDetailQueryKey(id) })
      invalidateLists()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelectedContactKey(null)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'address' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass eine Adresse gewählt oder neu ist.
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
      const invalidContact = /^Contacts\[(\d+)\]/.exec(firstInvalid)
      if (invalidContact) {
        // Die Kontaktperson mit dem Fehler wird gewählt, damit ihr Feld sichtbar ist.
        setSelectedContactKey(values.contacts[Number(invalidContact[1])]?.key ?? null)
      } else if (firstInvalid === 'Name') {
        document.getElementById('address-name')?.focus()
      }
      return
    }
    startSave({
      id: selected.kind === 'address' ? selected.address.id : null,
      version: editing.version,
      input: inputOf(values),
    })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'address' || !canDelete) {
      return
    }
    const label = displayName(selected.address.name, selected.address.firstName) || '(ohne Namen)'
    if (window.confirm(`Soll die Adresse «${label}» gelöscht werden?`)) {
      remove.mutate({ id: selected.address.id, version: editing.version })
    }
  }

  /**
   * Lädt den aktuellen Stand und verwirft die Eingaben. Die Eingaben werden zuerst verworfen; ein
   * Formular ohne Änderungen übernimmt den neu geladenen Stand von selbst (siehe oben).
   */
  const reload = () => {
    setError(null)
    setFieldErrors(noFieldErrors)
    setSelectedContactKey(null)
    discardChanges()
    if (selection.kind === 'new') {
      // Eine neue, noch nicht gespeicherte Adresse besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetchList()
    if (selection.kind === 'address') {
      void refetchDetail()
    }
    void refetchSalutations()
    void refetchCountries()
    void refetchTerms()
    void refetchDepartments()
    void refetchUsers()
  }

  const onRefresh = () => {
    if (confirmDiscard()) {
      reload()
    }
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

  // Beim Verlassen oder Schliessen der Seite übernimmt die Rückfrage des Browsers.
  useEffect(() => {
    if (!isDirty) {
      return
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [isDirty])

  // ---- Eingaben ---------------------------------------------------------------
  const clearFieldError = (property: string) => {
    if (fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }

  const setField = <K extends keyof Draft>(key: K, value: Draft[K]) => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, [key]: value } }))
  }

  const setText = (key: TextKey, value: string, property?: string) => {
    setField(key, value)
    if (property !== undefined) {
      // Die eigene Meldung zu diesem Feld gilt für die alte Eingabe.
      clearFieldError(property)
    }
  }

  const changeContact = (key: string, change: Partial<ContactDraft>) => {
    setEditing((current) => ({
      ...current,
      draft: {
        ...current.draft,
        contacts: current.draft.contacts.map((contact) => (contact.key === key ? { ...contact, ...change } : contact)),
      },
    }))
  }

  const addContact = () => {
    const contact = emptyContact()
    setEditing((current) => ({ ...current, draft: { ...current.draft, contacts: [...current.draft.contacts, contact] } }))
    setSelectedContactKey(contact.key)
  }

  const removeContact = (key: string) => {
    setEditing((current) => ({
      ...current,
      draft: { ...current.draft, contacts: current.draft.contacts.filter((contact) => contact.key !== key) },
    }))
    setSelectedContactKey(null)
    // Die Meldungen tragen die Stelle der Kontaktperson in der Liste; die hat sich verschoben.
    setFieldErrors(noFieldErrors)
  }

  /** Meldung zu einem Feld: die eigene Prüfung vor der Meldung der API (dort mit dem Vorsatz «Data.»). */
  const fieldError = (property: string): string | undefined => fieldErrors[property] ?? error?.messageFor(`Data.${property}`)

  // ---- Suche ------------------------------------------------------------------
  const applySearch = (next: Criteria) => {
    setSearchDraft(next)
    setCriteria(next)
    setPage(1)
  }

  // ---- Beschriftungen ----------------------------------------------------------
  const activeSalutations = salutations.filter((salutation) => !salutation.isDeleted)
  const activeCountries = countries.filter((country) => !country.isDeleted)
  const activeDepartments = departments.filter((department) => !department.isDeleted)

  /** Eine gewählte Anrede, die nicht (mehr) zur Auswahl steht, bleibt als eigener Eintrag wählbar. */
  const salutationOptions = (currentId: string): ReactNode => {
    const listed = currentId === '' || activeSalutations.some((salutation) => salutation.id === currentId)
    const current = salutations.find((salutation) => salutation.id === currentId)
    return (
      <>
        <option value="">(keine)</option>
        {!listed && (
          <option value={currentId}>{current ? `${salutationName(current)} (gelöscht)` : salutationData === undefined ? '…' : '(unbekannte Anrede)'}</option>
        )}
        {activeSalutations.map((salutation) => (
          <option key={salutation.id} value={salutation.id}>
            {salutationName(salutation)}
          </option>
        ))}
      </>
    )
  }

  const draftCountryListed = draft.countryId === '' || activeCountries.some((country) => country.id === draft.countryId)
  const draftCountry = countryById.get(draft.countryId)
  const draftDepartmentListed = draft.departmentId === '' || activeDepartments.some((department) => department.id === draft.departmentId)
  const draftDepartment = departments.find((department) => department.id === draft.departmentId)
  // Zur Auswahl stehen die nicht gesperrten Benutzer der Firma. Ein gewählter Benutzer, der gesperrt
  // ist oder der Firma nicht (mehr) angehört, bleibt als eigener Eintrag erhalten.
  const selectableUsers = users.filter((user) => !user.isLocked)
  const draftUserId = draft.responsibleUserId ?? ''
  const draftUserListed = draftUserId === '' || selectableUsers.some((user) => user.id === draftUserId)
  const draftUser = users.find((user) => user.id === draftUserId)

  const title =
    selected.kind === 'new' ? 'Neue Adresse'
    : selected.kind === 'address' ? `${displayName(selected.address.name, selected.address.firstName) || '(ohne Namen)'}${selected.address.number > 0 ? ` · Nr. ${selected.address.number}` : ''}`
    : selected.kind === 'loading' ? 'Lädt …'
    : 'Keine Adresse gewählt'

  const formDisabled = !isEditing || busy || !canEdit

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Adresse</ScreenTitle>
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
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || listFetching || detailFetching}>
          {listFetching || detailFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      {(error ?? listError) && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(error ?? (listError as Error)).message}</p>
          {error && error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {error?.isConflict && !outdated && selected.kind === 'address' && (
            <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>
          )}
        </Banner>
      )}

      {detailError && selected.kind === 'loading' && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={() => void refetchDetail()}>Erneut laden</BannerAction>}>
          <p className="font-medium">Die Adresse konnte nicht geladen werden: {(detailError as Error).message}</p>
        </Banner>
      )}

      {optionsError && (
        <Banner
          tone="warning"
          role="alert"
          action={
            <BannerAction
              onClick={() => {
                void refetchSalutations()
                void refetchCountries()
                void refetchTerms()
                void refetchDepartments()
                void refetchUsers()
              }}
            >
              Erneut laden
            </BannerAction>
          }
        >
          <p>
            <span className="font-medium">Eine Auswahlliste konnte nicht geladen werden.</span> Anrede, Land, Bereich, Verantwortlich, Kategorie
            oder Branche sind unvollständig.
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

      {selected.kind === 'missing' && (
        <Banner
          tone="warning"
          role="status"
          action={
            <BannerAction
              onClick={() => {
                setSelection({ kind: 'none' })
                void refetchList()
              }}
            >
              Schliessen
            </BannerAction>
          }
        >
          <p className="font-medium">Die gewählte Adresse ist nicht mehr vorhanden; sie wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      <Split>
        {/* ---- Suche und Liste ---- */}
        <SidePane className="w-[30rem]">
          <Bar
            as="form"
            onSubmit={(event) => {
              event.preventDefault()
              applySearch(searchDraft)
            }}
          >
            <div className="grid w-full grid-cols-2 gap-x-2 gap-y-1.5">
              <SearchInput
                type="search"
                aria-label="Suche nach Name, Vorname, Ort, Postleitzahl oder Adressnummer"
                placeholder="Name, Vorname, Ort, PLZ, Adress-Nr."
                className="col-span-2"
                value={searchDraft.search}
                onChange={(event) => setSearchDraft((current) => ({ ...current, search: event.target.value }))}
              />
              <TextInput
                aria-label="Strasse"
                placeholder="Strasse"
                value={searchDraft.street}
                onChange={(event) => setSearchDraft((current) => ({ ...current, street: event.target.value }))}
              />
              <TextInput
                aria-label="Telefon"
                placeholder="Telefon"
                value={searchDraft.phone}
                onChange={(event) => setSearchDraft((current) => ({ ...current, phone: event.target.value }))}
              />
              <TextInput
                aria-label="E-Mail"
                placeholder="E-Mail"
                value={searchDraft.email}
                onChange={(event) => setSearchDraft((current) => ({ ...current, email: event.target.value }))}
              />
              <Select
                aria-label="Bereich"
                value={searchDraft.departmentId}
                onChange={(event) => setSearchDraft((current) => ({ ...current, departmentId: event.target.value }))}
              >
                <option value="">(alle Bereiche)</option>
                {activeDepartments.map((department) => (
                  <option key={department.id} value={department.id}>
                    {department.name}
                  </option>
                ))}
              </Select>
              <Select
                aria-label="Kategorie"
                value={searchDraft.categoryTermId}
                onChange={(event) => setSearchDraft((current) => ({ ...current, categoryTermId: event.target.value }))}
              >
                <option value="">(alle Kategorien)</option>
                {categoryTerms.map((term) => (
                  <option key={term.id} value={term.id}>
                    {term.isDeleted ? `${term.name} (gelöscht)` : term.name}
                  </option>
                ))}
              </Select>
              <Select
                aria-label="Branche"
                value={searchDraft.lineOfBusinessTermId}
                onChange={(event) => setSearchDraft((current) => ({ ...current, lineOfBusinessTermId: event.target.value }))}
              >
                <option value="">(alle Branchen)</option>
                {lineOfBusinessTerms.map((term) => (
                  <option key={term.id} value={term.id}>
                    {term.isDeleted ? `${term.name} (gelöscht)` : term.name}
                  </option>
                ))}
              </Select>
              <div className="col-span-2 flex items-center gap-4">
                <Checkbox checked={searchDraft.activeOnly} onChange={(checked) => setSearchDraft((current) => ({ ...current, activeOnly: checked }))}>
                  nur aktive
                </Checkbox>
                <Checkbox checked={searchDraft.businessOnly} onChange={(checked) => setSearchDraft((current) => ({ ...current, businessOnly: checked }))}>
                  nur Geschäft
                </Checkbox>
                <span className="ml-auto flex gap-2">
                  <Button size="sm" disabled={!criteriaActive(searchDraft) && !criteriaActive(criteria)} onClick={() => applySearch(emptyCriteria)}>
                    Zurücksetzen
                  </Button>
                  <Button type="submit" size="sm" variant="primary">
                    Suchen
                  </Button>
                </span>
              </div>
            </div>
          </Bar>

          <ScrollArea>
            <Table dense singleLine>
              <TableHead>
                <tr>
                  <Th className="w-16">Nr.</Th>
                  <Th>Name</Th>
                  <Th className="w-32">Strasse</Th>
                  <Th className="w-32">PLZ / Ort</Th>
                </tr>
              </TableHead>
              <tbody>
                {(listPage?.items ?? []).map((item) => {
                  const isSelected = selection.kind === 'address' && selection.id === item.id
                  return (
                    <Tr key={item.id} selected={isSelected} muted={!item.isActive}>
                      <Td className="tabular-nums">{item.number > 0 ? item.number : ''}</Td>
                      <Td flush>
                        {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                        <CellButton selected={isSelected} onClick={() => select({ kind: 'address', id: item.id })}>
                          {displayName(item.name, item.firstName) || <span className="text-ink-subtle">(ohne Namen)</span>}
                          {!item.isActive && <span className="ml-1 text-xs">(inaktiv)</span>}
                        </CellButton>
                      </Td>
                      <Td>{item.street}</Td>
                      <Td>{[item.zip, item.city].filter((part) => part !== '').join(' ')}</Td>
                    </Tr>
                  )
                })}
              </tbody>
            </Table>
            {listLoading && (
              <ListMessage dense loading>
                Lädt …
              </ListMessage>
            )}
            {!listLoading && !listError && listPage?.items.length === 0 && (
              <ListMessage dense>{criteriaActive(criteria) ? 'Keine Adresse gefunden.' : 'Noch keine Adresse erfasst.'}</ListMessage>
            )}
          </ScrollArea>

          <Bar position="bottom">
            <span className="text-xs text-ink-muted">{listPage ? `${listPage.totalCount} ${listPage.totalCount === 1 ? 'Adresse' : 'Adressen'}` : ''}</span>
            <Pager
              className="ml-auto"
              page={page}
              totalPages={totalPages}
              busy={listFetching}
              label={listPage ? `Seite ${listPage.page} von ${totalPages}` : null}
              onPrevious={() => setPage((current) => Math.max(1, current - 1))}
              onNext={() => setPage((current) => current + 1)}
            />
          </Bar>
        </SidePane>

        {/* ---- Formular ---- */}
        <MainPane
          as="form"
          scroll
          padded
          onSubmit={(event) => {
            event.preventDefault()
            onSave()
          }}
        >
          <PaneTitle>{title}</PaneTitle>
          <Fieldset disabled={formDisabled} className="space-y-4">
            <div className="grid grid-cols-1 gap-x-8 gap-y-4 xl:grid-cols-2">
              <FormGrid>
                <Label htmlFor="address-salutation">Anrede / Titel</Label>
                <div className="flex gap-2">
                  <Select
                    id="address-salutation"
                    className="max-w-40"
                    value={draft.salutationId}
                    onChange={(event) => setText('salutationId', event.target.value, 'SalutationId')}
                  >
                    {salutationOptions(draft.salutationId)}
                  </Select>
                  <TextInput
                    aria-label="Titel"
                    maxLength={addressLimits.title}
                    value={draft.title}
                    onChange={(event) => setText('title', event.target.value)}
                  />
                </div>
                <Label htmlFor="address-name" required>
                  Name / Firma
                </Label>
                <Field error={fieldError('Name')}>
                  <TextInput
                    id="address-name"
                    maxLength={addressLimits.name}
                    aria-required="true"
                    aria-invalid={fieldError('Name') !== undefined}
                    value={draft.name}
                    onChange={(event) => setText('name', event.target.value, 'Name')}
                  />
                </Field>
                <Label htmlFor="address-first-name">Vorname</Label>
                <TextInput id="address-first-name" maxLength={addressLimits.firstName} value={draft.firstName} onChange={(event) => setText('firstName', event.target.value)} />
                <Label htmlFor="address-line1">Zusatz</Label>
                <TextInput id="address-line1" maxLength={addressLimits.line} value={draft.addressLine1} onChange={(event) => setText('addressLine1', event.target.value)} />
                <Label htmlFor="address-line2">Zusatz 2</Label>
                <TextInput id="address-line2" maxLength={addressLimits.line} value={draft.addressLine2} onChange={(event) => setText('addressLine2', event.target.value)} />
                <Label htmlFor="address-street">Strasse / Nr.</Label>
                <div className="flex gap-2">
                  <TextInput
                    id="address-street"
                    maxLength={addressLimits.line}
                    value={draft.street}
                    onChange={(event) => setText('street', event.target.value)}
                  />
                  <TextInput
                    aria-label="Hausnummer"
                    className="max-w-24"
                    maxLength={addressLimits.houseNumber}
                    value={draft.houseNumber}
                    onChange={(event) => setText('houseNumber', event.target.value)}
                  />
                </div>
                {selected.kind === 'address' && selected.address.legacyStreetLine !== '' && (
                  <>
                    <Label>Strasse (früher)</Label>
                    <div>
                      <p className="py-1.5 text-ink-muted">{selected.address.legacyStreetLine}</p>
                      {selected.address.hasStreetDifference && (
                        <FieldHint tone="warning" className="mt-0">
                          Weicht von Strasse und Hausnummer ab. Nach der Prüfung «Korrigiert» setzen.
                        </FieldHint>
                      )}
                    </div>
                  </>
                )}
                <Label htmlFor="address-post-box">Postfach</Label>
                <TextInput id="address-post-box" maxLength={addressLimits.line} value={draft.postBox} onChange={(event) => setText('postBox', event.target.value)} />
                <Label htmlFor="address-zip">PLZ / Ort</Label>
                <div className="flex gap-2">
                  <TextInput
                    id="address-zip"
                    className="max-w-28"
                    maxLength={addressLimits.zip}
                    value={draft.zip}
                    onChange={(event) => setText('zip', event.target.value)}
                  />
                  <TextInput
                    aria-label="Ort"
                    maxLength={addressLimits.city}
                    value={draft.city}
                    onChange={(event) => setText('city', event.target.value)}
                  />
                </div>
                <Label htmlFor="address-country">Land</Label>
                <Field error={fieldError('CountryId')}>
                  <Select
                    id="address-country"
                    className="max-w-72"
                    value={draft.countryId}
                    onChange={(event) => setText('countryId', event.target.value, 'CountryId')}
                  >
                    <option value="">(kein Land)</option>
                    {!draftCountryListed && (
                      <option value={draft.countryId}>
                        {draftCountry ? `${draftCountry.name} (gelöscht)` : countryData === undefined ? '…' : '(unbekanntes Land)'}
                      </option>
                    )}
                    {activeCountries.map((country) => (
                      <option key={country.id} value={country.id}>
                        {country.isoAlpha2 === '' ? country.name : `${country.name} (${country.isoAlpha2})`}
                      </option>
                    ))}
                  </Select>
                </Field>
                <Label htmlFor="address-language">Sprache</Label>
                <Select
                  id="address-language"
                  className="max-w-48"
                  value={draft.language}
                  onChange={(event) => setText('language', event.target.value)}
                >
                  {addressLanguages.map((language) => (
                    <option key={language.code} value={language.code}>
                      {language.name}
                    </option>
                  ))}
                </Select>
              </FormGrid>

              <FormGrid className="self-start">
                <Label htmlFor="address-phone1">Telefon P</Label>
                <TextInput id="address-phone1" maxLength={addressLimits.phone} value={draft.phone1} onChange={(event) => setText('phone1', event.target.value)} />
                <Label htmlFor="address-phone2">Telefon G</Label>
                <TextInput id="address-phone2" maxLength={addressLimits.phone} value={draft.phone2} onChange={(event) => setText('phone2', event.target.value)} />
                <Label htmlFor="address-mobile">Mobil</Label>
                <TextInput id="address-mobile" maxLength={addressLimits.phone} value={draft.mobile} onChange={(event) => setText('mobile', event.target.value)} />
                <Label htmlFor="address-fax">Telefax</Label>
                <TextInput id="address-fax" maxLength={addressLimits.phone} value={draft.fax} onChange={(event) => setText('fax', event.target.value)} />
                <Label htmlFor="address-email">E-Mail</Label>
                <TextInput id="address-email" maxLength={addressLimits.email} value={draft.email} onChange={(event) => setText('email', event.target.value)} />
                <Label htmlFor="address-web">WWW</Label>
                <TextInput id="address-web" maxLength={addressLimits.web} value={draft.web} onChange={(event) => setText('web', event.target.value)} />
                <Label htmlFor="address-department">Bereich</Label>
                <Select
                  id="address-department"
                  className="max-w-72"
                  value={draft.departmentId}
                  onChange={(event) => setText('departmentId', event.target.value)}
                >
                  <option value="">(kein Bereich)</option>
                  {!draftDepartmentListed && (
                    <option value={draft.departmentId}>
                      {draftDepartment ? `${draftDepartment.name} (gelöscht)` : departmentData === undefined ? '…' : '(unbekannter Bereich)'}
                    </option>
                  )}
                  {activeDepartments.map((department) => (
                    <option key={department.id} value={department.id}>
                      {department.name}
                    </option>
                  ))}
                </Select>
                <Label htmlFor="address-responsible">Verantwortlich</Label>
                <Field error={fieldError('ResponsibleUserId')}>
                  <Select
                    id="address-responsible"
                    className="max-w-72"
                    value={draftUserId}
                    onChange={(event) => {
                      setField('responsibleUserId', event.target.value === '' ? null : event.target.value)
                      clearFieldError('ResponsibleUserId')
                    }}
                  >
                    <option value="">(niemand)</option>
                    {!draftUserListed && (
                      <option value={draftUserId}>
                        {draftUser ? `${userOptionName(draftUser)} (gesperrt)` : userData === undefined ? '…' : '(nicht verfügbar)'}
                      </option>
                    )}
                    {selectableUsers.map((user) => (
                      <option key={user.id} value={user.id}>
                        {userOptionName(user)}
                      </option>
                    ))}
                  </Select>
                </Field>
                <Label>Kennzeichen</Label>
                {/* Drei Spalten wie im Original, sobald sie nebeneinander Platz haben; sonst zwei – nie überlappend. */}
                <div className="@container min-w-0">
                <div className="grid grid-cols-2 gap-x-4 gap-y-1 py-1.5 @[24rem]:grid-cols-[repeat(3,max-content)]">
                  <Checkbox
                    className="whitespace-nowrap"
                    label="Aktiv"
                    checked={draft.isActive}
                    disabled={!isAdministrator}
                    title={activeTitle}
                    onChange={(value) => setField('isActive', value)}
                  />
                  <Checkbox className="whitespace-nowrap" label="Geschäft" checked={draft.isBusiness} onChange={(value) => setField('isBusiness', value)} />
                  <Checkbox className="whitespace-nowrap" label="Kreditor" checked={draft.isCreditor} onChange={(value) => setField('isCreditor', value)} />
                  <Checkbox className="whitespace-nowrap" label="Agent" checked={draft.isAgent} onChange={(value) => setField('isAgent', value)} />
                  <Checkbox className="whitespace-nowrap" label="Reederei" checked={draft.isShippingCompany} onChange={(value) => setField('isShippingCompany', value)} />
                  <Checkbox className="whitespace-nowrap" label="Fluglinie" checked={draft.isAirline} onChange={(value) => setField('isAirline', value)} />
                  <Checkbox className="whitespace-nowrap" label="Reinigungsfirma" checked={draft.isCleaningCompany} onChange={(value) => setField('isCleaningCompany', value)} />
                  <Checkbox className="whitespace-nowrap" label="kein Transfer" checked={draft.isExcludedFromTransfer} onChange={(value) => setField('isExcludedFromTransfer', value)} />
                  <Checkbox className="whitespace-nowrap" label="Korrigiert" checked={draft.isAddressCorrected} onChange={(value) => setField('isAddressCorrected', value)} />
                  {!isAdministrator && canEdit && <FieldHint className="col-span-full mt-0">«Aktiv» ändert nur ein Administrator.</FieldHint>}
                </div>
                </div>
              </FormGrid>
            </div>

            <div className="grid grid-cols-1 gap-x-8 gap-y-3 xl:grid-cols-2">
              <Field error={fieldError('CategoryTermIds')}>
                <TermPicker
                  label="Kategorie"
                  terms={categoryTerms}
                  selectedIds={draft.categoryTermIds}
                  loaded={termData !== undefined}
                  onChange={(ids) => {
                    setField('categoryTermIds', ids)
                    clearFieldError('CategoryTermIds')
                  }}
                />
              </Field>
              <Field error={fieldError('LineOfBusinessTermIds')}>
                <TermPicker
                  label="Branche"
                  terms={lineOfBusinessTerms}
                  selectedIds={draft.lineOfBusinessTermIds}
                  loaded={termData !== undefined}
                  onChange={(ids) => {
                    setField('lineOfBusinessTermIds', ids)
                    clearFieldError('LineOfBusinessTermIds')
                  }}
                />
              </Field>
            </div>

            <div>
              <Label htmlFor="address-remarks" stacked>
                Bemerkung
              </Label>
              <Textarea
                id="address-remarks"
                className="min-h-20"
                maxLength={addressLimits.remarks}
                value={draft.remarks}
                onChange={(event) => setText('remarks', event.target.value)}
              />
            </div>
          </Fieldset>

          {/* ---- Kontaktpersonen ----
              Die Liste steht ausserhalb des gesperrten Bereichs: Auch wer nur lesen darf, kann
              eine Kontaktperson wählen und ihre Angaben ansehen. */}
          <Card as="section" aria-label="Kontaktpersonen" className="mt-4 overflow-hidden">
            <CardHeader
              level={3}
              title="Kontaktpersonen"
              addon={<Badge>{draft.contacts.length}</Badge>}
              actions={
                <span className="flex gap-2">
                  <Button size="sm" disabled={formDisabled} onClick={addContact}>
                    Kontakt hinzufügen
                  </Button>
                  <Button size="sm" disabled={formDisabled || selectedContact === undefined} onClick={() => selectedContact && removeContact(selectedContact.key)}>
                    Kontakt entfernen
                  </Button>
                </span>
              }
            />
            {fieldError('Contacts') && (
              <div className="px-4 py-1">
                <FieldError className="mt-0">{fieldError('Contacts')}</FieldError>
              </div>
            )}
            {draft.contacts.length > 0 && (
              <Table singleLine>
                <TableHead sticky={false}>
                  <tr>
                    <Th className="w-14">Nr.</Th>
                    <Th>Name</Th>
                    <Th>Abteilung</Th>
                    <Th>Funktion</Th>
                    <Th className="w-36">Telefon</Th>
                    <Th className="w-32">Kennzeichen</Th>
                  </tr>
                </TableHead>
                <tbody>
                  {draft.contacts.map((contact, index) => {
                    const isSelected = contact.key === selectedContactKey
                    const invalid = fieldError(contactProperty(index, 'Name')) !== undefined
                    return (
                      <Tr key={contact.key} selected={isSelected}>
                        <Td className="tabular-nums">{contact.number ?? 'neu'}</Td>
                        <Td flush>
                          <CellButton selected={isSelected} className={invalid ? 'text-danger-text' : undefined} onClick={() => setSelectedContactKey(contact.key)}>
                            {displayName(contact.name, contact.firstName) || <span className="text-ink-subtle">(ohne Namen)</span>}
                          </CellButton>
                        </Td>
                        <Td>{contact.department}</Td>
                        <Td>{contact.function}</Td>
                        <Td>{contact.phone || contact.mobile}</Td>
                        <Td small>
                          {[contact.isMainContact ? 'Hauptperson' : '', contact.isActive ? '' : 'inaktiv'].filter((part) => part !== '').join(', ')}
                        </Td>
                      </Tr>
                    )
                  })}
                </tbody>
              </Table>
            )}
            {draft.contacts.length === 0 && <ListMessage>Keine Kontaktperson erfasst.</ListMessage>}

            {selectedContact && (
              <div className="border-t border-line px-4 py-3">
                <Fieldset disabled={formDisabled} className="grid grid-cols-1 gap-x-8 gap-y-2 xl:grid-cols-2">
                  <FormGrid>
                    <Label htmlFor="contact-salutation">Anrede / Titel</Label>
                    <div className="flex gap-2">
                      <Select
                        id="contact-salutation"
                        className="max-w-40"
                        value={selectedContact.salutationId}
                        onChange={(event) => {
                          changeContact(selectedContact.key, { salutationId: event.target.value })
                          clearFieldError(contactProperty(selectedContactIndex, 'SalutationId'))
                        }}
                      >
                        {salutationOptions(selectedContact.salutationId)}
                      </Select>
                      <ContactInput contact={selectedContact} field="title" label="Titel" maxLength={addressLimits.contactTitle} onChange={changeContact} />
                    </div>
                    <Label htmlFor="contact-name" required>
                      Name
                    </Label>
                    <Field error={fieldError(contactProperty(selectedContactIndex, 'Name'))}>
                      <TextInput
                        id="contact-name"
                        maxLength={addressLimits.contactName}
                        aria-required="true"
                        aria-invalid={fieldError(contactProperty(selectedContactIndex, 'Name')) !== undefined}
                        value={selectedContact.name}
                        onChange={(event) => {
                          changeContact(selectedContact.key, { name: event.target.value })
                          clearFieldError(contactProperty(selectedContactIndex, 'Name'))
                        }}
                      />
                    </Field>
                    <Label htmlFor="contact-firstName">Vorname</Label>
                    <ContactInput id contact={selectedContact} field="firstName" label="Vorname" maxLength={addressLimits.contactFirstName} onChange={changeContact} />
                    <Label htmlFor="contact-department">Abteilung</Label>
                    <ContactInput id contact={selectedContact} field="department" label="Abteilung" maxLength={addressLimits.contactDepartment} onChange={changeContact} />
                    <Label htmlFor="contact-function">Funktion</Label>
                    <ContactInput id contact={selectedContact} field="function" label="Funktion" maxLength={addressLimits.contactFunction} onChange={changeContact} />
                  </FormGrid>
                  <FormGrid className="self-start">
                    <Label htmlFor="contact-phone">Telefon</Label>
                    <ContactInput id contact={selectedContact} field="phone" label="Telefon" maxLength={addressLimits.contactPhone} onChange={changeContact} />
                    <Label htmlFor="contact-mobile">Mobil</Label>
                    <ContactInput id contact={selectedContact} field="mobile" label="Mobil" maxLength={addressLimits.contactPhone} onChange={changeContact} />
                    <Label htmlFor="contact-fax">Telefax</Label>
                    <ContactInput id contact={selectedContact} field="fax" label="Telefax" maxLength={addressLimits.contactPhone} onChange={changeContact} />
                    <Label htmlFor="contact-email">E-Mail</Label>
                    <ContactInput id contact={selectedContact} field="email" label="E-Mail" maxLength={addressLimits.contactEmail} onChange={changeContact} />
                    <Label>Kennzeichen</Label>
                    <div>
                      <div className="flex gap-4 py-1.5">
                        <Checkbox
                          className="whitespace-nowrap"
                          label="Aktiv"
                          checked={selectedContact.isActive}
                          disabled={!isAdministrator}
                          title={activeTitle}
                          onChange={(value) => changeContact(selectedContact.key, { isActive: value })}
                        />
                        <Checkbox
                          className="whitespace-nowrap"
                          label="Hauptperson"
                          checked={selectedContact.isMainContact}
                          onChange={(value) => {
                            changeContact(selectedContact.key, { isMainContact: value })
                            clearFieldError('Contacts')
                          }}
                        />
                      </div>
                      {!isAdministrator && canEdit && <FieldHint className="mt-0">«Aktiv» ändert nur ein Administrator.</FieldHint>}
                    </div>
                  </FormGrid>
                  <div className="xl:col-span-2">
                    <Field error={fieldError(contactProperty(selectedContactIndex, 'CategoryTermIds'))}>
                      <TermPicker
                        label="Kategorie"
                        terms={categoryTerms}
                        selectedIds={selectedContact.categoryTermIds}
                        loaded={termData !== undefined}
                        onChange={(ids) => {
                          changeContact(selectedContact.key, { categoryTermIds: ids })
                          clearFieldError(contactProperty(selectedContactIndex, 'CategoryTermIds'))
                        }}
                      />
                    </Field>
                  </div>
                </Fieldset>
              </div>
            )}
          </Card>
          {/* Enter in einem Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
          <button type="submit" hidden disabled={!canSave} />
        </MainPane>
      </Split>
    </Screen>
  )
}

/** Textfeld einer Kontaktperson. Mit `id` trägt es die Id «contact-<Feld>», auf die sich die Beschriftung bezieht. */
function ContactInput(props: {
  contact: ContactDraft
  field: ContactTextKey
  label: string
  maxLength: number
  id?: boolean
  onChange: (key: string, change: Partial<ContactDraft>) => void
}) {
  return (
    <TextInput
      id={props.id ? `contact-${props.field}` : undefined}
      aria-label={props.id ? undefined : props.label}
      maxLength={props.maxLength}
      value={props.contact[props.field]}
      onChange={(event) => props.onChange(props.contact.key, { [props.field]: event.target.value })}
    />
  )
}

/**
 * Auswahl mehrerer Filterbegriffe: die gewählten als entfernbare Marken, darunter die Auswahl
 * der übrigen. Ein gewählter Begriff, der gelöscht ist oder den die Auswahl nicht kennt, bleibt
 * sichtbar – sonst ginge er beim Speichern still verloren.
 */
function TermPicker(props: {
  label: string
  terms: readonly FilterTermOption[]
  selectedIds: readonly string[]
  /** Die Begriffe sind geladen; vorher lassen sich unbekannte Ids nicht beurteilen. */
  loaded: boolean
  onChange: (ids: string[]) => void
}) {
  const byId = new Map(props.terms.map((term) => [term.id, term]))
  const available = props.terms.filter((term) => !term.isDeleted && !props.selectedIds.includes(term.id))
  const labelOf = (id: string): string => {
    const term = byId.get(id)
    if (!term) {
      return props.loaded ? '(unbekannter Begriff)' : '…'
    }
    return term.isDeleted ? `${term.name} (gelöscht)` : term.name
  }
  return (
    <div>
      <Label stacked>{props.label}</Label>
      <div className="flex flex-wrap items-center gap-1.5">
        {props.selectedIds.map((id) => (
          <Chip key={id} removeLabel={`${props.label} «${labelOf(id)}» entfernen`} onRemove={() => props.onChange(props.selectedIds.filter((entry) => entry !== id))}>
            {labelOf(id)}
          </Chip>
        ))}
        <Select
          aria-label={`${props.label} hinzufügen`}
          className="w-auto max-w-56"
          value=""
          disabled={available.length === 0}
          onChange={(event) => {
            if (event.target.value !== '') {
              props.onChange([...props.selectedIds, event.target.value])
            }
          }}
        >
          <option value="">{available.length === 0 ? '(keine weiteren)' : 'hinzufügen …'}</option>
          {available.map((term) => (
            <option key={term.id} value={term.id}>
              {term.name}
            </option>
          ))}
        </Select>
      </div>
    </div>
  )
}
