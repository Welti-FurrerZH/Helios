import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { type FormEvent, type ReactNode, useId, useMemo, useState } from 'react'
import {
  Banner,
  Button,
  CellButton,
  Dialog,
  DialogActions,
  Field,
  FormGrid,
  ListMessage,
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
} from '../../../../../components/ui'
import type { ApiError } from '../../../../../lib/api'
import { type UserOption, userOptionsQueryKey, usersApi } from '../../../../systemadmin/users/usersApi'
import { toApiError } from './scannerSetupFormat'
import { type ScannerUserSetting, scannerSetupApi, scannerUsersQueryKey } from './scannerSetupApi'

const noSettings: ScannerUserSetting[] = []
const noUsers: UserOption[] = []

/** Höchstlänge des Standorts (Teil 1, `WmsValues.OrderGroupMaxLength`). */
const orderGroupMaxLength = 100

type Editing = { kind: 'new' } | { kind: 'user'; setting: ScannerUserSetting }

/**
 * Registerkarte «Scanner-Benutzer»: Standort je Benutzer (Teil 1). Die Auftragsliste am Gerät zeigt die Etappen der
 * Lagerkunden dieses Standorts; der Standort «IET» hebt die Datumsgrenze auf (F-S7). Rolle und PIN vergibt die Maske
 * «Benutzer».
 */
export function ScannerUsersTab(props: { tabs: ReactNode; canEdit: boolean }) {
  const { tabs, canEdit } = props
  const queryClient = useQueryClient()
  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({ queryKey: scannerUsersQueryKey, queryFn: scannerSetupApi.users })
  const settings = data ?? noSettings
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [editing, setEditing] = useState<Editing | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const selected = useMemo(() => settings.find((setting) => setting.userId === selectedId) ?? null, [settings, selectedId])

  const clear = useMutation({
    mutationFn: (setting: ScannerUserSetting) => scannerSetupApi.setOrderGroup(setting.userId, ''),
    onSuccess: () => {
      setError(null)
      setSelectedId(null)
      void queryClient.invalidateQueries({ queryKey: scannerUsersQueryKey })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const onClear = () => {
    if (selected && window.confirm(`Soll der Standort von «${selected.displayName}» entfernt werden? Die Auftragsliste am Gerät zeigt dann nur noch eigene Etappen.`)) {
      clear.mutate(selected)
    }
  }

  const onSaved = (userId: string) => {
    setEditing(null)
    setSelectedId(userId)
    void queryClient.invalidateQueries({ queryKey: scannerUsersQueryKey })
  }

  const busy = clear.isPending

  return (
    <>
      <Toolbar>
        <ScreenTitle>Handscanner</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => setEditing({ kind: 'new' })} disabled={busy || !canEdit}>
          Neu
        </ToolbarButton>
        <ToolbarButton icon="edit" onClick={() => selected && setEditing({ kind: 'user', setting: selected })} disabled={busy || !canEdit || !selected}>
          Ändern
        </ToolbarButton>
        <ToolbarButton icon="trash" danger onClick={onClear} disabled={busy || !canEdit || !selected}>
          Standort entfernen
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="refresh" onClick={() => void refetch()} disabled={busy || isFetching}>
          {isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
      </Toolbar>
      {tabs}

      {(error ?? loadError) && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(error ?? (loadError as Error)).message}</p>
        </Banner>
      )}

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th>Benutzer</Th>
              <Th className="w-28">Kürzel</Th>
              <Th>Standort</Th>
            </tr>
          </TableHead>
          <tbody>
            {settings.map((setting) => (
              <Tr
                key={setting.userId}
                onClick={() => setSelectedId(setting.userId)}
                onDoubleClick={() => canEdit && setEditing({ kind: 'user', setting })}
                selected={setting.userId === selectedId}
                aria-current={setting.userId === selectedId ? 'true' : undefined}
              >
                <Td flush>
                  <CellButton className="font-medium">{setting.displayName}</CellButton>
                </Td>
                <Td>{setting.initials}</Td>
                <Td>{setting.orderGroup}</Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && settings.length === 0 && !loadError && <ListMessage>Noch kein Scanner-Benutzer mit Standort.</ListMessage>}
      </ScrollArea>

      {editing && <UserDialog editing={editing} existing={settings} onSaved={onSaved} onClose={() => setEditing(null)} />}
    </>
  )
}

function UserDialog(props: { editing: Editing; existing: readonly ScannerUserSetting[]; onSaved: (userId: string) => void; onClose: () => void }) {
  const { editing, existing, onSaved, onClose } = props
  const current = editing.kind === 'user' ? editing.setting : null
  const [userId, setUserId] = useState(current?.userId ?? '')
  const [orderGroup, setOrderGroup] = useState(current?.orderGroup ?? '')
  const [error, setError] = useState<ApiError | null>(null)
  const id = useId()
  const usersQuery = useQuery({ queryKey: userOptionsQueryKey(), queryFn: () => usersApi.options(), enabled: current === null })
  const taken = useMemo(() => new Set(existing.map((setting) => setting.userId)), [existing])
  const choices = (usersQuery.data ?? noUsers).filter((user) => !taken.has(user.id))

  const save = useMutation({
    mutationFn: async (): Promise<string> => {
      await scannerSetupApi.setOrderGroup(userId, orderGroup.trim())
      return userId
    },
    onSuccess: onSaved,
    onError: (failure) => setError(toApiError(failure)),
  })

  const onSubmit = (event: FormEvent) => {
    event.preventDefault()
    if (!save.isPending && userId !== '' && orderGroup.trim() !== '') {
      save.mutate()
    }
  }

  return (
    <Dialog title={current ? 'Standort ändern' : 'Scanner-Benutzer hinzufügen'} size="md" dismissible={!save.isPending} onClose={onClose}>
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-3.5">
        {error && !error.messageFor('OrderGroup') && (
          <Banner tone="error" role="alert" card>
            {error.message}
          </Banner>
        )}
        <FormGrid className="grid-cols-[7rem_minmax(0,1fr)] items-center">
          <Field label="Benutzer" htmlFor={`${id}-user`} required error={error?.messageFor('UserId')}>
            {current ? (
              <TextInput id={`${id}-user`} value={current.displayName} readOnly />
            ) : (
              <Select id={`${id}-user`} value={userId} onChange={(event) => setUserId(event.target.value)} disabled={usersQuery.isLoading}>
                <option value="">{usersQuery.isLoading ? 'Lädt …' : 'Benutzer wählen'}</option>
                {choices.map((user) => (
                  <option key={user.id} value={user.id}>
                    {user.initials ? `${user.displayName} (${user.initials})` : user.displayName}
                  </option>
                ))}
              </Select>
            )}
          </Field>
          <Field
            label="Standort"
            htmlFor={`${id}-group`}
            required
            error={error?.messageFor('OrderGroup')}
            hint="Wie der Standort der Lagerkunden; «IET» zeigt Etappen ohne Datumsgrenze."
          >
            <TextInput id={`${id}-group`} autoFocus={current !== null} maxLength={orderGroupMaxLength} value={orderGroup} onChange={(event) => setOrderGroup(event.target.value)} />
          </Field>
        </FormGrid>
        {usersQuery.isError && (
          <Banner tone="error" role="alert" card>
            {toApiError(usersQuery.error).message}
          </Banner>
        )}
        <DialogActions>
          <Button onClick={onClose} disabled={save.isPending}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={save.isPending || userId === '' || orderGroup.trim() === ''}>
            {save.isPending ? 'Speichert …' : 'Speichern'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
