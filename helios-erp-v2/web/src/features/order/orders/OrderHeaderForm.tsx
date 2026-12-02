import { orderStatusLabel } from '../../../lib/orderStatus'
import { useQuery } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { Button, Checkbox, Chip, Field, FieldHint, FormGrid, Label, Select, TabBar, TabButton, Textarea, TextInput } from '../../../components/ui'
import type { AddressOption } from '../../address/addresses/addressApi'
import { customerApi, customerOptionQueryKey } from '../../customer/customers/customerApi'
import { itemPriceApi, priceListOptionsQueryKey } from '../../item/prices/itemPriceApi'
import { formatDossierNumber } from '../../project/dossiers/dossierApi'
import { OfferAddressBox } from '../../quotation/offers/OfferAddressBox'
import { apiDate, apiId, apiTime, type SelectOption, shortTime, typeOptions } from '../../quotation/offers/offerDrafts'
import { isClerk, isConsultant, isSalesPerson, useOfferDepartments, useOfferTypeValues, useOfferUsers, userOptions } from '../../quotation/offers/OfferHeaderForm'
import { OfferSaveForm, type OfferSaving } from '../../quotation/offers/OfferSaveForm'
import type { UserOption } from '../../systemadmin/users/usersApi'
import { customerLabel, OrderCustomerPicker } from './OrderCustomerPicker'
import { type Order, orderLanguages, orderLimits, type OrderTotals, orderTypeGroups } from './orderApi'
import type { HeadDraft } from './orderDrafts'
import { OrderTotalsPanel } from './OrderTotalsPanel'
import { formatOrderNumber } from '../../../lib/orderNumber'
import { rentAccountApi, rentOpenGoodsQueryKey } from '../../warehouse/rentaccounts/rentAccountApi'

// Oberer Teil des Reiters «Allgemein» (Order.resolved.xml:1694-1942): drei Bereiche nebeneinander
// wie im Original (0.5* / 0.5* / 300 px): «Auftrag», «Kunde» und «Währung und Beträge». Bereich,
// Sparte, Nummern und Status sind gesperrt wie im Original; die Nummern vergibt der Server bei der
// Anlage. Die Bereiche stehen nebeneinander, sobald die Maske dafür breit genug ist (`@container`),
// sonst untereinander – nichts wird überdeckt.

type OrderSubTab = 'order' | 'cleaning' | 'object'
type CustomerSubTab = 'general' | 'debitor' | 'more'

interface Props {
  order: Order
  draft: HeadDraft
  set: <K extends keyof HeadDraft>(key: K, value: HeadDraft[K]) => void
  patch: (values: Partial<HeadDraft>) => void
  /** Alle Felder gesperrt: kein Recht, Auftrag gesperrt, lädt oder speichert. */
  disabled: boolean
  fieldError: (key: string) => string | undefined
  saving: OfferSaving
  /** Dossier-Nr. (vom Server oder nachgelesen); `null` ohne Dossier. */
  dossierNumber: number | null
  /** Nummer des Referenzauftrags; `null` ohne. */
  sourceOrderNumber: number | null
  totals: OrderTotals | undefined
  totalsError: Error | null
  headDirty: boolean
  refreshingRate: boolean
  onRefreshRate: () => void
  /** «…» beim Debitor: Maske «Kunde» öffnen. */
  onOpenCustomer: (customerId: string) => void
}

const id = (key: string) => `order-${key}`

export function OrderHeaderForm(props: Props) {
  const { order, draft, set, patch, disabled, fieldError, saving } = props
  const [orderTab, setOrderTab] = useState<OrderSubTab>('order')
  const [customerTab, setCustomerTab] = useState<CustomerSubTab>('general')

  // Eine Meldung zu einem Feld zeigt dessen Registerkarte, damit sie nicht verborgen bleibt.
  const orderTabError = fieldError('orderDate') ?? fieldError('externalUserId') ?? fieldError('title')
  const debitorError = fieldError('customerId')
  useEffect(() => {
    if (orderTabError !== undefined) {
      setOrderTab('order')
    }
  }, [orderTabError])
  useEffect(() => {
    if (debitorError !== undefined) {
      setCustomerTab('debitor')
    }
  }, [debitorError])

  const { departments } = useOfferDepartments()
  const { users } = useOfferUsers()
  const statuses = useOfferTypeValues(orderTypeGroups.status).values
  const orderTypes = useOfferTypeValues(orderTypeGroups.orderType).values
  const contactTypes = useOfferTypeValues(orderTypeGroups.contactType).values
  const deliveryTypes = useOfferTypeValues(orderTypeGroups.deliveryType).values
  const paymentTerms = useOfferTypeValues(orderTypeGroups.paymentTerm).values
  const cleaningStatuses = useOfferTypeValues(orderTypeGroups.cleaningStatus).values

  const priceListsQuery = useQuery({
    queryKey: priceListOptionsQueryKey(order.departmentId),
    queryFn: () => itemPriceApi.listOptions(order.departmentId),
    staleTime: 5 * 60_000,
  })
  const priceLists = priceListsQuery.data ?? []
  const unknownPriceList = draft.priceListId !== null && !priceLists.some((list) => list.id === draft.priceListId)

  const customerQuery = useQuery({
    queryKey: customerOptionQueryKey(draft.customerId ?? ''),
    queryFn: () => customerApi.option(draft.customerId ?? ''),
    enabled: draft.customerId !== null,
  })
  const customer = draft.customerId !== null && customerQuery.data?.id === draft.customerId ? customerQuery.data : undefined

  // Mietkonto VM-5 (R-44, AE R-39): Solange der Auftrag offene Güter im Mietkonto hat, ist der Debitor
  // gesperrt; der Server lehnt die Änderung ebenso ab. Ohne Antwort bleibt das Feld frei (der Server prüft).
  const openGoodsQuery = useQuery({
    queryKey: rentOpenGoodsQueryKey(order.id),
    queryFn: () => rentAccountApi.openGoods(order.id),
    enabled: order.id !== '',
    staleTime: 60_000,
    retry: false,
  })
  const debitorLocked = openGoodsQuery.data === true
  const debitorDisabled = disabled || debitorLocked

  const department = departments.find((entry) => entry.id === order.departmentId)
  const branch = department?.branches.find((entry) => entry.id === order.branchId)
  const departmentText = department ? `${department.name}${department.isDeleted ? ' (gelöscht)' : ''}` : ''
  const branchText = order.branchId === null ? '' : branch ? `${branch.name}${branch.isDeleted ? ' (gelöscht)' : ''}` : '…'
  const statusText = orderStatusLabel(statuses, order.status)
  const languageText = orderLanguages.find((entry) => entry.value === order.language)?.label ?? order.language

  /** Kundenadresse gewählt: Ohne Debitor wird der Kunde dieser Adresse vorgeschlagen (wie in der Offerte). */
  const pickCustomerAddress = (address: AddressOption) => {
    patch({ customerAddressId: address.id, customerContactId: null })
    if (draft.customerId !== null || debitorLocked) {
      return
    }
    const paymentTermEmpty = draft.paymentTermNumber === 0
    void customerApi
      .options({ addressId: address.id, pageSize: 1 })
      .then((page) => {
        const found = page.items[0]
        if (found) {
          patch({ customerId: found.id, ...(paymentTermEmpty && found.paymentTermNumber > 0 ? { paymentTermNumber: found.paymentTermNumber } : {}) })
        }
      })
      .catch(() => {
        // Ohne Antwort bleibt der Debitor leer; er lässt sich unter «Debitor» wählen.
      })
  }

  const typeSelect = (key: 'orderTypeNumber' | 'contactTypeNumber' | 'deliveryTypeNumber' | 'paymentTermNumber' | 'cleaningStatusNumber', values: Parameters<typeof typeOptions>[0], label?: string) => (
    <Select
      id={id(key)}
      aria-label={label}
      disabled={disabled}
      aria-invalid={fieldError(key) !== undefined}
      value={String(draft[key])}
      onChange={(event) => set(key, Number(event.target.value))}
    >
      <option value="0">(keine Auswahl)</option>
      {typeOptions(values, draft[key]).map((option) => (
        <option key={option.value} value={option.value}>
          {option.label}
        </option>
      ))}
    </Select>
  )

  const userSelect = (key: 'responsibleUserId' | 'externalUserId' | 'accountManagerUserId', filter: (user: UserOption) => boolean) => (
    <Select
      id={id(key)}
      disabled={disabled}
      aria-invalid={fieldError(key) !== undefined}
      aria-required={key === 'externalUserId'}
      value={draft[key] ?? ''}
      onChange={(event) => set(key, apiId(event.target.value))}
    >
      <option value="">(keine Auswahl)</option>
      {userOptions(users, draft[key], filter).map((option: SelectOption) => (
        <option key={option.value} value={option.value}>
          {option.label}
        </option>
      ))}
    </Select>
  )

  const textInput = (key: 'title' | 'contact1' | 'contact2' | 'phone1' | 'phone2' | 'mobile' | 'internalCostCenter' | 'email' | 'customerReference', maxLength: number, label?: string) => (
    <TextInput
      id={id(key)}
      aria-label={label}
      maxLength={maxLength}
      disabled={disabled}
      aria-invalid={fieldError(key) !== undefined}
      value={draft[key]}
      onChange={(event) => set(key, event.target.value)}
    />
  )

  return (
    <div className="@container">
      <div className="grid gap-x-6 gap-y-4 @[46rem]:grid-cols-2 @[72rem]:grid-cols-[minmax(0,1fr)_minmax(0,1fr)_20rem]">
        {/* ---- Auftrag ------------------------------------------------------------------- */}
        <OfferSaveForm saving={saving} label="Auftrag" className="min-w-0">
          <TabBar title="Auftrag">
            <TabButton current={orderTab} tab="order" onSelect={setOrderTab}>
              Auftrag
            </TabButton>
            <TabButton current={orderTab} tab="cleaning" onSelect={setOrderTab}>
              Reinigungsauftrag/Relocation
            </TabButton>
            <TabButton current={orderTab} tab="object" onSelect={setOrderTab}>
              Objekt/Volumen
            </TabButton>
          </TabBar>
          <div className="pt-3">
            {orderTab === 'order' && (
              <FormGrid className="grid-cols-[9.5rem_minmax(0,1fr)]">
                <Label htmlFor={id('department')}>Bereich/Sparte</Label>
                <div className="flex flex-wrap gap-2">
                  <TextInput id={id('department')} className="min-w-40 flex-1" readOnly title={departmentText} value={departmentText} />
                  <TextInput aria-label="Sparte" className="min-w-28 flex-1" readOnly title={branchText} value={branchText} />
                </div>

                <Label htmlFor={id('dossierNumber')}>Dossier-/Auftrags-Nr.</Label>
                <div className="flex flex-wrap gap-2">
                  <TextInput id={id('dossierNumber')} className="w-32" readOnly value={formatDossierNumber(props.dossierNumber)} />
                  <TextInput aria-label="Auftrags-Nr." className="w-32" readOnly value={formatOrderNumber(order.number)} />
                </div>

                <Label htmlFor={id('sourceOrderNumber')}>Referenz Auftrags-Nr.</Label>
                <TextInput id={id('sourceOrderNumber')} readOnly value={formatOrderNumber(props.sourceOrderNumber)} />

                <Label htmlFor={id('orderTypeNumber')}>Auftragstyp</Label>
                <Field error={fieldError('orderTypeNumber')}>{typeSelect('orderTypeNumber', orderTypes)}</Field>

                <Label htmlFor={id('title')}>Titel</Label>
                <Field error={fieldError('title')}>{textInput('title', orderLimits.title)}</Field>

                <Label htmlFor={id('status')}>Status/Datum</Label>
                <Field error={fieldError('orderDate')}>
                  <div className="flex flex-wrap gap-2">
                    <TextInput id={id('status')} className="min-w-36 flex-1" readOnly title={statusText} value={statusText} />
                    <TextInput
                      id={id('orderDate')}
                      aria-label="Auftragsdatum"
                      type="date"
                      className="w-40"
                      required
                      disabled={disabled}
                      aria-invalid={fieldError('orderDate') !== undefined}
                      value={draft.orderDate}
                      onChange={(event) => set('orderDate', event.target.value)}
                    />
                  </div>
                </Field>

                <Label htmlFor={id('responsibleUserId')}>Sachbearbeiter</Label>
                <Field error={fieldError('responsibleUserId')}>{userSelect('responsibleUserId', isClerk)}</Field>

                <Label htmlFor={id('externalUserId')} required>
                  Berater/Vermittler
                </Label>
                <Field error={fieldError('externalUserId')}>{userSelect('externalUserId', isConsultant)}</Field>

                <Label htmlFor={id('accountManagerUserId')}>Verkäufer</Label>
                <Field error={fieldError('accountManagerUserId')}>{userSelect('accountManagerUserId', isSalesPerson)}</Field>

                {/* Neu gegenüber dem Original: Sprache der Texte und Papiere, fest seit der Anlage (Vertrag 2.7). */}
                <Label htmlFor={id('language')}>Sprache</Label>
                <TextInput id={id('language')} className="max-w-44" readOnly value={languageText} />
              </FormGrid>
            )}

            {orderTab === 'cleaning' && (
              <div className="@container">
                <div className="grid gap-4 @[30rem]:grid-cols-[minmax(0,1fr)_15rem]">
                  <OfferAddressBox
                    id={id('cleaning')}
                    title="Reinigungsfirma"
                    role="CleaningCompany"
                    addressId={draft.cleaningCompanyAddressId}
                    disabled={disabled}
                    error={fieldError('cleaningCompanyAddressId')}
                    onPick={(address) => set('cleaningCompanyAddressId', address.id)}
                    onClear={() => set('cleaningCompanyAddressId', null)}
                  />
                  <FormGrid className="h-min grid-cols-[3.5rem_minmax(0,1fr)]">
                    <Label htmlFor={id('cleaningStatusNumber')}>Status</Label>
                    <Field error={fieldError('cleaningStatusNumber')}>{typeSelect('cleaningStatusNumber', cleaningStatuses)}</Field>
                  </FormGrid>
                </div>
              </div>
            )}

            {orderTab === 'object' && (
              <div className="flex flex-col gap-3">
                <Field label="Objekt" htmlFor={id('objectDescription')} layout="stacked" error={fieldError('objectDescription')}>
                  <TextInput
                    id={id('objectDescription')}
                    maxLength={orderLimits.longText}
                    disabled={disabled}
                    value={draft.objectDescription}
                    onChange={(event) => set('objectDescription', event.target.value)}
                  />
                </Field>
                <Field label="Volumen" htmlFor={id('volume')} layout="stacked" error={fieldError('volume')}>
                  <Textarea id={id('volume')} rows={6} maxLength={orderLimits.longText} disabled={disabled} value={draft.volume} onChange={(event) => set('volume', event.target.value)} />
                </Field>
              </div>
            )}
          </div>
        </OfferSaveForm>

        {/* ---- Kunde --------------------------------------------------------------------- */}
        <OfferSaveForm saving={saving} label="Kunde" className="min-w-0">
          <TabBar title="Kunde">
            <TabButton current={customerTab} tab="general" onSelect={setCustomerTab}>
              Allgemein
            </TabButton>
            <TabButton current={customerTab} tab="debitor" onSelect={setCustomerTab}>
              Debitor
            </TabButton>
            <TabButton current={customerTab} tab="more" onSelect={setCustomerTab}>
              weitere Angaben
            </TabButton>
          </TabBar>
          <div className="pt-3">
            {customerTab === 'general' && (
              <div className="@container">
                <div className="grid gap-4 @[42rem]:grid-cols-[minmax(0,0.9fr)_minmax(0,1fr)]">
                  <OfferAddressBox
                    id={id('address')}
                    title="Kundenadresse"
                    addressId={draft.customerAddressId}
                    contactId={draft.customerContactId}
                    disabled={disabled}
                    error={fieldError('customerAddressId')}
                    onPick={pickCustomerAddress}
                    onClear={() => patch({ customerAddressId: null, customerContactId: null })}
                    onContactChange={(contactId) => set('customerContactId', contactId)}
                  />
                  <FormGrid className="h-min grid-cols-[8.5rem_minmax(0,1fr)]">
                    <Label htmlFor={id('contact1')}>Kontakt</Label>
                    <Field error={fieldError('contact1')}>{textInput('contact1', orderLimits.contact)}</Field>

                    <Label htmlFor={id('contactTypeNumber')}>Kontaktart</Label>
                    <Field error={fieldError('contactTypeNumber')}>{typeSelect('contactTypeNumber', contactTypes)}</Field>

                    <Label htmlFor={id('firstContactDate')}>Kontakt Datum</Label>
                    <Field error={fieldError('firstContactDate')}>
                      <TextInput
                        id={id('firstContactDate')}
                        type="date"
                        className="w-40"
                        disabled={disabled}
                        value={draft.firstContactDate ?? ''}
                        onChange={(event) => set('firstContactDate', apiDate(event.target.value))}
                      />
                    </Field>

                    <Label htmlFor={id('deliveryTypeNumber')}>Versand</Label>
                    <Field error={fieldError('deliveryTypeNumber')}>{typeSelect('deliveryTypeNumber', deliveryTypes)}</Field>

                    <Label htmlFor={id('paymentTermNumber')}>Zahlungskondition</Label>
                    <Field error={fieldError('paymentTermNumber')}>{typeSelect('paymentTermNumber', paymentTerms)}</Field>

                    <span />
                    <Field error={fieldError('surveyDate')}>
                      <div className="flex flex-wrap items-center gap-2">
                        <Checkbox
                          fieldHeight
                          disabled={disabled}
                          checked={draft.isVisitRequired}
                          onChange={(checked) => patch(checked ? { isVisitRequired: true } : { isVisitRequired: false, surveyDate: null })}
                        >
                          Besichtigung
                        </Checkbox>
                        <TextInput
                          id={id('surveyDate')}
                          type="date"
                          aria-label="Datum der Besichtigung"
                          className="w-40"
                          disabled={disabled || !draft.isVisitRequired}
                          value={draft.surveyDate ?? ''}
                          onChange={(event) => set('surveyDate', apiDate(event.target.value))}
                        />
                      </div>
                    </Field>

                    <Label htmlFor={id('priceListId')}>Preisliste</Label>
                    <Field error={fieldError('priceListId')}>
                      <Select id={id('priceListId')} disabled={disabled} value={draft.priceListId ?? ''} onChange={(event) => set('priceListId', apiId(event.target.value))}>
                        <option value="">(Standard der Firma)</option>
                        {priceLists.map((list) => (
                          <option key={list.id} value={list.id}>
                            {list.name}
                          </option>
                        ))}
                        {unknownPriceList && <option value={draft.priceListId ?? ''}>{priceListsQuery.isFetching ? '…' : '(nicht mehr vorhanden)'}</option>}
                      </Select>
                    </Field>
                  </FormGrid>
                </div>
              </div>
            )}

            {customerTab === 'debitor' && (
              <div className="max-w-xl">
                <Label htmlFor={id('customerId')} stacked required>
                  Kunde
                </Label>
                <Field error={fieldError('customerId')}>
                  {draft.customerId === null ? (
                    <OrderCustomerPicker inputId={id('customerId')} label="Kunde (Debitor) suchen" disabled={debitorDisabled} onPick={(picked) => set('customerId', picked.id)} />
                  ) : (
                    <div className="flex flex-wrap items-center gap-2">
                      <Chip
                        removeLabel="Debitor entfernen"
                        disabled={debitorDisabled}
                        onRemove={debitorDisabled ? undefined : () => set('customerId', null)}
                        title={customer ? customerLabel(customer) : undefined}
                      >
                        {customer ? customerLabel(customer) : customerQuery.isError ? '(nicht lesbar)' : '…'}
                      </Chip>
                      <Button size="sm" title="Maske «Kunde» öffnen" onClick={() => draft.customerId !== null && props.onOpenCustomer(draft.customerId)}>
                        …
                      </Button>
                    </div>
                  )}
                </Field>
                {customer?.isBlocked === true && <FieldHint tone="warning">Der Kunde ist gesperrt; der Auftrag lässt sich nicht ändern (R-34).</FieldHint>}
                {debitorLocked && <FieldHint tone="warning">Der Debitor kann nicht geändert werden, solange der Auftrag offene Güter im Mietkonto hat.</FieldHint>}
              </div>
            )}

            {customerTab === 'more' && (
              <FormGrid className="grid-cols-[8.5rem_minmax(0,1fr)]">
                <Label htmlFor={id('customerReference')}>Referenz</Label>
                <Field error={fieldError('customerReference')}>{textInput('customerReference', orderLimits.customerReference)}</Field>

                <Label htmlFor={id('contact2')}>2. Kontakt</Label>
                <Field error={fieldError('contact2')}>{textInput('contact2', orderLimits.contact)}</Field>

                <Label htmlFor={id('phone1')}>Telefon</Label>
                <Field error={fieldError('phone1') ?? fieldError('phone2')}>
                  <div className="flex flex-wrap gap-2">
                    <div className="min-w-32 flex-1">{textInput('phone1', orderLimits.phone)}</div>
                    <div className="min-w-32 flex-1">{textInput('phone2', orderLimits.phone, 'Telefon 2')}</div>
                  </div>
                </Field>

                <Label htmlFor={id('mobile')}>Mobile/Int. KST</Label>
                <Field error={fieldError('mobile') ?? fieldError('internalCostCenter')}>
                  <div className="flex flex-wrap gap-2">
                    <div className="min-w-32 flex-1">{textInput('mobile', orderLimits.phone)}</div>
                    <div className="min-w-32 flex-1">{textInput('internalCostCenter', orderLimits.phone, 'Interne Kostenstelle')}</div>
                  </div>
                </Field>

                <Label htmlFor={id('email')}>E-mail</Label>
                <Field error={fieldError('email')}>{textInput('email', orderLimits.email)}</Field>

                <Label htmlFor={id('reachableFrom')} className="whitespace-normal">
                  Zeiten der Erreichbarkeit
                </Label>
                <Field error={fieldError('reachableFrom') ?? fieldError('reachableTo')}>
                  <div className="flex flex-wrap items-center gap-2">
                    <TextInput
                      id={id('reachableFrom')}
                      type="time"
                      step={900}
                      className="w-32"
                      disabled={disabled}
                      value={shortTime(draft.reachableFrom)}
                      onChange={(event) => set('reachableFrom', apiTime(event.target.value))}
                    />
                    <span className="text-sm text-ink-muted">,</span>
                    <TextInput
                      type="time"
                      step={900}
                      aria-label="Erreichbar bis"
                      className="w-32"
                      disabled={disabled}
                      value={shortTime(draft.reachableTo)}
                      onChange={(event) => set('reachableTo', apiTime(event.target.value))}
                    />
                  </div>
                </Field>
              </FormGrid>
            )}
          </div>
        </OfferSaveForm>

        {/* ---- Währung und Beträge ------------------------------------------------------- */}
        <OfferSaveForm saving={saving} label="Währung und Beträge" className="min-w-0">
          <OrderTotalsPanel
            order={order}
            draft={draft}
            patch={patch}
            disabled={disabled}
            totals={props.totals}
            totalsError={props.totalsError}
            headDirty={props.headDirty}
            refreshingRate={props.refreshingRate}
            onRefreshRate={props.onRefreshRate}
            fieldError={fieldError}
          />
        </OfferSaveForm>
      </div>
    </div>
  )
}
