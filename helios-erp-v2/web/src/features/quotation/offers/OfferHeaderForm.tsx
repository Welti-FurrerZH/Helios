import { useQuery } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { Checkbox, Field, FieldHint, FormGrid, Label, Section, Select, TabBar, TabButton, Textarea, TextInput } from '../../../components/ui'
import type { AddressOption } from '../../address/addresses/addressApi'
import { customerApi, customerOptionQueryKey } from '../../customer/customers/customerApi'
import { type DepartmentOption, departmentsApi } from '../../systemadmin/departments/departmentsApi'
import { type TypeValueItem, typeLookupQueryKey, typesApi } from '../../systemadmin/types/typesApi'
import { type UserOption, userOptionName, userOptionsQueryKey, usersApi } from '../../systemadmin/users/usersApi'
import { OfferAddressBox } from './OfferAddressBox'
import { OfferSaveForm, type OfferSaving } from './OfferSaveForm'
import { offerLanguages, offerLimits, offerStatus, offerTypeGroups } from './offerApi'
import { apiDate, apiId, apiTime, type HeadDraft, type SelectOption, shortTime, typeOptions } from './offerDrafts'
import { byOrder, offerHeaderParts } from './offerTabRegistry'
import type { OfferPartProps } from './offerTypes'

// Oberer Teil des Reiters «Allgemein» (Quotation.resolved.xml:1440-1690): drei Bereiche
// nebeneinander wie im Original (0.5* / 0.5* / 300 px): «Offerte», «Kunde» und «Währung und
// Beträge». Den dritten Bereich zeichnet Paket 2 (`offerHeaderParts`): Preisliste, Fremdwährung,
// Pauschal, Beträge und Gesamtrabatt werden dort gezeigt und mit einem eigenen Befehl gespeichert
// (Entwurf Offerte 8.1); die Preisliste steht deshalb nicht mehr unter «Kunde › Allgemein».

export const departmentOptionsParams = { includeDeleted: true } as const
export const departmentOptionsQueryKey = ['systemadmin', 'departments', 'options', departmentOptionsParams] as const

const typeLookup = { order: 'Number', includeDeleted: true } as const

/** Werte eines Typs für eine Auswahlliste (auch gelöschte, damit ein gespeicherter Wert beschriftet bleibt). */
export function useOfferTypeValues(groupKey: number): { values: TypeValueItem[]; failed: boolean } {
  const query = useQuery({ queryKey: typeLookupQueryKey(groupKey, typeLookup), queryFn: () => typesApi.lookup(groupKey, typeLookup) })
  return { values: query.data ?? noTypeValues, failed: query.isError }
}

/** Benutzer der Firma, auch gesperrte und gelöschte, damit gespeicherte Zuständige beschriftet bleiben. */
export function useOfferUsers(): { users: UserOption[]; failed: boolean } {
  const query = useQuery({ queryKey: userOptionsQueryKey(true, true), queryFn: () => usersApi.options(true, true) })
  return { users: query.data ?? noUsers, failed: query.isError }
}

export function useOfferDepartments(): { departments: DepartmentOption[]; failed: boolean } {
  const query = useQuery({ queryKey: departmentOptionsQueryKey, queryFn: () => departmentsApi.options(departmentOptionsParams) })
  return { departments: query.data ?? noDepartments, failed: query.isError }
}

const noTypeValues: TypeValueItem[] = []
const noUsers: UserOption[] = []
const noDepartments: DepartmentOption[] = []

/**
 * Auswahl der Benutzer wie im Original (Quotation.resolved.xml:1093-1097): Sachbearbeiter = nicht
 * «Vermittler»; Berater/Vermittler = «Aussendienst» oder «Vermittler»; Verkäufer = «Aussendienst»
 * und nicht «Vermittler». Gesperrte und gelöschte Benutzer stehen nur zur Auswahl, wenn sie schon
 * gespeichert sind.
 */
export function userOptions(users: readonly UserOption[], current: string | null, filter: (user: UserOption) => boolean): SelectOption[] {
  const options = users
    .filter((user) => !user.isLocked && !user.isDeleted && user.isCompanyMember && filter(user))
    .map((user) => ({ value: user.id, label: userOptionName(user) }))
  if (current !== null && !options.some((option) => option.value === current)) {
    const known = users.find((user) => user.id === current)
    options.push({
      value: current,
      label: known ? `${userOptionName(known)}${known.isDeleted ? ' (gelöscht)' : known.isLocked ? ' (gesperrt)' : ''}` : '(nicht mehr vorhanden)',
    })
  }
  return options
}

export const isClerk = (user: UserOption) => !user.isMiddleman
export const isConsultant = (user: UserOption) => user.isFieldStaff || user.isMiddleman
export const isSalesPerson = (user: UserOption) => user.isFieldStaff && !user.isMiddleman

type OfferSubTab = 'offer' | 'cleaning' | 'object'
type CustomerSubTab = 'general' | 'invoice' | 'more'

interface Props {
  draft: HeadDraft
  set: <K extends keyof HeadDraft>(key: K, value: HeadDraft[K]) => void
  patch: (values: Partial<HeadDraft>) => void
  /** Offertnummer (vom Server vergeben, nur lesbar). */
  number: string
  /** Alle Felder gesperrt: kein Recht, lädt oder speichert. */
  disabled: boolean
  /** Umgewandelt (schreibgeschützt): nur Status und Ablehnung bleiben änderbar. */
  statusOnly: boolean
  isAdministrator: boolean
  /** Von Hand wählbare Status. */
  manualStatusNumbers: readonly number[]
  fieldError: (key: string) => string | undefined
  /** Eigenschaften für die Kästen der anderen Pakete; `null` ohne geladene Offerte. */
  partProps: OfferPartProps | null
  /** Enter in einem Feld speichert. */
  saving: OfferSaving
}

const id = (key: string) => `offer-${key}`

export function OfferHeaderForm({ draft, set, patch, number, disabled, statusOnly, isAdministrator, manualStatusNumbers, fieldError, partProps, saving }: Props) {
  const [offerTab, setOfferTab] = useState<OfferSubTab>('offer')
  const [customerTab, setCustomerTab] = useState<CustomerSubTab>('general')

  const { departments } = useOfferDepartments()
  const { users } = useOfferUsers()
  const statuses = useOfferTypeValues(offerTypeGroups.status).values
  const declineReasons = useOfferTypeValues(offerTypeGroups.declineReason).values
  const contactTypes = useOfferTypeValues(offerTypeGroups.contactType).values
  const deliveryTypes = useOfferTypeValues(offerTypeGroups.deliveryType).values
  const paymentTerms = useOfferTypeValues(offerTypeGroups.paymentTerm).values
  const cleaningStatuses = useOfferTypeValues(offerTypeGroups.cleaningStatus).values

  const customerQuery = useQuery({
    queryKey: customerOptionQueryKey(draft.customerId ?? ''),
    queryFn: () => customerApi.option(draft.customerId ?? ''),
    enabled: draft.customerId !== null,
  })
  const customer = draft.customerId !== null && customerQuery.data?.id === draft.customerId ? customerQuery.data : undefined

  /** Gesperrt sind alle Felder ausser Status und Ablehnung, solange die Offerte umgewandelt ist. */
  const locked = disabled || statusOnly
  const isDeclined = draft.statusNumber === offerStatus.declined

  const departmentOptions = useMemo(() => {
    const options: SelectOption[] = departments.filter((entry) => !entry.isDeleted).map((entry) => ({ value: entry.id, label: entry.name }))
    if (draft.departmentId !== '' && !options.some((option) => option.value === draft.departmentId)) {
      const known = departments.find((entry) => entry.id === draft.departmentId)
      options.push({ value: draft.departmentId, label: known ? `${known.name} (gelöscht)` : '…' })
    }
    return options
  }, [departments, draft.departmentId])

  const branchOptions = useMemo(() => {
    const department = departments.find((entry) => entry.id === draft.departmentId)
    const options: SelectOption[] = (department?.branches ?? []).filter((branch) => !branch.isDeleted).map((branch) => ({ value: branch.id, label: branch.name }))
    if (draft.branchId !== null && !options.some((option) => option.value === draft.branchId)) {
      const known = department?.branches.find((branch) => branch.id === draft.branchId)
      options.push({ value: draft.branchId, label: known ? `${known.name} (gelöscht)` : '(nicht mehr vorhanden)' })
    }
    return options
  }, [departments, draft.departmentId, draft.branchId])

  // Status: von Hand wählbar sind 1, 3, 11, 14, 15; ein anderer gespeicherter Wert bleibt stehen.
  const statusOptions = useMemo(() => typeOptions(statuses, draft.statusNumber, manualStatusNumbers), [statuses, draft.statusNumber, manualStatusNumbers])

  const pickCustomerAddress = (address: AddressOption) => {
    // Sprache der Offerte: Vorgabe ist die Sprache der Kundenadresse (Entwurf Offerte 3.2).
    const language = offerLanguages.some((entry) => entry.value === address.language) ? address.language : draft.language
    patch({ addressId: address.id, contactId: null, language })
    // Der Kunde gehört zur Adresse (Original: AddressBox mit «Address.Customer»); die Zahlungskondition
    // kommt aus dem Kunden, wenn die Offerte noch keine trägt (Entwurf 4.6).
    const paymentTermEmpty = draft.paymentTermNumber === 0
    void customerApi
      .options({ addressId: address.id, pageSize: 1, includeInactive: true, includeBlocked: true })
      .then((page) => {
        const found = page.items[0]
        patch(
          found
            ? { customerId: found.id, ...(paymentTermEmpty && found.paymentTermNumber > 0 ? { paymentTermNumber: found.paymentTermNumber } : {}) }
            : { customerId: null },
        )
      })
      .catch(() => {
        // Ohne Antwort bleibt der Kunde, wie er war; die Maske zeigt ihn unter der Adresse.
      })
  }

  const typeSelect = (key: 'contactTypeNumber' | 'deliveryTypeNumber' | 'paymentTermNumber' | 'cleaningStatusNumber', values: readonly TypeValueItem[]) => (
    <Select
      id={id(key)}
      disabled={locked}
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

  const userSelect = (key: 'clerkUserId' | 'consultantUserId' | 'salesUserId', filter: (user: UserOption) => boolean, label: string) => (
    <Select
      id={id(key)}
      aria-label={label}
      disabled={locked}
      aria-invalid={fieldError(key) !== undefined}
      aria-required={key !== 'salesUserId'}
      value={draft[key] ?? ''}
      onChange={(event) => set(key, apiId(event.target.value))}
    >
      <option value="">(keine Auswahl)</option>
      {userOptions(users, draft[key], filter).map((option) => (
        <option key={option.value} value={option.value}>
          {option.label}
        </option>
      ))}
    </Select>
  )

  const textInput = (
    key: 'title' | 'contactPerson1' | 'contactPerson2' | 'contactPhone1' | 'contactPhone2' | 'contactMobile' | 'contactFax' | 'contactEmail' | 'reference' | 'objectText',
    maxLength: number,
    label?: string,
  ) => (
    <TextInput
      id={id(key)}
      aria-label={label}
      maxLength={maxLength}
      disabled={locked}
      aria-invalid={fieldError(key) !== undefined}
      value={draft[key]}
      onChange={(event) => set(key, event.target.value)}
    />
  )

  const parts = byOrder(offerHeaderParts)

  return (
    <div className="grid gap-x-6 gap-y-4 xl:grid-cols-[minmax(0,1fr)_minmax(0,1fr)_320px]">
      {/* ---- Offerte ---------------------------------------------------------------------- */}
      <OfferSaveForm saving={saving} label="Offerte" className="min-w-0">
        <TabBar title="Offerte">
          <TabButton current={offerTab} tab="offer" onSelect={setOfferTab}>
            Offerte
          </TabButton>
          <TabButton current={offerTab} tab="cleaning" onSelect={setOfferTab}>
            Reinigungsofferte/Relocation
          </TabButton>
          <TabButton current={offerTab} tab="object" onSelect={setOfferTab}>
            Objekt/Volumen
          </TabButton>
        </TabBar>
        <div className="pt-3">
          {offerTab === 'offer' && (
            <FormGrid className="grid-cols-[8rem_minmax(0,1fr)]">
              <Label htmlFor={id('departmentId')} required>
                Bereich/Sparte
              </Label>
              <Field error={fieldError('departmentId') ?? fieldError('branchId')}>
                <div className="flex gap-2">
                  <Select
                    id={id('departmentId')}
                    className="min-w-0 flex-1"
                    title={[departmentOptions.find((option) => option.value === draft.departmentId)?.label, isAdministrator ? undefined : 'Den Bereich wählt nur ein Administrator.']
                      .filter((part) => part !== undefined)
                      .join(' – ')}
                    disabled={locked || !isAdministrator}
                    aria-invalid={fieldError('departmentId') !== undefined}
                    value={draft.departmentId}
                    onChange={(event) => patch({ departmentId: event.target.value, branchId: null })}
                  >
                    {draft.departmentId === '' && <option value="">(bitte wählen)</option>}
                    {departmentOptions.map((option) => (
                      <option key={option.value} value={option.value}>
                        {option.label}
                      </option>
                    ))}
                  </Select>
                  <Select
                    id={id('branchId')}
                    className="w-[8.5rem] shrink-0"
                    aria-label="Sparte"
                    disabled={locked}
                    value={draft.branchId ?? ''}
                    onChange={(event) => set('branchId', apiId(event.target.value))}
                  >
                    <option value="">(keine Sparte)</option>
                    {branchOptions.map((option) => (
                      <option key={option.value} value={option.value}>
                        {option.label}
                      </option>
                    ))}
                  </Select>
                </div>
              </Field>

              <Label htmlFor={id('number')}>Offertnr./Version</Label>
              <Field error={fieldError('editionNumber')}>
                <div className="flex gap-2">
                  <TextInput id={id('number')} className="w-44" readOnly value={number} />
                  <TextInput
                    id={id('editionNumber')}
                    aria-label="Version"
                    className="w-20"
                    inputMode="numeric"
                    maxLength={5}
                    disabled={locked}
                    aria-invalid={fieldError('editionNumber') !== undefined}
                    value={draft.editionNumber}
                    onChange={(event) => set('editionNumber', event.target.value)}
                  />
                </div>
              </Field>

              <Label htmlFor={id('title')}>Titel</Label>
              <Field error={fieldError('title')}>{textInput('title', offerLimits.title)}</Field>

              <Label htmlFor={id('statusNumber')}>Status/Datum</Label>
              <Field error={fieldError('statusNumber') ?? fieldError('offerDate')}>
                <div className="flex gap-2">
                  <Select
                    id={id('statusNumber')}
                    disabled={disabled}
                    aria-invalid={fieldError('statusNumber') !== undefined}
                    value={String(draft.statusNumber)}
                    onChange={(event) => {
                      const next = Number(event.target.value)
                      // Beim Verlassen von «abgelehnt» werden Grund und Text geleert (wie der Server).
                      patch(next === offerStatus.declined ? { statusNumber: next } : { statusNumber: next, declineReasonNumber: null, declineText: '' })
                    }}
                  >
                    {statusOptions.map((option) => (
                      <option key={option.value} value={option.value}>
                        {option.label}
                      </option>
                    ))}
                  </Select>
                  <TextInput
                    id={id('offerDate')}
                    aria-label="Offertendatum"
                    type="date"
                    className="w-44"
                    required
                    disabled={locked}
                    aria-invalid={fieldError('offerDate') !== undefined}
                    value={draft.offerDate}
                    onChange={(event) => set('offerDate', event.target.value)}
                  />
                </div>
              </Field>

              <Label htmlFor={id('declineReasonNumber')}>Ablehnungsgrund</Label>
              <Field error={fieldError('declineReasonNumber') ?? fieldError('declineText')}>
                <div className="flex gap-2">
                  <Select
                    id={id('declineReasonNumber')}
                    disabled={disabled || !isDeclined}
                    value={String(draft.declineReasonNumber ?? 0)}
                    onChange={(event) => set('declineReasonNumber', Number(event.target.value) === 0 ? null : Number(event.target.value))}
                  >
                    <option value="0">(keine Auswahl)</option>
                    {typeOptions(declineReasons, draft.declineReasonNumber ?? 0).map((option) => (
                      <option key={option.value} value={option.value}>
                        {option.label}
                      </option>
                    ))}
                  </Select>
                  <TextInput
                    id={id('declineText')}
                    aria-label="Ablehnungstext"
                    maxLength={offerLimits.declineText}
                    disabled={disabled || !isDeclined}
                    value={draft.declineText}
                    onChange={(event) => set('declineText', event.target.value)}
                  />
                </div>
              </Field>

              <Label htmlFor={id('clerkUserId')} required>
                Sachbearbeiter
              </Label>
              <Field error={fieldError('clerkUserId')}>{userSelect('clerkUserId', isClerk, 'Sachbearbeiter')}</Field>

              <Label htmlFor={id('consultantUserId')} required>
                Berater/Vermittler
              </Label>
              <Field error={fieldError('consultantUserId')}>{userSelect('consultantUserId', isConsultant, 'Berater/Vermittler')}</Field>

              <Label htmlFor={id('salesUserId')}>Verkäufer</Label>
              <Field error={fieldError('salesUserId')}>{userSelect('salesUserId', isSalesPerson, 'Verkäufer')}</Field>

              <Label htmlFor={id('volumeText')}>Volumen</Label>
              <Field error={fieldError('volumeText')}>
                <Textarea
                  id={id('volumeText')}
                  rows={3}
                  maxLength={offerLimits.longText}
                  disabled={locked}
                  value={draft.volumeText}
                  onChange={(event) => set('volumeText', event.target.value)}
                />
              </Field>

              {/* Neu gegenüber dem Original: Sprache der Offerte (Texte und Druck; Entwurf 3.2). */}
              <Label htmlFor={id('language')} required>
                Sprache
              </Label>
              <Field error={fieldError('language')}>
                <Select id={id('language')} className="max-w-44" disabled={locked} value={draft.language} onChange={(event) => set('language', event.target.value)}>
                  {offerLanguages.map((language) => (
                    <option key={language.value} value={language.value}>
                      {language.label}
                    </option>
                  ))}
                </Select>
              </Field>
            </FormGrid>
          )}

          {offerTab === 'cleaning' && (
            <div className="grid gap-4 md:grid-cols-[minmax(0,1fr)_16rem]">
              <OfferAddressBox
                id={id('cleaning')}
                title="Reinigungsfirma"
                role="CleaningCompany"
                addressId={draft.cleaningCompanyAddressId}
                disabled={locked}
                error={fieldError('cleaningCompanyAddressId')}
                onPick={(address) => set('cleaningCompanyAddressId', address.id)}
                onClear={() => set('cleaningCompanyAddressId', null)}
              />
              <FormGrid className="h-min grid-cols-[4rem_minmax(0,1fr)]">
                <Label htmlFor={id('cleaningStatusNumber')}>Status</Label>
                <Field error={fieldError('cleaningStatusNumber')}>{typeSelect('cleaningStatusNumber', cleaningStatuses)}</Field>
              </FormGrid>
            </div>
          )}

          {offerTab === 'object' && (
            <Field label="Objekt" htmlFor={id('objectText')} layout="stacked" error={fieldError('objectText')}>
              {textInput('objectText', offerLimits.longText)}
            </Field>
          )}
        </div>
      </OfferSaveForm>

      {/* ---- Kunde ------------------------------------------------------------------------ */}
      <OfferSaveForm saving={saving} label="Kunde" className="min-w-0">
        <TabBar title="Kunde">
          <TabButton current={customerTab} tab="general" onSelect={setCustomerTab}>
            Allgemein
          </TabButton>
          <TabButton current={customerTab} tab="invoice" onSelect={setCustomerTab}>
            Rechnungsadresse
          </TabButton>
          <TabButton current={customerTab} tab="more" onSelect={setCustomerTab}>
            weitere Angaben
          </TabButton>
        </TabBar>
        <div className="pt-3">
          {customerTab === 'general' && (
            <div className="grid gap-4 2xl:grid-cols-[minmax(0,0.9fr)_minmax(0,1fr)]">
              <div>
                <OfferAddressBox
                  id={id('address')}
                  title="Kundenadresse"
                  addressId={draft.addressId}
                  contactId={draft.contactId}
                  disabled={locked}
                  error={fieldError('addressId')}
                  onPick={pickCustomerAddress}
                  onClear={() => patch({ addressId: null, contactId: null, customerId: null })}
                  onContactChange={(contactId) => set('contactId', contactId)}
                />
                {draft.customerId !== null && (
                  <FieldHint>
                    Kunde: {customer ? `${customer.number > 0 ? `${customer.number} ` : ''}${customer.name}${customer.isDeleted ? ' (gelöscht)' : ''}` : customerQuery.isError ? '(nicht lesbar)' : '…'}
                  </FieldHint>
                )}
              </div>
              <FormGrid className="h-min grid-cols-[8rem_minmax(0,1fr)]">
                <Label htmlFor={id('contactPerson1')}>Kontakt</Label>
                <Field error={fieldError('contactPerson1')}>{textInput('contactPerson1', offerLimits.contactPerson)}</Field>

                <Label htmlFor={id('contactTypeNumber')}>Kontaktart</Label>
                <Field error={fieldError('contactTypeNumber')}>{typeSelect('contactTypeNumber', contactTypes)}</Field>

                <Label htmlFor={id('firstContactDate')}>Kontakt Datum</Label>
                <Field error={fieldError('firstContactDate')}>
                  <TextInput
                    id={id('firstContactDate')}
                    type="date"
                    className="w-44"
                    disabled={locked}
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
                  <div className="flex items-center gap-2">
                    <Checkbox
                      fieldHeight
                      disabled={locked}
                      checked={draft.isSurveyRequired}
                      onChange={(checked) => patch(checked ? { isSurveyRequired: true } : { isSurveyRequired: false, surveyDate: null })}
                    >
                      Besichtigung
                    </Checkbox>
                    <TextInput
                      id={id('surveyDate')}
                      type="date"
                      aria-label="Datum der Besichtigung"
                      className="w-44"
                      disabled={locked || !draft.isSurveyRequired}
                      value={draft.surveyDate ?? ''}
                      onChange={(event) => set('surveyDate', apiDate(event.target.value))}
                    />
                  </div>
                </Field>
              </FormGrid>
            </div>
          )}

          {customerTab === 'invoice' && (
            <OfferAddressBox
              id={id('invoice')}
              title="Firma/Account"
              addressId={draft.invoiceAddressId}
              contactId={draft.invoiceContactId}
              disabled={locked}
              error={fieldError('invoiceAddressId')}
              onPick={(address) => patch({ invoiceAddressId: address.id, invoiceContactId: null })}
              onClear={() => patch({ invoiceAddressId: null, invoiceContactId: null })}
              onContactChange={(contactId) => set('invoiceContactId', contactId)}
            />
          )}

          {customerTab === 'more' && (
            <FormGrid className="grid-cols-[11rem_minmax(0,1fr)]">
              <Label htmlFor={id('reference')}>Referenz</Label>
              <Field error={fieldError('reference')}>{textInput('reference', offerLimits.reference)}</Field>

              <Label htmlFor={id('contactPerson2')}>2. Kontakt</Label>
              <Field error={fieldError('contactPerson2')}>{textInput('contactPerson2', offerLimits.contactPerson)}</Field>

              <Label htmlFor={id('contactPhone1')}>Telefon</Label>
              <Field error={fieldError('contactPhone1') ?? fieldError('contactPhone2')}>
                <div className="flex gap-2">
                  {textInput('contactPhone1', offerLimits.contactPhone)}
                  {textInput('contactPhone2', offerLimits.contactPhone, 'Telefon 2')}
                </div>
              </Field>

              <Label htmlFor={id('contactMobile')}>Mobil/Fax</Label>
              <Field error={fieldError('contactMobile') ?? fieldError('contactFax')}>
                <div className="flex gap-2">
                  {textInput('contactMobile', offerLimits.contactPhone)}
                  {textInput('contactFax', offerLimits.contactPhone, 'Fax')}
                </div>
              </Field>

              <Label htmlFor={id('contactEmail')}>E-mail</Label>
              <Field error={fieldError('contactEmail')}>{textInput('contactEmail', offerLimits.contactEmail)}</Field>

              <Label htmlFor={id('reachableFrom')}>Zeiten der Erreichbarkeit</Label>
              <Field error={fieldError('reachableFrom') ?? fieldError('reachableTo')}>
                <div className="flex items-center gap-2">
                  <TextInput
                    id={id('reachableFrom')}
                    type="time"
                    step={900}
                    className="w-32"
                    disabled={locked}
                    value={shortTime(draft.reachableFrom)}
                    onChange={(event) => set('reachableFrom', apiTime(event.target.value))}
                  />
                  <span className="text-sm text-ink-muted">,</span>
                  <TextInput
                    id={id('reachableTo')}
                    type="time"
                    step={900}
                    aria-label="Erreichbar bis"
                    className="w-32"
                    disabled={locked}
                    value={shortTime(draft.reachableTo)}
                    onChange={(event) => set('reachableTo', apiTime(event.target.value))}
                  />
                </div>
              </Field>
            </FormGrid>
          )}
        </div>
      </OfferSaveForm>

      {/* ---- Währung und Beträge (Paket 2) -------------------------------------------------- */}
      <section aria-label="Währung und Beträge" className="min-w-0">
        {parts.length > 0 && partProps !== null ? (
          parts.map((part) => <div key={part.key}>{part.render(partProps)}</div>)
        ) : (
          <Section title="Währung und Beträge">
            <FieldHint className="mt-0">Folgt mit Paket 2 (Positionen, Preise und Summen).</FieldHint>
          </Section>
        )}
      </section>
    </div>
  )
}
