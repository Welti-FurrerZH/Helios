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
import { formatDateTime, toApiError } from './scannerSetupFormat'
import { type LockedScanTask, directionLabels, lockedScanTasksQueryKey, scannerSetupApi, scannerSetupQueryKey } from './scannerSetupApi'

const noLocks: LockedScanTask[] = []

/**
 * Ansicht «Gesperrte Etappen ohne Scanliste» der Registerkarte «Offene Scanlisten» (F-S9, Entwurf «Scanner-App» 6.1
 * «Sperre aufheben in der Desktop-Maske»): Etappen, die ein Benutzer angenommen hat, ohne dass eine Scanliste besteht –
 * etwa aus der Übernahme laufender Etappen. «Freigeben» hebt die Sperre als Lagerleitung auf.
 */
export function LockedScanTasksView(props: { tabs: ReactNode; viewSwitch: ReactNode; canDelete: boolean }) {
  const { tabs, viewSwitch, canDelete } = props
  const queryClient = useQueryClient()
  const [page, setPage] = useState(1)
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: lockedScanTasksQueryKey(page),
    queryFn: () => scannerSetupApi.locks(page),
    placeholderData: keepPreviousData,
  })
  const locks = data?.items ?? noLocks
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const selected = useMemo(() => locks.find((lock) => lock.taskId === selectedId) ?? null, [locks, selectedId])

  const release = useMutation({
    mutationFn: (lock: LockedScanTask) => scannerSetupApi.releaseLock(lock.taskId, lock.direction),
    onSuccess: () => {
      setError(null)
      setSelectedId(null)
      void queryClient.invalidateQueries({ queryKey: [...scannerSetupQueryKey, 'locks'] })
      void queryClient.invalidateQueries({ queryKey: [...scannerSetupQueryKey, 'drafts'] })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const onRelease = () => {
    if (!selected) {
      return
    }
    const task = selected.orderNumber ? `Etappe ${selected.orderNumber}` : 'Die Etappe'
    const holder = selected.userName ? ` von «${selected.userName}»` : ''
    if (
      window.confirm(
        `${task} (${directionLabels[selected.direction]}) ist${holder} gesperrt. Die Sperre wird aufgehoben; die Etappe erscheint wieder in der Auftragsliste der Geräte. Fortfahren?`,
      )
    ) {
      release.mutate(selected)
    }
  }

  const busy = release.isPending

  return (
    <>
      <Toolbar>
        <ScreenTitle>Handscanner</ScreenTitle>
        <ToolbarButton icon="lock" onClick={onRelease} disabled={busy || !canDelete || !selected} title="Sperre der Etappe als Lagerleitung aufheben">
          Freigeben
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

      <Bar>{viewSwitch}</Bar>

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th className="w-36">Auftrag</Th>
              <Th className="w-32">Richtung</Th>
              <Th>Gesperrt von</Th>
              <Th className="w-48">Seit</Th>
            </tr>
          </TableHead>
          <tbody>
            {locks.map((lock) => (
              <Tr
                key={lock.taskId}
                onClick={() => setSelectedId(lock.taskId)}
                selected={lock.taskId === selectedId}
                aria-current={lock.taskId === selectedId ? 'true' : undefined}
              >
                <Td flush>
                  <CellButton>{lock.orderNumber || '–'}</CellButton>
                </Td>
                <Td>{directionLabels[lock.direction]}</Td>
                <Td>{lock.userName}</Td>
                <Td>
                  {formatDateTime(lock.lockedAt)}
                  {lock.isStale && (
                    <Badge tone="warning" className="ml-2" title="Länger als die eingestellte Frist gesperrt">
                      alt
                    </Badge>
                  )}
                </Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && locks.length === 0 && !loadError && <ListMessage>Keine gesperrte Etappe ohne Scanliste.</ListMessage>}
      </ScrollArea>

      {data && data.totalPages > 1 && (
        <Bar position="bottom">
          <span className="text-xs text-ink-muted">{data.totalCount} Etappen</span>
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
