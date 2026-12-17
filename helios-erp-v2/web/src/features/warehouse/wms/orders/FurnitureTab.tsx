import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { type JSX, type KeyboardEvent, useRef, useState } from 'react'
import { Banner, Button, FieldHint, ListMessage, NumberInput, Select, Table, TableHead, Td, TextInput, Th, Tr } from '../../../../components/ui'
import { useAuth } from '../../../auth/authContext'
import type { PositionTabProps } from '../../../order/orders/extensions'
import { WmsItemPicker } from '../shared/WmsItemPicker'
import { formatWmsMoney, formatWmsQuantity } from '../shared/wmsFormat'
import {
  lineTypeName,
  scannerStateText,
  type WmsLineChange,
  type WmsLineInput,
  wmsLineTypeOptions,
  wmsOrderApi,
  wmsOrderLimits,
  type WmsTaskLineView,
  wmsTaskQueryKey,
} from './wmsOrderApi'
import { availableCell, type FurnitureDraft, furnitureCommit, furnitureDraftOf } from './wmsOrderRules'

// Unterreiter «Möbel» der Etappe in der Maske «Auftrag» (Entwurf Teil 2 2.7, 2.12, 4.6 WR-M40 bis
// WR-M46, 5.6; Original `WCTX/Order:1877-1935`): die Kundenartikel-Zeilen der Etappe mit Menge,
// Verfügbar, Preis, Gesamt, Liefermenge, Raum und Auftragstyp. Ändern nur, solange die Etappe
// bearbeitbar ist (Status 15 bis 24) und der Scanner sie nicht bearbeitet; die Zeile wird beim
// Verlassen der Zeile oder mit der Eingabetaste gespeichert. Die Zeilen werden nicht fakturiert.

/** Recht zum Ändern (Entwurf 3.5: Reiter «Möbel» mit `order.orders.edit`). */
const editPermission = 'order.orders.edit'

/** Die Auswahl der Kundenartikel liest über die Route der Kundenartikel (`WmsPermissions.ItemsView`). */
const itemsViewPermission = 'warehouse.wms.items.view'

const messageOf = (failure: unknown) => (failure instanceof Error ? failure.message : 'Der Aufruf ist gescheitert.')

export function FurnitureTab({ orderId, taskId, readOnly }: PositionTabProps): JSX.Element {
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  const taskQuery = useQuery({ queryKey: wmsTaskQueryKey(taskId), queryFn: () => wmsOrderApi.task(taskId) })
  const [drafts, setDrafts] = useState<Record<string, FurnitureDraft>>({})
  const [pickerOpen, setPickerOpen] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  /** Gesendete, noch nicht bestätigte Eingabe je Zeile: dieselbe Eingabe wird nicht ein zweites Mal gesendet. */
  const sent = useRef(new Map<string, WmsLineInput>())

  const save = useMutation({
    mutationFn: (changes: WmsLineChange[]) => wmsOrderApi.saveLines(taskId, changes),
    onSettled: (_result, _error, changes) => {
      for (const change of changes) {
        if (change.lineId !== null) {
          sent.current.delete(change.lineId)
        }
      }
    },
    onSuccess: (_result, changes) => {
      setFailure(null)
      setDrafts((current) => {
        const next = { ...current }
        for (const change of changes) {
          if (change.lineId !== null) {
            delete next[change.lineId]
          }
        }
        return next
      })
      void queryClient.invalidateQueries({ queryKey: wmsTaskQueryKey(taskId) })
    },
    onError: (error) => setFailure(messageOf(error)),
  })

  const data = taskQuery.data
  if (taskQuery.isLoading) {
    return (
      <ListMessage loading dense>
        Lädt …
      </ListMessage>
    )
  }
  if (taskQuery.error) {
    return <Banner tone="error">{messageOf(taskQuery.error)}</Banner>
  }
  if (data === null || data === undefined) {
    return <ListMessage dense>Die Etappe gehört zu keinem Lagerauftrag.</ListMessage>
  }

  const { task } = data
  const lines = data.lines.map((entry) => entry.line)
  const editableStatus = task.status >= 15 && task.status <= 24
  const lockedByScanner = task.lockedByName !== null
  const canEdit = !readOnly && hasPermission(editPermission) && editableStatus && !lockedByScanner && !task.isDeleted
  const canPick = hasPermission(itemsViewPermission)
  const busy = save.isPending
  const readOnlyReason = lockedByScanner
    ? `In Bearbeitung durch ${task.lockedByName ?? ''} am Scanner; die Zeilen lassen sich nur lesen.`
    : !editableStatus
      ? 'Die Etappe ist nicht mehr bearbeitbar; die Zeilen lassen sich nur lesen.'
      : null

  const draftFor = (line: WmsTaskLineView) => drafts[line.lineId] ?? furnitureDraftOf(line)
  const setDraft = (line: WmsTaskLineView, change: Partial<FurnitureDraft>) =>
    setDrafts((current) => ({ ...current, [line.lineId]: { ...(current[line.lineId] ?? furnitureDraftOf(line)), ...change } }))

  /**
   * Speichert die Zeile, wenn sich etwas geändert hat und dieselbe Eingabe nicht schon unterwegs ist; ungültige
   * Eingaben bleiben stehen und werden genannt. Die Dauer des Portals geht unverändert zurück.
   */
  const commit = (line: WmsTaskLineView, override?: Partial<FurnitureDraft>) => {
    const result = furnitureCommit(line, { ...draftFor(line), ...override }, sent.current.get(line.lineId))
    if (result.kind === 'invalid') {
      setFailure(result.message)
      return
    }
    if (result.kind === 'unchanged') {
      return
    }
    sent.current.set(line.lineId, result.input)
    save.mutate([{ lineId: line.lineId, line: result.input, remove: false }])
  }

  const onEnter = (line: WmsTaskLineView) => (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'Enter') {
      event.preventDefault()
      commit(line)
    }
  }

  const remove = (line: WmsTaskLineView) => {
    if (!window.confirm(`Zeile «${line.itemNumber} ${line.itemName}» entfernen?`)) {
      return
    }
    save.mutate([{ lineId: line.lineId, line: null, remove: true }])
  }

  const add = (itemId: string) => {
    setPickerOpen(false)
    save.mutate([{ lineId: null, line: { itemId, quantity: 1, lineTypeNumber: wmsLineTypeOptions[0]?.number ?? 1, room: '', unitPrice: 0, duration: null }, remove: false }])
  }

  const total = lines.reduce((sum, line) => sum + line.quantity * line.unitPrice, 0)

  return (
    <section aria-label="Möbel" className="min-w-0" data-order-id={orderId}>
      <div className="flex flex-wrap items-center gap-x-3 gap-y-2 py-2">
        <Button
          size="sm"
          icon="plus"
          disabled={!canEdit || !canPick || busy}
          title={canPick ? 'Kundenartikel des Lagerkunden wählen' : 'Die Auswahl braucht das Recht «Kundenartikel – Anzeigen».'}
          onClick={() => setPickerOpen(true)}
        >
          Auswahl
        </Button>
        <span className="min-w-0 truncate text-sm text-ink-muted" title={`Lagerkunde: ${task.clientName} · Scanner: ${scannerStateText(task, lines)}`}>
          {`Lagerkunde: ${task.clientName} · Scanner: ${scannerStateText(task, lines)}`}
        </span>
      </div>

      {readOnlyReason !== null && <FieldHint className="mt-0 mb-2">{readOnlyReason}</FieldHint>}
      {failure !== null && (
        <Banner tone="error" card className="mb-2">
          {failure}
        </Banner>
      )}

      <div className="overflow-x-auto">
        <Table dense singleLine className="min-w-[58rem]">
          <TableHead sticky={false}>
            <tr>
              <Th className="min-w-[200px]">Artikel</Th>
              <Th numeric className="w-20">
                Menge
              </Th>
              <Th numeric className="w-20" title="Bestand minus Reservierung der anderen Aufträge">
                Verfügbar
              </Th>
              <Th numeric className="w-24">
                Preis
              </Th>
              <Th numeric className="w-24">
                Gesamt
              </Th>
              <Th numeric className="w-20">
                Liefermenge
              </Th>
              <Th className="w-28">Raum</Th>
              <Th className="w-32">Auftragstyp</Th>
              {canEdit && (
                <Th className="w-12">
                  <span className="sr-only">Entfernen</span>
                </Th>
              )}
            </tr>
          </TableHead>
          <tbody>
            {lines.map((line) => {
              const draft = draftFor(line)
              const available = availableCell(line)
              const known = wmsLineTypeOptions.some((entry) => entry.number === draft.lineTypeNumber)
              return (
                <Tr
                  key={line.lineId}
                  plain
                  tone={drafts[line.lineId] !== undefined ? 'changed' : undefined}
                  onBlur={(event) => {
                    // Gespeichert wird beim Verlassen der Zeile (wie die Positionen), nicht je Feld.
                    if (canEdit && !event.currentTarget.contains(event.relatedTarget as Node | null)) {
                      commit(line)
                    }
                  }}
                >
                  <Td title={`${line.itemNumber} ${line.itemName}`}>
                    <span className="tabular-nums">{line.itemNumber}</span> {line.itemName}
                  </Td>
                  <Td numeric>
                    {canEdit ? (
                      <NumberInput
                        aria-label={`Menge ${line.itemNumber}`}
                        className="min-h-7 py-0.5 text-right"
                        value={draft.quantity}
                        disabled={busy}
                        onChange={(event) => setDraft(line, { quantity: event.target.value })}
                        onKeyDown={onEnter(line)}
                      />
                    ) : (
                      formatWmsQuantity(line.quantity)
                    )}
                  </Td>
                  <Td numeric muted title={available.title}>
                    {available.text}
                  </Td>
                  <Td numeric>
                    {canEdit ? (
                      <NumberInput
                        aria-label={`Preis ${line.itemNumber}`}
                        className="min-h-7 py-0.5 text-right"
                        value={draft.unitPrice}
                        disabled={busy}
                        onChange={(event) => setDraft(line, { unitPrice: event.target.value })}
                        onKeyDown={onEnter(line)}
                      />
                    ) : (
                      formatWmsMoney(line.unitPrice)
                    )}
                  </Td>
                  <Td numeric>{formatWmsMoney(line.quantity * line.unitPrice)}</Td>
                  <Td numeric muted>
                    {formatWmsQuantity(line.deliveredQuantity)}
                  </Td>
                  <Td>
                    {canEdit ? (
                      <TextInput
                        aria-label={`Raum ${line.itemNumber}`}
                        className="min-h-7 py-0.5"
                        maxLength={wmsOrderLimits.roomMaxLength}
                        value={draft.room}
                        disabled={busy}
                        onChange={(event) => setDraft(line, { room: event.target.value })}
                        onKeyDown={onEnter(line)}
                      />
                    ) : (
                      <span title={line.room}>{line.room}</span>
                    )}
                  </Td>
                  <Td>
                    {canEdit ? (
                      <Select
                        aria-label={`Auftragstyp ${line.itemNumber}`}
                        className="min-h-7 py-0.5"
                        value={draft.lineTypeNumber}
                        disabled={busy}
                        onChange={(event) => {
                          const lineTypeNumber = Number(event.target.value)
                          setDraft(line, { lineTypeNumber })
                          commit(line, { lineTypeNumber })
                        }}
                      >
                        {!known && <option value={draft.lineTypeNumber}>{lineTypeName(draft.lineTypeNumber)}</option>}
                        {wmsLineTypeOptions.map((entry) => (
                          <option key={entry.number} value={entry.number}>
                            {entry.name}
                          </option>
                        ))}
                      </Select>
                    ) : (
                      lineTypeName(line.lineTypeNumber)
                    )}
                  </Td>
                  {canEdit && (
                    <Td className="text-right">
                      <Button
                        size="sm"
                        variant="ghost-danger"
                        icon="trash"
                        aria-label={`Zeile ${line.itemNumber} entfernen`}
                        title={line.deliveredQuantity > 0 ? 'Geliefert: die Zeile bleibt.' : 'Zeile entfernen'}
                        disabled={busy || line.deliveredQuantity > 0}
                        onClick={() => remove(line)}
                      />
                    </Td>
                  )}
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {lines.length === 0 && <ListMessage dense>Keine Kundenartikel in dieser Bestellung.</ListMessage>}
      </div>
      <div className="flex items-center justify-between gap-3 pt-2 text-xs text-ink-subtle">
        <span>nicht fakturiert – Preis und Gesamt sind Angaben zur Abrechnung des Lagerkunden</span>
        <span className="tabular-nums">{`Gesamt ${formatWmsMoney(total)}`}</span>
      </div>

      <WmsItemPicker clientId={task.clientId} open={pickerOpen && canPick} onPick={(item) => add(item.id)} onClose={() => setPickerOpen(false)} />
    </section>
  )
}
