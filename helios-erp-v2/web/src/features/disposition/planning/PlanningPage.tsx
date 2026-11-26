import { useQuery } from '@tanstack/react-query'
import { type FormEvent, useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Bar,
  Button,
  Checkbox,
  Label,
  ListMessage,
  MainPane,
  Screen,
  ScreenTitle,
  SegmentedControl,
  Select,
  Split,
  TabBar,
  TabButton,
  TextInput,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  ToolbarStatus,
} from '../../../components/ui'
import type { ApiError } from '../../../lib/api'
import { todayIso } from '../../../lib/format'
import { useAuth } from '../../auth/authContext'
import { departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import { planningApi, planningMaxRangeDays, planningOrderStatusGroup, planningPermissions, type PlanningQuery, planningQueryKey } from '../api/planningApi'
import { SchedulingPrintDialog } from '../print'
import { diffDays, isIsoDate } from '../timeline'
import { PlanningLegend } from './PlanningLegend'
import { DeductionList, UntimedTaskList } from './PlanningLists'
import {
  daysOfRange,
  loadPlanningSettings,
  planningScale,
  type PlanningSettings,
  type PlanningUnit,
  planningUnits,
  storePlanningSettings,
  toPlanningUnit,
} from './planningModel'
import { PlanningOverview } from './PlanningOverview'
import { PlanningTimeline } from './PlanningTimeline'

// Maske «Planung» (Original: Context «Planning», Fenster «Planung»; Entwurf Disposition 2.4, 5.8).
// Reine Leseansicht über mehrere Tage. Anordnung wie im Original: Leiste mit «Ansicht», Datum von – bis,
// Bereich, Auftragsstatus und «Aktualisieren»; links die Legende; Reiter «Allgemein» (oben
// «Überlappender Auftrag» und «Ausfälle/Temporär», Mitte «Auftrag», unten «Ressource») und «weitere
// Angaben» («Ressourcen-Übersicht»). Doppelklick auf einen Zeilenkopf öffnet den Auftrag; «Drucken»
// (Ctrl+P) öffnet den Listendialog mit der vorgewählten Auftragsliste.

type PlanningTab = 'general' | 'further'

const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', 'active'] as const
const statusLookupOptions = { order: 'Number' } as const

const unitItems = planningUnits.map((entry) => ({ value: String(entry.value), label: entry.label }))

/** Prüft Zeitraum und Bereich der Leiste; liefert die Meldung oder `null`. */
function validateFilter(from: string, to: string, departmentId: string): string | null {
  if (!isIsoDate(from) || !isIsoDate(to)) {
    return 'Bitte Datum von und bis angeben.'
  }
  const span = diffDays(from, to)
  if (span < 0) {
    return 'Das Datum «bis» liegt vor dem Datum «von».'
  }
  if (span > planningMaxRangeDays) {
    return `Der Zeitraum umfasst höchstens ${planningMaxRangeDays} Tage.`
  }
  return departmentId === '' ? 'Bitte einen Bereich wählen.' : null
}

export function PlanningPage({ active, openScreen }: ScreenProps) {
  const { session, hasPermission } = useAuth()
  const canView = hasPermission(planningPermissions.view)
  const userName = session?.userName ?? ''
  const ownDepartmentId = session?.department?.id ?? ''
  const today = todayIso()

  // ---- Leiste: Zeitraum, Bereich, Auftragsstatus ------------------------------------------------

  const [from, setFrom] = useState(today)
  const [to, setTo] = useState(today)
  const [departmentId, setDepartmentId] = useState(ownDepartmentId)
  const [orderStatus, setOrderStatus] = useState('')
  const [filterError, setFilterError] = useState<string | null>(null)
  // Geladen wird, was zuletzt mit «Aktualisieren» bestätigt wurde. Wer einen Bereich hat, sieht beim
  // Öffnen gleich den heutigen Tag seines Bereichs (wie die Tafel); das Original bleibt leer bis zum Knopfdruck.
  const [applied, setApplied] = useState<PlanningQuery | null>(() =>
    ownDepartmentId === '' ? null : { from: today, to: today, departmentId: ownDepartmentId, orderStatus: null },
  )

  // ---- Ansicht ------------------------------------------------------------------------------------

  const [tab, setTab] = useState<PlanningTab>('general')
  const [viewOpen, setViewOpen] = useState(false)
  const [settings, setSettings] = useState<PlanningSettings>(() => loadPlanningSettings(userName))
  // Ohne eigene Wahl gilt das Startraster des Servers (nach Anzahl Tage, R-35).
  const [chosenUnit, setChosenUnit] = useState<PlanningUnit | null>(null)

  const setSetting = (key: keyof PlanningSettings, value: boolean) => {
    setSettings((current) => {
      const next = { ...current, [key]: value }
      storePlanningSettings(userName, next)
      return next
    })
  }

  // ---- Daten ------------------------------------------------------------------------------------

  const departmentQuery = useQuery({ queryKey: departmentOptionsQueryKey, queryFn: () => departmentsApi.options(), staleTime: 300_000 })
  const statusQuery = useQuery({
    queryKey: typeLookupQueryKey(planningOrderStatusGroup, statusLookupOptions),
    queryFn: () => typesApi.lookup(planningOrderStatusGroup, statusLookupOptions),
    staleTime: 300_000,
  })
  const planningQuery = useQuery({
    queryKey: applied === null ? (['disposition', 'planning', 'none'] as const) : planningQueryKey(applied),
    queryFn: () => (applied === null ? Promise.reject(new Error('Kein Zeitraum gewählt.')) : planningApi.get(applied)),
    enabled: applied !== null && canView,
    refetchOnWindowFocus: false,
    retry: false,
  })
  const planning = planningQuery.data
  const loadError = planningQuery.error as ApiError | null

  const days = useMemo(() => (applied === null ? [] : daysOfRange(applied.from, applied.to)), [applied])
  const unit = chosenUnit ?? toPlanningUnit(planning?.startUnitMinutes ?? 180)
  const scale = useMemo(() => planningScale(unit), [unit])

  const functionNames = useMemo(() => new Map((planning?.functions ?? []).map((row) => [row.functionId, row.name])), [planning])
  const functionName = useCallback((id: string | null) => (id === null ? '' : (functionNames.get(id) ?? '')), [functionNames])

  // ---- Aktionen -----------------------------------------------------------------------------------

  const { refetch } = planningQuery
  const onRefresh = useCallback(() => {
    const problem = validateFilter(from, to, departmentId)
    setFilterError(problem)
    if (problem !== null) {
      return
    }
    const status = orderStatus === '' ? null : Number(orderStatus)
    const next: PlanningQuery = { from, to, departmentId, orderStatus: status }
    // «Aktualisieren» stellt das Startraster wieder her (wie im Original).
    setChosenUnit(null)
    if (applied !== null && applied.from === next.from && applied.to === next.to && applied.departmentId === next.departmentId && applied.orderStatus === next.orderStatus) {
      void refetch()
    } else {
      setApplied(next)
    }
  }, [from, to, departmentId, orderStatus, applied, refetch])

  const onSubmit = (event: FormEvent) => {
    event.preventDefault()
    onRefresh()
  }

  const onFromChange = (value: string) => {
    setFrom(value)
    // Das Ende folgt, wenn es sonst vor dem Beginn läge.
    if (isIsoDate(value) && isIsoDate(to) && to < value) {
      setTo(value)
    }
  }

  const [openError, setOpenError] = useState<string | null>(null)
  const onOpenOrder = useCallback(
    (orderId: string) => {
      const result = openScreen?.('Order', { recordId: orderId })
      setOpenError(
        result === 'opened'
          ? null
          : result === 'denied'
            ? 'Der Auftrag lässt sich nicht öffnen: Für die Maske «Auftrag» fehlt das Recht.'
            : 'Der Auftrag lässt sich nicht öffnen: Die Maske «Auftrag» steht nicht zur Verfügung.',
      )
    },
    [openScreen],
  )

  // «Drucken» (Ctrl+P): die Auftragsliste des Bereichs ab dem Datum «von» (Original: Report «Auftragsliste Alle»).
  const [printing, setPrinting] = useState(false)
  const canPrint = canView && departmentId !== '' && isIsoDate(from)
  useEffect(() => {
    if (!active) {
      return undefined
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && !event.altKey && event.key.toLowerCase() === 'p') {
        event.preventDefault()
        if (canPrint) {
          setPrinting(true)
        }
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active, canPrint])

  // ---- Ausgabe ----------------------------------------------------------------------------------

  const departments = (departmentQuery.data ?? []).filter((department) => !department.isDeleted || department.id === departmentId)
  const statuses = (statusQuery.data ?? []).filter((status) => !status.isDeleted)
  const isLoading = planningQuery.isFetching
  const showLists = settings.untimed || settings.deductions

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Planung</ScreenTitle>
        <ToolbarButton icon="print" onClick={() => setPrinting(true)} disabled={!canPrint} title="Drucken (Ctrl+P)">
          Drucken
        </ToolbarButton>
        {planning !== undefined && !isLoading && (
          <ToolbarStatus>
            {planning.tasks.length} {planning.tasks.length === 1 ? 'Etappe' : 'Etappen'} mit Zeit, {planning.untimedTasks.length} ohne Zeit
          </ToolbarStatus>
        )}
      </Toolbar>

      <Bar as="form" className="flex-wrap" onSubmit={onSubmit} noValidate>
        <Button
          icon={viewOpen ? 'chevronUp' : 'chevronDown'}
          aria-expanded={viewOpen}
          aria-controls="planning-view-options"
          onClick={() => setViewOpen((open) => !open)}
        >
          Ansicht
        </Button>
        <ToolbarSeparator />
        <div className="flex shrink-0 items-center gap-2">
          <Label htmlFor="planning-from">Datum</Label>
          <TextInput id="planning-from" type="date" className="w-32" aria-label="Datum von" value={from} onChange={(event) => onFromChange(event.target.value)} />
          <span aria-hidden="true" className="text-ink-muted">
            –
          </span>
          <TextInput id="planning-to" type="date" className="w-32" aria-label="Datum bis" min={from} value={to} onChange={(event) => setTo(event.target.value)} />
        </div>
        <ToolbarSeparator />
        <div className="flex shrink-0 items-center gap-2">
          <Label htmlFor="planning-department">Bereich</Label>
          <Select id="planning-department" className="w-48" value={departmentId} onChange={(event) => setDepartmentId(event.target.value)}>
            <option value="">(Bereich wählen)</option>
            {departments.map((department) => (
              <option key={department.id} value={department.id}>
                {department.name}
              </option>
            ))}
          </Select>
        </div>
        <ToolbarSeparator />
        <div className="flex shrink-0 items-center gap-2">
          <Label htmlFor="planning-status">Auftragsstatus</Label>
          <Select id="planning-status" className="w-52" value={orderStatus} onChange={(event) => setOrderStatus(event.target.value)}>
            <option value="">(alle: 15 bis 50)</option>
            {statuses.map((status) => (
              <option key={status.id} value={status.number}>
                {status.number} {status.name}
              </option>
            ))}
          </Select>
        </div>
        <ToolbarSeparator />
        <Button type="submit" variant="primary" icon="refresh" disabled={isLoading || !canView}>
          {isLoading ? 'Lädt …' : 'Aktualisieren'}
        </Button>
      </Bar>

      {viewOpen && (
        <Bar id="planning-view-options" className="flex-wrap" role="group" aria-label="Ansicht">
          <Checkbox checked={settings.legend} onChange={(checked) => setSetting('legend', checked)}>
            Legende
          </Checkbox>
          <Checkbox checked={settings.untimed} onChange={(checked) => setSetting('untimed', checked)}>
            Überlappender Auftrag
          </Checkbox>
          <Checkbox checked={settings.deductions} onChange={(checked) => setSetting('deductions', checked)}>
            Ausfälle/Temporär
          </Checkbox>
          <Checkbox checked={settings.resourceTimeStrip} onChange={(checked) => setSetting('resourceTimeStrip', checked)}>
            Ressource Zeitanzeige
          </Checkbox>
          <ToolbarSeparator />
          <SegmentedControl
            aria-label="Raster der Zeitachse"
            size="sm"
            value={String(unit)}
            onChange={(value) => setChosenUnit(toPlanningUnit(Number(value)))}
            items={unitItems}
          />
        </Bar>
      )}

      {!canView && (
        <Banner tone="neutral" role="status">
          <p className="font-medium">Für die Maske «Planung» fehlt das Leserecht.</p>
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
      {openError !== null && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => setOpenError(null)}>Schliessen</BannerAction>}>
          <p className="font-medium">{openError}</p>
        </Banner>
      )}

      <Split>
        {settings.legend && <PlanningLegend />}
        <MainPane>
          <TabBar>
            <TabButton current={tab} tab="general" onSelect={setTab}>
              Allgemein
            </TabButton>
            <TabButton current={tab} tab="further" onSelect={setTab}>
              weitere Angaben
            </TabButton>
          </TabBar>

          {planning === undefined ? (
            <div className="min-h-0 flex-1 bg-surface">
              {isLoading ? (
                <ListMessage loading>Lädt …</ListMessage>
              ) : (
                loadError === null && canView && <ListMessage>Zeitraum und Bereich wählen und «Aktualisieren» drücken.</ListMessage>
              )}
            </div>
          ) : tab === 'general' ? (
            <div className="flex min-h-0 flex-1 flex-col">
              {showLists && (
                <div className="flex h-40 shrink-0 border-b border-line-strong">
                  {settings.untimed && <UntimedTaskList tasks={planning.untimedTasks} functionName={functionName} onOpenOrder={onOpenOrder} />}
                  {settings.deductions && <DeductionList deductions={planning.deductions} functionName={functionName} beside={settings.untimed} />}
                </div>
              )}
              <PlanningTimeline
                days={days}
                scale={scale}
                tasks={planning.tasks}
                functions={planning.functions}
                functionName={functionName}
                showResourceTimeStrip={settings.resourceTimeStrip}
                today={today}
                onOpenOrder={onOpenOrder}
              />
            </div>
          ) : (
            <PlanningOverview days={planning.dayParts} functions={planning.functions} />
          )}
        </MainPane>
      </Split>

      {printing && <SchedulingPrintDialog date={from} departmentId={departmentId} preset={3} onClose={() => setPrinting(false)} />}
    </Screen>
  )
}
