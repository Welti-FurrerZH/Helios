import { useMutation, useQuery } from '@tanstack/react-query'
import { type FormEvent, useId, useMemo, useState } from 'react'
import {
  Banner,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  Field,
  ListMessage,
  ResultItem,
  ResultList,
  SearchInput,
  TextInput,
} from '../../../components/ui'
import { ApiError } from '../../../lib/api'
import { departmentsApi } from '../../systemadmin/departments/departmentsApi'
import {
  departmentOptionLabel,
  departmentOptionsParams,
  departmentOptionsQueryKey,
  type LocationDetail,
  type LocationNode,
  locationLimits,
  structureApi,
} from './structureApi'
import { type LocationIndex, moveTargets, pathOf } from './warehouseTree'
import { isMovableKind, locationKindNames } from './warehouseTypes'

// Kleine Dialoge der Lagerstruktur: Umbenennen (F2), «Verschieben nach…» (ersetzt «Neuordnen», A-L04),
// «Bereiche zuordnen» (R-L06, Administrator) und die Bestätigung vor Löschen und Umhängen per Ziehen.

const messageOf = (error: Error | null): string | null => {
  if (!error) {
    return null
  }
  if (error instanceof ApiError && error.isConflict) {
    return 'Der Ort wurde inzwischen geändert. Bitte neu laden und wiederholen.'
  }
  return error.message
}

// ---- Umbenennen -------------------------------------------------------------------------------

export interface RenameDialogProps {
  node: LocationNode
  onClose: () => void
  onDone: (detail: LocationDetail) => void
}

/** Umbenennen: bei Container und Liftvan die Nummer, sonst der Name. */
export function RenameDialog({ node, onClose, onDone }: RenameDialogProps) {
  const id = useId()
  const movable = isMovableKind(node.kind)
  const [value, setValue] = useState(() => (node.kind === 4 ? node.label.replace(/ \((OZL|ZFL)\)$/, '') : node.label))
  const [error, setError] = useState<string | undefined>()
  const rename = useMutation({
    mutationFn: (text: string) => structureApi.rename(node.id, node.version, text),
    onSuccess: onDone,
  })
  const submit = (event: FormEvent) => {
    event.preventDefault()
    if (value.trim() === '') {
      setError(movable ? 'Bitte eine Nummer eingeben.' : 'Bitte einen Namen eingeben.')
      return
    }
    rename.mutate(value.trim())
  }
  const failure = messageOf(rename.error)

  return (
    <Dialog title={`${locationKindNames[node.kind]} umbenennen`} dismissible={!rename.isPending} onClose={onClose}>
      <form onSubmit={submit} noValidate>
        {failure && (
          <Banner tone="error" role="alert" className="mb-3">
            {failure}
          </Banner>
        )}
        <Field label={movable ? 'Nummer' : 'Name'} htmlFor={`${id}-name`} required layout="stacked" error={error}>
          <TextInput
            id={`${id}-name`}
            autoFocus
            value={value}
            maxLength={movable ? locationLimits.number : locationLimits.name}
            invalid={error !== undefined}
            onChange={(event) => {
              setValue(event.target.value)
              setError(undefined)
            }}
          />
        </Field>
        <DialogActions>
          <Button onClick={onClose} disabled={rename.isPending}>
            Abbrechen
          </Button>
          <Button variant="primary" type="submit" disabled={rename.isPending}>
            Umbenennen
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}

// ---- Verschieben nach… ------------------------------------------------------------------------

export interface MoveDialogProps {
  node: LocationNode
  index: LocationIndex
  onClose: () => void
  onDone: (detail: LocationDetail) => void
}

/**
 * Neuer übergeordneter Ort aus den erlaubten Orten (R-L01, R-L03, im Sichtbereich); Container und
 * Liftvans lassen sich hier auch auschecken (R-L07).
 */
export function MoveDialog({ node, index, onClose, onDone }: MoveDialogProps) {
  const [text, setText] = useState('')
  const [target, setTarget] = useState<string | null | undefined>(undefined)
  const candidates = useMemo(
    () =>
      moveTargets(index, node.id, node.kind)
        .filter((candidate) => candidate.id !== node.parentId)
        .map((candidate) => ({ id: candidate.id, path: pathOf(index, candidate.id) }))
        .sort((left, right) => left.path.localeCompare(right.path, 'de-CH')),
    [index, node],
  )
  const term = text.trim().toLowerCase()
  const shown = candidates.filter((candidate) => term === '' || candidate.path.toLowerCase().includes(term)).slice(0, 200)
  const move = useMutation({
    mutationFn: (targetId: string | null) => structureApi.move(node.id, node.version, targetId),
    onSuccess: onDone,
  })
  const failure = messageOf(move.error)
  const canCheckOut = isMovableKind(node.kind) && node.parentId !== null
  const chosen = target === null ? 'nicht im Lager (auschecken)' : target ? (candidates.find((candidate) => candidate.id === target)?.path ?? '') : ''

  return (
    <Dialog title={`«${node.label}» verschieben nach …`} size="md" dismissible={!move.isPending} onClose={onClose}>
      {failure && (
        <Banner tone="error" role="alert" className="mb-3">
          {failure}
        </Banner>
      )}
      <p className="mb-2 text-sm text-ink-muted">Jetzt: {pathOf(index, node.id) || '–'}</p>
      <SearchInput aria-label="Ziel suchen" placeholder="Pfad filtern" autoFocus value={text} onChange={(event) => setText(event.target.value)} />
      <ResultList className="max-h-64">
        {canCheckOut && (
          <ResultItem aria-pressed={target === null} onClick={() => setTarget(null)} detail="auschecken">
            nicht im Lager
          </ResultItem>
        )}
        {shown.map((candidate) => (
          <ResultItem key={candidate.id} aria-pressed={target === candidate.id} onClick={() => setTarget(candidate.id)}>
            {candidate.path}
          </ResultItem>
        ))}
        {shown.length === 0 && !canCheckOut && <ListMessage>Kein erlaubtes Ziel.</ListMessage>}
      </ResultList>
      <p className="mt-2 min-h-5 text-sm">{chosen && <>Ziel: {chosen}</>}</p>
      <DialogActions>
        <Button onClick={onClose} disabled={move.isPending}>
          Abbrechen
        </Button>
        <Button variant="primary" disabled={move.isPending || target === undefined} onClick={() => target !== undefined && move.mutate(target)}>
          Verschieben
        </Button>
      </DialogActions>
    </Dialog>
  )
}

// ---- Bereiche zuordnen --------------------------------------------------------------------------

export interface SharesDialogProps {
  detail: LocationDetail
  onClose: () => void
  onDone: (detail: LocationDetail) => void
}

/** Freigaben eines Fachs, Containers oder Liftvans (R-L06; nur Administrator). */
export function SharesDialog({ detail, onClose, onDone }: SharesDialogProps) {
  const [chosen, setChosen] = useState<Set<string>>(() => new Set(detail.shares.map((share) => share.departmentId)))
  const departments = useQuery({
    queryKey: departmentOptionsQueryKey,
    queryFn: () => departmentsApi.options(departmentOptionsParams),
  })
  const save = useMutation({
    mutationFn: () => structureApi.setShares(detail.id, detail.version, [...chosen]),
    onSuccess: onDone,
  })
  const failure = messageOf(save.error)
  const toggle = (id: string, checked: boolean) =>
    setChosen((current) => {
      const next = new Set(current)
      if (checked) {
        next.add(id)
      } else {
        next.delete(id)
      }
      return next
    })
  // Gelöschte Bereiche nur, wenn sie beim Öffnen zugeordnet waren: Nach dem Abwählen lässt sich das Häkchen wieder setzen.
  const initial = new Set(detail.shares.map((share) => share.departmentId))
  const list = (departments.data ?? []).filter((department) => !department.isDeleted || initial.has(department.id))

  return (
    <Dialog title={`Bereiche zuordnen – ${detail.label}`} dismissible={!save.isPending} onClose={onClose}>
      {failure && (
        <Banner tone="error" role="alert" className="mb-3">
          {failure}
        </Banner>
      )}
      <div className="max-h-72 overflow-auto rounded-control border border-line px-3 py-2">
        {departments.isLoading && <ListMessage loading>Lädt …</ListMessage>}
        {departments.error && <ListMessage>{(departments.error as Error).message}</ListMessage>}
        <div className="flex flex-col gap-1.5">
          {list.map((department) => (
            <Checkbox
              key={department.id}
              label={departmentOptionLabel(department)}
              checked={chosen.has(department.id)}
              disabled={save.isPending}
              onChange={(checked) => toggle(department.id, checked)}
            />
          ))}
        </div>
      </div>
      <DialogActions>
        <Button onClick={onClose} disabled={save.isPending}>
          Abbrechen
        </Button>
        <Button variant="primary" disabled={save.isPending} onClick={() => save.mutate()}>
          OK
        </Button>
      </DialogActions>
    </Dialog>
  )
}

// ---- Bestätigung --------------------------------------------------------------------------------

export interface ConfirmDialogProps {
  title: string
  message: string
  confirmLabel: string
  danger?: boolean
  run: () => Promise<unknown>
  onClose: () => void
  onDone: () => void
}

/** Fragt nach und führt die Aktion aus; ein Fehler bleibt im Dialog stehen. */
export function ConfirmDialog({ title, message, confirmLabel, danger = false, run, onClose, onDone }: ConfirmDialogProps) {
  const action = useMutation({ mutationFn: run, onSuccess: onDone })
  const failure = messageOf(action.error)
  return (
    <Dialog title={title} dismissible={!action.isPending} onClose={onClose}>
      {failure && (
        <Banner tone="error" role="alert" className="mb-3">
          {failure}
        </Banner>
      )}
      <p className="text-sm">{message}</p>
      <DialogActions>
        <Button onClick={onClose} disabled={action.isPending}>
          Abbrechen
        </Button>
        <Button variant={danger ? 'danger' : 'primary'} disabled={action.isPending} onClick={() => action.mutate()}>
          {confirmLabel}
        </Button>
      </DialogActions>
    </Dialog>
  )
}
