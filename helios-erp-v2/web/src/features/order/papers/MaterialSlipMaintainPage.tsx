import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { type FormEvent, useEffect, useEffectEvent, useId, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Bar,
  Checkbox,
  Label,
  ListMessage,
  Pager,
  Screen,
  ScreenTitle,
  ScrollArea,
  SegmentedControl,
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
import type { ApiError } from '../../../lib/api'
import { formatDate, todayIso } from '../../../lib/format'
import { formatOrderNumber } from '../../../lib/orderNumber'
import { useAuth } from '../../auth/authContext'
import { customerApi, customerOptionsByIdsQueryKey } from '../../customer/customers/customerApi'
import { departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { isOtherPageOfSameList, type MaterialSlipListPlan, planMaterialSlipList, sameMaterialSlipSearch } from './materialSlipFilter'
import {
  type MaterialSlipMode,
  materialSlipModes,
  type MaterialSlipSaveResult,
  type MaterialSlipSearch,
  type MaterialSlipTask,
  materialSlipTasksQueryKey,
  paperListApi,
  paperListCapabilitiesQueryKey,
  paperListLimits,
  paperListPermissions,
} from './paperListApi'
import { discardQuestion, distinctIds, formatPaperTime, paperDepartmentsQueryKey, schedulingDepartments } from './paperListFormat'
import { refreshAfterPaperChange } from './paperListRefresh'

// Maske «Materialschein bearbeiten» (Original: Context «DeliveryNoteMaintain»; Entwurf «Materialschein»
// 2.1, 2.5, Regeln L-01 bis L-06, R-02, R-03). Wie im Original: Werkzeugleiste «Aktualisieren» und
// «Speichern» (Ctrl+S), Filter «Dispositionsbereich», «Datum (Von)» und «bis», darunter die Liste mit
// Auftr.-Nr., Arbeitsschrittnr., Beschreibung, Kunde, Datum (Von), Zeit und – je nach Ansicht –
// «Status» oder «Standort».
//
// Ansicht «Bereitstellen»: die Bestellungen der eigenen Aufträge im Status 15 mit Material; der Haken
// «Status» meldet sie als bereitgestellt (20). Ansicht «Standort»: alle Bestellungen des gewählten
// Dispositionsbereichs mit Material; die Disposition setzt den Standort.
//
// Abweichungen vom Original (Entwurf A-Ms-05): Die Ansicht folgt den Rechten statt fest der Rolle 12
// (wer beide Rechte hat, schaltet um); «Datum (Von)» ist Pflicht, «bis» höchstens 31 Tage später;
// «Standort» verlangt einen Bereich; gespeichert werden nur die geänderten Zeilen; ein Haken hebt den
// Status nur an. Die Liste lädt beim Öffnen gleich den heutigen Tag und blättert zu 100 Zeilen.
//
// Filterzeile (Regeln in `materialSlipFilter.ts`): «Aktualisieren» prüft zuerst die Auswahl und fragt
// erst danach, ob nicht gespeicherte Änderungen verworfen werden; bei ungültiger Auswahl bleiben Liste
// und Änderungen stehen. Der Wechsel der Ansicht meldet keinen Fehler: Fehlt der Bereich für
// «Standort», bleibt die Liste leer mit dem Hinweis.

/** Was die Maske zeigt: beim Öffnen den heutigen Tag, danach die bestätigte Auswahl – oder nichts, solange die Filterzeile nach dem Wechsel der Ansicht nicht passt. */
type ListState = { kind: 'initial' } | { kind: 'none' } | { kind: 'search'; search: MaterialSlipSearch }

/** Nicht gespeicherte Änderung einer Zeile. */
interface RowEdit {
  orderId: string
  markReady: boolean
  locationId: string | null
}

interface SaveJob {
  mode: MaterialSlipMode
  entries: [string, RowEdit][]
}

type ViewKey = 'ready' | 'location'

const viewItems: { value: ViewKey; label: string; title: string }[] = [
  { value: 'ready', label: 'Bereitstellen', title: 'Eigene Aufträge im Status 15 als bereitgestellt melden' },
  { value: 'location', label: 'Standort', title: 'Standort der Bestellungen eines Dispositionsbereichs setzen' },
]

const noEdits: ReadonlyMap<string, RowEdit> = new Map()

export function MaterialSlipMaintainPage({ active, onDirtyChange }: ScreenProps) {
  const uid = useId()
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  const canView = hasPermission(paperListPermissions.materialSlipsView)
  const canEdit = canView && hasPermission(paperListPermissions.materialSlipsEdit)
  const [today] = useState(todayIso)

  // ---- Rechte und Ansicht (R-02, R-03) ------------------------------------------------------------

  const capabilitiesQuery = useQuery({
    queryKey: paperListCapabilitiesQueryKey,
    queryFn: () => paperListApi.capabilities(),
    enabled: canView,
    staleTime: 5 * 60_000,
    retry: false,
  })
  const capabilities = capabilitiesQuery.data
  const capabilitiesSettled = capabilitiesQuery.isSuccess || capabilitiesQuery.isError
  // Schlägt nur ein späteres Auffrischen fehl, gelten die zuletzt gelesenen Fähigkeiten weiter und die
  // Maske bleibt bearbeitbar; «nur lesbar» stimmt erst, wenn gar keine vorliegen.
  const capabilitiesMissing = capabilitiesQuery.isError && capabilities === undefined
  const canMarkReady = canEdit && capabilities?.canMarkReady === true
  const canSetLocation = canEdit && capabilities?.canSetLocation === true
  const hasBothViews = canMarkReady && canSetLocation
  const [modeChoice, setModeChoice] = useState<MaterialSlipMode>(materialSlipModes.ready)
  // Wer beide Rechte hat, wählt; sonst gilt die eine Ansicht ohne Umschalter.
  const mode: MaterialSlipMode = hasBothViews ? modeChoice : canSetLocation ? materialSlipModes.location : materialSlipModes.ready

  // ---- Filterzeile --------------------------------------------------------------------------------

  const [departmentId, setDepartmentId] = useState('')
  const [from, setFrom] = useState(today)
  const [to, setTo] = useState('')
  const [filterError, setFilterError] = useState<string | null>(null)
  const [listState, setListState] = useState<ListState>({ kind: 'initial' })

  const departmentQuery = useQuery({ queryKey: paperDepartmentsQueryKey, queryFn: () => departmentsApi.options(), enabled: canView, staleTime: 5 * 60_000 })
  const allDepartments = useMemo(() => departmentQuery.data ?? [], [departmentQuery.data])
  const departments = useMemo(() => schedulingDepartments(allDepartments, departmentId), [allDepartments, departmentId])

  // ---- Liste --------------------------------------------------------------------------------------

  // Beim Öffnen: die eigenen Aufträge von heute (Ansicht Bereitstellen). Die Ansicht Standort verlangt zuerst einen Bereich.
  const defaultSearch = useMemo<MaterialSlipSearch | null>(
    () => (capabilitiesSettled && mode === materialSlipModes.ready ? { mode, departmentId: null, from: today, to: null, page: 1 } : null),
    [capabilitiesSettled, mode, today],
  )
  const search = listState.kind === 'search' ? listState.search : listState.kind === 'initial' ? defaultSearch : null
  /** Ansicht der gezeigten Liste; ohne Liste die gewählte. */
  const viewMode = search?.mode ?? mode
  const isLocationView = viewMode === materialSlipModes.location

  const listQuery = useQuery({
    queryKey: materialSlipTasksQueryKey(search),
    queryFn: () => (search === null ? Promise.reject(new Error('Keine Auswahl.')) : paperListApi.materialSlipTasks(search)),
    enabled: search !== null && canView,
    // Beim Blättern bleibt die vorige Seite stehen, bis die neue da ist: Tabelle und Fussleiste springen
    // nicht. Eine andere Auswahl oder Ansicht beginnt leer.
    placeholderData: (previousData, previousQuery) => (isOtherPageOfSameList(previousQuery?.queryKey[3], search) ? previousData : undefined),
    // Die Liste wechselt nicht von selbst unter den Eingaben; neu geladen wird mit «Aktualisieren» und nach dem Speichern.
    refetchOnWindowFocus: false,
    retry: false,
  })
  const page = listQuery.data
  /** Die Zeilen gehören noch zur vorigen Seite (die neue lädt): anzeigen, aber nicht bearbeiten. */
  const isPreviousPage = listQuery.isPlaceholderData
  const loadError = listQuery.error as ApiError | null
  const rows = useMemo(() => page?.items ?? [], [page])
  const isLoading = listQuery.isFetching
  const totalCount = page?.totalCount ?? 0
  const totalPages = page?.totalPages ?? 0

  // Nach dem Speichern kann die gezeigte Seite hinter der letzten liegen (bereitgestellte Bestellungen
  // fallen aus der Liste): dann die letzte Seite zeigen.
  const shownPage = search?.page ?? 1
  const isBeyondLastPage = page !== undefined && !isLoading && rows.length === 0 && totalPages > 0 && shownPage > totalPages
  useEffect(() => {
    if (isBeyondLastPage) {
      setListState((current) => (current.kind === 'search' ? { kind: 'search', search: { ...current.search, page: totalPages } } : current))
    }
  }, [isBeyondLastPage, totalPages])

  // Spalte «Kunde»: Name des Debitors, ein gebündelter Aufruf je Seite.
  const customerIds = useMemo(() => distinctIds(rows.map((row) => row.customerId)), [rows])
  const customerQuery = useQuery({
    queryKey: customerOptionsByIdsQueryKey(customerIds),
    queryFn: () => customerApi.optionsByIds(customerIds),
    enabled: customerIds.length > 0,
    staleTime: 5 * 60_000,
  })
  const customerNames = useMemo(() => new Map((customerQuery.data ?? []).map((customer) => [customer.id, customer.name])), [customerQuery.data])

  // Spalte «Standort»: die Standorte des Bereichs der Liste; ein anderer, schon gesetzter Standort bleibt mit seinem Namen stehen.
  const listDepartmentId = search?.departmentId ?? null
  const locationOptions = useMemo(
    () => (allDepartments.find((department) => department.id === listDepartmentId)?.locations ?? []).filter((location) => !location.isDeleted),
    [allDepartments, listDepartmentId],
  )
  const locationLabels = useMemo(
    () =>
      new Map(
        allDepartments.flatMap((department) =>
          department.locations.map((location) => [location.id, location.abbreviation.trim() === '' ? location.name : `${location.name} (${location.abbreviation.trim()})`] as const),
        ),
      ),
    [allDepartments],
  )

  // ---- Änderungen ---------------------------------------------------------------------------------

  const [edits, setEdits] = useState<ReadonlyMap<string, RowEdit>>(noEdits)
  const [saved, setSaved] = useState<MaterialSlipSaveResult | null>(null)
  const [saveError, setSaveError] = useState<string | null>(null)
  const isDirty = edits.size > 0

  const setEdit = (taskId: string, edit: RowEdit | null) => {
    // L-05: Ein Speichern nimmt höchstens 500 Zeilen; mehr Änderungen nimmt die Liste erst nach dem Speichern an.
    if (edit !== null && !edits.has(taskId) && edits.size >= paperListLimits.maxSaveRows) {
      setSaveError(`Höchstens ${paperListLimits.maxSaveRows} geänderte Zeilen je Speichern; bitte zuerst speichern.`)
      return
    }
    setEdits((current) => {
      const next = new Map(current)
      if (edit === null) {
        next.delete(taskId)
      } else {
        next.set(taskId, edit)
      }
      return next
    })
  }

  /** Haken «Status»: meldet die Bestellung als bereitgestellt. Eine bereitgestellte bleibt es (L-04). */
  const setReady = (row: MaterialSlipTask, on: boolean) => {
    if (!row.isReady) {
      setEdit(row.taskId, on ? { orderId: row.orderId, markReady: true, locationId: row.locationId } : null)
    }
  }

  const setLocation = (row: MaterialSlipTask, value: string) => {
    const locationId = value === '' ? null : value
    setEdit(row.taskId, locationId === row.locationId ? null : { orderId: row.orderId, markReady: false, locationId })
  }

  const save = useMutation<MaterialSlipSaveResult, ApiError, SaveJob>({
    mutationFn: (job) =>
      paperListApi.saveMaterialSlipTasks(
        job.mode,
        job.entries.map(([taskId, edit]) => ({ taskId, markReady: edit.markReady, locationId: edit.locationId })),
      ),
    onSuccess: (result, job) => {
      setEdits(noEdits)
      setSaved(result)
      refreshAfterPaperChange(queryClient, new Set(job.entries.map(([, edit]) => edit.orderId)))
    },
  })
  const busy = save.isPending
  const mayChange = isLocationView ? canSetLocation : canMarkReady
  const canSave = isDirty && mayChange && !busy

  const onSave = () => {
    if (!canSave) {
      return
    }
    if (edits.size > paperListLimits.maxSaveRows) {
      setSaveError(`Ein Speichern umfasst höchstens ${paperListLimits.maxSaveRows} geänderte Zeilen; geändert sind ${edits.size}.`)
      return
    }
    setSaveError(null)
    setSaved(null)
    save.mutate({ mode: viewMode, entries: [...edits] })
  }

  // ---- Aktionen -----------------------------------------------------------------------------------

  const { refetch } = listQuery

  /** Verwirft die nicht gespeicherten Änderungen samt den Meldungen des letzten Speicherns. */
  const discardEdits = () => {
    setEdits(noEdits)
    setSaved(null)
    setSaveError(null)
    save.reset()
  }

  /** Zeigt, was der Plan verlangt: die Abfrage laden (dieselbe lädt neu) oder die leere Liste mit dem Hinweis. */
  const show = (plan: Exclude<MaterialSlipListPlan, { kind: 'reject' }>) => {
    if (plan.kind === 'wait') {
      setListState({ kind: 'none' })
    } else if (search !== null && sameMaterialSlipSearch(search, plan.search)) {
      void refetch()
    } else {
      setListState({ kind: 'search', search: plan.search })
    }
  }

  /** «Aktualisieren»: bestätigt die Filterzeile und lädt die erste Seite. */
  const onRefresh = () => {
    if (!canView || busy) {
      return
    }
    // Zuerst die Filterzeile prüfen: Ist sie ungültig, wird nichts geladen – die gezeigte Liste und
    // ihre Änderungen bleiben stehen, ohne Rückfrage.
    const plan = planMaterialSlipList({ departmentId, from, to }, mode, 'refresh')
    setFilterError(plan.kind === 'reject' ? plan.message : null)
    if (plan.kind === 'reject') {
      return
    }
    if (isDirty && !window.confirm(discardQuestion)) {
      return
    }
    discardEdits()
    show(plan)
  }

  const onSubmit = (event: FormEvent) => {
    event.preventDefault()
    onRefresh()
  }

  const onViewChange = (value: ViewKey) => {
    const nextMode = materialSlipModes[value]
    if (busy || nextMode === mode) {
      return
    }
    // Die Änderungen gehören zur bisherigen Ansicht; der Wechsel verwirft sie in jedem Fall.
    if (isDirty && !window.confirm(discardQuestion)) {
      return
    }
    discardEdits()
    setModeChoice(nextMode)
    // Der Wechsel ist keine Fehlbedienung: Passt die Filterzeile nicht zur neuen Ansicht (Standort ohne
    // Bereich), bleibt die Liste leer mit dem Hinweis; den Fehler meldet erst «Aktualisieren».
    setFilterError(null)
    const plan = planMaterialSlipList({ departmentId, from, to }, nextMode, 'view')
    show(plan.kind === 'reject' ? { kind: 'wait' } : plan)
  }

  /** Blättert; die Änderungen der übrigen Seiten bleiben stehen und werden mitgespeichert. */
  const goTo = (target: number) => {
    if (search !== null) {
      setListState({ kind: 'search', search: { ...search, page: target } })
    }
  }

  // Ctrl+S speichert wie im Original – nur in der sichtbaren Maske, nicht in ausgeblendeten Registerkarten.
  const onSaveShortcut = useEffectEvent(onSave)
  useEffect(() => {
    if (!active) {
      return undefined
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
        event.preventDefault()
        onSaveShortcut()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active])

  // Dem Rahmen melden, ob es nicht gespeicherte Änderungen gibt: Er fragt damit vor dem
  // Schliessen der Registerkarte und vor dem Abmelden nach.
  useEffect(() => {
    onDirtyChange?.(isDirty)
  }, [isDirty, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])

  // Im Browser übernimmt die Rückfrage beim Verlassen oder Schliessen der Seite.
  useEffect(() => {
    if (!isDirty) {
      return undefined
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [isDirty])

  // ---- Ausgabe ------------------------------------------------------------------------------------

  const isReadOnly = canView && (!canEdit || (capabilitiesSettled && !canMarkReady && !canSetLocation))
  const savedTone = saved !== null && saved.warnings.length > 0 ? 'warning' : 'success'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Materialschein bearbeiten</ScreenTitle>
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={!canView || isLoading || busy}>
          {isLoading ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {canEdit && (
          <>
            <ToolbarSeparator />
            <ToolbarButton icon="save" primary onClick={onSave} disabled={!canSave} title="Speichern (Ctrl+S)">
              {busy ? 'Speichert …' : 'Speichern'}
            </ToolbarButton>
          </>
        )}
        {isDirty ? <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus> : isReadOnly && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
      </Toolbar>

      <Bar as="form" onSubmit={onSubmit} noValidate>
        <div className="flex min-w-0 flex-1 flex-wrap items-center gap-x-5 gap-y-2">
          <div className="flex min-w-0 items-center gap-2">
            <Label htmlFor={`${uid}-department`}>Dispositionsbereich</Label>
            <Select id={`${uid}-department`} className="w-72 max-w-full" disabled={!canView} value={departmentId} onChange={(event) => setDepartmentId(event.target.value)}>
              <option value="">(alle)</option>
              {departments.map((department) => (
                <option key={department.id} value={department.id}>
                  {department.name}
                </option>
              ))}
            </Select>
          </div>
          <div className="flex shrink-0 items-center gap-2">
            <Label htmlFor={`${uid}-from`}>Datum (Von)</Label>
            <TextInput id={`${uid}-from`} type="date" className="w-40" aria-required="true" disabled={!canView} value={from} onChange={(event) => setFrom(event.target.value)} />
          </div>
          <div className="flex shrink-0 items-center gap-2">
            <Label htmlFor={`${uid}-to`}>bis</Label>
            <TextInput
              id={`${uid}-to`}
              type="date"
              className="w-40"
              title={`Leer: derselbe Tag wie «Datum (Von)»; höchstens ${paperListLimits.maxRangeDays} Tage`}
              min={from}
              disabled={!canView}
              value={to}
              onChange={(event) => setTo(event.target.value)}
            />
          </div>
          {hasBothViews && (
            <div className="flex shrink-0 items-center gap-2">
              <Label id={`${uid}-view`}>Ansicht</Label>
              <SegmentedControl
                aria-labelledby={`${uid}-view`}
                value={mode === materialSlipModes.location ? 'location' : 'ready'}
                onChange={onViewChange}
                disabled={busy}
                items={viewItems}
              />
            </div>
          )}
        </div>
        <button type="submit" hidden disabled={!canView} />
      </Bar>

      {!canView && (
        <Banner tone="neutral" role="status">
          <p className="font-medium">Für die Maske «Materialschein bearbeiten» fehlt das Leserecht.</p>
        </Banner>
      )}
      {capabilitiesMissing && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => void capabilitiesQuery.refetch()}>Erneut laden</BannerAction>}>
          <p className="font-medium">Die Rechte der Ansichten konnten nicht gelesen werden; die Liste ist nur lesbar: {capabilitiesQuery.error?.message}</p>
        </Banner>
      )}
      {filterError !== null && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={() => setFilterError(null)}>Schliessen</BannerAction>}>
          <p className="font-medium">{filterError}</p>
        </Banner>
      )}
      {loadError !== null && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={() => void refetch()}>Erneut laden</BannerAction>}>
          <p className="font-medium">{loadError.message}</p>
        </Banner>
      )}
      {customerQuery.isError && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => void customerQuery.refetch()}>Erneut laden</BannerAction>}>
          <p className="font-medium">Die Namen der Spalte «Kunde» konnten nicht geladen werden.</p>
        </Banner>
      )}
      {saveError !== null && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={() => setSaveError(null)}>Schliessen</BannerAction>}>
          <p className="font-medium">{saveError}</p>
        </Banner>
      )}
      {save.error && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={() => save.reset()}>Schliessen</BannerAction>}>
          <p className="font-medium">{save.error.message}</p>
          {save.error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {save.error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
        </Banner>
      )}
      {saved !== null && (
        <Banner tone={savedTone} role="status" action={<BannerAction onClick={() => setSaved(null)}>Schliessen</BannerAction>}>
          <p className="font-medium">
            {saved.changed === 1 ? '1 Bestellung gespeichert' : `${saved.changed} Bestellungen gespeichert`}
            {saved.unchanged > 0 ? `, ${saved.unchanged} unverändert` : ''}.
          </p>
          {saved.warnings.length > 0 && (
            <ul className="mt-1 max-h-32 list-inside list-disc overflow-auto text-xs">
              {saved.warnings.map((warning, index) => (
                <li key={`${index}-${warning}`}>{warning}</li>
              ))}
            </ul>
          )}
        </Banner>
      )}

      <ScrollArea>
        <Table dense singleLine className="min-w-[56rem]">
          <TableHead>
            <tr>
              <Th className="w-24">Auftr.-Nr.</Th>
              <Th className="w-32">Arbeitsschrittnr.</Th>
              <Th>Beschreibung</Th>
              <Th>Kunde</Th>
              <Th className="w-24">Datum (Von)</Th>
              <Th className="w-14">Zeit</Th>
              {isLocationView ? <Th className="w-52">Standort</Th> : <Th className="w-16">Status</Th>}
            </tr>
          </TableHead>
          <tbody>
            {rows.map((row) => {
              const edit = edits.get(row.taskId)
              const paperNumber = `${formatOrderNumber(row.orderNumber)}-M${row.taskNumber}`
              const locationId = edit !== undefined ? edit.locationId : row.locationId
              // Ein gesetzter Standort ausserhalb der Auswahl (gelöscht oder aus einem anderen Bereich) bleibt wählbar stehen.
              const foreignLocationId = locationId !== null && !locationOptions.some((location) => location.id === locationId) ? locationId : null
              return (
                <Tr key={row.taskId} tone={edit !== undefined ? 'changed' : undefined}>
                  <Td className="tabular-nums">{formatOrderNumber(row.orderNumber)}</Td>
                  <Td className="tabular-nums">{row.taskNumber}</Td>
                  <Td>{row.taskName}</Td>
                  <Td>{row.customerId === null ? '' : (customerNames.get(row.customerId) ?? '')}</Td>
                  <Td className="tabular-nums">{formatDate(row.dateFrom)}</Td>
                  <Td className="tabular-nums">{formatPaperTime(row.depotTimeFrom)}</Td>
                  {isLocationView ? (
                    <Td>
                      <Select
                        aria-label={`Standort der Bestellung ${paperNumber}`}
                        disabled={!canSetLocation || busy || isPreviousPage}
                        value={locationId ?? ''}
                        onChange={(event) => setLocation(row, event.target.value)}
                      >
                        <option value="">(kein Standort)</option>
                        {foreignLocationId !== null && <option value={foreignLocationId}>{locationLabels.get(foreignLocationId) ?? '(unbekannter Standort)'}</option>}
                        {locationOptions.map((location) => (
                          <option key={location.id} value={location.id}>
                            {locationLabels.get(location.id) ?? location.name}
                          </option>
                        ))}
                      </Select>
                    </Td>
                  ) : (
                    <Td>
                      <Checkbox
                        aria-label={`Bestellung ${paperNumber} als bereitgestellt melden`}
                        title={row.isReady ? 'Material ist bereitgestellt' : 'Material bereitgestellt (Status 20)'}
                        checked={row.isReady || edit?.markReady === true}
                        disabled={!canMarkReady || busy || isPreviousPage || row.isReady}
                        onChange={(on) => setReady(row, on)}
                      />
                    </Td>
                  )}
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {canView && isLoading && rows.length === 0 && (
          <ListMessage loading dense>
            Lädt …
          </ListMessage>
        )}
        {canView && !isLoading && loadError === null && page !== undefined && rows.length === 0 && (
          <ListMessage dense>{isLocationView ? 'Für diese Auswahl gibt es keine Bestellung mit Material.' : 'Für diese Auswahl gibt es keine eigene Bestellung im Status 15 mit Material.'}</ListMessage>
        )}
        {canView && search === null && capabilitiesSettled && filterError === null && (
          <ListMessage dense>
            {mode === materialSlipModes.location && departmentId === ''
              ? 'Bitte einen Dispositionsbereich wählen und «Aktualisieren» drücken.'
              : 'Bitte die Auswahl prüfen und «Aktualisieren» drücken.'}
          </ListMessage>
        )}
      </ScrollArea>

      {page !== undefined && totalCount > 0 && (
        <Bar position="bottom" className="justify-between">
          <span className="text-xs tabular-nums text-ink-muted">
            {totalCount === 1 ? '1 Bestellung' : `${totalCount} Bestellungen`}
            {isDirty ? ` · ${edits.size} geändert` : ''}
          </span>
          {totalPages > 1 && (
            <Pager page={shownPage} totalPages={totalPages} busy={isLoading || busy} onPrevious={() => goTo(Math.max(1, shownPage - 1))} onNext={() => goTo(Math.min(totalPages, shownPage + 1))} />
          )}
        </Bar>
      )}
    </Screen>
  )
}
