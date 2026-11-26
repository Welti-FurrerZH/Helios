import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useId, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Bar,
  Button,
  Card,
  Checkbox,
  Field,
  FieldError,
  FieldHint,
  FormGrid,
  Label,
  LinkButton,
  ListMessage,
  MainPane,
  NumberInput,
  Pager,
  Panel,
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
  TextInput,
  Th,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  ToolbarStatus,
  Tr,
  TreeItem,
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import { currencyApi } from '../../finance/currencies/currencyApi'
import { departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { itemApi, itemOptionsQueryKey } from '../items/itemApi'
import {
  type ItemPriceRow,
  type PriceList,
  type PriceListPeriod,
  type PriceQuote,
  itemPriceApi,
  itemPriceLimits,
  itemPriceRowsQueryKey,
  itemPriceRowsQueryPrefix,
  priceListsQueryKey,
} from './itemPriceApi'

// Maske «Artikelpreise» (Original: Context «ItemPrice»).
// Links der Baum der Preislisten mit ihren Gültigkeitsperioden, rechts das Formular des gewählten
// Knotens und – bei einer Periode – ihre Preise. Anders als im Original werden die Preise nicht
// alle auf einmal geladen: Gesucht und geblättert wird auf dem Server. Gespeichert wird
// ausdrücklich (Schaltfläche oder Ctrl+S). Die «Preisabfrage» zeigt, welchen Preis Offerte,
// Auftrag und Rechnung für einen Artikel an einem Stichtag finden.

// ---------------------------------------------------------------------------------------------
// Auswahl und Formular
// ---------------------------------------------------------------------------------------------

/** Was der Benutzer gewählt hat – nur die Schlüssel; die Datensätze dazu stehen in der geladenen Liste. */
type Selection =
  | { kind: 'none' }
  | { kind: 'newList' }
  | { kind: 'list'; id: string }
  | { kind: 'newPeriod'; listId: string }
  | { kind: 'period'; listId: string; id: string }

/**
 * Die Auswahl zusammen mit ihren Datensätzen. Fehlt ein Datensatz (inzwischen von jemand anderem
 * gelöscht), gilt nichts als gewählt.
 */
type Selected =
  | { kind: 'none' }
  | { kind: 'newList' }
  | { kind: 'list'; list: PriceList }
  | { kind: 'newPeriod'; list: PriceList }
  | { kind: 'period'; list: PriceList; period: PriceListPeriod }

/** Ein Formular für Preisliste und Periode; je nach Knoten gelten nur die passenden Felder. */
interface Draft {
  name: string
  departmentId: string
  validFrom: string
  validTo: string
}

/** Stand des Formulars: worauf er beruht und was der Benutzer daraus gemacht hat. */
interface Editing {
  key: string
  /** Versionsmarke des Datensatzes, aus dem das Formular gefüllt wurde; 0 ohne Datensatz. */
  version: number
  original: Draft
  draft: Draft
}

type FieldErrors = Partial<Record<string, string>>

const noLists: PriceList[] = []
const noFieldErrors: FieldErrors = {}

const departmentOptionsParams = { includeDeleted: true } as const
const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', 'includeDeleted'] as const

const pad = (value: number): string => String(value).padStart(2, '0')

/** Heutiges Datum (Ortszeit) als ISO-Datum. */
function today(): string {
  const now = new Date()
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`
}

/** ISO-Datum (JJJJ-MM-TT) als TT.MM.JJJJ. */
function formatDate(iso: string | null): string {
  if (iso === null) {
    return ''
  }
  const [year, month, day] = iso.split('-')
  return year !== undefined && month !== undefined && day !== undefined ? `${day}.${month}.${year}` : iso
}

const formatAmount = (value: number): string => value.toLocaleString('de-CH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Preis für ein Eingabefeld: zwei Nachkommastellen, Punkt als Dezimalzeichen. */
const priceText = (value: number): string => value.toFixed(2)

/** Liest einen Preis mit höchstens zwei Nachkommastellen (Punkt oder Komma); `null`, wenn die Eingabe keiner ist. */
function parsePrice(text: string): number | null {
  const normalised = text.trim().replace(',', '.')
  if (!/^-?\d{1,8}(\.\d{1,2})?$/.test(normalised)) {
    return null
  }
  const value = Number(normalised)
  return Number.isFinite(value) && Math.abs(value) <= itemPriceLimits.priceMax ? value : null
}

/** Liest eine Zahl mit Punkt oder Komma; `null`, wenn die Eingabe keine ist. */
function parseNumber(text: string): number | null {
  const normalised = text.trim().replace(',', '.')
  if (!/^-?\d+(\.\d+)?$/.test(normalised)) {
    return null
  }
  const value = Number(normalised)
  return Number.isFinite(value) ? value : null
}

const periodLabel = (period: PriceListPeriod): string => period.name || `${formatDate(period.validFrom)} – ${formatDate(period.validTo)}`

function resolve(selection: Selection, lists: readonly PriceList[]): Selected {
  switch (selection.kind) {
    case 'none':
    case 'newList':
      return selection
    case 'list': {
      const list = lists.find((entry) => entry.id === selection.id)
      return list ? { kind: 'list', list } : { kind: 'none' }
    }
    case 'newPeriod': {
      const list = lists.find((entry) => entry.id === selection.listId)
      return list ? { kind: 'newPeriod', list } : { kind: 'none' }
    }
    case 'period': {
      const list = lists.find((entry) => entry.id === selection.listId)
      const period = list?.periods.find((entry) => entry.id === selection.id)
      return list && period ? { kind: 'period', list, period } : { kind: 'none' }
    }
  }
}

function keyOf(selected: Selected): string {
  switch (selected.kind) {
    case 'list':
      return `list:${selected.list.id}`
    case 'newPeriod':
      return `newPeriod:${selected.list.id}`
    case 'period':
      return `period:${selected.period.id}`
    default:
      return selected.kind
  }
}

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number =>
  selected.kind === 'list' ? selected.list.version : selected.kind === 'period' ? selected.period.version : 0

function draftOf(selected: Selected): Draft {
  switch (selected.kind) {
    case 'list':
      return { name: selected.list.name, departmentId: selected.list.departmentId ?? '', validFrom: '', validTo: '' }
    case 'period':
      return { name: selected.period.name, departmentId: '', validFrom: selected.period.validFrom, validTo: selected.period.validTo }
    case 'newPeriod': {
      // Vorschlag: von heute bis Ende Jahr (das Original schlägt für beide das Tagesdatum vor).
      const from = today()
      return { name: '', departmentId: '', validFrom: from, validTo: `${from.slice(0, 4)}-12-31` }
    }
    default:
      return { name: '', departmentId: '', validFrom: '', validTo: '' }
  }
}

function startEditing(selected: Selected): Editing {
  const draft = draftOf(selected)
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const hasChanges = (editing: Editing): boolean =>
  editing.draft.name !== editing.original.name ||
  editing.draft.departmentId !== editing.original.departmentId ||
  editing.draft.validFrom !== editing.original.validFrom ||
  editing.draft.validTo !== editing.original.validTo

const isPeriodKind = (kind: Selected['kind']): boolean => kind === 'period' || kind === 'newPeriod'

/** Prüft vor dem Senden, was sich ohne die API entscheiden lässt. Die Überschneidung von Perioden prüft die API. */
function checkDraft(kind: Selected['kind'], draft: Draft): FieldErrors {
  const errors: FieldErrors = {}
  if (isPeriodKind(kind)) {
    if (draft.validFrom === '') {
      errors.ValidFrom = 'Bitte ein Von-Datum eingeben.'
    }
    if (draft.validTo === '') {
      errors.ValidTo = 'Bitte ein Bis-Datum eingeben.'
    } else if (draft.validFrom !== '' && draft.validTo < draft.validFrom) {
      errors.ValidTo = 'Das Bis-Datum darf nicht vor dem Von-Datum liegen.'
    }
  } else if (draft.name.trim() === '') {
    errors.Name = 'Bitte eine Bezeichnung eingeben.'
  }
  return errors
}

/** Feldname der API zu einem Feld des Formulars. */
const propertyOf: Record<keyof Draft, string> = { name: 'Name', departmentId: 'DepartmentId', validFrom: 'ValidFrom', validTo: 'ValidTo' }

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = { Name: 'itemprice-name', ValidFrom: 'itemprice-from', ValidTo: 'itemprice-to' }

/** Reihenfolge der Listen wie in der API: nach Bezeichnung. */
const byName = (a: PriceList, b: PriceList): number => a.name.localeCompare(b.name, 'de-CH', { sensitivity: 'accent' }) || a.id.localeCompare(b.id)

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
type SaveJob =
  | { kind: 'newList'; draft: Draft }
  | { kind: 'list'; id: string; version: number; draft: Draft }
  | { kind: 'newPeriod'; listId: string; knownPeriodIds: string[]; draft: Draft }
  | { kind: 'period'; listId: string; id: string; version: number; draft: Draft }

type RemoveJob = { kind: 'list'; id: string; version: number } | { kind: 'period'; listId: string; id: string; version: number }

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

export function ItemPricesPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('item.prices.edit')
  const canRemove = hasPermission('item.prices.delete')

  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({ queryKey: priceListsQueryKey, queryFn: itemPriceApi.lists })
  const lists = data ?? noLists
  const departmentsQuery = useQuery({ queryKey: departmentOptionsQueryKey, queryFn: () => departmentsApi.options(departmentOptionsParams) })
  const departments = departmentsQuery.data

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)
  /** Die Preise der gewählten Periode enthalten nicht gespeicherte Eingaben. */
  const [rowsDirty, setRowsDirty] = useState(false)
  const [lookupOpen, setLookupOpen] = useState(false)

  const selected = useMemo(() => resolve(selection, lists), [selection, lists])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind !== 'none' && selection.kind !== 'newList' && selected.kind === 'none'

  // Das Formular folgt der Auswahl und dem geladenen Stand – ausser es enthält Änderungen: Die
  // überschreibt ein neu geladener Stand nie; stattdessen erscheint unten ein Hinweis.
  const loadedVersion = versionOf(selected)
  let editing = storedEditing
  if (editing.key !== keyOf(selected) || (editing.version !== loadedVersion && !hasChanges(editing))) {
    editing = startEditing(selected)
    setEditing(editing)
  }
  const draft = editing.draft

  const isEditing = selected.kind !== 'none'
  const isNew = selected.kind === 'newList' || selected.kind === 'newPeriod'
  const formDirty = isEditing && (isNew || hasChanges(editing))
  const isDirty = formDirty || rowsDirty
  /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = editing.version !== loadedVersion

  const discardChanges = useCallback(() => setEditing((current) => ({ ...current, draft: current.original })), [])

  const select = useCallback(
    (next: Selection) => {
      if (isDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
        return
      }
      setError(null)
      setFieldErrors(noFieldErrors)
      discardChanges()
      setRowsDirty(false)
      setSelection(next)
    },
    [isDirty, discardChanges],
  )

  const putList = useCallback(
    (list: PriceList) =>
      queryClient.setQueryData<PriceList[]>(priceListsQueryKey, (current = []) => [...current.filter((entry) => entry.id !== list.id), list].sort(byName)),
    [queryClient],
  )

  const save = useMutation({
    mutationFn: (job: SaveJob): Promise<PriceList> => {
      const name = job.draft.name.trim()
      switch (job.kind) {
        case 'newList':
          return itemPriceApi.createList({ name, departmentId: job.draft.departmentId === '' ? null : job.draft.departmentId })
        case 'list':
          return itemPriceApi.updateList(job.id, job.version, { name, departmentId: job.draft.departmentId === '' ? null : job.draft.departmentId })
        case 'newPeriod':
          return itemPriceApi.createPeriod(job.listId, { name, validFrom: job.draft.validFrom, validTo: job.draft.validTo })
        case 'period':
          return itemPriceApi.updatePeriod(job.listId, job.id, job.version, { name, validFrom: job.draft.validFrom, validTo: job.draft.validTo })
      }
    },
    onSuccess: (list, job) => {
      putList(list)
      setError(null)
      setFieldErrors(noFieldErrors)
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      let next: Selected = { kind: 'list', list }
      if (job.kind === 'newPeriod') {
        const created = list.periods.find((period) => !job.knownPeriodIds.includes(period.id))
        next = created ? { kind: 'period', list, period: created } : next
      } else if (job.kind === 'period') {
        const period = list.periods.find((entry) => entry.id === job.id)
        next = period ? { kind: 'period', list, period } : next
      }
      setSelection(next.kind === 'period' ? { kind: 'period', listId: list.id, id: next.period.id } : { kind: 'list', id: list.id })
      setEditing(startEditing(next))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async (job: RemoveJob): Promise<PriceList | null> => {
      if (job.kind === 'list') {
        await itemPriceApi.removeList(job.id, job.version)
        return null
      }
      return itemPriceApi.removePeriod(job.listId, job.id, job.version)
    },
    onSuccess: (list, job) => {
      if (list === null) {
        queryClient.setQueryData<PriceList[]>(priceListsQueryKey, (current = []) => current.filter((entry) => entry.id !== job.id))
        setSelection({ kind: 'none' })
      } else {
        putList(list)
        setSelection({ kind: 'list', id: list.id })
      }
      setError(null)
      setFieldErrors(noFieldErrors)
      setRowsDirty(false)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = formDirty && !busy && canEdit
  const canDelete = (selected.kind === 'list' || selected.kind === 'period') && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    if (!canSave) {
      return
    }
    const errors = checkDraft(selected.kind, editing.draft)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
      return
    }
    switch (selected.kind) {
      case 'newList':
        startSave({ kind: 'newList', draft: editing.draft })
        break
      case 'list':
        startSave({ kind: 'list', id: selected.list.id, version: editing.version, draft: editing.draft })
        break
      case 'newPeriod':
        startSave({
          kind: 'newPeriod',
          listId: selected.list.id,
          knownPeriodIds: selected.list.periods.map((period) => period.id),
          draft: editing.draft,
        })
        break
      case 'period':
        startSave({ kind: 'period', listId: selected.list.id, id: selected.period.id, version: editing.version, draft: editing.draft })
        break
      default:
        break
    }
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (!canDelete) {
      return
    }
    if (selected.kind === 'list') {
      const label = selected.list.name || '(ohne Bezeichnung)'
      const periods = selected.list.periods.length
      const hint = periods > 0 ? ` Ihre ${periods} ${periods === 1 ? 'Periode wird' : 'Perioden werden'} mitgelöscht; deren Preise gelten danach nicht mehr.` : ''
      if (window.confirm(`Soll die Preisliste «${label}» gelöscht werden?${hint}`)) {
        remove.mutate({ kind: 'list', id: selected.list.id, version: editing.version })
      }
    } else if (selected.kind === 'period') {
      if (window.confirm(`Soll die Periode «${periodLabel(selected.period)}» gelöscht werden? Ihre Preise gelten danach nicht mehr.`)) {
        remove.mutate({ kind: 'period', listId: selected.list.id, id: selected.period.id, version: editing.version })
      }
    }
  }

  /** Lädt den aktuellen Stand und verwirft die Eingaben des Formulars. */
  const reload = () => {
    setError(null)
    setFieldErrors(noFieldErrors)
    discardChanges()
    if (selection.kind === 'newList' || selection.kind === 'newPeriod') {
      setSelection({ kind: 'none' })
    }
    void refetch()
    void queryClient.invalidateQueries({ queryKey: itemPriceRowsQueryPrefix })
  }

  const onRefresh = () => {
    if (formDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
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

  // Dem Rahmen melden, ob es nicht gespeicherte Änderungen gibt.
  useEffect(() => {
    onDirtyChange?.(isDirty)
  }, [isDirty, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])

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
    const property = propertyOf[key]
    if (fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }
  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(property)

  const departmentName = (id: string | null): string => {
    if (id === null) {
      return ''
    }
    const department = departments?.find((entry) => entry.id === id)
    return department ? department.abbreviation || department.name : ''
  }

  /** Die Preisliste, zu der eine neue Periode gehören würde. */
  const listForNewPeriod = selected.kind === 'list' || selected.kind === 'period' || selected.kind === 'newPeriod' ? selected.list : null

  const title =
    selected.kind === 'newList' ? 'Neue Preisliste'
    : selected.kind === 'list' ? `Preisliste: ${selected.list.name || '(ohne Bezeichnung)'}`
    : selected.kind === 'newPeriod' ? `Neue Periode der Preisliste «${selected.list.name}»`
    : selected.kind === 'period' ? `Periode der Preisliste «${selected.list.name}»`
    : 'Keine Preisliste gewählt'

  const showPeriodFields = isPeriodKind(selected.kind)

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Artikelpreise</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => select({ kind: 'newList' })} disabled={busy || !canEdit}>
          Neue Preisliste
        </ToolbarButton>
        <ToolbarButton
          icon="plus"
          onClick={() => listForNewPeriod && select({ kind: 'newPeriod', listId: listForNewPeriod.id })}
          disabled={busy || !canEdit || listForNewPeriod === null}
          title="Neue Gültigkeitsperiode der gewählten Preisliste"
        >
          Neue Periode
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
        <ToolbarSeparator />
        <ToolbarButton icon={lookupOpen ? undefined : 'search'} onClick={() => setLookupOpen((open) => !open)}>
          {lookupOpen ? 'Preisabfrage schliessen' : 'Preisabfrage'}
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
          {error?.isConflict && !outdated && (selected.kind === 'list' || selected.kind === 'period') && (
            <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>
          )}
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

      {lookupOpen && <PriceLookup lists={lists} />}

      <Split>
        {/* Baum: Preislisten mit ihren Perioden */}
        <SidePane as="nav" scroll aria-label="Preislisten" className="w-80">
          {isLoading && <ListMessage loading>Lädt …</ListMessage>}
          {!isLoading && !loadError && lists.length === 0 && <ListMessage>Noch keine Preisliste erfasst.</ListMessage>}
          <ul>
            {lists.map((list) => {
              const listSelected = (selected.kind === 'list' || selected.kind === 'newPeriod') && selected.list.id === list.id
              const department = departmentName(list.departmentId)
              return (
                <li key={list.id} className="border-b border-line">
                  <TreeItem
                    label={list.name || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}
                    hint={department}
                    selected={listSelected}
                    bold
                    onClick={() => select({ kind: 'list', id: list.id })}
                  />
                  <ul>
                    {list.periods.map((period) => {
                      const periodSelected = selected.kind === 'period' && selected.period.id === period.id
                      return (
                        <li key={period.id}>
                          <TreeItem
                            level={1}
                            label={
                              <>
                                {periodLabel(period)}
                                {period.name !== '' && (
                                  <span className="ml-2 text-xs text-ink-subtle">
                                    {formatDate(period.validFrom)} – {formatDate(period.validTo)}
                                  </span>
                                )}
                              </>
                            }
                            selected={periodSelected}
                            onClick={() => select({ kind: 'period', listId: list.id, id: period.id })}
                          />
                        </li>
                      )
                    })}
                  </ul>
                </li>
              )
            })}
          </ul>
        </SidePane>

        <MainPane>
          <Panel
            as="form"
            onSubmit={(event) => {
              event.preventDefault()
              onSave()
            }}
          >
            <PaneTitle>{title}</PaneTitle>
            <FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit} className="max-w-3xl">
              <Label htmlFor="itemprice-name" required={!showPeriodFields}>
                Bezeichnung
              </Label>
              <Field error={fieldError('Name')}>
                <TextInput
                  id="itemprice-name"
                  maxLength={showPeriodFields ? itemPriceLimits.periodName : itemPriceLimits.listName}
                  aria-required={!showPeriodFields}
                  aria-invalid={fieldError('Name') !== undefined}
                  placeholder={showPeriodFields ? 'leer = der Zeitraum' : undefined}
                  value={draft.name}
                  onChange={(event) => set('name', event.target.value)}
                />
              </Field>
              {!showPeriodFields && (
                <>
                  <Label htmlFor="itemprice-department">Bereich</Label>
                  <Field error={fieldError('DepartmentId')}>
                    <Select
                      id="itemprice-department"
                      className="max-w-md"
                      value={draft.departmentId}
                      onChange={(event) => set('departmentId', event.target.value)}
                    >
                      <option value="">(alle Bereiche)</option>
                      {draft.departmentId !== '' && departments !== undefined && !departments.some((entry) => entry.id === draft.departmentId) && (
                        <option value={draft.departmentId}>(unbekannter Bereich)</option>
                      )}
                      {departments
                        ?.filter((entry) => !entry.isDeleted || entry.id === draft.departmentId)
                        .map((entry) => (
                          <option key={entry.id} value={entry.id}>
                            {entry.name}
                            {entry.isDeleted ? ' (gelöscht)' : ''}
                          </option>
                        ))}
                    </Select>
                  </Field>
                </>
              )}
              {showPeriodFields && (
                <>
                  <Label htmlFor="itemprice-from" required>
                    Datum (von)
                  </Label>
                  <Field error={fieldError('ValidFrom')}>
                    <TextInput
                      id="itemprice-from"
                      type="date"
                      className="max-w-48"
                      aria-required="true"
                      value={draft.validFrom}
                      onChange={(event) => set('validFrom', event.target.value)}
                    />
                  </Field>
                  <Label htmlFor="itemprice-to" required>
                    Datum (bis)
                  </Label>
                  <Field error={fieldError('ValidTo')}>
                    <TextInput
                      id="itemprice-to"
                      type="date"
                      className="max-w-48"
                      aria-required="true"
                      value={draft.validTo}
                      onChange={(event) => set('validTo', event.target.value)}
                    />
                  </Field>
                </>
              )}
            </FormGrid>
            {selected.kind === 'list' && selected.list.legacyId !== null && (
              <FieldHint className="mt-2">Nummer im Altsystem: {selected.list.legacyId}</FieldHint>
            )}
            {/* Enter in einem Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
            <button type="submit" hidden disabled={!canSave} />
          </Panel>

          {selected.kind === 'period' ? (
            <PeriodPrices
              key={selected.period.id}
              period={selected.period}
              lists={lists}
              active={active}
              canEdit={canEdit}
              canRemove={canRemove}
              onDirtyChange={setRowsDirty}
            />
          ) : (
            <ListMessage>
              {selected.kind === 'list'
                ? 'Die Preise hängen an den Perioden der Preisliste. Bitte links eine Periode wählen oder eine neue anlegen.'
                : selected.kind === 'newPeriod'
                  ? 'Nach dem Speichern der Periode können ihre Preise erfasst werden.'
                  : 'Bitte links eine Preisliste oder eine Periode wählen.'}
            </ListMessage>
          )}
        </MainPane>
      </Split>
    </Screen>
  )
}

// ---------------------------------------------------------------------------------------------
// Preise einer Periode
// ---------------------------------------------------------------------------------------------

const pageSize = 50
const searchDelayMs = 300
const noRows: ItemPriceRow[] = []

/** Nicht gespeicherte Eingabe zu einem Preis und die Versionsmarke, auf der sie beruht. */
interface RowEdit {
  version: number
  text: string
}

interface PeriodPricesProps {
  period: PriceListPeriod
  lists: readonly PriceList[]
  active: boolean
  canEdit: boolean
  canRemove: boolean
  onDirtyChange: (dirty: boolean) => void
}

function PeriodPrices({ period, lists, active, canEdit, canRemove, onDirtyChange }: PeriodPricesProps) {
  const queryClient = useQueryClient()

  const [searchText, setSearchText] = useState('')
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [edits, setEdits] = useState<Record<string, RowEdit>>({})
  const [rowErrors, setRowErrors] = useState<Record<string, string>>({})
  const [error, setError] = useState<ApiError | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [addOpen, setAddOpen] = useState(false)
  const [copySource, setCopySource] = useState('')

  // Gesucht wird erst, wenn die Eingabe einen Augenblick ruht; eine neue Suche beginnt auf Seite 1.
  useEffect(() => {
    const timer = window.setTimeout(() => {
      setSearch(searchText.trim())
      setPage(1)
    }, searchDelayMs)
    return () => window.clearTimeout(timer)
  }, [searchText])

  const filter = useMemo(() => ({ periodId: period.id, search, page, pageSize }), [period.id, search, page])
  const rowsQuery = useQuery({
    queryKey: itemPriceRowsQueryKey(filter),
    queryFn: () => itemPriceApi.rows(filter),
    // Beim Blättern und Suchen bleibt die bisherige Seite stehen, bis die neue geladen ist.
    placeholderData: keepPreviousData,
  })
  const rows = rowsQuery.data?.items ?? noRows
  const totalCount = rowsQuery.data?.totalCount ?? 0
  const totalPages = Math.max(1, rowsQuery.data?.totalPages ?? 1)

  const editCount = Object.keys(edits).length
  const dirty = editCount > 0

  useEffect(() => {
    onDirtyChange(dirty)
  }, [dirty, onDirtyChange])
  useEffect(() => () => onDirtyChange(false), [onDirtyChange])

  const dropEdit = useCallback((id: string) => {
    setEdits((current) => {
      const { [id]: _dropped, ...rest } = current
      return rest
    })
    setRowErrors((current) => {
      const { [id]: _dropped, ...rest } = current
      return rest
    })
  }, [])

  const refreshRows = useCallback(() => queryClient.invalidateQueries({ queryKey: itemPriceRowsQueryPrefix }), [queryClient])

  const onPriceInput = (row: ItemPriceRow, text: string) => {
    setMessage(null)
    if (text === priceText(row.price)) {
      // Wieder der gespeicherte Wert: keine Änderung mehr.
      dropEdit(row.id)
      return
    }
    setEdits((current) => ({ ...current, [row.id]: { version: current[row.id]?.version ?? row.version, text } }))
    setRowErrors((current) => {
      const { [row.id]: _dropped, ...rest } = current
      return rest
    })
  }

  const saveRow = useMutation({
    mutationFn: ({ id, version, price }: { id: string; version: number; price: number }) => itemPriceApi.update(id, version, price),
    onSuccess: (saved) => {
      queryClient.setQueryData<typeof rowsQuery.data>(itemPriceRowsQueryKey(filter), (current) =>
        current ? { ...current, items: current.items.map((row) => (row.id === saved.id ? saved : row)) } : current,
      )
      dropEdit(saved.id)
    },
  })

  const { mutateAsync: saveRowAsync } = saveRow
  /** Speichert alle geänderten Preise der Reihe nach; beim ersten Fehler bleibt der Rest als Eingabe stehen. */
  const saveAll = useCallback(async () => {
    if (!canEdit || saveRow.isPending) {
      return
    }
    setError(null)
    setMessage(null)
    const invalid: Record<string, string> = {}
    const jobs: { id: string; version: number; price: number }[] = []
    for (const [id, edit] of Object.entries(edits)) {
      const price = parsePrice(edit.text)
      if (price === null) {
        invalid[id] = 'Kein gültiger Preis (höchstens zwei Nachkommastellen).'
      } else {
        jobs.push({ id, version: edit.version, price })
      }
    }
    setRowErrors(invalid)
    if (Object.keys(invalid).length > 0) {
      return
    }
    for (const job of jobs) {
      try {
        await saveRowAsync(job)
      } catch (failure) {
        const apiError = toApiError(failure)
        setRowErrors((current) => ({
          ...current,
          [job.id]: apiError.isConflict ? 'Der Preis wurde inzwischen von jemand anderem geändert.' : apiError.message,
        }))
        setError(apiError)
        if (apiError.isConflict) {
          // Den aktuellen Stand holen: Die Zeile zeigt dann den neuen Preis neben der eigenen Eingabe.
          void refreshRows()
        }
        return
      }
    }
    if (jobs.length > 0) {
      setMessage(jobs.length === 1 ? 'Der Preis ist gespeichert.' : `${jobs.length} Preise sind gespeichert.`)
    }
  }, [canEdit, saveRow.isPending, edits, saveRowAsync, refreshRows])

  // Ctrl+S speichert auch die geänderten Preise – nur in der sichtbaren Maske.
  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
        event.preventDefault()
        void saveAll()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active, saveAll])

  const removeRow = useMutation({
    mutationFn: ({ id, version }: { id: string; version: number }) => itemPriceApi.remove(id, version),
    onSuccess: (_result, job) => {
      dropEdit(job.id)
      setError(null)
      setMessage('Der Preis ist gelöscht.')
      void refreshRows()
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const copy = useMutation({
    mutationFn: (sourcePeriodId: string) => itemPriceApi.copyPrices(period.id, sourcePeriodId),
    onSuccess: (result) => {
      setError(null)
      setMessage(result.added === 0 ? 'Es gab nichts zu kopieren: Alle aktiven Artikel der Quelle haben hier schon einen Preis.' : `${result.added} Preise kopiert.`)
      void refreshRows()
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  /** Alle anderen Perioden als mögliche Quelle einer Kopie. */
  const copySources = useMemo(
    () =>
      lists.flatMap((list) =>
        list.periods.filter((entry) => entry.id !== period.id).map((entry) => ({ id: entry.id, label: `${list.name} – ${periodLabel(entry)}` })),
      ),
    [lists, period.id],
  )

  const onCopy = () => {
    const source = copySources.find((entry) => entry.id === copySource)
    if (source === undefined) {
      return
    }
    if (window.confirm(`Sollen die Preise der aktiven Artikel aus «${source.label}» in diese Periode kopiert werden? Artikel, die hier schon einen Preis haben, bleiben unverändert.`)) {
      copy.mutate(source.id)
    }
  }

  const busy = saveRow.isPending || removeRow.isPending || copy.isPending

  return (
    <div className="flex min-h-0 flex-1 flex-col">
      <Bar className="flex-wrap">
        <PaneTitle className="mb-0 mr-2">Preise</PaneTitle>
        <SearchInput
          className="max-w-64"
          placeholder="Artikel suchen (Bezeichnung, Nr.)"
          aria-label="Artikel suchen"
          value={searchText}
          onChange={(event) => setSearchText(event.target.value)}
        />
        <Button variant="primary" icon="save" onClick={() => void saveAll()} disabled={!dirty || busy || !canEdit} title="Geänderte Preise speichern (Ctrl+S)">
          {saveRow.isPending ? 'Speichert …' : editCount > 0 ? `Preise speichern (${editCount})` : 'Preise speichern'}
        </Button>
        <Button icon={addOpen ? undefined : 'plus'} onClick={() => setAddOpen((open) => !open)} disabled={!canEdit}>
          {addOpen ? 'Auswahl schliessen' : 'Artikel hinzufügen'}
        </Button>
        <ToolbarSeparator />
        <Select
          className="max-w-72"
          aria-label="Preise kopieren von"
          value={copySource}
          disabled={!canEdit || busy}
          onChange={(event) => setCopySource(event.target.value)}
        >
          <option value="">Kopieren von …</option>
          {copySources.map((entry) => (
            <option key={entry.id} value={entry.id}>
              {entry.label}
            </option>
          ))}
        </Select>
        <Button icon="copy" onClick={onCopy} disabled={!canEdit || busy || copySource === ''}>
          {copy.isPending ? 'Kopiert …' : 'Kopieren'}
        </Button>
        <ToolbarStatus>
          {totalCount} {totalCount === 1 ? 'Preis' : 'Preise'}
        </ToolbarStatus>
      </Bar>

      {(error ?? rowsQuery.error) && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(error ?? (rowsQuery.error as Error)).message}</p>
        </Banner>
      )}
      {message !== null && (
        <Banner tone="success" role="status">
          {message}
        </Banner>
      )}

      {addOpen && (
        <AddItems
          periodId={period.id}
          onAdded={(text) => {
            setError(null)
            setMessage(text)
            void refreshRows()
          }}
          onError={setError}
        />
      )}

      <ScrollArea>
        <Table dense>
          <TableHead>
            <tr>
              <Th className="w-32">Artikelnr.</Th>
              <Th className="w-56">Artikelgruppe</Th>
              <Th>Artikel</Th>
              <Th className="w-40" numeric>
                Preis
              </Th>
              <Th className="w-28" />
            </tr>
          </TableHead>
          <tbody>
            {rows.map((row) => {
              const edit = edits[row.id]
              const rowError = rowErrors[row.id]
              // Der Preis wurde neu geladen und hat sich geändert, während hier eine Eingabe steht.
              const rowOutdated = edit !== undefined && edit.version !== row.version
              return (
                <Tr key={row.id} tone={edit !== undefined ? 'changed' : undefined}>
                  <Td className="tabular-nums">{row.itemNumber}</Td>
                  <Td>{row.groupName}</Td>
                  <Td>
                    {row.itemName || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}
                    {!row.itemIsActive && <span className="ml-2 text-xs text-ink-subtle">(nicht aktiv)</span>}
                  </Td>
                  <Td numeric>
                    <NumberInput
                      inputMode="decimal"
                      aria-label={`Preis ${row.itemNumber} ${row.itemName}`}
                      aria-invalid={rowError !== undefined}
                      disabled={!canEdit}
                      value={edit?.text ?? priceText(row.price)}
                      onChange={(event) => onPriceInput(row, event.target.value)}
                      onKeyDown={(event) => {
                        if (event.key === 'Enter') {
                          event.preventDefault()
                          void saveAll()
                        }
                      }}
                    />
                    {rowError !== undefined && <FieldError className="text-left">{rowError}</FieldError>}
                    {rowOutdated && (
                      <FieldHint tone="warning" className="text-left">
                        Inzwischen geändert auf {priceText(row.price)}.{' '}
                        <LinkButton inline onClick={() => dropEdit(row.id)}>
                          Aktuellen Stand laden
                        </LinkButton>
                      </FieldHint>
                    )}
                  </Td>
                  <Td className="text-right">
                    <LinkButton
                      tone="danger"
                      disabled={!canRemove || busy}
                      onClick={() => {
                        const label = `${row.itemNumber} ${row.itemName}`.trim() || 'dieses Artikels'
                        if (window.confirm(`Soll der Preis von «${label}» gelöscht werden?`)) {
                          removeRow.mutate({ id: row.id, version: row.version })
                        }
                      }}
                    >
                      Löschen
                    </LinkButton>
                  </Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {rowsQuery.isLoading && (
          <ListMessage dense loading>
            Lädt …
          </ListMessage>
        )}
        {!rowsQuery.isLoading && !rowsQuery.error && rows.length === 0 && (
          <ListMessage dense>{search === '' ? 'Diese Periode hat noch keine Preise.' : 'Kein Artikel mit Preis gefunden.'}</ListMessage>
        )}
      </ScrollArea>

      <Bar position="bottom">
        <Pager
          page={page}
          totalPages={totalPages}
          busy={rowsQuery.isFetching}
          onPrevious={() => setPage((current) => Math.max(1, current - 1))}
          onNext={() => setPage((current) => Math.min(totalPages, current + 1))}
        />
        {dirty && <ToolbarStatus tone="warning">Geänderte Preise bleiben beim Blättern als Eingabe erhalten.</ToolbarStatus>}
      </Bar>
    </div>
  )
}

// ---------------------------------------------------------------------------------------------
// Artikel in eine Periode aufnehmen (Original: Schaltfläche «Auswahl»)
// ---------------------------------------------------------------------------------------------

const addPageSize = 50

function AddItems(props: { periodId: string; onAdded: (message: string) => void; onError: (error: ApiError | null) => void }) {
  const { periodId, onAdded, onError } = props
  const [searchText, setSearchText] = useState('')
  const [search, setSearch] = useState('')
  const [checked, setChecked] = useState<string[]>([])
  const [startPrice, setStartPrice] = useState('0.00')

  const optionsFilter = useMemo(() => ({ search, pageSize: addPageSize }), [search])
  const options = useQuery({ queryKey: itemOptionsQueryKey(optionsFilter), queryFn: () => itemApi.options(optionsFilter) })
  const found = options.data?.items ?? []
  const price = parsePrice(startPrice)

  const add = useMutation({
    mutationFn: (itemIds: string[]) => itemPriceApi.addMany(periodId, itemIds, price ?? 0),
    onSuccess: (result, itemIds) => {
      const skipped = itemIds.length - result.added
      onAdded(
        `${result.added} ${result.added === 1 ? 'Artikel' : 'Artikel'} aufgenommen` +
          (skipped > 0 ? `; ${skipped} ${skipped === 1 ? 'hatte' : 'hatten'} in dieser Periode bereits einen Preis.` : '.'),
      )
      setChecked([])
    },
    onError: (failure) => onError(toApiError(failure)),
  })

  const toggle = (id: string) => setChecked((current) => (current.includes(id) ? current.filter((entry) => entry !== id) : [...current, id]))
  const allChecked = found.length > 0 && found.every((item) => checked.includes(item.id))
  // Mehrere Perioden können gleichzeitig ein Formular «Artikel hinzufügen» zeigen: eigene Id je Formular.
  const startPriceId = useId()

  return (
    <Panel>
      <form
        className="flex flex-wrap items-center gap-2"
        onSubmit={(event) => {
          event.preventDefault()
          setSearch(searchText.trim())
        }}
      >
        <PaneTitle level={3} className="mb-0">
          Artikel hinzufügen
        </PaneTitle>
        <SearchInput
          className="max-w-64"
          placeholder="Bezeichnung oder Artikelnr."
          aria-label="Artikel für die Aufnahme suchen"
          value={searchText}
          onChange={(event) => setSearchText(event.target.value)}
        />
        <Button icon="search" onClick={() => setSearch(searchText.trim())}>
          Suchen
        </Button>
        <Label htmlFor={startPriceId} className="ml-4">
          Anfangspreis
        </Label>
        <NumberInput
          id={startPriceId}
          className="w-28"
          inputMode="decimal"
          aria-invalid={price === null}
          value={startPrice}
          onChange={(event) => setStartPrice(event.target.value)}
        />
        <Button
          variant="primary"
          icon="plus"
          disabled={checked.length === 0 || price === null || add.isPending || checked.length > itemPriceLimits.itemsPerCall}
          onClick={() => {
            onError(null)
            add.mutate(checked)
          }}
        >
          {add.isPending ? 'Fügt hinzu …' : `Hinzufügen (${checked.length})`}
        </Button>
        <button type="submit" hidden />
      </form>
      {price === null && <FieldError>Kein gültiger Preis (höchstens zwei Nachkommastellen).</FieldError>}
      {options.error && <FieldError>{(options.error as Error).message}</FieldError>}
      <Card className="mt-2 max-h-48 overflow-auto">
        <Table dense>
          <TableHead>
            <tr>
              <Th className="w-10">
                <Checkbox
                  aria-label="Alle gefundenen Artikel wählen"
                  checked={allChecked}
                  onChange={() =>
                    setChecked((current) =>
                      allChecked ? current.filter((id) => !found.some((item) => item.id === id)) : [...new Set([...current, ...found.map((item) => item.id)])],
                    )
                  }
                />
              </Th>
              <Th className="w-32">Artikelnr.</Th>
              <Th>Artikel</Th>
            </tr>
          </TableHead>
          <tbody>
            {found.map((item) => (
              <Tr key={item.id} plain>
                <Td>
                  <Checkbox aria-label={`${item.number} ${item.name} wählen`} checked={checked.includes(item.id)} onChange={() => toggle(item.id)} />
                </Td>
                <Td className="tabular-nums">{item.number}</Td>
                <Td>{item.name}</Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {options.isLoading && (
          <ListMessage dense loading>
            Lädt …
          </ListMessage>
        )}
        {!options.isLoading && found.length === 0 && <ListMessage dense>Kein aktiver Artikel gefunden.</ListMessage>}
      </Card>
      {(options.data?.totalCount ?? 0) > found.length && (
        <FieldHint>
          Gezeigt werden die ersten {found.length} von {options.data?.totalCount} Artikeln; bitte die Suche eingrenzen.
        </FieldHint>
      )}
    </Panel>
  )
}

// ---------------------------------------------------------------------------------------------
// Preisabfrage: Preis für Artikel X am Datum D in Preisliste/Bereich/Währung bei Menge M
// ---------------------------------------------------------------------------------------------

const currenciesQueryKey = ['finance', 'currencies'] as const

function PriceLookup({ lists }: { lists: readonly PriceList[] }) {
  const [itemSearchText, setItemSearchText] = useState('')
  const [itemSearch, setItemSearch] = useState('')
  const [itemId, setItemId] = useState('')
  const [date, setDate] = useState(today)
  const [quantity, setQuantity] = useState('1')
  const [listId, setListId] = useState('')
  const [fallbackId, setFallbackId] = useState('')
  const [departmentId, setDepartmentId] = useState('')
  const [departmentHint, setDepartmentHint] = useState<string | null>(null)
  const [currencyId, setCurrencyId] = useState('')
  const [rate, setRate] = useState('1')
  const [hint, setHint] = useState<string | null>(null)

  const itemFilter = useMemo(() => ({ search: itemSearch, includeInactive: true, pageSize: addPageSize }), [itemSearch])
  const items = useQuery({ queryKey: itemOptionsQueryKey(itemFilter), queryFn: () => itemApi.options(itemFilter) })
  const departments = useQuery({ queryKey: departmentOptionsQueryKey, queryFn: () => departmentsApi.options(departmentOptionsParams) })
  // Die Währungen verlangen das Leserecht der Maske «Währung»; ohne es bleibt nur der Kurs von Hand.
  const currencies = useQuery({ queryKey: currenciesQueryKey, queryFn: currencyApi.list, retry: false })

  const lookup = useMutation({ mutationFn: itemPriceApi.lookup })
  const quote: PriceQuote | undefined = lookup.data

  /** Der Kurs der Währung am Stichtag aus ihren Kursperioden; `null`, wenn keine Periode gilt. */
  const rateOf = (id: string, at: string): number | null => {
    const currency = currencies.data?.find((entry) => entry.id === id)
    if (currency === undefined) {
      return null
    }
    if (currency.isBaseCurrency) {
      return 1
    }
    return currency.rates.find((entry) => entry.validFrom <= at && at <= entry.validTo)?.rate ?? null
  }

  const applyCurrency = (id: string, at: string) => {
    if (id === '') {
      setRate('1')
      setHint(null)
      return
    }
    const found = rateOf(id, at)
    if (found === null) {
      setRate('')
      setHint('Für diese Währung gilt am Stichtag keine Kursperiode; bitte den Kurs von Hand eingeben.')
    } else {
      setRate(String(found))
      setHint(null)
    }
  }

  /**
   * Wählt die Preisliste des Bereichs: zuerst über ihre Id (`priceListId`); die Nummer des Altsystems
   * (`priceListLegacyId`) gilt nur, solange der Bereich noch keine Id trägt.
   */
  const applyDepartment = async (id: string) => {
    setDepartmentId(id)
    setDepartmentHint(null)
    if (id === '') {
      return
    }
    try {
      const department = await departmentsApi.get(id)
      const list =
        department.priceListId !== null
          ? lists.find((entry) => entry.id === department.priceListId)
          : department.priceListLegacyId === null
            ? undefined
            : lists.find((entry) => entry.legacyId === department.priceListLegacyId)
      if (list === undefined) {
        setDepartmentHint('Dieser Bereich hat keine (übernommene) Preisliste; bitte die Preisliste selbst wählen.')
      } else {
        setListId(list.id)
      }
    } catch (failure) {
      setDepartmentHint(toApiError(failure).message)
    }
  }

  const quantityValue = parseNumber(quantity)
  const rateValue = parseNumber(rate)
  const canAsk = itemId !== '' && date !== '' && quantityValue !== null && rateValue !== null && rateValue > 0 && !lookup.isPending

  const ask = () => {
    if (!canAsk || quantityValue === null || rateValue === null) {
      return
    }
    lookup.mutate({
      itemId,
      date,
      quantity: quantityValue,
      priceListId: listId === '' ? undefined : listId,
      fallbackPriceListId: fallbackId === '' ? undefined : fallbackId,
      exchangeRate: rateValue,
    })
  }

  // Preislisten, die zum gewählten Bereich passen: jene ohne Bereich und jene des Bereichs (wie im Original).
  const listChoices = lists.filter((list) => departmentId === '' || list.departmentId === null || list.departmentId === departmentId || list.id === listId)
  const currencyCode = currencies.data?.find((entry) => entry.id === currencyId)?.isoCode ?? ''
  const foundItems = items.data?.items ?? []

  return (
    <Panel as="section" aria-label="Preisabfrage">
      <PaneTitle>Preisabfrage: welchen Preis finden Offerte, Auftrag und Rechnung?</PaneTitle>
      <FormGrid
        as="form"
        className="max-w-5xl grid-cols-[auto_1fr_auto_1fr]"
        onSubmit={(event) => {
          event.preventDefault()
          ask()
        }}
      >
        <Label htmlFor="pricelookup-itemsearch" required>
          Artikel
        </Label>
        <div className="col-span-3 flex flex-wrap gap-2">
          <SearchInput
            id="pricelookup-itemsearch"
            className="max-w-56"
            placeholder="Bezeichnung oder Artikelnr."
            value={itemSearchText}
            onChange={(event) => setItemSearchText(event.target.value)}
            onKeyDown={(event) => {
              if (event.key === 'Enter') {
                event.preventDefault()
                setItemSearch(itemSearchText.trim())
              }
            }}
          />
          <Button icon="search" onClick={() => setItemSearch(itemSearchText.trim())}>
            Suchen
          </Button>
          <Select className="min-w-64 flex-1" aria-label="Artikel wählen" aria-required="true" value={itemId} onChange={(event) => setItemId(event.target.value)}>
            <option value="">{items.isLoading ? 'Lädt …' : '(bitte wählen)'}</option>
            {foundItems.map((item) => (
              <option key={item.id} value={item.id}>
                {`${item.number} ${item.name}`.trim()}
              </option>
            ))}
          </Select>
        </div>

        <Label htmlFor="pricelookup-date" required>
          Datum
        </Label>
        <TextInput
          id="pricelookup-date"
          type="date"
          className="max-w-48"
          aria-required="true"
          value={date}
          onChange={(event) => {
            setDate(event.target.value)
            if (currencyId !== '') {
              applyCurrency(currencyId, event.target.value)
            }
          }}
        />
        <Label htmlFor="pricelookup-quantity">Menge</Label>
        <Field error={quantityValue === null ? 'Bitte eine Zahl eingeben.' : undefined}>
          <NumberInput
            id="pricelookup-quantity"
            className="max-w-32"
            inputMode="decimal"
            value={quantity}
            onChange={(event) => setQuantity(event.target.value)}
          />
        </Field>

        <Label htmlFor="pricelookup-department">Bereich</Label>
        <Field error={departmentHint ?? undefined}>
          <Select id="pricelookup-department" value={departmentId} onChange={(event) => void applyDepartment(event.target.value)}>
            <option value="">(ohne)</option>
            {departments.data
              ?.filter((entry) => !entry.isDeleted)
              .map((entry) => (
                <option key={entry.id} value={entry.id}>
                  {entry.name}
                </option>
              ))}
          </Select>
        </Field>
        <Label htmlFor="pricelookup-list">Preisliste</Label>
        <Select id="pricelookup-list" value={listId} onChange={(event) => setListId(event.target.value)}>
          <option value="">(keine)</option>
          {listChoices.map((list) => (
            <option key={list.id} value={list.id}>
              {list.name}
            </option>
          ))}
        </Select>

        <Label htmlFor="pricelookup-fallback">Standardpreisliste</Label>
        <Select id="pricelookup-fallback" value={fallbackId} onChange={(event) => setFallbackId(event.target.value)}>
          <option value="">(keine)</option>
          {lists.map((list) => (
            <option key={list.id} value={list.id}>
              {list.name}
            </option>
          ))}
        </Select>
        <Label htmlFor="pricelookup-rate">Währung / Kurs</Label>
        <Field error={hint ?? (rateValue === null || rateValue <= 0 ? 'Der Kurs muss grösser als 0 sein.' : undefined)}>
          <div className="flex gap-2">
            {currencies.data !== undefined && (
              <Select
                className="max-w-56"
                aria-label="Währung"
                value={currencyId}
                onChange={(event) => {
                  setCurrencyId(event.target.value)
                  applyCurrency(event.target.value, date)
                }}
              >
                <option value="">(Hauswährung)</option>
                {currencies.data.map((currency) => (
                  <option key={currency.id} value={currency.id}>
                    {currency.isoCode !== '' ? `${currency.isoCode} – ${currency.name}` : currency.name}
                  </option>
                ))}
              </Select>
            )}
            <NumberInput
              id="pricelookup-rate"
              className="max-w-32"
              inputMode="decimal"
              value={rate}
              onChange={(event) => setRate(event.target.value)}
            />
          </div>
        </Field>

        <span />
        <div className="col-span-3">
          <Button variant="primary" icon="search" disabled={!canAsk} onClick={ask}>
            {lookup.isPending ? 'Fragt ab …' : 'Preis abfragen'}
          </Button>
          <button type="submit" hidden />
        </div>
      </FormGrid>

      {lookup.error && (
        <Banner tone="error" role="alert" card className="mt-2 max-w-5xl">
          <p>{toApiError(lookup.error).message}</p>
        </Banner>
      )}

      {quote !== undefined && (
        <Card role="status" padded className="mt-3 max-w-5xl">
          {quote.hasPrice ? (
            <dl className="grid grid-cols-[auto_1fr_auto_1fr] gap-x-4 gap-y-1">
              <dt className="text-ink-muted">Preis je Einheit</dt>
              <dd className="font-semibold tabular-nums">{formatAmount(quote.unitPrice)}</dd>
              <dt className="text-ink-muted">Betrag (Menge {quote.quantity})</dt>
              <dd className="font-semibold tabular-nums">{formatAmount(quote.amount)}</dd>
              {quote.exchangeRate !== 1 && (
                <>
                  <dt className="text-ink-muted">Preis je Einheit {currencyCode}</dt>
                  <dd className="tabular-nums">
                    {formatAmount(quote.unitPriceForeign)} (Kurs {quote.exchangeRate})
                  </dd>
                  <dt className="text-ink-muted">Betrag {currencyCode}</dt>
                  <dd className="tabular-nums">{formatAmount(quote.amountForeign)}</dd>
                </>
              )}
              <dt className="text-ink-muted">Herkunft</dt>
              <dd>
                {quote.source === 'fallbackPriceList' ? 'Standardpreisliste' : 'Preisliste'} «{quote.priceListName}», Periode {formatDate(quote.validFrom)} –{' '}
                {formatDate(quote.validTo)}
              </dd>
              <dt className="text-ink-muted">Artikel</dt>
              <dd>
                {[quote.isFlatPrice ? 'Pauschalpreis' : null, quote.isOverwritable ? 'überschreibbar' : null, quote.isDiscountAllowed ? 'rabattberechtigt' : null]
                  .filter((entry) => entry !== null)
                  .join(', ') || '–'}
              </dd>
            </dl>
          ) : (
            <p>
              Kein Preis am {formatDate(quote.date)}: Weder die Preisliste noch die Standardpreisliste enthält für diesen Artikel einen Preis ungleich 0 in
              einer Periode, die den Stichtag einschliesst. Der Beleg erhält den Preis 0.
            </p>
          )}
        </Card>
      )}
    </Panel>
  )
}
