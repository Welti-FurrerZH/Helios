import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query'
import { type KeyboardEvent, type ReactNode, useEffect, useId, useMemo, useRef, useState } from 'react'
import { Badge, Bar, cx, ListMessage, Pager, SearchInput } from '../../../components/ui'
import { formatDate } from '../../../lib/format'
import { customerApi } from '../../customer/customers/customerApi'
import { invoiceApi } from './invoiceApi'
import { formatMoney } from './invoiceDrafts'
import { invoiceStatusLabel, kindLabel, statusTone, useInvoiceLabels } from './invoiceOptions'
import type { InvoiceHit } from './InvoiceSearchDialog'
import { type InvoiceListItem, type InvoicePage, invoicePageSize, type InvoiceSearchParams } from './invoiceTypes'

// Schnellsuche der Maske «Rechnung» über die ganze Breite unter der Werkzeugleiste (Vorbild
// `DossierQuickSearch`): Eine Zahl sucht die Rechnungs-Nr. – auch nur ihren Anfang –, ein Text den
// Kunden (Name oder Nummer über die Kundensuche, dann dessen Rechnungen). Die Treffer klappen unter
// dem Feld auf (Re.-Nr., Re.-Datum, Kunde, Rechnungsart, Betrag, Währung, Status; eine Zeile je
// Rechnung) mit Zähler und Blättern. Ausgelöst wird durch Tippen (ab zwei Zeichen, verzögert) und
// durch Enter; Enter öffnet einen einzigen Treffer gleich. Bedienung als Combobox wie im Dossier.
// Rechts in der Zeile steht `trailing` (das Blättern durch die Treffer der letzten Suche).
//
// Die aufklappende Trefferliste gibt es unter `components/ui` nicht; sie ist wie im Dossier hier
// gebaut, mit den benannten Werten.

const typingDelayMs = 300
const minTypedLength = 2

/** Spalten: Re.-Nr., Re.-Datum, Kunde, Rechnungsart, Betrag, Währung, Status. */
const columns = 'grid grid-cols-[6rem_6.5rem_minmax(0,1fr)_7rem_7.5rem_3.5rem_11rem] items-center gap-x-4 px-4'

/** So viele Kunden höchstens, wenn der Text einen Kunden sucht. */
const customerLimit = 50

const noItems: InvoiceListItem[] = []

/** Suchangaben aus dem Text: Zahl = Rechnungs-Nr., sonst die Kunden, die der Text trifft; `null` = kein Kunde gefunden. */
export async function quickParamsOf(text: string, base: Omit<InvoiceSearchParams, 'page' | 'pageSize'>): Promise<InvoiceSearchParams | null> {
  const value = text.trim()
  if (/^\d+$/.test(value)) {
    return { ...base, text: value, page: 1, pageSize: invoicePageSize }
  }
  const customers = await customerApi.options({ search: value, includeInactive: true, includeBlocked: true, pageSize: customerLimit })
  if (customers.items.length === 0) {
    return null
  }
  return { ...base, customerIds: customers.items.map((customer) => customer.id), page: 1, pageSize: invoicePageSize }
}

interface QuickResult {
  params: InvoiceSearchParams | null
  page: InvoicePage<InvoiceListItem> | null
}

interface Props {
  /** Feste Angaben jeder Schnellsuche (Bereich des Benutzers). */
  base: Omit<InvoiceSearchParams, 'page' | 'pageSize'>
  onPick: (hit: InvoiceHit) => boolean
  trailing?: ReactNode
}

export function InvoiceQuickSearch({ base, onPick, trailing }: Props) {
  const queryClient = useQueryClient()
  const listId = useId()
  const rootRef = useRef<HTMLDivElement>(null)
  const typingTimer = useRef<number | undefined>(undefined)
  const inputSeq = useRef(0)
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const [open, setOpen] = useState(false)
  const [page, setPage] = useState(1)
  const [active, setActive] = useState(-1)
  const { kinds, statuses } = useInvoiceLabels()

  const queryKey = useMemo(() => ['invoice', 'invoices', 'quick', base, term, page] as const, [base, term, page])
  const runQuery = async (value: string, pageNumber: number): Promise<QuickResult> => {
    const params = await quickParamsOf(value, base)
    if (params === null) {
      return { params: null, page: null }
    }
    const next = { ...params, page: pageNumber }
    return { params: next, page: await invoiceApi.search(next) }
  }
  const { data, isLoading, isFetching, isPlaceholderData, error } = useQuery({
    queryKey,
    queryFn: () => runQuery(term, page),
    enabled: open && term !== '',
    placeholderData: keepPreviousData,
  })
  const items = data?.page?.items ?? noItems
  const totalCount = data?.page?.totalCount ?? 0
  const totalPages = Math.max(1, data?.page?.totalPages ?? 1)
  const optionId = (index: number) => `${listId}-option-${index}`
  const activeItem = open && active >= 0 ? items[active] : undefined

  const close = () => {
    window.clearTimeout(typingTimer.current)
    setOpen(false)
    setActive(-1)
  }

  const search = (value: string) => {
    setTerm(value)
    setPage(1)
    setActive(-1)
    setOpen(value !== '')
  }

  const pick = (hit: InvoiceHit) => {
    if (onPick(hit)) {
      close()
    }
  }

  const pickRow = (index: number) => {
    const item = items[index]
    if (item === undefined || data?.params === null || data?.params === undefined || data.page === null || isPlaceholderData) {
      return
    }
    pick({ id: item.id, params: { ...data.params, page: 1 }, index: (page - 1) * invoicePageSize + index, total: data.page.totalCount })
  }

  const onType = (value: string) => {
    setText(value)
    inputSeq.current += 1
    window.clearTimeout(typingTimer.current)
    const trimmed = value.trim()
    if (trimmed.length < minTypedLength) {
      setOpen(false)
      setActive(-1)
      return
    }
    typingTimer.current = window.setTimeout(() => search(trimmed), typingDelayMs)
  }

  const onEnter = async () => {
    window.clearTimeout(typingTimer.current)
    if (activeItem !== undefined) {
      pickRow(active)
      return
    }
    const value = text.trim()
    if (value === '') {
      return
    }
    const seq = inputSeq.current
    search(value)
    try {
      const first = await queryClient.fetchQuery({ queryKey: ['invoice', 'invoices', 'quick', base, value, 1] as const, queryFn: () => runQuery(value, 1), staleTime: 30_000 })
      const only = first.page !== null && first.page.totalCount === 1 ? first.page.items[0] : undefined
      if (only !== undefined && first.params !== null && seq === inputSeq.current) {
        pick({ id: only.id, params: first.params, index: 0, total: 1 })
      }
    } catch {
      // Die Liste zeigt die Meldung: Sie führt dieselbe Abfrage.
    }
  }

  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'ArrowDown') {
      event.preventDefault()
      if (!open) {
        window.clearTimeout(typingTimer.current)
        search(text.trim())
      } else if (items.length > 0) {
        setActive((current) => Math.min(current + 1, items.length - 1))
      }
    } else if (event.key === 'ArrowUp') {
      if (open) {
        event.preventDefault()
        setActive((current) => Math.max(current - 1, -1))
      }
    } else if (event.key === 'Enter') {
      event.preventDefault()
      void onEnter()
    } else if (event.key === 'Escape' && open) {
      event.preventDefault()
      close()
    }
  }

  useEffect(() => {
    if (!open) {
      return
    }
    const onMouseDown = (event: MouseEvent) => {
      if (event.target instanceof Node && rootRef.current?.contains(event.target) === false) {
        window.clearTimeout(typingTimer.current)
        setOpen(false)
        setActive(-1)
      }
    }
    document.addEventListener('mousedown', onMouseDown)
    return () => document.removeEventListener('mousedown', onMouseDown)
  }, [open])

  useEffect(() => {
    if (active >= 0) {
      document.getElementById(`${listId}-option-${active}`)?.scrollIntoView({ block: 'nearest' })
    }
  }, [active, listId])

  useEffect(() => () => window.clearTimeout(typingTimer.current), [])

  const noCustomer = data !== undefined && data.params === null

  return (
    <Bar
      as="form"
      noValidate
      onSubmit={(event) => {
        event.preventDefault()
      }}
    >
      <div
        ref={rootRef}
        className="relative flex min-w-0 flex-1 items-center gap-2"
        onBlur={(event) => {
          if (!event.currentTarget.contains(event.relatedTarget)) {
            close()
          }
        }}
      >
        <SearchInput
          type="search"
          role="combobox"
          className="w-80"
          aria-label="Suche nach Rechnungs-Nr. oder Kunde"
          aria-expanded={open}
          aria-controls={open ? listId : undefined}
          aria-autocomplete="list"
          aria-haspopup="listbox"
          aria-activedescendant={activeItem !== undefined ? optionId(active) : undefined}
          autoComplete="off"
          placeholder="Rechnungs-Nr. oder Kunde"
          value={text}
          onChange={(event) => onType(event.target.value)}
          onKeyDown={onKeyDown}
        />

        {open && (
          <div
            className="absolute inset-x-0 top-full z-30 mt-1 max-w-5xl overflow-hidden rounded-card border border-line bg-surface-raised shadow-overlay"
            onMouseDown={(event) => event.preventDefault()}
          >
            <div aria-hidden="true" className={cx(columns, 'border-b border-line-strong bg-surface-muted py-2 text-xs font-semibold text-ink-muted')}>
              <span className="truncate">Re.-Nr.</span>
              <span className="truncate">Re.-Datum</span>
              <span className="truncate">Kunde</span>
              <span className="truncate">Rechnungsart</span>
              <span className="truncate text-right">Betrag</span>
              <span className="truncate">Währung</span>
              <span className="truncate">Status</span>
            </div>
            <div id={listId} role="listbox" aria-label="Gefundene Rechnungen" className="max-h-[min(26rem,calc(100dvh-22rem))] min-h-8 overflow-y-auto">
              {items.map((item, index) => {
                const isActive = index === active
                return (
                  <div
                    key={item.id}
                    id={optionId(index)}
                    role="option"
                    aria-selected={isActive}
                    className={cx(columns, 'cursor-pointer border-b border-line py-1.5 text-sm', isActive ? 'bg-brand-50' : 'hover:bg-surface-hover')}
                    onClick={() => pickRow(index)}
                  >
                    <span className="truncate tabular-nums">{item.number ?? 'Entwurf'}</span>
                    <span className="truncate tabular-nums">{item.invoiceDate === '' ? '' : formatDate(item.invoiceDate)}</span>
                    <span className="truncate">
                      {item.customerNumber !== null && <span className="mr-1.5 text-ink-subtle tabular-nums">{item.customerNumber}</span>}
                      {item.customerName}
                    </span>
                    <span className="truncate">{kindLabel(kinds, item.kind)}</span>
                    <span className="truncate text-right tabular-nums">{formatMoney(item.amount)}</span>
                    <span className="truncate">{item.currencyIsoCode}</span>
                    <span className="flex min-w-0">
                      <Badge tone={statusTone(item.status)}>
                        <span className="truncate">{invoiceStatusLabel(statuses, item.status)}</span>
                      </Badge>
                    </span>
                  </div>
                )
              })}
              {isLoading && (
                <ListMessage loading dense>
                  Lädt …
                </ListMessage>
              )}
              {error && (
                <ListMessage dense role="alert">
                  {(error as Error).message}
                </ListMessage>
              )}
              {!isLoading && !error && noCustomer && <ListMessage dense>Kein Kunde gefunden.</ListMessage>}
              {!isLoading && !error && !noCustomer && items.length === 0 && <ListMessage dense>Keine Rechnung gefunden.</ListMessage>}
            </div>
            <Bar position="bottom">
              <span role="status" className="text-xs text-ink-muted tabular-nums">
                {data?.page ? `${totalCount} Rechnungen` : ''}
              </span>
              {totalPages > 1 && (
                <Pager
                  className="ml-auto"
                  page={page}
                  totalPages={totalPages}
                  busy={isFetching}
                  onPrevious={() => {
                    setActive(-1)
                    setPage(Math.max(1, page - 1))
                  }}
                  onNext={() => {
                    setActive(-1)
                    setPage(Math.min(totalPages, page + 1))
                  }}
                />
              )}
            </Bar>
          </div>
        )}
      </div>
      {trailing}
    </Bar>
  )
}
