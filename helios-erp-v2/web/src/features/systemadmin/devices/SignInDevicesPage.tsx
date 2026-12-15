import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { type FormEvent, useId, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../app/screenProps'
import {
  Badge,
  Banner,
  Button,
  CellButton,
  Dialog,
  DialogActions,
  Field,
  FormGrid,
  ListMessage,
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
import { type EnrollmentCode, type SignInDevice, type SignInDeviceInput, devicesApi, devicesQueryKey } from './devicesApi'

// Maske «Handgeräte» (neu, C-095): Geräte der Firma, an denen sich Benutzer mit Personal-Nr. und
// PIN anmelden. Ein Gerät wird mit einem Einmalcode eingerichtet, den diese Maske erzeugt und genau
// einmal zeigt (15 Minuten gültig). Ein gesperrtes Gerät meldet niemanden mehr an; laufende
// Sitzungen daran enden sofort.

const dateTimeFormat = new Intl.DateTimeFormat('de-CH', { dateStyle: 'short', timeStyle: 'short' })

const formatDateTime = (iso: string | null): string => {
  if (!iso) {
    return ''
  }
  const date = new Date(iso)
  return Number.isNaN(date.getTime()) ? iso : dateTimeFormat.format(date)
}

const toApiError = (failure: unknown): ApiError =>
  failure instanceof ApiError ? failure : new ApiError(0, 'unknown', failure instanceof Error ? failure.message : String(failure), [])

const noDevices: SignInDevice[] = []

/** Was gerade bearbeitet wird: ein neues Gerät oder ein bestehendes. */
type Editing = { kind: 'new' } | { kind: 'device'; device: SignInDevice }

export function SignInDevicesPage(_props: ScreenProps) {
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('systemadmin.devices.edit')
  const canBlock = hasPermission('systemadmin.devices.delete')

  const { data, isLoading, isFetching, error: loadError, refetch } = useQuery({ queryKey: devicesQueryKey, queryFn: devicesApi.list })
  const devices = data ?? noDevices

  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [editing, setEditing] = useState<Editing | null>(null)
  const [code, setCode] = useState<{ device: SignInDevice; code: EnrollmentCode } | null>(null)
  const [error, setError] = useState<ApiError | null>(null)

  const selected = useMemo(() => devices.find((device) => device.id === selectedId) ?? null, [devices, selectedId])

  const invalidate = () => queryClient.invalidateQueries({ queryKey: devicesQueryKey })

  const issueCode = useMutation({
    mutationFn: (device: SignInDevice) => devicesApi.issueEnrollmentCode(device.id),
    onSuccess: (result, device) => {
      setError(null)
      setCode({ device, code: result })
      void invalidate()
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const toggleBlock = useMutation({
    mutationFn: (device: SignInDevice) => (device.isBlocked ? devicesApi.unblock(device.id) : devicesApi.block(device.id)),
    onSuccess: () => {
      setError(null)
      void invalidate()
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = issueCode.isPending || toggleBlock.isPending

  const onIssueCode = () => {
    if (!selected) {
      return
    }
    const question = selected.isEnrolled
      ? `«${selected.name}» ist bereits eingerichtet. Mit einem neuen Code wird es neu eingerichtet; wer das Gerät mit der bisherigen Einrichtung benutzt, wird abgemeldet. Fortfahren?`
      : null
    if (question === null || window.confirm(question)) {
      issueCode.mutate(selected)
    }
  }

  const onToggleBlock = () => {
    if (!selected) {
      return
    }
    const question = selected.isBlocked
      ? `Soll die Sperre von «${selected.name}» aufgehoben werden?`
      : `Soll «${selected.name}» gesperrt werden? Wer daran angemeldet ist, wird sofort abgemeldet.`
    if (window.confirm(question)) {
      toggleBlock.mutate(selected)
    }
  }

  const onSaved = (id: string) => {
    setEditing(null)
    setSelectedId(id)
    void invalidate()
  }

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Handgeräte</ScreenTitle>
        <ToolbarButton icon="plus" onClick={() => setEditing({ kind: 'new' })} disabled={busy || !canEdit}>
          Neu
        </ToolbarButton>
        <ToolbarButton icon="edit" onClick={() => selected && setEditing({ kind: 'device', device: selected })} disabled={busy || !canEdit || !selected}>
          Ändern
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton
          icon="key"
          onClick={onIssueCode}
          disabled={busy || !canEdit || !selected || selected.isBlocked}
          title={selected?.isBlocked ? 'Ein gesperrtes Gerät erhält keinen Einmalcode' : 'Einmalcode zum Einrichten des Geräts erzeugen'}
        >
          Einmalcode
        </ToolbarButton>
        <ToolbarButton icon="lock" danger={!selected?.isBlocked} onClick={onToggleBlock} disabled={busy || !canBlock || !selected}>
          {selected?.isBlocked ? 'Entsperren' : 'Sperren'}
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="refresh" onClick={() => void refetch()} disabled={busy || isFetching}>
          {isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
      </Toolbar>

      {(error ?? loadError) && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(error ?? (loadError as Error)).message}</p>
        </Banner>
      )}

      <ScrollArea>
        <Table singleLine>
          <TableHead>
            <tr>
              <Th>Name</Th>
              <Th>Modell</Th>
              <Th>Geräte-Nr.</Th>
              <Th className="w-36">Eingerichtet</Th>
              <Th className="w-24">Gesperrt</Th>
              <Th className="w-36">Zuletzt</Th>
              <Th>Benutzer</Th>
              <Th>Bemerkung</Th>
            </tr>
          </TableHead>
          <tbody>
            {devices.map((device) => (
              <Tr
                key={device.id}
                onClick={() => setSelectedId(device.id)}
                onDoubleClick={() => canEdit && setEditing({ kind: 'device', device })}
                selected={device.id === selectedId}
                aria-current={device.id === selectedId ? 'true' : undefined}
                muted={device.isBlocked}
              >
                <Td flush>
                  <CellButton className="font-medium">{device.name}</CellButton>
                </Td>
                <Td>{device.model}</Td>
                <Td>{device.serialNumber}</Td>
                <Td>
                  {device.isEnrolled ? (
                    formatDateTime(device.enrolledAt)
                  ) : device.enrollmentExpiresAt ? (
                    <Badge tone="info" title={`Einmalcode gültig bis ${formatDateTime(device.enrollmentExpiresAt)}`}>
                      Code offen
                    </Badge>
                  ) : (
                    <Badge tone="warning">nicht eingerichtet</Badge>
                  )}
                </Td>
                <Td>{device.isBlocked ? <Badge tone="danger">gesperrt</Badge> : ''}</Td>
                <Td>{formatDateTime(device.lastSeenAt)}</Td>
                <Td>{device.lastUserName}</Td>
                <Td>{device.note}</Td>
              </Tr>
            ))}
          </tbody>
        </Table>
        {isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {!isLoading && devices.length === 0 && !loadError && <ListMessage>Noch kein Handgerät erfasst.</ListMessage>}
      </ScrollArea>

      {editing && <DeviceDialog editing={editing} onSaved={onSaved} onClose={() => setEditing(null)} />}
      {code && <EnrollmentCodeDialog device={code.device} code={code.code} onClose={() => setCode(null)} />}
    </Screen>
  )
}

const inputOf = (device: SignInDevice | null): SignInDeviceInput => ({
  name: device?.name ?? '',
  model: device?.model ?? '',
  serialNumber: device?.serialNumber ?? '',
  note: device?.note ?? '',
})

function DeviceDialog(props: { editing: Editing; onSaved: (id: string) => void; onClose: () => void }) {
  const { editing, onSaved, onClose } = props
  const existing = editing.kind === 'device' ? editing.device : null
  const [input, setInput] = useState<SignInDeviceInput>(() => inputOf(existing))
  const [error, setError] = useState<ApiError | null>(null)
  const id = useId()

  const save = useMutation({
    mutationFn: async (values: SignInDeviceInput): Promise<string> => {
      if (existing) {
        await devicesApi.update(existing.id, values)
        return existing.id
      }
      return (await devicesApi.create(values)).id
    },
    onSuccess: onSaved,
    onError: (failure) => setError(toApiError(failure)),
  })

  const set = (key: keyof SignInDeviceInput, value: string) => setInput((current) => ({ ...current, [key]: value }))
  const fieldError = (property: string) => error?.messageFor(property)
  const nameTaken = error?.code === 'helios.resource.already_exists' ? 'Ein Gerät mit diesem Namen gibt es schon.' : undefined

  const onSubmit = (event: FormEvent) => {
    event.preventDefault()
    if (!save.isPending) {
      save.mutate(input)
    }
  }

  return (
    <Dialog title={existing ? 'Handgerät ändern' : 'Neues Handgerät'} size="md" dismissible={!save.isPending} onClose={onClose}>
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-3.5">
        {error && !fieldError('Name') && !nameTaken && (
          <Banner tone="error" role="alert" card>
            {error.message}
          </Banner>
        )}
        <FormGrid className="grid-cols-[7rem_minmax(0,1fr)] items-center">
          <Field label="Name" htmlFor={`${id}-name`} required error={fieldError('Name') ?? nameTaken}>
            <TextInput id={`${id}-name`} maxLength={100} autoFocus value={input.name} onChange={(event) => set('name', event.target.value)} />
          </Field>
          <Field label="Modell" htmlFor={`${id}-model`} error={fieldError('Model')}>
            <TextInput id={`${id}-model`} maxLength={100} value={input.model} onChange={(event) => set('model', event.target.value)} />
          </Field>
          <Field label="Geräte-Nr." htmlFor={`${id}-serial`} error={fieldError('SerialNumber')}>
            <TextInput id={`${id}-serial`} maxLength={100} value={input.serialNumber} onChange={(event) => set('serialNumber', event.target.value)} />
          </Field>
          <Field label="Bemerkung" htmlFor={`${id}-note`} error={fieldError('Note')}>
            <TextInput id={`${id}-note`} maxLength={200} value={input.note} onChange={(event) => set('note', event.target.value)} />
          </Field>
        </FormGrid>
        <DialogActions>
          <Button onClick={onClose} disabled={save.isPending}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={save.isPending || input.name.trim() === ''}>
            {save.isPending ? 'Speichert …' : 'Speichern'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}

function EnrollmentCodeDialog(props: { device: SignInDevice; code: EnrollmentCode; onClose: () => void }) {
  const { device, code, onClose } = props
  return (
    <Dialog title="Einmalcode" onClose={onClose}>
      <p className="text-ink-muted">
        Für «{device.name}». Auf dem Gerät die Scanner-Anmeldung öffnen und diesen Code eingeben. Er gilt bis{' '}
        {formatDateTime(code.expiresAt)} und nur einmal; er wird nicht noch einmal angezeigt.
      </p>
      <p className="text-center font-mono text-2xl font-semibold tracking-widest" aria-label={`Einmalcode ${code.code.split('').join(' ')}`}>
        {code.code}
      </p>
      <DialogActions>
        <Button variant="primary" autoFocus onClick={onClose}>
          Schliessen
        </Button>
      </DialogActions>
    </Dialog>
  )
}
