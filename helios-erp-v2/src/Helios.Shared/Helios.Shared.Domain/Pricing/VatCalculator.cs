namespace Helios.Shared.Domain.Pricing;

/// <summary>
/// MwSt. eines MwSt.-Codes in Hauswährung.
/// Fundstelle: <c>docs/geschaeft/geschaeftskern-vertrag.md</c>, Abschnitt 4.2; Formel 4.3, RK-12.
/// </summary>
/// <param name="VatCodeId">Der MwSt.-Code.</param>
/// <param name="RatePercent">Satz am Stichtag in Prozent.</param>
/// <param name="BaseAmount">Basis: Summe der Zeilentotale des Codes; im Pauschal-Modus der Anteil am Pauschalbetrag.</param>
/// <param name="VatAmount">MwSt.-Betrag: <c>R2(BaseAmount × RatePercent / 100)</c>.</param>
public sealed record VatLine(Guid VatCodeId, decimal RatePercent, decimal BaseAmount, decimal VatAmount);

/// <summary>
/// Ergebnis der MwSt.-Rechnung eines Belegs, nur in Hauswährung.
/// Fundstelle: Vertrag 4.2; Formel 4.3, RK-12.
/// </summary>
/// <param name="Lines">
/// Eine Zeile je MwSt.-Code mit Satz, höchster Satz zuerst, bei gleichem Satz nach der Id des Codes.
/// </param>
/// <param name="VatAmount">Summe der MwSt.-Beträge.</param>
/// <param name="TotalInclVat">
/// Total inkl. MwSt., bei CHF auf 5 Rappen. Leer nur im Pauschal-Modus, wenn die Summe der
/// zählenden Zeilentotale 0 oder kleiner ist (insbesondere ohne Positionen).
/// </param>
/// <param name="VatCodesWithoutRate">
/// MwSt.-Codes zählender Zeilen, für die am Stichtag kein Satz gilt (Register A-022); jeder Code
/// einmal, nach Id geordnet.
/// </param>
/// <param name="LinesWithoutVatCode">Anzahl zählender Zeilen ohne MwSt.-Code.</param>
public sealed record VatCalculation(
    IReadOnlyList<VatLine> Lines,
    decimal VatAmount,
    decimal? TotalInclVat,
    IReadOnlyList<Guid> VatCodesWithoutRate,
    int LinesWithoutVatCode);

/// <summary>
/// MwSt. eines Belegs aus den Zeilentotalen und den Sätzen am Stichtag. Der Stichtag ist keine
/// Eingabe: das Modul holt die Sätze und übergibt sie. Reine Funktion ohne Zustand.
/// Fundstelle: <c>docs/geschaeft/geschaeftskern-vertrag.md</c>, Abschnitt 4.2 und 4.3, RK-12
/// (Register A-022, C-037).
/// </summary>
public static class VatCalculator
{
    private const decimal Hundred = 100m;

    /// <summary>
    /// Rechnet die MwSt. in Hauswährung über die zählenden Zeilen (RK-9).
    /// Nicht pauschal: je MwSt.-Code <c>c</c> ist <c>Basis_c = Σ T</c>,
    /// <c>MwSt_c = R2(Basis_c × Satz_c / 100)</c>, <c>VatAmount = Σ MwSt_c</c>,
    /// <c>TotalInclVat = R5(LineTotals.TotalBeforeFiveCentimes + VatAmount)</c> (<c>R5</c> nur bei
    /// CHF). Zeilen ohne Code und Codes ohne Satz zählen zum Total, tragen keine MwSt. und werden
    /// gemeldet.
    /// Pauschal: <c>Basis'_c = R2(FlatTotal × Basis_c / Σ T)</c>; Zeilen ohne Code oder Satz bilden
    /// eine Gruppe ohne MwSt., die ihren Anteil erhält, aber keine MwSt.-Zeile; der Rundungsrest
    /// <c>FlatTotal − Σ Basis'</c> geht an die Gruppe mit der grössten Basis (bei Gleichstand höherer
    /// Satz, dann kleinere Id; die Gruppe ohne MwSt. zuletzt); <c>TotalInclVat = R5(FlatTotal +
    /// VatAmount)</c>; bei <c>Σ T ≤ 0</c> gibt es keine MwSt.-Zeilen und <c>TotalInclVat</c> ist leer.
    /// Fundstelle: Vertrag 4.3, RK-12; Testfälle T-22 bis T-27.
    /// </summary>
    /// <param name="header">Der Belegkopf (Pauschal-Modus, Pauschalbetrag, 5-Rappen-Rundung).</param>
    /// <param name="prices">Das Ergebnis von <see cref="PriceCalculator"/> zu denselben Positionen.</param>
    /// <param name="lines">
    /// Die Positionen, zu denen <paramref name="prices"/> gerechnet wurde. Zugeordnet wird über
    /// <see cref="PriceLine.Key"/>; bei gleichen Schlüsseln in der Reihenfolge der Listen.
    /// </param>
    /// <param name="ratePercentByVatCode">
    /// Satz je MwSt.-Code am Stichtag in Prozent; fehlender Schlüssel oder <c>null</c> = kein Satz.
    /// </param>
    /// <param name="options">Die Schalter des Rechenkerns; dieselben wie bei <paramref name="prices"/>.</param>
    /// <returns>MwSt.-Zeilen, MwSt.-Betrag, Total inkl. MwSt. und die Meldungen.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="lines"/> und <paramref name="prices"/> passen nicht zusammen: die Anzahl
    /// weicht ab oder zu einer Position fehlt das Ergebnis.
    /// </exception>
    public static VatCalculation Calculate(
        PriceHeader header,
        PriceCalculation prices,
        IReadOnlyList<PriceLine> lines,
        IReadOnlyDictionary<Guid, decimal?> ratePercentByVatCode,
        PricingOptions options)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(prices);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(ratePercentByVatCode);
        ArgumentNullException.ThrowIfNull(options);

        var results = MatchResults(prices, lines);

        var groups = new Dictionary<Guid, VatGroup>();
        var codesWithoutRate = new SortedSet<Guid>();
        var linesWithoutVatCode = 0;
        VatGroup? groupWithoutVat = null;

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            if (!PriceCalculator.CountsInTotal(line, options))
            {
                continue;
            }

            var group = FindGroup(line);
            group.LineTotal += results[index].Home.Total;
        }

        VatGroup FindGroup(PriceLine line)
        {
            if (line.VatCodeId is not { } vatCodeId)
            {
                linesWithoutVatCode++;
                return groupWithoutVat ??= new VatGroup(null, 0m);
            }

            if (!ratePercentByVatCode.TryGetValue(vatCodeId, out var rate) || rate is not { } ratePercent)
            {
                codesWithoutRate.Add(vatCodeId);
                return groupWithoutVat ??= new VatGroup(null, 0m);
            }

            if (!groups.TryGetValue(vatCodeId, out var found))
            {
                found = new VatGroup(vatCodeId, ratePercent);
                groups.Add(vatCodeId, found);
            }

            return found;
        }

        var withoutRate = Array.AsReadOnly(codesWithoutRate.ToArray());

        if (!header.IsFlatRate)
        {
            foreach (var group in groups.Values)
            {
                group.BaseAmount = group.LineTotal;
            }

            var vatLines = ToVatLines(groups.Values);
            var vatAmount = vatLines.Sum(vatLine => vatLine.VatAmount);

            return new VatCalculation(
                vatLines,
                vatAmount,
                RoundTotal(header, prices.LineTotals.TotalBeforeFiveCentimes + vatAmount),
                withoutRate,
                linesWithoutVatCode);
        }

        var allGroups = groups.Values.ToList();
        if (groupWithoutVat is not null)
        {
            allGroups.Add(groupWithoutVat);
        }

        var lineTotalSum = allGroups.Sum(group => group.LineTotal);
        if (lineTotalSum <= 0m)
        {
            return new VatCalculation(Array.Empty<VatLine>(), 0m, null, withoutRate, linesWithoutVatCode);
        }

        var remainder = header.FlatTotal;
        foreach (var group in allGroups)
        {
            group.BaseAmount = MoneyRounding.Round2(header.FlatTotal * group.LineTotal / lineTotalSum);
            remainder -= group.BaseAmount;
        }

        if (remainder != 0m)
        {
            RemainderTarget(allGroups).BaseAmount += remainder;
        }

        var flatVatLines = ToVatLines(groups.Values);
        var flatVatAmount = flatVatLines.Sum(vatLine => vatLine.VatAmount);

        return new VatCalculation(
            flatVatLines,
            flatVatAmount,
            RoundTotal(header, header.FlatTotal + flatVatAmount),
            withoutRate,
            linesWithoutVatCode);
    }

    private static PriceLineResult[] MatchResults(PriceCalculation prices, IReadOnlyList<PriceLine> lines)
    {
        if (prices.Lines.Count != lines.Count)
        {
            throw new ArgumentException(
                $"Die Positionen ({lines.Count}) passen nicht zu den gerechneten Zeilen ({prices.Lines.Count}).",
                nameof(lines));
        }

        var resultsByKey = new Dictionary<Guid, Queue<PriceLineResult>>();
        foreach (var result in prices.Lines)
        {
            if (!resultsByKey.TryGetValue(result.Key, out var queue))
            {
                queue = new Queue<PriceLineResult>();
                resultsByKey.Add(result.Key, queue);
            }

            queue.Enqueue(result);
        }

        var matched = new PriceLineResult[lines.Count];
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index] ?? throw new ArgumentException("Die Liste enthält eine leere Position.", nameof(lines));
            if (!resultsByKey.TryGetValue(line.Key, out var queue) || queue.Count == 0)
            {
                throw new ArgumentException($"Zur Position {line.Key} fehlt die gerechnete Zeile.", nameof(lines));
            }

            matched[index] = queue.Dequeue();
        }

        return matched;
    }

    private static IReadOnlyList<VatLine> ToVatLines(IEnumerable<VatGroup> groups) => Array.AsReadOnly(groups
        .Select(group => new VatLine(
            group.VatCodeId.GetValueOrDefault(),
            group.RatePercent,
            group.BaseAmount,
            MoneyRounding.Round2(group.BaseAmount * group.RatePercent / Hundred)))
        .OrderByDescending(vatLine => vatLine.RatePercent)
        .ThenBy(vatLine => vatLine.VatCodeId)
        .ToArray());

    /// <summary>Gruppe mit der grössten Basis; bei Gleichstand höherer Satz, dann kleinere Id, die Gruppe ohne MwSt. zuletzt.</summary>
    private static VatGroup RemainderTarget(IEnumerable<VatGroup> groups) => groups
        .OrderByDescending(group => group.LineTotal)
        .ThenByDescending(group => group.VatCodeId.HasValue)
        .ThenByDescending(group => group.RatePercent)
        .ThenBy(group => group.VatCodeId.GetValueOrDefault())
        .First();

    private static decimal RoundTotal(PriceHeader header, decimal total) =>
        header.RoundTotalsToFiveCentimes ? MoneyRounding.RoundToFiveCentimes(total) : total;

    /// <summary>Zeilen eines MwSt.-Codes mit Satz; ohne Code (<c>VatCodeId</c> leer, Satz 0) die Gruppe ohne MwSt.</summary>
    private sealed class VatGroup
    {
        public VatGroup(Guid? vatCodeId, decimal ratePercent)
        {
            VatCodeId = vatCodeId;
            RatePercent = ratePercent;
        }

        public Guid? VatCodeId { get; }

        public decimal RatePercent { get; }

        /// <summary>Summe der Zeilentotale der Gruppe.</summary>
        public decimal LineTotal { get; set; }

        /// <summary>Basis der MwSt.; im Pauschal-Modus der Anteil am Pauschalbetrag.</summary>
        public decimal BaseAmount { get; set; }
    }
}
