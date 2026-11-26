import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { Banner, BannerAction, Bar, Button, ListMessage, NumberInput, Select, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import { resourceFunctionApi, resourceFunctionKinds, resourceFunctionOptionsQueryKey } from '../../../employee/functions/resourceFunctionApi'
import { ruleError, type SelectOption, toApiError, typeOptions } from '../../../quotation/offers/offerDrafts'
import { useOfferTypeValues } from '../../../quotation/offers/OfferHeaderForm'
import { parseNumber } from '../../../quotation/offers/positions/offerPositionApi'
import { orderLimits, orderRules, orderTypeGroups } from '../orderApi'
import { orderRequirementsQueryKey, orderTaskApi, type OrderTaskRequirement, type OrderTaskRequirementData } from './orderTaskApi'

// Unterreiter «Fähigkeit/Bewilligung» der Etappe (Order.resolved.xml:2262-2283): Bedarf an
// Fähigkeiten (aktive Funktionen der Art 2) und Bewilligungen (Typ 1047) mit Menge. Jede Zeile wird
// sofort gespeichert; mindestens Fähigkeit oder Bewilligung ist gesetzt. Mit «In Disposition
// anzeigen» verlangt der Server mindestens einen Bedarf (R-35).

interface Props {
  orderId: string
  taskId: string
  readOnly: boolean
  onChanged: () => void
}

interface NewRow {
  functionId: string
  licenseTypeNumber: string
  quantity: string
}

const emptyRow: NewRow = { functionId: '', licenseTypeNumber: '0', quantity: '1' }

const skillFilter = { kind: resourceFunctionKinds.skill, includeInactive: true } as const

export function RequirementGrid({ orderId, taskId, readOnly, onChanged }: Props) {
  const queryClient = useQueryClient()
  const requirementsQuery = useQuery({ queryKey: orderRequirementsQueryKey(orderId, taskId), queryFn: () => orderTaskApi.requirements(orderId, taskId) })
  const functionsQuery = useQuery({ queryKey: resourceFunctionOptionsQueryKey(skillFilter), queryFn: () => resourceFunctionApi.options(skillFilter), staleTime: 5 * 60_000 })
  const licenses = useOfferTypeValues(orderTypeGroups.licenseType).values

  const [newRow, setNewRow] = useState<NewRow | null>(null)
  const [quantities, setQuantities] = useState<Record<string, string>>({})
  const [message, setMessage] = useState<string | null>(null)
  const [error, setError] = useState<ApiError | null>(null)

  const requirements = requirementsQuery.data ?? []
  const functions = useMemo(() => functionsQuery.data ?? [], [functionsQuery.data])

  /** Fähigkeiten zur Wahl: aktive; eine gespeicherte inaktive bleibt beschriftet. */
  const functionOptions = (current: string | null): SelectOption[] => {
    const options = functions.filter((entry) => entry.isActive).map((entry) => ({ value: entry.id, label: entry.name }))
    if (current !== null && !options.some((option) => option.value === current)) {
      const known = functions.find((entry) => entry.id === current)
      options.push({ value: current, label: known ? `${known.name} (inaktiv)` : functionsQuery.isFetching ? '…' : '(nicht mehr vorhanden)' })
    }
    return options
  }

  const changed = () => {
    setError(null)
    setMessage(null)
    void queryClient.invalidateQueries({ queryKey: orderRequirementsQueryKey(orderId, taskId) })
    onChanged()
  }
  const failed = (failure: unknown) => setError(toApiError(failure))

  const add = useMutation({
    mutationFn: (data: OrderTaskRequirementData) => orderTaskApi.addRequirement(orderId, taskId, data),
    onSuccess: () => {
      setNewRow(null)
      changed()
    },
    onError: failed,
  })
  const update = useMutation({
    mutationFn: (job: { requirement: OrderTaskRequirement; data: OrderTaskRequirementData }) =>
      orderTaskApi.updateRequirement(orderId, taskId, job.requirement.id, job.requirement.version, job.data),
    onSuccess: (_result, job) => {
      setQuantities((current) => {
        const next = { ...current }
        delete next[job.requirement.id]
        return next
      })
      changed()
    },
    onError: failed,
  })
  const remove = useMutation({
    mutationFn: (requirement: OrderTaskRequirement) => orderTaskApi.removeRequirement(orderId, taskId, requirement.id, requirement.version),
    onSuccess: changed,
    onError: failed,
  })
  const busy = add.isPending || update.isPending || remove.isPending
  const disabled = readOnly || busy

  const save = (requirement: OrderTaskRequirement, change: Partial<OrderTaskRequirementData>) => {
    const data = { ...requirement.data, ...change }
    if (data.functionId === null && data.licenseTypeNumber === 0) {
      setMessage('Bitte eine Fähigkeit oder eine Bewilligung wählen.')
      return
    }
    setMessage(null)
    update.mutate({ requirement, data })
  }

  const commitQuantity = (requirement: OrderTaskRequirement) => {
    const text = quantities[requirement.id]
    if (text === undefined) {
      return
    }
    const quantity = parseNumber(text)
    if (quantity === null || quantity < 0 || quantity > orderLimits.quantityMax) {
      setMessage('Die Menge ist eine Zahl ab 0 mit höchstens zwei Nachkommastellen.')
      return
    }
    if (quantity === requirement.data.quantity) {
      setQuantities((current) => {
        const next = { ...current }
        delete next[requirement.id]
        return next
      })
      return
    }
    save(requirement, { quantity })
  }

  const addNew = () => {
    if (newRow === null) {
      return
    }
    const quantity = parseNumber(newRow.quantity)
    const licenseTypeNumber = Number(newRow.licenseTypeNumber)
    if (newRow.functionId === '' && licenseTypeNumber === 0) {
      setMessage('Bitte eine Fähigkeit oder eine Bewilligung wählen.')
      return
    }
    if (quantity === null || quantity < 0 || quantity > orderLimits.quantityMax) {
      setMessage('Die Menge ist eine Zahl ab 0 mit höchstens zwei Nachkommastellen.')
      return
    }
    setMessage(null)
    add.mutate({ functionId: newRow.functionId === '' ? null : newRow.functionId, licenseTypeNumber, quantity })
  }

  const licenseSelect = (value: number, onChange: (number: number) => void, label: string) => (
    <Select aria-label={label} disabled={disabled} value={String(value)} onChange={(event) => onChange(Number(event.target.value))}>
      <option value="0">(keine)</option>
      {typeOptions(licenses, value).map((option) => (
        <option key={option.value} value={option.value}>
          {option.label}
        </option>
      ))}
    </Select>
  )

  const functionSelect = (value: string | null, onChange: (id: string | null) => void, label: string) => (
    <Select aria-label={label} disabled={disabled} value={value ?? ''} onChange={(event) => onChange(event.target.value === '' ? null : event.target.value)}>
      <option value="">(keine)</option>
      {functionOptions(value).map((option) => (
        <option key={option.value} value={option.value}>
          {option.label}
        </option>
      ))}
    </Select>
  )

  const shownError = error ?? (requirementsQuery.error as Error | null)
  const missingRequirement = error !== null && ruleError(error, [orderRules.requirementFunctionOrLicense]) !== undefined

  return (
    <section aria-label="Fähigkeit/Bewilligung" className="min-w-0">
      <Bar>
        <Button size="sm" icon="plus" disabled={disabled || newRow !== null} onClick={() => setNewRow(emptyRow)}>
          Neu
        </Button>
        <span className="ml-auto text-xs text-ink-subtle tabular-nums">{requirements.length === 1 ? '1 Bedarf' : `${requirements.length} Bedarfe`}</span>
      </Bar>

      {(message ?? shownError) && (
        <Banner tone="error" role="alert" card className="my-2">
          <p className="font-medium">{message ?? shownError?.message}</p>
          {message === null && !missingRequirement && error?.isConflict && (
            <BannerAction onClick={() => void requirementsQuery.refetch().then(() => setError(null))}>Aktuellen Stand laden</BannerAction>
          )}
        </Banner>
      )}

      <div className="max-w-4xl overflow-x-auto">
        <Table dense>
          <TableHead sticky={false}>
            <tr>
              <Th>Fähigkeit</Th>
              <Th>Bewilligung</Th>
              <Th numeric className="w-28">
                Menge
              </Th>
              <Th className="w-40">
                <span className="sr-only">Aktionen</span>
              </Th>
            </tr>
          </TableHead>
          <tbody>
            {requirements.map((requirement) => (
              <Tr key={requirement.id} plain tone={quantities[requirement.id] !== undefined ? 'changed' : undefined}>
                <Td>{functionSelect(requirement.data.functionId, (functionId) => save(requirement, { functionId }), 'Fähigkeit')}</Td>
                <Td>{licenseSelect(requirement.data.licenseTypeNumber, (licenseTypeNumber) => save(requirement, { licenseTypeNumber }), 'Bewilligung')}</Td>
                <Td numeric>
                  <NumberInput
                    aria-label="Menge"
                    className="w-20"
                    disabled={disabled}
                    value={quantities[requirement.id] ?? String(requirement.data.quantity)}
                    onChange={(event) => setQuantities((current) => ({ ...current, [requirement.id]: event.target.value }))}
                    onBlur={() => commitQuantity(requirement)}
                    onKeyDown={(event) => {
                      if (event.key === 'Enter') {
                        event.preventDefault()
                        commitQuantity(requirement)
                      }
                    }}
                  />
                </Td>
                <Td className="text-right">
                  {!readOnly && (
                    <Button
                      size="sm"
                      variant="ghost-danger"
                      icon="trash"
                      aria-label="Bedarf löschen"
                      title="Bedarf löschen"
                      disabled={busy}
                      onClick={() => window.confirm('Soll dieser Bedarf gelöscht werden?') && remove.mutate(requirement)}
                    />
                  )}
                </Td>
              </Tr>
            ))}
            {newRow !== null && (
              <Tr plain tone="changed">
                <Td>{functionSelect(newRow.functionId === '' ? null : newRow.functionId, (functionId) => setNewRow({ ...newRow, functionId: functionId ?? '' }), 'Fähigkeit (neu)')}</Td>
                <Td>{licenseSelect(Number(newRow.licenseTypeNumber), (number) => setNewRow({ ...newRow, licenseTypeNumber: String(number) }), 'Bewilligung (neu)')}</Td>
                <Td numeric>
                  <NumberInput
                    aria-label="Menge (neu)"
                    className="w-20"
                    disabled={disabled}
                    value={newRow.quantity}
                    onChange={(event) => setNewRow({ ...newRow, quantity: event.target.value })}
                    onKeyDown={(event) => {
                      if (event.key === 'Enter') {
                        event.preventDefault()
                        addNew()
                      }
                    }}
                  />
                </Td>
                <Td className="text-right">
                  <span className="inline-flex gap-1">
                    <Button size="sm" variant="primary" disabled={disabled} onClick={addNew}>
                      {add.isPending ? 'Speichert …' : 'Hinzufügen'}
                    </Button>
                    <Button size="sm" variant="ghost" icon="close" aria-label="Neuen Bedarf verwerfen" title="Verwerfen" disabled={busy} onClick={() => setNewRow(null)} />
                  </span>
                </Td>
              </Tr>
            )}
          </tbody>
        </Table>
        {requirementsQuery.isLoading && (
          <ListMessage loading dense>
            Lädt …
          </ListMessage>
        )}
        {!requirementsQuery.isLoading && !requirementsQuery.error && requirements.length === 0 && newRow === null && <ListMessage dense>Kein Bedarf erfasst.</ListMessage>}
      </div>
    </section>
  )
}
