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
  Panel,
  PaneTitle,
  Screen,
  ScreenTitle,
  ScrollArea,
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
import { useAuth } from '../../auth/authContext'
import { type Role, roleHasMembersRule, rolesApi, rolesQueryKey } from './rolesApi'

// Maske «Rolle» (Original: Context «Role»).
// Oben das Formular der gewählten Rolle (Name, Beschreibung), darunter die Liste aller Rollen
// der Firma. Gespeichert wird ausdrücklich (Schaltfläche oder Ctrl+S), wie im Original.
// Die Rechte einer Rolle werden nicht hier vergeben, sondern in der Maske «Zugriffsberechtigung».

type Selection = { kind: 'none' } | { kind: 'role'; id: string } | { kind: 'new' }

interface Draft {
  name: string
  description: string
}

const emptyDraft = (): Draft => ({ name: '', description: '' })

const draftOfRole = (role: Role): Draft => ({ name: role.name, description: role.description })

const toApiError = (failure: unknown): ApiError =>
  failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), [])

const discardQuestion = 'Die Änderungen sind noch nicht gespeichert. Verwerfen?'

export function RolesPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  // Ohne Änderungsrecht ist die Maske nur lesbar (das Original sperrte dann Neu und Speichern),
  // ohne Löschrecht ist «Löschen» gesperrt. Die API prüft dieselben Rechte noch einmal.
  const { hasPermission, session, refreshSession } = useAuth()
  const canEdit = hasPermission('systemadmin.roles.edit')
  const canRemove = hasPermission('systemadmin.roles.delete')
  const { data: roles = [], isLoading, isFetching, error: loadError, refetch } = useQuery({
    queryKey: rolesQueryKey,
    queryFn: rolesApi.list,
  })

  const [selection, setSelection] = useState<Selection>({ kind: 'none' })
  const [draft, setDraft] = useState<Draft>(emptyDraft)
  const [original, setOriginal] = useState<Draft>(emptyDraft)
  const [error, setError] = useState<ApiError | null>(null)
  const [notice, setNotice] = useState<string | null>(null)

  // Fehlt die gewählte Rolle nach dem Neuladen (von jemand anderem gelöscht), ist nichts gewählt.
  const selectedRole = useMemo(
    () => (selection.kind === 'role' ? (roles.find((role) => role.id === selection.id) ?? null) : null),
    [roles, selection],
  )

  // Formular füllen, sobald sich die Auswahl oder der geladene Stand ändert.
  const selectionKey = selection.kind === 'role' ? `role:${selection.id}` : selection.kind
  const loadedVersion = selectedRole?.version ?? 0
  useEffect(() => {
    const next = selectedRole ? draftOfRole(selectedRole) : emptyDraft()
    setDraft(next)
    setOriginal(next)
    // eslint-disable-next-line react-hooks/exhaustive-deps -- bewusst nur bei Auswahl- oder Versionswechsel
  }, [selectionKey, loadedVersion])

  const isNew = selection.kind === 'new'
  const isEditing = isNew || selectedRole !== null
  const isDirty = isEditing && (isNew || draft.name !== original.name || draft.description !== original.description)

  const select = (next: Selection) => {
    if (next.kind === 'role' && selection.kind === 'role' && next.id === selection.id) {
      return
    }
    if (isDirty && !window.confirm(discardQuestion)) {
      return
    }
    setError(null)
    setNotice(null)
    setSelection(next)
    if (next.kind === 'new') {
      // Auch wenn bereits eine neue Rolle offen war: mit leerem Formular beginnen.
      setDraft(emptyDraft())
      setOriginal(emptyDraft())
    }
  }

  const putInCache = (role: Role) =>
    queryClient.setQueryData<Role[]>(rolesQueryKey, (list = []) => {
      const others = list.filter((entry) => entry.id !== role.id)
      return [...others, role].sort((a, b) => a.name.localeCompare(b.name, 'de-CH'))
    })

  const save = useMutation({
    mutationFn: async (): Promise<{ role: Role; previousName: string | null }> => {
      const input = { name: draft.name, description: draft.description }
      if (selectedRole) {
        return { role: await rolesApi.update(selectedRole.id, selectedRole.version, input), previousName: selectedRole.name }
      }
      return { role: await rolesApi.create(input), previousName: null }
    },
    onSuccess: ({ role, previousName }) => {
      putInCache(role)
      // Die API schneidet Leerraum am Rand ab: das Formular zeigt, was gespeichert ist.
      const saved = draftOfRole(role)
      setDraft(saved)
      setOriginal(saved)
      setError(null)
      setNotice(
        previousName === null
          ? `Die Rolle «${role.name}» ist angelegt. Sie hat noch keine Rechte: Wer mit ihr arbeitet, sieht keine Maske. Die Rechte vergeben Sie in der Maske «Zugriffsberechtigung».`
          : null,
      )
      setSelection({ kind: 'role', id: role.id })
      // Rollennamen sind je Firma eindeutig: Wurde die eigene Rolle umbenannt, zeigt die Kopfzeile den neuen Namen.
      if (previousName !== null && previousName !== role.name && previousName === session?.roleName) {
        void refreshSession()
      }
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const remove = useMutation({
    mutationFn: async (role: Role): Promise<Role> => {
      await rolesApi.remove(role.id, role.version)
      return role
    },
    onSuccess: (role) => {
      queryClient.setQueryData<Role[]>(rolesQueryKey, (list = []) => list.filter((entry) => entry.id !== role.id))
      setError(null)
      setNotice(null)
      setSelection({ kind: 'none' })
    },
    onError: (failure) => {
      const apiError = toApiError(failure)
      setError(apiError)
      // Der Rolle wurde inzwischen ein Benutzer zugeordnet: die Liste zeigt die neue Anzahl.
      if (apiError.details.some((detail) => detail.rule === roleHasMembersRule)) {
        void refetch()
      }
    },
  })

  const busy = save.isPending || remove.isPending
  const canSave = isDirty && !busy && canEdit
  const memberCount = selectedRole?.memberCount ?? 0
  const canDelete = selectedRole !== null && memberCount === 0 && !busy && canRemove

  const onSave = useCallback(() => {
    if (canSave) {
      save.mutate()
    }
  }, [canSave, save])

  const onDelete = () => {
    if (selectedRole && window.confirm(`Soll die Rolle «${selectedRole.name}» gelöscht werden?`)) {
      remove.mutate(selectedRole)
    }
  }

  const onRefresh = async () => {
    if (isDirty && !window.confirm(discardQuestion)) {
      return
    }
    setError(null)
    setNotice(null)
    // Zuerst die Eingaben verwerfen; hat sich die Rolle geändert, füllt das Neuladen das Formular neu.
    setDraft(original)
    await refetch()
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

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) => setDraft((current) => ({ ...current, [key]: value }))
  const fieldError = (property: string) => error?.messageFor(property)

  const title = isNew ? 'Neue Rolle' : (selectedRole?.name ?? 'Keine Rolle gewählt')
  const deleteHint =
    selectedRole && memberCount > 0 ? 'Die Rolle ist noch Benutzern zugeordnet und kann nicht gelöscht werden.' : undefined
  // Ein Konflikt oder eine inzwischen gelöschte Rolle: der Anwender holt sich den aktuellen Stand.
  const offerReload = error !== null && (error.isConflict || error.status === 404)

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Rolle</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => select({ kind: 'new' })} disabled={busy || !canEdit}>
          Neu
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="save" onClick={onSave} disabled={!canSave} primary title="Speichern (Ctrl+S)">
          {save.isPending ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarButton icon="trash" danger onClick={onDelete} disabled={!canDelete} title={deleteHint}>
          {remove.isPending ? 'Löscht …' : 'Löschen'}
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="refresh" onClick={() => void onRefresh()} disabled={busy || isFetching}>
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
          {offerReload && <BannerAction onClick={() => void refetch().then(() => setError(null))}>Aktuellen Stand laden</BannerAction>}
        </Banner>
      )}

      {notice && (
        <Banner tone="info" role="status" action={<BannerAction onClick={() => setNotice(null)}>Schliessen</BannerAction>}>
          <p>{notice}</p>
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
        <FormGrid as="fieldset" disabled={!isEditing || busy || !canEdit} className="max-w-3xl">
          <Label htmlFor="role-name">Name</Label>
          <Field error={fieldError('Name')}>
            <TextInput
              id="role-name"
              className="max-w-sm"
              maxLength={100}
              autoComplete="off"
              value={draft.name}
              onChange={(event) => set('name', event.target.value)}
            />
          </Field>
          <Label htmlFor="role-description">Beschreibung</Label>
          <Field error={fieldError('Description')}>
            <Textarea
              id="role-description"
              className="resize-y"
              rows={3}
              maxLength={500}
              value={draft.description}
              onChange={(event) => set('description', event.target.value)}
            />
          </Field>
        </FormGrid>
        {isNew && (
          <FieldHint className="mt-2 max-w-3xl">
            Eine neue Rolle hat keine Rechte. Sie werden nach dem Speichern in der Maske «Zugriffsberechtigung» vergeben.
          </FieldHint>
        )}
        {selectedRole && memberCount > 0 && (
          <FieldHint className="mt-2 max-w-3xl">
            {memberCount === 1 ? 'Dieser Rolle ist 1 Benutzer zugeordnet.' : `Dieser Rolle sind ${memberCount} Benutzer zugeordnet.`} Solange
            das so ist, kann sie nicht gelöscht werden; die Zuordnung ändern Sie in der Maske «Firmenbenutzer».
          </FieldHint>
        )}
      </Panel>

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th className="w-72">Name</Th>
              <Th>Beschreibung</Th>
              <Th className="w-40" numeric>
                Anzahl Benutzer
              </Th>
            </tr>
          </TableHead>
          <tbody>
            {roles.map((role) => {
              const selected = selectedRole?.id === role.id
              return (
                <Tr key={role.id} selected={selected} onClick={() => select({ kind: 'role', id: role.id })} className="align-top">
                  <Td flush>
                    {/* Die Schaltfläche macht die Zeile mit der Tastatur wählbar; der Klick wirkt über die Zeile. */}
                    <CellButton selected={selected} className="font-medium">
                      {role.name}
                    </CellButton>
                  </Td>
                  <Td muted>{role.description}</Td>
                  <Td numeric>{role.memberCount}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && !loadError && roles.length === 0 && <ListMessage>Noch keine Rolle erfasst.</ListMessage>}
      </ScrollArea>
    </Screen>
  )
}
