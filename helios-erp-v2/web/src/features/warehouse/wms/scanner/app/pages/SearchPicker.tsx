import { useEffect, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { cx, Dialog, Icon } from '../../../../../../components/ui'
import { failureText, type ScannerOption } from '../scannerApi'
import { Loading, TouchButton, touchInputClass, TouchLabel } from '../ui'

// Auswahl mit Suche (Original `SearchPage`: Liste mit Suchleiste «Suche» und «Abbrechen»; die Felder zeigen
// «Auswahl»). Lagerkunden und Gruppen filtert die App, Artikel sucht der Server (`groups/{id}/items?search=`).

export interface SearchPickerProps {
  id: string
  label: string
  /** Gewählter Wert; leer zeigt «Auswahl». */
  value: string
  disabled: boolean
  queryKey: (search: string) => readonly unknown[]
  load: (search: string) => Promise<ScannerOption[]>
  /** Suche auf dem Server (sonst filtert die App die ganze Liste). */
  serverSearch?: boolean
  onSelect: (option: ScannerOption) => void
}

export function SearchPicker({ id, label, value, disabled, queryKey, load, serverSearch = false, onSelect }: SearchPickerProps) {
  const [open, setOpen] = useState(false)
  return (
    <div>
      <TouchLabel htmlFor={id}>{label}</TouchLabel>
      <button
        id={id}
        type="button"
        disabled={disabled}
        onClick={() => setOpen(true)}
        className={cx(touchInputClass, 'flex items-center gap-2 text-left')}
      >
        <span className={cx('min-w-0 flex-1 truncate', !value && 'text-ink-subtle')}>{value || 'Auswahl'}</span>
        <Icon name="chevronDown" className="text-ink-subtle" />
      </button>
      {open && (
        <SearchDialog
          title={label}
          queryKey={queryKey}
          load={load}
          serverSearch={serverSearch}
          onCancel={() => setOpen(false)}
          onSelect={(option) => {
            setOpen(false)
            onSelect(option)
          }}
        />
      )}
    </div>
  )
}

function SearchDialog({
  title,
  queryKey,
  load,
  serverSearch,
  onCancel,
  onSelect,
}: {
  title: string
  queryKey: (search: string) => readonly unknown[]
  load: (search: string) => Promise<ScannerOption[]>
  serverSearch: boolean
  onCancel: () => void
  onSelect: (option: ScannerOption) => void
}) {
  const [search, setSearch] = useState('')
  const [debounced, setDebounced] = useState('')

  useEffect(() => {
    if (!serverSearch) {
      return undefined
    }
    const timer = window.setTimeout(() => setDebounced(search.trim()), 300)
    return () => window.clearTimeout(timer)
  }, [search, serverSearch])

  const term = serverSearch ? debounced : ''
  const options = useQuery({ queryKey: queryKey(term), queryFn: () => load(term) })
  const needle = search.trim().toLocaleLowerCase('de-CH')
  const shown = serverSearch || needle === '' ? (options.data ?? []) : (options.data ?? []).filter((option) => option.label.toLocaleLowerCase('de-CH').includes(needle))

  return (
    <Dialog title={title} onClose={onCancel} size="md" cover>
      <div className="flex flex-col gap-3">
        <input
          type="search"
          aria-label="Suche"
          placeholder="Suche"
          autoFocus
          autoComplete="off"
          maxLength={100}
          className={touchInputClass}
          value={search}
          onChange={(event) => setSearch(event.target.value)}
        />
        <div className="max-h-[55vh] min-h-24 overflow-y-auto rounded-control border border-line">
          {options.isPending ? (
            <Loading />
          ) : options.isError ? (
            <p role="alert" className="p-3 text-sm font-medium text-danger-text">
              {failureText(options.error)}
            </p>
          ) : shown.length === 0 ? (
            <p className="p-3 text-sm text-ink-muted">Keine Einträge.</p>
          ) : (
            <ul>
              {shown.map((option) => (
                <li key={option.id} className="border-b border-line last:border-b-0">
                  <button
                    type="button"
                    className="flex min-h-12 w-full items-center px-3 text-left text-base text-ink hover:bg-surface-hover focus-visible:outline-2 focus-visible:outline-offset-[-2px] focus-visible:outline-focus"
                    onClick={() => onSelect(option)}
                  >
                    {option.label}
                  </button>
                </li>
              ))}
            </ul>
          )}
        </div>
        <TouchButton onClick={onCancel}>Abbrechen</TouchButton>
      </div>
    </Dialog>
  )
}
