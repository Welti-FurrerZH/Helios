import { Button, cx, PaneTitle, Section, SidePane } from '../../../components/ui'
import { hatchClass } from '../timeline'
import { absenceTone, outsideJobTone, resourceToneOrder, resourceTones, taskToneOrder, taskTones, type ToneEntry, transferToneOrder, transferTones } from './boardColors'

// «Legende» links (Scheduling.resolved.xml:506-556), ein- und ausblendbar: Gruppen Auftrag, Status
// Mobiletransfer, Ressource, Ausfälle (Mitarbeiter), Ausfälle (Fahrzeug). Jeder Eintrag nennt Kürzel
// und Text; die Farbe ist nie das einzige Merkmal. Die Ausfallarten kommen aus den Typen 1024 und 1155.

export interface LegendLeaveType {
  number: number
  abbreviation: string
  name: string
}

export interface BoardLegendProps {
  open: boolean
  onToggle: () => void
  employeeLeaveTypes: readonly LegendLeaveType[]
  vehicleLeaveTypes: readonly LegendLeaveType[]
}

function Entry({ tone, code, label, hatched = false }: { tone: string; code: string; label: string; hatched?: boolean }) {
  return (
    <li className="flex items-center gap-2 py-0.5 text-xs">
      <span aria-hidden="true" className={cx('flex h-4.5 w-9 shrink-0 items-center justify-center rounded-sm border font-semibold', tone, hatched && hatchClass)}>
        {code}
      </span>
      <span className="truncate text-ink">{label}</span>
    </li>
  )
}

const entriesOf = (order: readonly number[], tones: Record<number, ToneEntry>) =>
  order.flatMap((value) => {
    const tone = tones[value]
    return tone === undefined ? [] : [<Entry key={value} tone={tone.className} code={tone.code} label={tone.label} />]
  })

function LeaveEntries({ types }: { types: readonly LegendLeaveType[] }) {
  return (
    <ul>
      {types.map((type) => (
        <Entry key={type.number} tone={absenceTone.className} code={type.abbreviation !== '' ? type.abbreviation.slice(0, 4) : '–'} label={type.name} />
      ))}
      {types.length === 0 && <Entry tone={absenceTone.className} code="…" label={absenceTone.label} />}
      <Entry tone={outsideJobTone.className} code={outsideJobTone.code} label={outsideJobTone.label} />
    </ul>
  )
}

export function BoardLegend({ open, onToggle, employeeLeaveTypes, vehicleLeaveTypes }: BoardLegendProps) {
  if (!open) {
    return (
      <SidePane as="aside" aria-label="Legende" className="w-8">
        <div className="flex flex-col items-center py-1.5">
          <Button variant="ghost" size="sm" icon="chevronRight" title="Legende einblenden" aria-label="Legende einblenden" aria-expanded={false} onClick={onToggle} />
          <span aria-hidden="true" className="mt-2 text-xs font-semibold text-ink-subtle [writing-mode:vertical-rl]">
            Legende
          </span>
        </div>
      </SidePane>
    )
  }
  return (
    <SidePane as="aside" aria-label="Legende" className="w-44">
      <div className="flex shrink-0 items-center justify-between border-b border-line py-1.5 pl-3 pr-1.5">
        <PaneTitle className="mb-0">Legende</PaneTitle>
        <Button variant="ghost" size="sm" icon="chevronLeft" title="Legende ausblenden" aria-label="Legende ausblenden" aria-expanded={true} onClick={onToggle} />
      </div>
      <div className="min-h-0 flex-1 space-y-3 overflow-auto px-3 py-2.5">
        <Section title="Auftrag">
          <ul>
            {taskToneOrder.map((value) => (
              <Entry key={value} tone={taskTones[value].className} code={taskTones[value].code} label={taskTones[value].label} />
            ))}
            <Entry tone="border-line-strong bg-surface text-ink-muted" code="" label="Wunsch (schraffiert)" hatched />
          </ul>
        </Section>
        <Section title="Status Mobiletransfer">
          <ul>{entriesOf(transferToneOrder, transferTones)}</ul>
        </Section>
        <Section title="Ressource">
          <ul>
            {entriesOf(resourceToneOrder, resourceTones)}
            <Entry tone={absenceTone.className} code="…" label={absenceTone.label} />
          </ul>
        </Section>
        <Section title="Ausfälle (Mitarbeiter)">
          <LeaveEntries types={employeeLeaveTypes} />
        </Section>
        <Section title="Ausfälle (Fahrzeug)">
          <LeaveEntries types={vehicleLeaveTypes} />
        </Section>
      </div>
    </SidePane>
  )
}
