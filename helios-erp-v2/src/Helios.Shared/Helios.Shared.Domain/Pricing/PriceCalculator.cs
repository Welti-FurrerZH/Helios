namespace Helios.Shared.Domain.Pricing;

/// <summary>
/// Rechnung eines ganzen Belegs: alle Zeilen und die Summen, dazu die Umrechnung des
/// Pauschalbetrags. Reine Funktionen ohne Zustand.
/// Fundstelle: <c>docs/geschaeft/geschaeftskern-vertrag.md</c>, Abschnitt 4.2 und 4.3, RK-8 bis RK-10
/// und RK-13 (Register B-009, B-010, C-038).
/// </summary>
public static class PriceCalculator
{
    /// <summary>
    /// Rechnet alle Zeilen und die Summen. Jede Zeile nach
    /// <see cref="PriceLineCalculator.Calculate"/> (RK-3 bis RK-6), die Summen nach
    /// <see cref="Summarize"/> (RK-8 bis RK-10). Ohne Zeilen sind alle Summen 0 (RK-13).
    /// Fundstelle: Vertrag 4.2 und 4.3; Testfälle T-18 bis T-22.
    /// </summary>
    /// <param name="header">Der Belegkopf.</param>
    /// <param name="lines">Die Positionen aller Etappen; die Liste darf leer sein.</param>
    /// <param name="options">Die Schalter des Rechenkerns.</param>
    /// <returns>Ergebnis je Zeile in der Reihenfolge der Eingabe und die Summen.</returns>
    public static PriceCalculation Calculate(PriceHeader header, IReadOnlyList<PriceLine> lines, PricingOptions options)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(options);

        var calculated = new (PriceLine Line, PriceLineResult Result)[lines.Count];
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index] ?? throw new ArgumentException("Die Liste enthält eine leere Position.", nameof(lines));
            calculated[index] = (line, PriceLineCalculator.Calculate(header, line, options));
        }

        return Summarize(header, calculated, options);
    }

    /// <summary>
    /// Bildet nur die Summen aus bereits vorhandenen Zeilenbeträgen (Umwandlung, Übernahme) und
    /// rechnet keine Zeile neu. Formeln über die zählenden Zeilen (RK-9: alle; mit
    /// <see cref="PricingOptions.OptionStagesCountInTotal"/> = <c>false</c> nur Zeilen fester Etappen):
    /// <c>Net = Σ N</c>, <c>Discount1…4 = Σ D1…D4</c>, <c>TotalBeforeFiveCentimes = Σ T</c>,
    /// <c>Total = R5(Σ T)</c> bei <see cref="PriceHeader.RoundTotalsToFiveCentimes"/>, sonst <c>Σ T</c>;
    /// Fremdwährung gleich, aber nie auf 5 Rappen (RK-8). Summiert werden die gerundeten Zeilenwerte.
    /// <c>OptionTotals</c> summiert die Zeilen optionaler Etappen nach derselben Formel, unabhängig vom
    /// Schalter; <c>KindTotals</c> summiert die zählenden Zeilen je Art ohne 5-Rappen-Rundung.
    /// Pauschal-Modus (RK-10): <c>Totals</c> = Netto 0, Rabatte 0, Total <c>FlatTotal</c>, in
    /// Fremdwährung <c>FlatTotalForeign</c>; <c>LineTotals</c>, <c>OptionTotals</c> und
    /// <c>KindTotals</c> bleiben die Summen der Zeilen.
    /// Fundstelle: Vertrag 4.2 und 4.3, RK-8 bis RK-10, RK-13; Testfälle T-18 bis T-22 und T-28.
    /// </summary>
    /// <param name="header">Der Belegkopf.</param>
    /// <param name="lines">Die Positionen mit ihren vorhandenen Ergebnissen; die Liste darf leer sein.</param>
    /// <param name="options">Die Schalter des Rechenkerns.</param>
    /// <returns>Die übergebenen Ergebnisse unverändert in der Reihenfolge der Eingabe und die Summen.</returns>
    public static PriceCalculation Summarize(
        PriceHeader header,
        IReadOnlyList<(PriceLine Line, PriceLineResult Result)> lines,
        PricingOptions options)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(options);

        var results = new PriceLineResult[lines.Count];
        var countingSum = new Sum();
        var optionSum = new Sum();
        var kindSums = new Dictionary<PriceLineKind, Sum>();

        for (var index = 0; index < lines.Count; index++)
        {
            var (line, result) = lines[index];
            if (line is null || result is null)
            {
                throw new ArgumentException("Die Liste enthält eine Position ohne Angaben oder ohne Ergebnis.", nameof(lines));
            }

            results[index] = result;

            if (line.IsOptionStage)
            {
                optionSum.Add(result);
            }

            if (!CountsInTotal(line, options))
            {
                continue;
            }

            countingSum.Add(result);
            if (!kindSums.TryGetValue(line.Kind, out var kindSum))
            {
                kindSum = new Sum();
                kindSums.Add(line.Kind, kindSum);
            }

            kindSum.Add(result);
        }

        var lineTotals = countingSum.ToTotals(header.RoundTotalsToFiveCentimes);
        var totals = header.IsFlatRate
            ? new PriceTotals(
                PriceAmounts.Zero with { Total = header.FlatTotal },
                PriceAmounts.Zero with { Total = header.FlatTotalForeign },
                header.FlatTotal)
            : lineTotals;

        var kindTotals = kindSums
            .OrderBy(entry => DisplayIndex(entry.Key))
            .ThenBy(entry => (int)entry.Key)
            .Select(entry => new PriceKindTotal(entry.Key, entry.Value.Home, entry.Value.Foreign))
            .ToArray();

        return new PriceCalculation(
            Array.AsReadOnly(results),
            totals,
            lineTotals,
            optionSum.ToTotals(header.RoundTotalsToFiveCentimes),
            Array.AsReadOnly(kindTotals));
    }

    /// <summary>
    /// Pauschalbetrag in Fremdwährung aus dem Pauschalbetrag in Hauswährung. Formel:
    /// <c>R2(flatTotal / k)</c> mit <c>k = EffectiveRate(rate)</c>.
    /// Fundstelle: Vertrag 4.3, RK-10; Testfall T-21.
    /// </summary>
    /// <param name="flatTotal">Pauschalbetrag in Hauswährung.</param>
    /// <param name="rate">Voller Kurs; 0 oder kleiner gilt als 1.</param>
    /// <returns>Der Pauschalbetrag in Fremdwährung auf zwei Stellen.</returns>
    public static decimal FlatTotalToForeign(decimal flatTotal, decimal rate) =>
        CurrencyConversion.ToForeign(flatTotal, rate);

    /// <summary>
    /// Pauschalbetrag in Hauswährung aus dem Pauschalbetrag in Fremdwährung. Formel:
    /// <c>R2(flatTotalForeign × k)</c>, danach <c>R5</c>, wenn <paramref name="roundToFiveCentimes"/>
    /// gesetzt ist (Hauswährung CHF).
    /// Fundstelle: Vertrag 4.3, RK-10; Testfall T-21.
    /// </summary>
    /// <param name="flatTotalForeign">Pauschalbetrag in Fremdwährung.</param>
    /// <param name="rate">Voller Kurs; 0 oder kleiner gilt als 1.</param>
    /// <param name="roundToFiveCentimes">Die Hauswährung ist CHF: auf 5 Rappen runden.</param>
    /// <returns>Der Pauschalbetrag in Hauswährung.</returns>
    public static decimal FlatTotalFromForeign(decimal flatTotalForeign, decimal rate, bool roundToFiveCentimes)
    {
        var flatTotal = CurrencyConversion.ToHome(flatTotalForeign, rate);

        return roundToFiveCentimes ? MoneyRounding.RoundToFiveCentimes(flatTotal) : flatTotal;
    }

    /// <summary>Zählende Zeile nach RK-9: jede; mit ausgeschaltetem Schalter nur Zeilen fester Etappen.</summary>
    internal static bool CountsInTotal(PriceLine line, PricingOptions options) =>
        options.OptionStagesCountInTotal || !line.IsOptionStage;

    private static int DisplayIndex(PriceLineKind kind)
    {
        var order = PriceLineKinds.DisplayOrder;
        for (var index = 0; index < order.Count; index++)
        {
            if (order[index] == kind)
            {
                return index;
            }
        }

        return order.Count;
    }

    private static PriceAmounts Plus(PriceAmounts sum, PriceAmounts line) => new(
        sum.Net + line.Net,
        sum.Discount1 + line.Discount1,
        sum.Discount2 + line.Discount2,
        sum.Discount3 + line.Discount3,
        sum.Discount4 + line.Discount4,
        sum.Total + line.Total);

    private sealed class Sum
    {
        public PriceAmounts Home { get; private set; } = PriceAmounts.Zero;

        public PriceAmounts Foreign { get; private set; } = PriceAmounts.Zero;

        public void Add(PriceLineResult result)
        {
            Home = Plus(Home, result.Home);
            Foreign = Plus(Foreign, result.Foreign);
        }

        public PriceTotals ToTotals(bool roundToFiveCentimes) => new(
            roundToFiveCentimes ? Home with { Total = MoneyRounding.RoundToFiveCentimes(Home.Total) } : Home,
            Foreign,
            Home.Total);
    }
}
