import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { type FormEvent, useMemo, useState } from 'react'
import {
  Bar,
  Button,
  CellButton,
  Chip,
  Dialog,
  DialogActions,
  Field,
  FormGrid,
  Label,
  ListMessage,
  NumberInput,
  Pager,
  Select,
  Table,
  TableHead,
  Td,
  TextInput,
  Th,
  Tr,
} from '../../../components/ui'
import { formatDate } from '../../../lib/format'
import { type AddressOption, addressApi, addressOptionsByIdsQueryKey } from '../../address/addresses/addressApi'
import { userOptionName, userOptionsByIdsQueryKey, usersApi } from '../../systemadmin/users/usersApi'
import { carrierTypeOptions, useCarrierTypes } from './international/carrierShared'
import { parseDecimal } from './international/offerCarrierApi'
import { AddressPicker } from './OfferAddressBox'
import { offerApi, offerSearchQueryKey, offerTypeGroups } from './offerApi'
import { formatAmount, typeOptions } from './offerDrafts'
import { isClerk, isConsultant, useOfferDepartments, useOfferTypeValues, useOfferUsers, userOptions } from './OfferHeaderForm'
import type { OfferSearch, OfferSettings } from './offerTypes'

// Suchdialog «suche Offerte» (Quotation.resolved.xml:1136-1252; F3): gesucht und geblättert wird
// auf dem Server (Entwurf Offerte 2.1). Nicht-Administratoren suchen nur im eigenen Bereich; der
// Server erzwingt das. Volumen, Verkehrsträger und ETS/ETA Ort prüfen die Verkehrsträger der
// Offerte (Paket 3); die Felder «Abgangs-/Ankunftshafen» entfallen (Entwurf 9.1).

const pageSize = 25

interface Criteria {
  search: string
  departmentId: string
  branchId: string
  numberFrom: string
  numberTo: string
  dateFrom: string
  dateTo: string
  statusNumber: string
  clerkUserId: string
  consultantUserId: string
  reference: string
  /** «Volumen» in m³ als Text, so wie getippt. */
  volume: string
  /** «Verkehrsträger»: Nummer des Typs 1240; leer für alle. */
  carrierTypeNumber: string
  etsCity: string
  etaCity: string
  loadingCity: string
  unloadingCity: string
  addresses: AddressOption[]
}

const emptyCriteria = (departmentId: string | null): Criteria => ({
  search: '',
  departmentId: departmentId ?? '',
  branchId: '',
  numberFrom: '',
  numberTo: '',
  dateFrom: '',
  dateTo: '',
  statusNumber: '',
  clerkUserId: '',
  consultantUserId: '',
  reference: '',
  volume: '',
  carrierTypeNumber: '',
  etsCity: '',
  etaCity: '',
  loadingCity: '',
  unloadingCity: '',
  addresses: [],
})

/** «Volumen» als Zahl: leer schränkt nicht ein (`undefined`), ungültig ist `null`. */
const volumeOf = (text: string): number | undefined | null => (text.trim() === '' ? undefined : parseDecimal(text, 2, false))

const toSearch = (criteria: Criteria, page: number): OfferSearch => ({
  search: criteria.search,
  departmentId: criteria.departmentId,
  branchId: criteria.branchId,
  numberFrom: criteria.numberFrom,
  numberTo: criteria.numberTo,
  dateFrom: criteria.dateFrom,
  dateTo: criteria.dateTo,
  statusNumbers: criteria.statusNumber === '' ? [] : [Number(criteria.statusNumber)],
  clerkUserIds: criteria.clerkUserId === '' ? [] : [criteria.clerkUserId],
  consultantUserId: criteria.consultantUserId,
  addressIds: criteria.addresses.map((address) => address.id),
  reference: criteria.reference,
  volumeM3: volumeOf(criteria.volume) ?? undefined,
  carrierTypeNumber: criteria.carrierTypeNumber === '' ? undefined : Number(criteria.carrierTypeNumber),
  etsCity: criteria.etsCity,
  etaCity: criteria.etaCity,
  loadingCity: criteria.loadingCity,
  unloadingCity: criteria.unloadingCity,
  page,
  pageSize,
})

interface Props {
  settings: OfferSettings | undefined
  onClose: () => void
  /** Öffnet die gewählte Offerte in der Maske. */
  onOpen: (offerId: string) => void
}

const id = (key: string) => `offer-search-${key}`

export function OfferSearchDialog({ settings, onClose, onOpen }: Props) {
  const isAdministrator = settings?.isAdministrator === true
  const ownDepartment = settings?.departmentId ?? null
  const [criteria, setCriteria] = useState<Criteria>(() => emptyCriteria(ownDepartment))
  const [applied, setApplied] = useState<OfferSearch>(() => toSearch(emptyCriteria(ownDepartment), 1))
  const [chosen, setChosen] = useState<string | null>(null)

  const { departments } = useOfferDepartments()
  const { users } = useOfferUsers()
  const statuses = useOfferTypeValues(offerTypeGroups.status).values
  const { carrierTypes } = useCarrierTypes()

  const { data, isFetching, error } = useQuery({
    queryKey: offerSearchQueryKey(applied),
    queryFn: () => offerApi.search(applied),
    placeholderData: keepPreviousData,
  })
  const items = useMemo(() => data?.items ?? [], [data])

  // Namen von Kunde und Sachbearbeiter: je Seite ein Aufruf mit allen Ids (Vertrag K-2, V-05).
  const addressIds = useMemo(() => [...new Set(items.map((item) => item.addressId).filter((value): value is string => value !== null))], [items])
  const clerkIds = useMemo(() => [...new Set(items.map((item) => item.clerkUserId).filter((value): value is string => value !== null))], [items])
  const addressNames = useQuery({
    queryKey: addressOptionsByIdsQueryKey(addressIds),
    queryFn: () => addressApi.optionsByIds(addressIds),
    enabled: addressIds.length > 0,
  })
  const clerkNames = useQuery({
    queryKey: userOptionsByIdsQueryKey(clerkIds),
    queryFn: () => usersApi.optionsByIds(clerkIds),
    enabled: clerkIds.length > 0,
  })
  const addressNameOf = useMemo(() => new Map((addressNames.data ?? []).map((address) => [address.id, address.displayName])), [addressNames.data])
  const clerkNameOf = useMemo(() => new Map((clerkNames.data ?? []).map((user) => [user.id, userOptionName(user)])), [clerkNames.data])

  const set = <K extends keyof Criteria>(key: K, value: Criteria[K]) => setCriteria((current) => ({ ...current, [key]: value }))

  const department = departments.find((entry) => entry.id === criteria.departmentId)
  const branches = (department?.branches ?? []).filter((branch) => !branch.isDeleted)
  const volumeInvalid = volumeOf(criteria.volume) === null

  const start = (event?: FormEvent) => {
    event?.preventDefault()
    if (volumeInvalid) {
      document.getElementById(id('volume'))?.focus()
      return
    }
    setChosen(null)
    setApplied(toSearch(criteria, 1))
  }

  const reset = () => {
    const next = emptyCriteria(ownDepartment)
    setCriteria(next)
    setChosen(null)
    setApplied(toSearch(next, 1))
  }

  const goTo = (page: number) => {
    setChosen(null)
    setApplied((current) => ({ ...current, page }))
  }

  return (
    <Dialog title="suche Offerte" size="xl" onClose={onClose}>
      <div className="flex flex-col gap-3">
        <form onSubmit={start} noValidate>
          <div className="grid gap-x-6 gap-y-2 md:grid-cols-2">
            <FormGrid className="h-min grid-cols-[10rem_minmax(0,1fr)]">
              <Label htmlFor={id('department')}>Bereich</Label>
              <Select
                id={id('department')}
                disabled={!isAdministrator}
                title={isAdministrator ? undefined : 'Gesucht wird im eigenen Bereich.'}
                value={criteria.departmentId}
                onChange={(event) => setCriteria((current) => ({ ...current, departmentId: event.target.value, branchId: '' }))}
              >
                <option value="">{isAdministrator ? '(alle Bereiche)' : '(eigener Bereich)'}</option>
                {departments
                  .filter((entry) => !entry.isDeleted || entry.id === criteria.departmentId)
                  .map((entry) => (
                    <option key={entry.id} value={entry.id}>
                      {entry.name}
                    </option>
                  ))}
              </Select>

              <Label htmlFor={id('branch')}>Sparte</Label>
              <Select id={id('branch')} value={criteria.branchId} onChange={(event) => set('branchId', event.target.value)}>
                <option value="">(alle Sparten)</option>
                {branches.map((branch) => (
                  <option key={branch.id} value={branch.id}>
                    {branch.name}
                  </option>
                ))}
              </Select>

              <Label htmlFor={id('number-from')}>Offertennr.</Label>
              <div className="flex items-center gap-2">
                <TextInput id={id('number-from')} maxLength={50} value={criteria.numberFrom} onChange={(event) => set('numberFrom', event.target.value)} />
                <span className="text-sm text-ink-muted">..</span>
                <TextInput aria-label="Offertennr. bis" maxLength={50} value={criteria.numberTo} onChange={(event) => set('numberTo', event.target.value)} />
              </div>

              <Label htmlFor={id('date-from')}>Offertendatum</Label>
              <div className="flex items-center gap-2">
                <TextInput id={id('date-from')} type="date" className="min-w-0" value={criteria.dateFrom} onChange={(event) => set('dateFrom', event.target.value)} />
                <span className="text-sm text-ink-muted">..</span>
                <TextInput aria-label="Offertendatum bis" type="date" className="min-w-0" value={criteria.dateTo} onChange={(event) => set('dateTo', event.target.value)} />
              </div>

              <Label htmlFor={id('status')}>Status</Label>
              <Select id={id('status')} value={criteria.statusNumber} onChange={(event) => set('statusNumber', event.target.value)}>
                <option value="">(alle)</option>
                {typeOptions(statuses, 0).map((option) => (
                  <option key={option.value} value={option.value}>
                    {option.label}
                  </option>
                ))}
              </Select>

              <Label htmlFor={id('clerk')}>Sachbearbeiter/Berater</Label>
              <div className="flex items-center gap-2">
                <Select id={id('clerk')} value={criteria.clerkUserId} onChange={(event) => set('clerkUserId', event.target.value)}>
                  <option value="">(alle)</option>
                  {userOptions(users, null, isClerk).map((option) => (
                    <option key={option.value} value={option.value}>
                      {option.label}
                    </option>
                  ))}
                </Select>
                <span className="text-sm text-ink-muted">/</span>
                <Select aria-label="Berater/Vermittler" value={criteria.consultantUserId} onChange={(event) => set('consultantUserId', event.target.value)}>
                  <option value="">(alle)</option>
                  {userOptions(users, null, isConsultant).map((option) => (
                    <option key={option.value} value={option.value}>
                      {option.label}
                    </option>
                  ))}
                </Select>
              </div>
            </FormGrid>

            <FormGrid className="h-min grid-cols-[10rem_minmax(0,1fr)]">
              <Label htmlFor={id('search')}>Suche</Label>
              <TextInput
                id={id('search')}
                placeholder="Nummer, Titel, Name einer Etappenadresse"
                maxLength={200}
                value={criteria.search}
                onChange={(event) => set('search', event.target.value)}
              />

              <Label htmlFor={id('reference')}>Referenz</Label>
              <TextInput id={id('reference')} maxLength={100} value={criteria.reference} onChange={(event) => set('reference', event.target.value)} />

              <Label htmlFor={id('volume')}>Volumen</Label>
              <Field error={volumeInvalid ? 'Bitte eine Zahl ab 0 mit höchstens zwei Nachkommastellen.' : undefined}>
                <div className="flex items-center gap-2">
                  <NumberInput
                    id={id('volume')}
                    className="w-28"
                    inputMode="decimal"
                    maxLength={14}
                    invalid={volumeInvalid}
                    value={criteria.volume}
                    onChange={(event) => set('volume', event.target.value)}
                  />
                  <span className="text-sm text-ink-muted">m³</span>
                </div>
              </Field>

              <Label htmlFor={id('carrier-type')}>Verkehrsträger</Label>
              <Select id={id('carrier-type')} value={criteria.carrierTypeNumber} onChange={(event) => set('carrierTypeNumber', event.target.value)}>
                <option value="">(alle)</option>
                {carrierTypeOptions(carrierTypes, criteria.carrierTypeNumber === '' ? 0 : Number(criteria.carrierTypeNumber)).map((option) => (
                  <option key={option.value} value={String(option.value)}>
                    {option.label}
                  </option>
                ))}
              </Select>

              <Label htmlFor={id('ets')}>ETS/ETA Ort</Label>
              <div className="flex items-center gap-2">
                <TextInput id={id('ets')} placeholder="ETS" maxLength={200} value={criteria.etsCity} onChange={(event) => set('etsCity', event.target.value)} />
                <span className="text-sm text-ink-muted">/</span>
                <TextInput aria-label="ETA Ort" placeholder="ETA" maxLength={200} value={criteria.etaCity} onChange={(event) => set('etaCity', event.target.value)} />
              </div>

              <Label htmlFor={id('loading')}>Lade-/Abladeadresse</Label>
              <div className="flex items-center gap-2">
                <TextInput id={id('loading')} placeholder="Ort" maxLength={200} value={criteria.loadingCity} onChange={(event) => set('loadingCity', event.target.value)} />
                <span className="text-sm text-ink-muted">/</span>
                <TextInput aria-label="Abladeadresse (Ort)" placeholder="Ort" maxLength={200} value={criteria.unloadingCity} onChange={(event) => set('unloadingCity', event.target.value)} />
              </div>

              <Label htmlFor={id('address-search')}>Kundenadresse</Label>
              <div className="min-w-0">
                <AddressPicker
                  inputId={id('address-search')}
                  label="Kundenadresse suchen"
                  onPick={(address) =>
                    setCriteria((current) =>
                      current.addresses.some((entry) => entry.id === address.id) ? current : { ...current, addresses: [...current.addresses, address] },
                    )
                  }
                />
                {criteria.addresses.length > 0 && (
                  <div className="mt-1 flex flex-wrap gap-1">
                    {criteria.addresses.map((address) => (
                      <Chip
                        key={address.id}
                        removeLabel={`${address.displayName} entfernen`}
                        onRemove={() => set('addresses', criteria.addresses.filter((entry) => entry.id !== address.id))}
                      >
                        {address.displayName || '(ohne Namen)'}
                      </Chip>
                    ))}
                  </div>
                )}
              </div>
            </FormGrid>
          </div>
          <div className="mt-2 flex gap-2">
            <Button type="submit" icon="search" disabled={isFetching}>
              {isFetching ? 'Sucht …' : 'Suchen'}
            </Button>
          </div>
        </form>

        <div className="max-h-80 overflow-y-auto">
          <Table dense singleLine>
            <TableHead>
              <tr>
                <Th className="w-36">Offertennr.</Th>
                <Th className="w-32">Offertendatum</Th>
                <Th>Kunde</Th>
                <Th className="w-28" numeric>
                  Betrag
                </Th>
                <Th className="w-56">Sachbearbeiter</Th>
              </tr>
            </TableHead>
            <tbody>
              {items.map((item) => {
                const isChosen = item.id === chosen
                return (
                  <Tr key={item.id} selected={isChosen} onDoubleClick={() => onOpen(item.id)}>
                    <Td flush>
                      <CellButton selected={isChosen} onClick={() => setChosen(item.id)}>
                        {item.number}
                        {item.editionNumber > 1 && <span className="ml-1 text-xs text-ink-subtle">V{item.editionNumber}</span>}
                      </CellButton>
                    </Td>
                    <Td className="tabular-nums">{formatDate(item.offerDate)}</Td>
                    <Td>{item.addressId === null ? '' : (addressNameOf.get(item.addressId) ?? '…')}</Td>
                    <Td numeric>{item.totalExclVat === null ? '' : formatAmount(item.totalExclVat)}</Td>
                    <Td>{item.clerkUserId === null ? '' : (clerkNameOf.get(item.clerkUserId) ?? '…')}</Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {error && <ListMessage dense>{(error as Error).message}</ListMessage>}
          {!error && !isFetching && items.length === 0 && <ListMessage dense>Keine Offerte gefunden.</ListMessage>}
        </div>
        <Bar position="bottom">
          <span>{data ? (data.totalCount === 1 ? '1 Offerte' : `${data.totalCount} Offerten`) : ''}</span>
          <Pager
            className="ml-auto"
            page={data?.page ?? applied.page}
            totalPages={data?.totalPages ?? 0}
            busy={isFetching}
            onPrevious={() => goTo(Math.max(1, applied.page - 1))}
            onNext={() => goTo(applied.page + 1)}
          />
        </Bar>

        <DialogActions>
          <Button onClick={onClose}>Abbrechen</Button>
          <Button onClick={reset}>Zurücksetzen</Button>
          <Button variant="primary" disabled={chosen === null} onClick={() => chosen !== null && onOpen(chosen)}>
            Ok
          </Button>
        </DialogActions>
      </div>
    </Dialog>
  )
}
