import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { useScreenRequest } from '../../../app/useScreenRequest'
import {
  Banner,
  BannerAction,
  Bar,
  Button,
  CellButton,
  Checkbox,
  Field,
  FieldError,
  FieldHint,
  Fieldset,
  FormGrid,
  Label,
  LinkButton,
  ListMessage,
  MainPane,
  Pager,
  PaneTitle,
  ResultItem,
  ResultList,
  ResultMessage,
  Screen,
  ScreenTitle,
  ScrollArea,
  SearchInput,
  Section,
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
import { type AddressOption, addressApi, addressesQueryKey, addressOptionsQueryKey } from '../../address/addresses/addressApi'
import { useAuth } from '../../auth/authContext'
import { type BankOption, bankApi, bankOptionsQueryKey } from '../../finance/banks/bankApi'
import { type CurrencyOption, currencyApi, currencyOptionsQueryKey } from '../../finance/currencies/currencyApi'
import { type PriceListOption, itemPriceApi, priceListOptionsQueryKey } from '../../item/prices/itemPriceApi'
import { type DepartmentOption, departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { type TypeValueItem, typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import { type CustomerGroupOption, customerGroupApi, customerGroupOptionsQueryKey } from '../groups/customerGroupApi'
import {
  accountProposalByDepartment,
  type Customer,
  customerApi,
  customerDefaults,
  customerDetailQueryKey,
  type CustomerInput,
  customerLimits,
  type CustomerListParams,
  customerListQueryKey,
  type CustomerPage,
  customersQueryKey,
  customerTypeKeys,
} from './customerApi'

// Maske «Kunde» (Original: Context «Customer»).
// Links die Suche und die Liste – der Server sucht und blättert, es werden nie alle Kunden
// geladen. Rechts das Formular des gewählten Kunden. Gespeichert wird ausdrücklich (Schaltfläche
// oder Ctrl+S). Name und Anschrift stehen an der Adresse (Maske «Adresse»); der Kunde verweist
// darauf. Adressen werden nur über die Suche gewählt. Kundengruppe aus demselben Modul; Bereich,
// Typen, Währung, Bank und Preisliste aus ihren Masken – alle über Auswahlabfragen, die nur eine
// Anmeldung verlangen.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu wird einzeln geladen. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'customer'; id: string }

/** Die Auswahl zusammen mit dem Stand ihres Datensatzes. */
type Selected =
  | { kind: 'none' }
  | { kind: 'new' }
  | { kind: 'loading'; id: string }
  | { kind: 'missing'; id: string }
  | { kind: 'customer'; customer: Customer }

interface Draft {
  /** Kundenadresse; leer = (noch) keine. */
  addressId: string
  /** Name der Kundenadresse, wie ihn die Liste zeigt. */
  addressName: string
  addressNumber: number
  invoiceAddressId: string
  /** Abweichende Lieferadresse; leer = keine. */
  deliveryAddressId: string
  /** Abweichende Abholadresse; leer = keine. */
  pickupAddressId: string
  groupId: string
  priority: string
  typeNumber: number
  currencyId: string
  secondCurrencyId: string
  bankId: string
  accountProposalNumber: number
  departmentId: string
  paymentTermNumber: number
  discountPercent: string
  warehouseInvoicingPeriod: string
  rentalInvoicingPeriod: string
  isActive: boolean
  inactiveFrom: string
  isBlocked: boolean
  remarks: string
  licenseTypeNumbers: number[]
  /** «Preisliste»: Id einer Preisliste der Maske «Artikelpreise»; leer = keine. */
  priceListId: string
  // Ohne Feld in der Maske; werden unverändert zurückgegeben. Die Nummer der Preisliste im
  // Altsystem zeigt die Maske als Hinweis, solange keine Preisliste gewählt ist.
  priceListLegacyId: number | null
  costCenter: string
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
  groupId: string
  typeNumber: number
  activeOnly: boolean
  blockedOnly: boolean
}

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API ohne den Vorsatz «Data.». */
type FieldErrors = Partial<Record<string, string>>

/** Felder des Formulars, die Text tragen. */
type TextKey = {
  [K in keyof Draft]: Draft[K] extends string ? K : never
}[keyof Draft]

const pageSize = 50

const noGroups: CustomerGroupOption[] = []
const noDepartments: DepartmentOption[] = []
const noTypeValues: TypeValueItem[] = []
const noCurrencies: CurrencyOption[] = []
const noBanks: BankOption[] = []
const noPriceLists: PriceListOption[] = []
const noFieldErrors: FieldErrors = {}

const emptyCriteria: Criteria = { search: '', groupId: '', typeNumber: 0, activeOnly: false, blockedOnly: false }

/** Auch gelöschte Einträge, damit der gespeicherte Wert eines bestehenden Kunden beschriftet werden kann. */
const departmentOptionsParams = { includeDeleted: true } as const
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', 'includeDeleted'] as const
const typeLookupOptions = { includeDeleted: true } as const

/** Schlüssel einer Adresse, wie andere Masken sie anzeigen; beginnt mit dem Schlüssel der Adressen. */
const addressOptionQueryKey = (id: string) => [...addressesQueryKey, 'option', id] as const

/** Vorgaben eines neuen Kunden wie im Original: aktiv, Kontierungsvorschlag 1, Perioden 30 Tage, Hauswährung. */
const emptyDraft = (defaultCurrencyId: string): Draft => ({
  addressId: '',
  addressName: '',
  addressNumber: 0,
  invoiceAddressId: '',
  deliveryAddressId: '',
  pickupAddressId: '',
  groupId: '',
  priority: '0',
  typeNumber: 0,
  currencyId: defaultCurrencyId,
  secondCurrencyId: '',
  bankId: '',
  accountProposalNumber: customerDefaults.accountProposalNumber,
  departmentId: '',
  paymentTermNumber: 0,
  discountPercent: '0',
  warehouseInvoicingPeriod: String(customerDefaults.invoicingPeriod),
  rentalInvoicingPeriod: String(customerDefaults.invoicingPeriod),
  isActive: true,
  inactiveFrom: '',
  isBlocked: false,
  remarks: '',
  licenseTypeNumbers: [],
  priceListId: '',
  priceListLegacyId: null,
  costCenter: '',
})

const draftOf = (customer: Customer): Draft => ({
  addressId: customer.addressId ?? '',
  addressName: customer.name,
  addressNumber: customer.addressNumber,
  invoiceAddressId: customer.invoiceAddressId ?? '',
  deliveryAddressId: customer.deliveryAddressId ?? '',
  pickupAddressId: customer.pickupAddressId ?? '',
  groupId: customer.groupId ?? '',
  priority: String(customer.priority),
  typeNumber: customer.typeNumber,
  currencyId: customer.currencyId ?? '',
  secondCurrencyId: customer.secondCurrencyId ?? '',
  bankId: customer.bankId ?? '',
  accountProposalNumber: customer.accountProposalNumber,
  departmentId: customer.departmentId ?? '',
  paymentTermNumber: customer.paymentTermNumber,
  discountPercent: String(customer.discountPercent),
  warehouseInvoicingPeriod: String(customer.warehouseInvoicingPeriod),
  rentalInvoicingPeriod: String(customer.rentalInvoicingPeriod),
  isActive: customer.isActive,
  inactiveFrom: customer.inactiveFrom ?? '',
  isBlocked: customer.isBlocked,
  remarks: customer.remarks,
  licenseTypeNumbers: customer.licenseTypeNumbers,
  priceListId: customer.priceListId ?? '',
  priceListLegacyId: customer.priceListLegacyId,
  costCenter: customer.costCenter,
})

/** Ganze Zahl ab 0; leer gilt wie im Original als 0. `null` = keine gültige Zahl. */
function wholeNumber(text: string): number | null {
  const trimmed = text.trim()
  if (trimmed === '') {
    return 0
  }
  return /^\d{1,9}$/.test(trimmed) ? Number(trimmed) : null
}

/** Prozentwert mit höchstens zwei Nachkommastellen (Punkt oder Komma); leer = 0. `null` = ungültig. */
function percent(text: string): number | null {
  const trimmed = text.trim().replace(',', '.')
  if (trimmed === '') {
    return 0
  }
  if (!/^\d{1,3}(\.\d{1,2})?$/.test(trimmed)) {
    return null
  }
  const value = Number(trimmed)
  return value <= 100 ? value : null
}

const inputOf = (draft: Draft): CustomerInput => ({
  addressId: draft.addressId === '' ? null : draft.addressId,
  addressName: draft.addressName.trim() === '' ? null : draft.addressName.trim(),
  addressNumber: draft.addressNumber,
  invoiceAddressId: draft.invoiceAddressId === '' ? null : draft.invoiceAddressId,
  deliveryAddressId: draft.deliveryAddressId === '' ? null : draft.deliveryAddressId,
  pickupAddressId: draft.pickupAddressId === '' ? null : draft.pickupAddressId,
  groupId: draft.groupId === '' ? null : draft.groupId,
  priority: wholeNumber(draft.priority) ?? 0,
  typeNumber: draft.typeNumber,
  currencyId: draft.currencyId === '' ? null : draft.currencyId,
  secondCurrencyId: draft.secondCurrencyId === '' ? null : draft.secondCurrencyId,
  bankId: draft.bankId === '' ? null : draft.bankId,
  priceListId: draft.priceListId === '' ? null : draft.priceListId,
  priceListLegacyId: draft.priceListLegacyId,
  accountProposalNumber: draft.accountProposalNumber,
  departmentId: draft.departmentId === '' ? null : draft.departmentId,
  paymentTermNumber: draft.paymentTermNumber,
  discountPercent: percent(draft.discountPercent) ?? 0,
  warehouseInvoicingPeriod: wholeNumber(draft.warehouseInvoicingPeriod) ?? 0,
  rentalInvoicingPeriod: wholeNumber(draft.rentalInvoicingPeriod) ?? 0,
  isActive: draft.isActive,
  inactiveFrom: draft.inactiveFrom === '' ? null : draft.inactiveFrom,
  isBlocked: draft.isBlocked,
  remarks: draft.remarks.trim(),
  costCenter: draft.costCenter,
  licenseTypeNumbers: draft.licenseTypeNumbers,
})

const keyOf = (selected: Selected): string => {
  switch (selected.kind) {
    case 'customer':
      return `customer:${selected.customer.id}`
    case 'loading':
      return `loading:${selected.id}`
    case 'missing':
      return `missing:${selected.id}`
    default:
      return selected.kind
  }
}

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'customer' ? selected.customer.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected, defaultCurrencyId: string): Editing {
  const draft = selected.kind === 'customer' ? draftOf(selected.customer) : emptyDraft(selected.kind === 'new' ? defaultCurrencyId : '')
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

/** Der Entwurf besteht nur aus Texten, Zahlen, Kennzeichen und Listen davon; der Vergleich als Text ist vollständig. */
const hasChanges = (editing: Editing): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Die Kundenadresse ist für
 * einen neuen Kunden Pflicht, Zahlen müssen Zahlen sein. Alle übrigen Regeln prüft die API.
 */
function checkDraft(draft: Draft, isNew: boolean): FieldErrors {
  const errors: FieldErrors = {}
  if (isNew && draft.addressId === '') {
    errors.AddressId = 'Bitte eine Kundenadresse wählen.'
  }
  if (wholeNumber(draft.priority) === null) {
    errors.Priority = 'Bitte eine ganze Zahl ab 0 eingeben.'
  }
  if (percent(draft.discountPercent) === null) {
    errors.DiscountPercent = 'Bitte einen Wert von 0 bis 100 mit höchstens zwei Nachkommastellen eingeben.'
  }
  if (wholeNumber(draft.warehouseInvoicingPeriod) === null) {
    errors.WarehouseInvoicingPeriod = 'Bitte eine ganze Zahl ab 0 eingeben.'
  }
  if (wholeNumber(draft.rentalInvoicingPeriod) === null) {
    errors.RentalInvoicingPeriod = 'Bitte eine ganze Zahl ab 0 eingeben.'
  }
  return errors
}

/** Id des Eingabefelds zu einem Feldnamen der API, für den Fokus nach einer Prüfung. */
const inputIdOf: Partial<Record<string, string>> = {
  AddressId: 'customer-address-search',
  Priority: 'customer-priority',
  DiscountPercent: 'customer-discount',
  WarehouseInvoicingPeriod: 'customer-warehouse-period',
  RentalInvoicingPeriod: 'customer-rental-period',
}

const listParamsOf = (criteria: Criteria, page: number): CustomerListParams => ({
  search: criteria.search,
  groupId: criteria.groupId === '' ? undefined : criteria.groupId,
  typeNumber: criteria.typeNumber,
  activeOnly: criteria.activeOnly,
  blockedOnly: criteria.blockedOnly,
  page,
  pageSize,
})

const criteriaActive = (criteria: Criteria): boolean => JSON.stringify(criteria) !== JSON.stringify(emptyCriteria)

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Der Kunde, der geändert wird; `null` für einen neuen. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: CustomerInput
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const isNotFound = (failure: unknown): boolean => failure instanceof ApiError && failure.status === 404

export function CustomersPage({ active, onDirtyChange, request }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('customer.customers.edit')
  const canRemove = hasPermission('customer.customers.delete')
  // «Aktiv» ändert wie im Original nur ein Administrator; die API prüft es ebenfalls.
  const isAdministrator = hasPermission('system.administrator')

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
    queryKey: [...customerListQueryKey, listParams],
    queryFn: () => customerApi.list(listParams),
    // Beim Blättern bleibt die bisherige Seite stehen, bis die nächste da ist.
    placeholderData: keepPreviousData,
  })
  const listPage: CustomerPage | undefined = listData
  const totalPages = Math.max(1, listPage?.totalPages ?? 1)

  // ---- Auswahllisten ------------------------------------------------------------
  const groupQuery = useQuery({ queryKey: customerGroupOptionsQueryKey(), queryFn: () => customerGroupApi.options() })
  const departmentQuery = useQuery({ queryKey: departmentOptionsQueryKey, queryFn: () => departmentsApi.options(departmentOptionsParams) })
  const customerTypeQuery = useQuery({
    queryKey: typeLookupQueryKey(customerTypeKeys.customerType, typeLookupOptions),
    queryFn: () => typesApi.lookup(customerTypeKeys.customerType, typeLookupOptions),
  })
  const accountProposalQuery = useQuery({
    queryKey: typeLookupQueryKey(customerTypeKeys.accountProposal, typeLookupOptions),
    queryFn: () => typesApi.lookup(customerTypeKeys.accountProposal, typeLookupOptions),
  })
  const paymentTermQuery = useQuery({
    queryKey: typeLookupQueryKey(customerTypeKeys.paymentTerm, typeLookupOptions),
    queryFn: () => typesApi.lookup(customerTypeKeys.paymentTerm, typeLookupOptions),
  })
  const licenseQuery = useQuery({
    queryKey: typeLookupQueryKey(customerTypeKeys.license, typeLookupOptions),
    queryFn: () => typesApi.lookup(customerTypeKeys.license, typeLookupOptions),
  })
  // Währung und Bank: Auswahlabfragen ohne das Leserecht der Masken «Währung» und «Bank».
  const currencyQuery = useQuery({ queryKey: currencyOptionsQueryKey, queryFn: () => currencyApi.options() })
  const bankQuery = useQuery({ queryKey: bankOptionsQueryKey, queryFn: () => bankApi.options() })
  // Preislisten: Auswahlabfrage ohne das Leserecht der Maske «Artikelpreise».
  const priceListQuery = useQuery({ queryKey: priceListOptionsQueryKey(), queryFn: () => itemPriceApi.listOptions() })

  const groups = groupQuery.data ?? noGroups
  const departments = departmentQuery.data ?? noDepartments
  const customerTypes = customerTypeQuery.data ?? noTypeValues
  const accountProposals = accountProposalQuery.data ?? noTypeValues
  const paymentTerms = paymentTermQuery.data ?? noTypeValues
  const licenses = licenseQuery.data ?? noTypeValues
  const currencies = currencyQuery.data ?? noCurrencies
  const banks = bankQuery.data ?? noBanks
  const priceLists = priceListQuery.data ?? noPriceLists
  const optionsError =
    groupQuery.error ??
    departmentQuery.error ??
    customerTypeQuery.error ??
    accountProposalQuery.error ??
    paymentTermQuery.error ??
    licenseQuery.error ??
    currencyQuery.error ??
    bankQuery.error ??
    priceListQuery.error

  const { refetch: refetchGroups } = groupQuery
  const { refetch: refetchDepartments } = departmentQuery
  const { refetch: refetchCustomerTypes } = customerTypeQuery
  const { refetch: refetchAccountProposals } = accountProposalQuery
  const { refetch: refetchPaymentTerms } = paymentTermQuery
  const { refetch: refetchLicenses } = licenseQuery
  const { refetch: refetchCurrencies } = currencyQuery
  const { refetch: refetchBanks } = bankQuery
  const { refetch: refetchPriceLists } = priceListQuery
  const refetchOptions = () => {
    void refetchGroups()
    void refetchDepartments()
    void refetchCustomerTypes()
    void refetchAccountProposals()
    void refetchPaymentTerms()
    void refetchLicenses()
    void refetchCurrencies()
    void refetchBanks()
    void refetchPriceLists()
  }

  const groupById = useMemo(() => new Map(groups.map((group) => [group.id, group])), [groups])

  /** Währung eines neuen Kunden: die Hauswährung (im Original die Währung der Firma). */
  const defaultCurrencyId = useMemo(() => currencies.find((currency) => currency.isBaseCurrency)?.id ?? '', [currencies])

  // ---- Auswahl und Formular ---------------------------------------------------
  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const selectedId = selection.kind === 'customer' ? selection.id : ''
  const {
    data: detailData,
    error: detailError,
    isFetching: detailFetching,
    refetch: refetchDetail,
  } = useQuery({
    queryKey: customerDetailQueryKey(selectedId),
    queryFn: () => customerApi.get(selectedId),
    enabled: selectedId !== '',
  })

  const selected = useMemo((): Selected => {
    if (selection.kind !== 'customer') {
      return selection
    }
    if (detailData && detailData.id === selection.id) {
      return { kind: 'customer', customer: detailData }
    }
    // Den Kunden gibt es nicht mehr: Jemand anderes hat ihn gelöscht.
    if (isNotFound(detailError)) {
      return { kind: 'missing', id: selection.id }
    }
    return { kind: 'loading', id: selection.id }
  }, [selection, detailData, detailError])

  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }, ''))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  // Das Formular folgt der Auswahl und dem geladenen Stand – ausser es enthält Änderungen: Die
  // überschreibt ein neu geladener Stand nie; stattdessen erscheint unten ein Hinweis. Das wird
  // beim Rendern selbst nachgeführt, damit Formular und Auswahl keinen Durchgang lang auseinanderfallen.
  const loadedVersion = versionOf(selected)
  let editing = storedEditing
  if (editing.key !== keyOf(selected) || (editing.version !== loadedVersion && !hasChanges(editing))) {
    editing = startEditing(selected, defaultCurrencyId)
    setEditing(editing)
  }
  const draft = editing.draft

  const isEditing = selected.kind === 'new' || selected.kind === 'customer'
  const isNew = selected.kind === 'new'
  const isDirty = isEditing && (isNew || hasChanges(editing))
  /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = selected.kind === 'customer' && editing.version !== loadedVersion
  /** Die Kundenadresse steht fest, sobald der gespeicherte Kunde eine hat (wie im Original). */
  const addressFixed = selected.kind === 'customer' && selected.customer.addressId !== null

  // ---- Adressen des Kunden: einzeln geladen, nie die ganze Liste ---------------
  const addressQuery = useQuery({
    queryKey: addressOptionQueryKey(draft.addressId),
    queryFn: () => addressApi.option(draft.addressId),
    enabled: draft.addressId !== '',
  })
  const invoiceAddressQuery = useQuery({
    queryKey: addressOptionQueryKey(draft.invoiceAddressId),
    queryFn: () => addressApi.option(draft.invoiceAddressId),
    enabled: draft.invoiceAddressId !== '',
  })
  const address = draft.addressId !== '' && addressQuery.data?.id === draft.addressId ? addressQuery.data : undefined
  const invoiceAddress =
    draft.invoiceAddressId !== '' && invoiceAddressQuery.data?.id === draft.invoiceAddressId ? invoiceAddressQuery.data : undefined
  /** Die Adresse heisst inzwischen anders als die Kopie am Kunden, nach der die Liste sucht und ordnet. */
  const nameDiffers = address !== undefined && (address.displayName !== draft.addressName || address.number !== draft.addressNumber)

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
      // Auch wenn derselbe Eintrag erneut gewählt wird, sind die Eingaben damit verworfen.
      discardChanges()
      setSelection(next)
    },
    [confirmDiscard, discardChanges],
  )

  // Anfragen anderer Masken (Dossier «Neu» beim Kunden, Auftrag «…» beim Debitor): einen Kunden
  // öffnen oder einen neuen anlegen. `select` fragt bei ungespeicherten Eingaben nach.
  useScreenRequest(request, (next) => {
    if (next.action === 'new') {
      if (canEdit) {
        select({ kind: 'new' })
      }
    } else if (next.action === undefined && next.recordId !== undefined) {
      select({ kind: 'customer', id: next.recordId })
    }
  })

  /** Liste und Auswahl anderer Masken beruhen auf denselben Kunden und gelten nach einer Änderung als veraltet. */
  const invalidateLists = () => {
    void queryClient.invalidateQueries({ queryKey: customerListQueryKey })
    void queryClient.invalidateQueries({ queryKey: [...customersQueryKey, 'options'] })
    void queryClient.invalidateQueries({ queryKey: [...customersQueryKey, 'option'] })
  }

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob): Promise<Customer> =>
      id === null ? customerApi.create(input) : customerApi.update(id, version, input),
    onSuccess: (customer) => {
      queryClient.setQueryData<Customer>(customerDetailQueryKey(customer.id), customer)
      invalidateLists()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'customer', id: customer.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'customer', customer }, defaultCurrencyId))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await customerApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.removeQueries({ queryKey: customerDetailQueryKey(id) })
      invalidateLists()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'customer' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Kunde gewählt oder neu ist.
    if (!canSave) {
      return
    }
    const values = editing.draft
    const errors = checkDraft(values, selected.kind === 'new')
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      const inputId = inputIdOf[firstInvalid]
      if (inputId !== undefined) {
        document.getElementById(inputId)?.focus()
      }
      return
    }
    startSave({
      id: selected.kind === 'customer' ? selected.customer.id : null,
      version: editing.version,
      input: inputOf(values),
    })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'customer' || !canDelete) {
      return
    }
    const label = selected.customer.name || '(ohne Namen)'
    if (window.confirm(`Soll der Kunde «${label}» (Nr. ${selected.customer.number}) gelöscht werden?`)) {
      remove.mutate({ id: selected.customer.id, version: editing.version })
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
      // Ein neuer, noch nicht gespeicherter Kunde besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetchList()
    if (selection.kind === 'customer') {
      void refetchDetail()
    }
    refetchOptions()
    void queryClient.invalidateQueries({ queryKey: [...addressesQueryKey, 'option'] })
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

  /** Übernimmt eine Adresse als Kundenadresse, mit Name und Nummer für die Liste. */
  const pickAddress = (picked: AddressOption) => {
    queryClient.setQueryData<AddressOption>(addressOptionQueryKey(picked.id), (current) => current ?? picked)
    setEditing((current) => ({
      ...current,
      draft: { ...current.draft, addressId: picked.id, addressName: picked.displayName, addressNumber: picked.number },
    }))
    clearFieldError('AddressId')
  }

  const clearAddress = () => {
    setEditing((current) => ({ ...current, draft: { ...current.draft, addressId: '', addressName: '', addressNumber: 0 } }))
  }

  const pickInvoiceAddress = (picked: AddressOption) => {
    queryClient.setQueryData<AddressOption>(addressOptionQueryKey(picked.id), (current) => current ?? picked)
    setField('invoiceAddressId', picked.id)
  }

  /** Übernimmt eine Adresse als abweichende Liefer- oder Abholadresse. */
  const pickExtraAddress = (key: 'deliveryAddressId' | 'pickupAddressId', picked: AddressOption) => {
    queryClient.setQueryData<AddressOption>(addressOptionQueryKey(picked.id), (current) => current ?? picked)
    setField(key, picked.id)
  }

  const toggleLicense = (number: number, checked: boolean) => {
    const without = draft.licenseTypeNumbers.filter((entry) => entry !== number)
    setField('licenseTypeNumbers', checked ? [...without, number].sort((left, right) => left - right) : without)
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
  const activeGroups = groups
  const activeDepartments = departments.filter((department) => !department.isDeleted)
  const draftGroupListed = draft.groupId === '' || groupById.has(draft.groupId)
  const draftDepartmentListed = draft.departmentId === '' || activeDepartments.some((department) => department.id === draft.departmentId)
  const draftDepartment = departments.find((department) => department.id === draft.departmentId)
  /** Der Bereich ist wie im Original nur beim Kontierungsvorschlag «nach Bereich» änderbar. */
  const departmentLocked = draft.accountProposalNumber !== accountProposalByDepartment
  // Preislisten: Hat der Kunde einen Bereich, stehen dessen Listen und jene ohne Bereich zur Auswahl;
  // ohne Bereich alle (wie im Original). Eine gewählte Liste, die nicht zur Auswahl steht, bleibt
  // als eigener Eintrag erhalten.
  const selectablePriceLists =
    draft.departmentId === '' ? priceLists : priceLists.filter((list) => list.departmentId === null || list.departmentId === draft.departmentId)
  const draftPriceListListed = draft.priceListId === '' || selectablePriceLists.some((list) => list.id === draft.priceListId)
  const draftPriceList = priceLists.find((list) => list.id === draft.priceListId)
  const priceListLabel = (list: PriceListOption): string => {
    const department = list.departmentId === null ? undefined : departments.find((entry) => entry.id === list.departmentId)
    return department ? `${list.name} (${department.name})` : list.name
  }
  // Solange nur die Nummer des Altsystems vorhanden ist, nennt die Maske sie; gewählt wird ausdrücklich.
  const legacyPriceListNumber = draft.priceListId === '' ? draft.priceListLegacyId : null
  const legacyPriceList = legacyPriceListNumber === null ? undefined : priceLists.find((list) => list.legacyId === legacyPriceListNumber)
  /** Bewilligungen des Kunden, die die Auswahl nicht (mehr) anbietet; sie bleiben sichtbar und abwählbar. */
  const offeredLicenses = licenses.filter((license) => !license.isDeleted)
  const otherLicenseNumbers = draft.licenseTypeNumbers.filter((number) => !offeredLicenses.some((license) => license.number === number))

  const title =
    selected.kind === 'new' ? 'Neuer Kunde'
    : selected.kind === 'customer' ? `${selected.customer.name || '(ohne Namen)'} · Kunden-Nr. ${selected.customer.number}`
    : selected.kind === 'loading' ? 'Lädt …'
    : 'Kein Kunde gewählt'

  const formDisabled = !isEditing || busy || !canEdit

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Kunde</ScreenTitle>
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
          {error?.isConflict && !outdated && selected.kind === 'customer' && (
            <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>
          )}
        </Banner>
      )}

      {detailError && selected.kind === 'loading' && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={() => void refetchDetail()}>Erneut laden</BannerAction>}>
          <p className="font-medium">Der Kunde konnte nicht geladen werden: {(detailError as Error).message}</p>
        </Banner>
      )}

      {optionsError && (
        <Banner tone="warning" role="alert" action={<BannerAction onClick={refetchOptions}>Erneut laden</BannerAction>}>
          <p>
            <span className="font-medium">Eine Auswahlliste konnte nicht geladen werden.</span> Kundengruppe, Bereich, Typen, Währung, Bank oder
            Preisliste sind unvollständig.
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
          <p className="font-medium">Der gewählte Kunde ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      <Split>
        {/* ---- Suche und Liste ---- */}
        <SidePane className="w-[32rem]">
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
                aria-label="Suche nach Name, Kundennummer oder Adressnummer"
                placeholder="Name, Kunden-Nr., Adr.-Nr."
                className="col-span-2"
                value={searchDraft.search}
                onChange={(event) => setSearchDraft((current) => ({ ...current, search: event.target.value }))}
              />
              <Select
                aria-label="Kundengruppe"
                value={searchDraft.groupId}
                onChange={(event) => setSearchDraft((current) => ({ ...current, groupId: event.target.value }))}
              >
                <option value="">(alle Kundengruppen)</option>
                {activeGroups.map((group) => (
                  <option key={group.id} value={group.id}>
                    {group.name}
                  </option>
                ))}
              </Select>
              <Select
                aria-label="Kundentyp"
                value={searchDraft.typeNumber}
                onChange={(event) => setSearchDraft((current) => ({ ...current, typeNumber: Number(event.target.value) }))}
              >
                <option value={0}>(alle Kundentypen)</option>
                {customerTypes.map((value) => (
                  <option key={value.id} value={value.number}>
                    {value.isDeleted ? `${value.name} (gelöscht)` : value.name}
                  </option>
                ))}
              </Select>
              <div className="col-span-2 flex items-center gap-4">
                <Checkbox checked={searchDraft.activeOnly} onChange={(checked) => setSearchDraft((current) => ({ ...current, activeOnly: checked }))}>
                  nur aktive
                </Checkbox>
                <Checkbox checked={searchDraft.blockedOnly} onChange={(checked) => setSearchDraft((current) => ({ ...current, blockedOnly: checked }))}>
                  nur gesperrte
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
                  <Th className="w-20">Kd.-Nr.</Th>
                  <Th>Name</Th>
                  <Th className="w-36">Kundengruppe</Th>
                  <Th className="w-14">Prio.</Th>
                </tr>
              </TableHead>
              <tbody>
                {(listPage?.items ?? []).map((item) => {
                  const isSelected = selection.kind === 'customer' && selection.id === item.id
                  return (
                    <Tr key={item.id} selected={isSelected} muted={!item.isActive}>
                      <Td className="tabular-nums">{item.number > 0 ? item.number : ''}</Td>
                      <Td flush>
                        {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                        <CellButton selected={isSelected} onClick={() => select({ kind: 'customer', id: item.id })}>
                          {item.name || <span className="text-ink-subtle">(ohne Adresse)</span>}
                          {!item.isActive && <span className="ml-1 text-xs">(inaktiv)</span>}
                          {item.isBlocked && <span className="ml-1 text-xs text-danger-text">(gesperrt)</span>}
                        </CellButton>
                      </Td>
                      <Td>{item.groupId === null ? '' : (groupById.get(item.groupId)?.name ?? '')}</Td>
                      <Td className="tabular-nums">{item.priority}</Td>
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
              <ListMessage dense>{criteriaActive(criteria) ? 'Kein Kunde gefunden.' : 'Noch kein Kunde erfasst.'}</ListMessage>
            )}
          </ScrollArea>

          <Bar position="bottom">
            <span className="text-xs text-ink-muted">{listPage ? `${listPage.totalCount} ${listPage.totalCount === 1 ? 'Kunde' : 'Kunden'}` : ''}</span>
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
              {/* ---- Kundenadresse ---- */}
              <Section title="Kundenadresse *">
                {draft.addressId === '' ? (
                  <>
                    {selected.kind === 'customer' && (
                      <FieldHint tone="warning" className="mb-1">
                        Dieser Kunde hat noch keine Adresse.
                      </FieldHint>
                    )}
                    <AddressPicker inputId="customer-address-search" label="Kundenadresse suchen" onPick={pickAddress} />
                    {fieldError('AddressId') && <FieldError>{fieldError('AddressId')}</FieldError>}
                  </>
                ) : (
                  <>
                    <AddressBlock address={address} loading={addressQuery.isFetching} failed={addressQuery.isError} fallbackName={draft.addressName} />
                    {nameDiffers && address !== undefined && (
                      <FieldHint tone="warning">
                        Die Liste führt diesen Kunden noch unter «{draft.addressName || '(ohne Namen)'}».{' '}
                        <LinkButton
                          inline
                          onClick={() =>
                            setEditing((current) => ({
                              ...current,
                              draft: { ...current.draft, addressName: address.displayName, addressNumber: address.number },
                            }))
                          }
                        >
                          Namen der Adresse übernehmen
                        </LinkButton>
                      </FieldHint>
                    )}
                    {!addressFixed && (
                      <LinkButton className="mt-1" onClick={clearAddress}>
                        Andere Adresse wählen
                      </LinkButton>
                    )}
                    {addressFixed && <FieldHint>Die Kundenadresse steht fest. Name und Anschrift werden in der Maske «Adresse» geändert.</FieldHint>}
                  </>
                )}
              </Section>

              {/* ---- Rechnungsadresse ---- */}
              <Section title="Rechnungsadresse">
                {draft.invoiceAddressId === '' ? (
                  <>
                    <FieldHint className="mb-1">Keine abweichende Rechnungsadresse: Es gilt die Kundenadresse.</FieldHint>
                    <AddressPicker inputId="customer-invoice-address-search" label="Rechnungsadresse suchen" onPick={pickInvoiceAddress} />
                  </>
                ) : (
                  <>
                    <AddressBlock address={invoiceAddress} loading={invoiceAddressQuery.isFetching} failed={invoiceAddressQuery.isError} fallbackName="" />
                    <LinkButton className="mt-1" onClick={() => setField('invoiceAddressId', '')}>
                      Rechnungsadresse entfernen
                    </LinkButton>
                  </>
                )}
              </Section>

              {/* ---- Liefer- und Abholadresse (selten gebraucht) ---- */}
              <ExtraAddressSection
                title="Lieferadresse"
                emptyHint="Keine abweichende Lieferadresse."
                inputId="customer-delivery-address-search"
                searchLabel="Lieferadresse suchen"
                removeLabel="Lieferadresse entfernen"
                addressId={draft.deliveryAddressId}
                error={fieldError('DeliveryAddressId')}
                onPick={(picked) => pickExtraAddress('deliveryAddressId', picked)}
                onClear={() => setField('deliveryAddressId', '')}
              />
              <ExtraAddressSection
                title="Abholadresse"
                emptyHint="Keine abweichende Abholadresse."
                inputId="customer-pickup-address-search"
                searchLabel="Abholadresse suchen"
                removeLabel="Abholadresse entfernen"
                addressId={draft.pickupAddressId}
                error={fieldError('PickupAddressId')}
                onPick={(picked) => pickExtraAddress('pickupAddressId', picked)}
                onClear={() => setField('pickupAddressId', '')}
              />
            </div>

            <div className="grid grid-cols-1 gap-x-8 gap-y-4 xl:grid-cols-2">
              <FormGrid>
                <Label>Kunden-Nr.</Label>
                <p className="py-1.5 tabular-nums text-ink-muted">
                  {selected.kind === 'customer' ? selected.customer.number : <span className="text-ink-subtle">wird beim Speichern vergeben</span>}
                  {draft.addressNumber > 0 && <span className="ml-4 text-ink-subtle">Adr.-Nr. {draft.addressNumber}</span>}
                </p>

                <Label htmlFor="customer-priority">Priorität</Label>
                <Field error={fieldError('Priority')}>
                  <TextInput
                    id="customer-priority"
                    inputMode="numeric"
                    className="max-w-24"
                    maxLength={9}
                    aria-invalid={fieldError('Priority') !== undefined}
                    value={draft.priority}
                    onChange={(event) => setText('priority', event.target.value, 'Priority')}
                  />
                </Field>

                <Label htmlFor="customer-group">Kundengruppe</Label>
                <Field error={fieldError('GroupId')}>
                  <Select id="customer-group" value={draft.groupId} onChange={(event) => setText('groupId', event.target.value, 'GroupId')}>
                    <option value="">(keine)</option>
                    {!draftGroupListed && <option value={draft.groupId}>{groupQuery.data === undefined ? '…' : '(gelöschte Kundengruppe)'}</option>}
                    {activeGroups.map((group) => (
                      <option key={group.id} value={group.id}>
                        {group.name}
                      </option>
                    ))}
                  </Select>
                </Field>

                <Label htmlFor="customer-type">Kundentyp</Label>
                <TypeSelect
                  id="customer-type"
                  value={draft.typeNumber}
                  values={customerTypes}
                  loaded={customerTypeQuery.data !== undefined}
                  noneLabel="(keiner)"
                  onChange={(value) => setField('typeNumber', value)}
                />

                <Label htmlFor="customer-currency">Währung</Label>
                <CurrencySelect
                  id="customer-currency"
                  value={draft.currencyId}
                  currencies={currencies}
                  loaded={currencyQuery.data !== undefined}
                  onChange={(value) => setField('currencyId', value)}
                />

                <Label htmlFor="customer-currency2">Währung 2</Label>
                <CurrencySelect
                  id="customer-currency2"
                  value={draft.secondCurrencyId}
                  currencies={currencies}
                  loaded={currencyQuery.data !== undefined}
                  onChange={(value) => setField('secondCurrencyId', value)}
                />

                <Label htmlFor="customer-bank">Bank</Label>
                <Select id="customer-bank" value={draft.bankId} onChange={(event) => setField('bankId', event.target.value)}>
                  <option value="">(keine)</option>
                  {draft.bankId !== '' && !banks.some((bank) => bank.id === draft.bankId) && (
                    <option value={draft.bankId}>{bankQuery.data === undefined ? '…' : '(gelöschte Bank)'}</option>
                  )}
                  {banks.map((bank) => (
                    <option key={bank.id} value={bank.id}>
                      {bank.label}
                    </option>
                  ))}
                </Select>

                <Label htmlFor="customer-price-list">Preisliste</Label>
                <Field error={fieldError('PriceListId')}>
                  <Select
                    id="customer-price-list"
                    value={draft.priceListId}
                    onChange={(event) => setText('priceListId', event.target.value, 'PriceListId')}
                  >
                    <option value="">(keine)</option>
                    {!draftPriceListListed && (
                      <option value={draft.priceListId}>
                        {draftPriceList ? `${draftPriceList.name} (anderer Bereich)` : priceListQuery.data === undefined ? '…' : '(nicht verfügbar)'}
                      </option>
                    )}
                    {selectablePriceLists.map((list) => (
                      <option key={list.id} value={list.id}>
                        {priceListLabel(list)}
                      </option>
                    ))}
                  </Select>
                  {legacyPriceListNumber !== null && (
                    <FieldHint>
                      Altsystem: Preisliste Nr. {legacyPriceListNumber}
                      {legacyPriceList ? ` («${legacyPriceList.name}»)` : ''}
                    </FieldHint>
                  )}
                </Field>
              </FormGrid>

              <FormGrid>
                <Label htmlFor="customer-account-proposal">Kontierungsvorschlag</Label>
                <TypeSelect
                  id="customer-account-proposal"
                  value={draft.accountProposalNumber}
                  values={accountProposals}
                  loaded={accountProposalQuery.data !== undefined}
                  onChange={(value) => setField('accountProposalNumber', value)}
                />

                <Label htmlFor="customer-department">Bereich</Label>
                <div>
                  <Select
                    id="customer-department"
                    disabled={departmentLocked}
                    value={draft.departmentId}
                    onChange={(event) => setText('departmentId', event.target.value, 'DepartmentId')}
                  >
                    <option value="">(keiner)</option>
                    {!draftDepartmentListed && (
                      <option value={draft.departmentId}>
                        {draftDepartment ? `${draftDepartment.name} (gelöscht)` : departmentQuery.data === undefined ? '…' : '(unbekannter Bereich)'}
                      </option>
                    )}
                    {activeDepartments.map((department) => (
                      <option key={department.id} value={department.id}>
                        {department.name}
                      </option>
                    ))}
                  </Select>
                  {departmentLocked && <FieldHint>Änderbar nur beim Kontierungsvorschlag mit der Nummer {accountProposalByDepartment}.</FieldHint>}
                </div>

                <Label htmlFor="customer-payment-term">Zahlungskondition</Label>
                <TypeSelect
                  id="customer-payment-term"
                  value={draft.paymentTermNumber}
                  values={paymentTerms}
                  loaded={paymentTermQuery.data !== undefined}
                  noneLabel="(keine)"
                  onChange={(value) => setField('paymentTermNumber', value)}
                />

                <Label htmlFor="customer-discount">Rabatt (%)</Label>
                <Field error={fieldError('DiscountPercent')}>
                  <TextInput
                    id="customer-discount"
                    inputMode="decimal"
                    className="max-w-24"
                    maxLength={6}
                    aria-invalid={fieldError('DiscountPercent') !== undefined}
                    value={draft.discountPercent}
                    onChange={(event) => setText('discountPercent', event.target.value, 'DiscountPercent')}
                  />
                </Field>

                <Label htmlFor="customer-warehouse-period">Abr.-Periode (Lager)</Label>
                <Field error={fieldError('WarehouseInvoicingPeriod')}>
                  <TextInput
                    id="customer-warehouse-period"
                    inputMode="numeric"
                    className="max-w-24"
                    maxLength={9}
                    aria-invalid={fieldError('WarehouseInvoicingPeriod') !== undefined}
                    value={draft.warehouseInvoicingPeriod}
                    onChange={(event) => setText('warehouseInvoicingPeriod', event.target.value, 'WarehouseInvoicingPeriod')}
                  />
                </Field>

                <Label htmlFor="customer-rental-period">Abr.-Periode (Miete)</Label>
                <Field error={fieldError('RentalInvoicingPeriod')}>
                  <TextInput
                    id="customer-rental-period"
                    inputMode="numeric"
                    className="max-w-24"
                    maxLength={9}
                    aria-invalid={fieldError('RentalInvoicingPeriod') !== undefined}
                    value={draft.rentalInvoicingPeriod}
                    onChange={(event) => setText('rentalInvoicingPeriod', event.target.value, 'RentalInvoicingPeriod')}
                  />
                </Field>

                <Label>Status</Label>
                <div>
                  <div className="flex flex-wrap items-center gap-x-6 gap-y-1 py-1.5">
                    <Checkbox
                      className="whitespace-nowrap"
                      label="Aktiv"
                      checked={draft.isActive}
                      disabled={!isAdministrator}
                      title={isAdministrator ? undefined : 'Nur ein Administrator ändert dieses Kennzeichen'}
                      onChange={(value) => setField('isActive', value)}
                    />
                    <Checkbox className="whitespace-nowrap" label="Kunde gesperrt" checked={draft.isBlocked} onChange={(value) => setField('isBlocked', value)} />
                  </div>
                  {!isAdministrator && canEdit && <FieldHint className="mt-0">«Aktiv» ändert nur ein Administrator.</FieldHint>}
                </div>

                <Label htmlFor="customer-inactive-from">Inaktiv ab</Label>
                <TextInput
                  id="customer-inactive-from"
                  type="date"
                  className="max-w-44"
                  value={draft.inactiveFrom}
                  onChange={(event) => setText('inactiveFrom', event.target.value, 'InactiveFrom')}
                />
              </FormGrid>
            </div>

            {/* ---- Bewilligung ---- */}
            <Section title="Bewilligung">
              <div className="flex flex-wrap gap-x-6 gap-y-1">
                {offeredLicenses.map((license) => (
                  <Checkbox
                    key={license.id}
                    className="whitespace-nowrap"
                    label={license.name}
                    checked={draft.licenseTypeNumbers.includes(license.number)}
                    onChange={(value) => toggleLicense(license.number, value)}
                  />
                ))}
                {otherLicenseNumbers.map((number) => {
                  const known = licenses.find((license) => license.number === number)
                  return (
                    <Checkbox
                      key={`other-${number}`}
                      className="whitespace-nowrap"
                      label={known ? `${known.name} (gelöscht)` : licenseQuery.data === undefined ? '…' : `(unbekannte Bewilligung ${number})`}
                      checked
                      onChange={(value) => toggleLicense(number, value)}
                    />
                  )
                })}
                {offeredLicenses.length === 0 && otherLicenseNumbers.length === 0 && (
                  <p className="text-sm text-ink-subtle">{licenseQuery.data === undefined ? 'Lädt …' : 'Es sind keine Bewilligungen erfasst (Maske «Typen»).'}</p>
                )}
              </div>
            </Section>

            {/* ---- Bemerkungen ---- */}
            <Section title={<label htmlFor="customer-remarks">Bemerkungen</label>}>
              <Field error={fieldError('Remarks')}>
                <Textarea
                  id="customer-remarks"
                  className="min-h-28"
                  maxLength={customerLimits.remarks}
                  value={draft.remarks}
                  onChange={(event) => setText('remarks', event.target.value, 'Remarks')}
                />
              </Field>
            </Section>
          </Fieldset>
          {/* Enter in einem Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
          <button type="submit" hidden disabled={!canSave} />
        </MainPane>
      </Split>
    </Screen>
  )
}

/**
 * Abweichende Liefer- oder Abholadresse: gewählt über die Adresssuche wie die Rechnungsadresse,
 * angezeigt als Anschrift. Die Adresse wird einzeln geladen.
 */
function ExtraAddressSection(props: {
  title: string
  emptyHint: string
  inputId: string
  searchLabel: string
  removeLabel: string
  /** Id der gewählten Adresse; leer = keine. */
  addressId: string
  error: string | undefined
  onPick: (address: AddressOption) => void
  onClear: () => void
}) {
  const query = useQuery({
    queryKey: addressOptionQueryKey(props.addressId),
    queryFn: () => addressApi.option(props.addressId),
    enabled: props.addressId !== '',
  })
  const address = props.addressId !== '' && query.data?.id === props.addressId ? query.data : undefined
  return (
    <Section title={props.title}>
      {props.addressId === '' ? (
        <>
          <FieldHint className="mb-1">{props.emptyHint}</FieldHint>
          <AddressPicker inputId={props.inputId} label={props.searchLabel} onPick={props.onPick} />
        </>
      ) : (
        <>
          <AddressBlock address={address} loading={query.isFetching} failed={query.isError} fallbackName="" />
          <LinkButton className="mt-1" onClick={props.onClear}>
            {props.removeLabel}
          </LinkButton>
        </>
      )}
      {props.error && <FieldError>{props.error}</FieldError>}
    </Section>
  )
}

/**
 * Auswahl eines Werts der Maske «Typen»; gespeichert wird seine Nummer. Mit `noneLabel` gibt es
 * den Eintrag «keiner» (Nummer 0). Eine gespeicherte Nummer, die die Auswahl nicht anbietet,
 * bleibt als eigener Eintrag stehen – sonst ginge sie beim Speichern still verloren.
 */
function TypeSelect(props: {
  id: string
  value: number
  values: readonly TypeValueItem[]
  /** Die Werte sind geladen; vorher lässt sich eine unbekannte Nummer nicht beurteilen. */
  loaded: boolean
  noneLabel?: string
  onChange: (value: number) => void
}) {
  const offered = props.values.filter((value) => !value.isDeleted)
  const current = props.values.find((value) => value.number === props.value)
  const listed = (props.value === 0 && props.noneLabel !== undefined) || offered.some((value) => value.number === props.value)
  return (
    <Select id={props.id} value={props.value} onChange={(event) => props.onChange(Number(event.target.value))}>
      {props.noneLabel !== undefined && <option value={0}>{props.noneLabel}</option>}
      {!listed && (
        <option value={props.value}>{current ? `${current.name} (gelöscht)` : !props.loaded ? '…' : `(unbekannter Wert ${props.value})`}</option>
      )}
      {offered.map((value) => (
        <option key={value.id} value={value.number}>
          {value.name}
        </option>
      ))}
    </Select>
  )
}

/** Auswahl einer Währung. Ein gespeicherter Wert, den die Liste nicht (mehr) führt, bleibt als eigener Eintrag stehen. */
function CurrencySelect(props: { id: string; value: string; currencies: readonly CurrencyOption[]; loaded: boolean; onChange: (value: string) => void }) {
  const listed = props.value === '' || props.currencies.some((currency) => currency.id === props.value)
  return (
    <Select id={props.id} value={props.value} onChange={(event) => props.onChange(event.target.value)}>
      <option value="">(keine)</option>
      {!listed && <option value={props.value}>{!props.loaded ? '…' : '(gelöschte Währung)'}</option>}
      {props.currencies.map((currency) => (
        <option key={currency.id} value={currency.id}>
          {currency.label}
        </option>
      ))}
    </Select>
  )
}

/** Anschrift einer Adresse, nur lesbar. Texte werden als Text ausgegeben, nie als HTML. */
function AddressBlock(props: { address: AddressOption | undefined; loading: boolean; failed: boolean; fallbackName: string }) {
  const address = props.address
  if (address === undefined) {
    return (
      <div className="text-sm">
        {props.fallbackName !== '' && <p className="font-medium text-ink">{props.fallbackName}</p>}
        <p className={props.failed ? 'text-danger-text' : 'text-ink-subtle'}>
          {props.failed ? 'Die Adresse konnte nicht geladen werden.' : props.loading ? 'Lädt …' : ''}
        </p>
      </div>
    )
  }
  const lines = [address.addressLine1, address.addressLine2, address.streetAndNumber, address.postBox, [address.zip, address.city].filter((part) => part !== '').join(' ')].filter(
    (line) => line !== '',
  )
  const contact = [address.phone, address.mobile, address.email].filter((part) => part !== '').join(' · ')
  return (
    <div className="text-sm text-ink">
      <p className="font-medium">
        {address.displayName || '(ohne Namen)'}
        {address.number > 0 && <span className="ml-2 font-normal text-ink-subtle">Adr.-Nr. {address.number}</span>}
        {address.isDeleted && <span className="ml-2 text-xs font-normal text-danger-text">(gelöscht)</span>}
        {!address.isDeleted && !address.isActive && <span className="ml-2 text-xs font-normal text-ink-subtle">(inaktiv)</span>}
      </p>
      {lines.map((line, index) => (
        <p key={`${index}-${line}`}>{line}</p>
      ))}
      {contact !== '' && <p className="text-xs text-ink-subtle">{contact}</p>}
    </div>
  )
}

/**
 * Sucht Adressen auf dem Server und bietet die ersten Treffer zur Wahl an. Es gibt über 70 000
 * Adressen; sie werden nie alle geladen.
 */
function AddressPicker(props: { inputId: string; label: string; onPick: (address: AddressOption) => void }) {
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const search = useMemo(() => ({ search: term, take: 20 }), [term])
  const { data, isFetching, error } = useQuery({
    queryKey: addressOptionsQueryKey(search),
    queryFn: () => addressApi.options(search),
    enabled: term !== '',
  })
  const start = () => setTerm(text.trim())
  return (
    <div>
      <div className="flex gap-2">
        <SearchInput
          id={props.inputId}
          type="search"
          aria-label={props.label}
          placeholder="Name, Vorname, Ort, PLZ, Adress-Nr."
          value={text}
          onChange={(event) => setText(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
              // Enter sucht; das Formular des Kunden wird dadurch nicht gespeichert.
              event.preventDefault()
              start()
            }
          }}
        />
        <Button disabled={text.trim() === ''} onClick={start}>
          Suchen
        </Button>
      </div>
      {term !== '' && (
        <ResultList>
          {isFetching && <ResultMessage>Sucht …</ResultMessage>}
          {error && <ResultMessage tone="error">{(error as Error).message}</ResultMessage>}
          {!isFetching && !error && data?.length === 0 && <ResultMessage>Keine Adresse gefunden.</ResultMessage>}
          {(data ?? []).map((option) => (
            <ResultItem
              key={option.id}
              onClick={() => {
                props.onPick(option)
                setText('')
                setTerm('')
              }}
              detail={[option.streetAndNumber, [option.zip, option.city].filter((part) => part !== '').join(' '), option.number > 0 ? `Nr. ${option.number}` : '']
                .filter((part) => part !== '')
                .join(' · ')}
            >
              {option.displayName || '(ohne Namen)'}
            </ResultItem>
          ))}
        </ResultList>
      )}
    </div>
  )
}
