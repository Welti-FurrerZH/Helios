import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { Chip, cx, ResultItem, ResultList, ResultMessage, SearchInput } from '../../../../components/ui'
import { locationOptionsQueryKey, structureApi, type LocationOptionSearch } from '../../structure/structureApi'
import type { LocationKind } from '../../structure/warehouseTypes'
import { messageOf } from './storageFormat'

// Auswahl eines Lagerorts für ein Gut (Entwurf Kundenlager 5.4, R-KL-01 bis R-KL-03): gesucht wird auf dem
// Server über den Pfad (`GET warehouse/locations/options`, Paket LS), zur Wahl stehen Fach, Container und
// Liftvan. Die Wahl steht danach als Marke mit «entfernen» im Feld. Ob der Ort im Bereich des Benutzers
// wählbar ist, prüft der Server beim Speichern.

/** Gewählter Lagerort: Id und Pfad, wie die Tabelle ihn zeigt. */
export interface LocationChoice {
  id: string
  path: string
}

/** Orte, an denen ein Gut liegen kann: Fach (4), Container (5), Liftvan (6). */
export const goodLocationKinds: LocationKind[] = [4, 5, 6]

/** Verzögerung nach dem letzten Tastendruck, bis gesucht wird. */
const typingDelayMs = 250

const pageSize = 30

interface Props {
  inputId?: string
  /** Name des Felds für Vorlesehilfen («Lagerort»). */
  label: string
  value: LocationChoice | null
  onChange: (value: LocationChoice | null) => void
  disabled?: boolean
  /**
   * Die Treffer klappen über dem Inhalt darunter auf (Leiste über einer Tabelle). Ohne Angabe stehen sie
   * unter dem Feld und nehmen Platz ein (Dialog).
   */
  floating?: boolean
  autoFocus?: boolean
  /** Nur Platz und Anordnung. */
  className?: string
}

export function LocationPicker({ inputId, label, value, onChange, disabled = false, floating = false, autoFocus = false, className }: Props) {
  const rootRef = useRef<HTMLDivElement>(null)
  const timer = useRef<number | undefined>(undefined)
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const [open, setOpen] = useState(false)

  const search: LocationOptionSearch = { kinds: goodLocationKinds, search: term === '' ? undefined : term, page: 1, pageSize }
  const { data, isFetching, error } = useQuery({
    queryKey: locationOptionsQueryKey(search),
    queryFn: () => structureApi.options(search),
    enabled: open && !disabled && value === null,
    placeholderData: keepPreviousData,
    staleTime: 30_000,
  })

  useEffect(() => () => window.clearTimeout(timer.current), [])

  // Ein Klick ausserhalb schliesst die aufgeklappten Treffer.
  useEffect(() => {
    if (!open || !floating) {
      return
    }
    const onMouseDown = (event: MouseEvent) => {
      if (event.target instanceof Node && rootRef.current?.contains(event.target) === false) {
        setOpen(false)
      }
    }
    document.addEventListener('mousedown', onMouseDown)
    return () => document.removeEventListener('mousedown', onMouseDown)
  }, [open, floating])

  if (value !== null) {
    return (
      <div className={cx('flex min-h-8 min-w-0 items-center', className)}>
        <Chip disabled={disabled} title={value.path} removeLabel={`${label} «${value.path}» entfernen`} onRemove={disabled ? undefined : () => onChange(null)}>
          {value.path}
        </Chip>
      </div>
    )
  }

  const onType = (next: string) => {
    setText(next)
    setOpen(true)
    window.clearTimeout(timer.current)
    timer.current = window.setTimeout(() => setTerm(next.trim()), typingDelayMs)
  }

  const pick = (choice: LocationChoice) => {
    window.clearTimeout(timer.current)
    setText('')
    setTerm('')
    setOpen(false)
    onChange(choice)
  }

  const hits = data?.items ?? []
  const more = data !== undefined && data.totalCount > hits.length

  return (
    <div ref={rootRef} className={cx('relative min-w-0', className)}>
      <SearchInput
        id={inputId}
        type="search"
        aria-label={label}
        placeholder="Lagerort suchen (Pfad)"
        autoComplete="off"
        autoFocus={autoFocus}
        disabled={disabled}
        value={text}
        onFocus={() => setOpen(true)}
        onChange={(event) => onType(event.target.value)}
        onKeyDown={(event) => {
          if (event.key === 'Enter') {
            // Enter sucht sofort und löst kein Formular aus.
            event.preventDefault()
            window.clearTimeout(timer.current)
            setTerm(text.trim())
            setOpen(true)
          } else if (event.key === 'Escape' && open && floating) {
            event.preventDefault()
            event.stopPropagation()
            setOpen(false)
          }
        }}
      />
      {open && !disabled && (
        <ResultList className={floating ? 'absolute inset-x-0 top-full z-30 mt-1 max-h-64 min-w-[22rem] shadow-overlay' : 'max-h-56'}>
          {isFetching && hits.length === 0 && <ResultMessage>Sucht …</ResultMessage>}
          {error && <ResultMessage tone="error">{messageOf(error)}</ResultMessage>}
          {!isFetching && !error && hits.length === 0 && <ResultMessage>Kein Lagerort gefunden.</ResultMessage>}
          {hits.map((hit) => (
            <ResultItem key={hit.id} title={hit.path} onClick={() => pick({ id: hit.id, path: hit.path })}>
              {hit.path}
            </ResultItem>
          ))}
          {more && <ResultMessage>{`${data.totalCount} Lagerorte – bitte die Suche einschränken.`}</ResultMessage>}
        </ResultList>
      )}
    </div>
  )
}
