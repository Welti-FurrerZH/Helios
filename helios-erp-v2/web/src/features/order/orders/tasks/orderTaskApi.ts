import { api } from '../../../../lib/api'
import {
  boolOf,
  dataOf,
  dateOf,
  field,
  idOf,
  idOfCreated,
  isRaw,
  isTaskStatusDeletable,
  isTaskStatusEditable,
  numberOf,
  orderStatus,
  ordersQueryKey,
  type Raw,
  rawOf,
  textOf,
  timeOf,
} from '../orderApi'

// Etappen («Bestellung»), Positionen, Adressen und Bedarf eines Auftrags (Entwurf Auftrag 8.3,
// Paket 4). Routen unter `api/v1/order/orders/{orderId}`. Schreibende Aufrufe senden die
// Versionsmarke der Zeile als `version`; Befehle liefern nur die Id, die Maske liest danach neu.

// ---------------------------------------------------------------------------------------------
// Datensätze
// ---------------------------------------------------------------------------------------------

/** Angaben einer Etappe (Server: `OrderTaskData`). Daten «JJJJ-MM-TT», Zeiten «HH:mm:ss». */
export interface OrderTaskData {
  name: string
  /** «Optionen». */
  isOption: boolean
  dateFrom: string
  dateTo: string | null
  /** «Datum/Zeit (Text)». */
  dateTimeText: string
  depotTimeFrom: string | null
  depotTimeTo: string | null
  customerTimeFrom: string | null
  customerTimeTo: string | null
  /** «Pause» in Stunden. */
  breakHours: number
  /** «Versicherung durch WF», Typgruppe 1545; 0 = leer. */
  insuranceNumber: number
  /** «In Disposition anzeigen». */
  showInScheduling: boolean
  /** «Dispositionsbereich». */
  schedulingDepartmentId: string | null
  /** Ohne Oberfläche, unverändert zurück. */
  isReturn: boolean
  locationId: string | null
  dispoLocationId: string | null
  plannedDate: string | null
  /** «Beschreibung» (weitere Angaben), formatiert. */
  description: string
  /** «Transportgut», formatiert. */
  freight: string
  volume: string
  /** «Dispo Bemerkungen». */
  dispoRemarks: string
  /** «Schwercolis». */
  heavyItems: string
  /** «Hilfsmaterial». */
  auxiliaryMaterial: string
  /** «De.-/Montagen». */
  assembly: string
  /** «Verpackung von». */
  packing: string
  /** «Instruktionen». */
  instructions: string
}

/** Eine Etappe (`GET …/tasks/{taskId}`; die Liste liefert dieselben Zeilen). */
export interface OrderTask {
  id: string
  orderId: string
  /** «Nr.» bzw. «Arbeitsschrittnr.». */
  number: number
  /** Status der Etappe (Liste 1092). */
  status: number
  isLocked: boolean
  isTemporarilyScheduled: boolean
  data: OrderTaskData
  /** R-36: Etappe und Unterlisten sind bearbeitbar. */
  isEditable: boolean
  /** R-37: Etappe ist löschbar. */
  isDeletable: boolean
  version: number
}

/** Eine Position (Server: `OrderPositionDto`). */
export interface OrderPosition {
  id: string
  taskId: string
  sequence: number
  itemId: string
  itemNumber: string
  /** Bezeichnung als Momentaufnahme (N-07). Nie als HTML ausgeben. */
  itemName: string
  /** Art der Artikelgruppe (Typ 1078): 1 Verkauf, 2 Dienstleistung, 3 Miete, 4 Gebühren, 6/7 Pauschalen. */
  groupTypeNumber: number
  isWarehouseRent: boolean
  isDiscountAllowed: boolean
  isFlatPrice: boolean
  quantity: number
  /** Stunden bzw. Periode. */
  factor: number
  /** «Liefermenge» (schreibt das Lager). */
  deliveredQuantity: number
  unitPrice: number
  unitPriceForeign: number
  discountPercent: number
  netAmount: number
  totalAmount: number
  netAmountForeign: number
  totalAmountForeign: number
  status: number
  invoiceId: string | null
  version: number
}

/**
 * Neue Position aus der Auswahl (Server: `NewPosition(ItemId, Quantity?, UnitPrice?, Item?)`). Die
 * Momentaufnahme des Artikels (`Item`) holt der Server selbst über den Artikelkatalog.
 */
export interface NewPosition {
  itemId: string
  /** `null`: Vorgabe des Servers (Menge 1). */
  quantity: number | null
  /** `null`: Preisfindung des Servers (R-25). */
  unitPrice: number | null
}

/** Ergebnis von «Auswahl» (Server: `OrderPositionsAdded`). */
export interface PositionsAdded {
  positionIds: string[]
  /** Artikel, die in der Etappe mit dieser Art schon standen. */
  skippedItemIds: string[]
  /** Artikel ohne Preis in der Preisliste (Preis 0). */
  itemIdsWithoutPrice: string[]
}

/** Vorgaben einer neuen Etappe (Server: `OrderTaskDefaultsDto`). */
export interface TaskDefaults {
  nextNumber: number
  dateFrom: string | null
  showInScheduling: boolean
  /** Zeiten, die «Depot» einsetzt (R-31, einstellbar auf dem Server). */
  depotSwitchStart: string | null
  depotSwitchStop: string | null
  dossierClosingDate: string | null
}

export interface PositionInput {
  version: number
  quantity: number
  factor: number
  unitPrice: number
  /** Nur, wenn der Preis in Fremdwährung eingegeben wurde; sonst `null`. */
  unitPriceForeign: number | null
  discountPercent: number
}

/** Lade- oder Abladeadresse einer Etappe (Server: `OrderTaskAddressData`). */
export interface OrderTaskAddressData {
  /** Typgruppe 1106: 1 Ladeadresse, 2 Abladeadresse; 0 = leer. */
  kind: number
  company: string
  name: string
  firstName: string
  street: string
  addressLine2: string
  zip: string
  city: string
  countryId: string | null
  phone1: string
  phone2: string
  mobile: string
  floor: string
  distance: string
  elevator: string
  /** Reiner Text. */
  remarks: string
  /** «Materialschein». */
  printOnMaterialSlip: boolean
}

export interface OrderTaskAddress {
  id: string
  /** «Nr.». */
  sortOrder: number
  data: OrderTaskAddressData
  version: number
}

/** Bedarf einer Etappe (Server: `OrderTaskRequirementData`). */
export interface OrderTaskRequirementData {
  /** «Fähigkeit»: Funktion der Art 2. */
  functionId: string | null
  /** «Bewilligung», Typgruppe 1047; 0 = leer. */
  licenseTypeNumber: number
  quantity: number
}

export interface OrderTaskRequirement {
  id: string
  data: OrderTaskRequirementData
  version: number
}

// ---------------------------------------------------------------------------------------------
// Positionsarten (Unterreiter «Details/Adressen» › Positionen, X:2031-2118)
// ---------------------------------------------------------------------------------------------

export interface PositionTab {
  key: string
  label: string
  /** Art der Artikelgruppe dieses Reiters; `null` für «Übrige» (nur lesen). */
  groupTypeNumber: number | null
  /** Spalte «Stunden» vor «Menge» (Dienstleistung) oder «Periode» nach «Menge» (Miete). */
  factor: 'hoursBefore' | 'periodAfter' | null
  /** Spalte «Rabatt» (Gebühren haben keine). */
  hasDiscount: boolean
  /** Spalte «Liefermenge» (Verkauf, Miete). */
  hasDelivered: boolean
}

/** Die sechs Listen des Originals in seiner Reihenfolge; «Übrige» nur, wenn Altdaten sie füllen. */
export const positionTabs: readonly PositionTab[] = [
  { key: 'service', label: 'Dienstleistung', groupTypeNumber: 2, factor: 'hoursBefore', hasDiscount: true, hasDelivered: false },
  { key: 'sales', label: 'Verkauf', groupTypeNumber: 1, factor: null, hasDiscount: true, hasDelivered: true },
  { key: 'rent', label: 'Miete', groupTypeNumber: 3, factor: 'periodAfter', hasDiscount: true, hasDelivered: true },
  { key: 'fees', label: 'Gebühren', groupTypeNumber: 4, factor: null, hasDiscount: false, hasDelivered: false },
  { key: 'flatNational', label: 'Pauschal (National)', groupTypeNumber: 6, factor: null, hasDiscount: true, hasDelivered: false },
  { key: 'flatInternational', label: 'Pauschal (International)', groupTypeNumber: 7, factor: null, hasDiscount: true, hasDelivered: false },
  { key: 'other', label: 'Übrige', groupTypeNumber: null, factor: null, hasDiscount: true, hasDelivered: false },
]

const listedGroupTypes = positionTabs.flatMap((tab) => (tab.groupTypeNumber === null ? [] : [tab.groupTypeNumber]))

/** Gehört die Position in diesen Reiter? */
export const isInTab = (position: OrderPosition, tab: PositionTab): boolean =>
  tab.groupTypeNumber === null ? !listedGroupTypes.includes(position.groupTypeNumber) : position.groupTypeNumber === tab.groupTypeNumber

/** Gebühren: Gruppentyp 4. */
export const feeGroupType = 4

// ---------------------------------------------------------------------------------------------
// Lesen der Antworten
// ---------------------------------------------------------------------------------------------

const listOf = (value: unknown): unknown[] => (Array.isArray(value) ? value : isRaw(value) && Array.isArray(value.items) ? value.items : [])

export function taskDataOf(value: unknown): OrderTaskData {
  const d = dataOf(rawOf(value))
  return {
    name: textOf(field(d, 'name', 'taskName')),
    isOption: boolOf(d.isOption),
    dateFrom: dateOf(d.dateFrom) ?? '',
    dateTo: dateOf(d.dateTo),
    dateTimeText: textOf(d.dateTimeText),
    depotTimeFrom: timeOf(d.depotTimeFrom),
    depotTimeTo: timeOf(d.depotTimeTo),
    customerTimeFrom: timeOf(d.customerTimeFrom),
    customerTimeTo: timeOf(d.customerTimeTo),
    breakHours: numberOf(d.breakHours),
    insuranceNumber: numberOf(d.insuranceNumber),
    showInScheduling: d.showInScheduling === undefined ? true : boolOf(d.showInScheduling),
    schedulingDepartmentId: idOf(d.schedulingDepartmentId),
    isReturn: boolOf(d.isReturn),
    locationId: idOf(d.locationId),
    dispoLocationId: idOf(d.dispoLocationId),
    plannedDate: dateOf(d.plannedDate),
    description: textOf(d.description),
    freight: textOf(d.freight),
    volume: textOf(d.volume),
    dispoRemarks: textOf(d.dispoRemarks),
    heavyItems: textOf(d.heavyItems),
    auxiliaryMaterial: textOf(d.auxiliaryMaterial),
    assembly: textOf(d.assembly),
    packing: textOf(d.packing),
    instructions: textOf(d.instructions),
  }
}

export function taskOf(value: unknown): OrderTask {
  const t = rawOf(value)
  const status = numberOf(field(t, 'status', 'statusNumber'), orderStatus.captured)
  const editable = field(t, 'isEditable', 'canEdit')
  const deletable = field(t, 'isDeletable', 'canDelete')
  return {
    id: textOf(t.id),
    orderId: textOf(t.orderId),
    number: numberOf(field(t, 'number', 'taskNumber')),
    status,
    isLocked: boolOf(t.isLocked),
    isTemporarilyScheduled: boolOf(t.isTemporarilyScheduled),
    data: taskDataOf(t),
    isEditable: editable === undefined ? isTaskStatusEditable(status) : editable === true,
    isDeletable: deletable === undefined ? isTaskStatusDeletable(status) : deletable === true,
    version: numberOf(t.version),
  }
}

export function positionOf(value: unknown): OrderPosition {
  const p = rawOf(value)
  const d: Raw = isRaw(p.data) ? { ...p, ...p.data } : p
  const item: Raw = isRaw(p.item) ? p.item : d
  return {
    id: textOf(p.id),
    taskId: textOf(p.taskId),
    sequence: numberOf(field(p, 'sequence', 'sortOrder')),
    itemId: textOf(item.itemId),
    itemNumber: textOf(item.itemNumber),
    itemName: textOf(item.itemName),
    groupTypeNumber: numberOf(item.groupTypeNumber),
    isWarehouseRent: boolOf(item.isWarehouseRent),
    isDiscountAllowed: item.isDiscountAllowed === undefined ? true : boolOf(item.isDiscountAllowed),
    isFlatPrice: boolOf(item.isFlatPrice),
    quantity: numberOf(d.quantity),
    factor: numberOf(field(d, 'factor', 'period')),
    deliveredQuantity: numberOf(d.deliveredQuantity),
    unitPrice: numberOf(d.unitPrice),
    unitPriceForeign: numberOf(d.unitPriceForeign),
    discountPercent: numberOf(d.discountPercent),
    netAmount: numberOf(d.netAmount),
    totalAmount: numberOf(d.totalAmount),
    netAmountForeign: numberOf(d.netAmountForeign),
    totalAmountForeign: numberOf(d.totalAmountForeign),
    status: numberOf(d.status, orderStatus.captured),
    invoiceId: idOf(d.invoiceId),
    version: numberOf(p.version),
  }
}

export function addressDataOf(value: unknown): OrderTaskAddressData {
  const d = dataOf(rawOf(value))
  return {
    kind: numberOf(field(d, 'kind', 'typeNumber')),
    company: textOf(field(d, 'company', 'companyName')),
    name: textOf(d.name),
    firstName: textOf(d.firstName),
    street: textOf(field(d, 'street', 'street1')),
    addressLine2: textOf(field(d, 'addressLine2', 'street2')),
    zip: textOf(d.zip),
    city: textOf(d.city),
    countryId: idOf(d.countryId),
    phone1: textOf(d.phone1),
    phone2: textOf(d.phone2),
    mobile: textOf(d.mobile),
    floor: textOf(d.floor),
    distance: textOf(d.distance),
    elevator: textOf(d.elevator),
    remarks: textOf(d.remarks),
    printOnMaterialSlip: boolOf(d.printOnMaterialSlip),
  }
}

function addressOf(value: unknown): OrderTaskAddress {
  const a = rawOf(value)
  return { id: textOf(a.id), sortOrder: numberOf(field(a, 'sortOrder', 'number')), data: addressDataOf(a), version: numberOf(a.version) }
}

function requirementOf(value: unknown): OrderTaskRequirement {
  const r = rawOf(value)
  const d = dataOf(r)
  return {
    id: textOf(r.id),
    data: { functionId: idOf(d.functionId), licenseTypeNumber: numberOf(d.licenseTypeNumber), quantity: numberOf(d.quantity, 1) },
    version: numberOf(r.version),
  }
}

// ---------------------------------------------------------------------------------------------
// Vorgaben
// ---------------------------------------------------------------------------------------------

export const emptyTaskData = (): OrderTaskData => ({
  name: '',
  isOption: false,
  dateFrom: '',
  dateTo: null,
  dateTimeText: '',
  depotTimeFrom: null,
  depotTimeTo: null,
  customerTimeFrom: null,
  customerTimeTo: null,
  breakHours: 0,
  insuranceNumber: 0,
  showInScheduling: true,
  schedulingDepartmentId: null,
  isReturn: false,
  locationId: null,
  dispoLocationId: null,
  plannedDate: null,
  description: '',
  freight: '',
  volume: '',
  dispoRemarks: '',
  heavyItems: '',
  auxiliaryMaterial: '',
  assembly: '',
  packing: '',
  instructions: '',
})

export const emptyAddressData = (): OrderTaskAddressData => ({
  kind: 0,
  company: '',
  name: '',
  firstName: '',
  street: '',
  addressLine2: '',
  zip: '',
  city: '',
  countryId: null,
  phone1: '',
  phone2: '',
  mobile: '',
  floor: '',
  distance: '',
  elevator: '',
  remarks: '',
  printOnMaterialSlip: false,
})

// ---------------------------------------------------------------------------------------------
// Schlüssel im Abfrage-Cache
// ---------------------------------------------------------------------------------------------

export const orderTasksQueryKey = (orderId: string) => [...ordersQueryKey, 'tasks', orderId] as const
export const orderTaskQueryKey = (orderId: string, taskId: string) => [...ordersQueryKey, 'tasks', orderId, 'detail', taskId] as const
export const orderPositionsQueryKey = (orderId: string, taskId: string) => [...ordersQueryKey, 'tasks', orderId, 'positions', taskId] as const
export const orderAddressesQueryKey = (orderId: string, taskId: string) => [...ordersQueryKey, 'tasks', orderId, 'addresses', taskId] as const
export const orderRequirementsQueryKey = (orderId: string, taskId: string) => [...ordersQueryKey, 'tasks', orderId, 'requirements', taskId] as const
export const orderTaskDefaultsQueryKey = (orderId: string) => [...ordersQueryKey, 'tasks', orderId, 'defaults'] as const

// ---------------------------------------------------------------------------------------------
// Aufrufe
// ---------------------------------------------------------------------------------------------

const tasks = (orderId: string) => `/order/orders/${orderId}/tasks`
const task = (orderId: string, taskId: string) => `${tasks(orderId)}/${taskId}`

export const orderTaskApi = {
  list: async (orderId: string): Promise<OrderTask[]> => listOf(await api<unknown>(tasks(orderId))).map(taskOf),

  get: async (orderId: string, taskId: string): Promise<OrderTask> => taskOf(await api<unknown>(task(orderId, taskId))),

  /** Vorgaben einer neuen Etappe und die Zeiten von «Depot». */
  defaults: async (orderId: string): Promise<TaskDefaults> => {
    const d = rawOf(await api<unknown>(`${tasks(orderId)}/defaults`))
    return {
      nextNumber: numberOf(d.nextNumber),
      dateFrom: dateOf(d.dateFrom),
      showInScheduling: d.showInScheduling === undefined ? true : boolOf(d.showInScheduling),
      depotSwitchStart: timeOf(d.depotSwitchStart),
      depotSwitchStop: timeOf(d.depotSwitchStop),
      dossierClosingDate: dateOf(d.dossierClosingDate),
    }
  },

  /**
   * «Neu»: Ohne Angaben setzt der Server die Vorgaben (R-32: Datum von = heute, in Disposition
   * anzeigen, Status 15, nächste Nummer). Liefert die Id.
   */
  add: async (orderId: string, data: OrderTaskData | null = null): Promise<string> =>
    idOfCreated(await api<unknown>(tasks(orderId), { method: 'POST', body: data }), 'die Etappe'),

  update: (orderId: string, taskId: string, version: number, data: OrderTaskData) =>
    api<unknown>(task(orderId, taskId), { method: 'PUT', body: { version, data } }),

  remove: (orderId: string, taskId: string, version: number) => api<void>(`${task(orderId, taskId)}?version=${version}`, { method: 'DELETE' }),

  /** «Kopiert die ausgewählten Bestellungen mit allen Untereinträgen» (Status 15, neue Nummer). Liefert die Id. */
  copy: async (orderId: string, taskId: string): Promise<string> =>
    idOfCreated(await api<unknown>(`${task(orderId, taskId)}/copy`, { method: 'POST' }), 'die Kopie der Etappe'),

  // ---- Positionen ----

  positions: async (orderId: string, taskId: string): Promise<OrderPosition[]> =>
    listOf(await api<unknown>(`${task(orderId, taskId)}/positions`)).map(positionOf),

  /** «Auswahl»: mehrere Artikel auf einmal; Preis aus der Preisfindung, Menge 1 (R-09, R-25). */
  addPositions: async (orderId: string, taskId: string, positions: NewPosition[]): Promise<PositionsAdded> => {
    const r = rawOf(await api<unknown>(`${task(orderId, taskId)}/positions`, { method: 'POST', body: { positions } }))
    const ids = (value: unknown) => (Array.isArray(value) ? value.filter((entry): entry is string => typeof entry === 'string') : [])
    return { positionIds: ids(r.positionIds), skippedItemIds: ids(r.skippedItemIds), itemIdsWithoutPrice: ids(r.itemIdsWithoutPrice) }
  },

  /** Ändert eine Zeile; Route ohne Etappe (`…/{orderId}/positions/{positionId}`). */
  updatePosition: (orderId: string, positionId: string, input: PositionInput) =>
    api<unknown>(`/order/orders/${orderId}/positions/${positionId}`, { method: 'PUT', body: input }),

  removePosition: (orderId: string, positionId: string, version: number) =>
    api<void>(`/order/orders/${orderId}/positions/${positionId}?version=${version}`, { method: 'DELETE' }),

  /** «berechnen»: Rabatt für alle Positionen einer Art der Etappe (R-08). */
  applyGroupDiscount: (orderId: string, taskId: string, groupTypeNumber: number, percent: number) =>
    api<unknown>(`${task(orderId, taskId)}/positions/discount`, { method: 'POST', body: { groupTypeNumber, percent } }),

  // ---- Adressen ----

  addresses: async (orderId: string, taskId: string): Promise<OrderTaskAddress[]> =>
    listOf(await api<unknown>(`${task(orderId, taskId)}/addresses`)).map(addressOf),

  addAddress: async (orderId: string, taskId: string, data: OrderTaskAddressData): Promise<string> =>
    idOfCreated(await api<unknown>(`${task(orderId, taskId)}/addresses`, { method: 'POST', body: data }), 'die Adresse'),

  updateAddress: (orderId: string, taskId: string, addressId: string, version: number, data: OrderTaskAddressData) =>
    api<unknown>(`${task(orderId, taskId)}/addresses/${addressId}`, { method: 'PUT', body: { version, data } }),

  removeAddress: (orderId: string, taskId: string, addressId: string, version: number) =>
    api<void>(`${task(orderId, taskId)}/addresses/${addressId}?version=${version}`, { method: 'DELETE' }),

  // ---- Bedarf ----

  requirements: async (orderId: string, taskId: string): Promise<OrderTaskRequirement[]> =>
    listOf(await api<unknown>(`${task(orderId, taskId)}/requirements`)).map(requirementOf),

  addRequirement: async (orderId: string, taskId: string, data: OrderTaskRequirementData): Promise<string> =>
    idOfCreated(await api<unknown>(`${task(orderId, taskId)}/requirements`, { method: 'POST', body: data }), 'den Bedarf'),

  updateRequirement: (orderId: string, taskId: string, requirementId: string, version: number, data: OrderTaskRequirementData) =>
    api<unknown>(`${task(orderId, taskId)}/requirements/${requirementId}`, { method: 'PUT', body: { version, data } }),

  removeRequirement: (orderId: string, taskId: string, requirementId: string, version: number) =>
    api<void>(`${task(orderId, taskId)}/requirements/${requirementId}?version=${version}`, { method: 'DELETE' }),
}
