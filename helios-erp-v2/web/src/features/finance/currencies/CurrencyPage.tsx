import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { Banner, BannerAction, Checkbox, Field, FieldError, FieldHint, FormGrid, Label, ListMessage, MainPane, NumberInput, Panel, PaneTitle, Screen,
  ScreenTitle, ScrollArea, SidePane, Split, Table, TableHead, Td, TextInput, Th, Toolbar, ToolbarButton, ToolbarSeparator, ToolbarStatus, Tr,
  TreeItem } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { formatDate, formatRate, todayIso } from '../../../lib/format'
import { useAuth } from '../../auth/authContext'
import { type Currency, currencyApi, type ExchangeRate } from './currencyApi'

// Maske «Währung» (Original: Context «Currency»).
// Links der Baum Währungen > Kursperioden, rechts das Formular des gewählten Eintrags,
// darunter die Liste der Einträge derselben Ebene. Gespeichert wird ausdrücklich
// (Schaltfläche oder Ctrl+S), wie im Original.

/** Was der Benutzer gewählt hat – nur Schlüssel; die Datensätze dazu stehen in der geladenen Liste. */
type Selection =
  | { kind: 'root' }
  | { kind: 'currency'; id: string }
  | { kind: 'rate'; currencyId: string; id: string }
  | { kind: 'new-currency' }
  | { kind: 'new-rate'; currencyId: string }

/**
 * Die Auswahl zusammen mit ihren Datensätzen aus der geladenen Liste. Fehlt ein Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt die Wurzel als gewählt. Damit kann nirgends
 * auf einen Datensatz zugegriffen werden, den es nicht mehr gibt.
 */
type Selected =
  | { kind: 'root' }
  | { kind: 'new-currency' }
  | { kind: 'currency'; currency: Currency }
  | { kind: 'new-rate'; currency: Currency }
  | { kind: 'rate'; currency: Currency; rate: ExchangeRate }

interface Draft {
  name: string
  isoCode: string
  symbol: string
  isBaseCurrency: boolean
  rate: string
  validFrom: string
  validTo: string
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

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API (z. B. «Rate»). */
type FieldErrors = Partial<Record<string, string>>

const queryKey = ['finance', 'currencies'] as const

const noCurrencies: Currency[] = []
const noFieldErrors: FieldErrors = {}

const emptyDraft = (): Draft => ({
  name: '',
  isoCode: '',
  symbol: '',
  isBaseCurrency: false,
  // Vorgaben des Originals für neue Zeilen: Kurs 1.0000, gültig von/bis heute.
  rate: '1.0000',
  validFrom: todayIso(),
  validTo: todayIso(),
})

const draftOfCurrency = (currency: Currency): Draft => ({
  name: currency.name,
  isoCode: currency.isoCode,
  symbol: currency.symbol,
  isBaseCurrency: currency.isBaseCurrency,
  rate: currency.rate.toFixed(4),
  validFrom: currency.validFrom,
  validTo: currency.validTo,
})

const draftOfRate = (rate: ExchangeRate): Draft => ({
  ...emptyDraft(),
  name: rate.label,
  rate: rate.rate.toFixed(4),
  validFrom: rate.validFrom,
  validTo: rate.validTo,
})

function resolve(selection: Selection, currencies: readonly Currency[]): Selected {
  switch (selection.kind) {
    case 'root':
    case 'new-currency':
      return selection
    case 'currency':
    case 'new-rate': {
      const id = selection.kind === 'currency' ? selection.id : selection.currencyId
      const currency = currencies.find((entry) => entry.id === id)
      return currency ? { kind: selection.kind, currency } : { kind: 'root' }
    }
    case 'rate': {
      const currency = currencies.find((entry) => entry.id === selection.currencyId)
      const rate = currency?.rates.find((entry) => entry.id === selection.id)
      return currency && rate ? { kind: 'rate', currency, rate } : { kind: 'root' }
    }
  }
}

const keyOf = (selected: Selected): string =>
  selected.kind === 'currency' ? `currency:${selected.currency.id}`
  : selected.kind === 'rate' ? `rate:${selected.currency.id}:${selected.rate.id}`
  : selected.kind === 'new-rate' ? `new-rate:${selected.currency.id}`
  : selected.kind

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number =>
  selected.kind === 'currency' ? selected.currency.version
  : selected.kind === 'rate' ? selected.rate.version
  : 0

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft =
    selected.kind === 'currency' ? draftOfCurrency(selected.currency)
    : selected.kind === 'rate' ? draftOfRate(selected.rate)
    : selected.kind === 'new-rate' ? { ...emptyDraft(), name: selected.currency.isoCode }
    : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const hasChanges = (editing: Editing): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/** Liest einen Kurs, wie er eingegeben wird («0.9428» oder «0,9428»); `NaN`, wenn es keine Zahl ist. */
const parseRate = (text: string): number => {
  const trimmed = text.trim()
  return /^[+-]?(\d+([.,]\d*)?|[.,]\d+)$/.test(trimmed) ? Number(trimmed.replace(',', '.')) : Number.NaN
}

/** Ob der Text ein ISO-Datum (JJJJ-MM-TT) ist, das es im Kalender gibt. */
function isIsoDate(text: string): boolean {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(text)
  if (!match) {
    return false
  }
  const [year, month, day] = [Number(match[1]), Number(match[2]), Number(match[3])]
  const date = new Date(Date.UTC(year, month - 1, day))
  return date.getUTCFullYear() === year && date.getUTCMonth() === month - 1 && date.getUTCDate() === day
}

/**
 * Prüft, was die API gar nicht erst lesen könnte: Kurs und Daten müssen eine Zahl bzw. Daten sein,
 * bevor sie gesendet werden. Alle fachlichen Regeln prüft die API.
 */
function checkDraft(draft: Draft): { rate: number; errors: FieldErrors } {
  const errors: FieldErrors = {}
  const rate = parseRate(draft.rate)
  if (draft.rate.trim() === '') {
    errors.Rate = 'Bitte einen Kurs eingeben.'
  } else if (!Number.isFinite(rate)) {
    errors.Rate = 'Der Kurs ist keine gültige Zahl.'
  }
  if (!isIsoDate(draft.validFrom)) {
    errors.ValidFrom = 'Bitte ein gültiges Datum «gültig von» eingeben.'
  }
  if (!isIsoDate(draft.validTo)) {
    errors.ValidTo = 'Bitte ein gültiges Datum «bis» eingeben.'
  }
  return { rate, errors }
}

/** Feldname der API zu einem Feld des Formulars, soweit die Maske dafür eigene Meldungen kennt. */
const checkedProperty: Partial<Record<keyof Draft, string>> = { rate: 'Rate', validFrom: 'ValidFrom', validTo: 'ValidTo' }

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = { Rate: 'cur-rate', ValidFrom: 'cur-from', ValidTo: 'cur-to' }

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  selected: Exclude<Selected, { kind: 'root' }>
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  draft: Draft
  rate: number
}

interface RemoveJob {
  selected: Extract<Selected, { kind: 'currency' | 'rate' }>
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

export function CurrencyPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar (das Original sperrte dann Neu und Speichern),
  // ohne Löschrecht ist «Löschen» gesperrt. Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('finance.currencies.edit')
  const canRemove = hasPermission('finance.currencies.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey,
    queryFn: currencyApi.list,
  })
  const currencies = data ?? noCurrencies

  const [selection, setSelection] = useState<Selection>({ kind: 'root' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'root' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, currencies), [selection, currencies])
  const selectedCurrency = selected.kind === 'currency' || selected.kind === 'rate' || selected.kind === 'new-rate' ? selected.currency : null
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind !== 'root' && selected.kind === 'root'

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

  const isEditing = selected.kind !== 'root'
  const isRate = selected.kind === 'rate' || selected.kind === 'new-rate'
  const isNew = selected.kind === 'new-currency' || selected.kind === 'new-rate'
  const isDirty = isEditing && (isNew || hasChanges(editing))
  /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = editing.version !== loadedVersion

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

  const putInCache = (currency: Currency) => {
    // Die Auswahlliste anderer Masken (z. B. Kunde) soll die Änderung sofort zeigen.
    void queryClient.invalidateQueries({ queryKey: ['finance', 'currencies', 'options'] })
    return queryClient.setQueryData<Currency[]>(queryKey, (list = []) => {
      const others = list.filter((entry) => entry.id !== currency.id)
      return [...others, currency].sort((a, b) => a.name.localeCompare(b.name, 'de-CH') || a.isoCode.localeCompare(b.isoCode))
    })
  }

  const save = useMutation({
    mutationFn: async ({ selected: target, version, draft: values, rate }: SaveJob): Promise<{ currency: Currency; next: Selection }> => {
      const rateInput = { label: values.name, rate, validFrom: values.validFrom, validTo: values.validTo }
      const currencyInput = {
        name: values.name,
        isoCode: values.isoCode,
        symbol: values.symbol,
        isBaseCurrency: values.isBaseCurrency,
        rate,
        validFrom: values.validFrom,
        validTo: values.validTo,
      }
      switch (target.kind) {
        case 'new-currency': {
          const currency = await currencyApi.create(currencyInput)
          return { currency, next: { kind: 'currency', id: currency.id } }
        }
        case 'currency': {
          const currency = await currencyApi.update(target.currency.id, version, currencyInput)
          return { currency, next: { kind: 'currency', id: currency.id } }
        }
        case 'new-rate': {
          const before = new Set(target.currency.rates.map((entry) => entry.id))
          const currency = await currencyApi.addRate(target.currency.id, rateInput)
          const added = currency.rates.find((entry) => !before.has(entry.id))
          return { currency, next: added ? { kind: 'rate', currencyId: currency.id, id: added.id } : { kind: 'currency', id: currency.id } }
        }
        case 'rate': {
          const currency = await currencyApi.updateRate(target.currency.id, target.rate.id, version, rateInput)
          return { currency, next: { kind: 'rate', currencyId: currency.id, id: target.rate.id } }
        }
      }
    },
    onSuccess: ({ currency, next }) => {
      const previousBase = currency.isBaseCurrency
        ? currencies.some((entry) => entry.isBaseCurrency && entry.id !== currency.id)
        : false
      putInCache(currency)
      if (previousBase) {
        // Die bisherige Hauswährung hat das Kennzeichen im selben Speichervorgang abgegeben. Bis die
        // Liste neu geladen ist (sie liefert auch deren neue Versionsmarke), zeigt sie es schon so.
        queryClient.setQueryData<Currency[]>(queryKey, (list = []) =>
          list.map((entry) => (entry.id !== currency.id && entry.isBaseCurrency ? { ...entry, isBaseCurrency: false } : entry)),
        )
        void queryClient.invalidateQueries({ queryKey })
      }
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection(next)
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing(resolve(next, [currency])))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ selected: target, version }: RemoveJob): Promise<{ next: Selection; update: (list: Currency[]) => Currency[] }> => {
      if (target.kind === 'rate') {
        const currency = await currencyApi.removeRate(target.currency.id, target.rate.id, version)
        return { next: { kind: 'currency', id: currency.id }, update: (list) => list.map((entry) => (entry.id === currency.id ? currency : entry)) }
      }
      await currencyApi.remove(target.currency.id, version)
      return { next: { kind: 'root' }, update: (list) => list.filter((entry) => entry.id !== target.currency.id) }
    },
    onSuccess: ({ next, update }) => {
      // Die Auswahlliste anderer Masken (z. B. Kunde) soll die Änderung sofort zeigen.
      void queryClient.invalidateQueries({ queryKey: ['finance', 'currencies', 'options'] })
      queryClient.setQueryData<Currency[]>(queryKey, (list = []) => update(list))
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection(next)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  // Es gibt immer genau eine Hauswährung (Entscheid C-005): Sie lässt sich nicht löschen, und ihr
  // Kennzeichen lässt sich nicht abwählen – es wechselt, indem eine andere Währung es erhält.
  // Die API prüft beides noch einmal.
  const isStoredBase = selected.kind === 'currency' && selected.currency.isBaseCurrency
  const currentBase = currencies.find((entry) => entry.isBaseCurrency) ?? null
  /** Die Währung, die das Kennzeichen beim Speichern abgibt, falls das Formular es neu setzt. */
  const replacedBase =
    !isRate && draft.isBaseCurrency && !isStoredBase && currentBase && currentBase.id !== selectedCurrency?.id ? currentBase : null
  const canDelete = (selected.kind === 'currency' || selected.kind === 'rate') && !busy && canRemove && !isStoredBase

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Eintrag gewählt ist (nicht die Wurzel).
    if (!canSave) {
      return
    }
    const { rate, errors } = checkDraft(editing.draft)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API nicht lesen könnte; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
      return
    }
    startSave({ selected, version: editing.version, draft: editing.draft, rate })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'currency' && selected.kind !== 'rate') {
      return
    }
    const what =
      selected.kind === 'rate'
        ? `die Kursperiode ${formatDate(selected.rate.validFrom)} bis ${formatDate(selected.rate.validTo)}`
        : `die Währung «${selected.currency.name}» mit ihren Kursperioden`
    if (window.confirm(`Soll ${what} gelöscht werden?`)) {
      remove.mutate({ selected, version: editing.version })
    }
  }

  /**
   * Lädt den aktuellen Stand und verwirft die Eingaben. Die Eingaben werden zuerst verworfen; ein
   * Formular ohne Änderungen übernimmt den neu geladenen Stand von selbst (siehe oben). Nach dem
   * Laden muss darum nichts mehr gesetzt werden – und nichts kann dabei veraltet sein.
   */
  const reload = () => {
    setError(null)
    setFieldErrors(noFieldErrors)
    discardChanges()
    void refetch()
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

  const title =
    selected.kind === 'new-currency' ? 'Neue Währung'
    : selected.kind === 'new-rate' ? `Neuer Kurs für ${selected.currency.name}`
    : selected.kind === 'rate' ? `Kurs ${selected.currency.name}`
    : selected.kind === 'currency' ? selected.currency.name
    : 'Alle Währungen'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Währung</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => select({ kind: 'new-currency' })} disabled={busy || !canEdit}>
          Neue Währung
        </ToolbarButton>
        <ToolbarButton
          icon="plus"
          onClick={() => selectedCurrency && select({ kind: 'new-rate', currencyId: selectedCurrency.id })}
          disabled={busy || !selectedCurrency || !canEdit}
          title={selectedCurrency ? undefined : 'Zuerst eine Währung wählen'}
        >
          Neuer Kurs
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="save" onClick={onSave} disabled={!canSave} primary title="Speichern (Ctrl+S)">
          {save.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarButton
          icon="trash"
          danger
          onClick={onDelete}
          disabled={!canDelete}
          title={isStoredBase ? 'Die Hauswährung kann nicht gelöscht werden. Zuerst eine andere Währung zur Hauswährung machen.' : undefined}
        >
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
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => setSelection({ kind: 'root' })}>Schliessen</BannerAction>}>
          <p className="font-medium">Der gewählte Datensatz ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      <Split>
        <SidePane as="nav" scroll aria-label="Währungen" className="w-72 py-2">
          <TreeItem label="Währungen" level={0} selected={selected.kind === 'root'} onClick={() => select({ kind: 'root' })} bold />
          {isLoading && <ListMessage loading>Lädt …</ListMessage>}
          {currencies.map((currency) => (
            <div key={currency.id}>
              <TreeItem
                level={1}
                label={currency.name || '(ohne Bezeichnung)'}
                hint={currency.isoCode}
                selected={selected.kind === 'currency' && selected.currency.id === currency.id}
                onClick={() => select({ kind: 'currency', id: currency.id })}
              />
              {currency.rates.map((rate) => (
                <TreeItem
                  key={rate.id}
                  level={2}
                  label={`${formatDate(rate.validFrom)} – ${formatDate(rate.validTo)}`}
                  hint={formatRate(rate.rate)}
                  selected={selected.kind === 'rate' && selected.rate.id === rate.id}
                  onClick={() => select({ kind: 'rate', currencyId: currency.id, id: rate.id })}
                />
              ))}
            </div>
          ))}
        </SidePane>

        <MainPane as="section">
          <Panel
            as="form"
            onSubmit={(event) => {
              event.preventDefault()
              onSave()
            }}
          >
            <PaneTitle>{title}</PaneTitle>
            <FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit} className="max-w-3xl grid-cols-[auto_1fr_auto_6rem_auto_6rem] items-center">
              <Label htmlFor="cur-name">Text</Label>
              <Field error={fieldError(isRate ? 'Label' : 'Name')}>
                <TextInput id="cur-name" maxLength={100} value={draft.name} onChange={(event) => set('name', event.target.value)} />
              </Field>
              <Label htmlFor="cur-iso">ISO</Label>
              <Field error={fieldError('IsoCode')}>
                <TextInput
                  id="cur-iso"
                  className="uppercase"
                  maxLength={3}
                  disabled={isRate}
                  value={draft.isoCode}
                  onChange={(event) => set('isoCode', event.target.value.toUpperCase())}
                />
              </Field>
              <Label htmlFor="cur-symbol">Symbol</Label>
              <Field error={fieldError('Symbol')}>
                <TextInput id="cur-symbol" maxLength={10} disabled={isRate} value={draft.symbol} onChange={(event) => set('symbol', event.target.value)} />
              </Field>

              <Label htmlFor="cur-rate">Kurs</Label>
              <Field error={fieldError('Rate')}>
                <NumberInput
                  id="cur-rate"
                  className="max-w-32"
                  inputMode="decimal"
                  value={draft.rate}
                  onChange={(event) => set('rate', event.target.value)}
                  onBlur={() => Number.isFinite(parseRate(draft.rate)) && set('rate', parseRate(draft.rate).toFixed(4))}
                />
              </Field>
              <Label htmlFor="cur-from">gültig von</Label>
              <Field error={fieldError('ValidFrom')} wide>
                <div className="flex items-center gap-2">
                  <TextInput id="cur-from" type="date" value={draft.validFrom} onChange={(event) => set('validFrom', event.target.value)} />
                  <Label htmlFor="cur-to">bis</Label>
                  <TextInput id="cur-to" type="date" value={draft.validTo} onChange={(event) => set('validTo', event.target.value)} />
                </div>
                {fieldError('ValidTo') && <FieldError>{fieldError('ValidTo')}</FieldError>}
              </Field>

              <span />
              <div className="col-span-5">
                <Checkbox disabled={isRate || isStoredBase} checked={draft.isBaseCurrency} onChange={(checked) => set('isBaseCurrency', checked)}>
                  Basis Währung
                </Checkbox>
                {isStoredBase && <FieldHint>Es gibt immer genau eine Hauswährung. Zum Wechseln eine andere Währung zur Hauswährung machen.</FieldHint>}
                {replacedBase && (
                  <FieldHint tone="warning">
                    Beim Speichern wird diese Währung zur Hauswährung; «{replacedBase.name || replacedBase.isoCode}» verliert das Kennzeichen.
                  </FieldHint>
                )}
                {fieldError('IsBaseCurrency') && <FieldError>{fieldError('IsBaseCurrency')}</FieldError>}
              </div>
            </FormGrid>
          </Panel>

          <ScrollArea>
            <Table singleLine>
              <TableHead>
                <tr>
                  <Th>Text</Th>
                  <Th className="w-16">ISO</Th>
                  <Th className="w-20">Symbol</Th>
                  <Th className="w-28" numeric>Kurs</Th>
                  <Th className="w-28">Datum (Von)</Th>
                  <Th className="w-28">Datum (Bis)</Th>
                  <Th className="w-32">Basis Währung</Th>
                </tr>
              </TableHead>
              <tbody>
                {selectedCurrency
                  ? selectedCurrency.rates.map((rate) => (
                      <Tr
                        key={rate.id}
                        focusable
                        selected={selected.kind === 'rate' && selected.rate.id === rate.id}
                        onClick={() => select({ kind: 'rate', currencyId: selectedCurrency.id, id: rate.id })}
                      >
                        <Td>{rate.label}</Td>
                        <Td />
                        <Td />
                        <Td numeric>{formatRate(rate.rate)}</Td>
                        <Td>{formatDate(rate.validFrom)}</Td>
                        <Td>{formatDate(rate.validTo)}</Td>
                        <Td />
                      </Tr>
                    ))
                  : currencies.map((currency) => (
                      <Tr key={currency.id} focusable selected={false} onClick={() => select({ kind: 'currency', id: currency.id })}>
                        <Td>{currency.name}</Td>
                        <Td>{currency.isoCode}</Td>
                        <Td>{currency.symbol}</Td>
                        <Td numeric>{formatRate(currency.rate)}</Td>
                        <Td>{formatDate(currency.validFrom)}</Td>
                        <Td>{formatDate(currency.validTo)}</Td>
                        <Td>{currency.isBaseCurrency ? 'Ja' : 'Nein'}</Td>
                      </Tr>
                    ))}
              </tbody>
            </Table>
            {selectedCurrency && selectedCurrency.rates.length === 0 && (
              <ListMessage>Diese Währung hat keine Kursperiode. Ohne gültige Periode gilt der Kurs 0.</ListMessage>
            )}
            {!selectedCurrency && !isLoading && currencies.length === 0 && <ListMessage>Noch keine Währung erfasst.</ListMessage>}
          </ScrollArea>
        </MainPane>
      </Split>
    </Screen>
  )
}
