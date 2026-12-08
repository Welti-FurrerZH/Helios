import { useQuery, useQueryClient } from '@tanstack/react-query'
import { type FormEvent, useEffect, useEffectEvent, useId, useMemo, useState } from 'react'
import {
  Banner,
  BannerAction,
  Bar,
  Checkbox,
  Label,
  ListMessage,
  Screen,
  ScreenTitle,
  ScrollArea,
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
import { addressApi, addressOptionsByIdsQueryKey } from '../../address/addresses/addressApi'
import { useAuth } from '../../auth/authContext'
import { customerApi, customerOptionsByIdsQueryKey } from '../../customer/customers/customerApi'
import { formatDossierNumber } from '../../project/dossiers/dossierApi'
import { departmentsApi } from '../../systemadmin/departments/departmentsApi'
import {
  fetchPaperPrint,
  type OrderSlipSearch,
  paperListApi,
  paperListCapabilitiesQueryKey,
  paperListLimits,
  type PaperPrintKind,
  paperPrintListQueryKey,
  type PaperTaskRow,
} from './paperListApi'
import { addressLineOf, distinctIds, formatPaperTime, isIsoDate, paperDepartmentsQueryKey, schedulingDepartments } from './paperListFormat'
import { refreshAfterPaperChange } from './paperListRefresh'
import { PaperPdfBanner } from './PaperPdfBanner'
import { usePaperPdf } from './usePaperPdf'

// Gemeinsamer Aufbau der Masken «Materialschein drucken» und «Auftragsscheine drucken» (Entwurf
// «Materialschein» 2.2, 2.4, 2.5). Wie im Original: Werkzeugleiste «Aktualisieren», «Drucken» (Ctrl+P),
// «Druckvorschau»; Filterzeile «Kopie», bei den Auftragsscheinen «nicht disponierte Auftragsscheine»,
// «Datum (Von)» und der Bereich; darunter die Liste über die ganze Breite mit dem Haken je Zeile.
// Gedruckt werden alle angehakten Etappen in der Reihenfolge der Liste als ein PDF in einem neuen
// Reiter. Die Vorschau ändert nichts; erst «Drucken» vermerkt den Status (V-03) und verlangt das
// Änderungsrecht der Maske.
//
// Abweichungen vom Original (Entwurf 9): das Datum ist Pflicht (Vorgabe heute, F-Ms-10) und die Liste
// lädt beim Öffnen gleich diesen Tag; die Auswahl «Sparte» entfällt (im Original ohne Wirkung, W-Ms-04);
// der Bereich bietet nur Dispositionsbereiche an (An-06); höchstens 500 Zeilen und 100 Etappen je Druck.

export interface PaperPrintScreenConfig {
  kind: PaperPrintKind
  /** Titel der Maske wie im Menü. */
  title: string
  viewPermission: string
  editPermission: string
  /** Titel des neuen Reiters, solange das PDF entsteht. */
  paperTitle: string
  /** Buchstabe vor der Arbeitsschrittnr.: «M3» (Materialschein) bzw. «A3» (Auftragsschein). */
  taskPrefix: 'M' | 'A'
  /** Kästchen «nicht disponierte Auftragsscheine». */
  hasNotScheduled: boolean
  /** Spalte nach dem Datum: «gedruckt» (Materialschein, L-08) oder «Zeit (Start)» (Auftragsschein). */
  extraColumn: 'printed' | 'time'
  /** Der Bereich ist mit dem eigenen vorbelegt und für Nicht-Administratoren gesperrt (L-12). */
  usesOwnDepartment: boolean
  /** Hinweis am Kästchen «Kopie». */
  copyHint: string
  /** Text der leeren Liste. */
  emptyText: string
}

const sameSearch = (left: OrderSlipSearch, right: OrderSlipSearch) =>
  left.date === right.date && left.departmentId === right.departmentId && left.copy === right.copy && left.notScheduled === right.notScheduled

/** Hinweis, wenn die Tagesliste abgeschnitten ist (L-13). */
const truncatedNotice = `Mehr als ${paperListLimits.maxDayRows} Treffer; bitte einen Bereich wählen.`

export function PaperPrintScreen({ active, config }: { active: boolean; config: PaperPrintScreenConfig }) {
  const uid = useId()
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  const canView = hasPermission(config.viewPermission)
  const canPrint = canView && hasPermission(config.editPermission)
  const [today] = useState(todayIso)

  // ---- Filterzeile --------------------------------------------------------------------------------

  const [copy, setCopy] = useState(false)
  const [notScheduled, setNotScheduled] = useState(false)
  const [date, setDate] = useState(today)
  /** `null`: noch nicht gewählt, es gilt der eigene Bereich (nur «Auftragsscheine drucken»). */
  const [departmentChoice, setDepartmentChoice] = useState<string | null>(null)
  const [filterError, setFilterError] = useState<string | null>(null)
  /** Geladen wird, was zuletzt mit «Aktualisieren» bestätigt wurde; `null` = der heutige Tag beim Öffnen. */
  const [applied, setApplied] = useState<OrderSlipSearch | null>(null)

  const capabilitiesQuery = useQuery({
    queryKey: paperListCapabilitiesQueryKey,
    queryFn: () => paperListApi.capabilities(),
    enabled: canView && config.usesOwnDepartment,
    staleTime: 5 * 60_000,
    retry: false,
  })
  const capabilities = config.usesOwnDepartment ? capabilitiesQuery.data : undefined
  const capabilitiesSettled = !config.usesOwnDepartment || capabilitiesQuery.isSuccess || capabilitiesQuery.isError
  const ownDepartmentId = capabilities?.ownDepartmentId ?? ''
  const isDepartmentFixed = capabilities?.isDepartmentFixed === true && ownDepartmentId !== ''
  const departmentId = isDepartmentFixed ? ownDepartmentId : (departmentChoice ?? ownDepartmentId)

  const departmentQuery = useQuery({ queryKey: paperDepartmentsQueryKey, queryFn: () => departmentsApi.options(), enabled: canView, staleTime: 5 * 60_000 })
  const departments = useMemo(() => schedulingDepartments(departmentQuery.data ?? [], departmentId), [departmentQuery.data, departmentId])

  // ---- Liste --------------------------------------------------------------------------------------

  const defaultSearch = useMemo<OrderSlipSearch | null>(
    () => (capabilitiesSettled ? { date: today, departmentId: ownDepartmentId === '' ? null : ownDepartmentId, copy: false, notScheduled: false } : null),
    [capabilitiesSettled, today, ownDepartmentId],
  )
  const search = applied ?? defaultSearch

  const listQuery = useQuery({
    queryKey: paperPrintListQueryKey(config.kind, search),
    queryFn: () => {
      if (search === null) {
        return Promise.reject(new Error('Kein Tag gewählt.'))
      }
      return config.kind === 'delivery-notes' ? paperListApi.deliveryNoteTasks(search) : paperListApi.orderSlipTasks(search)
    },
    enabled: search !== null && canView,
    // Die Liste wechselt nicht von selbst unter den gesetzten Haken; neu geladen wird mit «Aktualisieren» und nach dem Drucken.
    refetchOnWindowFocus: false,
    retry: false,
  })
  const list = listQuery.data
  const loadError = listQuery.error as ApiError | null
  const rows = useMemo(() => list?.rows ?? [], [list])
  const isLoading = listQuery.isFetching

  // Namen für die Spalte «Kunde»: Anschrift der Auftragsadresse, ohne Auftragsadresse der Name des
  // Debitors (Original: leer). Je ein gebündelter Aufruf für alle Zeilen.
  const addressIds = useMemo(() => distinctIds(rows.map((row) => row.customerAddressId)), [rows])
  const customerIds = useMemo(() => distinctIds(rows.map((row) => (row.customerAddressId === null ? row.customerId : null))), [rows])
  const addressQuery = useQuery({
    queryKey: addressOptionsByIdsQueryKey(addressIds),
    queryFn: () => addressApi.optionsByIds(addressIds),
    enabled: addressIds.length > 0,
    staleTime: 5 * 60_000,
  })
  const customerQuery = useQuery({
    queryKey: customerOptionsByIdsQueryKey(customerIds),
    queryFn: () => customerApi.optionsByIds(customerIds),
    enabled: customerIds.length > 0,
    staleTime: 5 * 60_000,
  })
  const addressLines = useMemo(() => new Map((addressQuery.data ?? []).map((address) => [address.id, addressLineOf(address)])), [addressQuery.data])
  const customerNames = useMemo(() => new Map((customerQuery.data ?? []).map((customer) => [customer.id, customer.name])), [customerQuery.data])
  const namesFailed = addressQuery.isError || customerQuery.isError
  const customerText = (row: PaperTaskRow) =>
    row.customerAddressId !== null ? (addressLines.get(row.customerAddressId) ?? '') : row.customerId !== null ? (customerNames.get(row.customerId) ?? '') : ''

  // ---- Haken --------------------------------------------------------------------------------------

  const [checked, setChecked] = useState<ReadonlySet<string>>(() => new Set())
  // Gezählt und gedruckt wird nur, was die Liste gerade zeigt, in ihrer Reihenfolge.
  const checkedRows = useMemo(() => rows.filter((row) => checked.has(row.taskId)), [rows, checked])
  const allChecked = rows.length > 0 && checkedRows.length === rows.length

  const toggle = (taskId: string, on: boolean) => {
    setChecked((current) => {
      const next = new Set(current)
      if (on) {
        next.add(taskId)
      } else {
        next.delete(taskId)
      }
      return next
    })
  }
  const toggleAll = (on: boolean) => setChecked(on ? new Set(rows.map((row) => row.taskId)) : new Set())

  // ---- Aktionen -----------------------------------------------------------------------------------

  const pdf = usePaperPdf()
  const [printError, setPrintError] = useState<string | null>(null)
  const busy = pdf.busy

  const { refetch } = listQuery
  const onRefresh = () => {
    if (!canView || busy) {
      return
    }
    if (!isIsoDate(date)) {
      setFilterError('Bitte das Datum (Von) eingeben.')
      return
    }
    setFilterError(null)
    setPrintError(null)
    pdf.reset()
    setChecked(new Set())
    const next: OrderSlipSearch = { date, departmentId: departmentId === '' ? null : departmentId, copy, notScheduled: config.hasNotScheduled && notScheduled }
    if (search !== null && sameSearch(search, next)) {
      void refetch()
    } else {
      setApplied(next)
    }
  }

  const onSubmit = (event: FormEvent) => {
    event.preventDefault()
    onRefresh()
  }

  /** Erzeugt das PDF der angehakten Etappen; muss im Klick laufen, damit der Browser den neuen Reiter zulässt. */
  const print = (markPrinted: boolean) => {
    if (busy || checkedRows.length === 0 || (markPrinted && !canPrint)) {
      return
    }
    if (checkedRows.length > paperListLimits.maxPrintTasks) {
      setPrintError(`Ein Druck umfasst höchstens ${paperListLimits.maxPrintTasks} Bestellungen; angehakt sind ${checkedRows.length}.`)
      return
    }
    setPrintError(null)
    const taskIds = checkedRows.map((row) => row.taskId)
    const orderIds = new Set(checkedRows.map((row) => row.orderId))
    pdf.start({
      title: config.paperTitle,
      marked: markPrinted,
      fetch: () => fetchPaperPrint(config.kind, taskIds, markPrinted),
      onCreated: markPrinted
        ? () => {
            // Der Vermerk hat Status geändert: die Listen neu laden, ebenso die offenen Etappen dieser Aufträge.
            setChecked(new Set())
            refreshAfterPaperChange(queryClient, orderIds)
          }
        : undefined,
    })
  }

  // Ctrl+P druckt wie im Original – nur in der sichtbaren Maske. Ohne Änderungsrecht zeigt es die Vorschau.
  const onPrintShortcut = useEffectEvent(() => print(canPrint))
  useEffect(() => {
    if (!active) {
      return undefined
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && !event.altKey && event.key.toLowerCase() === 'p') {
        event.preventDefault()
        onPrintShortcut()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active])

  // ---- Ausgabe ------------------------------------------------------------------------------------

  const nothingChecked = checkedRows.length === 0
  const printTitle = nothingChecked ? 'Bitte zuerst mindestens eine Zeile anhaken' : undefined
  const notices = list === undefined ? [] : [...(list.isTruncated && !list.warnings.some((warning) => warning.includes('Mehr als')) ? [truncatedNotice] : []), ...list.warnings]
  const countText = rows.length === 0 ? '' : `${checkedRows.length} von ${rows.length} angehakt`
  const showStatus = canView && (!canPrint || countText !== '')

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>{config.title}</ScreenTitle>
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={!canView || isLoading || busy}>
          {isLoading ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        <ToolbarSeparator />
        {canPrint && (
          <ToolbarButton icon="print" onClick={() => print(true)} disabled={nothingChecked || busy} title={printTitle ?? 'Drucken (Ctrl+P)'}>
            {pdf.busyMarked ? 'Druckt …' : 'Drucken'}
          </ToolbarButton>
        )}
        <ToolbarButton icon="preview" onClick={() => print(false)} disabled={!canView || nothingChecked || busy} title={printTitle}>
          {busy && !pdf.busyMarked ? 'Erstellt …' : 'Druckvorschau'}
        </ToolbarButton>
        {showStatus && (
          <ToolbarStatus icon={canPrint ? undefined : 'lock'}>
            {canPrint ? countText : countText === '' ? 'Nur Lesen' : `Nur Lesen · ${countText}`}
          </ToolbarStatus>
        )}
      </Toolbar>

      <Bar as="form" onSubmit={onSubmit} noValidate>
        <div className="flex min-w-0 flex-1 flex-wrap items-center gap-x-5 gap-y-2">
          <Checkbox fieldHeight checked={copy} disabled={!canView} title={config.copyHint} onChange={(value) => setCopy(value)}>
            Kopie
          </Checkbox>
          {config.hasNotScheduled && (
            <Checkbox
              fieldHeight
              checked={notScheduled}
              disabled={!canView}
              title="Bestellungen ohne Zuteilung, die noch nicht disponiert sind"
              onChange={(value) => setNotScheduled(value)}
            >
              nicht disponierte Auftragsscheine
            </Checkbox>
          )}
          <div className="flex shrink-0 items-center gap-2">
            <Label htmlFor={`${uid}-date`}>Datum (Von)</Label>
            <TextInput
              id={`${uid}-date`}
              type="date"
              className="w-40"
              aria-required="true"
              invalid={filterError !== null}
              disabled={!canView}
              value={date}
              onChange={(event) => setDate(event.target.value)}
            />
          </div>
          <div className="flex min-w-0 items-center gap-2">
            <Label htmlFor={`${uid}-department`}>Bereich</Label>
            <Select
              id={`${uid}-department`}
              className="w-72 max-w-full"
              disabled={!canView || isDepartmentFixed}
              title={isDepartmentFixed ? 'Es gilt der eigene Bereich; einen anderen wählt nur ein Administrator.' : undefined}
              value={departmentId}
              onChange={(event) => setDepartmentChoice(event.target.value)}
            >
              <option value="">(alle)</option>
              {departments.map((department) => (
                <option key={department.id} value={department.id}>
                  {department.name}
                </option>
              ))}
            </Select>
          </div>
        </div>
        <button type="submit" hidden disabled={!canView} />
      </Bar>

      {!canView && (
        <Banner tone="neutral" role="status">
          <p className="font-medium">Für die Maske «{config.title}» fehlt das Leserecht.</p>
        </Banner>
      )}
      {/* Nur wenn gar kein eigener Bereich vorliegt: Nach einem fehlgeschlagenen Auffrischen gilt der zuletzt gelesene weiter. */}
      {capabilitiesQuery.isError && capabilities === undefined && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => void capabilitiesQuery.refetch()}>Erneut laden</BannerAction>}>
          <p className="font-medium">Der eigene Bereich konnte nicht gelesen werden: {capabilitiesQuery.error.message}</p>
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
      {notices.length > 0 && (
        <Banner tone="warning" role="status">
          {notices.map((notice, index) => (
            <p key={`${index}-${notice}`} className={index === 0 ? 'font-medium' : 'text-xs'}>
              {notice}
            </p>
          ))}
        </Banner>
      )}
      {namesFailed && (
        <Banner
          tone="warning"
          role="status"
          action={
            <BannerAction
              onClick={() => {
                void addressQuery.refetch()
                void customerQuery.refetch()
              }}
            >
              Erneut laden
            </BannerAction>
          }
        >
          <p className="font-medium">Die Namen der Spalte «Kunde» konnten nicht geladen werden.</p>
        </Banner>
      )}
      {printError !== null && (
        <Banner tone="error" role="alert" action={<BannerAction onClick={() => setPrintError(null)}>Schliessen</BannerAction>}>
          <p className="font-medium">{printError}</p>
        </Banner>
      )}
      <PaperPdfBanner created={pdf.created} error={pdf.error} onClose={pdf.reset} />

      <ScrollArea>
        <Table dense singleLine className="min-w-[52rem]">
          <TableHead>
            <tr>
              <Th className="w-10">
                <Checkbox
                  aria-label="Alle Zeilen der Liste anhaken"
                  title="Alle anhaken"
                  checked={allChecked}
                  indeterminate={checkedRows.length > 0 && !allChecked}
                  disabled={rows.length === 0 || busy}
                  onChange={toggleAll}
                />
              </Th>
              <Th className="w-28">Dossier-Nr.</Th>
              <Th className="w-24">Auftr.-Nr.</Th>
              <Th className="w-32">Arbeitsschrittnr.</Th>
              <Th className="w-24">Datum (Von)</Th>
              {config.extraColumn === 'time' ? <Th className="w-24">Zeit (Start)</Th> : <Th className="w-20">gedruckt</Th>}
              <Th>Kunde</Th>
            </tr>
          </TableHead>
          <tbody>
            {rows.map((row) => {
              const isChecked = checked.has(row.taskId)
              const paperNumber = `${formatOrderNumber(row.orderNumber)}-${config.taskPrefix}${row.taskNumber}`
              return (
                <Tr key={row.taskId} selected={isChecked} focusable={!busy} onClick={busy ? undefined : () => toggle(row.taskId, !isChecked)}>
                  <Td>
                    <Checkbox
                      aria-label={`${paperNumber} anhaken`}
                      checked={isChecked}
                      disabled={busy}
                      onClick={(event) => event.stopPropagation()}
                      onChange={(on) => toggle(row.taskId, on)}
                    />
                  </Td>
                  <Td className="tabular-nums">{formatDossierNumber(row.dossierNumber)}</Td>
                  <Td className="tabular-nums">{formatOrderNumber(row.orderNumber)}</Td>
                  <Td className="tabular-nums">
                    {config.taskPrefix}
                    {row.taskNumber}
                  </Td>
                  <Td className="tabular-nums">{formatDate(row.dateFrom)}</Td>
                  {config.extraColumn === 'time' ? <Td className="tabular-nums">{formatPaperTime(row.depotTimeFrom)}</Td> : <Td>{row.isPrinted ? 'Ja' : 'Nein'}</Td>}
                  <Td>{customerText(row)}</Td>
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
        {canView && !isLoading && loadError === null && list !== undefined && rows.length === 0 && <ListMessage dense>{config.emptyText}</ListMessage>}
      </ScrollArea>
    </Screen>
  )
}
