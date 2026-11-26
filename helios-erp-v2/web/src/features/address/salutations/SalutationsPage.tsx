import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  CellButton,
  Checkbox,
  Field,
  FieldHint,
  Fieldset,
  FormGrid,
  Label,
  ListMessage,
  Panel,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
  Table,
  TableHead,
  Td,
  TextInput,
  Th,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  ToolbarStatus,
  Tr,
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { useAuth } from '../../auth/authContext'
import {
  type Salutation,
  salutationApi,
  type SalutationInput,
  salutationOptionsQueryKey,
  salutationsQueryKey,
  type SalutationText,
  translationLanguages,
} from './salutationApi'

// Maske «Anrede» (Original: Context «AddressSalutation»).
// Oben das Formular der gewählten Anrede, darunter die Liste aller Anreden. Gespeichert wird
// ausdrücklich (Schaltfläche oder Ctrl+S), wie im Original.
//
// Das Original zeigte Anrede und Brief nur in der Arbeitssprache des Benutzers; die Texte der
// anderen Sprachen waren nur nach einem Sprachwechsel erreichbar. Weil Dokumente in mehreren
// Sprachen geschrieben werden und die Oberfläche vorerst nur deutsch ist, zeigt das Formular
// alle Sprachen untereinander.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'salutation'; id: string } | { kind: 'new' }

/**
 * Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. Fehlt der Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt nichts als gewählt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'salutation'; salutation: Salutation }

interface Draft {
  name: string
  letterForm: string
  isImpersonal: boolean
  nameFr: string
  letterFormFr: string
  nameIt: string
  letterFormIt: string
  nameEn: string
  letterFormEn: string
}

type TextKey = Exclude<keyof Draft, 'isImpersonal'>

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

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API (z. B. «Name»). */
type FieldErrors = Partial<Record<string, string>>

/** Zeilen des Formulars: je Sprache die Felder für Anrede und Brief. */
const languageRows: readonly { language: string; label: string; nameKey: TextKey; letterFormKey: TextKey }[] = [
  { language: 'de', label: 'Deutsch', nameKey: 'name', letterFormKey: 'letterForm' },
  { language: 'fr', label: 'Französisch', nameKey: 'nameFr', letterFormKey: 'letterFormFr' },
  { language: 'it', label: 'Italienisch', nameKey: 'nameIt', letterFormKey: 'letterFormIt' },
  { language: 'en', label: 'Englisch', nameKey: 'nameEn', letterFormKey: 'letterFormEn' },
]

const nameMaxLength = 50
const letterFormMaxLength = 200

const noSalutations: Salutation[] = []
const noFieldErrors: FieldErrors = {}

const emptyDraft = (): Draft => ({
  name: '',
  letterForm: '',
  isImpersonal: false,
  nameFr: '',
  letterFormFr: '',
  nameIt: '',
  letterFormIt: '',
  nameEn: '',
  letterFormEn: '',
})

function draftOf(salutation: Salutation): Draft {
  const textIn = (language: string): SalutationText | undefined => salutation.translations.find((entry) => entry.language === language)
  return {
    name: salutation.name,
    letterForm: salutation.letterForm,
    isImpersonal: salutation.isImpersonal,
    nameFr: textIn('fr')?.name ?? '',
    letterFormFr: textIn('fr')?.letterForm ?? '',
    nameIt: textIn('it')?.name ?? '',
    letterFormIt: textIn('it')?.letterForm ?? '',
    nameEn: textIn('en')?.name ?? '',
    letterFormEn: textIn('en')?.letterForm ?? '',
  }
}

/** Was an die API geht: Deutsch in den Feldern der Anrede, die übrigen Sprachen als Übersetzungen. */
function inputOf(draft: Draft): SalutationInput {
  const translations = translationLanguages.flatMap((language): SalutationText[] => {
    const row = languageRows.find((entry) => entry.language === language)
    if (!row) {
      return []
    }
    const name = draft[row.nameKey].trim()
    const letterForm = draft[row.letterFormKey].trim()
    // Eine Sprache ohne jeden Text ist keine Übersetzung.
    return name === '' && letterForm === '' ? [] : [{ language, name, letterForm }]
  })
  return { name: draft.name.trim(), letterForm: draft.letterForm.trim(), isImpersonal: draft.isImpersonal, translations }
}

function resolve(selection: Selection, salutations: readonly Salutation[]): Selected {
  if (selection.kind !== 'salutation') {
    return selection
  }
  const salutation = salutations.find((entry) => entry.id === selection.id)
  return salutation ? { kind: 'salutation', salutation } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'salutation' ? `salutation:${selected.salutation.id}` : selected.kind)

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'salutation' ? selected.salutation.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft = selected.kind === 'salutation' ? draftOf(selected.salutation) : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const hasChanges = (editing: Editing): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt: Die deutsche Anrede ist Pflicht.
 * Die Längen begrenzen die Eingabefelder selbst; alle Regeln prüft die API noch einmal.
 */
function checkDraft(draft: Draft): FieldErrors {
  const errors: FieldErrors = {}
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte eine Anrede eingeben.'
  }
  return errors
}

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Partial<Record<string, string>> = { Name: 'sal-name-de', LetterForm: 'sal-letter-de' }

/** Feldname der API zu einem Feld des Formulars, soweit es dazu eine Meldung am Feld gibt. */
const apiPropertyOf: Partial<Record<keyof Draft, string>> = { name: 'Name', letterForm: 'LetterForm' }

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Id der Anrede; `null` für eine neue. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: SalutationInput
}

interface RemoveJob {
  salutation: Salutation
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const discardQuestion = 'Die Änderungen sind noch nicht gespeichert. Verwerfen?'

const sortByName = (list: Salutation[]): Salutation[] => [...list].sort((a, b) => a.name.localeCompare(b.name, 'de-CH'))

export function SalutationsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar (das Original sperrte dann Neu und Speichern),
  // ohne Löschrecht ist «Löschen» gesperrt. Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('address.salutations.edit')
  const canRemove = hasPermission('address.salutations.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: salutationsQueryKey,
    queryFn: salutationApi.list,
  })
  const salutations = data ?? noSalutations

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, salutations), [selection, salutations])
  const selectedSalutation = selected.kind === 'salutation' ? selected.salutation : null
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'salutation' && selected.kind === 'none'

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

  const isNew = selected.kind === 'new'
  const isEditing = selected.kind !== 'none'
  const isDirty = isEditing && (isNew || hasChanges(editing))
  /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = editing.version !== loadedVersion

  /** Verwirft die Eingaben: Das Formular zeigt wieder, womit es gefüllt wurde. */
  const discardChanges = useCallback(() => setEditing((current) => ({ ...current, draft: current.original })), [])

  const select = useCallback(
    (next: Selection) => {
      if (isDirty && !window.confirm(discardQuestion)) {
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

  /** Andere Masken zeigen die Anreden in Auswahllisten; deren Stand ist nach einer Änderung veraltet. */
  const invalidateOptions = () => void queryClient.invalidateQueries({ queryKey: salutationOptionsQueryKey })

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob): Promise<Salutation> =>
      id === null ? salutationApi.create(input) : salutationApi.update(id, version, input),
    onSuccess: (salutation) => {
      queryClient.setQueryData<Salutation[]>(salutationsQueryKey, (list = []) =>
        sortByName([...list.filter((entry) => entry.id !== salutation.id), salutation]),
      )
      invalidateOptions()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'salutation', id: salutation.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'salutation', salutation }))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ salutation, version }: RemoveJob): Promise<Salutation> => {
      await salutationApi.remove(salutation.id, version)
      return salutation
    },
    onSuccess: (salutation) => {
      queryClient.setQueryData<Salutation[]>(salutationsQueryKey, (list = []) => list.filter((entry) => entry.id !== salutation.id))
      invalidateOptions()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selectedSalutation !== null && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass eine Anrede gewählt oder neu ist.
    if (!canSave) {
      return
    }
    const errors = checkDraft(editing.draft)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API ablehnen muss; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
      return
    }
    startSave({
      id: selected.kind === 'salutation' ? selected.salutation.id : null,
      version: editing.version,
      input: inputOf(editing.draft),
    })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selectedSalutation && window.confirm(`Soll die Anrede «${selectedSalutation.name}» gelöscht werden?`)) {
      remove.mutate({ salutation: selectedSalutation, version: editing.version })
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
    setEditing((current) => ({ ...current, draft: { ...current.draft, [key]: value } }))
    // Die eigene Meldung zu diesem Feld gilt für die alte Eingabe.
    const property = apiPropertyOf[key]
    if (property !== undefined && fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }
  const fieldError = (property: string | undefined) => (property === undefined ? undefined : (fieldErrors[property] ?? error?.messageFor(property)))

  const title = isNew ? 'Neue Anrede' : (selectedSalutation?.name ?? 'Keine Anrede gewählt')
  // Die Anrede gibt es nicht mehr (404) oder sie wurde geändert (409): der Anwender holt sich den aktuellen Stand.
  const offerReload = error !== null && (error.isConflict || error.status === 404) && !outdated

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Anrede</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => select({ kind: 'new' })} disabled={busy || !canEdit}>
          Neu
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="save" onClick={onSave} disabled={!canSave} primary title="Speichern (Ctrl+S)">
          {save.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarButton icon="trash" danger onClick={onDelete} disabled={!canDelete}>
          {remove.isPending ? 'Löscht …' : 'Löschen'}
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
          {offerReload && (
            <BannerAction onClick={reload}>
              Aktuellen Stand laden (Eingaben verwerfen)
            </BannerAction>
          )}
        </Banner>
      )}

      {outdated && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Die Anrede wurde inzwischen geändert.</p>
          <p className="text-xs">Die eigenen Eingaben beruhen auf dem früheren Stand und sind nicht überschrieben worden.</p>
          <BannerAction onClick={reload} disabled={busy}>
            Aktuellen Stand laden (Eingaben verwerfen)
          </BannerAction>
        </Banner>
      )}

      {recordGone && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => setSelection({ kind: 'none' })}>Schliessen</BannerAction>}>
          <p className="font-medium">Die gewählte Anrede ist nicht mehr vorhanden; sie wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      <Panel
        as="form"
        onSubmit={(event) => {
          event.preventDefault()
          onSave()
        }}
      >
        <PaneTitle>{title}</PaneTitle>
        <Fieldset disabled={!isEditing || busy || !canEdit} className="max-w-3xl">
          <FormGrid className="grid-cols-[auto_12rem_1fr]">
            <span className="text-xs font-semibold uppercase tracking-wide text-ink-subtle">Sprache</span>
            <span className="text-xs font-semibold uppercase tracking-wide text-ink-subtle">Anrede</span>
            <span className="text-xs font-semibold uppercase tracking-wide text-ink-subtle">Brief</span>
            {languageRows.map((row) => (
              <LanguageRow
                key={row.language}
                language={row.language}
                label={row.label}
                name={draft[row.nameKey]}
                letterForm={draft[row.letterFormKey]}
                nameError={fieldError(apiPropertyOf[row.nameKey])}
                letterFormError={fieldError(apiPropertyOf[row.letterFormKey])}
                onNameChange={(value) => set(row.nameKey, value)}
                onLetterFormChange={(value) => set(row.letterFormKey, value)}
              />
            ))}
          </FormGrid>
          <Checkbox className="mt-3" checked={draft.isImpersonal} onChange={(checked) => set('isImpersonal', checked)}>
            Unpersönliche Anrede (z. B. «Firma»)
          </Checkbox>
          <FieldHint>
            Bei einer unpersönlichen Anrede steht die Briefanrede ohne Namen, und im Adressblock entfällt die Anrede. Fehlt ein Text in einer
            Sprache, gilt in Dokumenten dieser Sprache der deutsche Text.
          </FieldHint>
        </Fieldset>
      </Panel>

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th className="w-56">Anrede</Th>
              <Th>Brief</Th>
              <Th className="w-32">Unpersönlich</Th>
              <Th className="w-40">Übersetzungen</Th>
            </tr>
          </TableHead>
          <tbody>
            {salutations.map((salutation) => {
              const isSelected = selectedSalutation?.id === salutation.id
              return (
                <Tr key={salutation.id} selected={isSelected} onClick={() => select({ kind: 'salutation', id: salutation.id })} className="align-top">
                  <Td flush>
                    {/* Die Schaltfläche macht die Zeile mit der Tastatur wählbar; der Klick wirkt über die Zeile. */}
                    <CellButton selected={isSelected} className="font-medium">
                      {salutation.name || '(ohne Anrede)'}
                    </CellButton>
                  </Td>
                  <Td muted>{salutation.letterForm}</Td>
                  <Td muted>{salutation.isImpersonal ? 'Ja' : ''}</Td>
                  <Td muted>{salutation.translations.map((entry) => entry.language).join(', ')}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && !loadError && salutations.length === 0 && <ListMessage>Noch keine Anrede erfasst.</ListMessage>}
      </ScrollArea>
    </Screen>
  )
}

function LanguageRow(props: {
  language: string
  label: string
  name: string
  letterForm: string
  nameError: string | undefined
  letterFormError: string | undefined
  onNameChange: (value: string) => void
  onLetterFormChange: (value: string) => void
}) {
  const nameId = `sal-name-${props.language}`
  const letterFormId = `sal-letter-${props.language}`
  return (
    <>
      <Label>{props.label}</Label>
      <Field error={props.nameError}>
        <TextInput
          id={nameId}
          aria-label={`Anrede ${props.label}`}
          maxLength={nameMaxLength}
          autoComplete="off"
          lang={props.language}
          value={props.name}
          onChange={(event) => props.onNameChange(event.target.value)}
        />
      </Field>
      <Field error={props.letterFormError}>
        <TextInput
          id={letterFormId}
          aria-label={`Brief ${props.label}`}
          maxLength={letterFormMaxLength}
          autoComplete="off"
          lang={props.language}
          value={props.letterForm}
          onChange={(event) => props.onLetterFormChange(event.target.value)}
        />
      </Field>
    </>
  )
}
