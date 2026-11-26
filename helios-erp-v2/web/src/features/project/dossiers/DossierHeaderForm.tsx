import { useQuery } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import {
  Badge,
  Button,
  Checkbox,
  Field,
  FieldError,
  FormGrid,
  Label,
  Panel,
  ResultItem,
  ResultList,
  ResultMessage,
  SearchInput,
  Select,
  TextInput,
} from '../../../components/ui'
import { type CustomerOption, customerApi, customerOptionsQueryKey } from '../../customer/customers/customerApi'
import type { DepartmentOption } from '../../systemadmin/departments/departmentsApi'
import type { UserOption } from '../../systemadmin/users/usersApi'
import {
  type Dossier,
  type DossierCapabilities,
  dossierLimits,
  fitsRole,
  isSelectableUser,
  type ResponsibleRole,
  stateText,
  userLabel,
  formatDossierNumber,
} from './dossierApi'

// Kopf der Maske «Dossier» (Reiter «Dossier», Original `gbxProjectDossier`, `Project.resolved.xml:1518-1553`).
// Reihenfolge und Beschriftung der Felder wie im Original. Vor dem Aktivieren ist der Kopf ein
// Entwurf im Browser; danach sind alle Felder gesperrt (R-07). Was danach noch geht – «Aktiv»,
// «Zuständigkeit ändern», Abschlussdatum, Checkliste – läuft über eigene Befehle.

/** Entwurf eines neuen Dossiers; leere Texte = nicht gewählt. */
export interface DossierDraft {
  departmentId: string
  branchId: string
  customerId: string
  /** Name des gewählten Kunden, wie die Suche ihn lieferte. */
  customerName: string
  customerNumber: number | null
  name1: string
  name2: string
  name3: string
  /** «Bestelldatum» als ISO-Datum. */
  orderDate: string
  responsibleUserId: string
  consultantUserId: string
  salesUserId: string
  quotationId: string
  quotationNumber: string
}

/** Meldungen zu den Feldern des Entwurfs, nach dem Feldnamen der API. */
export type DossierFieldErrors = Partial<Record<string, string>>

/** Neues Dossier: Bereich = Bereich des Benutzers (R-02); keine Vorgabe für den Verkäufer (C-041). */
export const emptyDossierDraft = (departmentId: string): DossierDraft => ({
  departmentId,
  branchId: '',
  customerId: '',
  customerName: '',
  customerNumber: null,
  name1: '',
  name2: '',
  name3: '',
  orderDate: '',
  responsibleUserId: '',
  consultantUserId: '',
  salesUserId: '',
  quotationId: '',
  quotationNumber: '',
})

/** Id des Eingabefelds zu einem Feldnamen der API, für den Fokus nach der Prüfung. */
export const dossierInputIds: Partial<Record<string, string>> = {
  DepartmentId: 'dossier-department',
  BranchId: 'dossier-branch',
  Name1: 'dossier-name1',
  OrderDate: 'dossier-order-date',
  CustomerId: 'dossier-customer-search',
  ResponsibleUserId: 'dossier-responsible',
  ConsultantUserId: 'dossier-consultant',
  SalesUserId: 'dossier-sales',
}

/**
 * Prüft vor «Dossier aktivieren», was sich ohne die API entscheiden lässt (R-01). Alle übrigen
 * Regeln (R-02 bis R-04, Sparte gehört zum Bereich) prüft die API.
 */
export function checkDossierDraft(draft: DossierDraft): DossierFieldErrors {
  const errors: DossierFieldErrors = {}
  if (draft.departmentId === '') {
    errors.DepartmentId = 'Bitte einen Bereich wählen.'
  }
  if (draft.branchId === '') {
    errors.BranchId = 'Bitte eine Sparte wählen.'
  }
  if (draft.name1.trim() === '') {
    errors.Name1 = 'Bitte eine Bezeichnung eingeben.'
  }
  if (draft.orderDate === '') {
    errors.OrderDate = 'Bitte das Bestelldatum eingeben.'
  }
  if (draft.customerId === '') {
    errors.CustomerId = 'Bitte einen Kunden wählen.'
  }
  if (draft.responsibleUserId === '') {
    errors.ResponsibleUserId = 'Bitte den Sachbearbeiter wählen.'
  }
  if (draft.consultantUserId === '') {
    errors.ConsultantUserId = 'Bitte den Berater/Vermittler wählen.'
  }
  if (draft.salesUserId === '') {
    errors.SalesUserId = 'Bitte den Verkäufer wählen.'
  }
  return errors
}

type HeaderMode =
  | {
      kind: 'new'
      draft: DossierDraft
      errors: DossierFieldErrors
      onChange: (patch: Partial<DossierDraft>) => void
      onActivate: () => void
      activating: boolean
    }
  | {
      kind: 'dossier'
      dossier: Dossier
      /** Name der Dossier-Checkliste; leer = keine. */
      checklistName: string
      onChangeResponsibility: () => void
      onSetActive: (isActive: boolean) => void
      onOpenClosing: () => void
      onOpenChecklist: () => void
    }

export interface DossierHeaderFormProps {
  mode: HeaderMode
  departments: readonly DepartmentOption[]
  users: readonly UserOption[]
  /** Der Kunde des Dossiers bzw. des Entwurfs, für die Anzeige «gesperrt». */
  customer: CustomerOption | undefined
  canEdit: boolean
  isAdministrator: boolean
  busy: boolean
  capabilities: DossierCapabilities
  /** «Neu» beim Kunden: öffnet die Maske «Kunde». */
  onNewCustomer: () => void
  /** «…» bei der Offerte (nur mit `capabilities.quotations`). */
  onSelectQuotation: () => void
}

export function DossierHeaderForm(props: DossierHeaderFormProps) {
  const { mode, departments, users, customer, canEdit, isAdministrator, busy, capabilities } = props
  const isNew = mode.kind === 'new'
  const editable = isNew && canEdit && !busy
  const draft = isNew ? mode.draft : undefined
  const dossier = mode.kind === 'dossier' ? mode.dossier : undefined
  const fieldError = (property: string): string | undefined => (mode.kind === 'new' ? mode.errors[property] : undefined)

  const departmentId = draft?.departmentId ?? dossier?.departmentId ?? ''
  const branchId = draft?.branchId ?? dossier?.branchId ?? ''
  const department = departments.find((entry) => entry.id === departmentId)
  const selectableDepartments = departments.filter((entry) => !entry.isDeleted || entry.id === departmentId)
  const branches = (department?.branches ?? []).filter((entry) => !entry.isDeleted || entry.id === branchId)

  const set = (patch: Partial<DossierDraft>) => {
    if (mode.kind === 'new') {
      mode.onChange(patch)
    }
  }

  const customerBlocked = customer !== undefined && customer.isBlocked
  const customerText =
    dossier !== undefined
      ? dossier.customerId === null ? ''
        : dossier.customerNumber !== null ? `${dossier.customerName || '(ohne Namen)'} (Nr. ${dossier.customerNumber})`
        : dossier.customerName
      : ''

  const quotationText = draft?.quotationNumber ?? dossier?.quotationNumber ?? ''
  const quotationTitle = capabilities.quotations ? 'Offerte wählen' : 'Offerte wählen – folgt mit der Maske «Offerte»'

  return (
    <Panel
      as="form"
      noValidate
      aria-label="Kopf des Dossiers"
      onSubmit={(event) => {
        // Enter in einem Feld aktiviert das Dossier nicht; dafür gibt es die Schaltfläche.
        event.preventDefault()
      }}
    >
      {/* Die Beschriftungen sind so breit wie ihr Text: In der linken Spalte der Maske (bei 1280 px rund
          700 px) bleibt so jedem Auswahlfeld genug Platz für seinen Inhalt. */}
      <FormGrid className="grid-cols-[auto_minmax(0,1fr)_auto_minmax(0,1fr)] items-start gap-x-3 gap-y-1.5">
        {/* ---- Bereich/Sparte ---- */}
        <Label htmlFor="dossier-department" required>
          Bereich/Sparte
        </Label>
        <div className="col-span-3 flex min-w-0 gap-2">
          <Field error={fieldError('DepartmentId')} className="min-w-0 flex-1">
            <Select
              id="dossier-department"
              aria-required="true"
              invalid={fieldError('DepartmentId') !== undefined}
              // Den Bereich wählt nur der Administrator (R-02).
              disabled={!editable || !isAdministrator}
              value={departmentId}
              onChange={(event) => set({ departmentId: event.target.value, branchId: '' })}
            >
              <option value="">(Bereich wählen)</option>
              {selectableDepartments.map((entry) => (
                <option key={entry.id} value={entry.id}>
                  {entry.isDeleted ? `${entry.name} (gelöscht)` : entry.name}
                </option>
              ))}
            </Select>
          </Field>
          <Field error={fieldError('BranchId')} className="min-w-0 flex-1">
            <Select
              id="dossier-branch"
              aria-label="Sparte"
              aria-required="true"
              invalid={fieldError('BranchId') !== undefined}
              disabled={!editable}
              value={branchId}
              onChange={(event) => set({ branchId: event.target.value })}
            >
              <option value="">(Sparte wählen)</option>
              {branches.map((entry) => (
                <option key={entry.id} value={entry.id}>
                  {entry.isDeleted ? `${entry.name} (gelöscht)` : entry.name}
                </option>
              ))}
              {branchId !== '' && !branches.some((entry) => entry.id === branchId) && <option value={branchId}>(unbekannte Sparte)</option>}
            </Select>
          </Field>
        </div>

        {/* ---- Dossier-Nr./Status, Aktiv ---- */}
        <Label htmlFor="dossier-number">Dossier-Nr./Status</Label>
        <div className="col-span-3 flex min-w-0 items-center gap-2">
          <TextInput id="dossier-number" readOnly className="w-36 shrink-0 tabular-nums" value={dossier === undefined ? '' : formatDossierNumber(dossier.number)} />
          <TextInput
            id="dossier-status"
            aria-label="Status"
            readOnly
            className="min-w-0 flex-1"
            placeholder={isNew ? 'noch nicht aktiviert' : undefined}
            value={dossier === undefined ? '' : stateText(dossier.state, dossier.closingDate)}
          />
          <Checkbox
            id="dossier-active"
            className="shrink-0"
            // «Aktiv» schaltet nur der Administrator, nur nach dem Aktivieren (R-09).
            disabled={mode.kind !== 'dossier' || !isAdministrator || busy}
            checked={dossier?.isActive ?? true}
            title={mode.kind === 'dossier' && !isAdministrator ? 'Nur der Administrator kann «Aktiv» ändern.' : undefined}
            onChange={(checked) => {
              if (mode.kind === 'dossier') {
                mode.onSetActive(checked)
              }
            }}
          >
            Aktiv
          </Checkbox>
        </div>

        {/* ---- Offerte ---- */}
        <Label htmlFor="dossier-quotation">Offerte</Label>
        <div className="col-span-3 flex min-w-0 gap-2">
          <TextInput id="dossier-quotation" readOnly className="min-w-0 flex-1" value={quotationText} />
          <Button
            aria-label="Offerte wählen"
            title={quotationTitle}
            // Die Offerte ist nur vor dem Aktivieren wählbar (R-05, R-07).
            disabled={!editable || !capabilities.quotations}
            onClick={props.onSelectQuotation}
          >
            …
          </Button>
        </div>

        {/* ---- Bezeichnung, drei Zeilen ---- */}
        <Label htmlFor="dossier-name1" required>
          Bezeichnung
        </Label>
        <Field error={fieldError('Name1')} className="col-span-3">
          <TextInput
            id="dossier-name1"
            aria-required="true"
            maxLength={dossierLimits.name}
            invalid={fieldError('Name1') !== undefined}
            readOnly={!editable}
            value={draft?.name1 ?? dossier?.name1 ?? ''}
            onChange={(event) => set({ name1: event.target.value })}
          />
        </Field>
        <span />
        <Field error={fieldError('Name2')} className="col-span-3">
          <TextInput
            id="dossier-name2"
            aria-label="Bezeichnung, Zeile 2"
            maxLength={dossierLimits.name}
            readOnly={!editable}
            value={draft?.name2 ?? dossier?.name2 ?? ''}
            onChange={(event) => set({ name2: event.target.value })}
          />
        </Field>
        <span />
        <Field error={fieldError('Name3')} className="col-span-3">
          <TextInput
            id="dossier-name3"
            aria-label="Bezeichnung, Zeile 3"
            maxLength={dossierLimits.name}
            readOnly={!editable}
            value={draft?.name3 ?? dossier?.name3 ?? ''}
            onChange={(event) => set({ name3: event.target.value })}
          />
        </Field>

        {/* ---- Erstellungsdatum, Bestelldatum, Abschlussdatum ---- */}
        <Label htmlFor="dossier-created">Erstellungsdatum</Label>
        <div className="col-span-3 flex min-w-0 flex-wrap items-start gap-x-3 gap-y-2">
          <TextInput id="dossier-created" type="date" readOnly className="w-36" value={dossier?.createdOn ?? ''} />
          {/* Beschriftung und Feld bleiben beim Umbruch zusammen. */}
          <div className="flex items-start gap-2">
          <Label htmlFor="dossier-order-date" required>
            Bestelldatum
          </Label>
          <Field error={fieldError('OrderDate')}>
            <TextInput
              id="dossier-order-date"
              type="date"
              aria-required="true"
              className="w-36"
              invalid={fieldError('OrderDate') !== undefined}
              readOnly={!editable}
              value={draft?.orderDate ?? dossier?.orderDate ?? ''}
              onChange={(event) => set({ orderDate: event.target.value })}
            />
          </Field>
          </div>
          <div className="flex items-start gap-2">
          <Label htmlFor="dossier-closing-date">
            Abschlussdatum
          </Label>
          <div className="flex gap-2">
            <TextInput id="dossier-closing-date" type="date" readOnly className="w-36" value={dossier?.closingDate ?? ''} />
            <Button
              aria-label="Abschlussdatum setzen"
              title="Abschlussdatum setzen"
              disabled={mode.kind !== 'dossier' || busy}
              onClick={() => {
                if (mode.kind === 'dossier') {
                  mode.onOpenClosing()
                }
              }}
            >
              …
            </Button>
          </div>
          </div>
        </div>

        {/* ---- Kunde ---- */}
        <Label htmlFor={draft !== undefined && editable && draft.customerId === '' ? 'dossier-customer-search' : 'dossier-customer'} required>
          Kunde
        </Label>
        <div className="col-span-3 min-w-0">
          <div className="flex min-w-0 items-start gap-2">
            <div className="min-w-0 flex-1">
              {draft !== undefined && editable ? (
                <CustomerPicker
                  inputId="dossier-customer-search"
                  draft={draft}
                  blocked={customerBlocked}
                  invalid={fieldError('CustomerId') !== undefined}
                  onPick={(picked) => set({ customerId: picked.id, customerName: picked.name, customerNumber: picked.number })}
                  onClear={() => set({ customerId: '', customerName: '', customerNumber: null })}
                />
              ) : (
                <div className="flex min-w-0 items-center gap-2">
                  <TextInput
                    id="dossier-customer"
                    readOnly
                    className="min-w-0 flex-1"
                    value={draft !== undefined ? customerLine(draft.customerName, draft.customerNumber, draft.customerId) : customerText}
                  />
                  {customerBlocked && <Badge tone="danger">gesperrt</Badge>}
                </div>
              )}
            </div>
            <Button title="Neuen Kunden in der Maske «Kunde» anlegen" disabled={!editable} onClick={props.onNewCustomer}>
              Neu
            </Button>
          </div>
          {fieldError('CustomerId') !== undefined && <FieldError>{fieldError('CustomerId')}</FieldError>}
        </div>

        {/* ---- Zuständige ---- */}
        <Label htmlFor="dossier-responsible" required>
          Sachbearbeiter
        </Label>
        <Field error={fieldError('ResponsibleUserId')}>
          <UserSelect
            id="dossier-responsible"
            role="responsible"
            users={users}
            disabled={!editable}
            invalid={fieldError('ResponsibleUserId') !== undefined}
            value={draft?.responsibleUserId ?? dossier?.responsibleUserId ?? ''}
            onChange={(value) => set({ responsibleUserId: value })}
          />
        </Field>
        <Label htmlFor="dossier-consultant" required>
          Berater/Vermittler
        </Label>
        <Field error={fieldError('ConsultantUserId')}>
          <UserSelect
            id="dossier-consultant"
            role="consultant"
            users={users}
            disabled={!editable}
            invalid={fieldError('ConsultantUserId') !== undefined}
            value={draft?.consultantUserId ?? dossier?.consultantUserId ?? ''}
            onChange={(value) => set({ consultantUserId: value })}
          />
        </Field>

        <span />
        <div>
          {/* «Zuständigkeit ändern» sieht nur der Administrator (R-08), wie im Original. */}
          {isAdministrator && (
            <Button
              size="sm"
              disabled={mode.kind !== 'dossier' || busy}
              onClick={() => {
                if (mode.kind === 'dossier') {
                  mode.onChangeResponsibility()
                }
              }}
            >
              Zuständigkeit ändern
            </Button>
          )}
        </div>
        <Label htmlFor="dossier-sales" required>
          Verkäufer
        </Label>
        <Field error={fieldError('SalesUserId')}>
          <UserSelect
            id="dossier-sales"
            role="sales"
            users={users}
            disabled={!editable}
            invalid={fieldError('SalesUserId') !== undefined}
            value={draft?.salesUserId ?? dossier?.salesUserId ?? ''}
            onChange={(value) => set({ salesUserId: value })}
          />
        </Field>

        {/* ---- Dossier aktivieren: nur im Entwurf; ein aktiviertes Dossier zeigt den Knopf nicht mehr ---- */}
        {mode.kind === 'new' && (
          <>
            <span />
            <div className="col-span-3">
              <Button variant="primary" disabled={!editable} title="Nummer vergeben und Dossier anlegen" onClick={() => mode.onActivate()}>
                {mode.activating ? 'Aktiviert …' : 'Dossier aktivieren'}
              </Button>
            </div>
          </>
        )}

        {/* ---- Checkliste ---- */}
        <Label htmlFor="dossier-checklist">Checkliste</Label>
        <div className="col-span-3 flex min-w-0 gap-2">
          <TextInput
            id="dossier-checklist"
            readOnly
            className="min-w-0 flex-1"
            placeholder={isNew ? 'nach dem Aktivieren' : undefined}
            value={mode.kind === 'dossier' ? mode.checklistName : ''}
          />
          <Button
            aria-label="Checkliste wählen"
            title="Checkliste wählen"
            // Erst nach dem Aktivieren (R-10); ein inaktives Dossier ist nur lesbar.
            disabled={mode.kind !== 'dossier' || !canEdit || !mode.dossier.isActive || busy}
            onClick={() => {
              if (mode.kind === 'dossier') {
                mode.onOpenChecklist()
              }
            }}
          >
            …
          </Button>
        </div>
      </FormGrid>
    </Panel>
  )
}

const customerLine = (name: string, number: number | null, id: string): string =>
  id === '' ? '' : number !== null ? `${name || '(ohne Namen)'} (Nr. ${number})` : name

// ---------------------------------------------------------------------------------------------
// Auswahl der Zuständigen
// ---------------------------------------------------------------------------------------------

export interface UserSelectProps {
  id: string
  role: ResponsibleRole
  users: readonly UserOption[]
  value: string
  disabled?: boolean
  invalid?: boolean
  /** Pflichtfeld (Kopf, Zuständigkeit); in der Suche nicht. */
  required?: boolean
  /** Erster Eintrag ohne Wahl; Vorgabe «(bitte wählen)». */
  emptyLabel?: string
  'aria-label'?: string
  onChange: (value: string) => void
}

/**
 * Benutzer für eine der drei Rollen, gefiltert nach R-03. Ein gewählter Benutzer, der nicht (mehr)
 * zur Wahl steht, bleibt als eigener Eintrag sichtbar.
 */
export function UserSelect({ id, role, users, value, disabled, invalid, required = true, emptyLabel = '(bitte wählen)', onChange, ...rest }: UserSelectProps) {
  const choices = useMemo(() => users.filter((user) => isSelectableUser(user) && fitsRole(user, role)), [users, role])
  const current = value === '' ? undefined : users.find((user) => user.id === value)
  const listed = value === '' || choices.some((user) => user.id === value)
  return (
    <Select
      id={id}
      aria-label={rest['aria-label']}
      aria-required={required ? 'true' : undefined}
      invalid={invalid}
      disabled={disabled}
      value={value}
      onChange={(event) => onChange(event.target.value)}
    >
      <option value="">{emptyLabel}</option>
      {!listed && <option value={value}>{userLabel(current, '(unbekannter Benutzer)')}</option>}
      {choices.map((user) => (
        <option key={user.id} value={user.id}>
          {userLabel(user)}
        </option>
      ))}
    </Select>
  )
}

// ---------------------------------------------------------------------------------------------
// Kunde wählen
// ---------------------------------------------------------------------------------------------

/**
 * Sucht Kunden auf dem Server (aktiv, nicht gesperrt: R-04) und bietet die ersten Treffer zur Wahl
 * an. Ist ein Kunde gewählt, steht er als Feld da und lässt sich wieder entfernen.
 */
function CustomerPicker(props: {
  inputId: string
  draft: DossierDraft
  blocked: boolean
  invalid: boolean
  onPick: (customer: CustomerOption) => void
  onClear: () => void
}) {
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const search = useMemo(() => ({ search: term, pageSize: 20 }), [term])
  const { data, isFetching, error } = useQuery({
    queryKey: customerOptionsQueryKey(search),
    queryFn: () => customerApi.options(search),
    enabled: term !== '',
  })
  const start = () => setTerm(text.trim())

  if (props.draft.customerId !== '') {
    return (
      <div className="flex min-w-0 items-center gap-2">
        <TextInput
          id="dossier-customer"
          readOnly
          className="min-w-0 flex-1"
          value={customerLine(props.draft.customerName, props.draft.customerNumber, props.draft.customerId)}
        />
        {props.blocked && <Badge tone="danger">gesperrt</Badge>}
        <Button variant="ghost" size="sm" icon="close" aria-label="Kunde entfernen" title="Anderen Kunden wählen" onClick={props.onClear} />
      </div>
    )
  }

  const hits = data?.items ?? []
  return (
    <div className="min-w-0">
      <div className="flex gap-2">
        <SearchInput
          id={props.inputId}
          type="search"
          aria-required="true"
          invalid={props.invalid}
          placeholder="Name, Kunden-Nr., Adr.-Nr."
          value={text}
          onChange={(event) => setText(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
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
          {!isFetching && !error && hits.length === 0 && <ResultMessage>Kein Kunde gefunden.</ResultMessage>}
          {hits.map((hit) => (
            <ResultItem
              key={hit.id}
              detail={`Nr. ${hit.number}`}
              onClick={() => {
                props.onPick(hit)
                setText('')
                setTerm('')
              }}
            >
              {hit.name || '(ohne Namen)'}
            </ResultItem>
          ))}
        </ResultList>
      )}
    </div>
  )
}
