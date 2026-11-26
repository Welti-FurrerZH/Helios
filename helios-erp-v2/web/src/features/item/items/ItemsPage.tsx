import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Bar,
  CellButton,
  Checkbox,
  Field,
  FieldHint,
  Fieldset,
  FormGrid,
  Label,
  ListMessage,
  MainPane,
  NumberInput,
  Pager,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
  SearchInput,
  Section,
  SegmentedControl,
  type SegmentItem,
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
import { resourceFunctionApi, resourceFunctionOptionsQueryKey } from '../../employee/functions/resourceFunctionApi'
import { ledgerAccountApi, ledgerAccountOptionsQueryKey } from '../../finance/ledgeraccounts/ledgerAccountApi'
import { vatApi } from '../../finance/vat/vatApi'
import { departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import { itemGroupApi, itemGroupOptionsQueryKey } from '../groups/itemGroupApi'
import {
  type Item,
  type ItemInput,
  type ItemLanguage,
  itemApi,
  itemCategoryOptionsQueryKey,
  itemDetailQueryKey,
  itemLanguages,
  itemLimits,
  itemListQueryKey,
  itemListQueryPrefix,
  itemOptionsQueryPrefix,
  itemRules,
  itemUnitTypeKey,
} from './itemApi'

// Maske «Artikel» (Original: Context «Item»).
// Links die Liste der Artikel, rechts das Formular des gewählten Artikels in den drei Gruppen des
// Originals (Artikel, Rechnung, Menge). Anders als im Original lädt die Maske nicht alle Artikel
// auf einmal: gesucht und geblättert wird auf dem Server. Der gewählte Artikel wird einzeln
// geladen; sein Formular hängt damit nicht davon ab, welche Seite der Liste gerade sichtbar ist.
// Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S).
// Bezeichnung und Beschreibung werden je Sprache geführt (Entscheid C-025), umgeschaltet wie in
// der Maske «Textblock»: Deutsch ist die Hauptsprache und Pflicht, die übrigen Sprachen sind
// freiwillig; fehlt dort ein Text, gilt beim Lesen der deutsche.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu wird einzeln geladen. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'item'; id: string }

/**
 * Die Auswahl zusammen mit ihrem Datensatz. Solange der Datensatz noch lädt (oder nicht geladen
 * werden kann), ist die Auswahl «pending»: Das Formular ist dann gesperrt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'pending'; id: string } | { kind: 'item'; item: Item }

interface Draft {
  /** Bezeichnung auf Deutsch; die übrigen Sprachen sind leer, wo die deutsche gilt. */
  name: string
  nameFr: string
  nameIt: string
  nameEn: string
  /** Beschreibung auf Deutsch; die übrigen Sprachen sind leer, wo die deutsche gilt. */
  description: string
  descriptionFr: string
  descriptionIt: string
  descriptionEn: string
  number: string
  number1: string
  number2: string
  number3: string
  number4: string
  /** Verweise als Text: die Id oder leer für «kein Verweis». */
  groupId: string
  categoryId: string
  unitNumber: number
  manufacturer: string
  /** Beträge und Mengen als Text, damit auch eine halbfertige Eingabe im Feld stehen bleibt. */
  purchasePrice: string
  valuePrice: string
  volume: string
  minQuantity: string
  quantityOnPallet: string
  ledgerAccountDomesticId: string
  ledgerAccountExportId: string
  vatCodeDomesticId: string
  vatCodeExportId: string
  employeeFunctionId: string
  vehicleFunctionId: string
  departmentId: string
  isDiscountAllowed: boolean
  isFlatPrice: boolean
  isOverwritable: boolean
  hasSerialNumbers: boolean
  isWarehouseBox: boolean
  printOnEmptyMaterialSlip: boolean
  isActive: boolean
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

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API (z. B. «Name»). */
type FieldErrors = Partial<Record<string, string>>

/** Eintrag einer Auswahlliste des Formulars. */
interface RefOption {
  id: string
  label: string
}

const noItems: Item[] = []
const noOptions: RefOption[] = []
const noFieldErrors: FieldErrors = {}

/** Zeilen je Seite der Liste. */
const pageSize = 50

/** Wartezeit nach der letzten Eingabe im Suchfeld, bevor gesucht wird. */
const searchDelayMs = 300

/** Auch gelöschte Werte, damit die Nummer in einem bestehenden Artikel beschriftet werden kann. */
const unitLookupOptions = { includeDeleted: true } as const

const employeeFunctionFilter = { target: 'Employee', includeInactive: true } as const
const vehicleFunctionFilter = { target: 'Vehicle', includeInactive: true } as const

/** Wie in der Maske «Buchungskonto»: derselbe Schlüssel, damit beide Masken denselben Stand teilen. */
const departmentOptionsParams = { includeDeleted: true } as const
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', 'includeDeleted'] as const

/** Beginnt mit dem Schlüssel der Maske «MwSt.», die ihn nach jeder Änderung für veraltet erklärt. */
const vatOptionsQueryKey = ['finance', 'vat', 'valid', 'today'] as const

const amountText = (value: number): string => value.toFixed(2)

const languageLabels: Record<ItemLanguage, string> = { de: 'Deutsch', fr: 'Französisch', it: 'Italienisch', en: 'Englisch' }

type NameKey = 'name' | 'nameFr' | 'nameIt' | 'nameEn'
type DescriptionKey = 'description' | 'descriptionFr' | 'descriptionIt' | 'descriptionEn'

/** Feld des Formulars, das die Bezeichnung in einer Sprache hält. */
const nameKeyOf: Record<ItemLanguage, NameKey> = { de: 'name', fr: 'nameFr', it: 'nameIt', en: 'nameEn' }

/** Feld des Formulars, das die Beschreibung in einer Sprache hält. */
const descriptionKeyOf: Record<ItemLanguage, DescriptionKey> = {
  de: 'description',
  fr: 'descriptionFr',
  it: 'descriptionIt',
  en: 'descriptionEn',
}

const emptyDraft = (): Draft => ({
  name: '',
  nameFr: '',
  nameIt: '',
  nameEn: '',
  description: '',
  descriptionFr: '',
  descriptionIt: '',
  descriptionEn: '',
  number: '',
  number1: '',
  number2: '',
  number3: '',
  number4: '',
  groupId: '',
  categoryId: '',
  unitNumber: 0,
  manufacturer: '',
  purchasePrice: amountText(0),
  valuePrice: amountText(0),
  volume: amountText(0),
  minQuantity: amountText(0),
  quantityOnPallet: amountText(0),
  ledgerAccountDomesticId: '',
  ledgerAccountExportId: '',
  vatCodeDomesticId: '',
  vatCodeExportId: '',
  employeeFunctionId: '',
  vehicleFunctionId: '',
  departmentId: '',
  isDiscountAllowed: false,
  isFlatPrice: false,
  isOverwritable: false,
  hasSerialNumbers: false,
  isWarehouseBox: false,
  printOnEmptyMaterialSlip: false,
  // Ein neuer Artikel soll in der Auswahl der Belege erscheinen.
  isActive: true,
})

const draftOf = (item: Item): Draft => ({
  name: item.name,
  nameFr: item.nameFr,
  nameIt: item.nameIt,
  nameEn: item.nameEn,
  description: item.description,
  descriptionFr: item.descriptionFr,
  descriptionIt: item.descriptionIt,
  descriptionEn: item.descriptionEn,
  number: item.number,
  number1: item.number1,
  number2: item.number2,
  number3: item.number3,
  number4: item.number4,
  groupId: item.groupId ?? '',
  categoryId: item.categoryId ?? '',
  unitNumber: item.unitNumber,
  manufacturer: item.manufacturer,
  purchasePrice: amountText(item.purchasePrice),
  valuePrice: amountText(item.valuePrice),
  volume: amountText(item.volume),
  minQuantity: amountText(item.minQuantity),
  quantityOnPallet: amountText(item.quantityOnPallet),
  ledgerAccountDomesticId: item.ledgerAccountDomesticId ?? '',
  ledgerAccountExportId: item.ledgerAccountExportId ?? '',
  vatCodeDomesticId: item.vatCodeDomesticId ?? '',
  vatCodeExportId: item.vatCodeExportId ?? '',
  employeeFunctionId: item.employeeFunctionId ?? '',
  vehicleFunctionId: item.vehicleFunctionId ?? '',
  departmentId: item.departmentId ?? '',
  isDiscountAllowed: item.isDiscountAllowed,
  isFlatPrice: item.isFlatPrice,
  isOverwritable: item.isOverwritable,
  hasSerialNumbers: item.hasSerialNumbers,
  isWarehouseBox: item.isWarehouseBox,
  printOnEmptyMaterialSlip: item.printOnEmptyMaterialSlip,
  isActive: item.isActive,
})

const keyOf = (selected: Selected): string =>
  selected.kind === 'item' ? `item:${selected.item.id}`
  : selected.kind === 'pending' ? `item:${selected.id}`
  : selected.kind

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'item' ? selected.item.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft = selected.kind === 'item' ? draftOf(selected.item) : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const hasChanges = (editing: Editing): boolean =>
  (Object.keys(editing.draft) as (keyof Draft)[]).some((key) => editing.draft[key] !== editing.original[key])

/**
 * Liest einen Betrag oder eine Menge: höchstens zwei Nachkommastellen, nicht negativ, höchstens
 * `max`. Tausendertrennzeichen (Apostroph, Leerzeichen) und ein Komma als Dezimalzeichen sind
 * erlaubt. Leer gilt als 0; `null`, wenn die Eingabe keine solche Zahl ist.
 */
function parseAmount(text: string, max: number): number | null {
  const cleaned = text.trim().replace(/['’\s]/g, '').replace(',', '.')
  if (cleaned === '') {
    return 0
  }
  if (!/^\d{1,8}(\.\d{1,2})?$/.test(cleaned)) {
    return null
  }
  const value = Number(cleaned)
  return value <= max ? value : null
}

type AmountKey = 'purchasePrice' | 'valuePrice' | 'volume' | 'minQuantity' | 'quantityOnPallet'

const amountFields: readonly { key: AmountKey; property: string; max: number }[] = [
  { key: 'purchasePrice', property: 'PurchasePrice', max: itemLimits.amountMax },
  { key: 'valuePrice', property: 'ValuePrice', max: itemLimits.amountMax },
  { key: 'volume', property: 'Volume', max: itemLimits.volumeMax },
  { key: 'minQuantity', property: 'MinQuantity', max: itemLimits.amountMax },
  { key: 'quantityOnPallet', property: 'QuantityOnPallet', max: itemLimits.amountMax },
]

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Die Bezeichnung ist auf Deutsch
 * Pflicht, Beträge und Mengen sind Zahlen im erlaubten Bereich (Original: Validatoren
 * «Currency.Default.Min0», «Number.Min0», «Number.Min0.Max10000»). Die Längen begrenzen die Eingabefelder.
 */
function checkDraft(draft: Draft): FieldErrors {
  const errors: FieldErrors = {}
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte eine Bezeichnung auf Deutsch eingeben.'
  }
  for (const field of amountFields) {
    if (parseAmount(draft[field.key], field.max) === null) {
      errors[field.property] = `Bitte eine Zahl von 0 bis ${field.max} mit höchstens zwei Nachkommastellen eingeben.`
    }
  }
  return errors
}

const idOrNull = (value: string): string | null => (value === '' ? null : value)

/** Die Eingaben in der Form der API; nur aufrufen, wenn `checkDraft` nichts beanstandet hat. */
function inputOf(draft: Draft): ItemInput {
  return {
    name: draft.name.trim(),
    nameFr: draft.nameFr.trim(),
    nameIt: draft.nameIt.trim(),
    nameEn: draft.nameEn.trim(),
    description: draft.description.trim(),
    descriptionFr: draft.descriptionFr.trim(),
    descriptionIt: draft.descriptionIt.trim(),
    descriptionEn: draft.descriptionEn.trim(),
    number: draft.number.trim(),
    number1: draft.number1.trim(),
    number2: draft.number2.trim(),
    number3: draft.number3.trim(),
    number4: draft.number4.trim(),
    groupId: idOrNull(draft.groupId),
    categoryId: idOrNull(draft.categoryId),
    unitNumber: draft.unitNumber,
    manufacturer: draft.manufacturer.trim(),
    purchasePrice: parseAmount(draft.purchasePrice, itemLimits.amountMax) ?? 0,
    valuePrice: parseAmount(draft.valuePrice, itemLimits.amountMax) ?? 0,
    volume: parseAmount(draft.volume, itemLimits.volumeMax) ?? 0,
    minQuantity: parseAmount(draft.minQuantity, itemLimits.amountMax) ?? 0,
    quantityOnPallet: parseAmount(draft.quantityOnPallet, itemLimits.amountMax) ?? 0,
    ledgerAccountDomesticId: idOrNull(draft.ledgerAccountDomesticId),
    ledgerAccountExportId: idOrNull(draft.ledgerAccountExportId),
    vatCodeDomesticId: idOrNull(draft.vatCodeDomesticId),
    vatCodeExportId: idOrNull(draft.vatCodeExportId),
    employeeFunctionId: idOrNull(draft.employeeFunctionId),
    vehicleFunctionId: idOrNull(draft.vehicleFunctionId),
    departmentId: idOrNull(draft.departmentId),
    isDiscountAllowed: draft.isDiscountAllowed,
    isFlatPrice: draft.isFlatPrice,
    isOverwritable: draft.isOverwritable,
    hasSerialNumbers: draft.hasSerialNumbers,
    isWarehouseBox: draft.isWarehouseBox,
    printOnEmptyMaterialSlip: draft.printOnEmptyMaterialSlip,
    isActive: draft.isActive,
  }
}

/** Feldname der API zu einem Feld des Formulars. */
const propertyOf: Record<keyof Draft, string> = {
  name: 'Name',
  nameFr: 'NameFr',
  nameIt: 'NameIt',
  nameEn: 'NameEn',
  description: 'Description',
  descriptionFr: 'DescriptionFr',
  descriptionIt: 'DescriptionIt',
  descriptionEn: 'DescriptionEn',
  number: 'Number',
  number1: 'Number1',
  number2: 'Number2',
  number3: 'Number3',
  number4: 'Number4',
  groupId: 'GroupId',
  categoryId: 'CategoryId',
  unitNumber: 'UnitNumber',
  manufacturer: 'Manufacturer',
  purchasePrice: 'PurchasePrice',
  valuePrice: 'ValuePrice',
  volume: 'Volume',
  minQuantity: 'MinQuantity',
  quantityOnPallet: 'QuantityOnPallet',
  ledgerAccountDomesticId: 'LedgerAccountDomesticId',
  ledgerAccountExportId: 'LedgerAccountExportId',
  vatCodeDomesticId: 'VatCodeDomesticId',
  vatCodeExportId: 'VatCodeExportId',
  employeeFunctionId: 'EmployeeFunctionId',
  vehicleFunctionId: 'VehicleFunctionId',
  departmentId: 'DepartmentId',
  isDiscountAllowed: 'IsDiscountAllowed',
  isFlatPrice: 'IsFlatPrice',
  isOverwritable: 'IsOverwritable',
  hasSerialNumbers: 'HasSerialNumbers',
  isWarehouseBox: 'IsWarehouseBox',
  printOnEmptyMaterialSlip: 'PrintOnEmptyMaterialSlip',
  isActive: 'IsActive',
}

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Partial<Record<string, string>> = {
  Name: 'item-name',
  PurchasePrice: 'item-purchase-price',
  ValuePrice: 'item-value-price',
  Volume: 'item-volume',
  MinQuantity: 'item-min-quantity',
  QuantityOnPallet: 'item-quantity-on-pallet',
}

/** Geschäftsregel der API, die zu einem Feld gehört. */
const ruleOf: Partial<Record<string, string>> = {
  GroupId: itemRules.groupNotFound,
  CategoryId: itemRules.categoryNotFound,
}

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Der Artikel, der geändert wird; `null` für einen neuen. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: ItemInput
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const isNotFound = (failure: unknown): boolean => failure instanceof ApiError && failure.status === 404

export function ItemsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('item.items.edit')
  const canRemove = hasPermission('item.items.delete')

  // --- Liste: Suche, Filter und Seite ------------------------------------------------------
  const [searchText, setSearchText] = useState('')
  const [search, setSearch] = useState('')
  const [onlyActive, setOnlyActive] = useState(false)
  const [groupFilter, setGroupFilter] = useState('')
  const [page, setPage] = useState(1)

  // Gesucht wird erst, wenn die Eingabe einen Augenblick ruht; eine neue Suche beginnt auf Seite 1.
  useEffect(() => {
    const timer = window.setTimeout(() => {
      setSearch(searchText.trim())
      setPage(1)
    }, searchDelayMs)
    return () => window.clearTimeout(timer)
  }, [searchText])

  const listFilter = useMemo(
    () => ({
      search,
      isActive: onlyActive ? true : undefined,
      groupId: groupFilter === '' ? undefined : groupFilter,
      page,
      pageSize,
    }),
    [search, onlyActive, groupFilter, page],
  )
  const list = useQuery({
    queryKey: itemListQueryKey(listFilter),
    queryFn: () => itemApi.list(listFilter),
    // Beim Blättern und Suchen bleibt die bisherige Seite stehen, bis die neue geladen ist.
    placeholderData: keepPreviousData,
  })
  const items = list.data?.items ?? noItems
  const totalCount = list.data?.totalCount ?? 0
  const totalPages = Math.max(1, list.data?.totalPages ?? 1)

  // --- Auswahllisten (verlangen nur eine Anmeldung) ----------------------------------------
  const groupsQuery = useQuery({ queryKey: itemGroupOptionsQueryKey(), queryFn: () => itemGroupApi.options() })
  const categoriesQuery = useQuery({ queryKey: itemCategoryOptionsQueryKey, queryFn: itemApi.categoryOptions })
  const unitsQuery = useQuery({
    queryKey: typeLookupQueryKey(itemUnitTypeKey, unitLookupOptions),
    queryFn: () => typesApi.lookup(itemUnitTypeKey, unitLookupOptions),
  })
  const ledgerQuery = useQuery({ queryKey: ledgerAccountOptionsQueryKey(), queryFn: () => ledgerAccountApi.options() })
  const vatQuery = useQuery({ queryKey: vatOptionsQueryKey, queryFn: () => vatApi.listValid() })
  const employeeFunctionsQuery = useQuery({
    queryKey: resourceFunctionOptionsQueryKey(employeeFunctionFilter),
    queryFn: () => resourceFunctionApi.options(employeeFunctionFilter),
  })
  const vehicleFunctionsQuery = useQuery({
    queryKey: resourceFunctionOptionsQueryKey(vehicleFunctionFilter),
    queryFn: () => resourceFunctionApi.options(vehicleFunctionFilter),
  })
  const departmentsQuery = useQuery({ queryKey: departmentOptionsQueryKey, queryFn: () => departmentsApi.options(departmentOptionsParams) })

  const referenceQueries = [groupsQuery, categoriesQuery, unitsQuery, ledgerQuery, vatQuery, employeeFunctionsQuery, vehicleFunctionsQuery, departmentsQuery]
  const referencesFailed = referenceQueries.some((query) => query.error !== null)
  const refetchReferences = () => {
    for (const query of referenceQueries) {
      void query.refetch()
    }
  }

  const groupOptions = useMemo<RefOption[]>(
    () => (groupsQuery.data ?? []).map((group) => ({ id: group.id, label: [group.number, group.name].filter((part) => part !== '').join(' ') })),
    [groupsQuery.data],
  )
  const categoryOptions = useMemo<RefOption[]>(
    () => (categoriesQuery.data ?? []).map((category) => ({ id: category.id, label: category.name || category.number || '(ohne Bezeichnung)' })),
    [categoriesQuery.data],
  )
  const ledgerOptions = useMemo<RefOption[]>(
    () =>
      (ledgerQuery.data ?? []).map((account) => ({
        id: account.id,
        label: [account.accountNumber, account.description].filter((part) => part !== '').join(' '),
      })),
    [ledgerQuery.data],
  )
  const vatOptions = useMemo<RefOption[]>(
    () =>
      (vatQuery.data ?? []).map((code) => ({
        id: code.vatCodeId,
        label: code.percentage === null ? code.name : `${code.name} (${code.percentage} %)`,
      })),
    [vatQuery.data],
  )
  const employeeFunctionOptions = useMemo<RefOption[]>(
    () => (employeeFunctionsQuery.data ?? []).map((entry) => ({ id: entry.id, label: entry.isActive ? entry.name : `${entry.name} (nicht aktiv)` })),
    [employeeFunctionsQuery.data],
  )
  const vehicleFunctionOptions = useMemo<RefOption[]>(
    () => (vehicleFunctionsQuery.data ?? []).map((entry) => ({ id: entry.id, label: entry.isActive ? entry.name : `${entry.name} (nicht aktiv)` })),
    [vehicleFunctionsQuery.data],
  )
  const departmentOptions = useMemo<RefOption[]>(
    () => (departmentsQuery.data ?? []).map((entry) => ({ id: entry.id, label: entry.isDeleted ? `${entry.name} (gelöscht)` : entry.name })),
    [departmentsQuery.data],
  )
  const units = unitsQuery.data ?? []
  const activeUnits = units.filter((unit) => !unit.isDeleted)

  const groupNames = useMemo(() => new Map(groupOptions.map((option) => [option.id, option.label])), [groupOptions])
  const categoryNames = useMemo(() => new Map(categoryOptions.map((option) => [option.id, option.label])), [categoryOptions])

  // --- Auswahl und Formular ------------------------------------------------------------------
  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)
  /** Sprache, in der das Formular Bezeichnung und Beschreibung gerade zeigt. */
  const [language, setLanguage] = useState<ItemLanguage>('de')

  const selectedId = selection.kind === 'item' ? selection.id : null
  const detail = useQuery({
    queryKey: itemDetailQueryKey(selectedId ?? ''),
    queryFn: () => itemApi.get(selectedId ?? ''),
    enabled: selectedId !== null,
    // Ein gelöschter Artikel kommt auch beim zweiten Versuch nicht zurück.
    retry: (count, failure) => !isNotFound(failure) && count < 2,
  })
  const detailItem = detail.data

  const selected = useMemo<Selected>(() => {
    if (selection.kind !== 'item') {
      return selection
    }
    return detailItem !== undefined && detailItem.id === selection.id ? { kind: 'item', item: detailItem } : { kind: 'pending', id: selection.id }
  }, [selection, detailItem])

  // Der gewählte Datensatz lässt sich nicht mehr laden: Jemand anderes hat ihn gelöscht.
  const recordGone = selection.kind === 'item' && isNotFound(detail.error)
  const detailError = selection.kind === 'item' && detail.error !== null && !recordGone ? detail.error : null

  // Das Formular folgt der Auswahl und dem geladenen Stand – ausser es enthält Änderungen: Die
  // überschreibt ein neu geladener Stand nie; stattdessen erscheint unten ein Hinweis. Das wird
  // beim Rendern selbst nachgeführt, damit Formular und Auswahl keinen Durchgang lang auseinanderfallen.
  const loadedVersion = versionOf(selected)
  let editing = storedEditing
  if (editing.key !== keyOf(selected) || (editing.version !== loadedVersion && !hasChanges(editing))) {
    editing = startEditing(selected)
    setEditing(editing)
  }
  const draft = editing.draft

  const isEditing = selected.kind === 'new' || selected.kind === 'item'
  const isNew = selected.kind === 'new'
  const isDirty = isEditing && (isNew || hasChanges(editing))
  /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = selected.kind === 'item' && editing.version !== loadedVersion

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
    },
    [isDirty, discardChanges],
  )

  /** Wählt eine Zeile der Liste. Ihr Inhalt füllt das Formular sofort; der aktuelle Stand wird nachgeladen. */
  const selectRow = (item: Item) => {
    if (queryClient.getQueryData(itemDetailQueryKey(item.id)) === undefined) {
      queryClient.setQueryData<Item>(itemDetailQueryKey(item.id), item)
    }
    select({ kind: 'item', id: item.id })
  }

  /** Listen dieser Maske und die Artikelauswahl anderer Masken gelten nach einer Änderung als veraltet. */
  const invalidateLists = () => {
    void queryClient.invalidateQueries({ queryKey: itemListQueryPrefix })
    void queryClient.invalidateQueries({ queryKey: itemOptionsQueryPrefix })
  }

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob): Promise<Item> => (id === null ? itemApi.create(input) : itemApi.update(id, version, input)),
    onSuccess: (item) => {
      queryClient.setQueryData<Item>(itemDetailQueryKey(item.id), item)
      invalidateLists()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'item', id: item.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'item', item }))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await itemApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
      queryClient.removeQueries({ queryKey: itemDetailQueryKey(id) })
      invalidateLists()
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'item' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Artikel gewählt oder neu ist.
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
      if (errors.Name !== undefined) {
        // Die fehlende Bezeichnung ist die deutsche: Das Feld zeigt sie nur in dieser Sprache.
        setLanguage('de')
      }
      document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
      return
    }
    startSave({
      id: selected.kind === 'item' ? selected.item.id : null,
      version: editing.version,
      input: inputOf(values),
    })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'item' || !canDelete) {
      return
    }
    const label = selected.item.name || selected.item.number || '(ohne Bezeichnung)'
    if (window.confirm(`Soll der Artikel «${label}» gelöscht werden?`)) {
      remove.mutate({ id: selected.item.id, version: editing.version })
    }
  }

  const { refetch: refetchList } = list
  const { refetch: refetchDetail } = detail

  /**
   * Lädt den aktuellen Stand und verwirft die Eingaben. Die Eingaben werden zuerst verworfen; ein
   * Formular ohne Änderungen übernimmt den neu geladenen Stand von selbst (siehe oben).
   */
  const reload = () => {
    setError(null)
    setFieldErrors(noFieldErrors)
    discardChanges()
    if (selection.kind === 'new') {
      // Ein neuer, noch nicht gespeicherter Artikel besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetchList()
    if (selection.kind === 'item') {
      void refetchDetail()
    }
    refetchReferences()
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

  /** Meldung zu einem Feld: die eigene Prüfung, sonst die der API (Feldname mit oder ohne «Data.», oder eine Regel). */
  const fieldError = (property: string): string | undefined => {
    const own = fieldErrors[property]
    if (own !== undefined) {
      return own
    }
    if (error === null) {
      return undefined
    }
    const rule = ruleOf[property]
    return (
      error.messageFor(property) ??
      error.messageFor(`Data.${property}`) ??
      (rule === undefined ? undefined : error.details.find((detail) => detail.rule === rule)?.message)
    )
  }

  // Bezeichnung und Beschreibung zeigen die gewählte Sprache; alle Sprachen stehen im selben Entwurf.
  const nameKey = nameKeyOf[language]
  const descriptionKey = descriptionKeyOf[language]
  const nameProperty = propertyOf[nameKey]
  const descriptionProperty = propertyOf[descriptionKey]
  /** Zu einem Text dieser Sprache liegt eine Meldung vor (auch wenn gerade eine andere Sprache sichtbar ist). */
  const languageHasError = (entry: ItemLanguage): boolean =>
    fieldError(propertyOf[nameKeyOf[entry]]) !== undefined || fieldError(propertyOf[descriptionKeyOf[entry]]) !== undefined

  // Trägt der Artikel eine Mengeneinheit, die es in der Maske «Typen» nicht (mehr) gibt, bleibt
  // sie als eigener Eintrag wählbar – sonst ginge sie beim Speichern still verloren.
  const draftUnit = units.find((unit) => unit.number === draft.unitNumber)
  const draftUnitListed = draft.unitNumber === 0 || activeUnits.some((unit) => unit.number === draft.unitNumber)
  const draftUnitLabel = draftUnit ? `${draftUnit.name} (gelöscht)` : `Einheit ${draft.unitNumber}`

  const title =
    selected.kind === 'new' ? 'Neuer Artikel'
    : selected.kind === 'item' ? selected.item.name || selected.item.number || '(ohne Bezeichnung)'
    : selected.kind === 'pending' ? 'Artikel wird geladen …'
    : 'Kein Artikel gewählt'

  const loadError = list.error ?? detailError
  const isFetching = list.isFetching || detail.isFetching

  const amountInput = (id: string, key: AmountKey, property: string) => (
    <NumberInput
      id={id}
      className="max-w-36"
      inputMode="decimal"
      maxLength={14}
      aria-invalid={fieldError(property) !== undefined}
      value={draft[key]}
      onChange={(event) => set(key, event.target.value)}
    />
  )

  const textInput = (id: string, key: 'number' | 'number1' | 'number2' | 'number3' | 'number4', property: string) => (
    <TextInput
      id={id}
      className="max-w-64"
      maxLength={itemLimits.number}
      aria-invalid={fieldError(property) !== undefined}
      value={draft[key]}
      onChange={(event) => set(key, event.target.value)}
    />
  )

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Artikel</ScreenTitle>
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
          {error?.isConflict && !outdated && selected.kind === 'item' && (
            <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>
          )}
        </Banner>
      )}

      {referencesFailed && (
        <Banner tone="warning" role="alert" action={<BannerAction onClick={refetchReferences}>Erneut laden</BannerAction>}>
          <p>
            <span className="font-medium">Nicht alle Auswahllisten konnten geladen werden.</span> Betroffene Felder zeigen ihren Wert als «nicht
            verfügbar»; die Auswahl ist unvollständig.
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

      <Split>
        {/* Liste mit Suche, Filter und Seitenwahl */}
        <MainPane>
          <Bar className="flex-wrap">
            <Label htmlFor="item-search">Suche</Label>
            <SearchInput
              id="item-search"
              className="max-w-64"
              placeholder="Bezeichnung oder Artikelnr."
              maxLength={100}
              value={searchText}
              onChange={(event) => setSearchText(event.target.value)}
            />
            <Select
              aria-label="Artikelgruppe"
              className="max-w-56"
              value={groupFilter}
              onChange={(event) => {
                setGroupFilter(event.target.value)
                setPage(1)
              }}
            >
              <option value="">(alle Gruppen)</option>
              {groupOptions.map((option) => (
                <option key={option.id} value={option.id}>
                  {option.label}
                </option>
              ))}
            </Select>
            {/* Original: Filterdialog (F4) mit dem einen Schalter «nur aktive Artikel». */}
            <Checkbox
              checked={onlyActive}
              onChange={(value) => {
                setOnlyActive(value)
                setPage(1)
              }}
            >
              nur aktive Artikel
            </Checkbox>
          </Bar>

          <ScrollArea>
            <Table singleLine>
              <TableHead>
                <tr>
                  <Th className="w-28">Artikelnr.</Th>
                  <Th>Bezeichnung</Th>
                  <Th className="w-36">Gruppe</Th>
                  <Th className="w-32">Kategorie</Th>
                  <Th className="w-16 text-center">Aktiv</Th>
                </tr>
              </TableHead>
              <tbody>
                {items.map((item) => {
                  const isSelected = selectedId === item.id
                  return (
                    <Tr key={item.id} selected={isSelected}>
                      <Td className="tabular-nums">{item.number}</Td>
                      <Td flush>
                        {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                        <CellButton selected={isSelected} onClick={() => selectRow(item)}>
                          {item.name || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}
                        </CellButton>
                      </Td>
                      <Td>{item.groupId === null ? '' : (groupNames.get(item.groupId) ?? '(nicht verfügbar)')}</Td>
                      <Td>{item.categoryId === null ? '' : (categoryNames.get(item.categoryId) ?? '(nicht verfügbar)')}</Td>
                      <Td className="text-center">{item.isActive ? 'Ja' : ''}</Td>
                    </Tr>
                  )
                })}
              </tbody>
            </Table>
            {list.isLoading && <ListMessage loading>Lädt …</ListMessage>}
            {!list.isLoading && !list.error && items.length === 0 && (
              <ListMessage>
                {search === '' && !onlyActive && groupFilter === '' ? 'Noch kein Artikel erfasst.' : 'Kein Artikel entspricht der Suche.'}
              </ListMessage>
            )}
          </ScrollArea>

          <Bar position="bottom">
            <Pager
              page={page}
              totalPages={totalPages}
              busy={list.isFetching}
              onPrevious={() => setPage((current) => Math.max(1, current - 1))}
              onNext={() => setPage((current) => current + 1)}
            />
            <span className="ml-auto text-xs tabular-nums text-ink-muted">{totalCount} Artikel</span>
          </Bar>
        </MainPane>

        {/* Formular des gewählten Artikels */}
        <SidePane
          as="form"
          side="right"
          scroll
          padded
          className="w-[38rem]"
          onSubmit={(event) => {
            event.preventDefault()
            onSave()
          }}
        >
          <PaneTitle>{title}</PaneTitle>
          {/* Ausserhalb des gesperrten Formulars: Auch wer nur lesen darf, schaltet die Sprache um. */}
          <div className="mb-3 flex flex-wrap items-center gap-x-3 gap-y-1">
            <Label>Sprache</Label>
            <SegmentedControl
              aria-label="Sprache von Bezeichnung und Beschreibung"
              size="sm"
              value={language}
              onChange={setLanguage}
              items={itemLanguages.map((entry): SegmentItem<ItemLanguage> => {
                const filled = draft[nameKeyOf[entry]].trim() !== '' || draft[descriptionKeyOf[entry]].trim() !== ''
                const invalid = languageHasError(entry)
                return {
                  value: entry,
                  label: languageLabels[entry],
                  title: `${languageLabels[entry]}: ${filled ? 'erfasst' : 'nicht erfasst'}${invalid ? ' – bitte Eingabe prüfen' : ''}`,
                  mark: invalid ? 'error' : filled ? 'filled' : 'empty',
                }
              })}
            />
            <FieldHint className="mt-0 w-full">
              {language === 'de'
                ? 'Bezeichnung und Beschreibung auf Deutsch; die Bezeichnung ist Pflicht.'
                : `Bezeichnung und Beschreibung auf ${languageLabels[language]}. Ohne Eingabe gilt in dieser Sprache der deutsche Text.`}
            </FieldHint>
          </div>
          <Fieldset disabled={!isEditing || busy || !canEdit}>
            <Section title="Artikel" className="mb-4">
              <FormGrid>
                <Label htmlFor="item-name" required={language === 'de'}>
                  Bezeichnung ({language})
                </Label>
                <Field error={fieldError(nameProperty)}>
                  <TextInput
                    id="item-name"
                    maxLength={itemLimits.name}
                    autoComplete="off"
                    lang={language}
                    aria-required={language === 'de' ? 'true' : undefined}
                    aria-invalid={fieldError(nameProperty) !== undefined}
                    // In einer weiteren Sprache zeigt das leere Feld, was dort gilt: der deutsche Text.
                    placeholder={language === 'de' ? undefined : draft.name}
                    value={draft[nameKey]}
                    onChange={(event) => set(nameKey, event.target.value)}
                  />
                </Field>
                <Label htmlFor="item-number">Artikelnr.</Label>
                <Field error={fieldError('Number')}>{textInput('item-number', 'number', 'Number')}</Field>
                <Label htmlFor="item-number1">1. Artikelnr.</Label>
                <Field error={fieldError('Number1')}>{textInput('item-number1', 'number1', 'Number1')}</Field>
                <Label htmlFor="item-number2">2. Artikelnr.</Label>
                <Field error={fieldError('Number2')}>{textInput('item-number2', 'number2', 'Number2')}</Field>
                <Label htmlFor="item-number3">3. Artikelnr.</Label>
                <Field error={fieldError('Number3')}>{textInput('item-number3', 'number3', 'Number3')}</Field>
                <Label htmlFor="item-number4">4. Artikelnr.</Label>
                <Field error={fieldError('Number4')}>
                  {textInput('item-number4', 'number4', 'Number4')}
                  {draft.number4.trim() !== '' && (
                    <FieldHint>Mit einer 4. Artikelnr. gilt der Artikel als Hilfsartikel und fehlt in der Auswahl der Belege.</FieldHint>
                  )}
                </Field>
                <span />
                <Checkbox checked={draft.isOverwritable} onChange={(value) => set('isOverwritable', value)}>
                  überschreibbar
                </Checkbox>
                <Label htmlFor="item-manufacturer">Hersteller</Label>
                <Field error={fieldError('Manufacturer')}>
                  <TextInput
                    id="item-manufacturer"
                    maxLength={itemLimits.manufacturer}
                    value={draft.manufacturer}
                    onChange={(event) => set('manufacturer', event.target.value)}
                  />
                </Field>
                <Label htmlFor="item-group">Gruppe</Label>
                <Field error={fieldError('GroupId')}>
                  <RefSelect id="item-group" value={draft.groupId} options={groupOptions} pending={groupsQuery.isLoading} onChange={(value) => set('groupId', value)} />
                </Field>
                <Label htmlFor="item-category">Kategorie</Label>
                <Field error={fieldError('CategoryId')}>
                  <RefSelect
                    id="item-category"
                    value={draft.categoryId}
                    options={categoryOptions}
                    pending={categoriesQuery.isLoading}
                    onChange={(value) => set('categoryId', value)}
                  />
                </Field>
                <Label htmlFor="item-department">Bereich</Label>
                <Field error={fieldError('DepartmentId')}>
                  <RefSelect
                    id="item-department"
                    value={draft.departmentId}
                    options={departmentOptions}
                    pending={departmentsQuery.isLoading}
                    onChange={(value) => set('departmentId', value)}
                  />
                </Field>
                <Label htmlFor="item-employee-function">Mitarbeiter Funktion</Label>
                <Field error={fieldError('EmployeeFunctionId')}>
                  <RefSelect
                    id="item-employee-function"
                    value={draft.employeeFunctionId}
                    options={employeeFunctionOptions}
                    pending={employeeFunctionsQuery.isLoading}
                    onChange={(value) => set('employeeFunctionId', value)}
                  />
                </Field>
                <Label htmlFor="item-vehicle-function">Fahrzeugtyp</Label>
                <Field error={fieldError('VehicleFunctionId')}>
                  <RefSelect
                    id="item-vehicle-function"
                    value={draft.vehicleFunctionId}
                    options={vehicleFunctionOptions}
                    pending={vehicleFunctionsQuery.isLoading}
                    onChange={(value) => set('vehicleFunctionId', value)}
                  />
                </Field>
                <span />
                <div className="flex flex-wrap gap-x-6 gap-y-1">
                  <Checkbox checked={draft.hasSerialNumbers} onChange={(value) => set('hasSerialNumbers', value)}>
                    mit Serien-Nr.
                  </Checkbox>
                  <Checkbox checked={draft.isActive} onChange={(value) => set('isActive', value)}>
                    Aktiv
                  </Checkbox>
                </div>
                <Label htmlFor="item-description">Beschreibung ({language})</Label>
                <Field error={fieldError(descriptionProperty)}>
                  <Textarea
                    id="item-description"
                    className="h-24 resize-y"
                    maxLength={itemLimits.description}
                    lang={language}
                    aria-invalid={fieldError(descriptionProperty) !== undefined}
                    // In einer weiteren Sprache zeigt das leere Feld, was dort gilt: der deutsche Text.
                    placeholder={language === 'de' ? undefined : draft.description}
                    value={draft[descriptionKey]}
                    onChange={(event) => set(descriptionKey, event.target.value)}
                  />
                  {language !== 'de' && (
                    <FieldHint>
                      {languageLabels[language]}: {draft[descriptionKey].trim() === '' ? 'nicht erfasst, es gilt die deutsche Beschreibung.' : 'erfasst.'}
                    </FieldHint>
                  )}
                </Field>
              </FormGrid>
            </Section>

            <Section title="Rechnung" className="mb-4">
              <FormGrid>
                <Label htmlFor="item-ledger-domestic">Buchungskonto Inland</Label>
                <Field error={fieldError('LedgerAccountDomesticId')}>
                  <RefSelect
                    id="item-ledger-domestic"
                    value={draft.ledgerAccountDomesticId}
                    options={ledgerOptions}
                    pending={ledgerQuery.isLoading}
                    onChange={(value) => set('ledgerAccountDomesticId', value)}
                  />
                </Field>
                <Label htmlFor="item-ledger-export">Buchungskonto Export</Label>
                <Field error={fieldError('LedgerAccountExportId')}>
                  <RefSelect
                    id="item-ledger-export"
                    value={draft.ledgerAccountExportId}
                    options={ledgerOptions}
                    pending={ledgerQuery.isLoading}
                    onChange={(value) => set('ledgerAccountExportId', value)}
                  />
                </Field>
                <Label htmlFor="item-vat-domestic">MwSt. Inland</Label>
                <Field error={fieldError('VatCodeDomesticId')}>
                  <RefSelect
                    id="item-vat-domestic"
                    value={draft.vatCodeDomesticId}
                    options={vatOptions}
                    pending={vatQuery.isLoading}
                    onChange={(value) => set('vatCodeDomesticId', value)}
                  />
                </Field>
                <Label htmlFor="item-vat-export">MwSt. Export</Label>
                <Field error={fieldError('VatCodeExportId')}>
                  <RefSelect
                    id="item-vat-export"
                    value={draft.vatCodeExportId}
                    options={vatOptions}
                    pending={vatQuery.isLoading}
                    onChange={(value) => set('vatCodeExportId', value)}
                  />
                </Field>
                <Label htmlFor="item-purchase-price">Preis Einkauf</Label>
                <Field error={fieldError('PurchasePrice')}>{amountInput('item-purchase-price', 'purchasePrice', 'PurchasePrice')}</Field>
                <Label htmlFor="item-value-price">Preis Wert</Label>
                <Field error={fieldError('ValuePrice')}>{amountInput('item-value-price', 'valuePrice', 'ValuePrice')}</Field>
                <span />
                <div className="flex flex-wrap gap-x-6 gap-y-1">
                  <Checkbox checked={draft.isFlatPrice} onChange={(value) => set('isFlatPrice', value)}>
                    Ist Pauschalpreis
                  </Checkbox>
                  <Checkbox checked={draft.isDiscountAllowed} onChange={(value) => set('isDiscountAllowed', value)}>
                    Rabatt berechtigt
                  </Checkbox>
                </div>
              </FormGrid>
            </Section>

            <Section title="Menge" className="mb-4">
              <FormGrid>
                <Label htmlFor="item-unit">Mengeneinheit</Label>
                <Field error={fieldError('UnitNumber')}>
                  <Select
                    id="item-unit"
                    className="max-w-64"
                    value={draft.unitNumber}
                    onChange={(event) => set('unitNumber', Number(event.target.value))}
                  >
                    <option value={0}>(keine)</option>
                    {!draftUnitListed && <option value={draft.unitNumber}>{unitsQuery.isLoading ? 'Lädt …' : draftUnitLabel}</option>}
                    {activeUnits.map((unit) => (
                      <option key={unit.id} value={unit.number}>
                        {unit.name}
                      </option>
                    ))}
                  </Select>
                </Field>
                <Label htmlFor="item-volume">Volumen (m³)</Label>
                <Field error={fieldError('Volume')}>{amountInput('item-volume', 'volume', 'Volume')}</Field>
                <Label htmlFor="item-min-quantity">Mindestmenge</Label>
                <Field error={fieldError('MinQuantity')}>{amountInput('item-min-quantity', 'minQuantity', 'MinQuantity')}</Field>
                <Label htmlFor="item-quantity-on-pallet">Menge auf Palette</Label>
                <Field error={fieldError('QuantityOnPallet')}>{amountInput('item-quantity-on-pallet', 'quantityOnPallet', 'QuantityOnPallet')}</Field>
                <span />
                <div className="flex flex-wrap gap-x-6 gap-y-1">
                  <Checkbox checked={draft.isWarehouseBox} onChange={(value) => set('isWarehouseBox', value)}>
                    Lagerbox
                  </Checkbox>
                  <Checkbox checked={draft.printOnEmptyMaterialSlip} onChange={(value) => set('printOnEmptyMaterialSlip', value)}>
                    drucken auf Materialschein (leer)
                  </Checkbox>
                </div>
              </FormGrid>
            </Section>
          </Fieldset>
          {/* Enter in einem einzeiligen Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
          <button type="submit" hidden disabled={!canSave} />
        </SidePane>
      </Split>
    </Screen>
  )
}

/**
 * Auswahl eines Verweises. Trägt der Artikel eine Id, die in der Liste fehlt (gelöscht, oder die
 * Liste konnte nicht geladen werden), bleibt sie als eigener Eintrag gewählt – sonst ginge der
 * Verweis beim Speichern still verloren.
 */
function RefSelect(props: { id: string; value: string; options: readonly RefOption[]; pending: boolean; onChange: (value: string) => void }) {
  const listed = props.value === '' || props.options.some((option) => option.id === props.value)
  return (
    <Select id={props.id} value={props.value} onChange={(event) => props.onChange(event.target.value)}>
      <option value="">(keine Auswahl)</option>
      {!listed && <option value={props.value}>{props.pending ? 'Lädt …' : '(nicht verfügbar)'}</option>}
      {(props.options.length === 0 ? noOptions : props.options).map((option) => (
        <option key={option.id} value={option.id}>
          {option.label}
        </option>
      ))}
    </Select>
  )
}
