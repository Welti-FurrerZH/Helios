import { useQuery } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { Bar, Button, Checkbox, Field, FieldHint, FormGrid, Label, ListMessage, Select, TabBar, TabButton, Table, TableHead, Td, Textarea, TextInput, Th, Tr } from '../../../../components/ui'
import type { AddressOption } from '../../../address/addresses/addressApi'
import { type CountryOption, countriesQueryKey, countryApi } from '../../../address/countries/countryApi'
import { AddressPicker } from '../../../quotation/offers/OfferAddressBox'
import { apiId, type SelectOption, typeLabel, typeOptions } from '../../../quotation/offers/offerDrafts'
import { useOfferTypeValues } from '../../../quotation/offers/OfferHeaderForm'
import { OfferSaveForm, type OfferSaving } from '../../../quotation/offers/OfferSaveForm'
import { orderLimits, orderTypeGroups } from '../orderApi'
import type { AddressDraft } from '../orderDrafts'
import type { OrderTaskAddress } from './orderTaskApi'

// Bereich «Adressen» der gewählten Etappe (Order.resolved.xml:2119-2261): Registerkarten «Liste»
// und «Detail». Neu und Löschen wirken sofort; Änderungen im «Detail» speichert «Speichern» der
// Maske zusammen mit Kopf und Etappe, jede Zeile mit ihrer Versionsmarke. «Übernehmen» schreibt die
// Angaben einer Adresse des Adressstamms ab (ohne Verweis, Entwurf 3.5).

type AddressTab = 'list' | 'detail'

interface Props {
  addresses: OrderTaskAddress[]
  loading: boolean
  selectedAddressId: string | null
  /** Wählt eine Adresse; die Maske fragt vorher nach, wenn die gewählte ungespeicherte Änderungen hat. */
  onSelect: (addressId: string) => void
  draft: AddressDraft
  set: <K extends keyof AddressDraft>(key: K, value: AddressDraft[K]) => void
  patch: (values: Partial<AddressDraft>) => void
  /** Felder und Aktionen gesperrt (kein Recht, Etappe nicht bearbeitbar, lädt oder speichert). */
  disabled: boolean
  onAdd: () => void
  onRemove: (address: OrderTaskAddress) => void
  fieldError: (key: string) => string | undefined
  saving: OfferSaving
}

const id = (key: string) => `order-address-${key}`

const countryLanguage = 'de'
const noCountries: CountryOption[] = []

export function TaskAddressList({ addresses, loading, selectedAddressId, onSelect, draft, set, patch, disabled, onAdd, onRemove, fieldError, saving }: Props) {
  const [tab, setTab] = useState<AddressTab>('list')
  const [candidate, setCandidate] = useState<AddressOption | null>(null)
  const kinds = useOfferTypeValues(orderTypeGroups.addressKind).values
  const countriesQuery = useQuery({ queryKey: countriesQueryKey(countryLanguage, true), queryFn: () => countryApi.list(countryLanguage, true) })
  const countries = countriesQuery.data ?? noCountries
  const countryNames = useMemo(() => new Map(countries.map((country) => [country.id, country.name])), [countries])

  const selected = addresses.find((address) => address.id === selectedAddressId) ?? null
  const fieldsDisabled = disabled || selected === null

  const countryOptions = useMemo(() => {
    const options: SelectOption[] = countries.filter((country) => !country.isDeleted).map((country) => ({ value: country.id, label: country.name }))
    if (draft.countryId !== null && !options.some((option) => option.value === draft.countryId)) {
      const known = countries.find((country) => country.id === draft.countryId)
      options.push({ value: draft.countryId, label: known ? `${known.name} (gelöscht)` : '…' })
    }
    return options
  }, [countries, draft.countryId])

  /** «Übernehmen»: Name, Vorname, Strasse, PLZ, Ort, Land und Telefone aus dem Adressstamm (M:2454-2506). */
  const apply = (address: AddressOption) => {
    const cut = (text: string, max: number) => text.slice(0, max)
    patch({
      name: cut(address.name, orderLimits.addressText),
      firstName: cut(address.firstName, orderLimits.addressText),
      street: cut(address.streetAndNumber, orderLimits.addressText),
      addressLine2: cut(address.addressLine2, orderLimits.addressText),
      zip: cut(address.zip, orderLimits.addressText),
      city: cut(address.city, orderLimits.addressText),
      countryId: address.countryId,
      phone1: cut(address.phone, orderLimits.addressPhone),
      mobile: cut(address.mobile, orderLimits.addressPhone),
    })
    setCandidate(null)
  }

  const text = (key: 'company' | 'name' | 'firstName' | 'street' | 'addressLine2' | 'zip' | 'city' | 'floor' | 'distance' | 'elevator', label?: string) => (
    <TextInput
      id={id(key)}
      aria-label={label}
      maxLength={orderLimits.addressText}
      disabled={fieldsDisabled}
      aria-invalid={fieldError(key) !== undefined}
      value={draft[key]}
      onChange={(event) => set(key, event.target.value)}
    />
  )

  const phone = (key: 'phone1' | 'phone2' | 'mobile') => (
    <TextInput
      id={id(key)}
      maxLength={orderLimits.addressPhone}
      disabled={fieldsDisabled}
      aria-invalid={fieldError(key) !== undefined}
      value={draft[key]}
      onChange={(event) => set(key, event.target.value)}
    />
  )

  return (
    <section aria-label="Adressen" className="min-w-0">
      <TabBar title="Adressen">
        <TabButton current={tab} tab="list" onSelect={setTab}>
          Liste
        </TabButton>
        <TabButton current={tab} tab="detail" onSelect={setTab}>
          Detail
        </TabButton>
      </TabBar>
      <Bar>
        <Button
          size="sm"
          icon="plus"
          disabled={disabled}
          onClick={() => {
            setTab('detail')
            onAdd()
          }}
        >
          Neu
        </Button>
        <Button size="sm" icon="trash" variant="ghost-danger" disabled={disabled || selected === null} onClick={() => selected !== null && onRemove(selected)}>
          Löschen
        </Button>
        <span className="ml-auto text-xs text-ink-subtle tabular-nums">
          {selected !== null ? `${addresses.indexOf(selected) + 1} von ${addresses.length}` : `${addresses.length} Adressen`}
        </span>
      </Bar>

      {tab === 'list' && (
        <>
          <Table dense singleLine>
            <TableHead sticky={false}>
              <tr>
                <Th className="w-12">Nr.</Th>
                <Th className="w-28">Typ</Th>
                <Th>Firma</Th>
                <Th>Name</Th>
                <Th>Vorname</Th>
                <Th>Strasse</Th>
                <Th className="w-16">Plz.</Th>
                <Th>Ort</Th>
                <Th>Land</Th>
                <Th>Telefon</Th>
                <Th>Mobil</Th>
                <Th className="w-32">Materialschein</Th>
              </tr>
            </TableHead>
            <tbody>
              {addresses.map((address) => {
                const isSelected = address.id === selectedAddressId
                return (
                  <Tr key={address.id} selected={isSelected} focusable onClick={() => onSelect(address.id)} onDoubleClick={() => setTab('detail')}>
                    <Td className="tabular-nums">{address.sortOrder}</Td>
                    <Td>{typeLabel(kinds, address.data.kind) || <span className="text-ink-subtle">(ohne Typ)</span>}</Td>
                    <Td>{address.data.company}</Td>
                    <Td>{address.data.name}</Td>
                    <Td>{address.data.firstName}</Td>
                    <Td>{address.data.street}</Td>
                    <Td>{address.data.zip}</Td>
                    <Td>{address.data.city}</Td>
                    <Td>{address.data.countryId === null ? '' : (countryNames.get(address.data.countryId) ?? '')}</Td>
                    <Td>{address.data.phone1}</Td>
                    <Td>{address.data.mobile}</Td>
                    <Td>{address.data.printOnMaterialSlip ? 'Ja' : 'Nein'}</Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {loading && (
            <ListMessage loading dense>
              Lädt …
            </ListMessage>
          )}
          {!loading && addresses.length === 0 && <ListMessage dense>Diese Bestellung hat noch keine Adresse.</ListMessage>}
        </>
      )}

      {tab === 'detail' && (
        <div className="pt-3">
          {selected === null ? (
            <FieldHint className="mt-0">Keine Adresse gewählt. «Neu» legt eine an; in der «Liste» lässt sich eine wählen.</FieldHint>
          ) : (
            <>
              <FormGrid className="grid-cols-[7rem_minmax(0,1fr)]">
                <Label htmlFor={id('source-search')}>Adresse</Label>
                <div className="flex flex-wrap items-start gap-x-4 gap-y-2">
                  {candidate === null ? (
                    <div className="min-w-64 flex-1">
                      <AddressPicker inputId={id('source-search')} label="Adresse aus dem Adressstamm suchen" disabled={disabled} onPick={setCandidate} />
                    </div>
                  ) : (
                    <span className="flex min-w-0 flex-1 flex-wrap items-center gap-2">
                      <span className="min-w-0 py-1.5 text-sm text-ink">
                        {candidate.displayName || '(ohne Namen)'}
                        <span className="ml-2 text-ink-subtle">
                          {[candidate.streetAndNumber, [candidate.zip, candidate.city].filter((part) => part !== '').join(' ')].filter((part) => part !== '').join(', ')}
                        </span>
                      </span>
                      <Button disabled={disabled} onClick={() => apply(candidate)}>
                        Übernehmen
                      </Button>
                      <Button variant="ghost" disabled={disabled} onClick={() => setCandidate(null)}>
                        Andere suchen
                      </Button>
                    </span>
                  )}
                  <Checkbox
                    fieldHeight
                    disabled={fieldsDisabled}
                    checked={draft.printOnMaterialSlip}
                    title="Die Adresse erscheint auf dem Materialschein."
                    onChange={(checked) => set('printOnMaterialSlip', checked)}
                  >
                    Materialschein
                  </Checkbox>
                </div>
              </FormGrid>
              <hr className="my-3 border-line" />
              <OfferSaveForm saving={saving} label="Adresse der Bestellung">
                <div className="@container">
                  <div className="grid gap-x-6 gap-y-2 @[40rem]:grid-cols-2">
                    <FormGrid className="h-min grid-cols-[7rem_minmax(0,1fr)]">
                      <Label htmlFor={id('kind')}>Nr./Typ</Label>
                      <Field error={fieldError('kind')}>
                        <div className="flex gap-2">
                          <TextInput aria-label="Nr." className="w-16 shrink-0" readOnly value={String(selected.sortOrder)} />
                          <Select id={id('kind')} className="min-w-0 flex-1" disabled={fieldsDisabled} value={String(draft.kind)} onChange={(event) => set('kind', Number(event.target.value))}>
                            <option value="0">(kein Typ)</option>
                            {typeOptions(kinds, draft.kind).map((option) => (
                              <option key={option.value} value={option.value}>
                                {option.label}
                              </option>
                            ))}
                          </Select>
                        </div>
                      </Field>

                      <Label htmlFor={id('company')}>Firma</Label>
                      <Field error={fieldError('company')}>{text('company')}</Field>

                      <Label htmlFor={id('name')}>Name</Label>
                      <Field error={fieldError('name')}>{text('name')}</Field>

                      <Label htmlFor={id('firstName')}>Vorname</Label>
                      <Field error={fieldError('firstName')}>{text('firstName')}</Field>

                      <Label htmlFor={id('phone1')}>Telefon</Label>
                      <Field error={fieldError('phone1')}>{phone('phone1')}</Field>

                      <Label htmlFor={id('phone2')}>Telefon G</Label>
                      <Field error={fieldError('phone2')}>{phone('phone2')}</Field>

                      <Label htmlFor={id('mobile')}>Mobil</Label>
                      <Field error={fieldError('mobile')}>{phone('mobile')}</Field>
                    </FormGrid>

                    <FormGrid className="h-min grid-cols-[7rem_minmax(0,1fr)]">
                      <Label htmlFor={id('street')}>Strasse</Label>
                      <Field error={fieldError('street')}>{text('street')}</Field>

                      <Label htmlFor={id('addressLine2')}>Strasse2</Label>
                      <Field error={fieldError('addressLine2')}>{text('addressLine2')}</Field>

                      <Label htmlFor={id('zip')}>Plz./Ort</Label>
                      <Field error={fieldError('zip') ?? fieldError('city')}>
                        <div className="flex gap-2">
                          <div className="w-24 shrink-0">{text('zip')}</div>
                          <div className="min-w-0 flex-1">{text('city', 'Ort')}</div>
                        </div>
                      </Field>

                      <Label htmlFor={id('countryId')}>Land</Label>
                      <Field error={fieldError('countryId')}>
                        <Select id={id('countryId')} disabled={fieldsDisabled} value={draft.countryId ?? ''} onChange={(event) => set('countryId', apiId(event.target.value))}>
                          <option value="">(kein Land)</option>
                          {countryOptions.map((option) => (
                            <option key={option.value} value={option.value}>
                              {option.label}
                            </option>
                          ))}
                        </Select>
                      </Field>

                      <Label htmlFor={id('floor')}>Stockwerk</Label>
                      <Field error={fieldError('floor')}>{text('floor')}</Field>

                      <Label htmlFor={id('distance')}>Entfernung</Label>
                      <Field error={fieldError('distance')}>{text('distance')}</Field>

                      <Label htmlFor={id('elevator')}>Aufzug</Label>
                      <Field error={fieldError('elevator')}>{text('elevator')}</Field>
                    </FormGrid>
                  </div>
                </div>
                <Field label="Bemerkung" htmlFor={id('remarks')} layout="stacked" error={fieldError('remarks')} className="mt-2">
                  <Textarea
                    id={id('remarks')}
                    rows={3}
                    maxLength={orderLimits.addressRemarks}
                    disabled={fieldsDisabled}
                    value={draft.remarks}
                    onChange={(event) => set('remarks', event.target.value)}
                  />
                </Field>
              </OfferSaveForm>
            </>
          )}
        </div>
      )}
    </section>
  )
}
