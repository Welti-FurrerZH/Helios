import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Badge, Banner, Button, FieldHint, Panel, Screen, ScreenTitle, TabBar, TabButton, Toolbar, ToolbarButton, ToolbarStatus } from '../../components/ui'
import { useAuth } from '../auth/authContext'
import { IntroductionTab } from './TabletIntroduction'
import { FilesTab, ReturnsTab, type RunRef, RunEventsDialog, RunsTab } from './TabletLists'
import { tabletApi, tabletFileKinds, tabletPermissions, tabletQueryPrefix, type TabletSettings, tabletSettingsQueryKey, toApiError } from './tabletApi'

// Maske «Export Stammdaten für Tablet» (Menüschlüssel `ExportMaster`; Original: ExportMaster.resolved.xml,
// `xsExportMasterManager`; Entwurf docs/geschaeft/xor-schnittstelle-entwurf.md 2.8, 5.6, 8.4).
//
// Aufbau wie im Original: oben die Zeilen «Mitarbeiter», «Fahrzeug» und «Artikel» je mit dem Knopf «…»,
// der die ganze Liste an das Tablet schreibt. «Gebäude» entfällt (Liste immer leer, in XOR ohne Wirkung;
// Entwurf 9.1), ebenso «Abbrechen» (die Registerkarte schliesst die Maske). Neu (Entwurf 9.2): eine
// Ergebnismeldung je Knopf, rechts daneben der Betrieb (Schalter, Zeiten, Ordner) und darunter das
// Protokoll mit den Reitern «Läufe», «Hindateien», «Rückmeldungen» und – nur für die Einführung –
// «Einführung». Der Reiter «Zurückziehen» des Entwurfs entfällt: Abgesagte Etappen nimmt man wie heute
// in XOR vom Tablet (Reg. C-074).

type TabletTab = 'runs' | 'files' | 'returns' | 'introduction'

const masterDataRows: readonly { fileKind: number; label: string; what: string }[] = [
  { fileKind: tabletFileKinds.users, label: 'Mitarbeiter', what: 'Mitarbeiterliste' },
  { fileKind: tabletFileKinds.vehicles, label: 'Fahrzeug', what: 'Fahrzeugliste' },
  { fileKind: tabletFileKinds.items, label: 'Artikel', what: 'Artikelliste' },
]

const onOff = (value: boolean) => (value ? 'ein' : 'aus')

function OperationSummary({ settings }: { settings: TabletSettings }) {
  return (
    <dl className="grid min-w-0 grid-cols-[auto_1fr] items-baseline gap-x-3 gap-y-1 text-xs">
      <dt className="text-ink-muted">Schnittstelle</dt>
      <dd className="flex flex-wrap items-center gap-1.5 text-ink">
        <Badge tone={settings.enabled ? 'success' : 'neutral'}>{settings.enabled ? 'eingeschaltet' : 'ausgeschaltet'}</Badge>
        {settings.dryRun && (
          <Badge tone="warning" title="Hindateien gehen in den Probeordner, Rückdateien werden nicht verbucht.">
            Probelauf
          </Badge>
        )}
        <span>
          Hindateien {onOff(settings.outboundEnabled)} · Rückdateien {onOff(settings.inboundEnabled)}
        </span>
      </dd>
      <dt className="text-ink-muted">Abendlauf</dt>
      <dd className="tabular-nums text-ink">
        {settings.nightlyTime} Uhr: Listen, dann nach {settings.masterDataLeadMinutes} Min. alle markierten Bestellungen; tagsüber nur «Transfer manuell»
      </dd>
      <dt className="text-ink-muted">Abholen</dt>
      <dd className="tabular-nums text-ink">
        Rückdateien alle {settings.inboundIntervalSeconds} s; eine Hindatei hängt nach {settings.stuckAfterMinutes} Min.
      </dd>
      <dt className="text-ink-muted">Ordner</dt>
      <dd className="flex min-w-0 flex-wrap gap-1">
        {settings.folders
          .filter((folder) => folder.configured)
          .map((folder) => (
            <Badge
              key={folder.folder}
              tone={folder.reachable === null ? 'neutral' : folder.reachable ? 'success' : 'danger'}
              title={folder.reachable === null ? 'nicht geprüft (Schnittstelle aus)' : folder.reachable ? 'erreichbar' : 'nicht erreichbar'}
            >
              {folder.label}
              {folder.reachable === false ? ' ✕' : ''}
            </Badge>
          ))}
        {settings.folders.every((folder) => !folder.configured) && <span className="text-ink-subtle">keine eingestellt</span>}
      </dd>
    </dl>
  )
}

/** Die Maske nimmt keine Anfragen an und hat keine ungespeicherten Eingaben; sie braucht keine `ScreenProps`. */
export function TabletExportScreen() {
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  const canView = hasPermission(tabletPermissions.view)
  const canSend = hasPermission(tabletPermissions.send)
  const canAdmin = hasPermission(tabletPermissions.admin)
  const [tab, setTab] = useState<TabletTab>('runs')
  const [openRun, setOpenRun] = useState<RunRef | null>(null)
  const [results, setResults] = useState<Record<number, { ok: boolean; text: string }>>({})

  const settingsQuery = useQuery({ queryKey: tabletSettingsQueryKey, queryFn: tabletApi.settings, enabled: canView, staleTime: 60_000, retry: false })
  const settings = settingsQuery.data
  const outboundOff = settings !== undefined && !settings.outboundActive

  const send = useMutation({
    mutationFn: async (fileKind: number) => {
      const runId = await tabletApi.sendMasterData(fileKind)
      // Die Liste ist geschrieben, wenn der Befehl zurückkommt: Die Zusammenfassung des Laufs ist die Meldung.
      const run = runId === '' ? null : await tabletApi.run(runId).catch(() => null)
      return { runId, run }
    },
    onSuccess: ({ runId, run }, fileKind) => {
      const text =
        run === null
          ? `Gesendet${settings?.dryRun === true ? ' (Probelauf)' : ''}.`
          : `Lauf ${run.runNumber}: ${run.stateLabel}${run.remarks !== '' ? ` – ${run.remarks}` : ''}${settings?.dryRun === true ? ' (Probelauf)' : ''}`
      setResults((current) => ({ ...current, [fileKind]: { ok: run === null || run.state <= 2, text } }))
      if (runId !== '') {
        setTab((current) => (current === 'introduction' ? current : 'runs'))
      }
    },
    onError: (failure, fileKind) => setResults((current) => ({ ...current, [fileKind]: { ok: false, text: toApiError(failure).message } })),
    onSettled: () => void queryClient.invalidateQueries({ queryKey: tabletQueryPrefix }),
  })

  const refreshing = settingsQuery.isFetching
  const shownTab: TabletTab = tab === 'introduction' && !canAdmin ? 'runs' : tab

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Export Stammdaten für Tablet</ScreenTitle>
        <ToolbarButton icon="refresh" disabled={!canView || refreshing} onClick={() => void queryClient.invalidateQueries({ queryKey: tabletQueryPrefix })}>
          {refreshing ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canSend && canView && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {canSend && settings?.dryRun === true && settings.enabled && <ToolbarStatus tone="warning">Probelauf: nichts geht an XOR</ToolbarStatus>}
      </Toolbar>

      {!canView && (
        <Banner tone="neutral" role="status">
          <p className="font-medium">Für diese Maske fehlt das Recht «ansehen».</p>
        </Banner>
      )}
      {settingsQuery.isError && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{toApiError(settingsQuery.error).message}</p>
        </Banner>
      )}

      {canView && (
        <>
          <Panel className="flex flex-wrap items-start gap-x-10 gap-y-3">
            <section aria-label="Stammdaten senden" className="w-[30rem] max-w-full shrink-0">
              <div className="grid grid-cols-[7rem_auto_minmax(0,1fr)] items-center gap-x-3 gap-y-1.5 border-t border-line pt-1.5">
                {masterDataRows.map((row) => {
                  const result = results[row.fileKind]
                  const pending = send.isPending && send.variables === row.fileKind
                  return (
                    <div key={row.fileKind} className="contents">
                      <span className="text-sm text-ink">{row.label}</span>
                      <Button
                        size="sm"
                        aria-label={`${row.what} senden`}
                        title={!canSend ? 'Dafür fehlt das Recht.' : outboundOff ? 'Die Schnittstelle zum Tablet ist ausgeschaltet.' : `${row.what} jetzt an das Tablet schreiben`}
                        disabled={!canSend || outboundOff || send.isPending}
                        onClick={() => send.mutate(row.fileKind)}
                      >
                        {pending ? 'Sendet …' : '…'}
                      </Button>
                      {result === undefined ? (
                        <span />
                      ) : result.ok ? (
                        <span role="status" className="truncate text-xs font-medium text-ink">
                          {result.text}
                        </span>
                      ) : (
                        <FieldHint tone="error" role="alert" className="mt-0 truncate">
                          {result.text}
                        </FieldHint>
                      )}
                    </div>
                  )
                })}
              </div>
            </section>
            <section aria-label="Betrieb" className="min-w-[24rem] flex-1">
              {settings !== undefined ? <OperationSummary settings={settings} /> : <p className="text-xs text-ink-subtle">{settingsQuery.isLoading ? 'Lädt …' : ''}</p>}
            </section>
          </Panel>

          <TabBar>
            <TabButton tab="runs" current={shownTab} onSelect={setTab}>
              Läufe
            </TabButton>
            <TabButton tab="files" current={shownTab} onSelect={setTab}>
              Hindateien
            </TabButton>
            <TabButton tab="returns" current={shownTab} onSelect={setTab}>
              Rückmeldungen
            </TabButton>
            {canAdmin && (
              <TabButton tab="introduction" current={shownTab} onSelect={setTab}>
                Einführung
              </TabButton>
            )}
          </TabBar>

          {shownTab === 'runs' && <RunsTab onOpenRun={setOpenRun} />}
          {shownTab === 'files' && <FilesTab canSend={canSend} onOpenRun={setOpenRun} />}
          {shownTab === 'returns' && <ReturnsTab canSend={canSend} />}
          {shownTab === 'introduction' && <IntroductionTab settings={settings} />}

          {openRun !== null && <RunEventsDialog run={openRun} canSend={canSend} onClose={() => setOpenRun(null)} />}
        </>
      )}
    </Screen>
  )
}
