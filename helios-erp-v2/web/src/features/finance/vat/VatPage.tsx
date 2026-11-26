import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import { Banner, BannerAction, Field, FieldHint, FormGrid, Label, ListMessage, MainPane, NumberInput, Panel, PaneTitle, Screen, ScreenTitle, ScrollArea,
  SidePane, Split, Table, TableHead, Td, TextInput, Th, Toolbar, ToolbarButton, ToolbarSeparator, ToolbarStatus, Tr, TreeItem } from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { formatDate, todayIso } from '../../../lib/format'
import { useAuth } from '../../auth/authContext'
import { type VatCode, type VatRate, vatApi } from './vatApi'

// Maske «MwSt.» (Original: Context «VAT»).
// Links der Baum MwSt.-Codes > Sätze, rechts das Formular des gewählten Eintrags,
// darunter die Liste der Einträge derselben Ebene. Gespeichert wird ausdrücklich
// (Schaltfläche oder Ctrl+S), wie im Original.

/** Was der Benutzer gewählt hat – nur Schlüssel; die Datensätze dazu stehen in der geladenen Liste. */
type Selection =
  | { kind: 'root' }
  | { kind: 'code'; id: string }
  | { kind: 'rate'; codeId: string; id: string }
  | { kind: 'new-code' }
  | { kind: 'new-rate'; codeId: string }

/**
 * Die Auswahl zusammen mit ihren Datensätzen aus der geladenen Liste. Fehlt ein Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt die Wurzel als gewählt. Damit kann nirgends
 * auf einen Datensatz zugegriffen werden, den es nicht mehr gibt.
 */
type Selected =
  | { kind: 'root' }
  | { kind: 'new-code' }
  | { kind: 'code'; code: VatCode }
  | { kind: 'new-rate'; code: VatCode }
  | { kind: 'rate'; code: VatCode; rate: VatRate }

interface Draft {
  /** Bezeichnung des Codes bzw. des Satzes (Feld «Text»). */
  name: string
  vatKey: string
  /** Steuersatz in Prozent; nur bei Sätzen. */
  percentage: string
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

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API (z. B. «Percentage»). */
type FieldErrors = Partial<Record<string, string>>

const queryKey = ['finance', 'vat'] as const

const noCodes: VatCode[] = []
const noFieldErrors: FieldErrors = {}

const percentFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Steuersatz mit zwei Nachkommastellen, z. B. «8.10». */
const formatPercent = (value: number): string => percentFormat.format(value)

const emptyDraft = (): Draft => ({
  name: '',
  vatKey: '',
  percentage: '0.00',
  // Vorgaben des Originals für neue Zeilen: «von» und «bis» = heute.
  validFrom: todayIso(),
  validTo: todayIso(),
})

const draftOfCode = (code: VatCode): Draft => ({
  name: code.name,
  vatKey: code.vatKey,
  // Satz und Gültigkeit gehören zu den Sätzen; beim Code bleiben die Felder leer und gesperrt.
  percentage: '',
  validFrom: '',
  validTo: '',
})

const draftOfRate = (rate: VatRate): Draft => ({
  name: rate.label,
  vatKey: rate.vatKey,
  percentage: rate.percentage.toFixed(2),
  validFrom: rate.validFrom,
  validTo: rate.validTo,
})

function resolve(selection: Selection, codes: readonly VatCode[]): Selected {
  switch (selection.kind) {
    case 'root':
    case 'new-code':
      return selection
    case 'code':
    case 'new-rate': {
      const id = selection.kind === 'code' ? selection.id : selection.codeId
      const code = codes.find((entry) => entry.id === id)
      return code ? { kind: selection.kind, code } : { kind: 'root' }
    }
    case 'rate': {
      const code = codes.find((entry) => entry.id === selection.codeId)
      const rate = code?.rates.find((entry) => entry.id === selection.id)
      return code && rate ? { kind: 'rate', code, rate } : { kind: 'root' }
    }
  }
}

const keyOf = (selected: Selected): string =>
  selected.kind === 'code' ? `code:${selected.code.id}`
  : selected.kind === 'rate' ? `rate:${selected.code.id}:${selected.rate.id}`
  : selected.kind === 'new-rate' ? `new-rate:${selected.code.id}`
  : selected.kind

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number =>
  selected.kind === 'code' ? selected.code.version
  : selected.kind === 'rate' ? selected.rate.version
  : 0

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft =
    selected.kind === 'code' ? draftOfCode(selected.code)
    : selected.kind === 'rate' ? draftOfRate(selected.rate)
    : selected.kind === 'new-rate' ? { ...emptyDraft(), name: selected.code.name, vatKey: selected.code.vatKey }
    : selected.kind === 'new-code' ? { ...emptyDraft(), percentage: '', validFrom: '', validTo: '' }
    : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const hasChanges = (editing: Editing): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/** Liest einen Steuersatz, wie er eingegeben wird («8.1» oder «8,1»); `NaN`, wenn es keine Zahl ist. */
const parsePercent = (text: string): number => {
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
 * Prüft, was die API gar nicht erst lesen könnte: Steuersatz und Daten eines Satzes müssen eine
 * Zahl bzw. Daten sein, bevor sie gesendet werden. Alle fachlichen Regeln prüft die API.
 * Ein Code hat weder Satz noch Daten; dort gibt es nichts zu prüfen.
 */
function checkDraft(draft: Draft, isRate: boolean): { percentage: number; errors: FieldErrors } {
  const errors: FieldErrors = {}
  if (!isRate) {
    return { percentage: 0, errors }
  }
  const percentage = parsePercent(draft.percentage)
  if (draft.percentage.trim() === '') {
    errors.Percentage = 'Bitte einen Steuersatz eingeben.'
  } else if (!Number.isFinite(percentage)) {
    errors.Percentage = 'Der Steuersatz ist keine gültige Zahl.'
  }
  if (!isIsoDate(draft.validFrom)) {
    errors.ValidFrom = 'Bitte ein gültiges Datum (Von) eingeben.'
  }
  if (!isIsoDate(draft.validTo)) {
    errors.ValidTo = 'Bitte ein gültiges Datum (Bis) eingeben.'
  }
  return { percentage, errors }
}

/** Feldname der API zu einem Feld des Formulars, soweit die Maske dafür eigene Meldungen kennt. */
const checkedProperty: Partial<Record<keyof Draft, string>> = { percentage: 'Percentage', validFrom: 'ValidFrom', validTo: 'ValidTo' }

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = { Percentage: 'vat-percentage', ValidFrom: 'vat-from', ValidTo: 'vat-to' }

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  selected: Exclude<Selected, { kind: 'root' }>
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  draft: Draft
  percentage: number
}

interface RemoveJob {
  selected: Extract<Selected, { kind: 'code' | 'rate' }>
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const sortCodes = (list: VatCode[]): VatCode[] =>
  [...list].sort((a, b) => a.name.localeCompare(b.name, 'de-CH') || a.vatKey.localeCompare(b.vatKey) || a.id.localeCompare(b.id))

export function VatPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar (das Original sperrte dann Neu und Speichern),
  // ohne Löschrecht ist «Löschen» gesperrt. Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('finance.vat.edit')
  const canRemove = hasPermission('finance.vat.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey,
    queryFn: vatApi.list,
  })
  const codes = data ?? noCodes

  const [selection, setSelection] = useState<Selection>({ kind: 'root' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'root' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, codes), [selection, codes])
  const selectedCode = selected.kind === 'code' || selected.kind === 'rate' || selected.kind === 'new-rate' ? selected.code : null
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
  const isNew = selected.kind === 'new-code' || selected.kind === 'new-rate'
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

  const putInCache = (code: VatCode) =>
    queryClient.setQueryData<VatCode[]>(queryKey, (list = []) => sortCodes([...list.filter((entry) => entry.id !== code.id), code]))

  const save = useMutation({
    mutationFn: async ({ selected: target, version, draft: values, percentage }: SaveJob): Promise<{ code: VatCode; next: Selection }> => {
      const codeInput = { name: values.name, vatKey: values.vatKey }
      const rateInput = { label: values.name, vatKey: values.vatKey, percentage, validFrom: values.validFrom, validTo: values.validTo }
      switch (target.kind) {
        case 'new-code': {
          const code = await vatApi.create(codeInput)
          return { code, next: { kind: 'code', id: code.id } }
        }
        case 'code': {
          const code = await vatApi.update(target.code.id, version, codeInput)
          return { code, next: { kind: 'code', id: code.id } }
        }
        case 'new-rate': {
          const before = new Set(target.code.rates.map((entry) => entry.id))
          const code = await vatApi.addRate(target.code.id, rateInput)
          const added = code.rates.find((entry) => !before.has(entry.id))
          return { code, next: added ? { kind: 'rate', codeId: code.id, id: added.id } : { kind: 'code', id: code.id } }
        }
        case 'rate': {
          const code = await vatApi.updateRate(target.code.id, target.rate.id, version, rateInput)
          return { code, next: { kind: 'rate', codeId: code.id, id: target.rate.id } }
        }
      }
    },
    onSuccess: ({ code, next }) => {
      putInCache(code)
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection(next)
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing(resolve(next, [code])))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ selected: target, version }: RemoveJob): Promise<{ next: Selection; update: (list: VatCode[]) => VatCode[] }> => {
      if (target.kind === 'rate') {
        const code = await vatApi.removeRate(target.code.id, target.rate.id, version)
        return { next: { kind: 'code', id: code.id }, update: (list) => list.map((entry) => (entry.id === code.id ? code : entry)) }
      }
      await vatApi.remove(target.code.id, version)
      return { next: { kind: 'root' }, update: (list) => list.filter((entry) => entry.id !== target.code.id) }
    },
    onSuccess: ({ next, update }) => {
      queryClient.setQueryData<VatCode[]>(queryKey, (list = []) => update(list))
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection(next)
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = (selected.kind === 'code' || selected.kind === 'rate') && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Eintrag gewählt ist (nicht die Wurzel).
    if (!canSave) {
      return
    }
    const { percentage, errors } = checkDraft(editing.draft, selected.kind === 'rate' || selected.kind === 'new-rate')
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API nicht lesen könnte; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
      return
    }
    startSave({ selected, version: editing.version, draft: editing.draft, percentage })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'code' && selected.kind !== 'rate') {
      return
    }
    const what =
      selected.kind === 'rate'
        ? `der Satz ${formatPercent(selected.rate.percentage)} % (${formatDate(selected.rate.validFrom)} bis ${formatDate(selected.rate.validTo)})`
        : `der MwSt.-Code «${selected.code.name}» mit seinen Sätzen`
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
    selected.kind === 'new-code' ? 'Neuer MwSt.-Code'
    : selected.kind === 'new-rate' ? `Neuer Satz für ${selected.code.name}`
    : selected.kind === 'rate' ? `Satz ${selected.code.name}`
    : selected.kind === 'code' ? selected.code.name
    : 'Alle MwSt.-Codes'

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>MwSt.</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => select({ kind: 'new-code' })} disabled={busy || !canEdit} title="Neu: MwSt.">
          Neue MwSt.
        </ToolbarButton>
        <ToolbarButton
          icon="plus"
          onClick={() => selectedCode && select({ kind: 'new-rate', codeId: selectedCode.id })}
          disabled={busy || !selectedCode || !canEdit}
          title={selectedCode ? 'Neu: MwSt. Detail' : 'Zuerst einen MwSt.-Code wählen'}
        >
          Neuer Satz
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
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => setSelection({ kind: 'root' })}>Schliessen</BannerAction>}>
          <p className="font-medium">Der gewählte Datensatz ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      <Split>
        <SidePane as="nav" scroll aria-label="MwSt.-Codes" className="w-72 py-2">
          <TreeItem label="MwSt." level={0} selected={selected.kind === 'root'} onClick={() => select({ kind: 'root' })} bold />
          {isLoading && <ListMessage loading>Lädt …</ListMessage>}
          {codes.map((code) => (
            <div key={code.id}>
              <TreeItem
                level={1}
                label={code.name || '(ohne Bezeichnung)'}
                hint={code.currentPercentage === null ? 'kein Satz' : `${formatPercent(code.currentPercentage)} %`}
                selected={selected.kind === 'code' && selected.code.id === code.id}
                onClick={() => select({ kind: 'code', id: code.id })}
              />
              {code.rates.map((rate) => (
                <TreeItem
                  key={rate.id}
                  level={2}
                  label={`${formatDate(rate.validFrom)} – ${formatDate(rate.validTo)}`}
                  hint={`${formatPercent(rate.percentage)} %`}
                  selected={selected.kind === 'rate' && selected.rate.id === rate.id}
                  onClick={() => select({ kind: 'rate', codeId: code.id, id: rate.id })}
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
            <FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit} className="max-w-3xl grid-cols-[auto_1fr_auto_auto] items-center">
              <Label htmlFor="vat-name">Text</Label>
              <Field error={fieldError(isRate ? 'Label' : 'Name')}>
                <TextInput id="vat-name" maxLength={100} value={draft.name} onChange={(event) => set('name', event.target.value)} />
              </Field>
              <Label htmlFor="vat-from">Datum (Von)</Label>
              <Field error={fieldError('ValidFrom')}>
                <TextInput
                  id="vat-from"
                  type="date"
                  disabled={!isRate}
                  value={draft.validFrom}
                  onChange={(event) => set('validFrom', event.target.value)}
                />
              </Field>

              <Label htmlFor="vat-key">U-St.-Schlüssel</Label>
              <div className="flex items-start gap-3">
                <Field error={fieldError('VatKey')}>
                  <TextInput id="vat-key" className="max-w-40" maxLength={20} value={draft.vatKey} onChange={(event) => set('vatKey', event.target.value)} />
                </Field>
                <Label htmlFor="vat-percentage">Steuer (%)</Label>
                <Field error={fieldError('Percentage')}>
                  <NumberInput
                    id="vat-percentage"
                    className="max-w-24"
                    inputMode="decimal"
                    disabled={!isRate}
                    value={draft.percentage}
                    onChange={(event) => set('percentage', event.target.value)}
                    onBlur={() => Number.isFinite(parsePercent(draft.percentage)) && set('percentage', parsePercent(draft.percentage).toFixed(2))}
                  />
                </Field>
              </div>
              <Label htmlFor="vat-to">Datum (Bis)</Label>
              <Field error={fieldError('ValidTo')}>
                <TextInput
                  id="vat-to"
                  type="date"
                  disabled={!isRate}
                  value={draft.validTo}
                  onChange={(event) => set('validTo', event.target.value)}
                />
              </Field>
            </FormGrid>
            {isEditing && !isRate && (
              <FieldHint className="mt-2">Steuersatz und Gültigkeit werden auf den Sätzen des Codes erfasst («Neuer Satz»).</FieldHint>
            )}
          </Panel>

          <ScrollArea>
            <Table singleLine>
              <TableHead>
                <tr>
                  <Th>Text</Th>
                  <Th className="w-28">U-St.-Schlüssel</Th>
                  <Th className="w-24" numeric>Steuer</Th>
                  <Th className="w-28">Datum (Von)</Th>
                  <Th className="w-28">Datum (Bis)</Th>
                </tr>
              </TableHead>
              <tbody>
                {selectedCode
                  ? selectedCode.rates.map((rate) => (
                      <Tr
                        key={rate.id}
                        focusable
                        selected={selected.kind === 'rate' && selected.rate.id === rate.id}
                        onClick={() => select({ kind: 'rate', codeId: selectedCode.id, id: rate.id })}
                      >
                        <Td>{rate.label}</Td>
                        <Td>{rate.vatKey}</Td>
                        <Td numeric>{formatPercent(rate.percentage)}</Td>
                        <Td>{formatDate(rate.validFrom)}</Td>
                        <Td>{formatDate(rate.validTo)}</Td>
                      </Tr>
                    ))
                  : codes.map((code) => (
                      <Tr key={code.id} focusable selected={false} onClick={() => select({ kind: 'code', id: code.id })}>
                        <Td>{code.name}</Td>
                        <Td>{code.vatKey}</Td>
                        <Td numeric>{code.currentPercentage === null ? '–' : formatPercent(code.currentPercentage)}</Td>
                        <Td />
                        <Td />
                      </Tr>
                    ))}
              </tbody>
            </Table>
            {selectedCode && selectedCode.rates.length === 0 && (
              <ListMessage>Dieser MwSt.-Code hat keinen Satz. Ohne gültigen Satz kann er in Belegen nicht verwendet werden.</ListMessage>
            )}
            {!selectedCode && !isLoading && codes.length === 0 && <ListMessage>Noch kein MwSt.-Code erfasst.</ListMessage>}
          </ScrollArea>
        </MainPane>
      </Split>
    </Screen>
  )
}
