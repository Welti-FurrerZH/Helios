import { useQuery } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { Button, ResultItem, ResultList, ResultMessage, SearchInput } from '../../../components/ui'
import { type CustomerOption, customerApi, customerOptionsQueryKey } from '../../customer/customers/customerApi'

// Kundensuche der Maske «Auftrag» (Debitor, «Neu» ohne Dossier, Suche): sucht auf dem Server und
// bietet die ersten Treffer an. Gesperrte und inaktive Kunden stehen nicht zur Wahl (R-34).

interface Props {
  inputId: string
  label: string
  disabled?: boolean
  onPick: (customer: CustomerOption) => void
}

export const customerLabel = (customer: CustomerOption): string =>
  `${customer.number > 0 ? `${customer.number} ` : ''}${customer.name || '(ohne Namen)'}${customer.isDeleted ? ' (gelöscht)' : customer.isBlocked ? ' (gesperrt)' : !customer.isActive ? ' (inaktiv)' : ''}`

export function OrderCustomerPicker({ inputId, label, disabled = false, onPick }: Props) {
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const search = useMemo(() => ({ search: term, pageSize: 20 }), [term])
  const { data, isFetching, error } = useQuery({
    queryKey: customerOptionsQueryKey(search),
    queryFn: () => customerApi.options(search),
    enabled: term !== '',
  })
  const start = () => setTerm(text.trim())
  const items = data?.items ?? []

  return (
    <div className="min-w-0">
      <div className="flex gap-2">
        <SearchInput
          id={inputId}
          type="search"
          aria-label={label}
          placeholder="Name oder Kunden-Nr."
          disabled={disabled}
          value={text}
          onChange={(event) => setText(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
              // Enter sucht; das umgebende Formular wird dadurch nicht abgeschickt.
              event.preventDefault()
              start()
            }
          }}
        />
        <Button disabled={disabled || text.trim() === ''} onClick={start}>
          Suchen
        </Button>
      </div>
      {term !== '' && !disabled && (
        <ResultList>
          {isFetching && <ResultMessage>Sucht …</ResultMessage>}
          {error && <ResultMessage tone="error">{(error as Error).message}</ResultMessage>}
          {!isFetching && !error && items.length === 0 && <ResultMessage>Kein Kunde gefunden.</ResultMessage>}
          {items.map((customer) => (
            <ResultItem
              key={customer.id}
              detail={customer.addressNumber > 0 ? `Adr.-Nr. ${customer.addressNumber}` : undefined}
              onClick={() => {
                onPick(customer)
                setText('')
                setTerm('')
              }}
            >
              {customerLabel(customer)}
            </ResultItem>
          ))}
        </ResultList>
      )}
    </div>
  )
}
