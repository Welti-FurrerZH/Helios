import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query'
import { type KeyboardEvent, useEffect, useId, useMemo, useRef, useState } from 'react'
import { Badge, Bar, Button, cx, LinkButton, ListMessage, Pager, SearchInput } from '../../../components/ui'
import type { UserOption } from '../../systemadmin/users/usersApi'
import { type DossierCapabilities, type DossierListItem, dossierPageSize, formatDossierNumber, stateShortText, userLabel } from './dossierApi'
import { type DossierCriteria, type DossierHit, dossierHitsQuery, dossierSearchParamsOf, dossierStateTones, withQuickText } from './DossierSearchDialog'

// Suchzeile der Maske «Dossier»: das Suchfeld «Dossier-Nr. oder Bezeichnung» und daneben «Erweiterte
// Suche». Die Maske führt wie das Original keine Liste; die Treffer der Suchzeile klappen unter dem
// Feld auf (Dossier-Nr., Bezeichnung, Sachbearbeiter, Kunde, Zustand – eine Zeile je Dossier), mit
// Zähler und Blättern. Gesucht wird auf dem Server: die Dossier-Nr. in jeder Schreibweise (mit oder
// ohne Punkte, auch nur der Anfang), die Bezeichnung und der Kunde, innerhalb der Kriterien der
// letzten Suche. Ausgelöst wird durch Tippen (ab
// zwei Zeichen, kurz verzögert) und durch Enter; Enter öffnet einen einzigen Treffer gleich.
//
// Bedienung als Combobox: Der Fokus bleibt im Feld; Pfeil auf/ab geht durch die Treffer, Enter wählt,
// Escape und ein Klick ausserhalb schliessen die Liste.
//
// Die aufklappende Trefferliste gibt es unter `components/ui` nicht (`ResultList` ist ein Kasten im
// Formular, ohne Spalten und ohne Tastatur); sie ist deshalb hier gebaut, mit den benannten Werten.

/** Verzögerung nach dem letzten Tastendruck, bis gesucht wird. */
const typingDelayMs = 300

/** Ab so vielen Zeichen sucht das Tippen von selbst; Enter sucht immer. */
const minTypedLength = 2

/** Spalten der Trefferliste: Dossier-Nr., Bezeichnung, Sachbearbeiter, Kunde, Zustand. */
const columns = 'grid grid-cols-[7.5rem_minmax(0,1.3fr)_9rem_minmax(0,1fr)_9.5rem] items-center gap-x-4 px-4'

const noItems: DossierListItem[] = []

export interface DossierQuickSearchProps {
  /** Text der Suchzeile; die Maske führt ihn, weil auch die erweiterte Suche ihn setzt. */
  text: string
  onTextChange: (text: string) => void
  /** Kriterien der letzten Suche; die Suchzeile ersetzt darin Bezeichnung bzw. Dossier-Nr. */
  criteria: DossierCriteria
  /** Vorgaben der Suche, für «Suche zurücksetzen». */
  defaults: DossierCriteria
  capabilities: DossierCapabilities
  /** Für den Namen des Sachbearbeiters. */
  users: readonly UserOption[]
  /** Die Suchzeile sucht nach diesem Text: Die Maske setzt ihn in die Kriterien ein (`withQuickText`). */
  onSearch: (text: string) => void
  /** «Suche zurücksetzen»: die übrigen Kriterien auf die Vorgaben, der Text der Suchzeile bleibt. */
  onReset: () => void
  /** Ein Treffer ist gewählt. `false`: Die Maske hat das Dossier nicht gewechselt (Rückfrage abgelehnt). */
  onPick: (hit: DossierHit) => boolean
  /** «Erweiterte Suche» (F3). */
  onAdvanced: () => void
}

export function DossierQuickSearch({ text, onTextChange, criteria, defaults, capabilities, users, onSearch, onReset, onPick, onAdvanced }: DossierQuickSearchProps) {
  const queryClient = useQueryClient()
  const listId = useId()
  const rootRef = useRef<HTMLDivElement>(null)
  const typingTimer = useRef<number | undefined>(undefined)
  // Zählt die Eingaben: Eine Antwort auf Enter gilt nur, solange seither nichts getippt wurde.
  const inputSeq = useRef(0)
  const [open, setOpen] = useState(false)
  const [page, setPage] = useState(1)
  /** Treffer unter dem Tastaturzeiger; -1 = keiner (der Zeiger steht im Feld). */
  const [active, setActive] = useState(-1)

  const params = useMemo(() => dossierSearchParamsOf(criteria, page, capabilities), [criteria, page, capabilities])
  // Gesucht wird nur, solange die Liste offen ist – beim Öffnen der Maske also nichts.
  const { data, isLoading, isFetching, isPlaceholderData, error } = useQuery({ ...dossierHitsQuery(params), enabled: open, placeholderData: keepPreviousData })
  const items = data?.items ?? noItems
  const totalPages = Math.max(1, data?.totalPages ?? 1)
  const userById = useMemo(() => new Map(users.map((user) => [user.id, user])), [users])
  // Wirken ausser dem Text der Suchzeile noch Kriterien der erweiterten Suche mit?
  const otherCriteriaChanged = JSON.stringify(withQuickText(criteria, '')) !== JSON.stringify(withQuickText(defaults, ''))

  const optionId = (index: number) => `${listId}-option-${index}`
  const activeItem = open && active >= 0 ? items[active] : undefined

  const close = () => {
    window.clearTimeout(typingTimer.current)
    setOpen(false)
    setActive(-1)
  }

  /** Sucht nach dem Text und klappt die Liste auf. */
  const search = (value: string) => {
    onSearch(value)
    setPage(1)
    setActive(-1)
    setOpen(true)
  }

  const pick = (hit: DossierHit) => {
    if (onPick(hit)) {
      close()
    }
  }

  const pickRow = (index: number) => {
    const item = items[index]
    // Während die nächste Seite lädt, stehen noch die Zeilen der vorigen da; ihre Stelle wäre falsch.
    if (item === undefined || data === undefined || isPlaceholderData) {
      return
    }
    pick({ id: item.id, criteria, index: (page - 1) * dossierPageSize + index, total: data.totalCount })
  }

  const onType = (value: string) => {
    onTextChange(value)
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

  /** Enter: wählt den Treffer unter dem Zeiger; sonst sucht es sofort und öffnet einen einzigen Treffer gleich. */
  const onEnter = async () => {
    window.clearTimeout(typingTimer.current)
    if (activeItem !== undefined) {
      pickRow(active)
      return
    }
    const value = text.trim()
    const next = withQuickText(criteria, value)
    const seq = inputSeq.current
    search(value)
    try {
      const first = await queryClient.fetchQuery({ ...dossierHitsQuery(dossierSearchParamsOf(next, 1, capabilities)), staleTime: 30_000 })
      const only = first.totalCount === 1 ? first.items[0] : undefined
      if (only !== undefined && seq === inputSeq.current) {
        pick({ id: only.id, criteria: next, index: 0, total: 1 })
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
      // Escape schliesst nur die Liste; der Text bleibt (ein Suchfeld leerte sich sonst).
      event.preventDefault()
      close()
    }
  }

  const goTo = (next: number) => {
    setActive(-1)
    setPage(next)
  }

  // Ein Klick ausserhalb schliesst die Liste.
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

  // Der Treffer unter dem Tastaturzeiger bleibt sichtbar.
  useEffect(() => {
    if (active >= 0) {
      document.getElementById(`${listId}-option-${active}`)?.scrollIntoView({ block: 'nearest' })
    }
  }, [active, listId])

  useEffect(() => () => window.clearTimeout(typingTimer.current), [])

  return (
    <Bar
      as="form"
      noValidate
      onSubmit={(event) => {
        // Enter behandelt das Feld selbst.
        event.preventDefault()
      }}
    >
      <div
        ref={rootRef}
        className="relative flex min-w-0 flex-1 items-center gap-2"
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
          className="w-96"
          aria-label="Suche nach Dossier-Nr. oder Bezeichnung"
          aria-expanded={open}
          aria-controls={open ? listId : undefined}
          aria-autocomplete="list"
          aria-haspopup="listbox"
          aria-activedescendant={activeItem !== undefined ? optionId(active) : undefined}
          autoComplete="off"
          placeholder="Dossier-Nr. oder Bezeichnung"
          value={text}
          onChange={(event) => onType(event.target.value)}
          onKeyDown={onKeyDown}
        />
        <Button
          icon="filter"
          onClick={() => {
            close()
            onAdvanced()
          }}
          title="Alle Kriterien der Suche (F3)"
        >
          Erweiterte Suche
        </Button>

        {open && (
          <div
            className="absolute inset-x-0 top-full z-30 mt-1 max-w-5xl overflow-hidden rounded-card border border-line bg-surface-raised shadow-overlay"
            // Klicks in der Liste nehmen dem Feld den Fokus nicht.
            onMouseDown={(event) => event.preventDefault()}
          >
            <div aria-hidden="true" className={cx(columns, 'border-b border-line-strong bg-surface-muted py-2 text-xs font-semibold text-ink-muted')}>
              <span className="truncate">Dossier-Nr.</span>
              <span className="truncate">Bezeichnung</span>
              <span className="truncate">Sachbearbeiter</span>
              <span className="truncate">Kunde</span>
              <span className="truncate">Zustand</span>
            </div>
            <div id={listId} role="listbox" aria-label="Gefundene Dossiers" className="max-h-[min(26rem,calc(100dvh-22rem))] min-h-8 overflow-y-auto">
              {items.map((item, index) => {
                const isActive = index === active
                const responsible = item.responsibleUserId === null ? undefined : userById.get(item.responsibleUserId)
                return (
                  <div
                    key={item.id}
                    id={optionId(index)}
                    role="option"
                    aria-selected={isActive}
                    className={cx(columns, 'cursor-pointer border-b border-line py-1.5', isActive ? 'bg-brand-50' : 'hover:bg-surface-hover', !item.isActive && 'text-ink-subtle')}
                    onClick={() => pickRow(index)}
                  >
                    <span className="truncate tabular-nums">{formatDossierNumber(item.number)}</span>
                    <span className="truncate" title={[item.name1, item.name2].filter((part) => part !== '').join(' ')}>
                      {item.name1 || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}
                    </span>
                    <span className="truncate">{userLabel(responsible)}</span>
                    <span className="truncate">{item.customerName}</span>
                    <span className="flex min-w-0">
                      <Badge tone={dossierStateTones[item.state]}>{stateShortText(item.state, item.closingDate)}</Badge>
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
              {!isLoading && !error && items.length === 0 && <ListMessage dense>Kein Dossier gefunden.</ListMessage>}
            </div>
            <Bar position="bottom">
              <span role="status" className="text-xs text-ink-muted tabular-nums">
                {data === undefined ? '' : `${data.totalCount} Dossiers`}
              </span>
              {otherCriteriaChanged && (
                <LinkButton onClick={onReset} title="Suche auf die Vorgaben zurücksetzen">
                  Suche zurücksetzen
                </LinkButton>
              )}
              {totalPages > 1 && (
                <Pager className="ml-auto" page={page} totalPages={totalPages} busy={isFetching} onPrevious={() => goTo(Math.max(1, page - 1))} onNext={() => goTo(Math.min(totalPages, page + 1))} />
              )}
            </Bar>
          </div>
        )}
      </div>
    </Bar>
  )
}
