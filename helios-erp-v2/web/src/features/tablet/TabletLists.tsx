import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useId, useState } from 'react'
import {
  Badge,
  type BadgeTone,
  Banner,
  Bar,
  Button,
  Dialog,
  DialogActions,
  FieldHint,
  Label,
  ListMessage,
  MainPane,
  Pager,
  ScrollArea,
  Select,
  Table,
  TableHead,
  Td,
  TextInput,
  Th,
  Tr,
} from '../../components/ui'
import {
  formatBytes,
  formatClock,
  formatInstant,
  outboundFileStates,
  resendableEventKinds,
  returnMessageStates,
  tabletApi,
  tabletFilesQueryKey,
  tabletMessagesQueryKey,
  tabletQueryPrefix,
  tabletRunEventsQueryKey,
  tabletRunKinds,
  tabletRunsQueryKey,
  type TabletOutboundFile,
  type TabletReturnMessage,
  type TabletRunFilter,
  toApiError,
} from './tabletApi'

// Reiter «Läufe», «Hindateien» und «Rückmeldungen» der Maske «Export Stammdaten für Tablet» und der Dialog
// mit den Ereignissen eines Laufs (Entwurf XOR 5.6, 8.4). Jede Liste wird auf dem Server geblättert und
// steht auf einer Zeile je Eintrag; Inhalte der Dateien zeigt die Maske nie.

const plural = (count: number, one: string, many: string) => `${count.toLocaleString('de-CH')} ${count === 1 ? one : many}`

const runTones: Record<number, BadgeTone> = { 1: 'info', 2: 'success', 3: 'warning', 4: 'danger' }
const fileTones: Record<number, BadgeTone> = { 1: 'neutral', 2: 'info', 3: 'success', 4: 'warning', 5: 'neutral', 6: 'danger' }
const messageTones: Record<number, BadgeTone> = { 1: 'info', 2: 'success', 3: 'warning', 4: 'danger', 5: 'neutral', 6: 'neutral' }
const eventTones: Record<number, BadgeTone> = { 1: 'success', 2: 'warning', 3: 'success', 4: 'warning', 5: 'success', 6: 'warning', 7: 'danger', 8: 'neutral', 9: 'neutral' }

/** Der Lauf, dessen Ereignisse ein Dialog zeigt. */
export interface RunRef {
  id: string
  runNumber: number | null
}

function StateFilter({ id, value, options, onChange }: { id: string; value: number | null; options: readonly { value: number; label: string }[]; onChange: (value: number | null) => void }) {
  return (
    <>
      <Label htmlFor={id} className="shrink-0">
        Zustand
      </Label>
      <Select id={id} className="w-56" value={value === null ? '' : String(value)} onChange={(event) => onChange(event.target.value === '' ? null : Number(event.target.value))}>
        <option value="">Alle Zustände</option>
        {options.map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </Select>
    </>
  )
}

function ListFooter({ count, one, many, page, totalPages, busy, onPage }: { count: number; one: string; many: string; page: number; totalPages: number; busy: boolean; onPage: (page: number) => void }) {
  return (
    <Bar position="bottom">
      <span className="shrink-0 text-xs tabular-nums text-ink-subtle">{plural(count, one, many)}</span>
      <Pager className="ml-auto" page={page} totalPages={totalPages} busy={busy} onPrevious={() => onPage(Math.max(1, page - 1))} onNext={() => onPage(page + 1)} />
    </Bar>
  )
}

// ---- Läufe -------------------------------------------------------------------------------------

export function RunsTab({ onOpenRun }: { onOpenRun: (run: RunRef) => void }) {
  const baseId = useId()
  const [filter, setFilter] = useState<TabletRunFilter>({ from: '', to: '', kind: null })
  const [page, setPage] = useState(1)
  const rangeInvalid = filter.from !== '' && filter.to !== '' && filter.to < filter.from
  const runsQuery = useQuery({
    queryKey: tabletRunsQueryKey(filter, page),
    queryFn: () => tabletApi.runs(filter, page),
    enabled: !rangeInvalid,
    placeholderData: keepPreviousData,
  })
  const runs = runsQuery.data?.items ?? []
  const change = (patch: Partial<TabletRunFilter>) => {
    setFilter((current) => ({ ...current, ...patch }))
    setPage(1)
  }

  return (
    <MainPane>
      <Bar className="flex-wrap">
        <Label htmlFor={`${baseId}-kind`} className="shrink-0">
          Art
        </Label>
        <Select id={`${baseId}-kind`} className="w-56" value={filter.kind === null ? '' : String(filter.kind)} onChange={(event) => change({ kind: event.target.value === '' ? null : Number(event.target.value) })}>
          <option value="">Alle Arten</option>
          {tabletRunKinds.map((kind) => (
            <option key={kind.value} value={kind.value}>
              {kind.label}
            </option>
          ))}
        </Select>
        <Label htmlFor={`${baseId}-from`} className="ml-2 shrink-0">
          von
        </Label>
        <TextInput id={`${baseId}-from`} type="date" className="w-40" value={filter.from} onChange={(event) => change({ from: event.target.value })} />
        <Label htmlFor={`${baseId}-to`} className="shrink-0">
          bis
        </Label>
        <TextInput id={`${baseId}-to`} type="date" className="w-40" invalid={rangeInvalid} value={filter.to} onChange={(event) => change({ to: event.target.value })} />
        {rangeInvalid && (
          <FieldHint tone="error" className="mt-0">
            «bis» liegt vor «von».
          </FieldHint>
        )}
      </Bar>
      {runsQuery.isError && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{toApiError(runsQuery.error).message}</p>
        </Banner>
      )}
      <ScrollArea>
        <Table dense singleLine>
          <TableHead>
            <tr>
              <Th className="w-20" numeric>
                ID
              </Th>
              <Th className="w-44">Art</Th>
              <Th className="w-28">Auslöser</Th>
              <Th className="w-32">Beginn</Th>
              <Th className="w-16">Ende</Th>
              <Th className="w-40">Zustand</Th>
              <Th>Bemerkung</Th>
            </tr>
          </TableHead>
          <tbody>
            {runs.map((run) => (
              <Tr key={run.id} focusable onClick={() => onOpenRun({ id: run.id, runNumber: run.runNumber })} title="Ereignisse des Laufs anzeigen">
                <Td numeric>{run.runNumber}</Td>
                <Td>{run.kindLabel}</Td>
                <Td muted>{run.triggerLabel}</Td>
                <Td className="tabular-nums">{formatInstant(run.startedAt)}</Td>
                <Td className="tabular-nums">{formatClock(run.finishedAt)}</Td>
                <Td>
                  <Badge tone={runTones[run.state] ?? 'neutral'}>{run.stateLabel}</Badge>
                </Td>
                <Td>{run.remarks}</Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {runsQuery.isLoading && (
          <ListMessage loading dense>
            Lädt …
          </ListMessage>
        )}
        {!runsQuery.isLoading && !runsQuery.isError && runs.length === 0 && <ListMessage dense>Kein Lauf in diesem Zeitraum.</ListMessage>}
      </ScrollArea>
      <ListFooter
        count={runsQuery.data?.totalCount ?? 0}
        one="Lauf"
        many="Läufe"
        page={page}
        totalPages={runsQuery.data?.totalPages ?? 0}
        busy={runsQuery.isFetching}
        onPage={setPage}
      />
    </MainPane>
  )
}

// ---- Hindateien --------------------------------------------------------------------------------

export function FilesTab({ canSend, onOpenRun }: { canSend: boolean; onOpenRun: (run: RunRef) => void }) {
  const baseId = useId()
  const queryClient = useQueryClient()
  const [state, setState] = useState<number | null>(null)
  const [page, setPage] = useState(1)
  const [confirm, setConfirm] = useState<TabletOutboundFile | null>(null)
  const [notice, setNotice] = useState<{ ok: boolean; text: string } | null>(null)
  const filesQuery = useQuery({ queryKey: tabletFilesQueryKey(state, page), queryFn: () => tabletApi.outboundFiles(state, page), placeholderData: keepPreviousData })
  const files = filesQuery.data?.items ?? []

  const withdraw = useMutation({
    mutationFn: (file: TabletOutboundFile) => tabletApi.withdrawFile(file.id),
    onSuccess: (_, file) => {
      setNotice({ ok: true, text: `${file.fileName} ist zurückgezogen. «Neu senden» steht in den Ereignissen des Laufs.` })
      setConfirm(null)
    },
    onError: (failure) => {
      setNotice({ ok: false, text: toApiError(failure).message })
      setConfirm(null)
    },
    onSettled: () => void queryClient.invalidateQueries({ queryKey: tabletQueryPrefix }),
  })

  return (
    <MainPane>
      <Bar className="flex-wrap">
        <StateFilter
          id={`${baseId}-state`}
          value={state}
          options={outboundFileStates}
          onChange={(value) => {
            setState(value)
            setPage(1)
          }}
        />
      </Bar>
      {(filesQuery.isError || notice !== null) && (
        <Banner tone={filesQuery.isError || notice?.ok === false ? 'error' : 'success'} role={filesQuery.isError || notice?.ok === false ? 'alert' : 'status'}>
          <p className="font-medium">{filesQuery.isError ? toApiError(filesQuery.error).message : notice?.text}</p>
        </Banner>
      )}
      <ScrollArea>
        <Table dense singleLine>
          <TableHead>
            <tr>
              <Th className="w-20" numeric>
                Nr.
              </Th>
              <Th className="w-28">Art</Th>
              <Th>Dateiname</Th>
              <Th className="w-20" numeric>
                Elemente
              </Th>
              <Th className="w-20" numeric>
                Grösse
              </Th>
              <Th className="w-40">Zustand</Th>
              <Th className="w-32">Geschrieben</Th>
              <Th className="w-32">Abgeholt</Th>
              <Th>Hinweis</Th>
              <Th className="w-32">
                <span className="sr-only">Aktion</span>
              </Th>
            </tr>
          </TableHead>
          <tbody>
            {files.map((file) => (
              <Tr key={file.id} focusable onClick={() => onOpenRun({ id: file.runId, runNumber: file.runNumber })} title="Ereignisse des Laufs anzeigen">
                <Td numeric>{file.fileNumber}</Td>
                <Td>{file.fileKindLabel}</Td>
                <Td className="tabular-nums">{file.fileName}</Td>
                <Td numeric>{file.elementCount.toLocaleString('de-CH')}</Td>
                <Td numeric>{formatBytes(file.sizeBytes)}</Td>
                <Td>
                  <span className="flex items-center gap-1">
                    <Badge tone={fileTones[file.state] ?? 'neutral'}>{file.stateLabel}</Badge>
                    {file.isDryRun && <Badge title="Probelauf: Die Datei liegt im Probeordner.">Probe</Badge>}
                  </span>
                </Td>
                <Td className="tabular-nums">{formatInstant(file.writtenAt)}</Td>
                <Td className="tabular-nums">{formatInstant(file.pickedUpAt)}</Td>
                <Td muted>{file.errorText ?? (file.lastSeenName !== null && file.lastSeenName !== file.fileName ? `im Ordner als ${file.lastSeenName}` : '')}</Td>
                <Td>
                  {file.canWithdraw && (
                    <Button
                      size="sm"
                      variant="ghost-danger"
                      disabled={!canSend || withdraw.isPending}
                      title={canSend ? 'Datei aus dem Ordner «Dispo2XOR» entfernen' : 'Dafür fehlt das Recht.'}
                      onClick={(event) => {
                        event.stopPropagation()
                        setConfirm(file)
                      }}
                    >
                      Zurückziehen
                    </Button>
                  )}
                </Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {filesQuery.isLoading && (
          <ListMessage loading dense>
            Lädt …
          </ListMessage>
        )}
        {!filesQuery.isLoading && !filesQuery.isError && files.length === 0 && <ListMessage dense>Keine Hindatei.</ListMessage>}
      </ScrollArea>
      <ListFooter
        count={filesQuery.data?.totalCount ?? 0}
        one="Hindatei"
        many="Hindateien"
        page={page}
        totalPages={filesQuery.data?.totalPages ?? 0}
        busy={filesQuery.isFetching}
        onPage={setPage}
      />
      {confirm !== null && (
        <Dialog title="Hindatei zurückziehen" size="md" dismissible={!withdraw.isPending} onClose={() => setConfirm(null)}>
          <p className="text-sm text-ink">
            {confirm.fileName} wird aus dem Ordner «Dispo2XOR» entfernt (auch als <span className="whitespace-nowrap">«…retry»</span>). XOR liest sie danach nicht mehr.
          </p>
          <p className="text-xs text-ink-muted">Die Etappe bleibt «in Portal»; gesendet wird sie erst wieder mit «Neu senden».</p>
          <DialogActions>
            <Button onClick={() => setConfirm(null)} disabled={withdraw.isPending} autoFocus>
              Abbrechen
            </Button>
            <Button variant="danger" onClick={() => withdraw.mutate(confirm)} disabled={withdraw.isPending}>
              {withdraw.isPending ? 'Zieht zurück …' : 'Zurückziehen'}
            </Button>
          </DialogActions>
        </Dialog>
      )}
    </MainPane>
  )
}

// ---- Rückmeldungen -----------------------------------------------------------------------------

const messageHint = (message: TabletReturnMessage): string =>
  message.lastError !== null && message.state === 4 ? message.lastError : message.warnings.map((warning) => warning.text).join(' · ')

export function ReturnsTab({ canSend }: { canSend: boolean }) {
  const baseId = useId()
  const queryClient = useQueryClient()
  const [state, setState] = useState<number | null>(null)
  const [page, setPage] = useState(1)
  const [notice, setNotice] = useState<{ ok: boolean; text: string } | null>(null)
  const messagesQuery = useQuery({ queryKey: tabletMessagesQueryKey(state, page), queryFn: () => tabletApi.returnMessages(state, page), placeholderData: keepPreviousData })
  const messages = messagesQuery.data?.items ?? []

  const retry = useMutation({
    mutationFn: (message: TabletReturnMessage) => tabletApi.retryMessage(message.id),
    onSuccess: (booking, message) =>
      setNotice({ ok: booking.booked, text: booking.message !== '' ? booking.message : booking.booked ? `${message.fileName} ist verbucht.` : `${message.fileName} ist nicht verbucht.` }),
    onError: (failure) => setNotice({ ok: false, text: toApiError(failure).message }),
    onSettled: () => void queryClient.invalidateQueries({ queryKey: tabletQueryPrefix }),
  })

  return (
    <MainPane>
      <Bar className="flex-wrap">
        <StateFilter
          id={`${baseId}-state`}
          value={state}
          options={returnMessageStates}
          onChange={(value) => {
            setState(value)
            setPage(1)
          }}
        />
      </Bar>
      {(messagesQuery.isError || notice !== null) && (
        <Banner tone={messagesQuery.isError || notice?.ok === false ? 'error' : 'success'} role={messagesQuery.isError || notice?.ok === false ? 'alert' : 'status'}>
          <p className="font-medium">{messagesQuery.isError ? toApiError(messagesQuery.error).message : notice?.text}</p>
        </Banner>
      )}
      <ScrollArea>
        <Table dense singleLine>
          <TableHead>
            <tr>
              <Th className="w-32">Eingang</Th>
              <Th>Datei</Th>
              <Th className="w-32">Auftrags-Nr.</Th>
              <Th className="w-48">Zustand</Th>
              <Th className="w-20" numeric>
                Versuche
              </Th>
              <Th className="w-32">Verbucht</Th>
              <Th>Warnungen / Fehler</Th>
              <Th className="w-40">
                <span className="sr-only">Aktion</span>
              </Th>
            </tr>
          </TableHead>
          <tbody>
            {messages.map((message) => (
              <Tr key={message.id}>
                <Td className="tabular-nums">{formatInstant(message.receivedAt)}</Td>
                <Td className="tabular-nums">{message.fileName}</Td>
                <Td className="tabular-nums">{message.externalOrderId}</Td>
                <Td>
                  <Badge tone={messageTones[message.state] ?? 'neutral'}>{message.stateLabel}</Badge>
                </Td>
                <Td numeric>{message.attempts}</Td>
                <Td className="tabular-nums">{formatInstant(message.bookedAt)}</Td>
                <Td muted>{messageHint(message)}</Td>
                <Td>
                  {message.canRetry && (
                    <Button size="sm" disabled={!canSend || retry.isPending} title={canSend ? 'Die Rückdatei noch einmal verbuchen' : 'Dafür fehlt das Recht.'} onClick={() => retry.mutate(message)}>
                      {retry.isPending && retry.variables?.id === message.id ? 'Verbucht …' : 'Erneut verbuchen'}
                    </Button>
                  )}
                </Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {messagesQuery.isLoading && (
          <ListMessage loading dense>
            Lädt …
          </ListMessage>
        )}
        {!messagesQuery.isLoading && !messagesQuery.isError && messages.length === 0 && <ListMessage dense>Keine Rückdatei.</ListMessage>}
      </ScrollArea>
      <ListFooter
        count={messagesQuery.data?.totalCount ?? 0}
        one="Rückdatei"
        many="Rückdateien"
        page={page}
        totalPages={messagesQuery.data?.totalPages ?? 0}
        busy={messagesQuery.isFetching}
        onPage={setPage}
      />
    </MainPane>
  )
}

// ---- Ereignisse eines Laufs ---------------------------------------------------------------------

export function RunEventsDialog({ run, canSend, onClose }: { run: RunRef; canSend: boolean; onClose: () => void }) {
  const queryClient = useQueryClient()
  const [page, setPage] = useState(1)
  const [notice, setNotice] = useState<{ ok: boolean; text: string } | null>(null)
  const runQuery = useQuery({ queryKey: [...tabletQueryPrefix, 'run', run.id], queryFn: () => tabletApi.run(run.id), retry: false })
  const eventsQuery = useQuery({ queryKey: tabletRunEventsQueryKey(run.id, page), queryFn: () => tabletApi.runEvents(run.id, page), placeholderData: keepPreviousData })
  const events = eventsQuery.data?.items ?? []
  const number = runQuery.data?.runNumber ?? run.runNumber

  const resend = useMutation({
    mutationFn: (taskId: string) => tabletApi.resendTask(taskId),
    onSuccess: (result) => setNotice({ ok: result.sent, text: result.message !== '' ? result.message : result.sent ? `${result.externalOrderId} erfolgreich übermittelt!` : 'Nicht gesendet.' }),
    onError: (failure) => setNotice({ ok: false, text: toApiError(failure).message }),
    onSettled: () => void queryClient.invalidateQueries({ queryKey: tabletQueryPrefix }),
  })

  return (
    <Dialog title={number !== null && number > 0 ? `Lauf ${number}` : 'Lauf'} size="xl" dismissible={!resend.isPending} onClose={onClose}>
      {runQuery.data !== undefined && (
        <p className="text-sm text-ink">
          {runQuery.data.kindLabel} · {runQuery.data.triggerLabel} · {formatInstant(runQuery.data.startedAt)}
          {runQuery.data.finishedAt !== null ? ` – ${formatClock(runQuery.data.finishedAt)}` : ''} · <Badge tone={runTones[runQuery.data.state] ?? 'neutral'}>{runQuery.data.stateLabel}</Badge>
          {runQuery.data.remarks !== '' && <span className="mt-0.5 block text-xs text-ink-muted">{runQuery.data.remarks}</span>}
        </p>
      )}
      {(eventsQuery.isError || notice !== null) && (
        <Banner tone={eventsQuery.isError || notice?.ok === false ? 'error' : 'success'} role={eventsQuery.isError || notice?.ok === false ? 'alert' : 'status'} card>
          <p className="font-medium">{eventsQuery.isError ? toApiError(eventsQuery.error).message : notice?.text}</p>
        </Banner>
      )}
      <div className="max-h-[22rem] min-h-40 overflow-auto rounded-card border border-line">
        <Table dense singleLine>
          <TableHead>
            <tr>
              <Th className="w-32">Zeit</Th>
              <Th className="w-48">Typ</Th>
              <Th className="w-32">Auftrags-Nr.</Th>
              <Th>Bemerkung</Th>
              <Th>Grund</Th>
              <Th className="w-32">
                <span className="sr-only">Aktion</span>
              </Th>
            </tr>
          </TableHead>
          <tbody>
            {events.map((entry) => (
              <Tr key={entry.id} plain>
                <Td className="tabular-nums">{formatInstant(entry.occurredAt)}</Td>
                <Td>
                  <Badge tone={eventTones[entry.kind] ?? 'neutral'}>{entry.kindLabel}</Badge>
                </Td>
                <Td className="tabular-nums">{entry.externalOrderId}</Td>
                <Td>{entry.text}</Td>
                <Td muted>{entry.ruleText}</Td>
                <Td>
                  {entry.taskId !== null && resendableEventKinds.has(entry.kind) && (
                    <Button
                      size="sm"
                      disabled={!canSend || resend.isPending}
                      title={canSend ? 'Die Etappe noch einmal an das Tablet senden' : 'Dafür fehlt das Recht.'}
                      onClick={() => entry.taskId !== null && resend.mutate(entry.taskId)}
                    >
                      Neu senden
                    </Button>
                  )}
                </Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {eventsQuery.isLoading && (
          <ListMessage loading dense>
            Lädt …
          </ListMessage>
        )}
        {!eventsQuery.isLoading && !eventsQuery.isError && events.length === 0 && <ListMessage dense>Der Lauf hat keine Ereignisse.</ListMessage>}
      </div>
      <DialogActions>
        {(eventsQuery.data?.totalPages ?? 0) > 1 && (
          <Pager className="mr-auto" page={page} totalPages={eventsQuery.data?.totalPages ?? 0} busy={eventsQuery.isFetching} onPrevious={() => setPage(Math.max(1, page - 1))} onNext={() => setPage(page + 1)} />
        )}
        <Button variant="primary" onClick={onClose} disabled={resend.isPending} autoFocus>
          Ok
        </Button>
      </DialogActions>
    </Dialog>
  )
}
