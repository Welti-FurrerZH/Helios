using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Orders;

/// <summary>
/// Die Stellen des Kopfs, an denen er selbst rechnen lässt: Kopie, Umwandlung einer Offerte und
/// die Folgen einer Änderung von Gesamtrabatt, Währung oder Kurs (Vertrag 4.4: «RK-7 im Befehl, der
/// den Gesamtrabatt ändert»). Gerechnet wird nur mit dem gemeinsamen Rechenkern
/// <c>Helios.Shared.Domain.Pricing</c> (Vertrag 4.1); die Abbildung ist <see cref="OrderPricingMapping"/>
/// des Pakets 4 (Entwurf 8.3).
/// </summary>
/// <remarks>
/// Neue Positionen sind vor dem Speichern noch nicht in der Datenbank; die Neuberechnung über
/// <c>IOrderRecalculator</c> sähe sie nicht. Kopie und Umwandlung rechnen deshalb hier, mit
/// denselben Funktionen. Positionen mit Rechnung bleiben wie in der Neuberechnung des Pakets 4
/// unberührt (<see cref="OrderRecalculation.IsInvoiced"/>).
/// </remarks>
internal static class OrderPricingSupport
{
    /// <summary>Hauswährung CHF? Unbekannt gilt als CHF, gleich wie die Neuberechnung (<see cref="OrderPricingMapping.HomeCurrencyIsChf"/>).</summary>
    public static bool HomeCurrencyIsChf(BaseCurrency baseCurrency) => OrderPricingMapping.HomeCurrencyIsChf(baseCurrency);

    /// <summary>
    /// Rechnet die Zeilen neu angelegter Positionen (Kopie) mit <see cref="PriceCalculator.Calculate"/>,
    /// übernimmt das Ergebnis in die Positionen und die Summen der Zeilen in <paramref name="totals"/>.
    /// </summary>
    public static void Calculate(
        OrderEntry order,
        IReadOnlyList<OrderPosition> positions,
        IReadOnlySet<OrderTaskId> optionTasks,
        bool homeCurrencyIsChf,
        PricingOptions options,
        OrderTotals totals,
        DateTimeOffset calculatedAt)
    {
        var header = OrderPricingMapping.ToPriceHeader(order, homeCurrencyIsChf);
        var lines = positions.Select(position => OrderPricingMapping.ToPriceLine(position, optionTasks.Contains(position.TaskId))).ToList();
        var calculation = PriceCalculator.Calculate(header, lines, options);

        for (var index = 0; index < positions.Count; index++)
        {
            positions[index].ApplyCalculation(calculation.Lines[index]);
        }

        totals.Apply(calculation.LineTotals, calculatedAt);
    }

    /// <summary>
    /// Bildet die Summen aus den übernommenen Beträgen der Positionen, ohne eine Zeile neu zu rechnen
    /// (Umwandlung einer Offerte; Vertrag 2.7, 4.4: <see cref="PriceCalculator.Summarize"/>).
    /// </summary>
    public static void Summarize(
        OrderEntry order,
        IReadOnlyList<OrderPosition> positions,
        IReadOnlySet<OrderTaskId> optionTasks,
        bool homeCurrencyIsChf,
        PricingOptions options,
        OrderTotals totals,
        DateTimeOffset calculatedAt)
    {
        var header = OrderPricingMapping.ToPriceHeader(order, homeCurrencyIsChf);
        var lines = positions
            .Select(position => (
                OrderPricingMapping.ToPriceLine(position, optionTasks.Contains(position.TaskId)),
                OrderPricingMapping.StoredResult(position)))
            .ToList();
        var calculation = PriceCalculator.Summarize(header, lines, options);
        totals.Apply(calculation.LineTotals, calculatedAt);
    }

    /// <summary>
    /// RK-7 (R-07): Wird der Gesamtrabatt von ≠ 0 auf 0 gesetzt, erhält jede berechtigte Position den
    /// Rabatt 0 (<see cref="PriceLineCalculator.DiscountPercentAfterHeaderDiscountCleared"/>); danach
    /// rechnet der Befehl neu.
    /// </summary>
    public static void ClearHeaderDiscount(IEnumerable<OrderPosition> positions)
    {
        foreach (var position in positions.Where(position => !OrderRecalculation.IsInvoiced(position)))
        {
            var discount = PriceLineCalculator.DiscountPercentAfterHeaderDiscountCleared(OrderPricingMapping.ToPriceLine(position, false));
            if (discount != position.DiscountPercent)
            {
                position.Update(position.ToData() with { DiscountPercent = discount });
            }
        }
    }

    /// <summary>
    /// R-19 (RK-11): Wechseln Währung oder Kurs, wird der Preis in Fremdwährung jeder Position aus
    /// dem Preis in Hauswährung neu gebildet (<c>pf = R2(p / k)</c>); ohne Fremdwährung trägt er
    /// denselben Wert wie der Preis. Danach rechnet der Befehl neu.
    /// </summary>
    public static void RebuildForeignPrices(IEnumerable<OrderPosition> positions, OrderEntry order)
    {
        foreach (var position in positions.Where(position => !OrderRecalculation.IsInvoiced(position)))
        {
            var foreign = ForeignPrice(position.UnitPrice, order);
            if (foreign != position.UnitPriceForeign)
            {
                position.Update(position.ToData() with { UnitPriceForeign = foreign });
            }
        }
    }

    /// <summary>Preis in Fremdwährung zum Preis in Hauswährung (R-16, RK-11).</summary>
    public static decimal ForeignPrice(decimal unitPrice, OrderEntry order) =>
        order.HasForeignCurrency ? CurrencyConversion.ToForeign(unitPrice, order.ExchangeRate) : unitPrice;

    /// <summary>
    /// Ergänzt die beiden Pauschalbeträge (R-22, R-23; RK-10): Ohne Pauschal-Modus bleiben sie, wie sie
    /// sind (die Domäne setzt sie auf 0). Ohne Fremdwährung trägt der Betrag in Fremdwährung denselben
    /// Wert. Sonst gilt der eingegebene Betrag, und der andere wird mit dem Kurs gerechnet.
    /// </summary>
    /// <param name="data">Die Angaben des Kopfs, wie die Maske sie sendet.</param>
    /// <param name="rate">Der Kurs, der nach dem Speichern gilt.</param>
    /// <param name="enteredInForeignCurrency">Der Benutzer hat den Betrag in Fremdwährung eingegeben.</param>
    /// <param name="homeCurrencyIsChf">Die Hauswährung ist CHF (5-Rappen-Rundung des Betrags in Hauswährung).</param>
    public static OrderHeaderData CompleteFlatTotals(OrderHeaderData data, decimal rate, bool enteredInForeignCurrency, bool homeCurrencyIsChf)
    {
        if (!data.IsFlatRate)
        {
            return data;
        }

        if (data.CurrencyId is not { } currency || currency == Guid.Empty)
        {
            return data with { FlatTotalForeign = data.FlatTotal };
        }

        return enteredInForeignCurrency
            ? data with { FlatTotal = PriceCalculator.FlatTotalFromForeign(data.FlatTotalForeign, rate, homeCurrencyIsChf) }
            : data with { FlatTotalForeign = PriceCalculator.FlatTotalToForeign(data.FlatTotal, rate) };
    }
}
