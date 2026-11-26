import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { Banner, BannerAction, CellButton, Checkbox, Field, FieldError, FieldHint, Fieldset, FormGrid, ListMessage, Panel, PaneTitle, Screen, ScreenTitle,
  ScrollArea, Section, Select, Table, TableHead, Td, TextInput, Th, Toolbar, ToolbarButton, ToolbarSeparator, ToolbarStatus, Tr } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import { currencyApi } from '../currencies/currencyApi'
import { type Bank, bankApi, type BankInput } from './bankApi'

// Maske «Bank» (Original: Context «Bank», Titel «Bankenverwaltung»).
// Oben das Formular der gewählten Bank, darunter die Liste aller Banken. Gespeichert wird
// ausdrücklich (Schaltfläche oder Ctrl+S), wie im Original.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'bank'; id: string }

/**
 * Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. Fehlt der Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt nichts als gewählt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'bank'; bank: Bank }

/** Inhalt des Formulars. Zahlenfelder sind Text, damit auch eine unfertige Eingabe stehen bleibt. */
interface Draft {
  name: string
  accountHolder: string
  street: string
  addressLine2: string
  postalCode: string
  city: string
  canton: string
  phone: string
  /** Id der Währung; leer: keine Währung. */
  currencyId: string
  accountNumber: string
  iban: string
  bic: string
  clearingNumber: string
  qrIban: string
  referenceCustomerId: string
  useQrReference: boolean
  postalAccountNumber: string
  esrCustomerId: string
  esrRecordType: string
  referenceGroupSize: string
  isInvoiceDefault: boolean
}

/** Stand des Formulars: worauf er beruht und was der Benutzer daraus gemacht hat. */
interface Editing {
  /** Auswahl, zu der das Formular gehört (`keyOf`). */
  key: string
  /** Versionsmarke des Datensatzes, aus dem das Formular gefüllt wurde; 0 ohne Datensatz. */
  version: number
  /** Inhalt beim Füllen; weicht `draft` davon ab, gibt es nicht gespeicherte Änderungen. */
  original: Draft
  draft: Draft
}

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API (z. B. «Iban»). */
type FieldErrors = Partial<Record<string, string>>

const queryKey = ['finance', 'banks'] as const
/** Derselbe Schlüssel wie in der Maske «Währung»: Beide Masken teilen sich die geladene Liste. */
const currencyQueryKey = ['finance', 'currencies'] as const

const noBanks: Bank[] = []
const noFieldErrors: FieldErrors = {}

const emptyDraft = (): Draft => ({
  name: '',
  accountHolder: '',
  street: '',
  addressLine2: '',
  postalCode: '',
  city: '',
  canton: '',
  phone: '',
  currencyId: '',
  accountNumber: '',
  iban: '',
  bic: '',
  clearingNumber: '',
  qrIban: '',
  referenceCustomerId: '',
  // Das Original kennt keine Vorgabe (leer = Creditor Reference). Neue Banken beginnen wie dort.
  useQrReference: false,
  postalAccountNumber: '',
  esrCustomerId: '',
  esrRecordType: '',
  referenceGroupSize: '',
  isInvoiceDefault: false,
})

const numberText = (value: number | null): string => (value === null ? '' : String(value))

const draftOfBank = (bank: Bank): Draft => ({
  name: bank.name,
  accountHolder: bank.accountHolder,
  street: bank.street,
  addressLine2: bank.addressLine2,
  postalCode: bank.postalCode,
  city: bank.city,
  canton: bank.canton,
  phone: bank.phone,
  currencyId: bank.currencyId ?? '',
  accountNumber: bank.accountNumber,
  // Angezeigt wird die IBAN in Vierergruppen; gespeichert ist sie ohne Leerzeichen.
  iban: bank.ibanFormatted,
  bic: bank.bic,
  clearingNumber: numberText(bank.clearingNumber),
  qrIban: bank.qrIbanFormatted,
  referenceCustomerId: bank.referenceCustomerId,
  useQrReference: bank.useQrReference,
  postalAccountNumber: bank.postalAccountNumber,
  esrCustomerId: numberText(bank.esrCustomerId),
  esrRecordType: numberText(bank.esrRecordType),
  referenceGroupSize: numberText(bank.referenceGroupSize),
  isInvoiceDefault: bank.isInvoiceDefault,
})

function resolve(selection: Selection, banks: readonly Bank[]): Selected {
  if (selection.kind !== 'bank') {
    return selection
  }
  const bank = banks.find((entry) => entry.id === selection.id)
  return bank ? { kind: 'bank', bank } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'bank' ? `bank:${selected.bank.id}` : selected.kind)

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'bank' ? selected.bank.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft = selected.kind === 'bank' ? draftOfBank(selected.bank) : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const hasChanges = (editing: Editing): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/** Gliedert eine IBAN in Vierergruppen: «ch9300762011623852957» → «CH93 0076 2011 6238 5295 7». */
const groupIban = (text: string): string =>
  text
    .replace(/\s+/g, '')
    .toUpperCase()
    .replace(/(.{4})(?=.)/g, '$1 ')

/** Zahlenfelder des Formulars mit dem Feldnamen der API und der Bezeichnung in der Maske. */
const numberFields = [
  { key: 'clearingNumber', property: 'ClearingNumber', label: 'Clearing-Nr.' },
  { key: 'esrCustomerId', property: 'EsrCustomerId', label: 'BESR-ID' },
  { key: 'esrRecordType', property: 'EsrRecordType', label: 'Eintragstyp' },
  { key: 'referenceGroupSize', property: 'ReferenceGroupSize', label: 'Format' },
] as const

type NumberKey = (typeof numberFields)[number]['key']

/**
 * Prüft, was die API gar nicht erst lesen könnte (Zahlenfelder müssen ganze Zahlen sein), und das
 * Pflichtfeld. Alle übrigen Regeln (IBAN, QR-IBAN, BIC …) prüft die API und meldet sie beim Feld.
 */
function checkDraft(draft: Draft): { input: BankInput; errors: FieldErrors } {
  const errors: FieldErrors = {}
  if (draft.name.trim() === '') {
    errors.Name = 'Der Name ist erforderlich.'
  }

  const numbers: Record<NumberKey, number | null> = { clearingNumber: null, esrCustomerId: null, esrRecordType: null, referenceGroupSize: null }
  for (const field of numberFields) {
    const text = draft[field.key].trim()
    if (text === '') {
      continue
    }
    // Wie im Original (Validator «Integer.Min0.AllowEmpty»): leer oder eine ganze Zahl ab 0.
    if (/^\d{1,9}$/.test(text)) {
      numbers[field.key] = Number(text)
    } else {
      errors[field.property] = `«${field.label}» muss leer oder eine ganze Zahl ab 0 sein.`
    }
  }

  return {
    input: {
      name: draft.name,
      accountHolder: draft.accountHolder,
      street: draft.street,
      addressLine2: draft.addressLine2,
      postalCode: draft.postalCode,
      city: draft.city,
      canton: draft.canton,
      phone: draft.phone,
      currencyId: draft.currencyId === '' ? null : draft.currencyId,
      accountNumber: draft.accountNumber,
      iban: draft.iban,
      bic: draft.bic,
      clearingNumber: numbers.clearingNumber,
      qrIban: draft.qrIban,
      referenceCustomerId: draft.referenceCustomerId,
      useQrReference: draft.useQrReference,
      postalAccountNumber: draft.postalAccountNumber,
      esrCustomerId: numbers.esrCustomerId,
      esrRecordType: numbers.esrRecordType,
      referenceGroupSize: numbers.referenceGroupSize,
      isInvoiceDefault: draft.isInvoiceDefault,
    },
    errors,
  }
}

/** Feldname der API zu einem Feld des Formulars, soweit die Maske dafür eigene Meldungen kennt. */
const checkedProperty: Partial<Record<keyof Draft, string>> = {
  name: 'Name',
  clearingNumber: 'ClearingNumber',
  esrCustomerId: 'EsrCustomerId',
  esrRecordType: 'EsrRecordType',
  referenceGroupSize: 'ReferenceGroupSize',
}

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = {
  Name: 'bank-name',
  ClearingNumber: 'bank-clearing',
  EsrCustomerId: 'bank-besr',
  EsrRecordType: 'bank-record-type',
  ReferenceGroupSize: 'bank-format',
}

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Id der Bank, die geändert wird; `null`: eine neue Bank. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: BankInput
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const byNameAndCity = (a: Bank, b: Bank): number =>
  a.name.localeCompare(b.name, 'de-CH') || a.city.localeCompare(b.city, 'de-CH') || a.id.localeCompare(b.id)

export function BanksPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar, ohne Löschrecht ist «Löschen» gesperrt.
  // Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('finance.banks.edit')
  const canRemove = hasPermission('finance.banks.delete')
  const canListCurrencies = hasPermission('finance.currencies.view')

  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({ queryKey, queryFn: bankApi.list })
  const banks = data ?? noBanks

  // Die Auswahlliste der Währungen stammt aus der Maske «Währung» und braucht deren Leserecht.
  const currencyQuery = useQuery({ queryKey: currencyQueryKey, queryFn: currencyApi.list, enabled: canListCurrencies })
  const { refetch: refetchCurrencies } = currencyQuery
  const currencies = currencyQuery.data

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, banks), [selection, banks])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'bank' && selected.kind === 'none'

  // Das Formular folgt der Auswahl und dem geladenen Stand – ausser es enthält Änderungen: Die
  // überschreibt ein neu geladener Stand nie; stattdessen erscheint unten ein Hinweis. Das wird
  // beim Rendern selbst nachgeführt, damit Formular und Auswahl keinen Durchgang lang auseinanderfallen.
  const loadedVersion = versionOf(selected)
  let editing = storedEditing
  if (editing.key !== keyOf(selected) || (editing.version !== loadedVersion && !hasChanges(editing))) {
    editing = startEditing(selected)
    setEditing(editing)
  }
  const draft = editing.draft

  const isEditing = selected.kind !== 'none'
  const isNew = selected.kind === 'new'
  const isDirty = isEditing && (isNew || hasChanges(editing))
  /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = editing.version !== loadedVersion

  /**
   * Einträge der Auswahlliste «Währung». Die Währung der gewählten Bank steht immer darin, auch wenn
   * sie inzwischen gelöscht wurde oder die Liste nicht geladen werden kann – sonst zeigte das Feld
   * fälschlich «keine».
   */
  const currencyOptions = useMemo(() => {
    const options = (currencies ?? []).map((currency) => ({
      id: currency.id,
      label: currency.isoCode ? `${currency.isoCode} – ${currency.name}` : currency.name || '(ohne Bezeichnung)',
    }))
    const bank = selected.kind === 'bank' ? selected.bank : null
    for (const id of new Set([bank?.currencyId ?? '', draft.currencyId])) {
      if (id !== '' && !options.some((option) => option.id === id)) {
        const known = bank?.currencyId === id && bank.currencyIsoCode !== ''
        options.push({ id, label: known ? `${bank.currencyIsoCode} – ${bank.currencyName}` : '(Währung nicht mehr vorhanden)' })
      }
    }
    return options
  }, [currencies, selected, draft.currencyId])

  /** Verwirft die Eingaben: Das Formular zeigt wieder, womit es gefüllt wurde. */
  const discardChanges = useCallback(() => setEditing((current) => ({ ...current, draft: current.original })), [])

  const select = useCallback(
    (next: Selection) => {
      if (isDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
        return
      }
      setError(null)
      setFieldErrors(noFieldErrors)
      // Auch wenn derselbe Eintrag erneut gewählt wird, sind die Eingaben damit verworfen.
      discardChanges()
      setSelection(next)
    },
    [isDirty, discardChanges],
  )

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob): Promise<Bank> => (id === null ? bankApi.create(input) : bankApi.update(id, version, input)),
    onSuccess: (bank) => {
      // Die Auswahlliste anderer Masken (z. B. Kunde) soll die Änderung sofort zeigen.
      void queryClient.invalidateQueries({ queryKey: ['finance', 'banks', 'options'] })
      queryClient.setQueryData<Bank[]>(queryKey, (list = []) => [...list.filter((entry) => entry.id !== bank.id), bank].sort(byNameAndCity))
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'bank', id: bank.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'bank', bank }))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await bankApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      // Die Auswahlliste anderer Masken (z. B. Kunde) soll die Änderung sofort zeigen.
      void queryClient.invalidateQueries({ queryKey: ['finance', 'banks', 'options'] })
      queryClient.setQueryData<Bank[]>(queryKey, (list = []) => list.filter((entry) => entry.id !== id))
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'bank' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Eintrag gewählt ist.
    if (!canSave) {
      return
    }
    const { input, errors } = checkDraft(editing.draft)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API nicht lesen könnte; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
      return
    }
    startSave({ id: selected.kind === 'bank' ? selected.bank.id : null, version: editing.version, input })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'bank') {
      return
    }
    if (window.confirm(`Soll die Bank «${selected.bank.name || '(ohne Name)'}» gelöscht werden?`)) {
      remove.mutate({ id: selected.bank.id, version: editing.version })
    }
  }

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
      void refetchCurrencies()
    }
  }

  const onRefresh = () => {
    if (isDirty && !window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')) {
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
    setEditing((current) => ({ ...current, draft: { ...current.draft, [key]: value } }))
    // Die eigene Meldung zu diesem Feld gilt für die alte Eingabe.
    const property = checkedProperty[key]
    if (property !== undefined && fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }
  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(property)

  /** Textfeld des Formulars: Bezeichnung, Eingabe und die Meldung zum Feld. */
  const text = (
    key: Exclude<keyof Draft, 'useQrReference' | 'isInvoiceDefault' | 'currencyId'>,
    property: string,
    id: string,
    label: string,
    options: { maxLength?: number; numeric?: boolean; mono?: boolean; onBlur?: () => void; placeholder?: string } = {},
  ) => (
    <Field htmlFor={id} label={label} error={fieldError(property)}>
      <TextInput
        id={id}
        mono={options.mono}
        maxLength={options.maxLength}
        inputMode={options.numeric ? 'numeric' : undefined}
        placeholder={options.placeholder}
        autoComplete="off"
        value={draft[key]}
        onChange={(event) => set(key, event.target.value)}
        onBlur={options.onBlur}
      />
    </Field>
  )

  const title = selected.kind === 'new' ? 'Neue Bank' : selected.kind === 'bank' ? selected.bank.name || '(ohne Name)' : 'Keine Bank gewählt'
  const currencyListMissing = canListCurrencies ? currencyQuery.isError : true

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Bank</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => select({ kind: 'new' })} disabled={busy || !canEdit}>
          Neu
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="save" onClick={onSave} disabled={!canSave} primary title="Speichern (Ctrl+S)">
          {save.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarButton icon="trash" danger onClick={onDelete} disabled={!canDelete}>
          Löschen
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
          {error?.isConflict && !outdated && (
            <BannerAction onClick={reload}>
              Aktuellen Stand laden (Eingaben verwerfen)
            </BannerAction>
          )}
        </Banner>
      )}

      {outdated && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Der Datensatz wurde inzwischen geändert.</p>
          <p className="text-xs">Die eigenen Eingaben beruhen auf dem früheren Stand und sind nicht überschrieben worden.</p>
          <BannerAction onClick={reload} disabled={busy}>
            Aktuellen Stand laden (Eingaben verwerfen)
          </BannerAction>
        </Banner>
      )}

      {recordGone && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => setSelection({ kind: 'none' })}>Schliessen</BannerAction>}>
          <p className="font-medium">Der gewählte Datensatz ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      <div className="flex min-h-0 flex-1 flex-col">
        <Panel
          as="form"
          scroll
          onSubmit={(event) => {
            event.preventDefault()
            onSave()
          }}
        >
          <PaneTitle>{title}</PaneTitle>
          <Fieldset disabled={!isEditing || busy || !canEdit} className="grid grid-cols-1 gap-x-8 gap-y-4 lg:grid-cols-2 2xl:grid-cols-4">
            <Section title="Bank">
              <FormGrid className="grid-cols-[8.5rem_1fr]">
                {text('name', 'Name', 'bank-name', 'Name', { maxLength: 100 })}
                {text('street', 'Street', 'bank-street', 'Strasse', { maxLength: 100 })}
                {text('addressLine2', 'AddressLine2', 'bank-street2', 'Strasse 2', { maxLength: 100 })}
                <Field htmlFor="bank-zip" label="PLZ / Ort" error={fieldError('PostalCode') ?? fieldError('City')}>
                  <div className="flex gap-2">
                    <TextInput id="bank-zip" className="w-24 shrink-0" maxLength={20} autoComplete="off" value={draft.postalCode} onChange={(event) => set('postalCode', event.target.value)} />
                    <TextInput aria-label="Ort" maxLength={100} autoComplete="off" value={draft.city} onChange={(event) => set('city', event.target.value)} />
                  </div>
                </Field>
                {text('canton', 'Canton', 'bank-canton', 'Kanton', { maxLength: 50 })}
                {text('phone', 'Phone', 'bank-phone', 'Telefon', { maxLength: 50 })}
              </FormGrid>
            </Section>

            <Section title="Konto">
              <FormGrid className="grid-cols-[8.5rem_1fr]">
                {text('accountHolder', 'AccountHolder', 'bank-holder', 'Kontoinhaber', { maxLength: 100 })}
                <Field htmlFor="bank-currency" label="Währung" error={fieldError('CurrencyId')}>
                  <Select id="bank-currency" value={draft.currencyId} onChange={(event) => set('currencyId', event.target.value)}>
                    <option value="">– keine (gilt für jede Währung) –</option>
                    {currencyOptions.map((option) => (
                      <option key={option.id} value={option.id}>
                        {option.label}
                      </option>
                    ))}
                  </Select>
                  {currencyListMissing && (
                    <FieldHint>
                      {canListCurrencies ? 'Die Währungen konnten nicht geladen werden.' : 'Die Liste der Währungen braucht das Leserecht auf die Maske «Währung».'}
                    </FieldHint>
                  )}
                </Field>
                {text('accountNumber', 'AccountNumber', 'bank-account', 'Konto-Nr.', { maxLength: 50 })}
                {text('iban', 'Iban', 'bank-iban', 'IBAN', {
                  maxLength: 50,
                  mono: true,
                  placeholder: 'CH00 0000 0000 0000 0000 0',
                  onBlur: () => set('iban', groupIban(draft.iban)),
                })}
                {text('bic', 'Bic', 'bank-bic', 'BIC (SWIFT)', { maxLength: 20, mono: true, onBlur: () => set('bic', draft.bic.replace(/\s+/g, '').toUpperCase()) })}
                {text('clearingNumber', 'ClearingNumber', 'bank-clearing', 'Clearing-Nr.', { maxLength: 5, numeric: true })}
                <span />
                <div>
                  <Checkbox
                    hint="Die Rechnung schlägt diese Bank vor; je Währung gilt eine Bank."
                    checked={draft.isInvoiceDefault}
                    onChange={(checked) => set('isInvoiceDefault', checked)}
                  >
                    Vorgabe für Rechnungen
                  </Checkbox>
                  {fieldError('IsInvoiceDefault') && <FieldError>{fieldError('IsInvoiceDefault')}</FieldError>}
                </div>
              </FormGrid>
            </Section>

            <Section title="QR-Rechnung">
              <FormGrid className="grid-cols-[8.5rem_1fr]">
                {text('qrIban', 'QrIban', 'bank-qr-iban', 'QR-IBAN', {
                  maxLength: 50,
                  mono: true,
                  placeholder: 'CH00 3000 0000 0000 0000 0',
                  onBlur: () => set('qrIban', groupIban(draft.qrIban)),
                })}
                {text('referenceCustomerId', 'ReferenceCustomerId', 'bank-reference-id', 'Creditor-Referenz-ID', { maxLength: 6, numeric: true })}
                <span />
                <div>
                  <Checkbox
                    hint="Nicht gewählt: Es wird eine Creditor Reference (SCOR) erstellt."
                    checked={draft.useQrReference}
                    onChange={(checked) => set('useQrReference', checked)}
                  >
                    QR-Referenz (wie ESR)
                  </Checkbox>
                  {fieldError('UseQrReference') && <FieldError>{fieldError('UseQrReference')}</FieldError>}
                </div>
              </FormGrid>
            </Section>

            <Section title="Einzahlungsschein (ESR)">
              <FormGrid className="grid-cols-[8.5rem_1fr]">
                {text('postalAccountNumber', 'PostalAccountNumber', 'bank-postal-account', 'Postkonto-Nr.', { maxLength: 20, placeholder: '01-12345-6' })}
                {text('esrCustomerId', 'EsrCustomerId', 'bank-besr', 'BESR-ID', { maxLength: 9, numeric: true })}
                {text('esrRecordType', 'EsrRecordType', 'bank-record-type', 'Eintragstyp', { maxLength: 2, numeric: true })}
                {text('referenceGroupSize', 'ReferenceGroupSize', 'bank-format', 'Format', { maxLength: 2, numeric: true, placeholder: 'Ziffern je Gruppe' })}
              </FormGrid>
            </Section>
          </Fieldset>
        </Panel>

        <ScrollArea>
          <Table singleLine>
            <TableHead>
              <tr>
                <Th>Name</Th>
                <Th className="w-36">Ort</Th>
                <Th className="w-36">Konto-Nr.</Th>
                <Th className="w-56">IBAN</Th>
                <Th className="w-20">Währung</Th>
                <Th>Kontoinhaber</Th>
              </tr>
            </TableHead>
            <tbody>
              {banks.map((bank) => {
                const isSelected = selected.kind === 'bank' && selected.bank.id === bank.id
                return (
                  <Tr key={bank.id} selected={isSelected} onClick={() => select({ kind: 'bank', id: bank.id })} aria-selected={isSelected}>
                    <Td flush>
                      <CellButton selected={isSelected} onClick={(event) => { event.stopPropagation(); select({ kind: 'bank', id: bank.id }) }}>
                        {bank.name || '(ohne Name)'}
                      </CellButton>
                    </Td>
                    <Td>{bank.city}</Td>
                    <Td>{bank.accountNumber}</Td>
                    <Td mono small>
                      {bank.ibanFormatted}
                    </Td>
                    <Td>{bank.currencyId === null ? '' : bank.currencyIsoCode || bank.currencyName || '(nicht mehr vorhanden)'}</Td>
                    <Td>{bank.accountHolder}</Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {isLoading && <ListMessage loading>Lädt …</ListMessage>}
          {!isLoading && !loadError && banks.length === 0 && <ListMessage>Noch keine Bank erfasst.</ListMessage>}
        </ScrollArea>
      </div>
    </Screen>
  )
}
