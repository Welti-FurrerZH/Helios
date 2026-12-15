import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { memo, type ReactNode, useCallback, useDeferredValue, useEffect, useMemo, useRef, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Bar,
  CellButton,
  Checkbox,
  Field,
  FieldHint,
  Fieldset,
  FormGrid,
  Label,
  ListMessage,
  NumberInput,
  Panel,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
  SearchInput,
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
import { type DevicePinStatus, devicePinApi, devicePinStatusQueryKey } from '../devices/devicesApi'
import { SetDevicePinDialog } from './SetDevicePinDialog'
import { SetPasswordDialog } from './SetPasswordDialog'
import { type User, type UserInput, usersApi } from './usersApi'

// Maske «Benutzer» (Original: Context «User»).
// Oben das Formular des gewählten Benutzers, darunter die Liste aller Benutzer der Firma mit
// Suche. Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S), wie im Original. Das
// Passwort wird nie angezeigt; «Passwort setzen» vergibt eines für die erste Anmeldung.
// «PIN setzen» und «PIN löschen» (nur Administrator) betreffen die Anmeldung an Handgeräten mit
// Personal-Nr. («Mitarb.-Nr.») und PIN; auch die PIN wird nie angezeigt.

/** Was der Benutzer gewählt hat – nur der Schlüssel; der Datensatz dazu steht in der geladenen Liste. */
type Selection = { kind: 'none' } | { kind: 'user'; id: string } | { kind: 'new' }

/**
 * Die Auswahl zusammen mit ihrem Datensatz aus der geladenen Liste. Fehlt der Datensatz
 * (inzwischen von jemand anderem gelöscht), gilt nichts als gewählt. Damit kann nirgends
 * auf einen Benutzer zugegriffen werden, den es nicht mehr gibt.
 */
type Selected = { kind: 'none' } | { kind: 'new' } | { kind: 'user'; user: User }

interface Draft {
  userName: string
  firstName: string
  lastName: string
  initials: string
  /** Mitarbeiter-Nummer als Text (nur Ziffern); leer = keine. */
  abacusNumber: string
  email: string
  phone: string
  fax: string
  website: string
  street: string
  postalCode: string
  city: string
  jobFunction: string
  managementLevel: string
  languageCode: string
  workLanguageCode: string
  isLocked: boolean
  isFieldStaff: boolean
  canTransferOrders: boolean
  isMiddleman: boolean
  canLockCustomers: boolean
  canEditInvoiceValueDate: boolean
}

/** Stand des Formulars: worauf er beruht und was der Benutzer daraus gemacht hat. */
interface Editing {
  /** Auswahl, zu der das Formular gehört (`keyOf`). */
  key: string
  /** Versionsmarke des Benutzers, aus dem das Formular gefüllt wurde; 0 ohne Datensatz. */
  version: number
  /** Inhalt beim Füllen; weicht `draft` davon ab, gibt es nicht gespeicherte Änderungen. */
  original: Draft
  draft: Draft
}

const queryKey = ['systemadmin', 'users'] as const

const defaultLanguage = 'de-CH'

/** Sprachen, die die API für einen Benutzer annimmt (Original: vier Sprachen in «xst_Language»). */
const languages: ReadonlyArray<{ code: string; label: string }> = [
  { code: 'de-CH', label: 'Deutsch' },
  { code: 'fr-CH', label: 'Französisch' },
  { code: 'it-CH', label: 'Italienisch' },
  { code: 'en-US', label: 'Englisch' },
]

const languageLabel = (code: string): string => languages.find((language) => language.code === code)?.label ?? code

const emptyDraft = (): Draft => ({
  userName: '',
  firstName: '',
  lastName: '',
  initials: '',
  abacusNumber: '',
  email: '',
  phone: '',
  fax: '',
  website: '',
  street: '',
  postalCode: '',
  city: '',
  jobFunction: '',
  managementLevel: '',
  languageCode: defaultLanguage,
  workLanguageCode: defaultLanguage,
  isLocked: false,
  isFieldStaff: false,
  canTransferOrders: false,
  isMiddleman: false,
  canLockCustomers: false,
  canEditInvoiceValueDate: false,
})

const draftOfUser = (user: User): Draft => ({
  userName: user.userName,
  firstName: user.firstName,
  lastName: user.lastName,
  initials: user.initials,
  abacusNumber: user.abacusNumber === null ? '' : String(user.abacusNumber),
  email: user.email,
  phone: user.phone,
  fax: user.fax,
  website: user.website,
  street: user.street,
  postalCode: user.postalCode,
  city: user.city,
  jobFunction: user.jobFunction,
  managementLevel: user.managementLevel,
  languageCode: user.languageCode,
  workLanguageCode: user.workLanguageCode,
  isLocked: user.isLocked,
  isFieldStaff: user.isFieldStaff,
  canTransferOrders: user.canTransferOrders,
  isMiddleman: user.isMiddleman,
  canLockCustomers: user.canLockCustomers,
  canEditInvoiceValueDate: user.canEditInvoiceValueDate,
})

const inputOfDraft = (draft: Draft): UserInput => ({
  ...draft,
  // Das Feld nimmt nur Ziffern an; leer bedeutet «keine Nummer».
  abacusNumber: draft.abacusNumber === '' ? null : Number(draft.abacusNumber),
})

const collator = new Intl.Collator('de-CH', { sensitivity: 'base' })

/** Reihenfolge der Liste wie bei der API: Nachname, Vorname, Benutzername. */
const byName = (a: User, b: User): number =>
  collator.compare(a.lastName, b.lastName) || collator.compare(a.firstName, b.firstName) || collator.compare(a.userName, b.userName)

const dateTimeFormat = new Intl.DateTimeFormat('de-CH', { dateStyle: 'medium', timeStyle: 'short' })

/** Zeitpunkt (ISO 8601) als «11. Nov. 2026, 08:15». */
const formatDateTime = (iso: string): string => {
  const date = new Date(iso)
  return Number.isNaN(date.getTime()) ? iso : dateTimeFormat.format(date)
}

const toApiError = (failure: unknown): ApiError =>
  failure instanceof ApiError ? failure : new ApiError(0, 'unknown', failure instanceof Error ? failure.message : String(failure), [])

const discardQuestion = 'Die Änderungen sind noch nicht gespeichert. Verwerfen?'

/** Feste leere Liste, damit sich die Referenz zwischen zwei Darstellungen nicht ändert, solange nichts geladen ist. */
const noUsers: User[] = []

function resolve(selection: Selection, users: readonly User[]): Selected {
  if (selection.kind !== 'user') {
    return selection
  }
  const user = users.find((entry) => entry.id === selection.id)
  return user ? { kind: 'user', user } : { kind: 'none' }
}

const keyOf = (selected: Selected): string => (selected.kind === 'user' ? `user:${selected.user.id}` : selected.kind)

/** Versionsmarke des gewählten Benutzers; 0, wo es (noch) keinen gibt. */
const versionOf = (selected: Selected): number => (selected.kind === 'user' ? selected.user.version : 0)

/** Füllt das Formular aus dem gewählten Eintrag. */
function startEditing(selected: Selected): Editing {
  const draft = selected.kind === 'user' ? draftOfUser(selected.user) : emptyDraft()
  return { key: keyOf(selected), version: versionOf(selected), original: draft, draft }
}

const hasChanges = (editing: Editing): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/** Auftrag zum Speichern: alles, was dazu nötig ist, steht fest, bevor der Aufruf beginnt. */
interface SaveJob {
  /** Der Benutzer, der geändert wird; `null` beim Anlegen. */
  user: User | null
  /** Versionsmarke, auf der die Eingaben beruhen – nicht die inzwischen geladene. */
  version: number
  draft: Draft
}

interface RemoveJob {
  user: User
  version: number
}

export function UsersPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar (das Original sperrte dann Neu, Speichern und
  // «Passwort»), ohne Löschrecht ist «Löschen» gesperrt. Die API prüft dieselben Rechte noch einmal.
  const { hasPermission, session } = useAuth()
  const canEdit = hasPermission('systemadmin.users.edit')
  const isAdministrator = session?.isAdministrator ?? false
  const canRemove = hasPermission('systemadmin.users.delete')
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey,
    queryFn: usersApi.list,
  })
  const users = data ?? noUsers

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [storedEditing, setEditing] = useState<Editing>(() => startEditing({ kind: 'none' }))
  const [error, setError] = useState<ApiError | null>(null)
  const [search, setSearch] = useState('')
  // Id des Benutzers, für den der Dialog «Passwort setzen» offen ist.
  const [passwordDialogFor, setPasswordDialogFor] = useState<string | null>(null)
  // Id des Benutzers, für den der Dialog «PIN setzen» offen ist.
  const [pinDialogFor, setPinDialogFor] = useState<string | null>(null)

  const selected = useMemo(() => resolve(selection, users), [selection, users])
  const selectedUser = selected.kind === 'user' ? selected.user : null
  const selectedId = selectedUser?.id ?? null
  // Der gewählte Benutzer steht nicht mehr in der Liste: Jemand anderes hat ihn gelöscht.
  const recordGone = data !== undefined && selection.kind === 'user' && selected.kind === 'none'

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
  /** Der Benutzer wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
  const outdated = editing.version !== loadedVersion
  // Ein Benutzer, der auch einer anderen Firma angehört, und ein Administrator (ausser für
  // Administratoren) sind hier nur lesbar; die API meldet das im Feld «editable».
  const formEditable = canEdit && (isNew || (selectedUser?.editable ?? false))

  /** Verwirft die Eingaben: Das Formular zeigt wieder, womit es gefüllt wurde. */
  const discardChanges = useCallback(() => setEditing((current) => ({ ...current, draft: current.original })), [])

  const select = (next: Selection) => {
    if (isDirty && !window.confirm(discardQuestion)) {
      return
    }
    setError(null)
    setPasswordDialogFor(null)
    setPinDialogFor(null)
    // Auch wenn derselbe Eintrag erneut gewählt wird, sind die Eingaben damit verworfen.
    discardChanges()
    setSelection(next)
  }
  // Die Liste erhält eine Funktion, die sich nie ändert, damit ihre Zeilen nicht bei jeder
  // Eingabe und jedem Wechsel der Auswahl neu gezeichnet werden; sie ruft die jeweils aktuelle Auswahl auf.
  const selectRef = useRef(select)
  useEffect(() => {
    selectRef.current = select
  })
  const selectUser = useCallback((id: string) => selectRef.current({ kind: 'user', id }), [])

  const putInCache = useCallback(
    (user: User) =>
      queryClient.setQueryData<User[]>(queryKey, (list = []) => [...list.filter((entry) => entry.id !== user.id), user].sort(byName)),
    [queryClient],
  )

  const save = useMutation({
    mutationFn: ({ user, version, draft: values }: SaveJob): Promise<User> => {
      const input = inputOfDraft(values)
      return user ? usersApi.update(user.id, version, input) : usersApi.create(input)
    },
    onSuccess: (user) => {
      putInCache(user)
      setError(null)
      setSelection({ kind: 'user', id: user.id })
      // Das Formular zeigt ab jetzt den gespeicherten Stand, wie ihn die API zurückgegeben hat.
      setEditing(startEditing({ kind: 'user', user }))
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async ({ user, version }: RemoveJob): Promise<string> => {
      await usersApi.remove(user.id, version)
      return user.id
    },
    onSuccess: (id) => {
      queryClient.setQueryData<User[]>(queryKey, (list = []) => list.filter((entry) => entry.id !== id))
      setError(null)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && formEditable
  const canDelete = selectedUser !== null && !busy && canRemove && selectedUser.editable && !selectedUser.isCurrentUser

  // «Passwort setzen» gibt es nur für Benutzer der eigenen Firma, nie für das eigene Konto (dafür
  // ist «Passwort ändern» da). Mit ungespeicherten Änderungen ist es gesperrt, weil das Setzen den
  // Benutzer ändert und die Maske ihn danach neu lädt.
  const passwordBlockedBy =
    selectedUser === null ? 'Zuerst einen Benutzer wählen'
    : !canEdit ? 'Dafür fehlt das Recht, Benutzer zu ändern'
    : selectedUser.isCurrentUser ? 'Das eigene Passwort wird über «Passwort ändern» im Benutzermenü geändert'
    : !selectedUser.isCompanyMember ? 'Der Benutzer ist noch keiner Firma zugeordnet (Maske «Firmenbenutzer»)'
    : !selectedUser.editable ? 'Dieser Benutzer kann von hier aus nicht geändert werden'
    : isDirty ? 'Zuerst die Änderungen speichern'
    : null
  const canSetPassword = passwordBlockedBy === null && !busy

  // Stand der PIN des gewählten Benutzers (nur Benutzer der eigenen Firma).
  const pinStatusQuery = useQuery({
    queryKey: devicePinStatusQueryKey(selectedId ?? ''),
    queryFn: () => devicePinApi.status(selectedId ?? ''),
    enabled: selectedUser !== null && selectedUser.isCompanyMember,
  })
  const pinStatus = selectedUser?.isCompanyMember ? pinStatusQuery.data : undefined
  const refreshPinStatus = useCallback(() => {
    if (selectedId) {
      void queryClient.invalidateQueries({ queryKey: devicePinStatusQueryKey(selectedId) })
    }
  }, [queryClient, selectedId])

  // «PIN setzen» und «PIN löschen» verlangen wie «Passwort setzen» einen Benutzer allein der eigenen
  // Firma, dazu das Kennzeichen «Administrator». Die eigene PIN wird am Handgerät geändert.
  const pinBlockedBy =
    selectedUser === null ? 'Zuerst einen Benutzer wählen'
    : !canEdit ? 'Dafür fehlt das Recht, Benutzer zu ändern'
    : !isAdministrator ? 'Nur ein Administrator setzt oder löscht eine PIN'
    : !selectedUser.isCompanyMember ? 'Der Benutzer ist noch keiner Firma zugeordnet (Maske «Firmenbenutzer»)'
    : selectedUser.belongsToOtherCompany ? 'Der Benutzer gehört auch einer anderen Firma an'
    : isDirty ? 'Zuerst die Änderungen speichern'
    : null
  const setPinBlockedBy =
    pinBlockedBy ??
    (selectedUser?.isCurrentUser ? 'Die eigene PIN wird am Handgerät über «PIN ändern» geändert'
    : selectedUser?.abacusNumber == null ? 'Zuerst eine Mitarb.-Nr. erfassen; am Handgerät meldet man sich damit an'
    : null)

  const clearPin = useMutation({
    mutationFn: (user: User) => devicePinApi.clear(user.id),
    onSuccess: () => {
      setError(null)
      refreshPinStatus()
    },
    onError: (failure) => setError(toApiError(failure)),
  })
  const canSetPin = setPinBlockedBy === null && !busy && !clearPin.isPending
  const canClearPin = pinBlockedBy === null && !busy && !clearPin.isPending && pinStatus?.hasPin === true

  const onClearPin = () => {
    if (
      selectedUser &&
      canClearPin &&
      window.confirm(`Soll die PIN von «${selectedUser.userName}» gelöscht werden? Er kann sich danach an keinem Handgerät mehr anmelden; laufende Sitzungen an Handgeräten enden.`)
    ) {
      clearPin.mutate(selectedUser)
    }
  }

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    // `canSave` schliesst ein, dass ein Benutzer gewählt ist oder ein neuer erfasst wird.
    if (canSave) {
      startSave({ user: selectedUser, version: editing.version, draft: editing.draft })
    }
  }, [canSave, selectedUser, editing, startSave])

  const onDelete = () => {
    if (selectedUser && canDelete && window.confirm(`Soll der Benutzer «${selectedUser.userName}» gelöscht werden? Seine Sitzungen werden beendet.`)) {
      remove.mutate({ user: selectedUser, version: editing.version })
    }
  }

  /**
   * Lädt den aktuellen Stand und verwirft die Eingaben. Die Eingaben werden zuerst verworfen; ein
   * Formular ohne Änderungen übernimmt den neu geladenen Stand von selbst (siehe oben). Nach dem
   * Laden muss darum nichts mehr gesetzt werden – und nichts kann dabei veraltet sein.
   */
  const reload = () => {
    setError(null)
    discardChanges()
    void refetch()
  }

  const onRefresh = () => {
    if (isDirty && !window.confirm(discardQuestion)) {
      return
    }
    reload()
  }

  // Nach «Passwort setzen» hat der Benutzer eine neue Versionsmarke und ein Passwort: neu lesen.
  const onPasswordChanged = useCallback(() => {
    if (selectedId) {
      usersApi.get(selectedId).then(putInCache, () => void refetch())
    }
  }, [selectedId, putInCache, refetch])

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

  // Suche über Name, Benutzername und E-Mail. Die Liste folgt der Eingabe mit niedriger
  // Priorität, damit das Tippen auch bei mehreren hundert Zeilen flüssig bleibt.
  const deferredSearch = useDeferredValue(search)
  const haystacks = useMemo(
    () => users.map((user) => `${user.firstName} ${user.lastName} ${user.userName} ${user.email}`.toLowerCase()),
    [users],
  )
  const visibleUsers = useMemo(() => {
    const terms = deferredSearch.toLowerCase().split(/\s+/).filter(Boolean)
    if (terms.length === 0) {
      return users
    }
    return users.filter((_, index) => {
      const haystack = haystacks[index] ?? ''
      return terms.every((term) => haystack.includes(term))
    })
  }, [users, haystacks, deferredSearch])

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) =>
    setEditing((current) => ({ ...current, draft: { ...current.draft, [key]: value } }))
  const fieldError = (property: string) => error?.messageFor(property)
  const userNameTaken = error?.code === 'helios.resource.already_exists' ? error.message : undefined
  // Bei einer gleichzeitigen Änderung oder einem inzwischen gelöschten Benutzer hilft nur der aktuelle Stand.
  // Ein bereits vergebener Benutzername ist auch ein Konflikt (409), aber keiner, den Neuladen löst.
  const offerReload = error !== null && !outdated && ((error.isConflict && userNameTaken === undefined) || error.status === 404)

  const title = isNew ? 'Neuer Benutzer' : selectedUser ? selectedUser.displayName : 'Kein Benutzer gewählt'
  const readOnlyReason =
    !isEditing || isNew || !selectedUser ? null
    : !canEdit ? null
    : selectedUser.belongsToOtherCompany ? 'Dieser Benutzer gehört auch einer anderen Firma an und kann hier nicht geändert oder gelöscht werden.'
    : !selectedUser.editable ? 'Dieser Benutzer ist Administrator. Nur ein Administrator kann ihn ändern oder löschen.'
    : null

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Benutzer</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => select({ kind: 'new' })} disabled={busy || !canEdit}>
          Neu
        </ToolbarButton>
        <ToolbarButton icon="save" onClick={onSave} disabled={!canSave} primary title="Speichern (Ctrl+S)">
          {save.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarButton icon="trash" danger onClick={onDelete} disabled={!canDelete} title={selectedUser?.isCurrentUser ? 'Der eigene Benutzer lässt sich nicht löschen' : undefined}>
          Löschen
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="key" onClick={() => setPasswordDialogFor(selectedId)} disabled={!canSetPassword} title={passwordBlockedBy ?? undefined}>
          Passwort setzen
        </ToolbarButton>
        <ToolbarButton icon="key" onClick={() => setPinDialogFor(selectedId)} disabled={!canSetPin} title={setPinBlockedBy ?? 'Start-PIN für die Anmeldung am Handgerät setzen'}>
          PIN setzen
        </ToolbarButton>
        <ToolbarButton
          icon="close"
          onClick={onClearPin}
          disabled={!canClearPin}
          title={pinBlockedBy ?? (pinStatus?.hasPin === true ? 'PIN löschen: keine Anmeldung am Handgerät mehr' : 'Der Benutzer hat keine PIN')}
        >
          PIN löschen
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
          <p className="font-medium">Der Benutzer wurde inzwischen geändert.</p>
          <p className="text-xs">Die eigenen Eingaben beruhen auf dem früheren Stand und sind nicht überschrieben worden.</p>
          <BannerAction onClick={reload} disabled={busy}>
            Aktuellen Stand laden (Eingaben verwerfen)
          </BannerAction>
        </Banner>
      )}

      {recordGone && (
        <Banner tone="warning" role="status" action={<BannerAction onClick={() => setSelection({ kind: 'none' })}>Schliessen</BannerAction>}>
          <p className="font-medium">Der gewählte Benutzer ist nicht mehr vorhanden; er wurde inzwischen gelöscht.</p>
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
        {readOnlyReason && <FieldHint className="mb-2">{readOnlyReason}</FieldHint>}
        <Fieldset disabled={!isEditing || busy || !formEditable}>
          <div className="grid max-w-7xl grid-cols-1 gap-x-8 gap-y-1.5 xl:grid-cols-3">
            <FormGrid className={columnClass}>
              <Label htmlFor="usr-username">Benutzername</Label>
              <Field error={fieldError('UserName') ?? userNameTaken}>
                <TextInput id="usr-username" maxLength={100} autoComplete="off" value={draft.userName} onChange={(event) => set('userName', event.target.value)} />
              </Field>
              <Label htmlFor="usr-abacus">Mitarb.-Nr. / Initiale</Label>
              <Field error={fieldError('AbacusNumber') ?? fieldError('Initials')}>
                <div className="flex gap-2">
                  <NumberInput
                    id="usr-abacus"
                    className="w-28 shrink-0"
                    inputMode="numeric"
                    maxLength={9}
                    value={draft.abacusNumber}
                    onChange={(event) => set('abacusNumber', event.target.value.replace(/\D/g, ''))}
                  />
                  <TextInput aria-label="Initiale" maxLength={50} value={draft.initials} onChange={(event) => set('initials', event.target.value)} />
                </div>
              </Field>
              <Label htmlFor="usr-firstname">Vorname</Label>
              <Field error={fieldError('FirstName')}>
                <TextInput id="usr-firstname" maxLength={100} value={draft.firstName} onChange={(event) => set('firstName', event.target.value)} />
              </Field>
              <Label htmlFor="usr-lastname">Nachname</Label>
              <Field error={fieldError('LastName')}>
                <TextInput id="usr-lastname" maxLength={100} value={draft.lastName} onChange={(event) => set('lastName', event.target.value)} />
              </Field>
              <Label htmlFor="usr-language">Sprache</Label>
              <Field error={fieldError('LanguageCode')}>
                <LanguageSelect id="usr-language" value={draft.languageCode} onChange={(value) => set('languageCode', value)} />
              </Field>
              <Label htmlFor="usr-worklanguage">Arbeits-Sprache</Label>
              <Field error={fieldError('WorkLanguageCode')}>
                <LanguageSelect id="usr-worklanguage" value={draft.workLanguageCode} onChange={(value) => set('workLanguageCode', value)} />
              </Field>
            </FormGrid>

            <FormGrid className={columnClass}>
              <Label htmlFor="usr-street">Strasse</Label>
              <Field error={fieldError('Street')}>
                <TextInput id="usr-street" maxLength={200} value={draft.street} onChange={(event) => set('street', event.target.value)} />
              </Field>
              <Label htmlFor="usr-postalcode">Plz. / Ort</Label>
              <Field error={fieldError('PostalCode') ?? fieldError('City')}>
                <div className="flex gap-2">
                  <TextInput id="usr-postalcode" className="w-24 shrink-0" maxLength={20} value={draft.postalCode} onChange={(event) => set('postalCode', event.target.value)} />
                  <TextInput aria-label="Ort" maxLength={100} value={draft.city} onChange={(event) => set('city', event.target.value)} />
                </div>
              </Field>
              <Label htmlFor="usr-level">Kaderstufe</Label>
              <Field error={fieldError('ManagementLevel')}>
                <TextInput id="usr-level" maxLength={200} value={draft.managementLevel} onChange={(event) => set('managementLevel', event.target.value)} />
              </Field>
              <Label htmlFor="usr-function">Funktion</Label>
              <Field error={fieldError('JobFunction')}>
                <TextInput id="usr-function" maxLength={200} value={draft.jobFunction} onChange={(event) => set('jobFunction', event.target.value)} />
              </Field>
            </FormGrid>

            <FormGrid className={columnClass}>
              <Label htmlFor="usr-phone">Telefon</Label>
              <Field error={fieldError('Phone')}>
                <TextInput id="usr-phone" type="tel" maxLength={50} value={draft.phone} onChange={(event) => set('phone', event.target.value)} />
              </Field>
              <Label htmlFor="usr-fax">Telefax</Label>
              <Field error={fieldError('Fax')}>
                <TextInput id="usr-fax" type="tel" maxLength={50} value={draft.fax} onChange={(event) => set('fax', event.target.value)} />
              </Field>
              <Label htmlFor="usr-email">E-Mail</Label>
              <Field error={fieldError('Email')}>
                <TextInput id="usr-email" maxLength={200} inputMode="email" autoComplete="off" value={draft.email} onChange={(event) => set('email', event.target.value)} />
              </Field>
              <Label htmlFor="usr-website">URL</Label>
              <Field error={fieldError('Website')}>
                <TextInput id="usr-website" maxLength={200} inputMode="url" value={draft.website} onChange={(event) => set('website', event.target.value)} />
              </Field>
            </FormGrid>
          </div>

          <div className="mt-3 flex flex-wrap gap-x-6 gap-y-1.5">
            <Checkbox checked={draft.isFieldStaff} onChange={(value) => set('isFieldStaff', value)}>
              Aussendienst
            </Checkbox>
            <Checkbox
              checked={draft.isLocked}
              onChange={(value) => set('isLocked', value)}
              // Wer sich selbst sperrt, kommt allein nicht mehr hinein; die API lehnt es ebenfalls ab.
              disabled={selectedUser?.isCurrentUser === true && !draft.isLocked}
              title={selectedUser?.isCurrentUser ? 'Der eigene Benutzer lässt sich nicht sperren' : undefined}
            >
              Gesperrt
            </Checkbox>
            <Checkbox checked={draft.canTransferOrders} onChange={(value) => set('canTransferOrders', value)}>
              Auftragstransfer
            </Checkbox>
            <Checkbox checked={draft.isMiddleman} onChange={(value) => set('isMiddleman', value)}>
              Vermittler
            </Checkbox>
            <Checkbox checked={draft.canLockCustomers} onChange={(value) => set('canLockCustomers', value)}>
              Kann Kunde sperren
            </Checkbox>
            <Checkbox checked={draft.canEditInvoiceValueDate} onChange={(value) => set('canEditInvoiceValueDate', value)}>
              Valutadatum (Rechnung) mutierbar
            </Checkbox>
          </div>
        </Fieldset>

        {selectedUser && <SignInStatus user={selectedUser} pin={pinStatus} />}
        {isNew && (
          <FieldHint className="mt-2">
            Ein neuer Benutzer hat noch kein Passwort und ist noch keiner Firma zugeordnet. Anmelden kann er sich, sobald er in der Maske
            «Firmenbenutzer» zugeordnet ist und hier ein Passwort erhalten hat.
          </FieldHint>
        )}
      </Panel>

      <Bar>
        <Label htmlFor="usr-search">Suche</Label>
        <SearchInput
          id="usr-search"
          type="search"
          className="max-w-xs"
          placeholder="Name, Benutzername oder E-Mail"
          value={search}
          onChange={(event) => setSearch(event.target.value)}
        />
        <span className="text-xs text-ink-subtle" aria-live="polite">
          {isLoading ? 'Lädt …' : visibleUsers.length === users.length ? `${users.length} Benutzer` : `${visibleUsers.length} von ${users.length} Benutzern`}
        </span>
      </Bar>

      <ScrollArea>
        <UserTable users={visibleUsers} selectedId={selectedId} onSelect={selectUser} />
        {!isLoading && users.length === 0 && !loadError && <ListMessage>Noch kein Benutzer erfasst.</ListMessage>}
        {users.length > 0 && visibleUsers.length === 0 && <ListMessage>Kein Benutzer entspricht der Suche.</ListMessage>}
      </ScrollArea>

      {selectedUser && passwordDialogFor === selectedUser.id && (
        <SetPasswordDialog user={selectedUser} onChanged={onPasswordChanged} onClose={() => setPasswordDialogFor(null)} />
      )}
      {selectedUser && pinDialogFor === selectedUser.id && (
        <SetDevicePinDialog user={selectedUser} onChanged={refreshPinStatus} onClose={() => setPinDialogFor(null)} />
      )}
    </Screen>
  )
}

const columnClass = 'grid-cols-[9rem_1fr] content-start items-center gap-x-3 gap-y-1.5'

/** Stand der PIN für die Anzeige; nie die PIN selbst. */
function pinText(pin: DevicePinStatus): ReactNode {
  if (!pin.hasPin) {
    return 'keine – keine Anmeldung am Handgerät'
  }
  if (pin.isStartPinExpired) {
    return <span className="text-warning-text">Start-PIN abgelaufen – neue PIN setzen</span>
  }
  return pin.mustChange ? 'Start-PIN gesetzt, muss am Handgerät ersetzt werden' : 'gesetzt'
}

/** Was die Maske über Anmeldung und Zuordnung des Benutzers weiss. Nur Anzeige. */
function SignInStatus({ user, pin }: { user: User; pin?: DevicePinStatus | undefined }) {
  const password = !user.hasPassword
    ? 'Kein Passwort gesetzt – Anmeldung nicht möglich'
    : user.mustChangePassword
      ? 'Passwort gesetzt, muss bei der nächsten Anmeldung ersetzt werden'
      : 'Passwort gesetzt'
  return (
    <dl className="mt-3 flex flex-wrap gap-x-6 gap-y-1 text-xs text-ink-muted">
      <StatusItem label="Passwort">{password}</StatusItem>
      {pin && <StatusItem label="PIN Handgerät">{pinText(pin)}</StatusItem>}
      <StatusItem label="Letzte Anmeldung">{user.lastSignInAt ? formatDateTime(user.lastSignInAt) : 'noch nie'}</StatusItem>
      {user.isLockedOut && (
        <StatusItem label="Fehlversuche">
          <span className="text-warning-text">Anmeldung gesperrt{user.lockoutEnd ? ` bis ${formatDateTime(user.lockoutEnd)}` : ''}</span>
        </StatusItem>
      )}
      <StatusItem label="Firma">
        {!user.isCompanyMember ? (
          <span className="text-warning-text">noch keiner Firma zugeordnet (Maske «Firmenbenutzer»)</span>
        ) : user.isAdministrator ? (
          'zugeordnet, Administrator'
        ) : (
          'zugeordnet'
        )}
      </StatusItem>
    </dl>
  )
}

function StatusItem(props: { label: string; children: ReactNode }) {
  return (
    <div className="flex gap-1">
      <dt className="font-medium text-ink-muted">{props.label}:</dt>
      <dd>{props.children}</dd>
    </div>
  )
}

// Die Liste hat mehrere hundert Zeilen. Tabelle und Zeilen sind deshalb «memo»-Komponenten:
// Tippen im Formular zeichnet die Liste nicht neu, und ein Wechsel der Auswahl nur die
// beiden betroffenen Zeilen.
const UserTable = memo(function UserTable(props: { users: User[]; selectedId: string | null; onSelect: (id: string) => void }) {
  return (
    <Table singleLine>
      <TableHead>
        <tr>
          <Th>Benutzername</Th>
          <Th>Vorname</Th>
          <Th>Nachname</Th>
          <Th>E-Mail</Th>
          <Th className="w-28">Sprache</Th>
          <Th className="w-30">Arbeits-Sprache</Th>
          <Th className="w-28">Aussendienst</Th>
          <Th className="w-20">Gesperrt</Th>
          <Th className="w-32">Auftragstransfer</Th>
          <Th className="w-24">Vermittler</Th>
          <Th className="w-36">Kann Kunde sperren</Th>
        </tr>
      </TableHead>
      <tbody>
        {props.users.map((user) => (
          <UserRow key={user.id} user={user} selected={user.id === props.selectedId} onSelect={props.onSelect} />
        ))}
      </tbody>
    </Table>
  )
})

const yes = (value: boolean): string => (value ? 'Ja' : '')

const UserRow = memo(function UserRow(props: { user: User; selected: boolean; onSelect: (id: string) => void }) {
  const { user, selected, onSelect } = props
  return (
    <Tr onClick={() => onSelect(user.id)} aria-current={selected ? 'true' : undefined} selected={selected} muted={user.isLocked}>
      <Td flush>
        {/* Schaltfläche für die Bedienung mit der Tastatur; der Klick wirkt über die Zeile. */}
        <CellButton className="font-medium">{user.userName}</CellButton>
      </Td>
      <Td>{user.firstName}</Td>
      <Td>{user.lastName}</Td>
      <Td>{user.email}</Td>
      <Td>{languageLabel(user.languageCode)}</Td>
      <Td>{languageLabel(user.workLanguageCode)}</Td>
      <Td>{yes(user.isFieldStaff)}</Td>
      <Td>{yes(user.isLocked)}</Td>
      <Td>{yes(user.canTransferOrders)}</Td>
      <Td>{yes(user.isMiddleman)}</Td>
      <Td>{yes(user.canLockCustomers)}</Td>
    </Tr>
  )
})

function LanguageSelect(props: { id: string; value: string; onChange: (value: string) => void }) {
  const known = languages.some((language) => language.code === props.value)
  return (
    <Select id={props.id} value={props.value} onChange={(event) => props.onChange(event.target.value)}>
      {languages.map((language) => (
        <option key={language.code} value={language.code}>
          {language.label}
        </option>
      ))}
      {/* Übernommene Benutzer können einen Sprachcode tragen, den die API nicht mehr annimmt. */}
      {!known && <option value={props.value}>{props.value} (nicht unterstützt)</option>}
    </Select>
  )
}
