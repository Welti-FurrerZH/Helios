using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Calculation;

/// <summary>
/// Rechen-Anbindung des Auftrags an den gemeinsamen Rechenkern (Vertrag 4.4; Entwurf Auftrag 4.1 bis
/// 4.4): bereitet die Positionen nach den Regeln des Moduls vor, lässt den Kern rechnen und schreibt
/// das Ergebnis in Positionen und Summen. Reine Funktionen ohne Datenbank, Uhr und Benutzer.
/// </summary>
/// <remarks>
/// <para>
/// RK-7 (Gesamtrabatt von ≠ 0 auf 0) und die Neubildung der Preise in Fremdwährung nach einem
/// Wechsel von Währung oder Kurs (R-19) gehören zum Befehl, der den Kopf ändert (Paket 3, Vertrag 4.4).
/// Damit eine Neuberechnung auch dann stimmt, wenn er das unterlässt, bringt <see cref="PrepareLines"/>
/// jede Position, deren Preise nicht zum Kurs passen, auf den Kurs
/// (<see cref="OrderPricingMapping.FitsExchangeRate"/>).
/// </para>
/// <para>
/// Positionen mit Rechnung (<see cref="IsInvoiced"/>) werden nicht neu gerechnet: Sie zählen mit
/// ihren gespeicherten Beträgen, damit eine spätere Änderung am Kopf eine gestellte Rechnung nicht
/// verändert (Abweichung; das Original verwarf Änderungen an gesperrten Etappen beim Speichern, F-08).
/// </para>
/// </remarks>
public static class OrderRecalculation
{
    /// <summary>
    /// Trägt die Position eine Rechnung? Ja mit Rechnungsbezug oder ab Status 35 «Rechnung erfasst»
    /// (auch 99 «als fakturiert markiert»; Entwurf 3.9).
    /// </summary>
    /// <param name="position">Die Position.</param>
    public static bool IsInvoiced(OrderPosition position)
    {
        ArgumentNullException.ThrowIfNull(position);
        return position.InvoiceId is not null || position.Status >= OrderStatusRules.InvoiceCaptured;
    }

    /// <summary>
    /// Rechnet den Auftrag neu. Ablauf:
    /// <list type="number">
    /// <item>Preise in Fremdwährung nach <see cref="PrepareLines"/>.</item>
    /// <item>Kopf und Zeilen über <see cref="OrderPricingMapping"/>; jede Zeile ohne Rechnung rechnet
    /// <see cref="PriceLineCalculator.Calculate"/>, Zeilen mit Rechnung gehen mit ihren gespeicherten
    /// Beträgen ein; die Summen bildet <see cref="PriceCalculator.Summarize"/>. Ohne Zeilen mit
    /// Rechnung ist das genau <see cref="PriceCalculator.Calculate"/>.</item>
    /// <item>Jede neu gerechnete Position übernimmt ihr Ergebnis (gespeichert wird der wirksame
    /// Rabatt, RK-4); die Summen übernehmen die Summe der zählenden Zeilen
    /// (<see cref="PriceCalculation.LineTotals"/>, RK-8, RK-9). Im Pauschal-Modus gilt für Abnehmer der
    /// Pauschalbetrag des Kopfs (R-21).</item>
    /// </list>
    /// </summary>
    /// <param name="terms">Die Angaben des Kopfs, wie sie jetzt gelten.</param>
    /// <param name="homeCurrencyIsChf">Die Hauswährung ist CHF (5 Rappen).</param>
    /// <param name="positions">Alle zählenden Positionen des Auftrags; sie werden geändert.</param>
    /// <param name="isOptionTask">Gibt zu einer Etappe an, ob sie «Optionen» trägt.</param>
    /// <param name="totals">Die Summen des Auftrags; sie werden geändert.</param>
    /// <param name="options">Die Schalter des Rechenkerns (vom Host eingetragen).</param>
    /// <param name="calculatedAt">Zeitpunkt der Rechnung.</param>
    /// <returns>Das Ergebnis des Rechenkerns.</returns>
    public static PriceCalculation Recalculate(
        OrderPricingTerms terms,
        bool homeCurrencyIsChf,
        IReadOnlyList<OrderPosition> positions,
        Func<OrderTaskId, bool> isOptionTask,
        OrderTotals totals,
        PricingOptions options,
        DateTimeOffset calculatedAt)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(isOptionTask);
        ArgumentNullException.ThrowIfNull(totals);
        ArgumentNullException.ThrowIfNull(options);

        PrepareLines(terms, positions);

        var header = OrderPricingMapping.ToPriceHeader(terms, homeCurrencyIsChf);
        var lines = new (PriceLine Line, PriceLineResult Result)[positions.Count];
        for (var index = 0; index < positions.Count; index++)
        {
            var position = positions[index];
            var line = OrderPricingMapping.ToPriceLine(position, isOptionTask(position.TaskId));
            lines[index] = (line, IsInvoiced(position)
                ? OrderPricingMapping.StoredResult(position)
                : PriceLineCalculator.Calculate(header, line, options));
        }

        var prices = PriceCalculator.Summarize(header, lines, options);
        for (var index = 0; index < positions.Count; index++)
        {
            if (!IsInvoiced(positions[index]))
            {
                positions[index].ApplyCalculation(prices.Lines[index]);
            }
        }

        totals.Apply(prices.LineTotals, calculatedAt);
        return prices;
    }

    /// <summary>
    /// Preise in Fremdwährung vor der Rechnung (RK-11, R-16, R-19): Ohne Fremdwährung trägt jede
    /// Position als Preis in Fremdwährung ihren Preis. Mit Fremdwährung erhält jede Position, deren
    /// Preise nicht zum Kurs passen (<see cref="OrderPricingMapping.FitsExchangeRate"/>), den Preis in
    /// Fremdwährung <c>R2(p / k)</c>. Eine Eingabe in Fremdwährung (R-17) passt immer und bleibt.
    /// Positionen mit Rechnung bleiben unberührt. Rechnet keine Beträge.
    /// </summary>
    /// <param name="terms">Die Angaben des Kopfs, wie sie jetzt gelten.</param>
    /// <param name="positions">Die Positionen; sie werden geändert.</param>
    public static void PrepareLines(OrderPricingTerms terms, IReadOnlyList<OrderPosition> positions)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(positions);

        foreach (var position in positions)
        {
            if (IsInvoiced(position) || OrderPricingMapping.FitsExchangeRate(position.UnitPrice, position.UnitPriceForeign, terms))
            {
                continue;
            }

            position.Update(position.ToData() with { UnitPriceForeign = OrderPricingMapping.ForeignUnitPrice(position.UnitPrice, terms) });
        }
    }

    /// <summary>
    /// Bildet nur die Summen aus den gespeicherten Zeilenbeträgen (Anzeige, Umwandlung, Übernahme):
    /// rechnet keine Zeile neu und ändert nichts (<see cref="PriceCalculator.Summarize"/>, Vertrag 4.4).
    /// </summary>
    /// <param name="terms">Die Angaben des Kopfs.</param>
    /// <param name="homeCurrencyIsChf">Die Hauswährung ist CHF (5 Rappen).</param>
    /// <param name="positions">Die zählenden Positionen des Auftrags.</param>
    /// <param name="isOptionTask">Gibt zu einer Etappe an, ob sie «Optionen» trägt.</param>
    /// <param name="options">Die Schalter des Rechenkerns.</param>
    /// <returns>Das Ergebnis des Rechenkerns samt Zeilen für <see cref="VatCalculator"/>.</returns>
    public static (PriceHeader Header, IReadOnlyList<PriceLine> Lines, PriceCalculation Prices) Summarize(
        OrderPricingTerms terms,
        bool homeCurrencyIsChf,
        IReadOnlyList<OrderPosition> positions,
        Func<OrderTaskId, bool> isOptionTask,
        PricingOptions options)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(isOptionTask);
        ArgumentNullException.ThrowIfNull(options);

        var header = OrderPricingMapping.ToPriceHeader(terms, homeCurrencyIsChf);
        var lines = positions
            .Select(position => (Line: OrderPricingMapping.ToPriceLine(position, isOptionTask(position.TaskId)), Result: OrderPricingMapping.StoredResult(position)))
            .ToList();
        var prices = PriceCalculator.Summarize(header, lines, options);
        return (header, lines.Select(entry => entry.Line).ToList(), prices);
    }
}
