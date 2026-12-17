import { useMutation } from '@tanstack/react-query'
import { type FormEvent, type JSX, useMemo, useState } from 'react'
import {
  Badge,
  Banner,
  Bar,
  Button,
  CellButton,
  Dialog,
  DialogActions,
  Field,
  FormGrid,
  Label,
  ListMessage,
  NumberInput,
  ScrollArea,
  SearchInput,
  SectionTitle,
  Table,
  TableHead,
  Td,
  Textarea,
  TextInput,
  Th,
  Tr,
} from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { parseWmsInteger } from '../shared/wmsFormat'
import { type WmsClient, type WmsClientBranch, wmsClientApi, wmsClientLimits } from './wmsClientApi'

// Liste «Sparte» rechts unten in der Maske «Lagerkunde» (Original `WCTX/CompanyDepartment:276-305`:
// Name, Nummer, Bemerkungen; Leiste Neu, Blättern, Suchfeld «Finde Nächstes»). Die Liste «Standort»
// entfällt (W-WM-12). Eine Sparte wird im Dialog erfasst und sofort gespeichert (Teil 1 hat je Sparte
// einen Befehl); Name Pflicht, Nummer ganzzahlig > 0 und je Lagerkunde eindeutig (WR-M07, Server).

export interface ClientSitesTableProps {
  /** Der gespeicherte Lagerkunde; `null` bei einem neuen, noch nicht gespeicherten. */
  client: WmsClient | null
  canEdit: boolean
  canDelete: boolean
  /** Neuer Stand des Lagerkunden nach dem Speichern oder Löschen einer Sparte. */
  onChanged: (client: WmsClient | null) => void
}

type Editing = { kind: 'new' } | { kind: 'branch'; branch: WmsClientBranch }

export function ClientSitesTable({ client, canEdit, canDelete, onChanged }: ClientSitesTableProps): JSX.Element {
  const [search, setSearch] = useState('')
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [editing, setEditing] = useState<Editing | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const branches = useMemo(() => [...(client?.branches ?? [])].sort((a, b) => a.number - b.number || a.name.localeCompare(b.name, 'de-CH')), [client])
  const term = search.trim().toLocaleLowerCase('de-CH')
  const isHit = (branch: WmsClientBranch) =>
    term !== '' && (branch.name.toLocaleLowerCase('de-CH').includes(term) || String(branch.number) === term || branch.notes.toLocaleLowerCase('de-CH').includes(term))

  const remove = useMutation({
    mutationFn: async (branch: WmsClientBranch) => {
      if (client === null) {
        throw new ApiError(0, 'helios.client.no_client', 'Zuerst den Lagerkunden speichern.', [])
      }
      await wmsClientApi.removeBranch(client.id, branch.id)
      return wmsClientApi.get(client.id)
    },
    onSuccess: (updated) => {
      setError(null)
      setSelectedId(null)
      onChanged(updated)
    },
    onError: (failure) => setError(failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), [])),
  })

  const selected = branches.find((branch) => branch.id === selectedId) ?? null

  /** «Finde Nächstes» wie im Original: wählt den nächsten Treffer nach der gewählten Zeile. */
  const findNext = () => {
    if (term === '') {
      return
    }
    const start = selected === null ? -1 : branches.indexOf(selected)
    const next = [...branches.slice(start + 1), ...branches.slice(0, start + 1)].find(isHit)
    if (next !== undefined) {
      setSelectedId(next.id)
    }
  }

  return (
    <section aria-labelledby="wms-client-sites-title" className="flex h-[45%] min-h-48 shrink-0 flex-col border-t border-line">
      <Bar className="flex-wrap">
        <SectionTitle id="wms-client-sites-title" rule={false} className="mb-0" addon={<Badge>{branches.length}</Badge>}>
          Sparte
        </SectionTitle>
        <Button size="sm" icon="plus" disabled={client === null || !canEdit} title={client === null ? 'Zuerst den Lagerkunden speichern' : 'Neue Sparte'} onClick={() => setEditing({ kind: 'new' })}>
          Neu
        </Button>
        <Button size="sm" icon="edit" disabled={selected === null || !canEdit} onClick={() => selected !== null && setEditing({ kind: 'branch', branch: selected })}>
          Ändern
        </Button>
        <Button
          size="sm"
          variant="ghost-danger"
          icon="trash"
          disabled={selected === null || !canDelete || remove.isPending}
          onClick={() => {
            if (selected !== null && window.confirm(`Soll die Sparte «${selected.name || selected.number}» gelöscht werden?`)) {
              remove.mutate(selected)
            }
          }}
        >
          Löschen
        </Button>
        <SearchInput
          aria-label="Sparte suchen"
          placeholder="Finde Nächstes"
          className="ml-auto max-w-48"
          value={search}
          onChange={(event) => setSearch(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
              event.preventDefault()
              findNext()
            }
          }}
        />
      </Bar>
      {error && (
        <Banner tone="error">
          <p className="font-medium">{error.message}</p>
        </Banner>
      )}
      <ScrollArea>
        <Table dense singleLine>
          <TableHead>
            <tr>
              <Th className="w-[40%]">Name</Th>
              <Th className="w-20" numeric>
                Nummer
              </Th>
              <Th>Bemerkungen</Th>
            </tr>
          </TableHead>
          <tbody>
            {branches.map((branch) => {
              const isSelected = branch.id === selectedId
              return (
                <Tr
                  key={branch.id}
                  selected={isSelected}
                  tone={!isSelected && isHit(branch) ? 'changed' : undefined}
                  onDoubleClick={() => canEdit && setEditing({ kind: 'branch', branch })}
                >
                  <Td flush>
                    <CellButton selected={isSelected} onClick={() => setSelectedId(branch.id)}>
                      {branch.name || <span className="text-ink-subtle">(ohne Namen)</span>}
                    </CellButton>
                  </Td>
                  <Td numeric>{branch.number}</Td>
                  <Td muted>{branch.notes}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {client === null && <ListMessage dense>Sparten lassen sich nach dem Speichern des Lagerkunden erfassen.</ListMessage>}
        {client !== null && branches.length === 0 && <ListMessage dense>Keine Sparte erfasst.</ListMessage>}
      </ScrollArea>
      {editing !== null && client !== null && (
        <BranchDialog
          client={client}
          editing={editing}
          onClose={() => setEditing(null)}
          onSaved={(updated, branchId) => {
            setEditing(null)
            setSelectedId(branchId)
            onChanged(updated)
          }}
        />
      )}
    </section>
  )
}

function BranchDialog({
  client,
  editing,
  onClose,
  onSaved,
}: {
  client: WmsClient
  editing: Editing
  onClose: () => void
  onSaved: (client: WmsClient, branchId: string | null) => void
}) {
  const current = editing.kind === 'branch' ? editing.branch : null
  const [number, setNumber] = useState(current === null ? '' : String(current.number))
  const [abbreviation, setAbbreviation] = useState(current?.abbreviation ?? '')
  const [name, setName] = useState(current?.name ?? '')
  const [notes, setNotes] = useState(current?.notes ?? '')
  const [fieldErrors, setFieldErrors] = useState<Partial<Record<'Number' | 'Name', string>>>({})

  const save = useMutation({
    mutationFn: (input: { number: number; abbreviation: string; name: string; notes: string }) =>
      current === null ? wmsClientApi.addBranch(client.id, input) : wmsClientApi.updateBranch(client.id, current.id, input),
    onSuccess: (updated, input) => {
      const branch = current ?? updated.branches.find((entry) => entry.number === input.number) ?? null
      onSaved(updated, branch?.id ?? null)
    },
  })
  const apiError = save.error instanceof ApiError ? save.error : null

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const parsed = parseWmsInteger(number)
    const errors: Partial<Record<'Number' | 'Name', string>> = {}
    if (parsed === null || parsed === undefined || parsed <= 0) {
      errors.Number = 'Die Nummer muss eine ganze Zahl grösser als 0 sein.'
    }
    if (name.trim() === '') {
      errors.Name = 'Bitte einen Namen eingeben.'
    }
    setFieldErrors(errors)
    if (Object.keys(errors).length > 0 || parsed === null || parsed === undefined) {
      return
    }
    save.mutate({ number: parsed, abbreviation: abbreviation.trim(), name: name.trim(), notes: notes.trim() })
  }

  return (
    <Dialog title={current === null ? 'Neue Sparte' : `Sparte «${current.name}»`} size="md" dismissible={!save.isPending} onClose={onClose}>
      <form onSubmit={submit} noValidate className="flex flex-col gap-3">
        {save.error && !apiError?.messageFor('Number') && !apiError?.messageFor('Name') && (
          <Banner tone="error" card>
            <p>{save.error.message}</p>
          </Banner>
        )}
        <FormGrid className="grid-cols-[auto_minmax(0,1fr)]">
          <Label htmlFor="wms-branch-number" required>
            Nummer
          </Label>
          <Field error={fieldErrors.Number ?? apiError?.messageFor('Number')}>
            <NumberInput id="wms-branch-number" className="w-24" inputMode="numeric" autoFocus value={number} onChange={(event) => setNumber(event.target.value)} />
          </Field>
          <Label htmlFor="wms-branch-abbreviation">Abk.</Label>
          <TextInput id="wms-branch-abbreviation" className="w-32" maxLength={wmsClientLimits.abbreviation} value={abbreviation} onChange={(event) => setAbbreviation(event.target.value)} />
          <Label htmlFor="wms-branch-name" required>
            Name
          </Label>
          <Field error={fieldErrors.Name ?? apiError?.messageFor('Name')}>
            <TextInput id="wms-branch-name" maxLength={wmsClientLimits.name} value={name} onChange={(event) => setName(event.target.value)} />
          </Field>
          <Label htmlFor="wms-branch-notes">Bemerkungen</Label>
          <Textarea id="wms-branch-notes" rows={3} maxLength={wmsClientLimits.notes} value={notes} onChange={(event) => setNotes(event.target.value)} />
        </FormGrid>
        <DialogActions>
          <Button onClick={onClose} disabled={save.isPending}>
            Abbrechen
          </Button>
          <Button variant="primary" type="submit" disabled={save.isPending}>
            {save.isPending ? 'Speichert …' : 'Speichern'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
