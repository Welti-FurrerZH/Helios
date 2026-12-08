import { useMutation, useQuery } from '@tanstack/react-query'
import { type FormEvent, type JSX, type ReactNode, useEffect, useId, useMemo, useRef, useState } from 'react'
import {
  Banner,
  Button,
  Chip,
  Dialog,
  DialogActions,
  Field,
  FieldHint,
  FormGrid,
  ResultItem,
  ResultList,
  ResultMessage,
  SearchInput,
  Select,
  TextInput,
} from '../../../components/ui'
import type { ApiError } from '../../../lib/api'
import { formatDate, todayIso } from '../../../lib/format'
import { useAuth } from '../../auth/authContext'
import { customerApi, customerOptionsQueryKey } from '../../customer/customers/customerApi'
import { itemGroupApi, itemGroupOptionsQueryKey } from '../../item/groups/itemGroupApi'
import { itemApi, itemOptionsQueryKey } from '../../item/items/itemApi'
import { departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { locationDetailQueryKey, structureApi } from '../structure/structureApi'
import {
  fetchWarehouseList,
  listRangeError,
  parseOrderNumber,
  parseTaskNumber,
  type WarehouseListFilter,
  type WarehouseListInfo,
  type WarehouseListKind,
  type WarehouseListOptions,
  type WarehouseListPdf,
  warehouseLists,
  warehousePrintApi,
  warehousePrintOptionsQueryKey,
  warehousePrintPermission,
  warehousePrintQueryKey,
} from './printApi'

// «Drucken» der Maske «Lager» (Original `frmStock` → Reportauswahl, Entwurf «Lager» 8.4 «L6», Paket
// LD): erster Dialog «Wählen Sie einen Report aus» mit den Listen in der Reihenfolge des Originals,
// zweiter Dialog mit den Angaben der gewählten Liste. Die Liste entsteht als PDF und öffnet sich in
// einem neuen Reiter; Drucken ändert nichts.
//
// Felder in der Reihenfolge der Dialoge des Originals: Lagerjournal Datum, Bereich, Artikelgruppe,
// Artikel, Kunde, Auftrags-Nr./Schein-Nr. (`dlgWarehouseJournal`); Kontoblatt Datum, Artikelgruppe,
// Artikel, ohne Bereich (`dlgWarehouseItemAccount`, firmenweit); Bestelllisten Bereich, Datum
// (`dlgWarehouseRentitemPerDay`).
//
// Abweichungen: Auftrags-Nr. nur mit Schein-Nr.; im Lagerjournal filtert der Bereich die Zeilen
// (ohne Administratorrecht stets der eigene); die Artikelgruppe des Kontoblatts grenzt die
// Artikelsuche nach der Gruppe ein (Original: nach ihrer Gruppenart); das Kontoblatt verlangt einen
// Artikel; Etiketten aus dem gewählten Ort der Struktur, ohne QR-Code (folgt mit VL-5).

/** So lange bleibt ein erzeugtes PDF nach dem Schliessen des Dialogs erreichbar (der neue Reiter lädt es noch). */
const revokeDelayMs = 60_000

const departmentOptionsParams = { includeDeleted: false } as const

interface Choice {
  id: string
  label: string
}

interface ListForm {
  from: string
  to: string
  valueDate: string
  itemGroupId: string
  item: Choice | null
  customer: Choice | null
  orderText: string
  taskText: string
  /** `null`: noch nicht gewählt, es gilt der eigene Bereich. */
  departmentId: string | null
}

interface CreatedPdf extends WarehouseListPdf {
  url: string
  title: string
  /** Der neue Reiter zeigt das PDF; sonst blockierte der Browser ihn und der Dialog bietet «PDF öffnen». */
  shown: boolean
}

function emptyForm(): ListForm {
  const today = todayIso()
  return { from: today, to: today, valueDate: '', itemGroupId: '', item: null, customer: null, orderText: '', taskText: '', departmentId: null }
}

/** Das Kontoblatt ist firmenweit wie im Original; den Bereich werten Lagerjournal und Bestelllisten aus. */
const usesDepartment = (list: WarehouseListInfo) => list.form === 'journal' || list.form === 'demand'

/** Angaben der Liste für den Server, oder die erste Meldung, die das Drucken verhindert. */
function requestOf(list: WarehouseListInfo, form: ListForm, options: WarehouseListOptions, department: string, locationId: string | undefined): WarehouseListFilter | string {
  const filter: WarehouseListFilter = {}
  if (list.form === 'journal' || list.form === 'account' || list.form === 'demand') {
    const rangeError = listRangeError(form.from, form.to, options.maxRangeDays)
    if (rangeError !== undefined) {
      return rangeError
    }
    filter.from = form.from
    filter.to = form.to
    if (usesDepartment(list) && options.canChooseDepartment && department !== '') {
      filter.departmentId = department
    }
  }

  switch (list.form) {
    case 'journal': {
      const order = parseOrderNumber(form.orderText)
      const task = parseTaskNumber(form.taskText)
      if (order === null) {
        return 'Die Auftrags-Nr. ist unlesbar (z. B. 300-00001).'
      }
      if (task === null) {
        return 'Die Schein-Nr. ist unlesbar (z. B. 2 oder M2).'
      }
      if ((order === undefined) !== (task === undefined)) {
        return order === undefined ? 'Bitte zur Schein-Nr. auch die Auftrags-Nr. angeben.' : 'Bitte zur Auftrags-Nr. auch die Schein-Nr. angeben.'
      }
      if (order !== undefined && task !== undefined) {
        filter.orderNumber = order
        filter.taskNumber = task
      }
      if (form.itemGroupId !== '') {
        filter.itemGroupId = form.itemGroupId
      }
      if (form.item !== null) {
        filter.itemId = form.item.id
      }
      if (form.customer !== null) {
        filter.customerId = form.customer.id
      }
      return filter
    }
    case 'account':
      if (form.item === null) {
        return 'Bitte einen Artikel wählen.'
      }
      filter.itemId = form.item.id
      return filter
    case 'stock':
      return form.valueDate === '' ? filter : { valueDate: form.valueDate }
    case 'demand':
      if (!options.demandAvailable) {
        return 'Die Bestellungen des Auftrags sind nicht angeschlossen.'
      }
      return options.canChooseDepartment && department === '' ? 'Bitte einen Bereich wählen.' : filter
    case 'labels':
      return locationId === undefined || locationId === '' ? 'Bitte zuerst in der Struktur einen Ort wählen.' : { locationId }
  }
}

export function WarehousePrintDialog(props: { open: boolean; onClose: () => void; locationId?: string }): JSX.Element {
  // Jedes Öffnen beginnt neu (Auswahl, Angaben, erzeugte PDFs).
  return props.open ? <PrintFlow onClose={props.onClose} locationId={props.locationId} /> : <></>
}

function PrintFlow({ onClose, locationId }: { onClose: () => void; locationId: string | undefined }) {
  const listId = useId()
  const { hasPermission } = useAuth()
  const allowed = hasPermission(warehousePrintPermission)
  const [kind, setKind] = useState<WarehouseListKind>(warehouseLists[0]?.kind ?? 1)
  const [step, setStep] = useState<'choose' | 'form'>('choose')
  const [form, setForm] = useState<ListForm>(emptyForm)
  const [submitted, setSubmitted] = useState(false)
  const [created, setCreated] = useState<CreatedPdf | null>(null)
  const urls = useRef<string[]>([])
  const target = useRef<Window | null>(null)
  const list = warehouseLists.find((entry) => entry.kind === kind)

  const options = useQuery({
    queryKey: warehousePrintOptionsQueryKey,
    queryFn: () => warehousePrintApi.options(),
    enabled: allowed,
    staleTime: 5 * 60_000,
  })

  useEffect(
    () => () => {
      const pending = urls.current
      window.setTimeout(() => pending.forEach((url) => URL.revokeObjectURL(url)), revokeDelayMs)
    },
    [],
  )

  const build = useMutation<WarehouseListPdf, ApiError, { kind: WarehouseListKind; filter: WarehouseListFilter; title: string }>({
    mutationKey: [...warehousePrintQueryKey, 'build'],
    mutationFn: (job) => fetchWarehouseList(job.kind, job.filter),
    onSuccess: (pdf, job) => {
      const url = URL.createObjectURL(pdf.blob)
      urls.current.push(url)
      const tab = target.current
      const shown = tab !== null && !tab.closed
      if (shown) {
        tab.location.href = url
      }
      target.current = null
      setCreated({ ...pdf, url, shown, title: job.title })
    },
    onError: () => {
      target.current?.close()
      target.current = null
    },
  })
  const busy = build.isPending
  const settings = options.data
  const department = form.departmentId ?? settings?.departmentId ?? ''
  const problem = list === undefined || settings === undefined ? 'Die Vorgaben werden geladen …' : requestOf(list, form, settings, department, locationId)

  const reset = () => {
    setCreated(null)
    build.reset()
  }

  const change = (patch: Partial<ListForm>) => {
    setForm((current) => ({ ...current, ...patch }))
    reset()
  }

  /** Startet die Erzeugung; muss im Klick laufen, damit der Browser den neuen Reiter zulässt. */
  const print = (event: FormEvent) => {
    event.preventDefault()
    setSubmitted(true)
    if (busy || list === undefined || typeof problem === 'string') {
      return
    }
    setCreated(null)
    const opened = window.open('', '_blank')
    if (opened !== null) {
      opened.document.title = list.title
      opened.document.body.textContent = 'PDF wird erstellt …'
    }
    target.current = opened
    build.mutate({ kind: list.kind, filter: problem, title: list.title })
  }

  const onOpen = () => {
    if (created !== null) {
      window.open(created.url, '_blank')
    }
  }

  const onDownload = () => {
    if (created === null) {
      return
    }
    const link = document.createElement('a')
    link.href = created.url
    link.download = created.fileName
    document.body.append(link)
    link.click()
    link.remove()
  }

  if (step === 'choose' || list === undefined) {
    return (
      <Dialog title="Wählen Sie einen Report aus" size="sm" onClose={onClose}>
        <div className="flex flex-col gap-3.5">
          {allowed ? (
            <Field label="Liste" htmlFor={listId} layout="stacked">
              <Select id={listId} autoFocus value={kind} onChange={(event) => setKind(Number(event.target.value) as WarehouseListKind)}>
                {warehouseLists.map((entry) => (
                  <option key={entry.kind} value={entry.kind}>
                    {entry.title}
                  </option>
                ))}
              </Select>
            </Field>
          ) : (
            <Banner tone="warning" role="status" card>
              <p className="font-medium">Für die Listen des Lagers fehlt das Leserecht des Lagers.</p>
            </Banner>
          )}
        </div>
        <DialogActions>
          <Button onClick={onClose}>Abbrechen</Button>
          <Button
            variant="primary"
            disabled={!allowed}
            onClick={() => {
              setForm(emptyForm())
              setSubmitted(false)
              reset()
              setStep('form')
            }}
          >
            OK
          </Button>
        </DialogActions>
      </Dialog>
    )
  }

  return (
    <Dialog title={list.dialogTitle} size={list.form === 'journal' ? 'lg' : 'md'} dismissible={!busy} onClose={onClose}>
      <form onSubmit={print} noValidate className="flex flex-col gap-3.5">
        {options.error && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">Die Vorgaben der Listen konnten nicht geladen werden: {(options.error as Error).message}</p>
          </Banner>
        )}

        <FormGrid as="fieldset" disabled={busy} className="grid-cols-[8.5rem_1fr] items-center">
          {list.form === 'demand' && settings !== undefined && (
            <DepartmentField settings={settings} value={department} allowAll={false} onChange={(departmentId) => change({ departmentId })} />
          )}
          {(list.form === 'journal' || list.form === 'account' || list.form === 'demand') && (
            <RangeFields label={list.form === 'demand' ? 'Datum' : 'Datum von'} from={form.from} to={form.to} onChange={change} />
          )}
          {list.form === 'stock' && (
            <StockFields valueDate={form.valueDate} onChange={change} />
          )}
          {list.form === 'journal' && settings !== undefined && (
            <DepartmentField settings={settings} value={department} allowAll onChange={(departmentId) => change({ departmentId })} />
          )}
          {(list.form === 'journal' || list.form === 'account') && (
            <>
              <GroupField value={form.itemGroupId} onChange={(itemGroupId) => change({ itemGroupId, item: null })} />
              <ItemField
                value={form.item}
                groupId={form.itemGroupId !== '' ? form.itemGroupId : undefined}
                required={list.form === 'account'}
                onChange={(item) => change({ item })}
              />
            </>
          )}
          {list.form === 'journal' && (
            <>
              <CustomerField value={form.customer} onChange={(customer) => change({ customer })} />
              <OrderFields orderText={form.orderText} taskText={form.taskText} onChange={change} />
            </>
          )}
          {list.form === 'labels' && <LabelLocation locationId={locationId} maxLabels={settings?.maxLabels} />}
        </FormGrid>

        {list.form === 'demand' && settings !== undefined && !settings.demandAvailable && (
          <Banner tone="warning" role="status" card>
            <p className="font-medium">Die Bestellungen des Auftrags sind nicht angeschlossen; die Liste lässt sich nicht drucken.</p>
          </Banner>
        )}

        {submitted && typeof problem === 'string' && (
          <FieldHint tone="error" role="alert" className="mt-0">
            {problem}
          </FieldHint>
        )}

        <FieldHint className="mt-0">Das PDF öffnet sich in einem neuen Reiter des Browsers.</FieldHint>

        {build.error && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{build.error.message}</p>
            {build.error.details.length > 1 && (
              <ul className="mt-1 list-inside list-disc text-xs">
                {build.error.details.map((detail) => (
                  <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
                ))}
              </ul>
            )}
          </Banner>
        )}

        {created !== null && (
          <Banner tone="success" role="status" card>
            <p className="font-medium">
              {created.title}: {created.fileName} ({created.pageCount} {created.pageCount === 1 ? 'Seite' : 'Seiten'})
            </p>
            {!created.shown && <p className="mt-1 text-xs">Der Browser hat den neuen Reiter blockiert: «PDF öffnen» zeigt das PDF.</p>}
          </Banner>
        )}

        <DialogActions>
          <Button
            className="mr-auto"
            disabled={busy}
            onClick={() => {
              reset()
              setStep('choose')
            }}
          >
            Zurück
          </Button>
          {created !== null && (
            <>
              <Button onClick={onOpen}>PDF öffnen</Button>
              <Button onClick={onDownload}>Herunterladen</Button>
            </>
          )}
          <Button onClick={onClose} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" icon="print" disabled={busy || settings === undefined}>
            {busy ? 'Erstellt …' : 'Drucken'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}

function RangeFields({ label, from, to, onChange }: { label: string; from: string; to: string; onChange: (patch: Partial<ListForm>) => void }) {
  const fromId = useId()
  const toId = useId()
  return (
    <Field label={label} htmlFor={fromId}>
      <div className="flex flex-wrap items-center gap-2">
        <TextInput id={fromId} type="date" className="w-40" autoFocus required value={from} onChange={(event) => onChange({ from: event.target.value })} />
        <label htmlFor={toId} className="text-sm">
          bis
        </label>
        <TextInput id={toId} type="date" className="w-40" required min={from || undefined} value={to} onChange={(event) => onChange({ to: event.target.value })} />
      </div>
    </Field>
  )
}

function StockFields({ valueDate, onChange }: { valueDate: string; onChange: (patch: Partial<ListForm>) => void }) {
  const id = useId()
  return (
    <Field
      label="Stichtag"
      htmlFor={id}
      hint={valueDate === '' ? 'Leer: heutiger Bestand mit Summe des Journals.' : `Bestand am Ende des ${formatDate(valueDate)}.`}
    >
      <TextInput id={id} type="date" className="w-40" autoFocus max={todayIso()} value={valueDate} onChange={(event) => onChange({ valueDate: event.target.value })} />
    </Field>
  )
}

function GroupField({ value, onChange }: { value: string; onChange: (groupId: string) => void }) {
  const id = useId()
  const groups = useQuery({ queryKey: itemGroupOptionsQueryKey(), queryFn: () => itemGroupApi.options(), staleTime: 5 * 60_000 })
  const sorted = useMemo(
    () => [...(groups.data ?? [])].sort((a, b) => a.typeNumber - b.typeNumber || a.sortOrder - b.sortOrder || a.name.localeCompare(b.name, 'de-CH')),
    [groups.data],
  )
  return (
    <Field label="Artikelgruppe" htmlFor={id} error={groups.error ? 'Die Artikelgruppen konnten nicht geladen werden.' : undefined}>
      <Select id={id} className="w-72" value={value} disabled={groups.isPending} onChange={(event) => onChange(event.target.value)}>
        <option value="">(alle Gruppen)</option>
        {sorted.map((group) => (
          <option key={group.id} value={group.id}>
            {group.number === '' ? group.name : `${group.number} ${group.name}`}
          </option>
        ))}
      </Select>
    </Field>
  )
}

/** Einzelwahl über eine Suche: gewählt als Marke, sonst Suchfeld mit Trefferliste. */
function SearchChoice({
  label,
  value,
  placeholder,
  emptyHint,
  required,
  onChange,
  results,
}: {
  label: string
  value: Choice | null
  placeholder: string
  emptyHint: string
  required?: boolean
  onChange: (choice: Choice | null) => void
  results: (term: string, pick: (choice: Choice) => void) => ReactNode
}) {
  const id = useId()
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const start = () => setTerm(text.trim())

  if (value !== null) {
    return (
      <Field label={label} required={required}>
        <div>
          <Chip removeLabel={`${label} «${value.label}» entfernen`} onRemove={() => onChange(null)}>
            {value.label}
          </Chip>
        </div>
      </Field>
    )
  }

  return (
    <Field label={label} htmlFor={id} required={required} hint={term === '' ? emptyHint : undefined}>
      <div className="flex gap-2">
        <SearchInput
          id={id}
          className="w-72"
          placeholder={placeholder}
          value={text}
          onChange={(event) => setText(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
              event.preventDefault()
              start()
            }
          }}
        />
        <Button disabled={text.trim() === ''} onClick={start}>
          Suchen
        </Button>
      </div>
      {term !== '' &&
        results(term, (choice) => {
          onChange(choice)
          setText('')
          setTerm('')
        })}
    </Field>
  )
}

function ItemField(props: { value: Choice | null; groupId?: string; required: boolean; onChange: (item: Choice | null) => void }) {
  return (
    <SearchChoice
      label="Artikel"
      value={props.value}
      placeholder="Artikel-Nr. oder Bezeichnung"
      emptyHint={props.required ? 'Das Kontoblatt gilt für einen Artikel.' : 'Ohne Artikel: alle Artikel.'}
      required={props.required}
      onChange={props.onChange}
      results={(term, pick) => <ItemResults term={term} groupId={props.groupId} onPick={pick} />}
    />
  )
}

function ItemResults({ term, groupId, onPick }: { term: string; groupId?: string; onPick: (choice: Choice) => void }) {
  const filter = { search: term, groupId, includeInactive: true, includeHelperItems: true, pageSize: 20 }
  const { data, isFetching, error } = useQuery({ queryKey: itemOptionsQueryKey(filter), queryFn: () => itemApi.options(filter) })
  const hits = data?.items ?? []
  return (
    <ResultList className="mt-1.5">
      {isFetching && <ResultMessage>Sucht …</ResultMessage>}
      {error && <ResultMessage tone="error">{(error as Error).message}</ResultMessage>}
      {!isFetching && !error && hits.length === 0 && <ResultMessage>Kein Artikel gefunden.</ResultMessage>}
      {hits.map((hit) => (
        <ResultItem key={hit.id} detail={hit.number} onClick={() => onPick({ id: hit.id, label: `${hit.number} ${hit.name}`.trim() })}>
          {hit.name || '(ohne Bezeichnung)'}
        </ResultItem>
      ))}
    </ResultList>
  )
}

function CustomerField({ value, onChange }: { value: Choice | null; onChange: (customer: Choice | null) => void }) {
  return (
    <SearchChoice
      label="Kunde"
      value={value}
      placeholder="Name, Kunden-Nr., Adr.-Nr."
      emptyHint="Ohne Kunde: alle Kunden."
      onChange={onChange}
      results={(term, pick) => <CustomerResults term={term} onPick={pick} />}
    />
  )
}

function CustomerResults({ term, onPick }: { term: string; onPick: (choice: Choice) => void }) {
  const search = { search: term, includeInactive: true, includeBlocked: true, pageSize: 20 }
  const { data, isFetching, error } = useQuery({ queryKey: customerOptionsQueryKey(search), queryFn: () => customerApi.options(search) })
  const hits = data?.items ?? []
  return (
    <ResultList className="mt-1.5">
      {isFetching && <ResultMessage>Sucht …</ResultMessage>}
      {error && <ResultMessage tone="error">{(error as Error).message}</ResultMessage>}
      {!isFetching && !error && hits.length === 0 && <ResultMessage>Kein Kunde gefunden.</ResultMessage>}
      {hits.map((hit) => (
        <ResultItem key={hit.id} detail={`Nr. ${hit.number}`} onClick={() => onPick({ id: hit.id, label: hit.name || `Nr. ${hit.number}` })}>
          {hit.name || '(ohne Namen)'}
        </ResultItem>
      ))}
    </ResultList>
  )
}

function OrderFields({ orderText, taskText, onChange }: { orderText: string; taskText: string; onChange: (patch: Partial<ListForm>) => void }) {
  const orderId = useId()
  const taskId = useId()
  return (
    <Field label="Auftrags-Nr." htmlFor={orderId} hint="Auftrags-Nr. und Schein-Nr. nur zusammen.">
      <div className="flex flex-wrap items-center gap-2">
        <TextInput id={orderId} className="w-32" mono placeholder="300-00001" value={orderText} onChange={(event) => onChange({ orderText: event.target.value })} />
        <label htmlFor={taskId} className="text-sm">
          Schein-Nr.
        </label>
        <TextInput id={taskId} className="w-20" mono placeholder="M2" value={taskText} onChange={(event) => onChange({ taskText: event.target.value })} />
      </div>
    </Field>
  )
}

function DepartmentField({ settings, value, allowAll, onChange }: { settings: WarehouseListOptions; value: string; allowAll: boolean; onChange: (departmentId: string) => void }) {
  const id = useId()
  const departments = useQuery({
    queryKey: ['systemadmin', 'departments', 'options', departmentOptionsParams] as const,
    queryFn: () => departmentsApi.options(departmentOptionsParams),
    enabled: settings.canChooseDepartment,
    staleTime: 5 * 60_000,
  })

  if (!settings.canChooseDepartment) {
    return (
      <Field label="Bereich">
        <p className="text-sm text-ink-muted">Es gilt Ihr Bereich.</p>
      </Field>
    )
  }

  return (
    <Field label="Bereich" htmlFor={id} required={!allowAll} error={departments.error ? 'Die Bereiche konnten nicht geladen werden.' : undefined}>
      <Select id={id} className="w-72" value={value} disabled={departments.isPending} onChange={(event) => onChange(event.target.value)}>
        <option value="">{allowAll ? '(alle Bereiche)' : '(Bereich wählen)'}</option>
        {(departments.data ?? []).map((entry) => (
          <option key={entry.id} value={entry.id}>
            {entry.name}
          </option>
        ))}
      </Select>
    </Field>
  )
}

function LabelLocation({ locationId, maxLabels }: { locationId: string | undefined; maxLabels: number | undefined }) {
  const location = useQuery({
    queryKey: locationDetailQueryKey(locationId ?? ''),
    queryFn: () => structureApi.get(locationId ?? ''),
    enabled: locationId !== undefined && locationId !== '',
  })

  if (locationId === undefined || locationId === '') {
    return (
      <Field label="Ort">
        <p className="text-sm text-ink-muted">Kein Ort gewählt: bitte zuerst in der Struktur einen Ort wählen.</p>
      </Field>
    )
  }

  return (
    <Field
      label="Ort"
      hint={`Je Lagerfach unter diesem Ort ein Etikett mit dem Pfad${maxLabels === undefined ? '' : `, höchstens ${maxLabels}`}.`}
      error={location.error ? (location.error as Error).message : undefined}
    >
      <p className="font-mono text-sm tracking-wide">{location.isPending ? 'Lädt …' : (location.data?.path ?? '')}</p>
    </Field>
  )
}
