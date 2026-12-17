import { useQuery } from '@tanstack/react-query'
import { type JSX, useMemo, useState } from 'react'
import { RichTextEditor } from '../../../../components/richtext/RichTextEditor'
import { Button, Field, FieldHint, FormGrid, Label, NumberInput, SectionTitle, SegmentedControl, Select, TextInput } from '../../../../components/ui'
import { isRichTextEmpty } from '../../../../lib/richText'
import type { CustomerOption } from '../../../customer/customers/customerApi'
import { customerLabel, OrderCustomerPicker } from '../../../order/orders/OrderCustomerPicker'
import { projectChecklistApi } from '../../../project/checklists/projectChecklistApi'
import { UserSelect } from '../../../project/dossiers/DossierHeaderForm'
import { departmentsApi } from '../../../systemadmin/departments/departmentsApi'
import { userOptionsQueryKey, usersApi } from '../../../systemadmin/users/usersApi'
import { distanceLabel, priceModelApi, priceModelQueryKey } from '../pricing/priceModelApi'
import { wmsQueryRoot } from '../shared/wmsFormat'
import { PortalAccessBox } from './PortalAccessBox'
import { clientText, type WmsClient, type WmsClientLanguage, wmsClientLanguages, wmsClientLimits, type WmsClientText } from './wmsClientApi'

// Formular «Lagerkunde» (Original «Mandant», `WCTX/CompanyDepartment:230-264`; Aufbau Entwurf 2.12):
// Name; Nr./Abk.; Kunde; E-Mail; betreuender Bereich mit Sparte (neu, Pflicht nach Kern WR-01);
// Texte je Sprache: Lagerkundenname, Standort (Ort) (alt «Auftragsgruppe»), Dokumentenkopf, AGB,
// Fusszeile; Zuständige des Monatsdossiers, Auftrags-Checkliste, Vorgabe-Distanz (neu, Kern 3.3);
// Bereich «Portal» (Teil 4). Kein Token (W-WM-01); Verzeichnisse und Schacht waren unsichtbar und entfallen.

/** Texte einer Sprache im Formular. */
export type ClientTextDraft = Omit<WmsClientText, 'language'>

export interface ClientDraft {
  number: string
  abbreviation: string
  name: string
  customerId: string
  /** Anzeige des Kunden («Nr Name»). */
  customerLabel: string
  customerNumber: number | null
  email: string
  departmentId: string
  branchId: string
  orderGroup: string
  texts: Record<WmsClientLanguage, ClientTextDraft>
  responsibleUserId: string
  consultantUserId: string
  salesUserId: string
  orderChecklistId: string
  defaultDistanceId: string
  /** Nicht im Formular; bleibt, wie geladen. */
  notes: string
  isActive: boolean
}

const emptyText = (): ClientTextDraft => ({ displayName: '', documentHeader: '', terms: '', documentFooter: '' })

export function emptyClientDraft(): ClientDraft {
  return {
    number: '',
    abbreviation: '',
    name: '',
    customerId: '',
    customerLabel: '',
    customerNumber: null,
    email: '',
    departmentId: '',
    branchId: '',
    orderGroup: '',
    texts: { de: emptyText(), fr: emptyText(), it: emptyText(), en: emptyText() },
    responsibleUserId: '',
    consultantUserId: '',
    salesUserId: '',
    orderChecklistId: '',
    defaultDistanceId: '',
    notes: '',
    isActive: true,
  }
}

export function clientDraftOf(client: WmsClient): ClientDraft {
  const texts = {} as Record<WmsClientLanguage, ClientTextDraft>
  for (const language of wmsClientLanguages) {
    const { displayName, documentHeader, terms, documentFooter } = clientText(client.texts, language)
    texts[language] = { displayName, documentHeader, terms, documentFooter }
  }
  return {
    number: String(client.number),
    abbreviation: client.abbreviation,
    name: client.name,
    customerId: client.customerId,
    customerLabel: `${client.customerNumber !== null && client.customerNumber > 0 ? `${client.customerNumber} ` : ''}${client.customerName || '(ohne Namen)'}`,
    customerNumber: client.customerNumber,
    email: client.email,
    departmentId: client.departmentId,
    branchId: client.branchId,
    orderGroup: client.orderGroup,
    texts,
    responsibleUserId: client.responsibleUserId ?? '',
    consultantUserId: client.consultantUserId ?? '',
    salesUserId: client.salesUserId ?? '',
    orderChecklistId: client.orderChecklistId ?? '',
    defaultDistanceId: client.defaultDistanceId ?? '',
    notes: client.notes,
    isActive: client.isActive,
  }
}

/** Ob eine Sprache Text hat (Punkt am Umschalter). */
export function hasText(text: ClientTextDraft): boolean {
  return text.displayName.trim() !== '' || !isRichTextEmpty(text.documentHeader) || !isRichTextEmpty(text.terms) || !isRichTextEmpty(text.documentFooter)
}

const languageLabels: Record<WmsClientLanguage, string> = { de: 'Deutsch', fr: 'Französisch', it: 'Italienisch', en: 'Englisch' }

const departmentOptionsKey = [...wmsQueryRoot, 'department-options'] as const

export interface ClientFormProps {
  draft: ClientDraft
  onChange: (patch: Partial<ClientDraft>) => void
  /** Meldung zu einem Feld nach dem Feldnamen der API («Number», «CustomerId»). */
  fieldError: (property: string) => string | undefined
  /** Felder gesperrt (nichts gewählt, nur lesen, Speichern läuft). */
  disabled: boolean
  /** Der gespeicherte Lagerkunde; `null` bei einem neuen. */
  clientId: string | null
  /** Hinweis des Servers zur Nummer (Kern WR-02). */
  numberHint: string | null
  /** Recht auf die Maske «Artikel-Preismodell»: nur dann lassen sich die Distanzen lesen. */
  canReadDistances: boolean
}

export function ClientForm({ draft, onChange, fieldError, disabled, clientId, numberHint, canReadDistances }: ClientFormProps): JSX.Element {
  const [language, setLanguage] = useState<WmsClientLanguage>('de')
  const [pickCustomer, setPickCustomer] = useState(false)

  const departments = useQuery({
    queryKey: departmentOptionsKey,
    queryFn: () => departmentsApi.options({ includeDeleted: true }),
    staleTime: 5 * 60_000,
  })
  const users = useQuery({ queryKey: userOptionsQueryKey(true, true), queryFn: () => usersApi.options(true, true), staleTime: 5 * 60_000 })
  const checklistParams = useMemo(
    () => ({ isProject: false, ...(draft.departmentId !== '' ? { departmentId: draft.departmentId } : {}), ...(draft.branchId !== '' ? { branchId: draft.branchId } : {}) }),
    [draft.departmentId, draft.branchId],
  )
  const checklists = useQuery({
    queryKey: [...wmsQueryRoot, 'checklist-options', checklistParams],
    queryFn: () => projectChecklistApi.options(checklistParams),
    staleTime: 5 * 60_000,
  })
  const priceModel = useQuery({
    queryKey: priceModelQueryKey(clientId ?? ''),
    queryFn: () => priceModelApi.get(clientId ?? ''),
    enabled: clientId !== null && canReadDistances,
  })

  const activeDepartments = (departments.data ?? []).filter((entry) => !entry.isDeleted || entry.id === draft.departmentId)
  const department = (departments.data ?? []).find((entry) => entry.id === draft.departmentId)
  const branches = (department?.branches ?? []).filter((entry) => !entry.isDeleted || entry.id === draft.branchId)
  const checklistChoices = (checklists.data ?? []).filter((entry) => !entry.isDeleted || entry.id === draft.orderChecklistId)
  const distances = priceModel.data?.distances ?? []
  const text = draft.texts[language]
  const setText = (patch: Partial<ClientTextDraft>) => onChange({ texts: { ...draft.texts, [language]: { ...text, ...patch } } })
  const showPicker = draft.customerId === '' || pickCustomer

  const pickedCustomer = (customer: CustomerOption) => {
    setPickCustomer(false)
    // Die Nummer des Lagerkunden ist nach Kern WR-02 die Kundennummer: leer vorbelegen.
    onChange({
      customerId: customer.id,
      customerLabel: customerLabel(customer),
      customerNumber: customer.number,
      ...(draft.number.trim() === '' && customer.number > 0 ? { number: String(customer.number) } : {}),
    })
  }

  return (
    <>
      <FormGrid as="fieldset" disabled={disabled} className="grid-cols-[auto_minmax(0,1fr)]">
        <Label htmlFor="wms-client-name" required>
          Name
        </Label>
        <Field error={fieldError('Name')}>
          <TextInput
            id="wms-client-name"
            maxLength={wmsClientLimits.name}
            aria-required="true"
            invalid={fieldError('Name') !== undefined}
            value={draft.name}
            onChange={(event) => onChange({ name: event.target.value })}
          />
        </Field>

        <Label htmlFor="wms-client-number" required>
          Nr./Abk.
        </Label>
        <div>
          <div className="flex gap-2">
            <NumberInput
              id="wms-client-number"
              className="w-24"
              inputMode="numeric"
              aria-required="true"
              aria-label="Nummer"
              invalid={fieldError('Number') !== undefined}
              value={draft.number}
              onChange={(event) => onChange({ number: event.target.value })}
            />
            <TextInput
              id="wms-client-abbreviation"
              className="w-24"
              aria-label="Abkürzung"
              aria-required="true"
              maxLength={wmsClientLimits.abbreviation}
              invalid={fieldError('Abbreviation') !== undefined}
              value={draft.abbreviation}
              onChange={(event) => onChange({ abbreviation: event.target.value })}
            />
          </div>
          {(fieldError('Number') ?? fieldError('Abbreviation')) !== undefined ? (
            <p className="mt-1 text-xs text-danger-text">{fieldError('Number') ?? fieldError('Abbreviation')}</p>
          ) : (
            numberHint !== null && <FieldHint tone="warning">{numberHint}</FieldHint>
          )}
        </div>

        <Label htmlFor={showPicker ? 'wms-client-customer-search' : 'wms-client-customer'} required>
          Kunde
        </Label>
        <Field error={fieldError('CustomerId')}>
          {!showPicker && (
            <div className="flex min-w-0 gap-2">
              <TextInput id="wms-client-customer" readOnly className="min-w-0 flex-1" value={draft.customerLabel} />
              <Button disabled={disabled} title="Anderen Kunden wählen" onClick={() => setPickCustomer(true)}>
                Ändern
              </Button>
            </div>
          )}
          {showPicker && (
            <div className="flex min-w-0 items-start gap-2">
              <div className="min-w-0 flex-1">
                <OrderCustomerPicker inputId="wms-client-customer-search" label="Kunde suchen" disabled={disabled} onPick={pickedCustomer} />
              </div>
              {draft.customerId !== '' && (
                <Button variant="ghost" onClick={() => setPickCustomer(false)}>
                  Abbrechen
                </Button>
              )}
            </div>
          )}
        </Field>

        <Label htmlFor="wms-client-email">E-Mail</Label>
        <Field error={fieldError('Email')}>
          <TextInput
            id="wms-client-email"
            type="email"
            maxLength={wmsClientLimits.email}
            invalid={fieldError('Email') !== undefined}
            value={draft.email}
            onChange={(event) => onChange({ email: event.target.value })}
          />
        </Field>

        <Label htmlFor="wms-client-department" required>
          Bereich/Sparte
        </Label>
        <Field error={fieldError('DepartmentId') ?? fieldError('BranchId')} hint="betreuend: Drucklayout und Sichtbereich">
          <div className="grid grid-cols-[minmax(0,1fr)_minmax(0,1fr)] gap-2">
            <Select
              id="wms-client-department"
              aria-required="true"
              aria-label="Bereich"
              invalid={fieldError('DepartmentId') !== undefined}
              value={draft.departmentId}
              onChange={(event) => onChange({ departmentId: event.target.value, branchId: '' })}
            >
              <option value="">{departments.isLoading ? 'Lädt …' : '(Bereich wählen)'}</option>
              {draft.departmentId !== '' && department === undefined && <option value={draft.departmentId}>(unbekannter Bereich)</option>}
              {activeDepartments.map((entry) => (
                <option key={entry.id} value={entry.id}>
                  {entry.name}
                  {entry.isDeleted ? ' (gelöscht)' : ''}
                </option>
              ))}
            </Select>
            <Select
              id="wms-client-branch"
              aria-required="true"
              aria-label="Sparte des Bereichs"
              invalid={fieldError('BranchId') !== undefined}
              value={draft.branchId}
              onChange={(event) => onChange({ branchId: event.target.value })}
            >
              <option value="">(Sparte wählen)</option>
              {draft.branchId !== '' && !branches.some((entry) => entry.id === draft.branchId) && <option value={draft.branchId}>(unbekannte Sparte)</option>}
              {branches.map((entry) => (
                <option key={entry.id} value={entry.id}>
                  {entry.name}
                  {entry.isDeleted ? ' (gelöscht)' : ''}
                </option>
              ))}
            </Select>
          </div>
        </Field>

        <SectionTitle className="mt-2">
          Texte
        </SectionTitle>
        <span />
        <SegmentedControl
          aria-label="Sprache der Texte"
          size="sm"
          className="-mt-1"
          value={language}
          onChange={setLanguage}
          items={wmsClientLanguages.map((entry) => ({
            value: entry,
            label: entry.toUpperCase(),
            title: `${languageLabels[entry]}: ${hasText(draft.texts[entry]) ? 'erfasst' : 'leer'}`,
            mark: hasText(draft.texts[entry]) ? 'filled' : 'empty',
          }))}
        />

        <Label htmlFor="wms-client-display-name">Lagerkundenname</Label>
        <TextInput
          id="wms-client-display-name"
          maxLength={wmsClientLimits.name}
          value={text.displayName}
          onChange={(event) => setText({ displayName: event.target.value })}
        />

        <Label htmlFor="wms-client-order-group">Standort (Ort)</Label>
        <Field error={fieldError('OrderGroup')} hint="für alle Sprachen; wirkt auf die Auftragsliste der Scanner">
          <TextInput
            id="wms-client-order-group"
            maxLength={wmsClientLimits.orderGroup}
            value={draft.orderGroup}
            onChange={(event) => onChange({ orderGroup: event.target.value })}
          />
        </Field>

        <Label htmlFor="wms-client-header">Dokumentenkopf</Label>
        <Field error={fieldError('Texts')}>
          <RichTextEditor
            id="wms-client-header"
            ariaLabel={`Dokumentenkopf (${languageLabels[language]})`}
            minHeightPx={72}
            disabled={disabled}
            value={text.documentHeader}
            onChange={(value) => setText({ documentHeader: value })}
          />
        </Field>

        <Label htmlFor="wms-client-terms">AGB</Label>
        <RichTextEditor id="wms-client-terms" ariaLabel={`AGB (${languageLabels[language]})`} minHeightPx={72} disabled={disabled} value={text.terms} onChange={(value) => setText({ terms: value })} />

        <Label htmlFor="wms-client-footer">Fusszeile</Label>
        <RichTextEditor
          id="wms-client-footer"
          ariaLabel={`Fusszeile (${languageLabels[language]})`}
          minHeightPx={72}
          disabled={disabled}
          value={text.documentFooter}
          onChange={(value) => setText({ documentFooter: value })}
        />

        <SectionTitle className="mt-2">Monatsdossier und Aufträge</SectionTitle>
        <Label htmlFor="wms-client-responsible">Sachbearbeiter</Label>
        <Field error={fieldError('ResponsibleUserId')}>
          <UserSelect
            id="wms-client-responsible"
            role="responsible"
            required={false}
            emptyLabel="(keiner)"
            users={users.data ?? []}
            value={draft.responsibleUserId}
            onChange={(value) => onChange({ responsibleUserId: value })}
          />
        </Field>
        <Label htmlFor="wms-client-consultant">Berater/Vermittler</Label>
        <Field error={fieldError('ConsultantUserId')}>
          <UserSelect
            id="wms-client-consultant"
            role="consultant"
            required={false}
            emptyLabel="(keiner)"
            users={users.data ?? []}
            value={draft.consultantUserId}
            onChange={(value) => onChange({ consultantUserId: value })}
          />
        </Field>
        <Label htmlFor="wms-client-sales">Verkäufer</Label>
        <Field error={fieldError('SalesUserId')} hint="Zuständige des Monatsdossiers; ohne sie entsteht kein Monatsdossier">
          <UserSelect
            id="wms-client-sales"
            role="sales"
            required={false}
            emptyLabel="(keiner)"
            users={users.data ?? []}
            value={draft.salesUserId}
            onChange={(value) => onChange({ salesUserId: value })}
          />
        </Field>

        <Label htmlFor="wms-client-checklist">Auftrags-Checkliste</Label>
        <Field error={fieldError('OrderChecklistId')}>
          <Select id="wms-client-checklist" value={draft.orderChecklistId} onChange={(event) => onChange({ orderChecklistId: event.target.value })}>
            <option value="">(keine)</option>
            {draft.orderChecklistId !== '' && !checklistChoices.some((entry) => entry.id === draft.orderChecklistId) && (
              <option value={draft.orderChecklistId}>(andere Checkliste)</option>
            )}
            {checklistChoices.map((entry) => (
              <option key={entry.id} value={entry.id}>
                {entry.name}
                {entry.isDeleted ? ' (gelöscht)' : ''}
              </option>
            ))}
          </Select>
        </Field>

        <Label htmlFor="wms-client-distance">Vorgabe-Distanz</Label>
        <Field
          error={fieldError('DefaultDistanceId')}
          hint={
            clientId === null
              ? 'Distanzen entstehen im Artikel-Preismodell des gespeicherten Lagerkunden.'
              : !canReadDistances
                ? 'Die Distanzen sieht nur, wer die Maske «Artikel-Preismodell» öffnen darf.'
                : 'leer = Distanz mit dem kleinsten «Km von»'
          }
        >
          <Select
            id="wms-client-distance"
            disabled={clientId === null || !canReadDistances}
            value={draft.defaultDistanceId}
            onChange={(event) => onChange({ defaultDistanceId: event.target.value })}
          >
            <option value="">(keine)</option>
            {draft.defaultDistanceId !== '' && !distances.some((entry) => entry.id === draft.defaultDistanceId) && (
              <option value={draft.defaultDistanceId}>(gesetzt)</option>
            )}
            {distances.map((entry) => (
              <option key={entry.id} value={entry.id}>
                {distanceLabel(entry)}
              </option>
            ))}
          </Select>
        </Field>
      </FormGrid>
      {/* Ausserhalb des gesperrten Feldsatzes: der Bereich «Portal» hat eigene Rechte (warehouse.wms.portalaccess.*). */}
      <PortalAccessBox clientId={clientId} />
    </>
  )
}
