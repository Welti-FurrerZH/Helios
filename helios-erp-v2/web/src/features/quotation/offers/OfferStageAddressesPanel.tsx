import { useQuery } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import {
  Bar,
  Button,
  CellButton,
  Field,
  FieldHint,
  FormGrid,
  Label,
  ListMessage,
  Select,
  TabBar,
  TabButton,
  Table,
  TableHead,
  Td,
  Textarea,
  TextInput,
  Th,
  Tr,
} from '../../../components/ui'
import type { AddressOption } from '../../address/addresses/addressApi'
import { type CountryOption, countriesQueryKey, countryApi } from '../../address/countries/countryApi'
import { AddressPicker } from './OfferAddressBox'
import { offerLimits, offerTypeGroups } from './offerApi'
import { OfferSaveForm, type OfferSaving } from './OfferSaveForm'
import { type AddressDraft, apiId, type SelectOption, typeLabel, typeOptions } from './offerDrafts'
import { useOfferTypeValues } from './OfferHeaderForm'
import type { OfferStage, OfferStageAddress } from './offerTypes'

// Bereich «Adressen» der gewählten Etappe (Quotation.resolved.xml:1842-1976): Registerkarten
// «Liste» und «Detail». Neu und Löschen wirken sofort; Änderungen im «Detail» speichert
// «Speichern» der Maske zusammen mit Kopf und Etappe, jede Zeile mit ihrer Versionsmarke.

type AddressTab = 'list' | 'detail'

interface Props {
  stage: OfferStage
  selectedAddressId: string | null
  /** Wählt eine Adresse; die Maske fragt vorher nach, wenn die gewählte ungespeicherte Änderungen hat. */
  onSelect: (addressId: string) => void
  draft: AddressDraft
  set: <K extends keyof AddressDraft>(key: K, value: AddressDraft[K]) => void
  patch: (values: Partial<AddressDraft>) => void
  /** Felder gesperrt (kein Recht, umgewandelt, lädt oder speichert). */
  disabled: boolean
  onAdd: () => void
  onRemove: (address: OfferStageAddress) => void
  fieldError: (key: string) => string | undefined
  /** Enter in einem Feld speichert. */
  saving: OfferSaving
}

const id = (key: string) => `offer-address-${key}`

const countryLanguage = 'de'
const noCountries: CountryOption[] = []

export function OfferStageAddressesPanel({ stage, selectedAddressId, onSelect, draft, set, patch, disabled, onAdd, onRemove, fieldError, saving }: Props) {
  const [tab, setTab] = useState<AddressTab>('list')
  const [candidate, setCandidate] = useState<AddressOption | null>(null)
  const types = useOfferTypeValues(offerTypeGroups.stageAddressType).values
  const countriesQuery = useQuery({ queryKey: countriesQueryKey(countryLanguage, true), queryFn: () => countryApi.list(countryLanguage, true) })
  const countries = countriesQuery.data ?? noCountries
  const countryNames = useMemo(() => new Map(countries.map((country) => [country.id, country.name])), [countries])

  const selected = stage.addresses.find((address) => address.id === selectedAddressId) ?? null

  const countryOptions = useMemo(() => {
    const options: SelectOption[] = countries.filter((country) => !country.isDeleted).map((country) => ({ value: country.id, label: country.name }))
    if (draft.countryId !== null && !options.some((option) => option.value === draft.countryId)) {
      const known = countries.find((country) => country.id === draft.countryId)
      options.push({ value: draft.countryId, label: known ? `${known.name} (gelöscht)` : '…' })
    }
    return options
  }, [countries, draft.countryId])

  /** «Übernehmen»: Name, Vorname, Strasse, PLZ, Ort, Land und Telefone aus dem Adressstamm (xsQuotationManager.cs:1443-1451). */
  const apply = (address: AddressOption) => {
    patch({
      name: address.name.slice(0, offerLimits.addressText),
      firstName: address.firstName.slice(0, offerLimits.addressText),
      street1: address.streetAndNumber.slice(0, offerLimits.addressText),
      street2: address.addressLine2.slice(0, offerLimits.addressText),
      zip: address.zip.slice(0, offerLimits.addressText),
      city: address.city.slice(0, offerLimits.addressText),
      countryId: address.countryId,
      phone1: address.phone.slice(0, offerLimits.addressPhone),
      mobile: address.mobile.slice(0, offerLimits.addressPhone),
    })
    setCandidate(null)
  }

  const text = (key: 'companyName' | 'name' | 'firstName' | 'street1' | 'street2' | 'zip' | 'city' | 'floor' | 'distance' | 'elevator', label?: string) => (
    <TextInput
      id={id(key)}
      aria-label={label}
      maxLength={offerLimits.addressText}
      disabled={disabled || selected === null}
      aria-invalid={fieldError(key) !== undefined}
      value={draft[key]}
      onChange={(event) => set(key, event.target.value)}
    />
  )

  const phone = (key: 'phone1' | 'phone2' | 'mobile') => (
    <TextInput
      id={id(key)}
      maxLength={offerLimits.addressPhone}
      disabled={disabled || selected === null}
      aria-invalid={fieldError(key) !== undefined}
      value={draft[key]}
      onChange={(event) => set(key, event.target.value)}
    />
  )

  const select = (addressId: string) => {
    onSelect(addressId)
  }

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
        <span className="ml-auto text-xs text-ink-subtle">
          {selected !== null ? `${stage.addresses.indexOf(selected) + 1} von ${stage.addresses.length}` : `${stage.addresses.length} Adressen`}
        </span>
      </Bar>

      {tab === 'list' && (
        <div className="overflow-x-auto">
          <Table dense singleLine className="min-w-[60rem]">
            <TableHead sticky={false}>
              <tr>
                <Th className="w-12" numeric>
                  Nr.
                </Th>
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
              </tr>
            </TableHead>
            <tbody>
              {stage.addresses.map((address) => {
                const isSelected = address.id === selectedAddressId
                return (
                  <Tr key={address.id} selected={isSelected} onDoubleClick={() => setTab('detail')}>
                    <Td numeric>{address.sortOrder}</Td>
                    <Td flush>
                      <CellButton selected={isSelected} className="truncate" onClick={() => select(address.id)}>
                        {typeLabel(types, address.data.typeNumber) || <span className="text-ink-subtle">(ohne Typ)</span>}
                      </CellButton>
                    </Td>
                    <Td>{address.data.companyName}</Td>
                    <Td>{address.data.name}</Td>
                    <Td>{address.data.firstName}</Td>
                    <Td>{address.data.street1}</Td>
                    <Td>{address.data.zip}</Td>
                    <Td>{address.data.city}</Td>
                    <Td>{address.data.countryId === null ? '' : (countryNames.get(address.data.countryId) ?? '')}</Td>
                    <Td>{address.data.phone1}</Td>
                    <Td>{address.data.mobile}</Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {stage.addresses.length === 0 && <ListMessage dense>Diese Etappe hat noch keine Adresse.</ListMessage>}
        </div>
      )}

      {tab === 'detail' && (
        <div className="pt-3">
          {selected === null ? (
            <FieldHint className="mt-0">Keine Adresse gewählt. «Neu» legt eine an; in der «Liste» lässt sich eine wählen.</FieldHint>
          ) : (
            <>
              <FormGrid className="grid-cols-[7rem_minmax(0,1fr)]">
                <Label htmlFor={id('source-search')}>Adresse</Label>
                <div className="flex flex-wrap items-start gap-2">
                  {candidate === null ? (
                    <div className="min-w-0 flex-1">
                      <AddressPicker inputId={id('source-search')} label="Adresse aus dem Adressstamm suchen" disabled={disabled} onPick={setCandidate} />
                    </div>
                  ) : (
                    <>
                      <span className="py-1.5 text-sm text-ink">
                        {candidate.displayName || '(ohne Namen)'}
                        <span className="ml-2 text-ink-subtle">{[candidate.streetAndNumber, [candidate.zip, candidate.city].filter((part) => part !== '').join(' ')].filter((part) => part !== '').join(', ')}</span>
                      </span>
                      <Button disabled={disabled} onClick={() => apply(candidate)}>
                        Übernehmen
                      </Button>
                      <Button variant="ghost" disabled={disabled} onClick={() => setCandidate(null)}>
                        Andere suchen
                      </Button>
                    </>
                  )}
                </div>
              </FormGrid>
              <hr className="my-3 border-line" />
              <OfferSaveForm saving={saving} label="Adresse der Etappe">
              <div className="grid gap-x-6 gap-y-2 lg:grid-cols-2">
                <FormGrid className="h-min grid-cols-[7rem_minmax(0,1fr)]">
                  <Label htmlFor={id('typeNumber')}>Nr./Typ</Label>
                  <Field error={fieldError('typeNumber')}>
                    <div className="flex gap-2">
                      <TextInput id={id('sortOrder')} aria-label="Nr." className="w-16" readOnly value={String(selected.sortOrder)} />
                      <Select
                        id={id('typeNumber')}
                        disabled={disabled}
                        value={String(draft.typeNumber)}
                        onChange={(event) => set('typeNumber', Number(event.target.value))}
                      >
                        <option value="0">(kein Typ)</option>
                        {typeOptions(types, draft.typeNumber).map((option) => (
                          <option key={option.value} value={option.value}>
                            {option.label}
                          </option>
                        ))}
                      </Select>
                    </div>
                  </Field>

                  <Label htmlFor={id('companyName')}>Firma</Label>
                  <Field error={fieldError('companyName')}>{text('companyName')}</Field>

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
                  <Label htmlFor={id('street1')}>Strasse</Label>
                  <Field error={fieldError('street1')}>{text('street1')}</Field>

                  <Label htmlFor={id('street2')}>Strasse2</Label>
                  <Field error={fieldError('street2')}>{text('street2')}</Field>

                  <Label htmlFor={id('zip')}>Plz./Ort</Label>
                  <Field error={fieldError('zip') ?? fieldError('city')}>
                    <div className="flex gap-2">
                      <div className="w-24 shrink-0">{text('zip')}</div>
                      {text('city', 'Ort')}
                    </div>
                  </Field>

                  <Label htmlFor={id('countryId')}>Land</Label>
                  <Field error={fieldError('countryId')}>
                    <Select id={id('countryId')} disabled={disabled} value={draft.countryId ?? ''} onChange={(event) => set('countryId', apiId(event.target.value))}>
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
              <Field label="Bemerkung" htmlFor={id('remarks')} layout="stacked" error={fieldError('remarks')} className="mt-2">
                <Textarea
                  id={id('remarks')}
                  rows={3}
                  maxLength={offerLimits.addressRemarks}
                  disabled={disabled}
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
