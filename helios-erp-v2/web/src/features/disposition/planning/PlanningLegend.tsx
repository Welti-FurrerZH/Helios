import type { ReactNode } from 'react'
import { cx, PaneTitle, Section, SidePane } from '../../../components/ui'
import { bandClass, bandLegend, overviewColumnClass, taskBarClass } from './planningModel'

// Legende links (Original: Gruppen «Auftrag», «Ressource», «Übersicht», Planning.resolved.xml:188-229);
// ein- und ausblendbar über «Ansicht». Die Stufen der Gruppe «Ressource» sind zugleich die Grenzen
// der Einfärbung (R-32). Die 17 fest eingetragenen Funktionen der Gruppe «Übersicht» entfallen: Die
// Spalten der Übersicht entstehen aus den Daten.

function Entry({ swatch, title, children }: { swatch: string; title?: string; children: ReactNode }) {
  return (
    <li title={title} className="flex min-w-0 items-center gap-2 py-0.5 text-sm text-ink">
      <span aria-hidden="true" className={cx('size-4 shrink-0 rounded-sm', swatch)} />
      <span className="truncate">{children}</span>
    </li>
  )
}

export function PlanningLegend() {
  return (
    <SidePane as="aside" scroll padded aria-label="Legende" className="w-44">
      <PaneTitle level={3}>Legende</PaneTitle>
      <Section title="Auftrag" level={4}>
        <ul>
          <Entry swatch={cx('border', taskBarClass(false))}>Tagesauftrag</Entry>
          <Entry swatch={cx('border', taskBarClass(true))}>Disponiert</Entry>
        </ul>
      </Section>
      <Section title="Ressource" level={4} className="mt-3">
        <ul>
          {bandLegend.map((entry) => (
            <Entry key={entry.band} swatch={bandClass(entry.band)} title={entry.title}>
              {entry.label}
            </Entry>
          ))}
        </ul>
      </Section>
      <Section title="Übersicht" level={4} className="mt-3">
        <ul>
          <Entry swatch={cx('border border-line-strong', overviewColumnClass('persons'))}>Personen</Entry>
          <Entry swatch={cx('border border-line-strong', overviewColumnClass('function'))}>Funktion</Entry>
          <Entry swatch={cx('border border-line-strong', overviewColumnClass('vehicles'))}>Fahrzeuge</Entry>
        </ul>
      </Section>
    </SidePane>
  )
}
