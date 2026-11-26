import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Banner, BannerAction, Bar, Button, ListMessage, Select, TabBar, TabButton, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import { formatDate } from '../../../../lib/format'
import { shortTime, toApiError } from '../../../quotation/offers/offerDrafts'
import type { TaskTabProps } from '../extensions'
import { AssignmentDialog } from './AssignmentDialog'
import { type AssignmentAdded, assignmentApi, isPersonKind, resourceKinds, type TaskAssignment, taskAssignmentsQueryKey } from './assignmentApi'
import { skillOptions, useResourceLabels, useSkills } from './resourceOptions'

// Unterreiter «Ressource» der Etappe (Order.resolved.xml:2284-2329): die Unterreiter «Mitarbeiter»
// (Name, Fähigkeit änderbar, Datum, vier Zeiten) und «Fahrzeug» (ohne Fähigkeit); «Neu» öffnet den
// Dialog «Ressource auswählen» (X:1354-1417). Eine Zuteilung ist ausser der Fähigkeit nicht änderbar:
// löschen und neu anlegen (Entwurf 5.5). Jede Änderung speichert sofort. Agentur-Ressourcen erscheinen
// in denselben Listen; zugeteilt werden sie über die Maske «Agentur Bestellung».

type ResourceTab = 'employees' | 'vehicles'

/** Kopf in zwei Zeilen, damit die schmalen Spalten ihre Beschriftung ganz zeigen. */
function Heading({ top, bottom }: { top: string; bottom: string }) {
  return (
    <>
      <span className="block">{top}</span>
      <span className="block">{bottom}</span>
    </>
  )
}

const time = (value: string | null) => (value === null ? '' : shortTime(value))

export function AssignmentPanel({ orderId, taskId, readOnly, onChanged }: TaskTabProps) {
  const queryClient = useQueryClient()
  const [tab, setTab] = useState<ResourceTab>('employees')
  const [dialogOpen, setDialogOpen] = useState(false)
  const [error, setError] = useState<ApiError | null>(null)
  const [warning, setWarning] = useState<string | null>(null)

  const assignmentsQuery = useQuery({ queryKey: taskAssignmentsQueryKey(orderId, taskId), queryFn: () => assignmentApi.list(orderId, taskId) })
  const assignments = assignmentsQuery.data ?? []
  const withAgency = assignments.some((entry) => entry.resourceKind === resourceKinds.agencyEmployee || entry.resourceKind === resourceKinds.agencyVehicle)
  const labelOf = useResourceLabels(withAgency)
  const skills = useSkills()

  const people = assignments.filter((entry) => isPersonKind(entry.resourceKind))
  const vehicles = assignments.filter((entry) => !isPersonKind(entry.resourceKind))
  const shown = tab === 'employees' ? people : vehicles

  const changed = () => {
    setError(null)
    void queryClient.invalidateQueries({ queryKey: taskAssignmentsQueryKey(orderId, taskId) })
    onChanged()
  }
  const failed = (failure: unknown) => setError(toApiError(failure))

  const updateFunction = useMutation({
    mutationFn: (job: { assignment: TaskAssignment; functionId: string | null }) => assignmentApi.updateFunction(orderId, taskId, job.assignment, job.functionId),
    onSuccess: changed,
    onError: failed,
  })
  const remove = useMutation({
    mutationFn: (assignment: TaskAssignment) => assignmentApi.remove(orderId, taskId, assignment),
    onSuccess: changed,
    onError: failed,
  })
  const busy = updateFunction.isPending || remove.isPending
  const disabled = readOnly || busy

  /** Nach «Ok» im Dialog: neu lesen und Überschneidungen als Warnung zeigen (sie sperren nicht). */
  const added = (results: { label: string; added: AssignmentAdded }[]) => {
    setDialogOpen(false)
    const overlapping = results.filter((entry) => entry.added.overlaps.length > 0).map((entry) => entry.label)
    setWarning(
      overlapping.length === 0
        ? null
        : `${overlapping.join(', ')} ${overlapping.length === 1 ? 'ist' : 'sind'} im selben Zeitraum schon einer anderen Bestellung zugeteilt.`,
    )
    changed()
  }

  const marker = (assignment: TaskAssignment): string =>
    [
      assignment.isLeader ? 'Leiter' : null,
      assignment.isScheduled ? 'disponiert' : null,
      assignment.resourceKind === resourceKinds.agencyEmployee || assignment.resourceKind === resourceKinds.agencyVehicle ? 'Agentur' : null,
    ]
      .filter((entry) => entry !== null)
      .join(' · ')

  const shownError = error ?? (assignmentsQuery.error as Error | null)

  return (
    <section aria-label="Ressource" className="min-w-0">
      <Bar>
        <Button size="sm" icon="plus" disabled={disabled} title="Ressource auswählen" onClick={() => setDialogOpen(true)}>
          Neu
        </Button>
        <span className="ml-auto text-xs text-ink-subtle tabular-nums">
          {people.length} Mitarbeiter, {vehicles.length} {vehicles.length === 1 ? 'Fahrzeug' : 'Fahrzeuge'}
        </span>
      </Bar>

      {shownError && (
        <Banner tone="error" role="alert" card className="my-2">
          <p className="font-medium">{shownError.message}</p>
          {error?.isConflict && <BannerAction onClick={() => void assignmentsQuery.refetch().then(() => setError(null))}>Aktuellen Stand laden</BannerAction>}
        </Banner>
      )}
      {warning !== null && (
        <Banner tone="warning" role="status" card className="my-2" action={<BannerAction onClick={() => setWarning(null)}>Schliessen</BannerAction>}>
          <p className="font-medium">{warning}</p>
        </Banner>
      )}

      <TabBar className="px-0">
        <TabButton current={tab} tab="employees" onSelect={setTab}>
          Mitarbeiter <span className="text-xs text-ink-subtle tabular-nums">{people.length}</span>
        </TabButton>
        <TabButton current={tab} tab="vehicles" onSelect={setTab}>
          Fahrzeug <span className="text-xs text-ink-subtle tabular-nums">{vehicles.length}</span>
        </TabButton>
      </TabBar>

      <div className="overflow-x-auto">
        <Table dense singleLine className={tab === 'employees' ? 'min-w-[50rem]' : 'min-w-[36rem]'}>
          <TableHead sticky={false}>
            <tr>
              <Th>{tab === 'employees' ? 'Mitarbeiter' : 'Fahrzeug'}</Th>
              {tab === 'employees' && <Th className="w-40">Fähigkeit</Th>}
              <Th className="w-24">
                <Heading top="Datum" bottom="(Von)" />
              </Th>
              <Th className="w-24">
                <Heading top="Datum" bottom="(Bis)" />
              </Th>
              <Th className="w-16">
                <Heading top="Depot" bottom="(von)" />
              </Th>
              <Th className="w-16">
                <Heading top="Depot" bottom="(bis)" />
              </Th>
              <Th className="w-16">
                <Heading top="Kunde" bottom="(von)" />
              </Th>
              <Th className="w-16">
                <Heading top="Kunde" bottom="(bis)" />
              </Th>
              <Th className="w-14">
                <span className="sr-only">Aktionen</span>
              </Th>
            </tr>
          </TableHead>
          <tbody>
            {shown.map((assignment) => {
              const note = marker(assignment)
              return (
                <Tr key={assignment.id} plain>
                  <Td>
                    {labelOf(assignment.resourceKind, assignment.resourceId)}
                    {note !== '' && <span className="ml-2 text-xs text-ink-subtle">{note}</span>}
                  </Td>
                  {tab === 'employees' && (
                    <Td>
                      <Select
                        aria-label="Fähigkeit"
                        disabled={disabled}
                        value={assignment.functionId ?? ''}
                        onChange={(event) => updateFunction.mutate({ assignment, functionId: event.target.value === '' ? null : event.target.value })}
                      >
                        <option value="">(keine)</option>
                        {skillOptions(skills, assignment.functionId).map((option) => (
                          <option key={option.value} value={option.value}>
                            {option.label}
                          </option>
                        ))}
                      </Select>
                    </Td>
                  )}
                  <Td className="tabular-nums">{formatDate(assignment.dateFrom)}</Td>
                  <Td className="tabular-nums">{formatDate(assignment.dateTo)}</Td>
                  <Td className="tabular-nums">{time(assignment.depotTimeFrom)}</Td>
                  <Td className="tabular-nums">{time(assignment.depotTimeTo)}</Td>
                  <Td className="tabular-nums">{time(assignment.customerTimeFrom)}</Td>
                  <Td className="tabular-nums">{time(assignment.customerTimeTo)}</Td>
                  <Td className="text-right">
                    {!readOnly && assignment.isDeletable && (
                      <Button
                        size="sm"
                        variant="ghost-danger"
                        icon="trash"
                        aria-label="Zuteilung löschen"
                        title="Zuteilung löschen"
                        disabled={busy}
                        onClick={() => window.confirm(`Soll die Zuteilung von «${labelOf(assignment.resourceKind, assignment.resourceId)}» gelöscht werden?`) && remove.mutate(assignment)}
                      />
                    )}
                  </Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
      </div>
      {assignmentsQuery.isLoading && (
        <ListMessage loading dense>
          Lädt …
        </ListMessage>
      )}
      {!assignmentsQuery.isLoading && !assignmentsQuery.error && shown.length === 0 && (
        <ListMessage dense>{tab === 'employees' ? 'Kein Mitarbeiter zugeteilt.' : 'Kein Fahrzeug zugeteilt.'}</ListMessage>
      )}

      {dialogOpen && <AssignmentDialog orderId={orderId} taskId={taskId} onClose={() => setDialogOpen(false)} onAdded={added} />}
    </section>
  )
}
