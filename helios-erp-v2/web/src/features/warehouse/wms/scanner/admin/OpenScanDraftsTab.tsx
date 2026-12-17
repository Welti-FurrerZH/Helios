import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { type ReactNode, useMemo, useState } from 'react'
import {
  Badge,
  Banner,
  Bar,
  CellButton,
  ListMessage,
  Pager,
  ScreenTitle,
  ScrollArea,
  SegmentedControl,
  Select,
  Table,
  TableHead,
  Td,
  Th,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  Tr,
} from '../../../../../components/ui'
import type { ApiError } from '../../../../../lib/api'
import { LockedScanTasksView } from './LockedScanTasksView'
import { formatDateTime, toApiError } from './scannerSetupFormat'
import { type OpenScanDraft, type ScanFunction, openScanDraftsQueryKey, scanFunctionLabels, scannerSetupApi, scannerSetupQueryKey } from './scannerSetupApi'

const functions: ScanFunction[] = [1, 2, 3, 4, 5, 6, 7]
const noDrafts: OpenScanDraft[] = []

type DraftsView = 'drafts' | 'locks'

/**
 * Registerkarte «Offene Scanlisten» mit zwei Ansichten: «Scanlisten» (Zwischenstände aller Benutzer am Gerät) und
 * «Gesperrte Etappen ohne Scanliste» (F-S9: Sperren ohne Liste, etwa aus der Übernahme, lassen sich sonst nicht lösen).
 */
export function OpenScanDraftsTab(props: { tabs: ReactNode; canDelete: boolean }) {
  const { tabs, canDelete } = props
  const [view, setView] = useState<DraftsView>('drafts')
  const viewSwitch = (
    <SegmentedControl
      aria-label="Ansicht"
      className="shrink-0"
      value={view}
      onChange={setView}
      items={[
        { value: 'drafts', label: 'Scanlisten' },
        { value: 'locks', label: 'Gesperrte Etappen ohne Scanliste' },
      ]}
    />
  )
  return view === 'locks' ? (
    <LockedScanTasksView tabs={tabs} viewSwitch={viewSwitch} canDelete={canDelete} />
  ) : (
    <OpenScanDraftsList tabs={tabs} viewSwitch={viewSwitch} canDelete={canDelete} />
  )
}

/**
 * Ansicht «Scanlisten»: zuletzt geänderte zuerst; Listen, die länger als die eingestellte Frist unverändert sind, tragen
 * die Marke «alt» (Entwurf 8.2). «Löschen» verwirft die Liste; bei einem Auftrag gibt es zugleich die Etappe frei
 * (Lagerleitung, F-S9).
 */
function OpenScanDraftsList(props: { tabs: ReactNode; viewSwitch: ReactNode; canDelete: boolean }) {
  const { tabs, viewSwitch, canDelete } = props
  const queryClient = useQueryClient()
  const [fn, setFn] = useState<ScanFunction | null>(null)
  const [page, setPage] = useState(1)
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: openScanDraftsQueryKey(fn, page),
    queryFn: () => scannerSetupApi.drafts(fn, page),
    placeholderData: keepPreviousData,
  })
  const drafts = data?.items ?? noDrafts
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const selected = useMemo(() => drafts.find((draft) => draft.id === selectedId) ?? null, [drafts, selectedId])

  const discard = useMutation({
    mutationFn: (draft: OpenScanDraft) => scannerSetupApi.discardDraft(draft.id),
    onSuccess: () => {
      setError(null)
      setSelectedId(null)
      void queryClient.invalidateQueries({ queryKey: [...scannerSetupQueryKey, 'drafts'] })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const onDiscard = () => {
    if (!selected) {
      return
    }
    const what = selected.orderNumber
      ? `Die Scanliste von «${selected.userName}» zu Auftrag ${selected.orderNumber} wird gelöscht und die Etappe freigegeben; die ${selected.lineCount} gescannten Zeilen gehen verloren.`
      : `Die Scanliste «${scanFunctionLabels[selected.function]}» von «${selected.userName}» wird gelöscht; die ${selected.lineCount} gescannten Zeilen gehen verloren.`
    if (window.confirm(`${what} Fortfahren?`)) {
      discard.mutate(selected)
    }
  }

  const busy = discard.isPending

  return (
    <>
      <Toolbar>
        <ScreenTitle>Handscanner</ScreenTitle>
        <ToolbarButton icon="trash" danger onClick={onDiscard} disabled={busy || !canDelete || !selected} title="Scanliste verwerfen; bei Aufträgen die Etappe freigeben">
          Löschen
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="refresh" onClick={() => void refetch()} disabled={busy || isFetching}>
          {isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
      </Toolbar>
      {tabs}

      {(error ?? loadError) && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(error ?? (loadError as Error)).message}</p>
        </Banner>
      )}

      <Bar>
        {viewSwitch}
        <Select
          aria-label="Funktion"
          className="w-56"
          value={fn ?? ''}
          onChange={(event) => {
            setFn(event.target.value === '' ? null : (Number(event.target.value) as ScanFunction))
            setPage(1)
            setSelectedId(null)
          }}
        >
          <option value="">Alle Funktionen</option>
          {functions.map((value) => (
            <option key={value} value={value}>
              {scanFunctionLabels[value]}
            </option>
          ))}
        </Select>
      </Bar>

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th className="w-48">Funktion</Th>
              <Th>Benutzer</Th>
              <Th className="w-36">Auftrag</Th>
              <Th className="w-24" numeric>
                Zeilen
              </Th>
              <Th className="w-48">Geändert</Th>
            </tr>
          </TableHead>
          <tbody>
            {drafts.map((draft) => (
              <Tr
                key={draft.id}
                onClick={() => setSelectedId(draft.id)}
                selected={draft.id === selectedId}
                aria-current={draft.id === selectedId ? 'true' : undefined}
              >
                <Td flush>
                  <CellButton>{scanFunctionLabels[draft.function]}</CellButton>
                </Td>
                <Td>{draft.userName}</Td>
                <Td>{draft.orderNumber ?? ''}</Td>
                <Td numeric>{draft.lineCount}</Td>
                <Td>
                  {formatDateTime(draft.updatedAt)}
                  {draft.isStale && (
                    <Badge tone="warning" className="ml-2" title="Länger als die eingestellte Frist unverändert: abschliessen lassen oder verwerfen">
                      alt
                    </Badge>
                  )}
                </Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && drafts.length === 0 && !loadError && <ListMessage>Keine offene Scanliste.</ListMessage>}
      </ScrollArea>

      {data && data.totalPages > 1 && (
        <Bar position="bottom">
          <span className="text-xs text-ink-muted">{data.totalCount} Scanlisten</span>
          <Pager
            className="ml-auto"
            page={data.page}
            totalPages={data.totalPages}
            busy={isFetching}
            onPrevious={() => setPage((current) => Math.max(1, current - 1))}
            onNext={() => setPage((current) => current + 1)}
          />
        </Bar>
      )}
    </>
  )
}
