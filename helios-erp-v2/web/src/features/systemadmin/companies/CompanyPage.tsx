import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Checkbox,
  Field,
  FieldHint,
  Fieldset,
  FormGrid,
  Label,
  ListMessage,
  MainPane,
  Screen,
  ScreenTitle,
  Section,
  Select,
  Textarea,
  TextInput,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  ToolbarStatus,
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import { type Currency, currencyApi } from '../../finance/currencies/currencyApi'
import { type PriceListOption, itemPriceApi, priceListOptionsQueryKey } from '../../item/prices/itemPriceApi'
import { type Company, type CompanyInput, companyApi, companyQueryKey } from './companyApi'

// Maske «Firma» (Original: Context «Company»).
//
// Die Firma ist der Mandant. Die Maske zeigt und ändert deshalb nur die eigene Firma; eine Liste
// aller Firmen, «Neu» und «Löschen» gibt es nicht. Gespeichert wird ausdrücklich (Schaltfläche
// oder Ctrl+S), wie im Original.
//
// Abweichungen vom Original, die man der Maske ansieht:
// - Die Firma hat genau eine Adresse (das Original erlaubte mehrere, las aber immer nur eine).
// - Felder, die im Original einem anderen Zweck dienten als ihr Name sagte, heissen hier nach
//   ihrem Zweck: «QR-IBAN» (stand im ersten Drucker-Feld), «Vorsatz der Zahlungsreferenz»
//   (stand in «Ordner»), «Zahlungsreferenz ohne Kundennummer» (Wert «1» im Rechnungsdrucker).
// - Der Werbetext ist reiner Text (im Original formatiert).
// - «Anmeldung erlaubt» ändert nur ein Administrator, und das Sperren wird nachgefragt.

/** Schlüssel der Währungsliste im Abfrage-Cache; derselbe wie in der Maske «Währung». */
const currenciesQueryKey = ['finance', 'currencies'] as const

const administratorPermission = 'system.administrator'

/** Inhalt des Formulars. Zahlen und das Datum stehen als Text darin, wie sie eingegeben werden. */
interface Draft {
  name: string
  isLoginAllowed: boolean
  business: string
  currencyId: string
  /** Standardpreisliste: Id einer Preisliste der Maske «Artikelpreise»; leer = keine. */
  priceListId: string
  vatNumber: string
  isInvoiceValueDateEditable: boolean
  periodClosingDate: string
  qrIban: string
  postAccountNumber: string
  postAccountDisplay: string
  esrRecordType: string
  paymentReferencePrefix: string
  omitCustomerInPaymentReference: boolean
  advertisementText: string
  redPaperPrinter: string
  bluePaperPrinter: string
  invoicePrinter: string
  documentPath: string
  templatePath: string
  savePath: string
  contactPerson: string
  street: string
  houseNumber: string
  postalCode: string
  city: string
  state: string
  phone: string
  phone2: string
  mobile: string
  fax: string
  email: string
  website: string
}

/** Felder des Formulars, die Text enthalten. */
type TextKey = { [K in keyof Draft]: Draft[K] extends string ? K : never }[keyof Draft]

/** Stand des Formulars: worauf er beruht und was der Benutzer daraus gemacht hat. */
interface Editing {
  /** Firma, zu der das Formular gehört. */
  id: string
  /** Versionsmarke des Stands, aus dem das Formular gefüllt wurde. */
  version: number
  /** Inhalt beim Füllen; weicht `draft` davon ab, gibt es nicht gespeicherte Änderungen. */
  original: Draft
  draft: Draft
}

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API (z. B. «Name»). */
type FieldErrors = Partial<Record<string, string>>

const noFieldErrors: FieldErrors = {}

const draftOf = (company: Company): Draft => ({
  name: company.name,
  isLoginAllowed: company.isLoginAllowed,
  business: company.business,
  currencyId: company.currencyId ?? '',
  priceListId: company.priceListId ?? '',
  vatNumber: company.vatNumber,
  isInvoiceValueDateEditable: company.isInvoiceValueDateEditable,
  periodClosingDate: company.periodClosingDate ?? '',
  qrIban: company.qrIban,
  postAccountNumber: company.postAccountNumber === null ? '' : String(company.postAccountNumber),
  postAccountDisplay: company.postAccountDisplay,
  esrRecordType: company.esrRecordType === null ? '' : String(company.esrRecordType),
  paymentReferencePrefix: company.paymentReferencePrefix,
  omitCustomerInPaymentReference: company.omitCustomerInPaymentReference,
  advertisementText: company.advertisementText,
  redPaperPrinter: company.redPaperPrinter,
  bluePaperPrinter: company.bluePaperPrinter,
  invoicePrinter: company.invoicePrinter,
  documentPath: company.documentPath,
  templatePath: company.templatePath,
  savePath: company.savePath,
  contactPerson: company.contactPerson,
  street: company.street,
  houseNumber: company.houseNumber,
  postalCode: company.postalCode,
  city: company.city,
  state: company.state,
  phone: company.phone,
  phone2: company.phone2,
  mobile: company.mobile,
  fax: company.fax,
  email: company.email,
  website: company.website,
})

/** Füllt das Formular aus dem geladenen Stand. */
function startEditing(company: Company): Editing {
  const draft = draftOf(company)
  return { id: company.id, version: company.version, original: draft, draft }
}

const hasChanges = (editing: Editing): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/** Ob der Text ein ISO-Datum (JJJJ-MM-TT) ist, das es im Kalender gibt. */
function isIsoDate(text: string): boolean {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(text)
  if (!match) {
    return false
  }
  const [year, month, day] = [Number(match[1]), Number(match[2]), Number(match[3])]
  const date = new Date(Date.UTC(year, month - 1, day))
  return year >= 1 && date.getUTCFullYear() === year && date.getUTCMonth() === month - 1 && date.getUTCDate() === day
}

/** Liest eine ganze Zahl von 0 bis `max`; leer gilt als «keine». `NaN`, wenn es keine solche Zahl ist. */
function parseWholeNumber(text: string, max: number): number | null {
  const trimmed = text.trim()
  if (trimmed === '') {
    return null
  }
  if (!/^\d{1,10}$/.test(trimmed)) {
    return Number.NaN
  }
  const value = Number(trimmed)
  return value <= max ? value : Number.NaN
}

/** IBAN ohne Leerraum und in Grossbuchstaben: die Form, in der die API sie speichert. */
const normalizeIban = (text: string): string => text.replace(/\s+/g, '').toUpperCase()

/** Prüft Aufbau und Prüfziffer (Modulo 97) einer IBAN in der Form von `normalizeIban`. */
function isValidIban(iban: string): boolean {
  if (!/^[A-Z]{2}\d{2}[A-Z0-9]{11,30}$/.test(iban)) {
    return false
  }
  let remainder = 0
  for (const character of iban.slice(4) + iban.slice(0, 4)) {
    const code = character.charCodeAt(0)
    // Ziffern zählen als sie selbst, Buchstaben als 10 bis 35.
    remainder = code <= 57 ? (remainder * 10 + (code - 48)) % 97 : (remainder * 100 + (code - 55)) % 97
  }
  return remainder === 1
}

const isPlausibleEmail = (text: string): boolean => /^[^\s@]+@[^\s@]+$/.test(text)

const maxPostAccountNumber = 999_999_999
const maxEsrRecordType = 99

/**
 * Prüft, was die API gar nicht erst lesen könnte (Zahlen, Datum), und was sich ohne Aufruf sagen
 * lässt. Alle Regeln prüft die API noch einmal.
 */
function checkDraft(draft: Draft): { input: CompanyInput; errors: FieldErrors } {
  const errors: FieldErrors = {}
  if (draft.name.trim() === '') {
    errors.Name = 'Der Name der Firma ist erforderlich.'
  }
  if (draft.periodClosingDate !== '' && !isIsoDate(draft.periodClosingDate)) {
    errors.PeriodClosingDate = 'Bitte ein gültiges Datum eingeben oder das Feld leeren.'
  }
  const qrIban = normalizeIban(draft.qrIban)
  if (qrIban !== '' && !isValidIban(qrIban)) {
    errors.QrIban = 'Die QR-IBAN ist keine gültige IBAN.'
  }
  const postAccountNumber = parseWholeNumber(draft.postAccountNumber, maxPostAccountNumber)
  if (Number.isNaN(postAccountNumber)) {
    errors.PostAccountNumber = 'Die Postkonto-Nummer ist eine Zahl mit höchstens neun Ziffern, ohne Trennzeichen.'
  }
  const esrRecordType = parseWholeNumber(draft.esrRecordType, maxEsrRecordType)
  if (Number.isNaN(esrRecordType)) {
    errors.EsrRecordType = 'Die Belegart ist eine Zahl von 0 bis 99.'
  }
  if (!/^\d*$/.test(draft.paymentReferencePrefix.trim())) {
    errors.PaymentReferencePrefix = 'Der Vorsatz der Zahlungsreferenz darf nur Ziffern enthalten.'
  }
  if (draft.email.trim() !== '' && !isPlausibleEmail(draft.email.trim())) {
    errors.Email = 'Die E-Mail-Adresse ist ungültig.'
  }
  return {
    errors,
    input: {
      ...draft,
      currencyId: draft.currencyId === '' ? null : draft.currencyId,
      priceListId: draft.priceListId === '' ? null : draft.priceListId,
      periodClosingDate: draft.periodClosingDate === '' ? null : draft.periodClosingDate,
      postAccountNumber,
      esrRecordType,
    },
  }
}

/** Feldname der API zu einem Feld des Formulars. */
const propertyOf = (key: keyof Draft): string => key.charAt(0).toUpperCase() + key.slice(1)

/** Eingabefeld zu einem Feldnamen der API. */
const inputIdOf = (property: string): string => `company-${property}`

/** Regel der API, die zu einem Feld gehört, soweit sie über die Längenprüfung hinausgeht. */
const ruleOfProperty: Partial<Record<string, string>> = {
  QrIban: 'systemadmin.company.qr_iban_invalid',
  Email: 'systemadmin.company.email_invalid',
  PaymentReferencePrefix: 'systemadmin.company.payment_reference_prefix_invalid',
}

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: CompanyInput
  /** Name oder «Anmeldung erlaubt» ändern sich: Die Sitzung wird danach neu gelesen. */
  affectsSession: boolean
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const discardQuestion = 'Die Änderungen sind noch nicht gespeichert. Verwerfen?'

const lockOutQuestion =
  'Ohne «Anmeldung erlaubt» kann sich in dieser Firma niemand mehr anmelden – auch Sie selbst nicht. ' +
  'Alle laufenden Sitzungen der Firma enden sofort, auch Ihre eigene. ' +
  'Wieder erlauben lässt sich die Anmeldung danach nicht mehr in dieser Maske, sondern nur durch den Betreiber des Systems.\n\n' +
  'Die Anmeldung wirklich sperren?'

export function CompanyPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar. Die API prüft dieselben Rechte noch einmal.
  const { hasPermission, refreshSession } = useAuth()
  const canEdit = hasPermission('systemadmin.companies.edit')
  const isAdministrator = hasPermission(administratorPermission)
  const canListCurrencies = hasPermission('finance.currencies.view')

  const { data: company, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: companyQueryKey,
    queryFn: companyApi.get,
  })
  // Die Währungen pflegt die Maske «Währung»; hier dienen sie nur der Auswahl.
  const currencies = useQuery({ queryKey: currenciesQueryKey, queryFn: currencyApi.list, enabled: canListCurrencies })
  // Die Preislisten pflegt die Maske «Artikelpreise»; die Auswahlliste verlangt nur eine Anmeldung.
  const priceLists = useQuery({ queryKey: priceListOptionsQueryKey(), queryFn: () => itemPriceApi.listOptions() })

  const [storedEditing, setEditing] = useState<Editing | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  // Das Formular folgt dem geladenen Stand – ausser es enthält Änderungen: Die überschreibt ein neu
  // geladener Stand nie; stattdessen erscheint ein Hinweis. Das wird beim Rendern selbst
  // nachgeführt, damit Formular und Stand keinen Durchgang lang auseinanderfallen.
  let editing = storedEditing
  if (company && (editing === null || editing.id !== company.id || (editing.version !== company.version && !hasChanges(editing)))) {
    editing = startEditing(company)
    setEditing(editing)
  }

  const isDirty = editing !== null && hasChanges(editing)
  /** Die Firma wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = editing !== null && company !== undefined && editing.version !== company.version

  /** Verwirft die Eingaben: Das Formular zeigt wieder, womit es gefüllt wurde. */
  const discardChanges = useCallback(() => setEditing((current) => (current === null ? null : { ...current, draft: current.original })), [])

  const save = useMutation({
    mutationFn: ({ version, input }: SaveJob): Promise<Company> => companyApi.update(version, input),
    onSuccess: (saved, job) => {
      queryClient.setQueryData<Company>(companyQueryKey, saved)
      setError(null)
      setFieldErrors(noFieldErrors)
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing(saved))
      // Der Rahmen zeigt den Namen der Firma aus der Sitzung, und eine gesperrte Anmeldung betrifft sie ebenfalls.
      if (job.affectsSession) {
        void refreshSession()
      }
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending
  const canSave = isDirty && !busy && canEdit

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    if (!canSave || editing === null) {
      return
    }
    const { input, errors } = checkDraft(editing.draft)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API nicht lesen könnte; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf(firstInvalid))?.focus()
      return
    }
    // Die Anmeldung zu sperren, schliesst alle Benutzer der Firma aus – auch den, der es tut.
    if (editing.original.isLoginAllowed && !input.isLoginAllowed && !window.confirm(lockOutQuestion)) {
      return
    }
    startSave({
      version: editing.version,
      input,
      affectsSession: input.name.trim() !== editing.original.name || input.isLoginAllowed !== editing.original.isLoginAllowed,
    })
  }, [canSave, editing, startSave])

  /**
   * Lädt den aktuellen Stand und verwirft die Eingaben. Die Eingaben werden zuerst verworfen; ein
   * Formular ohne Änderungen übernimmt den neu geladenen Stand von selbst (siehe oben).
   */
  const reload = () => {
    setError(null)
    setFieldErrors(noFieldErrors)
    discardChanges()
    void refetch()
    if (canListCurrencies) {
      void currencies.refetch()
    }
    void priceLists.refetch()
  }

  const onRefresh = () => {
    if (isDirty && !window.confirm(discardQuestion)) {
      return
    }
    reload()
  }

  // Ctrl+S speichert wie im Original – nur in der sichtbaren Maske, nicht in ausgeblendeten Registerkarten.
  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
        event.preventDefault()
        onSave()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active, onSave])

  // Dem Rahmen melden, ob es nicht gespeicherte Änderungen gibt: Er fragt damit vor dem
  // Schliessen der Registerkarte und vor dem Abmelden nach.
  useEffect(() => {
    onDirtyChange?.(isDirty)
  }, [isDirty, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])

  // Das Original fragt beim Schliessen der Maske nach ungespeicherten Änderungen (Aktion «Closing»).
  // Im Browser übernimmt das die Rückfrage beim Verlassen oder Schliessen der Seite.
  useEffect(() => {
    if (!isDirty) {
      return
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [isDirty])

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) => {
    setEditing((current) => (current === null ? null : { ...current, draft: { ...current.draft, [key]: value } }))
    // Die eigene Meldung zu diesem Feld gilt für die alte Eingabe.
    const property = propertyOf(key)
    if (fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }

  const fieldError = (property: string): string | undefined => {
    const rule = ruleOfProperty[property]
    return (
      fieldErrors[property] ??
      error?.messageFor(property) ??
      (rule === undefined ? undefined : error?.details.find((detail) => detail.rule === rule)?.message)
    )
  }

  const draft = editing?.draft
  const readOnly = !canEdit || busy

  /** Einzeiliges Textfeld mit Beschriftung. */
  const textField = (key: TextKey, label: string, maxLength: number, options: { width?: string; hint?: string; inputMode?: 'numeric' | 'tel' | 'email' | 'url' } = {}) => {
    const property = propertyOf(key)
    const id = inputIdOf(property)
    return (
      <>
        <Label htmlFor={id} className={labelLayout}>
          {label}
        </Label>
        <Field error={fieldError(property)} hint={options.hint}>
          <TextInput
            id={id}
            className={options.width}
            maxLength={maxLength}
            inputMode={options.inputMode}
            autoComplete="off"
            value={draft?.[key] ?? ''}
            onChange={(event) => set(key, event.target.value)}
          />
        </Field>
      </>
    )
  }

  const currencyList: Currency[] = currencies.data ?? []
  const currencyKnown = draft !== undefined && currencyList.some((currency) => currency.id === draft.currencyId)

  const priceListOptions: PriceListOption[] = priceLists.data ?? []
  const priceListKnown = draft !== undefined && priceListOptions.some((list) => list.id === draft.priceListId)
  // Solange nur die Nummer des Altsystems vorhanden ist, nennt die Maske sie; gewählt wird ausdrücklich.
  const legacyPriceListNumber = draft !== undefined && draft.priceListId === '' ? (company?.priceListLegacyId ?? null) : null
  const legacyPriceList = legacyPriceListNumber === null ? undefined : priceListOptions.find((list) => list.legacyId === legacyPriceListNumber)
  const priceListHint = priceLists.error
    ? 'Die Preislisten konnten nicht geladen werden.'
    : legacyPriceListNumber !== null
      ? `Altsystem: Preisliste Nr. ${legacyPriceListNumber}${legacyPriceList ? ` («${legacyPriceList.name}»)` : ''}`
      : undefined

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Firma</ScreenTitle>
        <ToolbarButton icon="save" onClick={onSave} disabled={!canSave} primary title="Speichern (Ctrl+S)">
          {save.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || isFetching}>
          {isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      {(error ?? loadError) && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(error ?? (loadError as Error)).message}</p>
          {error && error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {error !== null && error.isConflict && !outdated && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
        </Banner>
      )}

      {outdated && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Die Firma wurde inzwischen geändert.</p>
          <p className="text-xs">Die eigenen Eingaben beruhen auf dem früheren Stand und sind nicht überschrieben worden.</p>
          <BannerAction onClick={reload} disabled={busy}>
            Aktuellen Stand laden (Eingaben verwerfen)
          </BannerAction>
        </Banner>
      )}

      {isLoading && <ListMessage loading>Lädt …</ListMessage>}

      {draft !== undefined && (
        <MainPane
          as="form"
          scroll
          padded
          onSubmit={(event) => {
            event.preventDefault()
            onSave()
          }}
        >
          <Fieldset disabled={readOnly} className="grid max-w-6xl grid-cols-1 gap-x-8 gap-y-4 xl:grid-cols-2">
            <Section title="Firma" level={2}>
              <FormGrid>
                {textField('name', 'Name', 200)}
                {textField('business', 'Geschäft', 200)}
                <Label htmlFor="company-CurrencyId" className={labelLayout}>
                  Währung
                </Label>
                <Field
                  error={fieldError('CurrencyId')}
                  hint={
                    !canListCurrencies
                      ? 'Die Währungen sind ohne Leserecht auf die Maske «Währung» nicht wählbar.'
                      : currencies.error
                        ? 'Die Währungen konnten nicht geladen werden.'
                        : undefined
                  }
                >
                  <Select
                    id="company-CurrencyId"
                    className="max-w-xs"
                    value={draft.currencyId}
                    disabled={!canListCurrencies || currencies.data === undefined}
                    onChange={(event) => set('currencyId', event.target.value)}
                  >
                    <option value="">(keine)</option>
                    {draft.currencyId !== '' && !currencyKnown && <option value={draft.currencyId}>(nicht in der Liste)</option>}
                    {currencyList.map((currency) => (
                      <option key={currency.id} value={currency.id}>
                        {currency.isoCode === '' ? currency.name : `${currency.isoCode} – ${currency.name}`}
                      </option>
                    ))}
                  </Select>
                </Field>
                <Label htmlFor="company-PriceListId" className={labelLayout}>
                  Preisliste
                </Label>
                <Field error={fieldError('PriceListId')} hint={priceListHint}>
                  <Select
                    id="company-PriceListId"
                    className="max-w-xs"
                    value={draft.priceListId}
                    disabled={priceLists.data === undefined}
                    onChange={(event) => set('priceListId', event.target.value)}
                  >
                    <option value="">(keine)</option>
                    {draft.priceListId !== '' && !priceListKnown && (
                      <option value={draft.priceListId}>{priceLists.data === undefined ? '…' : '(nicht verfügbar)'}</option>
                    )}
                    {priceListOptions.map((list) => (
                      <option key={list.id} value={list.id}>
                        {list.name}
                      </option>
                    ))}
                  </Select>
                </Field>
                {textField('vatNumber', 'MWST-Nr.', 50, { width: 'max-w-xs' })}
                <Label htmlFor="company-PeriodClosingDate" className={labelLayout}>
                  Buchungsabschluss
                </Label>
                <Field error={fieldError('PeriodClosingDate')} hint="Bis und mit diesem Tag ist die Periode abgeschlossen.">
                  <TextInput
                    id="company-PeriodClosingDate"
                    type="date"
                    className="max-w-40"
                    value={draft.periodClosingDate}
                    onChange={(event) => set('periodClosingDate', event.target.value)}
                  />
                </Field>
                <span />
                <Checkbox
                  id="company-IsInvoiceValueDateEditable"
                  checked={draft.isInvoiceValueDateEditable}
                  onChange={(checked) => set('isInvoiceValueDateEditable', checked)}
                >
                  Valutadatum der Rechnung ist änderbar
                </Checkbox>
                <span />
                <div>
                  <Checkbox
                    id="company-IsLoginAllowed"
                    checked={draft.isLoginAllowed}
                    disabled={!isAdministrator}
                    onChange={(checked) => set('isLoginAllowed', checked)}
                  >
                    Anmeldung erlaubt
                  </Checkbox>
                  <FieldHint>
                    {isAdministrator
                      ? 'Ohne diese Markierung kann sich in der Firma niemand mehr anmelden; laufende Sitzungen enden.'
                      : 'Diese Markierung ändert nur ein Administrator.'}
                  </FieldHint>
                </div>
              </FormGrid>
            </Section>

            <Section title="Adresse und Kontakt" level={2}>
              <FormGrid>
                {textField('contactPerson', 'Name', 200)}
                {textField('street', 'Strasse', 200)}
                {textField('houseNumber', 'Hausnummer', 50, { width: 'max-w-32' })}
                <Label htmlFor="company-PostalCode" className={labelLayout}>
                  PLZ / Ort
                </Label>
                <Field error={fieldError('PostalCode') ?? fieldError('City')}>
                  <div className="flex gap-2">
                    <TextInput
                      id="company-PostalCode"
                      className="max-w-24"
                      maxLength={20}
                      autoComplete="off"
                      aria-label="Postleitzahl"
                      value={draft.postalCode}
                      onChange={(event) => set('postalCode', event.target.value)}
                    />
                    <TextInput
                      id="company-City"
                      maxLength={100}
                      autoComplete="off"
                      aria-label="Ort"
                      value={draft.city}
                      onChange={(event) => set('city', event.target.value)}
                    />
                  </div>
                </Field>
                {textField('state', 'Kanton', 100, { width: 'max-w-xs' })}
                {textField('phone', 'Telefon', 50, { width: 'max-w-xs', inputMode: 'tel' })}
                {textField('phone2', 'Telefon G', 50, { width: 'max-w-xs', inputMode: 'tel' })}
                {textField('mobile', 'Mobil', 50, { width: 'max-w-xs', inputMode: 'tel' })}
                {textField('fax', 'Telefax', 50, { width: 'max-w-xs', inputMode: 'tel' })}
                {textField('email', 'E-Mail', 200, { inputMode: 'email' })}
                {textField('website', 'URL', 200, { inputMode: 'url' })}
              </FormGrid>
            </Section>

            <Section title="Zahlungsangaben der Rechnung" level={2}>
              <FormGrid>
                {textField('qrIban', 'QR-IBAN', 42, { width: 'max-w-sm', hint: 'Leerzeichen sind erlaubt; gespeichert wird ohne.' })}
                {textField('postAccountNumber', 'Postkonto-Nr.', 9, {
                  width: 'max-w-40',
                  inputMode: 'numeric',
                  hint: 'Zahl ohne Trennzeichen. Leer: Die Zahlungsreferenz wird mit den Angaben der Bank gebildet.',
                })}
                {textField('postAccountDisplay', 'Postkonto-Format', 50, { width: 'max-w-40', hint: 'So wird das Postkonto gedruckt.' })}
                {textField('esrRecordType', 'Belegart', 2, { width: 'max-w-20', inputMode: 'numeric' })}
                {textField('paymentReferencePrefix', 'Vorsatz der Zahlungsreferenz', 10, {
                  width: 'max-w-40',
                  inputMode: 'numeric',
                  hint: 'Ziffern, die in der Referenz vor der Kundennummer stehen.',
                })}
                <span />
                <Checkbox
                  id="company-OmitCustomerInPaymentReference"
                  checked={draft.omitCustomerInPaymentReference}
                  onChange={(checked) => set('omitCustomerInPaymentReference', checked)}
                >
                  Zahlungsreferenz ohne Kundennummer
                </Checkbox>
                <Label htmlFor="company-AdvertisementText" className={labelLayout}>
                  Werbetext
                </Label>
                <Field error={fieldError('AdvertisementText')} hint="Reiner Text auf dem Zahlteil; Zeilenumbrüche bleiben erhalten.">
                  <Textarea
                    id="company-AdvertisementText"
                    className="min-h-24 resize-y whitespace-pre-wrap"
                    maxLength={2000}
                    value={draft.advertisementText}
                    onChange={(event) => set('advertisementText', event.target.value)}
                  />
                </Field>
              </FormGrid>
            </Section>

            <Section title="Drucker und Verzeichnisse" level={2}>
              <FormGrid>
                {textField('redPaperPrinter', 'Drucker 1', 100)}
                {textField('bluePaperPrinter', 'Drucker (Blue Paper)', 100)}
                {textField('invoicePrinter', 'Drucker (Rechnung)', 100, {
                  hint: 'Die Drucker gelten für Benutzer, die keine eigenen Drucker haben.',
                })}
                {textField('documentPath', 'Verzeichnis für Dokumente', 260)}
                {textField('templatePath', 'Verzeichnis für Vorlagen', 260)}
                {textField('savePath', 'Verzeichnis für gespeicherte Dokumente', 260, {
                  hint: 'Die Verzeichnisse gelten für Bereiche ohne eigene Angabe.',
                })}
              </FormGrid>
            </Section>
          </Fieldset>
        </MainPane>
      )}
    </Screen>
  )
}

/** Beschriftungen dieser Maske sind höchstens 12rem breit und brechen um, wie bisher. */
const labelLayout = 'max-w-48 whitespace-normal'
