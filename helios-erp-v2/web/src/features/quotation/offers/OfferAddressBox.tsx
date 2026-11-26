import { useQuery } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { Button, FieldError, FieldHint, Label, LinkButton, ResultItem, ResultList, ResultMessage, SearchInput, Section, Select } from '../../../components/ui'
import { type AddressOption, type AddressRole, addressApi, addressesQueryKey, addressOptionsQueryKey } from '../../address/addresses/addressApi'

// Adressfeld der Maske «Offerte» (im Original «AddressBox»: Kundenadresse, Rechnungsadresse,
// Reinigungsfirma, Agenten): eine Adresse aus dem Adressstamm wählen, als Anschrift zeigen und
// wahlweise eine ihrer Kontaktpersonen wählen. Gespeichert wird nur die Id.

/** Schlüssel einer einzelnen Adresse samt Kontaktpersonen, wie andere Masken sie anzeigen. */
export const offerAddressOptionQueryKey = (id: string) => [...addressesQueryKey, 'option', id] as const

interface Props {
  /** Grundlage der `id` der Eingabefelder. */
  id: string
  /** Beschriftung wie im Original, z. B. «Kundenadresse». */
  title: string
  addressId: string | null
  /** Gewählte Kontaktperson; `undefined` zeigt keine Auswahl der Kontaktperson. */
  contactId?: string | null
  /** Nur Adressen dieser Rolle (Agent, Reinigungsfirma). */
  role?: AddressRole
  disabled: boolean
  onPick: (address: AddressOption) => void
  onClear: () => void
  onContactChange?: (contactId: string | null) => void
  error?: string | undefined
  /** Unter der Überschrift, z. B. ein Hinweis. */
  hint?: string
}

export function OfferAddressBox(props: Props) {
  const { addressId } = props
  const query = useQuery({
    queryKey: offerAddressOptionQueryKey(addressId ?? ''),
    queryFn: () => addressApi.option(addressId ?? ''),
    enabled: addressId !== null,
  })
  const address = addressId !== null && query.data?.id === addressId ? query.data : undefined
  const contacts = useMemo(
    () => (address?.contacts ?? []).filter((contact) => (!contact.isDeleted && contact.isActive) || contact.id === props.contactId),
    [address, props.contactId],
  )

  return (
    <Section title={props.title} hint={props.hint}>
      {addressId === null ? (
        <AddressPicker inputId={`${props.id}-search`} label={`${props.title} suchen`} role={props.role} disabled={props.disabled} onPick={props.onPick} />
      ) : (
        <>
          <AddressBlock address={address} loading={query.isFetching} failed={query.isError} />
          {props.contactId !== undefined && (
            <div className="mt-2 flex items-center gap-2">
              <Label htmlFor={`${props.id}-contact`}>Kontaktperson</Label>
              <Select
                id={`${props.id}-contact`}
                className="max-w-72"
                disabled={props.disabled}
                value={props.contactId ?? ''}
                onChange={(event) => props.onContactChange?.(event.target.value === '' ? null : event.target.value)}
              >
                <option value="">(keine)</option>
                {props.contactId !== null && props.contactId !== undefined && !contacts.some((contact) => contact.id === props.contactId) && (
                  <option value={props.contactId}>{query.isFetching ? '…' : '(nicht mehr vorhanden)'}</option>
                )}
                {contacts.map((contact) => (
                  <option key={contact.id} value={contact.id}>
                    {contact.displayName || '(ohne Namen)'}
                    {contact.isDeleted ? ' (gelöscht)' : ''}
                  </option>
                ))}
              </Select>
            </div>
          )}
          {!props.disabled && (
            <LinkButton className="mt-1" onClick={props.onClear}>
              Entfernen
            </LinkButton>
          )}
        </>
      )}
      {props.error && <FieldError>{props.error}</FieldError>}
    </Section>
  )
}

/** Anschrift einer Adresse, nur lesbar. Texte werden als Text ausgegeben, nie als HTML. */
export function AddressBlock(props: { address: AddressOption | undefined; loading: boolean; failed: boolean }) {
  const address = props.address
  if (address === undefined) {
    return (
      <p className={props.failed ? 'text-sm text-danger-text' : 'text-sm text-ink-subtle'}>
        {props.failed ? 'Die Adresse konnte nicht geladen werden.' : props.loading ? 'Lädt …' : ''}
      </p>
    )
  }
  const lines = [address.addressLine1, address.addressLine2, address.streetAndNumber, address.postBox, [address.zip, address.city].filter((part) => part !== '').join(' ')].filter(
    (line) => line !== '',
  )
  const contact = [address.phone, address.mobile, address.email].filter((part) => part !== '').join(' · ')
  return (
    <div className="text-sm text-ink">
      <p className="font-medium">
        {address.displayName || '(ohne Namen)'}
        {address.number > 0 && <span className="ml-2 font-normal text-ink-subtle">Adr.-Nr. {address.number}</span>}
        {address.isDeleted && <span className="ml-2 text-xs font-normal text-danger-text">(gelöscht)</span>}
        {!address.isDeleted && !address.isActive && <span className="ml-2 text-xs font-normal text-ink-subtle">(inaktiv)</span>}
      </p>
      {lines.map((line, index) => (
        <p key={`${index}-${line}`}>{line}</p>
      ))}
      {contact !== '' && <p className="text-xs text-ink-subtle">{contact}</p>}
    </div>
  )
}

/**
 * Sucht Adressen auf dem Server und bietet die ersten Treffer zur Wahl an. Es gibt über 70 000
 * Adressen; sie werden nie alle geladen.
 */
export function AddressPicker(props: { inputId: string; label: string; role?: AddressRole | undefined; disabled?: boolean; onPick: (address: AddressOption) => void }) {
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const search = useMemo(() => ({ search: term, take: 20, ...(props.role ? { role: props.role } : {}) }), [term, props.role])
  const { data, isFetching, error } = useQuery({
    queryKey: addressOptionsQueryKey(search),
    queryFn: () => addressApi.options(search),
    enabled: term !== '',
  })
  const start = () => setTerm(text.trim())
  if (props.disabled) {
    return <FieldHint className="mt-0">Keine Adresse gewählt.</FieldHint>
  }
  return (
    <div>
      <div className="flex gap-2">
        <SearchInput
          id={props.inputId}
          type="search"
          aria-label={props.label}
          placeholder="Name, Vorname, Ort, PLZ, Adress-Nr."
          value={text}
          onChange={(event) => setText(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
              // Enter sucht; das Formular der Offerte wird dadurch nicht gespeichert.
              event.preventDefault()
              start()
            }
          }}
        />
        <Button disabled={text.trim() === ''} onClick={start}>
          Suchen
        </Button>
      </div>
      {term !== '' && (
        <ResultList>
          {isFetching && <ResultMessage>Sucht …</ResultMessage>}
          {error && <ResultMessage tone="error">{(error as Error).message}</ResultMessage>}
          {!isFetching && !error && data?.length === 0 && <ResultMessage>Keine Adresse gefunden.</ResultMessage>}
          {(data ?? []).map((option) => (
            <ResultItem
              key={option.id}
              onClick={() => {
                props.onPick(option)
                setText('')
                setTerm('')
              }}
              detail={[option.streetAndNumber, [option.zip, option.city].filter((part) => part !== '').join(' '), option.number > 0 ? `Nr. ${option.number}` : '']
                .filter((part) => part !== '')
                .join(' · ')}
            >
              {option.displayName || '(ohne Namen)'}
            </ResultItem>
          ))}
        </ResultList>
      )}
    </div>
  )
}
