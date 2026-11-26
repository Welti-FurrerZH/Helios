import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  CellButton,
  Field,
  FieldHint,
  FormGrid,
  Label,
  ListMessage,
  NumberInput,
  Panel,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
  Select,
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
import { type DepartmentOption, departmentsApi } from '../departments/departmentsApi'
import {
  type ApprovalLimit,
  approvalLimitLimits,
  type ApprovalLimitUser,
  approvalLimitsApi,
  type ApprovalModule,
} from './approvalLimitsApi'

// Maske «Benutzerautorisierung» (Original: Context «UserAuditRole»).
// Oben das Formular der gewählten Freigabegrenze (Modul, Beschreibung, Benutzer, Betrag,
// Bereich), darunter die Liste aller Grenzen der Firma, wie im Original. Gespeichert wird
// ausdrücklich (Schaltfläche oder Ctrl+S).
//
// Anders als im Original: Schreiben darf nur ein Administrator mit dem Änderungsrecht der
// Maske, niemand ändert seine eigene Grenze, und Modul, Benutzer und Bereich stehen nach dem
// Anlegen fest. Die API prüft dasselbe noch einmal.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'new' } | { kind: 'limit'; id: string }

/**
 * Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. Fehlt der Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt nichts als gewählt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'limit'; limit: ApprovalLimit }

interface Draft {
  /** Nummer des Moduls als Text; leer, solange keines gewählt ist. */
  module: string
  userId: string
  /** Leer bedeutet «ohne Bereich». */
  departmentId: string
  /** Betrag, wie er eingegeben wurde. */
  amount: string
  description: string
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

/** Meldungen zu einzelnen Feldern, nach dem Feldnamen der API (z. B. «Amount»). */
type FieldErrors = Partial<Record<string, string>>

const queryKey = ['systemadmin', 'approvallimits'] as const
const usersKey = ['systemadmin', 'approvallimits', 'users'] as const
const modulesKey = ['systemadmin', 'approvallimits', 'modules'] as const
const departmentsKey = ['systemadmin', 'approvallimits', 'departments'] as const

const administratorPermission = 'system.administrator'

const noLimits: ApprovalLimit[] = []
const noUsers: ApprovalLimitUser[] = []
const noModules: ApprovalModule[] = []
const noDepartments: DepartmentOption[] = []
const noFieldErrors: FieldErrors = {}

const amountFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Betrag für das Eingabefeld: ohne Tausendertrennung, mit zwei Nachkommastellen. */
const amountText = (amount: number): string => amount.toFixed(approvalLimitLimits.amountDecimals)

const emptyDraft = (): Draft => ({ module: '', userId: '', departmentId: '', amount: '', description: '' })

const draftOf = (limit: ApprovalLimit): Draft => ({
  module: String(limit.module),
  userId: limit.userId,
  departmentId: limit.departmentId ?? '',
  amount: amountText(limit.amount),
  description: limit.description,
})

function resolve(selection: Selection, limits: readonly ApprovalLimit[]): Selected {
  if (selection.kind !== 'limit') {
    return selection
  }
  const limit = limits.find((entry) => entry.id === selection.id)
  return limit ? { kind: 'limit', limit } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'limit' ? `limit:${selected.limit.id}` : selected.kind)

/** Versionsmarke des gewählten Datensatzes; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'limit' ? selected.limit.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft = selected.kind === 'limit' ? draftOf(selected.limit) : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const hasChanges = (editing: Editing): boolean =>
  (Object.keys(editing.draft) as (keyof Draft)[]).some((key) => editing.draft[key] !== editing.original[key])

/**
 * Liest den eingegebenen Betrag: Ziffern mit Punkt oder Komma als Dezimalzeichen, Leerzeichen
 * und Apostrophe als Tausendertrennung. Liefert die Zahl oder die Meldung für das Feld.
 */
function parseAmount(text: string): { value: number } | { message: string } {
  const compact = text.replace(/[\s'’]/g, '').replace(',', '.')
  if (compact === '') {
    return { message: 'Bitte einen Betrag eingeben.' }
  }
  if (compact.startsWith('-')) {
    return { message: 'Der Betrag darf nicht negativ sein.' }
  }
  const match = /^(\d+)(?:\.(\d*))?$/.exec(compact)
  if (!match) {
    return { message: 'Der Betrag ist keine Zahl.' }
  }
  const integerDigits = (match[1] ?? '').replace(/^0+(?=\d)/, '')
  if ((match[2] ?? '').length > approvalLimitLimits.amountDecimals) {
    return { message: 'Der Betrag darf höchstens zwei Nachkommastellen haben.' }
  }
  if (integerDigits.length > approvalLimitLimits.amountIntegerDigits) {
    return { message: 'Der Betrag ist zu gross.' }
  }
  return { value: Number(compact) }
}

/**
 * Prüft vor dem Senden, was sich ohne die API entscheiden lässt. Die übrigen Regeln (eine
 * Grenze je Modul, Benutzer und Bereich; Benutzer und Bereich gibt es noch) prüft die API.
 */
function checkDraft(draft: Draft, isNew: boolean): FieldErrors {
  const errors: FieldErrors = {}
  if (isNew && draft.module === '') {
    errors.Module = 'Bitte ein Modul wählen.'
  }
  if (isNew && draft.userId === '') {
    errors.UserId = 'Bitte einen Benutzer wählen.'
  }
  const amount = parseAmount(draft.amount)
  if ('message' in amount) {
    errors.Amount = amount.message
  }
  return errors
}

/** Feldname der API zu einem Feld des Formulars. */
const propertyOf: Record<keyof Draft, string> = {
  module: 'Module',
  userId: 'UserId',
  departmentId: 'DepartmentId',
  amount: 'Amount',
  description: 'Description',
}

/** Eingabefeld, das nach einer gescheiterten Prüfung den Fokus erhält. */
const inputIdOf: Record<string, string> = {
  Module: 'approvallimit-module',
  UserId: 'approvallimit-user',
  DepartmentId: 'approvallimit-department',
  Amount: 'approvallimit-amount',
  Description: 'approvallimit-description',
}

const userLabel = (entry: { userName: string; displayName: string }): string =>
  entry.displayName && entry.displayName !== entry.userName ? `${entry.userName} – ${entry.displayName}` : entry.userName

/** Zustand des Benutzers einer Grenze als Zusatz zum Namen; `null`, wenn es nichts zu sagen gibt. */
const userStateOf = (limit: ApprovalLimit): string | null =>
  limit.userIsDeleted ? 'gelöscht' : !limit.userIsMember ? 'nicht mehr in der Firma' : limit.userIsLocked ? 'gesperrt' : null

const departmentLabel = (limit: ApprovalLimit): string =>
  limit.departmentId === null ? '(ohne Bereich)' : `${limit.departmentNumber ?? ''} ${limit.departmentName ?? ''}`.trim() || '(unbekannter Bereich)'

/** Reihenfolge der Liste wie in der API: Modul, Anmeldename, ohne Bereich zuerst, dann Nummer des Bereichs. */
const byOrder = (a: ApprovalLimit, b: ApprovalLimit): number =>
  a.module - b.module ||
  a.userName.localeCompare(b.userName, 'de-CH', { sensitivity: 'accent' }) ||
  Number(a.departmentId !== null) - Number(b.departmentId !== null) ||
  (a.departmentNumber ?? 0) - (b.departmentNumber ?? 0) ||
  a.id.localeCompare(b.id)

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Die Grenze, die geändert wird; `null` für eine neue. */
  id: string | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  draft: Draft
  amount: number
}

interface RemoveJob {
  id: string
  version: number
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

export function ApprovalLimitsPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Schreiben verlangt das Recht der Maske und das Kennzeichen «Administrator». Die API prüft
  // dasselbe noch einmal.
  const { hasPermission } = useAuth()
  const isAdministrator = hasPermission(administratorPermission)
  const mayEdit = hasPermission('systemadmin.approvallimits.edit')
  const mayRemove = hasPermission('systemadmin.approvallimits.delete')
  const canEdit = mayEdit && isAdministrator
  const canRemove = mayRemove && isAdministrator

  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({ queryKey, queryFn: approvalLimitsApi.list })
  const limits = data ?? noLimits
  const { data: users = noUsers, error: usersError, refetch: refetchUsers } = useQuery({ queryKey: usersKey, queryFn: approvalLimitsApi.users })
  const { data: modules = noModules, error: modulesError } = useQuery({ queryKey: modulesKey, queryFn: approvalLimitsApi.modules })
  const {
    data: departments = noDepartments,
    error: departmentsError,
    refetch: refetchDepartments,
  } = useQuery({ queryKey: departmentsKey, queryFn: () => departmentsApi.options() })

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(noFieldErrors)

  const selected = useMemo(() => resolve(selection, limits), [selection, limits])
  // Der gewählte Datensatz steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'limit' && selected.kind === 'none'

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
  /** Die gewählte Grenze gehört dem angemeldeten Benutzer: er kann sie weder ändern noch löschen. */
  const isOwn = selected.kind === 'limit' && selected.limit.isOwn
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

  const save = useMutation({
    mutationFn: ({ id, version, draft: values, amount }: SaveJob): Promise<ApprovalLimit> => {
      const description = values.description.trim()
      return id === null
        ? approvalLimitsApi.create({
            module: Number(values.module),
            userId: values.userId,
            departmentId: values.departmentId === '' ? null : values.departmentId,
            amount,
            description,
          })
        : approvalLimitsApi.update(id, version, { amount, description })
    },
    onSuccess: (limit) => {
      queryClient.setQueryData<ApprovalLimit[]>(queryKey, (list = []) => [...list.filter((entry) => entry.id !== limit.id), limit].sort(byOrder))
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'limit', id: limit.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'limit', limit }))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ id, version }: RemoveJob): Promise<string> => {
      await approvalLimitsApi.remove(id, version)
      return id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<ApprovalLimit[]>(queryKey, (list = []) => list.filter((entry) => entry.id !== id))
      setError(null)
      setFieldErrors(noFieldErrors)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit && !isOwn
  const canDelete = selected.kind === 'limit' && !busy && canRemove && !isOwn

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass eine Grenze gewählt oder neu ist.
    if (!canSave) {
      return
    }
    const errors = checkDraft(editing.draft, selected.kind === 'new')
    setFieldErrors(errors)
    const firstInvalid = Object.keys(errors)[0]
    const amount = parseAmount(editing.draft.amount)
    if (firstInvalid !== undefined || 'message' in amount) {
      // Nichts senden, was die API ablehnen müsste; die Meldung steht beim Feld.
      setError(null)
      document.getElementById(inputIdOf[firstInvalid ?? 'Amount'] ?? '')?.focus()
      return
    }
    startSave({
      id: selected.kind === 'limit' ? selected.limit.id : null,
      version: editing.version,
      draft: editing.draft,
      amount: amount.value,
    })
  }, [canSave, selected, editing, startSave])

  const onDelete = () => {
    if (selected.kind !== 'limit' || !canDelete) {
      return
    }
    const question = `Soll die Freigabegrenze von «${selected.limit.userName}» für «${departmentLabel(selected.limit)}» gelöscht werden? Der Benutzer darf danach dort nichts mehr freigeben.`
    if (window.confirm(question)) {
      remove.mutate({ id: selected.limit.id, version: editing.version })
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
    if (selection.kind === 'new') {
      // Eine neue, noch nicht gespeicherte Grenze besteht nur aus Eingaben.
      setSelection({ kind: 'none' })
    }
    void refetch()
    void refetchUsers()
    void refetchDepartments()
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

  // Das Original speichert beim Schliessen der Maske (Aktion «Closing»). Hier fragt der Rahmen
  // nach; beim Verlassen oder Schliessen der Seite übernimmt das die Rückfrage des Browsers.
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
    const property = propertyOf[key]
    if (fieldErrors[property] !== undefined) {
      setFieldErrors((current) => ({ ...current, [property]: undefined }))
    }
  }
  const fieldError = (property: string) => fieldErrors[property] ?? error?.messageFor(property)

  const moduleName = useCallback(
    (module: number): string => modules.find((entry) => entry.module === module)?.name ?? String(module),
    [modules],
  )

  const title =
    selected.kind === 'new' ? 'Neue Freigabegrenze'
    : selected.kind === 'limit' ? `${userLabel({ userName: selected.limit.userName, displayName: selected.limit.userDisplayName })} · ${departmentLabel(selected.limit)}`
    : 'Keine Freigabegrenze gewählt'

  const shownError = error ?? ((loadError ?? usersError ?? modulesError ?? departmentsError) as Error | null)
  const formLocked = !isEditing || busy || !canEdit || isOwn

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Benutzerautorisierung</ScreenTitle>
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
        {!canEdit && (
          <ToolbarStatus icon="lock">
            {mayEdit && !isAdministrator ? 'Nur Lesen – Freigabegrenzen ändert nur ein Administrator' : 'Nur Lesen'}
          </ToolbarStatus>
        )}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      {shownError && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{shownError.message}</p>
          {error && error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {error?.isConflict && !outdated && selected.kind === 'limit' && (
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

      <Panel
        as="form"
        onSubmit={(event) => {
          event.preventDefault()
          onSave()
        }}
      >
        <PaneTitle>{title}</PaneTitle>
        {isOwn && (
          <FieldHint tone="warning" role="status" className="mb-2">
            Das ist die eigene Freigabegrenze. Sie lässt sich nur von einem anderen Administrator ändern oder löschen.
          </FieldHint>
        )}
        <FormGrid as="fieldset" disabled={formLocked} className="max-w-3xl">
          <Label htmlFor="approvallimit-module" required={selected.kind !== 'limit'}>Modul</Label>
          <Field error={fieldError('Module')}>
            {selected.kind === 'limit' ? (
              <TextInput id="approvallimit-module" className="max-w-64" readOnly value={moduleName(selected.limit.module)} />
            ) : (
              <Select
                id="approvallimit-module"
                className="max-w-64"
                aria-required="true"
                aria-invalid={fieldError('Module') !== undefined}
                value={draft.module}
                onChange={(event) => set('module', event.target.value)}
              >
                <option value="">(bitte wählen)</option>
                {modules.map((entry) => (
                  <option key={entry.module} value={String(entry.module)}>
                    {entry.name}
                  </option>
                ))}
              </Select>
            )}
          </Field>

          <Label htmlFor="approvallimit-user" required={selected.kind !== 'limit'}>Benutzer</Label>
          <Field error={fieldError('UserId')}>
            {selected.kind === 'limit' ? (
              <TextInput
                id="approvallimit-user"
                readOnly
                value={`${userLabel({ userName: selected.limit.userName, displayName: selected.limit.userDisplayName })}${
                  userStateOf(selected.limit) === null ? '' : ` (${userStateOf(selected.limit)})`
                }`}
              />
            ) : (
              <Select
                id="approvallimit-user"
                aria-required="true"
                aria-invalid={fieldError('UserId') !== undefined}
                value={draft.userId}
                onChange={(event) => set('userId', event.target.value)}
              >
                <option value="">(bitte wählen)</option>
                {users.map((user) => (
                  // Die eigene Grenze legt niemand selbst an.
                  <option key={user.id} value={user.id} disabled={user.isOwn}>
                    {userLabel(user)}
                    {user.isOwn ? ' (Sie selbst)' : user.isLocked ? ' (gesperrt)' : ''}
                  </option>
                ))}
              </Select>
            )}
          </Field>

          <Label htmlFor="approvallimit-department">Bereich</Label>
          <Field error={fieldError('DepartmentId')}>
            {selected.kind === 'limit' ? (
              <TextInput
                id="approvallimit-department"
                readOnly
                value={`${departmentLabel(selected.limit)}${selected.limit.departmentIsDeleted ? ' (gelöscht)' : ''}`}
              />
            ) : (
              <Select
                id="approvallimit-department"
                aria-invalid={fieldError('DepartmentId') !== undefined}
                value={draft.departmentId}
                onChange={(event) => set('departmentId', event.target.value)}
              >
                <option value="">(ohne Bereich)</option>
                {departments.map((department) => (
                  <option key={department.id} value={department.id}>
                    {`${department.number} ${department.name}`}
                  </option>
                ))}
              </Select>
            )}
            <FieldHint>
              Die Grenze gilt nur für Belege genau dieses Bereichs. «Ohne Bereich» gilt nur für Belege, die keinen Bereich tragen.
            </FieldHint>
          </Field>

          <Label htmlFor="approvallimit-amount" required>Betrag</Label>
          <Field error={fieldError('Amount')}>
            <NumberInput
              id="approvallimit-amount"
              className="max-w-48"
              inputMode="decimal"
              maxLength={24}
              aria-required="true"
              aria-invalid={fieldError('Amount') !== undefined}
              value={draft.amount}
              onChange={(event) => set('amount', event.target.value)}
            />
            <FieldHint>
              In der Firmenwährung. Der Benutzer gibt Belege bis und mit diesem Betrag frei; ohne Grenze gibt er nichts frei.
            </FieldHint>
          </Field>

          <Label htmlFor="approvallimit-description">Beschreibung</Label>
          <Field error={fieldError('Description')}>
            <TextInput
              id="approvallimit-description"
              maxLength={approvalLimitLimits.description}
              value={draft.description}
              onChange={(event) => set('description', event.target.value)}
            />
          </Field>
        </FormGrid>
        {/* Enter in einem Feld speichert; die sichtbare Schaltfläche dazu steht in der Leiste oben. */}
        <button type="submit" hidden disabled={!canSave} />
      </Panel>

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th className="w-32">Modul</Th>
              <Th>Benutzer</Th>
              <Th>Bereich</Th>
              <Th className="w-40" numeric>Betrag</Th>
              <Th>Beschreibung</Th>
            </tr>
          </TableHead>
          <tbody>
            {limits.map((limit) => {
              const isSelected = selected.kind === 'limit' && selected.limit.id === limit.id
              const state = userStateOf(limit)
              return (
                <Tr key={limit.id} selected={isSelected}>
                  <Td>{moduleName(limit.module)}</Td>
                  <Td flush>
                    {/* Die Schaltfläche macht die Zeile auch mit der Tastatur wählbar. */}
                    <CellButton selected={isSelected} onClick={() => select({ kind: 'limit', id: limit.id })}>
                      {userLabel({ userName: limit.userName, displayName: limit.userDisplayName })}
                      {state !== null && <span className="ml-2 text-xs text-ink-subtle">({state})</span>}
                      {limit.isOwn && <span className="ml-2 text-xs text-ink-subtle">(Sie selbst)</span>}
                    </CellButton>
                  </Td>
                  <Td>
                    {departmentLabel(limit)}
                    {limit.departmentIsDeleted && <span className="ml-2 text-xs text-ink-subtle">(gelöscht)</span>}
                  </Td>
                  <Td numeric>{amountFormat.format(limit.amount)}</Td>
                  <Td>{limit.description}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && !loadError && limits.length === 0 && <ListMessage>Noch keine Freigabegrenze erfasst.</ListMessage>}
      </ScrollArea>
    </Screen>
  )
}
