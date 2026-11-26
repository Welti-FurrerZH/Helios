import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Banner, Button, Card, Checkbox, Dialog, DialogActions, ListMessage, SectionTitle, Table, TableHead, Td, Th, Tr } from '../../../components/ui'
import { formatDate } from '../../../lib/format'
import { invoiceApi, invoiceAdvancesQueryKey, invoiceFailure } from './invoiceApi'
import { formatMoney } from './invoiceDrafts'
import type { AdvanceInvoice } from './invoiceTypes'

// Dialog «Akonto» (Original `dlgSelectAkonto`, XI:864-903; R-52): die definitiven Akontorechnungen
// desselben Dossiers und Kunden mit Gesamtbetrag, dem auf anderen Rechnungen schon angerechneten
// Betrag und dem Rest. Die gewählten Reste ergeben das Akonto dieser Rechnung. «bezahlt» und «Letzte
// Zahlung» des Originals entfallen: Zahlungen führt Abacus (R-53, D-Inv-09); an ihrer Stelle steht
// «angerechnet».
//
// Nachzug N1: Lautet die Rechnung auf eine Fremdwährung, zeigt der Dialog die Beträge in der
// Rechnungswährung, wie der Server den Abzug rechnet (R-51, betraege/B4): Trägt die Akontorechnung
// dieselbe Währung, gilt ihr Rest in dieser Währung, sonst der Betrag in Hauswährung zum Kurs der
// Rechnung. Bei übernommenen Akontorechnungen ist «angerechnet» geschätzt (uebernahme/B3): Vermerk.

export interface ChosenAdvance {
  advanceInvoiceId: string
  amount: number
  number: number | null
}

interface Props {
  dossierId: string
  customerId: string
  /** Die eigene Rechnung, falls gespeichert. */
  invoiceId: string | null
  chosen: readonly ChosenAdvance[]
  homeCode: string
  /** Die Rechnung lautet auf eine Fremdwährung: Beträge in der Rechnungswährung (R-47, R-51). */
  inForeignCurrency?: boolean
  /** Währung der Rechnung. */
  currencyId?: string | null
  /** ISO-Code der Rechnungswährung. */
  foreignCode?: string
  /** Kurs der Rechnung (Hauswährung je Einheit der Fremdwährung). */
  exchangeRate?: number
  onClose: () => void
  /** Die gewählten Abzüge und ihre Summe in Haus- und Rechnungswährung. */
  onApply: (advances: ChosenAdvance[], sum: { home: number; foreign: number }) => void
}

const noAdvances: AdvanceInvoice[] = []

/** Vermerk der übernommenen Akontorechnungen (uebernahme/B3). */
export const legacyAdvanceNote = 'Anrechnung im Altsystem geschätzt'

const round2 = (value: number): number => Math.sign(value) * Math.round(Math.abs(value) * 100 + 1e-9) / 100

export function AdvanceDialog({
  dossierId,
  customerId,
  invoiceId,
  chosen,
  homeCode,
  inForeignCurrency = false,
  currencyId = null,
  foreignCode = '',
  exchangeRate = 1,
  onClose,
  onApply,
}: Props) {
  const query = useQuery({
    queryKey: invoiceAdvancesQueryKey(dossierId, customerId, invoiceId),
    queryFn: () => invoiceApi.advances(dossierId, customerId, invoiceId),
  })
  const rows = query.data ?? noAdvances
  const [selected, setSelected] = useState<ReadonlySet<string>>(() => new Set(chosen.map((entry) => entry.advanceInvoiceId)))

  // Wie der Server (InvoiceComposer.AdvanceForeign): gleiche Währung → Beträge der Akontorechnung in dieser
  // Währung; sonst Hauswährung zum Kurs der Rechnung.
  const rate = exchangeRate > 0 ? exchangeRate : 1
  const toForeign = (home: number): number => round2(home / rate)
  const sameCurrency = (row: AdvanceInvoice): boolean => row.currencyId !== null && row.currencyId === currencyId
  const remainingForeign = (row: AdvanceInvoice): number =>
    sameCurrency(row) && row.remainingAmount > 0 && row.remainingAmountForeign > 0 ? row.remainingAmountForeign : toForeign(row.remainingAmount)
  const shown = (row: AdvanceInvoice) =>
    !inForeignCurrency
      ? { gross: row.grossAmount, deducted: row.deductedAmount, remaining: row.remainingAmount }
      : sameCurrency(row)
        ? { gross: row.grossAmountForeign, deducted: row.deductedAmountForeign, remaining: remainingForeign(row) }
        : { gross: toForeign(row.grossAmount), deducted: toForeign(row.deductedAmount), remaining: remainingForeign(row) }

  const chosenRows = rows.filter((row) => selected.has(row.invoiceId))
  const sum = chosenRows.reduce((total, row) => total + row.remainingAmount, 0)
  const sumForeign = chosenRows.reduce((total, row) => total + remainingForeign(row), 0)
  const anyLegacy = rows.some((row) => row.isLegacy)
  const shownCode = inForeignCurrency && foreignCode !== '' ? foreignCode : homeCode

  const toggle = (id: string, checked: boolean) =>
    setSelected((current) => {
      const next = new Set(current)
      if (checked) {
        next.add(id)
      } else {
        next.delete(id)
      }
      return next
    })

  const apply = () => {
    const advances = chosenRows.map((row) => ({ advanceInvoiceId: row.invoiceId, amount: row.remainingAmount, number: row.number > 0 ? row.number : null }))
    let home = sum
    let foreign = sumForeign
    // Gewählte Rechnungen, die die Liste nicht mehr zeigt (z. B. inzwischen voll angerechnet), bleiben mit ihrem Betrag.
    for (const entry of chosen) {
      if (selected.has(entry.advanceInvoiceId) && !rows.some((row) => row.invoiceId === entry.advanceInvoiceId)) {
        advances.push(entry)
        home += entry.amount
        foreign += toForeign(entry.amount)
      }
    }
    onApply(advances, { home: round2(home), foreign: inForeignCurrency ? round2(foreign) : round2(home) })
  }

  return (
    <Dialog title="Akonto" onClose={onClose} size="lg">
      <div className="flex flex-col gap-3.5">
        {query.error && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{invoiceFailure(query.error).message}</p>
          </Banner>
        )}
        <SectionTitle level={3} className="mb-0">
          Akontorechnungen des Dossiers
        </SectionTitle>
        <Card className="overflow-hidden">
          <div className="max-h-[calc(100dvh-22rem)] min-h-32 overflow-y-auto">
            <Table dense singleLine>
              <TableHead>
                <tr>
                  <Th className="w-12">
                    <span className="sr-only">Anrechnen</span>
                  </Th>
                  <Th className="w-28">Rechnungs-Nr.</Th>
                  <Th className="w-32">Rechnungsdatum</Th>
                  <Th numeric>Gesamtbetrag</Th>
                  <Th numeric>angerechnet</Th>
                  <Th numeric>offener Betrag</Th>
                </tr>
              </TableHead>
              <tbody>
                {rows.map((row) => {
                  const amounts = shown(row)
                  return (
                    <Tr key={row.invoiceId} selected={selected.has(row.invoiceId)}>
                      <Td>
                        <Checkbox
                          aria-label={`Akontorechnung ${row.number} anrechnen`}
                          checked={selected.has(row.invoiceId)}
                          disabled={row.remainingAmount <= 0 && !selected.has(row.invoiceId)}
                          onChange={(checked) => toggle(row.invoiceId, checked)}
                        />
                      </Td>
                      <Td className="tabular-nums">{row.number > 0 ? row.number : ''}</Td>
                      <Td className="tabular-nums">{row.invoiceDate === '' ? '' : formatDate(row.invoiceDate)}</Td>
                      <Td numeric>{formatMoney(amounts.gross)}</Td>
                      <Td numeric title={row.isLegacy ? legacyAdvanceNote : undefined}>
                        {formatMoney(amounts.deducted)}
                        {row.isLegacy && (
                          <span aria-label={legacyAdvanceNote} className="ml-0.5 text-ink-muted">
                            *
                          </span>
                        )}
                      </Td>
                      <Td numeric>{formatMoney(amounts.remaining)}</Td>
                    </Tr>
                  )
                })}
              </tbody>
            </Table>
            {query.isLoading && (
              <ListMessage loading dense>
                Lädt …
              </ListMessage>
            )}
            {!query.isLoading && !query.error && rows.length === 0 && <ListMessage dense>Keine Akontorechnung zu diesem Dossier und Kunden.</ListMessage>}
          </div>
        </Card>
        {anyLegacy && <p className="text-xs text-ink-muted">* {legacyAdvanceNote}: Das Altsystem führt nicht, welche Akontorechnung angerechnet wurde; verteilt ist der Reihe nach, älteste zuerst.</p>}
        <p className="text-sm text-ink-muted">
          Akonto dieser Rechnung: <span className="font-semibold text-ink tabular-nums">{formatMoney(inForeignCurrency ? sumForeign : sum)}</span> {shownCode}
          {inForeignCurrency && (
            <span className="tabular-nums">
              {' '}
              ({formatMoney(sum)} {homeCode})
            </span>
          )}
        </p>
        <DialogActions>
          <Button onClick={onClose}>Abbrechen</Button>
          <Button variant="primary" disabled={query.isLoading} onClick={apply}>
            Ok
          </Button>
        </DialogActions>
      </div>
    </Dialog>
  )
}
