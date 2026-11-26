import type { ReactNode } from 'react'
import { Button, NumberInput, SectionTitle } from '../../../components/ui'
import { formatMoney } from './invoiceDrafts'
import type { InvoiceTotals } from './invoiceTypes'

// Gruppe «Betrag» links oben (Original `gbxAmount`, XI:1037-1080, `dock="top"` mit 210 px: Sie steht
// in `Panel1.Controls` nach `gbxOrder` und dockt darum zuerst, also oben; «Auftrag» füllt den Rest).
// Je in Haus- und Fremdwährung «Nettobetrag», «Rabattbetrag», «MwSt.-Betrag», «Gesamtbetrag»,
// «Rundung», Akonto (die Beschriftung ist wie im Original die Schaltfläche «Akonto»), «Ausstehend».
// Die Fremdwährungsspalte steht nur bei einer Rechnung in Fremdwährung. Gerechnet wird nur auf dem
// Server (Entwurf 5.3); das Akonto in der nicht eingegebenen Währung schreibt die Maske nach jeder
// Rechnung aus dem Ergebnis zurück (R-51, `applyCalculation`).
//
// Breiten bei 320 px Spalte: Beschriftung Rest (≥ 96 px), je Währung 88 px.

interface Props {
  totals: InvoiceTotals
  homeCode: string
  foreignCode: string
  showForeign: boolean
  /** Eingaben «Akonto» (Text). */
  advanceAmount: string
  advanceAmountForeign: string
  /** Akonto aus gewählten Akontorechnungen: nur über den Dialog änderbar (R-52). */
  advanceFromInvoices: boolean
  disabled: boolean
  /** Der Server rechnet gerade. */
  calculating: boolean
  onAdvanceChange: (currency: 'home' | 'foreign', text: string) => void
  onOpenAdvances: () => void
  /** Ohne Dossier oder Kunde gibt es keine Akontorechnungen zur Wahl. */
  advancesAvailable: boolean
}

const grid = 'grid items-center gap-x-2 gap-y-1'

export function InvoiceTotalsPanel(props: Props) {
  const { totals, homeCode, foreignCode, showForeign } = props
  const columns = showForeign ? 'grid-cols-[minmax(0,1fr)_5.5rem_5.5rem]' : 'grid-cols-[minmax(0,1fr)_7rem]'

  const row = (label: string, home: number, foreign: number | null) => (
    <>
      <span className="truncate text-sm text-ink-muted">{label}</span>
      <span className="text-right text-sm text-ink tabular-nums">{formatMoney(home)}</span>
      {showForeign && <span className="text-right text-sm text-ink tabular-nums">{foreign === null ? '' : formatMoney(foreign)}</span>}
    </>
  )

  const strong = (label: string, home: number, foreign: number): ReactNode => (
    <>
      <span className="truncate text-sm font-semibold text-ink">{label}</span>
      <span className="text-right text-sm font-semibold text-ink tabular-nums">{formatMoney(home)}</span>
      {showForeign && <span className="text-right text-sm font-semibold text-ink tabular-nums">{formatMoney(foreign)}</span>}
    </>
  )

  const advanceTitle = props.advanceFromInvoices ? 'Summe der gewählten Akontorechnungen; ändern über «Akonto»' : undefined

  return (
    <section aria-label="Betrag" aria-busy={props.calculating} className="shrink-0 border-b border-line px-4 pt-3 pb-3">
      <SectionTitle level={2} rule={false} className="mb-1" addon={props.calculating ? <span className="text-xs font-normal normal-case text-ink-subtle">rechnet …</span> : undefined}>
        Betrag
      </SectionTitle>
      <div className={`${grid} ${columns}`}>
        <span />
        <span className="text-right text-xs font-semibold text-ink-muted">{homeCode}</span>
        {showForeign && <span className="text-right text-xs font-semibold text-ink-muted">{foreignCode}</span>}
        {row('Nettobetrag', totals.netAmount, totals.netAmountForeign)}
        {row('Rabattbetrag', totals.discountAmount, totals.discountAmountForeign)}
        {row('MwSt.-Betrag', totals.vatAmount, totals.vatAmountForeign)}
        {strong('Gesamtbetrag', totals.grossAmount, totals.grossAmountForeign)}
        {row('Rundung', totals.roundingDifference, null)}
        <span className="min-w-0">
          <Button size="sm" onClick={props.onOpenAdvances} disabled={props.disabled || !props.advancesAvailable} title="Frühere Akontorechnungen anrechnen">
            Akonto
          </Button>
        </span>
        <NumberInput
          aria-label={`Akonto ${homeCode}`}
          title={advanceTitle}
          disabled={props.disabled}
          readOnly={props.advanceFromInvoices}
          value={props.advanceAmount}
          onChange={(event) => props.onAdvanceChange('home', event.target.value)}
        />
        {showForeign && (
          <NumberInput
            aria-label={`Akonto ${foreignCode}`}
            title={advanceTitle}
            disabled={props.disabled}
            readOnly={props.advanceFromInvoices}
            value={props.advanceAmountForeign}
            onChange={(event) => props.onAdvanceChange('foreign', event.target.value)}
          />
        )}
        {strong('Ausstehend', totals.payableAmount, totals.payableAmountForeign)}
      </div>
    </section>
  )
}
