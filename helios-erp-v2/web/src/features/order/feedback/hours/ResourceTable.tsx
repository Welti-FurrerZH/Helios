import { type KeyboardEvent, useMemo } from 'react'
import { Badge, Icon, NumberInput, Select, Table, TableHead, Td, TextInput, Th, Tr } from '../../../../components/ui'
import type { ResourceFunctionOption } from '../../../employee/functions/resourceFunctionApi'
import { feedbackOrigins } from '../feedbackApi'
import { formatQuantity } from '../feedbackFormat'
import { choiceValue, type ResourceChoice } from './feedbackResources'
import { parseRow, type ResourceRowDraft, rowCounts, type RowField, rowLock, rowWillBeRemoved } from './taskDrafts'

// Tabelle der Ist-Zeilen einer Etappe im Reiter «Arbeitszeiten» (Original: Reiter «Mitarbeiter» und
// «Fahrzeug» der Maske «Auftragsrückmeldung», PostOrder.resolved.xml:641-762; Entwurf Rückmeldung 2.5):
// Mitarbeiter bzw. Fahrzeug, Funktion, Stunden, Pause (nur Anzeige) bzw. Km, Datum von/bis, Zeit von/bis.
// Die Tab-Reihenfolge folgt den Spalten wie im Original. Enter übernimmt das Feld und geht in dieselbe
// Spalte der nächsten Zeile; Daten und Zeiten lassen sich ohne Trennzeichen tippen («2511», «730»).
// Gesperrte Zeilen (verrechnet, an den Lohn übertragen) sind lesbar und tragen ein Kennzeichen (RF-45).

interface Props {
  idPrefix: string
  variant: 'person' | 'vehicle'
  rows: readonly ResourceRowDraft[]
  selectedKey: string | null
  /** Die ganze Etappe ist nicht änderbar (nur Lesen, verrechnet, nicht rückmeldbar): der Grund; sonst `null`. */
  lock: string | null
  busy: boolean
  invalidKeys: ReadonlySet<string>
  /** Zeilen mit ungespeicherter Eingabe. */
  changedKeys: ReadonlySet<string>
  choices: readonly ResourceChoice[]
  functions: readonly ResourceFunctionOption[]
  resourceLabel: (kind: number, id: string) => string
  onSelect: (key: string) => void
  onChange: (key: string, change: Partial<ResourceRowDraft>) => void
  onCommit: (key: string, field: RowField) => void
}

/** `id` des Auswahlfelds der Ressource einer Zeile (für den Zeiger nach «Neu»). */
export const resourceFieldId = (idPrefix: string, index: number): string => `${idPrefix}-resource-${index}`

export function ResourceTable({ idPrefix, variant, rows, selectedKey, lock, busy, invalidKeys, changedKeys, choices, functions, resourceLabel, onSelect, onChange, onCommit }: Props) {
  const person = variant === 'person'
  const noun = person ? 'Mitarbeiter' : 'Fahrzeug'

  const { choiceOptions, choiceByValue } = useMemo(() => {
    const groups = new Map<string, ResourceChoice[]>()
    for (const choice of choices) {
      if (choice.isActive) {
        const group = groups.get(choice.group)
        if (group === undefined) {
          groups.set(choice.group, [choice])
        } else {
          group.push(choice)
        }
      }
    }
    return {
      choiceByValue: new Map(choices.map((choice) => [choice.value, choice])),
      choiceOptions: [...groups.entries()].map(([group, entries]) => (
        <optgroup key={group} label={group}>
          {entries.map((entry) => (
            <option key={entry.value} value={entry.value}>
              {entry.label}
            </option>
          ))}
        </optgroup>
      )),
    }
  }, [choices])

  const { functionOptions, functionById } = useMemo(
    () => ({
      functionById: new Map(functions.map((entry) => [entry.id, entry])),
      functionOptions: functions
        .filter((entry) => entry.isActive)
        .map((entry) => (
          <option key={entry.id} value={entry.id}>
            {entry.name}
          </option>
        )),
    }),
    [functions],
  )

  const fieldId = (field: RowField, index: number) => `${idPrefix}-${field}-${index}`

  /** Zeiger in dasselbe Feld der nächsten (oder vorigen) Zeile, die sich ändern lässt. */
  const focusNext = (field: RowField, index: number, step: 1 | -1) => {
    for (let next = index + step; next >= 0 && next < rows.length; next += step) {
      const target = document.getElementById(fieldId(field, next))
      if (target instanceof HTMLInputElement && !target.disabled) {
        target.focus()
        target.select()
        return
      }
    }
  }

  const onKeyDown = (row: ResourceRowDraft, index: number, field: RowField) => (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'Enter') {
      event.preventDefault()
      onCommit(row.key, field)
      focusNext(field, index, event.shiftKey ? -1 : 1)
    }
  }

  return (
    <Table dense singleLine className={person ? 'min-w-[68rem]' : 'min-w-[70rem]'}>
      <TableHead>
        <tr>
          <Th>{noun}</Th>
          <Th className="w-44">Funktion</Th>
          <Th numeric className="w-20">
            Stunden
          </Th>
          {person ? (
            <Th numeric className="w-16">
              Pause
            </Th>
          ) : (
            <Th numeric className="w-24">
              Km
            </Th>
          )}
          <Th className="w-28">Datum von</Th>
          <Th className="w-28">Datum bis</Th>
          <Th className="w-20">Zeit von</Th>
          <Th className="w-20">Zeit bis</Th>
          <Th className="w-40">
            <span className="sr-only">Kennzeichen</span>
          </Th>
        </tr>
      </TableHead>
      <tbody>
        {rows.map((row, index) => {
          const ownLock = rowLock(row)
          const reason = ownLock ?? lock
          const disabled = reason !== null || busy
          const parsed = parseRow(row)
          const counts = rowCounts(row)
          const label = resourceLabel(row.resourceKind, row.resourceId)
          const value = choiceValue(row.resourceKind, row.resourceId)
          const choice = choiceByValue.get(value)
          // Die gespeicherte Ressource bleibt beschriftet, auch wenn sie nicht (mehr) zur Wahl steht.
          const extraOption = value !== '' && (disabled || choice === undefined || !choice.isActive)
          const knownFunction = functionById.get(row.functionId)
          const extraFunction = row.functionId !== '' && (knownFunction === undefined || !knownFunction.isActive)
          const resourceMissing = row.resourceId === '' && counts
          const flagged = invalidKeys.has(row.key)
          const changed = changedKeys.has(row.key)
          const removing = rowWillBeRemoved(row)

          const text = (field: 'dateFrom' | 'dateTo' | 'timeFrom' | 'timeTo', title: string, placeholder: string) => (
            <Td>
              <TextInput
                id={fieldId(field, index)}
                aria-label={`${title} ${label}`}
                className="tabular-nums"
                inputMode="numeric"
                autoComplete="off"
                placeholder={placeholder}
                title={reason ?? undefined}
                invalid={!parsed[field].valid}
                disabled={disabled}
                value={row[field]}
                onChange={(event) => onChange(row.key, { [field]: event.target.value })}
                onBlur={() => onCommit(row.key, field)}
                onKeyDown={onKeyDown(row, index, field)}
              />
            </Td>
          )

          const number = (field: 'hours' | 'kilometres', title: string) => (
            <Td numeric>
              <NumberInput
                id={fieldId(field, index)}
                aria-label={`${title} ${label}`}
                title={reason ?? undefined}
                invalid={!parsed[field].valid}
                disabled={disabled}
                value={row[field]}
                onChange={(event) => onChange(row.key, { [field]: event.target.value })}
                onBlur={() => onCommit(row.key, field)}
                onKeyDown={onKeyDown(row, index, field)}
              />
            </Td>
          )

          return (
            <Tr
              key={row.key}
              plain
              selected={row.key === selectedKey}
              muted={ownLock !== null}
              tone={flagged ? 'invalid' : changed ? 'changed' : undefined}
              title={ownLock ?? undefined}
              onClick={() => onSelect(row.key)}
              onFocus={() => onSelect(row.key)}
            >
              <Td>
                <Select
                  id={resourceFieldId(idPrefix, index)}
                  aria-label={`${noun} der Zeile ${index + 1}`}
                  className="max-w-96"
                  title={reason ?? undefined}
                  invalid={resourceMissing}
                  disabled={disabled}
                  value={value}
                  onChange={(event) => {
                    const picked = choiceByValue.get(event.target.value)
                    if (picked === undefined) {
                      onChange(row.key, { resourceId: '' })
                      return
                    }
                    // Trägt die Ressource genau eine Funktion (Fahrzeugtyp), wird sie vorgeschlagen.
                    const suggested = picked.functionId !== null && functionById.get(picked.functionId)?.isActive === true ? picked.functionId : ''
                    onChange(row.key, { resourceKind: picked.kind, resourceId: picked.id, functionId: row.functionId !== '' ? row.functionId : suggested })
                  }}
                >
                  <option value="">{person ? '(Mitarbeiter wählen)' : '(Fahrzeug wählen)'}</option>
                  {extraOption && <option value={value}>{label}</option>}
                  {!disabled && choiceOptions}
                </Select>
              </Td>
              <Td>
                <Select
                  aria-label={`Funktion ${label}`}
                  title={reason ?? (row.functionId === '' && counts ? 'Ohne Funktion nicht verrechenbar' : undefined)}
                  disabled={disabled}
                  value={row.functionId}
                  onChange={(event) => onChange(row.key, { functionId: event.target.value })}
                >
                  <option value="">(ohne Funktion)</option>
                  {extraFunction && <option value={row.functionId}>{knownFunction === undefined ? '(nicht mehr vorhanden)' : `${knownFunction.name} (inaktiv)`}</option>}
                  {!disabled && functionOptions}
                </Select>
              </Td>
              {number('hours', 'Stunden')}
              {person ? <Td numeric>{row.breakHours > 0 ? formatQuantity(row.breakHours) : ''}</Td> : number('kilometres', 'Km')}
              {text('dateFrom', 'Datum von', 'TT.MM.JJJJ')}
              {text('dateTo', 'Datum bis', 'TT.MM.JJJJ')}
              {text('timeFrom', 'Zeit von', 'HH:MM')}
              {text('timeTo', 'Zeit bis', 'HH:MM')}
              <Td>
                <span className="flex items-center gap-1 overflow-hidden">
                  {row.isInvoiced && (
                    <Badge title={ownLock ?? undefined}>
                      <Icon name="lock" size={12} className="mr-1" />
                      verrechnet
                    </Badge>
                  )}
                  {row.isPayrollTransferred && (
                    <Badge title={ownLock ?? undefined}>
                      <Icon name="lock" size={12} className="mr-1" />
                      Lohn übertragen
                    </Badge>
                  )}
                  {row.source === 'new' && <Badge tone="info">neu</Badge>}
                  {row.source === 'proposal' && !counts && <Badge title="Vorschlag aus der Disposition; gespeichert wird er mit Stunden oder Kilometern.">Vorschlag</Badge>}
                  {row.source !== 'new' && changed && !removing && <Badge tone="warning">ungespeichert</Badge>}
                  {removing && (
                    <Badge tone={changed ? 'danger' : 'neutral'} title="Ohne Stunden und Kilometer entfällt die Zeile beim nächsten Speichern der Etappe.">
                      {changed ? 'entfällt' : 'ohne Stunden'}
                    </Badge>
                  )}
                  {row.origin === feedbackOrigins.interface && ownLock === null && <Badge title="Von der Schnittstelle (Tablet) gemeldet.">Tablet</Badge>}
                </span>
              </Td>
            </Tr>
          )
        })}
      </tbody>
    </Table>
  )
}
