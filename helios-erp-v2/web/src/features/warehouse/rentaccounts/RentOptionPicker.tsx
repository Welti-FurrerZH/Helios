import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Button, Chip, ResultItem, ResultList, ResultMessage, SearchInput } from '../../../components/ui'

// Auswahl eines Kunden oder Artikels im Suchdialog «Mietkonto suchen»: Suchfeld mit «Suchen» (Enter),
// Trefferliste darunter; die Wahl steht danach als Marke mit «entfernen» im Feld.

export interface RentPickedOption {
  id: string
  label: string
}

interface RentOptionHit {
  id: string
  label: string
  detail?: string
}

interface Props {
  inputId: string
  label: string
  placeholder: string
  emptyText: string
  /** Schlüssel der Abfrage; der Suchbegriff wird angehängt. */
  queryKey: readonly unknown[]
  search: (term: string) => Promise<RentOptionHit[]>
  value: RentPickedOption | null
  onChange: (value: RentPickedOption | null) => void
  disabled?: boolean
}

export function RentOptionPicker({ inputId, label, placeholder, emptyText, queryKey, search, value, onChange, disabled = false }: Props) {
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const { data, isFetching, error } = useQuery({
    queryKey: [...queryKey, term],
    queryFn: () => search(term),
    enabled: term !== '',
  })
  const start = () => setTerm(text.trim())

  if (value !== null) {
    return (
      <div className="flex min-h-8 min-w-0 items-center">
        <Chip disabled={disabled} removeLabel={`${label} «${value.label}» entfernen`} onRemove={() => onChange(null)}>
          {value.label}
        </Chip>
      </div>
    )
  }

  const hits = data ?? []
  return (
    <div className="min-w-0">
      <div className="flex gap-2">
        <SearchInput
          id={inputId}
          type="search"
          aria-label={label}
          placeholder={placeholder}
          disabled={disabled}
          value={text}
          onChange={(event) => setText(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
              event.preventDefault()
              start()
            }
          }}
        />
        <Button size="sm" disabled={disabled || text.trim() === ''} onClick={start}>
          Suchen
        </Button>
      </div>
      {term !== '' && !disabled && (
        <ResultList className="max-h-48 overflow-y-auto">
          {isFetching && <ResultMessage>Sucht …</ResultMessage>}
          {error && <ResultMessage tone="error">{(error as Error).message}</ResultMessage>}
          {!isFetching && !error && hits.length === 0 && <ResultMessage>{emptyText}</ResultMessage>}
          {hits.map((hit) => (
            <ResultItem
              key={hit.id}
              detail={hit.detail}
              onClick={() => {
                onChange({ id: hit.id, label: hit.label })
                setText('')
                setTerm('')
              }}
            >
              {hit.label}
            </ResultItem>
          ))}
        </ResultList>
      )}
    </div>
  )
}
