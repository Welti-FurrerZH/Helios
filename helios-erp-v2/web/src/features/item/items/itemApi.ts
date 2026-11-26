import { api } from '../../../lib/api'

/** Sprachen, in denen Bezeichnung und Beschreibung geführt werden. Deutsch ist die Hauptsprache und Pflicht. */
export const itemLanguages = ['de', 'fr', 'it', 'en'] as const

export type ItemLanguage = (typeof itemLanguages)[number]

/** Angaben eines Artikels, wie sie beim Anlegen und Ändern gesendet werden. */
export interface ItemInput {
  /** Bezeichnung auf Deutsch (Pflicht). */
  name: string
  /** Bezeichnung auf Französisch; leer, wenn die deutsche gilt. */
  nameFr: string
  /** Bezeichnung auf Italienisch; leer, wenn die deutsche gilt. */
  nameIt: string
  /** Bezeichnung auf Englisch; leer, wenn die deutsche gilt. */
  nameEn: string
  /** Beschreibung auf Deutsch, mehrzeilig. */
  description: string
  /** Beschreibung auf Französisch; leer, wenn die deutsche gilt. */
  descriptionFr: string
  /** Beschreibung auf Italienisch; leer, wenn die deutsche gilt. */
  descriptionIt: string
  /** Beschreibung auf Englisch; leer, wenn die deutsche gilt. */
  descriptionEn: string
  /** Artikelnummer; darf leer sein und sich wiederholen. */
  number: string
  number1: string
  number2: string
  number3: string
  /** 4. Artikelnummer; ist sie gesetzt, gilt der Artikel als Hilfsartikel und fehlt in der Auswahl der Belege. */
  number4: string
  /** Id der Artikelgruppe (Maske «Artikelgruppe»); `null` = keine. */
  groupId: string | null
  /** Id der Artikelkategorie (Maske «Artikelkategorie»); `null` = keine. */
  categoryId: string | null
  /** Nummer des Werts im Typ «Mengeneinheit» (Gruppenschlüssel 1072); 0 = keine. */
  unitNumber: number
  /** Hersteller als Text. */
  manufacturer: string
  purchasePrice: number
  valuePrice: number
  /** Volumen in m³. */
  volume: number
  minQuantity: number
  quantityOnPallet: number
  /** Id des Buchungskontos Inland (Maske «Buchungskonto»); `null` = keines. */
  ledgerAccountDomesticId: string | null
  /** Id des Buchungskontos Export (Maske «Buchungskonto»); `null` = keines. */
  ledgerAccountExportId: string | null
  /** Id des MwSt.-Codes Inland (Maske «MwSt.»); `null` = keiner. */
  vatCodeDomesticId: string | null
  /** Id des MwSt.-Codes Export (Maske «MwSt.»); `null` = keiner. */
  vatCodeExportId: string | null
  /** Id der Funktion des Mitarbeiters (Maske «Funktion»); `null` = keine. */
  employeeFunctionId: string | null
  /** Id des Fahrzeugtyps (Maske «Funktion»); `null` = keiner. */
  vehicleFunctionId: string | null
  /** Id des Bereichs (Maske «Bereich»); `null` = keiner. */
  departmentId: string | null
  isDiscountAllowed: boolean
  isFlatPrice: boolean
  /** Bezeichnung und Preis dürfen im Beleg überschrieben werden. */
  isOverwritable: boolean
  hasSerialNumbers: boolean
  isWarehouseBox: boolean
  printOnEmptyMaterialSlip: boolean
  isActive: boolean
}

/** Artikel. */
export interface Item extends ItemInput {
  id: string
  /** Schlüssel im Altsystem (`intItemID`), nur bei übernommenen Artikeln. */
  legacyId: number | null
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. */
  version: number
}

/** Eintrag der Artikelauswahl, wie andere Masken (Offerte, Auftrag, Rechnung, Lager, Preise) ihn lesen. */
export interface ItemOption {
  id: string
  number: string
  /** Bezeichnung in der verlangten Sprache, ersatzweise auf Deutsch. */
  name: string
  /** Beschreibung in der verlangten Sprache, ersatzweise auf Deutsch. Reiner Text mit Zeilenumbrüchen; nie als HTML ausgeben. */
  description: string
  /** Sprache, in der Bezeichnung und Beschreibung verlangt wurden. */
  language: ItemLanguage
  /** Die Bezeichnung steht in der verlangten Sprache; `false`, wenn die deutsche einspringt. */
  isNameTranslated: boolean
  /** Die Beschreibung steht in der verlangten Sprache (oder es gibt keine); `false`, wenn die deutsche einspringt. */
  isDescriptionTranslated: boolean
  /** Bezeichnung und Beschreibung stehen beide in der verlangten Sprache. */
  isTranslated: boolean
  groupId: string | null
  /** Typ der Artikelgruppe (Nummer im Typ 1078); 0 ohne Gruppe oder ohne Typ. */
  groupTypeNumber: number
  /** Die Artikelgruppe rechnet als Lagermiete ab. */
  isWarehouseRent: boolean
  categoryId: string | null
  /** Nummer des Werts im Typ «Mengeneinheit» (Gruppenschlüssel 1072); 0 = keine. */
  unitNumber: number
  ledgerAccountDomesticId: string | null
  ledgerAccountExportId: string | null
  vatCodeDomesticId: string | null
  vatCodeExportId: string | null
  employeeFunctionId: string | null
  vehicleFunctionId: string | null
  isDiscountAllowed: boolean
  isFlatPrice: boolean
  isOverwritable: boolean
  hasSerialNumbers: boolean
  isWarehouseBox: boolean
  printOnEmptyMaterialSlip: boolean
  /** Der Artikel trägt eine 4. Artikelnummer. */
  isHelperItem: boolean
  isActive: boolean
}

/** Artikelkategorie für die Auswahlliste der Maske «Artikel». */
export interface ItemCategoryOption {
  id: string
  number: string
  name: string
}

/** Eine Seite einer Liste, wie die API sie liefert. */
export interface Paged<T> {
  items: T[]
  /** Seite, ab 1. */
  page: number
  pageSize: number
  /** Anzahl aller Treffer über alle Seiten. */
  totalCount: number
  totalPages: number
  hasNextPage: boolean
  hasPreviousPage: boolean
}

/** Einschränkungen der Artikelliste; ohne Angabe gilt eine Einschränkung nicht. */
export interface ItemListFilter {
  /** Teil der Bezeichnung oder einer der Artikelnummern. */
  search?: string
  /** Nur aktive (`true`) oder nur nicht aktive (`false`) Artikel. */
  isActive?: boolean
  groupId?: string
  categoryId?: string
  page?: number
  pageSize?: number
}

/** Einschränkungen der Artikelauswahl für andere Masken. */
export interface ItemOptionsFilter {
  /** Teil der Bezeichnung oder einer der Artikelnummern. */
  search?: string
  /** Nur Artikel, deren Gruppe diesen Typ trägt (Nummer im Typ 1078). */
  groupTypeNumber?: number
  groupId?: string
  /** Auch nicht aktive Artikel liefern. */
  includeInactive?: boolean
  /** Auch Hilfsartikel (Artikel mit einer 4. Artikelnummer) liefern. */
  includeHelperItems?: boolean
  page?: number
  pageSize?: number
  /**
   * Sprache von Bezeichnung und Beschreibung; ohne Angabe Deutsch. Fehlt ein Text in der Sprache,
   * kommt der deutsche (`isNameTranslated`, `isDescriptionTranslated` sagen es). Gesucht wird
   * immer in allen Sprachen.
   */
  language?: ItemLanguage
}

/** Gruppenschlüssel des Typs «Mengeneinheit» in der Maske «Typen». */
export const itemUnitTypeKey = 1072

/** Grenzen wie in der API (`ItemDefinition.NameMaxLength` usw.). */
export const itemLimits = {
  name: 300,
  description: 4000,
  number: 50,
  manufacturer: 200,
  amountMax: 99999999.99,
  volumeMax: 10000,
} as const

/** Namen der Geschäftsregeln, mit denen die API einen Verweis ablehnt. */
export const itemRules = {
  groupNotFound: 'item.item.group_not_found',
  categoryNotFound: 'item.item.category_not_found',
} as const

/** Beginn aller Schlüssel der Artikel im Abfrage-Cache. */
export const itemsQueryKey = ['item', 'items'] as const

/** Beginn der Schlüssel aller Listenseiten; nach jeder Änderung für veraltet erklären. */
export const itemListQueryPrefix = [...itemsQueryKey, 'list'] as const
export const itemListQueryKey = (filter: ItemListFilter = {}) =>
  [
    ...itemListQueryPrefix,
    filter.search ?? '',
    filter.isActive ?? null,
    filter.groupId ?? null,
    filter.categoryId ?? null,
    filter.page ?? 1,
    filter.pageSize ?? null,
  ] as const

/** Schlüssel eines einzelnen Artikels im Abfrage-Cache. */
export const itemDetailQueryKey = (id: string) => [...itemsQueryKey, 'detail', id] as const

/** Beginn der Schlüssel der Artikelauswahl anderer Masken; die Maske «Artikel» erklärt sie nach jeder Änderung für veraltet. */
export const itemOptionsQueryPrefix = [...itemsQueryKey, 'options'] as const
export const itemOptionsQueryKey = (filter: ItemOptionsFilter = {}) =>
  [
    ...itemOptionsQueryPrefix,
    filter.search ?? '',
    filter.groupTypeNumber ?? null,
    filter.groupId ?? null,
    filter.includeInactive ?? false,
    filter.includeHelperItems ?? false,
    filter.page ?? 1,
    filter.pageSize ?? null,
    filter.language ?? 'de',
  ] as const
export const itemOptionQueryKey = (id: string, language?: ItemLanguage) => [...itemOptionsQueryPrefix, 'one', id, language ?? 'de'] as const

/** Schlüssel der Kategorien-Auswahlliste im Abfrage-Cache. */
export const itemCategoryOptionsQueryKey = [...itemsQueryKey, 'category-options'] as const

const base = '/item/items'

function withQuery(path: string, values: Record<string, string | number | boolean | undefined>): string {
  const query = new URLSearchParams()
  for (const [key, value] of Object.entries(values)) {
    if (value !== undefined && value !== '') {
      query.set(key, String(value))
    }
  }
  const text = query.toString()
  return text === '' ? path : `${path}?${text}`
}

export const itemApi = {
  /** Artikel seitenweise, sortiert nach Artikelnummer und Bezeichnung; verlangt das Leserecht der Maske «Artikel». */
  list: (filter: ItemListFilter = {}) =>
    api<Paged<Item>>(
      withQuery(base, {
        search: filter.search?.trim(),
        isActive: filter.isActive,
        groupId: filter.groupId,
        categoryId: filter.categoryId,
        page: filter.page,
        pageSize: filter.pageSize,
      }),
    ),

  get: (id: string) => api<Item>(`${base}/${id}`),

  /**
   * Artikel für die Auswahl in einer anderen Maske, seitenweise, z. B.
   * `itemApi.options({ search: 'karton', groupTypeNumber: 3 })`. Ohne weitere Angabe nur aktive
   * Artikel ohne Hilfsartikel, Texte auf Deutsch; mit `language: 'fr'` in der Sprache des Belegs.
   * Verlangt nur eine Anmeldung, kein Recht auf die Maske «Artikel».
   */
  options: (filter: ItemOptionsFilter = {}) =>
    api<Paged<ItemOption>>(
      withQuery(`${base}/options`, {
        search: filter.search?.trim(),
        groupTypeNumber: filter.groupTypeNumber,
        groupId: filter.groupId,
        includeInactive: filter.includeInactive === true ? true : undefined,
        includeHelperItems: filter.includeHelperItems === true ? true : undefined,
        page: filter.page,
        pageSize: filter.pageSize,
        language: filter.language,
      }),
    ),

  /**
   * Ein Artikel für eine andere Maske, auch wenn er nicht aktiv oder ein Hilfsartikel ist, mit
   * Bezeichnung und Beschreibung in der verlangten Sprache (ohne Angabe Deutsch). Verlangt nur
   * eine Anmeldung.
   */
  option: (id: string, language?: ItemLanguage) => api<ItemOption>(withQuery(`${base}/options/${id}`, { language })),

  /** Artikelkategorien für die Auswahlliste, sortiert nach Bezeichnung. Verlangt nur eine Anmeldung. */
  categoryOptions: () => api<ItemCategoryOption[]>(`${base}/category-options`),

  create: (input: ItemInput) => api<Item>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: ItemInput) => api<Item>(`${base}/${id}`, { method: 'PUT', body: { version, data: input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
