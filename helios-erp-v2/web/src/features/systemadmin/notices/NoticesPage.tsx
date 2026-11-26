import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  CellButton,
  Checkbox,
  Field,
  FieldError,
  FieldHint,
  Fieldset,
  FormGrid,
  Label,
  ListMessage,
  MainPane,
  NumberInput,
  PaneTitle,
  Screen,
  ScreenTitle,
  SidePane,
  Split,
  Table,
  TableHead,
  Td,
  Textarea,
  TextInput,
  Th,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  ToolbarStatus,
  Tr,
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { formatDate, todayIso } from '../../../lib/format'
import { useAuth } from '../../auth/authContext'
import { currentNoticesQueryKey, type Notice, type NoticeInput, noticesApi, noticesQueryKey } from './noticesApi'

// Maske «Text Dashboard (interne Mitteilungen)» (Original: Context «TextDashboard»).
// Links die Liste der Mitteilungen (Datum, Titel, Sortierung), rechts das Formular der gewählten
// Mitteilung. Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S), wie im Original.
//
// Der Text ist reiner Text. Das Original erfasste ihn formatiert (RTF); hier gibt es bewusst
// keine Formatierung, weil die Mitteilung allen Benutzern gezeigt wird und nie als HTML in die
// Seite gelangen darf. Zeilenumbrüche bleiben erhalten.

type Selection = { kind: 'none' } | { kind: 'notice'; id: string } | { kind: 'new' }

/** Die Auswahl zusammen mit ihrem Datensatz. Fehlt er (inzwischen gelöscht), ist nichts gewählt. */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'notice'; notice: Notice }

interface Draft {
  issueDate: string
  title: string
  text: string
  sortOrder: string
  isActive: boolean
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

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API (z. B. «IssueDate»). */
type FieldErrors = Partial<Record<string, string>>

const noNotices: Notice[] = []
const noFieldErrors: FieldErrors = {}

const titleMaxLength = 200
const textMaxLength = 20000

// Vorgaben des Originals für eine neue Mitteilung: Datum heute, nicht aktiv.
const emptyDraft = (): Draft => ({ issueDate: todayIso(), title: '', text: '', sortOrder: '0', isActive: false })

const draftOfNotice = (notice: Notice): Draft => ({
  issueDate: notice.issueDate,
  title: notice.title,
  text: notice.text,
  sortOrder: String(notice.sortOrder),
  isActive: notice.isActive,
})

function resolve(selection: Selection, notices: readonly Notice[]): Selected {
  if (selection.kind !== 'notice') {
    return selection
  }
  const notice = notices.find((entry) => entry.id === selection.id)
  return notice ? { kind: 'notice', notice } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'notice' ? `notice:${selected.notice.id}` : selected.kind)

const versionOf = (selected: Selected): number => (selected.kind === 'notice' ? selected.notice.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft = selected.kind === 'notice' ? draftOfNotice(selected.notice) : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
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

const maxSortOrder = 2_147_483_647

/** Liest die Sortierung: eine ganze Zahl; leer gilt als 0. `NaN`, wenn es keine solche Zahl ist. */
function parseSortOrder(text: string): number {
  const trimmed = text.trim()
  if (trimmed === '') {
    return 0
  }
  if (!/^[+-]?\d{1,10}$/.test(trimmed)) {
    return Number.NaN
  }
  const value = Number(trimmed)
  return Math.abs(value) <= maxSortOrder ? value : Number.NaN
}

/**
 * Prüft, was die API gar nicht erst lesen könnte (Datum, Sortierung), und was sich ohne Aufruf
 * sagen lässt (Titel fehlt). Alle Regeln prüft die API noch einmal.
 */
function checkDraft(draft: Draft): { sortOrder: number; errors: FieldErrors } {
  const errors: FieldErrors = {}
  if (!isIsoDate(draft.issueDate)) {
    errors.IssueDate = 'Bitte ein gültiges Datum eingeben.'
  }
  if (draft.title.trim() === '') {
    errors.Title = 'Der Titel ist erforderlich.'
  }
  const sortOrder = parseSortOrder(draft.sortOrder)
  if (Number.isNaN(sortOrder)) {
    errors.SortOrder = 'Die Sortierung ist keine gültige ganze Zahl.'
  }
  return { sortOrder, errors }
}

/** Feldname der API zu einem Feld des Formulars, soweit die Maske dafür eigene Meldungen kennt. */
const checkedProperty: Partial<Record<keyof Draft, string>> = { issueDate: 'IssueDate', title: 'Title', sortOrder: 'SortOrder' }

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = { IssueDate: 'notice-date', Title: 'notice-title', SortOrder: 'notice-sort' }

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Zu ändernde Mitteilung; `null` beim Anlegen. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  input: NoticeInput
}

interface RemoveJob {
  id: string
  version: number
}

/** Reihenfolge der Liste wie bei der API: neuste zuerst, dann Sortierung, Titel, Id. */
const byListOrder = (a: Notice, b: Notice): number =>
  b.issueDate.localeCompare(a.issueDate) || a.sortOrder - b.sortOrder || a.title.localeCompare(b.title, 'de-CH') || a.id.localeCompare(b.id)

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

const discardQuestion = 'Die Änderungen sind noch nicht gespeichert. Verwerfen?'

export function NoticesPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar (das Original sperrte dann Neu und Speichern),
  // ohne Löschrecht ist «Löschen» gesperrt. Die API prüft dieselben Rechte noch einmal.
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('systemadmin.notices.edit')
  const canRemove = hasPermission('systemadmin.notices.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: noticesQueryKey,
    queryFn: noticesApi.list,
  })
  const notices = data ?? noNotices

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, notices), [selection, notices])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'notice' && selected.kind === 'none'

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

  const select = (next: Selection) => {
    if (next.kind === 'notice' && selected.kind === 'notice' && next.id === selected.notice.id) {
      return
    }
    if (isDirty && !window.confirm(discardQuestion)) {
      return
    }
    setError(null)
    setFieldErrors(noFieldErrors)
    discardChanges()
    setSelection(next)
    if (next.kind === 'new') {
      // Auch wenn bereits eine neue Mitteilung offen war: mit leerem Formular beginnen.
      setEditing(startEditing({ kind: 'new' }))
    }
  }

  /** Die Startseite zeigt die Mitteilungen ebenfalls: nach jeder Änderung liest sie neu. */
  const refreshStartPage = () => void queryClient.invalidateQueries({ queryKey: currentNoticesQueryKey })

  const save = useMutation({
    mutationFn: ({ id, version, input }: SaveJob): Promise<Notice> =>
      id === null ? noticesApi.create(input) : noticesApi.update(id, version, input),
    onSuccess: (notice) => {
      queryClient.setQueryData<Notice[]>(noticesQueryKey, (list = []) =>
        [...list.filter((entry) => entry.id !== notice.id), notice].sort(byListOrder),
      )
      refreshStartPage()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'notice', id: notice.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'notice', notice }))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await noticesApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<Notice[]>(noticesQueryKey, (list = []) => list.filter((entry) => entry.id !== id))
      refreshStartPage()
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const canDelete = selected.kind === 'notice' && !busy && canRemove

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass eine Mitteilung gewählt oder neu ist.
    if (!canSave) {
      return
    }
    const { sortOrder, errors } = checkDraft(editing.draft)
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    if (firstInvalid !== undefined) {
      // Nichts senden, was die API nicht lesen könnte; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf[firstInvalid] ?? '')?.focus()
      return
    }
    startSave({
      id: selected.kind === 'notice' ? selected.notice.id : null,
      version: editing.version,
      input: {
        issueDate: editing.draft.issueDate,
        title: editing.draft.title,
        text: editing.draft.text,
        sortOrder,
        isActive: editing.draft.isActive,
      },
    })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'notice') {
      return
    }
    if (window.confirm(`Soll die Mitteilung «${selected.notice.title}» gelöscht werden?`)) {
      // Gelöscht wird der Stand, den das Formular zeigt – nicht ein inzwischen geänderter.
      remove.mutate({ id: selected.notice.id, version: editing.version })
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
    const property = checkedProperty[key]
    if (property !== undefined && fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }
  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(property)

  const title = isNew ? 'Neue Mitteilung' : selected.kind === 'notice' ? selected.notice.title : 'Keine Mitteilung gewählt'
  const visibleFromToday = isIsoDate(draft.issueDate) && draft.issueDate <= todayIso()

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Text Dashboard (interne Mitteilungen)</ScreenTitle>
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
          {error !== null && (error.isConflict || error.status === 404) && !outdated && (
            <BannerAction onClick={reload}>
              Aktuellen Stand laden (Eingaben verwerfen)
            </BannerAction>
          )}
        </Banner>
      )}

      {outdated && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Die Mitteilung wurde inzwischen geändert.</p>
          <p className="text-xs">Die eigenen Eingaben beruhen auf dem früheren Stand und sind nicht überschrieben worden.</p>
          <BannerAction onClick={reload} disabled={busy}>
            Aktuellen Stand laden (Eingaben verwerfen)
          </BannerAction>
        </Banner>
      )}

      {recordGone && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => setSelection({ kind: 'none' })}>Schliessen</BannerAction>}>
          <p className="font-medium">Die gewählte Mitteilung ist nicht mehr vorhanden; sie wurde inzwischen gelöscht.</p>
        </Banner>
      )}

      <Split>
        <SidePane scroll className="w-[28rem]">
          <Table singleLine>
            <TableHead>
              <tr>
                <Th className="w-28">Datum</Th>
                <Th>Titel</Th>
                <Th className="w-24" numeric>Sortierung</Th>
                <Th className="w-16">Aktiv</Th>
              </tr>
            </TableHead>
            <tbody>
              {notices.map((notice) => {
                const isSelected = selected.kind === 'notice' && selected.notice.id === notice.id
                return (
                  <Tr key={notice.id} selected={isSelected} onClick={() => select({ kind: 'notice', id: notice.id })} className="align-top">
                    <Td className="whitespace-nowrap tabular-nums">{formatDate(notice.issueDate)}</Td>
                    <Td flush>
                      {/* Die Schaltfläche macht die Zeile mit der Tastatur wählbar; der Klick wirkt über die Zeile. */}
                      <CellButton selected={isSelected} className="font-medium">
                        {notice.title}
                      </CellButton>
                    </Td>
                    <Td numeric>{notice.sortOrder}</Td>
                    <Td muted>{notice.isActive ? 'Ja' : 'Nein'}</Td>
                  </Tr>
                )
              })}
            </tbody>
          </Table>
          {isLoading && <ListMessage loading>Lädt …</ListMessage>}
          {!isLoading && !loadError && notices.length === 0 && <ListMessage>Noch keine Mitteilung erfasst.</ListMessage>}
        </SidePane>

        <MainPane
          as="form"
          padded
          onSubmit={(event) => {
            event.preventDefault()
            onSave()
          }}
        >
          <PaneTitle className="break-words">{title}</PaneTitle>
          <Fieldset disabled={!isEditing || busy || !canEdit} className="flex min-h-0 max-w-4xl flex-1 flex-col gap-2">
            <FormGrid>
              <Label htmlFor="notice-date">Datum</Label>
              <Field error={fieldError('IssueDate')}>
                <TextInput
                  id="notice-date"
                  type="date"
                  className="max-w-40"
                  value={draft.issueDate}
                  onChange={(event) => set('issueDate', event.target.value)}
                />
              </Field>
              <Label htmlFor="notice-title">Titel</Label>
              <Field error={fieldError('Title')}>
                <TextInput
                  id="notice-title"
                  maxLength={titleMaxLength}
                  autoComplete="off"
                  value={draft.title}
                  onChange={(event) => set('title', event.target.value)}
                />
              </Field>
              <Label htmlFor="notice-sort">Sortierung</Label>
              <Field error={fieldError('SortOrder')}>
                <div className="flex items-center gap-6">
                  <NumberInput
                    id="notice-sort"
                    className="max-w-24"
                    inputMode="numeric"
                    autoComplete="off"
                    value={draft.sortOrder}
                    onChange={(event) => set('sortOrder', event.target.value)}
                  />
                  <Checkbox id="notice-active" checked={draft.isActive} onChange={(checked) => set('isActive', checked)}>
                    Aktiv
                  </Checkbox>
                </div>
              </Field>
            </FormGrid>
            <Label htmlFor="notice-text" stacked className="mt-1">
              Text
            </Label>
            <Textarea
              id="notice-text"
              className="min-h-40 flex-1 resize-none whitespace-pre-wrap"
              maxLength={textMaxLength}
              value={draft.text}
              onChange={(event) => set('text', event.target.value)}
            />
            {fieldError('Text') && <FieldError className="mt-0">{fieldError('Text')}</FieldError>}
          </Fieldset>
          {isEditing && (
            <FieldHint className="mt-2 max-w-4xl">
              {!draft.isActive
                ? 'Die Mitteilung ist nicht aktiv und erscheint nicht auf der Startseite.'
                : visibleFromToday
                  ? 'Die Mitteilung erscheint auf der Startseite aller Benutzer der Firma.'
                  : 'Die Mitteilung erscheint ab ihrem Datum auf der Startseite aller Benutzer der Firma.'}{' '}
              Der Text wird als reiner Text gezeigt; Zeilenumbrüche bleiben erhalten.
            </FieldHint>
          )}
        </MainPane>
      </Split>
    </Screen>
  )
}
