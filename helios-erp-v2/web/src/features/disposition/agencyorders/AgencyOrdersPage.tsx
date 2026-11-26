import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { type FormEvent, useCallback, useEffect, useEffectEvent, useId, useMemo, useRef, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { useScreenRequest } from '../../../app/useScreenRequest'
import { RichTextEditor } from '../../../components/richtext/RichTextEditor'
import {
  Badge,
  type BadgeTone,
  Banner,
  BannerAction,
  Bar,
  Button,
  CellButton,
  Checkbox,
  Icon,
  Label,
  LinkButton,
  ListMessage,
  MainPane,
  Panel,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
  Select,
  SidePane,
  Split,
  Table,
  TableHead,
  Td,
  TextInput,
  Th,
  Toolbar,
  ToolbarStatus,
  Tr,
} from '../../../components/ui'
import type { ApiError } from '../../../lib/api'
import { formatDate, todayIso } from '../../../lib/format'
import { useAuth } from '../../auth/authContext'
import { departmentsApi } from '../../systemadmin/departments/departmentsApi'
import {
  agencyOrderApi,
  type AgencyOrderDetail,
  agencyOrderDetailQueryKey,
  type AgencyOrderKey,
  agencyOrderListQueryKey,
  type AgencyOrderPdf,
  agencyOrderPermissions,
  type AgencyOrderSent,
  agencyOrderStatus,
  agencyResourceKinds,
} from '../api/agencyOrderApi'

// Maske «Agentur Bestellung» (Original: Context «TmpResourceGroupSendOrder»; Entwurf Disposition 2.5, 5.5).
// Anordnung wie im Original: oben Datum, Bereich und «Suchen»; links die Liste der Agenturen des
// Tages (Kästchen, Agentur, Versandzeit, Status); rechts oben «Bemerkungen» mit «E-Mail senden»,
// «Speichern», «PDF anzeigen» und dem Versandvermerk; darunter «Ressourcen» und «Arbeitspapiere».
// «Neu», «Löschen» und das Löschen einer Ressourcenzeile des Originals sind ohne Wirkung und entfallen (W-07).
// Das Kästchen der Liste zeigt hier, ob die Bestellung gespeichert ist (im Original wählte es die
// Zeilen, die «Speichern» schreibt; gespeichert wird jetzt die gewählte Agentur).

const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', 'scheduling'] as const

/** So lange bleibt ein erzeugtes PDF erreichbar, nachdem die Maske geschlossen ist (der neue Reiter lädt es noch). */
const revokeDelayMs = 60_000

const isIsoDate = (value: string) => /^\d{4}-\d{2}-\d{2}$/.test(value)

/** Tag und Bereich, die zuletzt mit «Suchen» bestätigt wurden. */
interface DayFilter {
  date: string
  departmentId: string
}

/** Eingaben zur gewählten Agentur, solange sie nicht gespeichert sind. */
interface Draft {
  /** Agentur, Tag und Bereich, zu denen die Eingaben gehören. */
  key: string
  /** Versionsmarke beim Beginn der Eingabe: So fällt eine fremde Änderung beim Speichern auf. */
  version: number | null
  remarks: string
  includedTaskIds: string[]
}

/** Meldung nach «E-Mail senden» oder «PDF anzeigen». */
interface Notice {
  tone: 'success' | 'warning' | 'error'
  title: string
  lines: string[]
}

const statusLabels: Record<number, { text: string; tone: BadgeTone }> = {
  [agencyOrderStatus.ready]: { text: '1 bereit', tone: 'info' },
  [agencyOrderStatus.sent]: { text: '54 gesendet', tone: 'success' },
  [agencyOrderStatus.failed]: { text: '9 Fehler', tone: 'warning' },
}

function StatusBadge({ status }: { status: number }) {
  const entry = statusLabels[status] ?? { text: String(status), tone: 'neutral' as const }
  return <Badge tone={entry.tone}>{entry.text}</Badge>
}

const keyOf = (key: AgencyOrderKey) => `${key.agencyId}|${key.date}|${key.departmentId}`

const sameIds = (left: readonly string[], right: readonly string[]) => left.length === right.length && left.every((id) => right.includes(id))

const includedOf = (detail: AgencyOrderDetail) => detail.papers.filter((paper) => paper.isIncluded).map((paper) => paper.taskId)

const textOf = (value: unknown): string | null => (typeof value === 'string' && value !== '' ? value : null)

export function AgencyOrdersPage({ active, onDirtyChange, request, openScreen }: ScreenProps) {
  const baseId = useId()
  const queryClient = useQueryClient()
  const { session, hasPermission } = useAuth()
  const canView = hasPermission(agencyOrderPermissions.view)
  const canEdit = hasPermission(agencyOrderPermissions.edit)
  const isAdministrator = session?.isAdministrator === true
  const ownDepartment = session?.department ?? null
  const today = todayIso()

  // ---- Kopf: Datum, Bereich, «Suchen» -------------------------------------------------------------

  const [date, setDate] = useState(today)
  const [departmentId, setDepartmentId] = useState(ownDepartment?.id ?? '')
  const [filterError, setFilterError] = useState<string | null>(null)
  // Wer einen Bereich hat, sieht beim Öffnen gleich den heutigen Tag (das Original bleibt leer bis «Suchen»).
  const [applied, setApplied] = useState<DayFilter | null>(() => (ownDepartment === null ? null : { date: today, departmentId: ownDepartment.id }))
  const [selectedAgencyId, setSelectedAgencyId] = useState<string | null>(null)
  const [draft, setDraft] = useState<Draft | null>(null)
  const [notice, setNotice] = useState<Notice | null>(null)
  const [actionError, setActionError] = useState<ApiError | null>(null)

  // ---- Daten ----------------------------------------------------------------------------------------

  const departmentQuery = useQuery({
    queryKey: departmentOptionsQueryKey,
    queryFn: () => departmentsApi.options({ schedulingOnly: true }),
    staleTime: 300_000,
  })
  // Nur Dispositionsbereiche; der eigene Bereich steht immer in der Auswahl, auch wenn er keiner ist.
  const departments = useMemo(() => {
    const options = (departmentQuery.data ?? []).map((entry) => ({ id: entry.id, label: `${entry.number} ${entry.name}`.trim() }))
    if (ownDepartment !== null && !options.some((entry) => entry.id === ownDepartment.id)) {
      options.push({ id: ownDepartment.id, label: `${ownDepartment.number} ${ownDepartment.name}`.trim() })
    }
    return options
  }, [departmentQuery.data, ownDepartment])

  const listQuery = useQuery({
    queryKey: applied === null ? (['disposition', 'agency-orders', 'list', 'none'] as const) : agencyOrderListQueryKey(applied.date, applied.departmentId),
    queryFn: () => (applied === null ? Promise.reject(new Error('Kein Tag gewählt.')) : agencyOrderApi.list(applied.date, applied.departmentId)),
    enabled: applied !== null && canView,
    refetchOnWindowFocus: false,
    retry: false,
  })
  const rows = useMemo(() => (applied === null ? [] : (listQuery.data ?? [])), [applied, listQuery.data])
  const listError = listQuery.error as ApiError | null

  // Gewählt ist die angeklickte Agentur, sonst die erste der Liste (wie das Raster des Originals).
  const selectedRow = rows.find((row) => row.agencyId === selectedAgencyId) ?? rows[0] ?? null
  const currentKey: AgencyOrderKey | null = useMemo(
    () => (applied === null || selectedRow === null ? null : { agencyId: selectedRow.agencyId, date: applied.date, departmentId: applied.departmentId }),
    [applied, selectedRow],
  )

  const detailQuery = useQuery({
    queryKey: currentKey === null ? (['disposition', 'agency-orders', 'detail', 'none'] as const) : agencyOrderDetailQueryKey(currentKey),
    queryFn: () => (currentKey === null ? Promise.reject(new Error('Keine Agentur gewählt.')) : agencyOrderApi.detail(currentKey)),
    enabled: currentKey !== null && canView,
    refetchOnWindowFocus: false,
    retry: false,
  })
  const detail = currentKey !== null && detailQuery.data?.agencyId === currentKey.agencyId && detailQuery.data.date === currentKey.date ? detailQuery.data : undefined
  const detailError = detailQuery.error as ApiError | null

  // ---- Eingaben -------------------------------------------------------------------------------------

  const draftKey = currentKey === null ? '' : keyOf(currentKey)
  const ownDraft = draft !== null && draft.key === draftKey ? draft : null
  const remarks = ownDraft?.remarks ?? detail?.remarks ?? ''
  const includedTaskIds = useMemo(() => ownDraft?.includedTaskIds ?? (detail === undefined ? [] : includedOf(detail)), [ownDraft, detail])
  const isDirty = detail !== undefined && ownDraft !== null && (ownDraft.remarks !== detail.remarks || !sameIds(ownDraft.includedTaskIds, includedOf(detail)))

  const edit = (change: (current: Draft) => Draft) => {
    if (detail === undefined || currentKey === null) {
      return
    }
    const start: Draft = ownDraft ?? { key: draftKey, version: detail.version, remarks: detail.remarks, includedTaskIds: includedOf(detail) }
    setDraft(change(start))
  }

  const confirmDiscard = useCallback(
    () => !isDirty || window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?'),
    [isDirty],
  )

  const clearMessages = () => {
    setNotice(null)
    setActionError(null)
  }

  // ---- «Suchen» und Auswahl ---------------------------------------------------------------------------

  const { refetch: refetchList } = listQuery
  const { refetch: refetchDetail } = detailQuery

  const search = useCallback(
    (nextDate: string, nextDepartmentId: string, agencyId: string | null) => {
      if (!isIsoDate(nextDate)) {
        setFilterError('Bitte ein Datum wählen.')
        return
      }
      if (nextDepartmentId === '') {
        setFilterError('Bitte einen Bereich wählen.')
        return
      }
      if (!confirmDiscard()) {
        return
      }
      setFilterError(null)
      setNotice(null)
      setActionError(null)
      setDraft(null)
      setSelectedAgencyId(agencyId)
      if (applied !== null && applied.date === nextDate && applied.departmentId === nextDepartmentId) {
        void refetchList()
        void refetchDetail()
      } else {
        setApplied({ date: nextDate, departmentId: nextDepartmentId })
      }
    },
    [applied, confirmDiscard, refetchList, refetchDetail],
  )

  const onSubmit = (event: FormEvent) => {
    event.preventDefault()
    search(date, departmentId, selectedAgencyId)
  }

  const select = (agencyId: string) => {
    if (agencyId === selectedRow?.agencyId || !confirmDiscard()) {
      return
    }
    clearMessages()
    setDraft(null)
    setSelectedAgencyId(agencyId)
  }

  // Sprung aus einer anderen Maske (z. B. der Tafel): Tag, Bereich und auf Wunsch die Agentur.
  useScreenRequest(request, (next) => {
    const nextDate = textOf(next.payload?.date)
    if (next.action !== undefined || nextDate === null) {
      return
    }
    const requested = textOf(next.payload?.departmentId)
    const nextDepartmentId = requested !== null && (isAdministrator || requested === ownDepartment?.id) ? requested : departmentId
    setDate(nextDate)
    setDepartmentId(nextDepartmentId)
    search(nextDate, nextDepartmentId, textOf(next.payload?.agencyId) ?? textOf(next.recordId))
  })

  // ---- «Speichern», «E-Mail senden», «PDF anzeigen» -----------------------------------------------------

  const refresh = useCallback(async () => {
    await Promise.all([refetchList(), refetchDetail()])
  }, [refetchList, refetchDetail])

  // Das Nachladen gehört zur laufenden Aktion: Bis der neue Stand (mit neuer Versionsmarke) da ist,
  // bleiben die Schaltflächen gesperrt.
  const save = useMutation<AgencyOrderDetail, ApiError, { key: AgencyOrderKey; version: number | null; remarks: string; includedTaskIds: string[] }>({
    mutationFn: async (job) => {
      await agencyOrderApi.save(job.key, job.version, job.remarks, job.includedTaskIds)
      const [, fresh] = await Promise.all([
        refetchList(),
        queryClient.fetchQuery({ queryKey: agencyOrderDetailQueryKey(job.key), queryFn: () => agencyOrderApi.detail(job.key), staleTime: 0 }),
      ])
      return fresh
    },
  })
  const send = useMutation<AgencyOrderSent, ApiError, { key: AgencyOrderKey; version: number | null }>({
    mutationFn: async (job) => {
      try {
        return await agencyOrderApi.send(job.key, job.version)
      } finally {
        await refresh()
      }
    },
  })
  const pdf = useMutation<AgencyOrderPdf, ApiError, AgencyOrderKey>({ mutationFn: (key) => agencyOrderApi.pdf(key) })
  const busy = save.isPending || send.isPending || pdf.isPending

  const canSave = canEdit && !busy && detail !== undefined && isDirty
  const canSend = canEdit && !busy && detail !== undefined && detail.canReceiveOrders && detail.resources.length > 0
  const canShowPdf = !busy && detail !== undefined && detail.resources.length > 0

  /** Speichert die Eingaben und liefert den neuen Stand der rechten Seite; `null` bei einem Fehler. */
  const saveDraft = async (): Promise<AgencyOrderDetail | null> => {
    if (currentKey === null || detail === undefined) {
      return null
    }
    try {
      const fresh = await save.mutateAsync({ key: currentKey, version: ownDraft?.version ?? detail.version, remarks, includedTaskIds })
      setDraft(null)
      return fresh
    } catch (failure) {
      setActionError(failure as ApiError)
      return null
    }
  }

  const onSave = () => {
    if (!canSave) {
      return
    }
    clearMessages()
    void saveDraft()
  }

  const onSend = async () => {
    if (!canSend || currentKey === null || detail === undefined) {
      return
    }
    const again = detail.status === agencyOrderStatus.sent ? ' Sie wurde bereits gesendet.' : ''
    if (!window.confirm(`Bestellung vom ${formatDate(currentKey.date)} an «${detail.agencyName}» senden?${again}`)) {
      return
    }
    clearMessages()
    // Ungespeicherte Eingaben gehören zur Bestellung: zuerst speichern, dann senden.
    const current = isDirty ? await saveDraft() : detail
    if (current === null) {
      return
    }
    try {
      const sent = await send.mutateAsync({ key: currentKey, version: current.version })
      setNotice(
        sent.isSent
          ? { tone: sent.warnings.length > 0 ? 'warning' : 'success', title: `Die Bestellung ist gesendet. ${sent.sendNote}`, lines: sent.warnings }
          : { tone: 'error', title: `Die Bestellung konnte nicht gesendet werden. ${sent.sendNote}`, lines: sent.warnings },
      )
    } catch (failure) {
      setActionError(failure as ApiError)
    }
  }

  // Erzeugte PDF bleiben erreichbar, bis die Maske geschlossen ist.
  const pdfUrls = useRef<string[]>([])
  useEffect(
    () => () => {
      const pending = pdfUrls.current
      window.setTimeout(() => pending.forEach((url) => URL.revokeObjectURL(url)), revokeDelayMs)
    },
    [],
  )

  const onShowPdf = async () => {
    if (!canShowPdf || currentKey === null || detail === undefined) {
      return
    }
    clearMessages()
    // Den Reiter jetzt öffnen, solange der Klick gilt; danach blockiert der Browser ein neues Fenster.
    const opened = window.open('', '_blank')
    if (opened !== null) {
      opened.document.title = 'Agenturbestellung'
      opened.document.body.textContent = 'PDF wird erstellt …'
    }
    try {
      const created = await pdf.mutateAsync(currentKey)
      const url = URL.createObjectURL(created.blob)
      pdfUrls.current.push(url)
      const shown = opened !== null && !opened.closed
      if (shown) {
        opened.location.href = url
      }
      const lines = [...created.warnings]
      if (isDirty) {
        lines.unshift('Das PDF zeigt den gespeicherten Stand; die Änderungen an den Bemerkungen sind noch nicht gespeichert.')
      }
      if (!shown) {
        lines.unshift('Der Browser hat das neue Fenster blockiert. Bitte Pop-ups für diese Seite erlauben und «PDF anzeigen» erneut wählen.')
      }
      if (lines.length > 0) {
        setNotice({ tone: 'warning', title: `${created.fileName} ist erstellt.`, lines })
      }
    } catch (failure) {
      opened?.close()
      setActionError(failure as ApiError)
    }
  }

  const reload = () => {
    clearMessages()
    setDraft(null)
    void refresh()
  }

  // ---- Tastatur und Rahmen ----------------------------------------------------------------------------

  // Ctrl+S speichert wie im Original; der Handler sieht immer den aktuellen Stand der Maske.
  const onSaveShortcut = useEffectEvent(onSave)
  useEffect(() => {
    if (!active) {
      return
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

  const [openError, setOpenError] = useState<string | null>(null)
  const onOpenOrder = (orderId: string) => {
    const result = openScreen?.('Order', { recordId: orderId })
    setOpenError(result === 'opened' || result === undefined ? null : 'Die Maske «Auftrag» steht Ihnen nicht zur Verfügung.')
  }

  // ---- Anzeige ------------------------------------------------------------------------------------------

  const listLoading = applied !== null && listQuery.isFetching
  const detailLoading = currentKey !== null && detailQuery.isFetching && detail === undefined
  const error = actionError ?? detailError ?? listError

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Agentur Bestellung</ScreenTitle>
        {!canEdit && canView && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      <Bar as="form" className="flex-wrap" onSubmit={onSubmit} noValidate>
        <span className="flex items-center gap-2">
          <Label htmlFor={`${baseId}-date`}>Datum</Label>
          <TextInput id={`${baseId}-date`} type="date" className="w-40" value={date} disabled={busy} onChange={(event) => setDate(event.target.value)} />
        </span>
        <span className="flex items-center gap-2">
          <Label htmlFor={`${baseId}-department`}>Bereich</Label>
          <Select
            id={`${baseId}-department`}
            className="w-64"
            value={departmentId}
            disabled={!isAdministrator || busy}
            title={isAdministrator ? undefined : 'Der Bereich lässt sich nur von Administratoren wechseln.'}
            onChange={(event) => setDepartmentId(event.target.value)}
          >
            {departmentId === '' && <option value="">(kein Bereich)</option>}
            {departments.map((department) => (
              <option key={department.id} value={department.id}>
                {department.label}
              </option>
            ))}
          </Select>
        </span>
        <Button type="submit" icon="search" disabled={busy || !canView}>
          {listLoading ? 'Sucht …' : 'Suchen'}
        </Button>
      </Bar>

      {!canView && (
        <Banner tone="neutral" role="status">
          <p className="font-medium">Für die Maske «Agentur Bestellung» fehlt Ihnen das Recht.</p>
        </Banner>
      )}
      {filterError !== null && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{filterError}</p>
        </Banner>
      )}
      {error !== null && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{error.message}</p>
          {error.isConflict && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
        </Banner>
      )}
      {openError !== null && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => setOpenError(null)}>Schliessen</BannerAction>}>
          <p className="font-medium">{openError}</p>
        </Banner>
      )}
      {notice !== null && (
        <Banner tone={notice.tone} role={notice.tone === 'error' ? 'alert' : 'status'} action={<BannerAction onClick={() => setNotice(null)}>Schliessen</BannerAction>}>
          <p className="font-medium">{notice.title}</p>
          {notice.lines.length > 0 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {notice.lines.map((line) => (
                <li key={line}>{line}</li>
              ))}
            </ul>
          )}
        </Banner>
      )}

      <Split>
        <SidePane className="w-[28rem]" aria-label="Agenturen">
          <ScrollArea>
            <Table dense singleLine>
              <TableHead>
                <tr>
                  <Th className="w-10">
                    <span className="sr-only">Gespeichert</span>
                  </Th>
                  <Th>Agentur</Th>
                  <Th className="w-24">Versandzeit</Th>
                  <Th className="w-32">Status</Th>
                </tr>
              </TableHead>
              <tbody>
                {rows.map((row) => {
                  const isSelected = row.agencyId === selectedRow?.agencyId
                  return (
                    <Tr key={row.agencyId} selected={isSelected} muted={row.resourceCount === 0}>
                      <Td>{row.id !== null && <Icon name="check" title="Die Bestellung ist gespeichert" />}</Td>
                      <Td flush>
                        <CellButton selected={isSelected} onClick={() => select(row.agencyId)}>
                          {row.agencyName}
                        </CellButton>
                      </Td>
                      <Td>{row.sendTime ?? ''}</Td>
                      <Td>
                        <StatusBadge status={row.status} />
                      </Td>
                    </Tr>
                  )
                })}
              </tbody>
            </Table>
            {applied === null && <ListMessage dense>Bitte Datum und Bereich wählen und «Suchen».</ListMessage>}
            {listLoading && rows.length === 0 && (
              <ListMessage dense loading>
                Lädt …
              </ListMessage>
            )}
            {applied !== null && !listLoading && listError === null && rows.length === 0 && (
              <ListMessage dense>Am {formatDate(applied.date)} stehen keine Agentur-Ressourcen auf disponierten Bestellungen.</ListMessage>
            )}
          </ScrollArea>
          <Bar position="bottom">
            <span>{rows.length === 1 ? '1 Agentur' : `${rows.length} Agenturen`}</span>
          </Bar>
        </SidePane>

        <MainPane aria-label="Bestellung">
          {selectedRow === null || detail === undefined ? (
            <ListMessage loading={detailLoading}>{detailLoading ? 'Lädt …' : selectedRow === null ? 'Keine Agentur gewählt.' : 'Die Bestellung konnte nicht geladen werden.'}</ListMessage>
          ) : (
            <>
              <Panel>
                <PaneTitle>
                  {detail.agencyName} · {formatDate(detail.date)}
                </PaneTitle>
                <div className="grid grid-cols-[minmax(0,1fr)_11rem] gap-4">
                  <div className="min-w-0">
                    <Label htmlFor={`${baseId}-remarks`} stacked>
                      Bemerkungen
                    </Label>
                    <RichTextEditor
                      id={`${baseId}-remarks`}
                      ariaLabel="Bemerkungen"
                      minHeightPx={84}
                      disabled={!canEdit || busy}
                      value={remarks}
                      onChange={(value) => edit((current) => ({ ...current, remarks: value }))}
                    />
                  </div>
                  <div className="flex min-w-0 flex-col gap-2">
                    <Button
                      icon="mail"
                      className="w-full"
                      disabled={!canSend}
                      title={!detail.canReceiveOrders ? 'Die Agentur hat keinen Empfänger für Bestellungen (Maske «Agentur Kontakt», E-Mail).' : undefined}
                      onClick={() => void onSend()}
                    >
                      {send.isPending ? 'Sendet …' : 'E-Mail senden'}
                    </Button>
                    <Button icon="save" variant="primary" className="w-full" disabled={!canSave} title="Speichern (Ctrl+S)" onClick={onSave}>
                      {save.isPending ? 'Speichert …' : 'Speichern'}
                    </Button>
                    <Button icon="preview" className="w-full" disabled={!canShowPdf} onClick={() => void onShowPdf()}>
                      {pdf.isPending ? 'Erstellt …' : 'PDF anzeigen'}
                    </Button>
                    <div className="flex min-w-0 flex-col items-start gap-1">
                      <StatusBadge status={detail.status} />
                      <p className="line-clamp-3 w-full text-xs break-words text-ink-muted" title={detail.sendNote}>
                        {detail.sendNote}
                      </p>
                    </div>
                  </div>
                </div>
                {!detail.canReceiveOrders && (
                  <p className="mt-2 text-xs text-warning-text">Die Agentur hat keinen Empfänger für Bestellungen (Maske «Agentur Kontakt», E-Mail); senden ist nicht möglich.</p>
                )}
              </Panel>

              <div className="@container flex min-h-0 flex-1 flex-col">
                <div className="flex min-h-0 flex-1 flex-col @[60rem]:flex-row">
                  <section aria-labelledby={`${baseId}-resources`} className="flex min-h-0 min-w-0 flex-1 flex-col">
                    <Bar>
                      <PaneTitle level={3} id={`${baseId}-resources`} className="mb-0">
                        Ressourcen
                      </PaneTitle>
                      <Badge>{detail.resources.length}</Badge>
                    </Bar>
                    <ScrollArea>
                      <Table dense singleLine>
                        <TableHead>
                          <tr>
                            <Th className="w-32" numeric>
                              Mitarbeiter Nr.
                            </Th>
                            <Th>Name</Th>
                            <Th className="w-16">Zeit</Th>
                            <Th className="w-32">Dossier</Th>
                            <Th className="w-28">Auftrag</Th>
                            <Th className="w-16">Dauer</Th>
                            <Th>Bemerkung</Th>
                          </tr>
                        </TableHead>
                        <tbody>
                          {detail.resources.map((resource) => (
                            <Tr key={resource.assignmentId} plain>
                              <Td numeric>{resource.number > 0 ? resource.number : ''}</Td>
                              <Td>
                                {resource.resourceKind === agencyResourceKinds.vehicle ? (
                                  <span className="flex items-center">
                                    <span className="truncate">{resource.name}</span>
                                    <Badge className="ml-2">Fahrzeug</Badge>
                                  </span>
                                ) : (
                                  resource.name
                                )}
                              </Td>
                              <Td>{resource.timeFrom === null ? '' : resource.timeFrom.slice(0, 5)}</Td>
                              <Td>{resource.dossierNumber}</Td>
                              <Td>
                                <LinkButton inline title="Auftrag öffnen" onClick={() => onOpenOrder(resource.orderId)}>
                                  {resource.orderLabel}
                                </LinkButton>
                              </Td>
                              <Td>{resource.duration}</Td>
                              <Td>{resource.remarks}</Td>
                            </Tr>
                          ))}
                        </tbody>
                      </Table>
                      {detail.resources.length === 0 && (
                        <ListMessage dense>An diesem Tag steht keine Ressource dieser Agentur mehr auf einer disponierten Bestellung.</ListMessage>
                      )}
                    </ScrollArea>
                  </section>

                  <section
                    aria-labelledby={`${baseId}-papers`}
                    className="flex max-h-44 min-h-0 shrink-0 flex-col border-t border-line @[60rem]:max-h-none @[60rem]:w-64 @[60rem]:border-t-0 @[60rem]:border-l"
                  >
                    <Bar>
                      <PaneTitle level={3} id={`${baseId}-papers`} className="mb-0">
                        Arbeitspapiere
                      </PaneTitle>
                    </Bar>
                    <ScrollArea>
                      <Table dense>
                        <TableHead>
                          <tr>
                            <Th>Auftrag</Th>
                            <Th className="w-24">mitsenden</Th>
                          </tr>
                        </TableHead>
                        <tbody>
                          {detail.papers.map((paper) => {
                            const checked = includedTaskIds.includes(paper.taskId)
                            return (
                              <Tr key={paper.taskId} plain tone={checked !== paper.isIncluded ? 'changed' : undefined}>
                                <Td>{paper.label}</Td>
                                <Td>
                                  <Checkbox
                                    aria-label={`Arbeitspapiere zu ${paper.label} mitsenden`}
                                    checked={checked}
                                    disabled={!canEdit || busy}
                                    onChange={(next) =>
                                      edit((current) => ({
                                        ...current,
                                        includedTaskIds: next
                                          ? [...current.includedTaskIds.filter((id) => id !== paper.taskId), paper.taskId]
                                          : current.includedTaskIds.filter((id) => id !== paper.taskId),
                                      }))
                                    }
                                  />
                                </Td>
                              </Tr>
                            )
                          })}
                        </tbody>
                      </Table>
                      {detail.papers.length === 0 && <ListMessage dense>Keine Arbeitspapiere.</ListMessage>}
                    </ScrollArea>
                  </section>
                </div>
              </div>
            </>
          )}
        </MainPane>
      </Split>
    </Screen>
  )
}
