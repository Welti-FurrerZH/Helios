import { useQuery, useQueryClient } from '@tanstack/react-query'
import { type KeyboardEvent, useEffect, useId, useRef, useState } from 'react'
import { Badge, cx, ListMessage, SearchInput } from '../../../../components/ui'
import { formatDate } from '../../../../lib/format'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { formatDossierNumber } from '../../../project/dossiers/dossierApi'
import { messageOf } from '../shared/storageFormat'
import { customerStorageApi, storagePageSizes, storageSearchQueryKey, type StorageOrderRow, type StorageOrderSearchParams } from './customerStorageApi'

// Schnellsuche «Auftr.-Nr.» in der Werkzeugleiste der Maske «Kundenlager» (Ergänzung wie in Dossier und
// Rechnung, A-KL-18; Muster `features/project/dossiers/DossierQuickSearch.tsx`): Die Treffer klappen unter
// dem Feld auf (Auftr.-Nr., Auftragsdatum, Kunde, Dossier). Gesucht wird auf dem Server nach der
// Auftrags-Nr. in jeder Schreibweise («300-00001», «30000001») und auch nach ihrem Anfang («300-12»,
// «30012»); ohne Administratorrecht im eigenen Bereich. Enter öffnet einen einzigen Treffer gleich.
//
// Bedienung als Combobox: Der Fokus bleibt im Feld; Pfeil auf/ab geht durch die Treffer, Enter wählt,
// Escape und ein Klick ausserhalb schliessen die Liste. Die aufklappende Liste gibt es unter
// `components/ui` nicht; sie ist deshalb wie in der Dossier-Suche hier gebaut, mit den benannten Werten.

/** Verzögerung nach dem letzten Tastendruck, bis gesucht wird. */
const typingDelayMs = 300

/** Ab so vielen Zeichen sucht das Tippen von selbst; Enter sucht immer. */
const minTypedLength = 3

/** Stellen der laufenden Nummer und der ganzen Auftrags-Nr. («300-00001» = 30000001). */
const serialDigits = 5
const numberDigits = 8

const columns = 'grid grid-cols-[6rem_6rem_minmax(0,1fr)_7.5rem] items-center gap-x-3 px-4'

/** Bereich der Auftrags-Nummern, die mit der Eingabe beginnen; `null`, wenn sie keine Nummer ist. */
export function orderNumberRange(text: string): { from: number; to: number } | null {
  const trimmed = text.trim()
  const formatted = /^(\d{1,4})-(\d{0,5})$/.exec(trimmed)
  if (formatted) {
    const serial = formatted[2] ?? ''
    const span = 10 ** (serialDigits - serial.length)
    const from = Number(formatted[1]) * 100_000 + (serial === '' ? 0 : Number(serial) * span)
    return { from, to: from + span - 1 }
  }
  if (!/^\d{1,9}$/.test(trimmed)) {
    return null
  }
  if (trimmed.length >= numberDigits) {
    return { from: Number(trimmed), to: Number(trimmed) }
  }
  const span = 10 ** (numberDigits - trimmed.length)
  const from = Number(trimmed) * span
  return { from, to: from + span - 1 }
}

const paramsOf = (range: { from: number; to: number }): StorageOrderSearchParams => ({
  orderNumberFrom: range.from,
  orderNumberTo: range.to,
  page: 1,
  pageSize: storagePageSizes.quickSearch,
})

interface Props {
  disabled?: boolean
  /** Ein Treffer ist gewählt. `false`: Die Maske hat den Auftrag nicht gewechselt (Rückfrage abgelehnt). */
  onPick: (row: StorageOrderRow) => boolean
}

export function StorageQuickSearch({ disabled = false, onPick }: Props) {
  const queryClient = useQueryClient()
  const listId = useId()
  const rootRef = useRef<HTMLDivElement>(null)
  const timer = useRef<number | undefined>(undefined)
  // Zählt die Eingaben: Eine Antwort auf Enter gilt nur, solange seither nichts getippt wurde.
  const inputSeq = useRef(0)
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const [open, setOpen] = useState(false)
  const [active, setActive] = useState(-1)

  const range = orderNumberRange(term)
  const params = range === null ? null : paramsOf(range)
  const { data, isLoading, error } = useQuery({
    queryKey: params === null ? storageSearchQueryKey({ page: 0, pageSize: 0 }) : storageSearchQueryKey(params),
    queryFn: () => customerStorageApi.search(params as StorageOrderSearchParams),
    enabled: open && params !== null,
    staleTime: 30_000,
  })
  const items = params === null ? [] : (data?.items ?? [])

  const close = () => {
    window.clearTimeout(timer.current)
    setOpen(false)
    setActive(-1)
  }

  const pick = (row: StorageOrderRow) => {
    if (onPick(row)) {
      close()
      setText('')
      setTerm('')
    }
  }

  const search = (value: string) => {
    setTerm(value.trim())
    setActive(-1)
    setOpen(true)
  }

  const onType = (value: string) => {
    setText(value)
    inputSeq.current += 1
    window.clearTimeout(timer.current)
    if (value.trim().length < minTypedLength) {
      setOpen(false)
      setActive(-1)
      return
    }
    timer.current = window.setTimeout(() => search(value), typingDelayMs)
  }

  /** Enter: wählt den Treffer unter dem Zeiger; sonst sucht es sofort und öffnet einen einzigen Treffer gleich. */
  const onEnter = async () => {
    window.clearTimeout(timer.current)
    const current = open && active >= 0 ? items[active] : undefined
    if (current !== undefined) {
      pick(current)
      return
    }
    const seq = inputSeq.current
    search(text)
    const next = orderNumberRange(text)
    if (next === null) {
      return
    }
    try {
      const first = await queryClient.fetchQuery({ queryKey: storageSearchQueryKey(paramsOf(next)), queryFn: () => customerStorageApi.search(paramsOf(next)), staleTime: 30_000 })
      const only = first.totalCount === 1 ? first.items[0] : undefined
      if (only !== undefined && seq === inputSeq.current) {
        pick(only)
      }
    } catch {
      // Die Liste zeigt die Meldung: Sie führt dieselbe Abfrage.
    }
  }

  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'ArrowDown') {
      event.preventDefault()
      if (!open) {
        window.clearTimeout(timer.current)
        search(text)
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

  // Ein Klick ausserhalb schliesst die Liste.
  useEffect(() => {
    if (!open) {
      return
    }
    const onMouseDown = (event: MouseEvent) => {
      if (event.target instanceof Node && rootRef.current?.contains(event.target) === false) {
        window.clearTimeout(timer.current)
        setOpen(false)
        setActive(-1)
      }
    }
    document.addEventListener('mousedown', onMouseDown)
    return () => document.removeEventListener('mousedown', onMouseDown)
  }, [open])

  // Der Treffer unter dem Tastaturzeiger bleibt sichtbar.
  useEffect(() => {
    if (active >= 0) {
      document.getElementById(`${listId}-option-${active}`)?.scrollIntoView({ block: 'nearest' })
    }
  }, [active, listId])

  useEffect(() => () => window.clearTimeout(timer.current), [])

  const activeItem = open && active >= 0 ? items[active] : undefined

  return (
    <div
      ref={rootRef}
      className="relative"
      onBlur={(event) => {
        // Der Fokus verlässt Feld und Liste (Tab): Die Liste schliesst.
        if (!event.currentTarget.contains(event.relatedTarget)) {
          close()
        }
      }}
    >
      <SearchInput
        type="search"
        role="combobox"
        className="w-44"
        aria-label="Schnellsuche Auftr.-Nr."
        aria-expanded={open}
        aria-controls={open ? listId : undefined}
        aria-autocomplete="list"
        aria-haspopup="listbox"
        aria-activedescendant={activeItem !== undefined ? `${listId}-option-${active}` : undefined}
        autoComplete="off"
        inputMode="numeric"
        placeholder="Auftr.-Nr."
        title="Schnellsuche nach der Auftrags-Nr. (z. B. 300-00001)"
        disabled={disabled}
        value={text}
        onChange={(event) => onType(event.target.value)}
        onKeyDown={onKeyDown}
      />
      {open && (
        <div
          className="absolute left-0 top-full z-30 mt-1 w-[34rem] max-w-[calc(100vw-2rem)] overflow-hidden rounded-card border border-line bg-surface-raised shadow-overlay"
          // Klicks in der Liste nehmen dem Feld den Fokus nicht.
          onMouseDown={(event) => event.preventDefault()}
        >
          <div aria-hidden="true" className={cx(columns, 'border-b border-line-strong bg-surface-muted py-2 text-xs font-semibold text-ink-muted')}>
            <span className="truncate">Auftr.-Nr.</span>
            <span className="truncate">Auftragsdatum</span>
            <span className="truncate">Kunde</span>
            <span className="truncate">Dossier</span>
          </div>
          <div id={listId} role="listbox" aria-label="Gefundene Aufträge" className="max-h-80 min-h-8 overflow-y-auto">
            {items.map((item, index) => {
              const isActive = index === active
              return (
                <div
                  key={item.orderId}
                  id={`${listId}-option-${index}`}
                  role="option"
                  aria-selected={isActive}
                  className={cx(columns, 'cursor-pointer border-b border-line py-1.5', isActive ? 'bg-brand-50' : 'hover:bg-surface-hover', item.isDossierInactive && 'text-ink-subtle')}
                  onClick={() => pick(item)}
                >
                  <span className="truncate tabular-nums">{formatOrderNumber(item.number)}</span>
                  <span className="truncate tabular-nums">{formatDate(item.orderDate)}</span>
                  <span className="truncate" title={item.customerName}>
                    {item.customerName}
                  </span>
                  <span className="flex min-w-0 items-center gap-1.5">
                    <span className="truncate tabular-nums">{formatDossierNumber(item.dossierNumber)}</span>
                    {item.isDossierInactive && <Badge title="Dossier inaktiv">inaktiv</Badge>}
                  </span>
                </div>
              )
            })}
            {params === null && <ListMessage dense>Bitte eine Auftrags-Nr. eingeben (z. B. 300-00001).</ListMessage>}
            {params !== null && isLoading && (
              <ListMessage loading dense>
                Sucht …
              </ListMessage>
            )}
            {params !== null && error && (
              <ListMessage dense role="alert">
                {messageOf(error)}
              </ListMessage>
            )}
            {params !== null && !isLoading && !error && items.length === 0 && <ListMessage dense>Kein Auftrag mit Lagermiete gefunden.</ListMessage>}
            {data !== undefined && params !== null && data.totalCount > items.length && (
              <ListMessage dense>{`${data.totalCount} Aufträge – bitte die Nummer weiter eingeben oder «Suchen» (F3) verwenden.`}</ListMessage>
            )}
          </div>
        </div>
      )}
    </div>
  )
}
