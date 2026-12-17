import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../../app/screenProps'
import { useAuth } from '../../../auth/authContext'
import {
  Banner,
  Bar,
  ListMessage,
  MainPane,
  Pager,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
  SidePane,
  Split,
  Toolbar,
  ToolbarButton,
  ToolbarStatus,
} from '../../../../components/ui'
import { useLastClient } from '../shared/useLastClient'
import { ReportFilterBar, type ReportFilterForm } from './ReportFilterBar'
import { ReportList } from './ReportList'
import { ReportTable } from './ReportTable'
import { defaultForm, loadSelections, selectionsKey, storeSelections, toFilter } from './reportSelections'
import {
  reportErrorText,
  saveFile,
  wmsReportDefinitionsQueryKey,
  wmsReportPageQueryKey,
  wmsReportPageSize,
  wmsReportsApi,
  wmsReportsQueryKey,
  type WmsReportFilter,
  type WmsReportKind,
} from './wmsReportsApi'

// Maske «Lager-Auswertungen» (Menüschlüssel `WmsReports`, neu; Paket OW; Entwurf «WMS-Masken» 2.10, 2.12, 4.9, 5.9,
// 8.7). Ersetzt die 16 Excel-Mappen im Ordner XS_Lager (XLS:146-241, Register W-WM-10): links die Liste der
// Auswertungen, rechts die Filterzeile der gewählten (nur ihre Felder), «Anzeigen» und «Excel», darunter die Tabelle
// (auf dem Server geblättert, 100 Zeilen je Seite, Summenzeile, wo die Mappe eine hat) und die Hinweise der Liste.
// Die letzte Auswahl je Auswertung bleibt im Browser (5.9). Recht `warehouse.wms.reports.view` allein; die Lagerkunden
// der Auswahl kommen über die Route der Listen (`GET reports/clients`) in den Baustein `ClientFilter` (OM).

const countFormat = new Intl.NumberFormat('de-CH')

interface Applied {
  kind: WmsReportKind
  filter: WmsReportFilter
}

export function WmsReportsPage(_props: ScreenProps) {
  const { session } = useAuth()
  const queryClient = useQueryClient()
  const storageKey = selectionsKey(session?.companyId, session?.userName)
  const [lastClient, setLastClient] = useLastClient('WmsReports')
  const [selections, setSelections] = useState(() => loadSelections(storageKey))
  const [applied, setApplied] = useState<Applied | null>(null)
  const [page, setPage] = useState(1)
  const [problems, setProblems] = useState<string[]>([])

  const definitionsQuery = useQuery({ queryKey: wmsReportDefinitionsQueryKey, queryFn: wmsReportsApi.definitions, staleTime: 5 * 60_000 })
  const definitions = useMemo(() => [...(definitionsQuery.data ?? [])].sort((left, right) => left.kind - right.kind), [definitionsQuery.data])

  // Gewählt ist die zuletzt gewählte Auswertung, sonst die erste.
  const definition = definitions.find((entry) => entry.kind === selections.kind) ?? definitions[0] ?? null
  const kind = definition?.kind ?? null
  const form: ReportFilterForm | null = kind === null ? null : (selections.forms[String(kind)] ?? defaultForm(lastClient, kind))

  useEffect(() => {
    storeSelections(storageKey, selections)
  }, [storageKey, selections])

  const pageQuery = useQuery({
    queryKey: wmsReportPageQueryKey(applied?.kind ?? 0, applied?.filter ?? null, page),
    queryFn: () => (applied === null ? Promise.reject(new Error('Kein Filter.')) : wmsReportsApi.page(applied.kind, applied.filter, page)),
    enabled: applied !== null,
    placeholderData: keepPreviousData,
    staleTime: 30_000,
  })
  const shown = applied !== null && applied.kind === kind ? pageQuery.data : undefined

  const excel = useMutation({
    mutationFn: (request: Applied) => wmsReportsApi.excel(request.kind, request.filter),
    onSuccess: saveFile,
  })

  const select = (next: WmsReportKind) => {
    if (next === kind) {
      return
    }
    setSelections((current) => ({ ...current, kind: next }))
    setApplied(null)
    setPage(1)
    setProblems([])
    excel.reset()
  }

  const changeForm = (next: ReportFilterForm) => {
    if (kind === null) {
      return
    }
    setSelections((current) => ({ ...current, kind, forms: { ...current.forms, [String(kind)]: next } }))
    if (next.clientId !== null && next.clientId !== form?.clientId) {
      setLastClient(next.clientId)
    }
  }

  /** Prüft die Filterzeile; liefert den Filter oder `null` (die Gründe stehen dann über der Tabelle). */
  const checked = (): Applied | null => {
    if (definition === null || form === null) {
      return null
    }
    const { filter, problems: found } = toFilter(definition, form)
    setProblems(found)
    // Die Auswahl merken, auch wenn sie noch nicht geändert wurde (Vorgabe).
    setSelections((current) => ({ ...current, kind: definition.kind, forms: { ...current.forms, [String(definition.kind)]: form } }))
    return found.length > 0 ? null : { kind: definition.kind, filter }
  }

  const show = () => {
    const request = checked()
    if (request === null) {
      return
    }
    excel.reset()
    // «Anzeigen» liest immer neu, auch mit unverändertem Filter.
    void queryClient.invalidateQueries({ queryKey: [...wmsReportsQueryKey, 'page'] })
    setPage(1)
    setApplied(request)
  }

  const exportExcel = () => {
    const request = checked()
    if (request !== null) {
      excel.mutate(request)
    }
  }

  const totalPages = shown ? Math.max(1, Math.ceil(shown.totalCount / wmsReportPageSize)) : 1
  const firstRow = (page - 1) * wmsReportPageSize
  const filterChanged =
    applied !== null && definition !== null && form !== null && applied.kind === kind && JSON.stringify(toFilter(definition, form).filter) !== JSON.stringify(applied.filter)

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Lager-Auswertungen</ScreenTitle>
        <ToolbarButton icon="refresh" disabled={applied === null || pageQuery.isFetching} onClick={() => void pageQuery.refetch()}>
          Aktualisieren
        </ToolbarButton>
        {shown !== undefined && !filterChanged && (
          <ToolbarStatus>
            {countFormat.format(shown.totalCount)} {shown.totalCount === 1 ? 'Zeile' : 'Zeilen'}
          </ToolbarStatus>
        )}
        {filterChanged && <ToolbarStatus tone="warning">Filter geändert – «Anzeigen» lädt die Liste neu</ToolbarStatus>}
      </Toolbar>
      {definitionsQuery.error && (
        <Banner tone="error">
          <p className="font-medium">Die Auswertungen konnten nicht geladen werden: {reportErrorText(definitionsQuery.error)}</p>
        </Banner>
      )}
      <Split>
        <SidePane className="w-72">
          <ReportList definitions={definitions} selected={kind} loading={definitionsQuery.isLoading} onSelect={select} />
        </SidePane>
        <MainPane>
          {definition !== null && form !== null ? (
            <>
              <Bar className="gap-3">
                <PaneTitle className="mb-0 shrink-0">
                  {definition.code} {definition.title}
                </PaneTitle>
                <span className="min-w-0 truncate text-xs text-ink-subtle">
                  {definition.description}
                  {definition.legacyWorkbook !== '' && ` · Mappe «${definition.legacyWorkbook}»`}
                </span>
              </Bar>
              <ReportFilterBar
                key={definition.kind}
                definition={definition}
                form={form}
                onChange={changeForm}
                onShow={show}
                onExcel={exportExcel}
                busy={pageQuery.isFetching && applied !== null}
                exporting={excel.isPending}
              />
              {problems.length > 0 && (
                <Banner tone="warning">
                  {problems.map((problem) => (
                    <p key={problem}>{problem}</p>
                  ))}
                </Banner>
              )}
              {pageQuery.error && applied !== null && applied.kind === kind && (
                <Banner tone="error">
                  <p className="font-medium">{reportErrorText(pageQuery.error)}</p>
                </Banner>
              )}
              {excel.error && (
                <Banner tone="error">
                  <p className="font-medium">Excel: {reportErrorText(excel.error)}</p>
                </Banner>
              )}
              {excel.isSuccess && (
                <Banner tone="success">
                  <p>«{excel.data.fileName}» wurde erstellt.</p>
                </Banner>
              )}
              <ScrollArea>
                {shown !== undefined && <ReportTable columns={shown.columns} rows={shown.rows} totals={shown.totals} offset={firstRow} />}
                {applied === null && <ListMessage>Filter wählen und «Anzeigen» drücken.</ListMessage>}
                {applied !== null && pageQuery.isLoading && <ListMessage loading>Lädt …</ListMessage>}
                {shown !== undefined && shown.rows.length === 0 && <ListMessage>Keine Zeilen für diesen Filter.</ListMessage>}
              </ScrollArea>
              {shown !== undefined && shown.notes.length > 0 && (
                <div className="shrink-0 border-t border-line px-4 py-2 text-xs text-ink-muted" role="note">
                  {shown.notes.map((note) => (
                    <p key={note}>{note}</p>
                  ))}
                </div>
              )}
              {shown !== undefined && shown.totalCount > 0 && (
                <Bar position="bottom" className="justify-between text-xs text-ink-muted">
                  <span className="tabular-nums">
                    Zeilen {countFormat.format(firstRow + 1)}–{countFormat.format(Math.min(firstRow + shown.rows.length, shown.totalCount))} von{' '}
                    {countFormat.format(shown.totalCount)}
                  </span>
                  <Pager
                    page={page}
                    totalPages={totalPages}
                    busy={pageQuery.isFetching}
                    onPrevious={() => setPage((current) => Math.max(1, current - 1))}
                    onNext={() => setPage((current) => Math.min(totalPages, current + 1))}
                  />
                </Bar>
              )}
            </>
          ) : (
            !definitionsQuery.isLoading && <ListMessage>Keine Auswertung gewählt.</ListMessage>
          )}
        </MainPane>
      </Split>
    </Screen>
  )
}
