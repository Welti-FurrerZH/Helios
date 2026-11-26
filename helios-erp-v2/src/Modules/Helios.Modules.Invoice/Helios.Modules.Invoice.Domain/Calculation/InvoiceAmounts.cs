using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Domain.Calculation;

/// <summary>
/// Zeilen- und Summenrechnung der Rechnung (Entwurf 4.5, R-30 bis R-38; 4.7, R-48; 4.18). Reine
/// Funktion über dem gemeinsamen Rechenkern: Zeilen und Summen rechnet
/// <see cref="PriceCalculator.Calculate"/>, die MwSt. je Gruppe <see cref="VatCalculator.Calculate"/>.
/// Die Rechnung fügt hinzu: Gruppen je (MwSt.-Code, Satz), MwSt. in Fremdwährung, MwSt. und
/// Gesamtbetrag je Zeile, Rundung und Zahlbetrag.
/// </summary>
/// <remarks>
/// Berichtigt gegenüber dem Original (A-Inv-01): kaufmännische Rundung statt «zur geraden Ziffer»
/// (F-01); jede Rabattstufe einzeln gerundet, die Summe aus den gerundeten Zeilenwerten (F-02, F-03);
/// MwSt. aus der Summe je Satz statt je Zeile und ohne Obergrenze der Anzahl Sätze (F-06); ein
/// Rechenweg für Maske, Serie, Druck und Zahlteil (F-05, F-07).
/// </remarks>
public static class InvoiceAmounts
{
    private const decimal Hundred = 100m;

    /// <summary>
    /// Rechnet eine Rechnung.
    /// <list type="bullet">
    /// <item>R-30, R-31: je Zeile <c>N = R2(q × f × p)</c>, Rabatte <c>D1</c> bis <c>D4</c> je <c>R2</c>, <c>T = N − ΣD</c> (V RK-2 bis RK-6).</item>
    /// <item>R-32: <c>Net = Σ N</c>, <c>Discount = Σ (D1 + D2 + D3 + D4)</c>.</item>
    /// <item>R-33: je Gruppe (Code, Satz) <c>Basis = Σ T</c>, <c>MwSt = R2(Basis × Satz / 100)</c>; in Fremdwährung gleich aus <c>Σ T_F</c> (R-48).</item>
    /// <item>R-34: <c>Gross = R5(Σ T + Σ MwSt)</c>, <c>R5</c> nur bei Hauswährung CHF; <c>GrossForeign = Σ T_F + Σ MwSt_F</c>, nie auf 5 Rappen.</item>
    /// <item>R-35: <c>V_i = R2(T_i × Satz / 100)</c>; die Differenz zur MwSt. der Gruppe geht an die Zeile mit dem grössten Betrag <c>|T_i|</c> (bei Gleichstand die erste); <c>G_i = T_i + V_i</c>.</item>
    /// <item>R-36: <c>RoundingDifference = Gross − (Σ T + Σ MwSt)</c>.</item>
    /// <item>R-37: <c>PayableAmount = max(0, Gross − AdvanceAmount)</c>, in Fremdwährung gleich.</item>
    /// <item>R-38: ohne Positionen sind alle Beträge 0.</item>
    /// <item>R-43: Zeilen ohne Code und Gruppen ohne Satz zählen zum Total, tragen keine MwSt. und werden gemeldet.</item>
    /// </list>
    /// </summary>
    /// <param name="input">Kopfwerte und Positionen.</param>
    /// <param name="options">Die Schalter des Rechenkerns (<c>Helios:Pricing</c>).</param>
    public static InvoiceAmountsResult Calculate(InvoiceAmountsInput input, PricingOptions options)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var lines = input.Lines ?? [];
        var header = new PriceHeader(
            input.DiscountPercent,
            input.Discount2Percent,
            input.Discount3Percent,
            input.Discount4Percent,
            input.ExchangeRate,
            input.RoundTotalsToFiveCentimes,
            IsFlatRate: false,
            FlatTotal: 0m,
            FlatTotalForeign: 0m);

        // Der Kern erwartet je MwSt.-Code einen Satz. Die Rechnung kennt je Position einen Stichtag und
        // damit je Code mehrere Sätze: jede Gruppe (Code, Satz) erhält einen eigenen Schlüssel (R-33).
        var groups = new List<Group>();
        var groupOfLine = new Group?[lines.Count];
        var priceLines = new PriceLine[lines.Count];
        var rates = new Dictionary<Guid, decimal?>();

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index] ?? throw new ArgumentException("Die Liste enthält eine leere Position.", nameof(input));
            var group = FindGroup(groups, line);
            groupOfLine[index] = group;
            if (group.VatCodeId is not null)
            {
                rates[group.Key] = group.RatePercent;
            }

            priceLines[index] = new PriceLine(
                line.Key,
                line.Kind,
                IsOptionStage: false,
                line.Quantity,
                line.Factor,
                line.UnitPrice,
                line.UnitPriceForeign,
                line.DiscountPercent,
                line.IsDiscountAllowed,
                line.IsFlatPrice,
                group.VatCodeId is null ? null : group.Key);
        }

        var prices = PriceCalculator.Calculate(header, priceLines, options);
        var vat = VatCalculator.Calculate(header, prices, priceLines, rates, options);

        for (var index = 0; index < lines.Count; index++)
        {
            var group = groupOfLine[index]!;
            group.LineIndexes.Add(index);
            group.BaseAmount += prices.Lines[index].Home.Total;
            group.BaseAmountForeign += prices.Lines[index].Foreign.Total;
        }

        foreach (var group in groups)
        {
            if (group.RatePercent is not { } rate || group.VatCodeId is null)
            {
                continue;
            }

            // Hauswährung: der Betrag des Kerns (RK-12); Fremdwährung nach derselben Formel (R-48).
            group.VatAmount = vat.Lines.FirstOrDefault(vatLine => vatLine.VatCodeId == group.Key)?.VatAmount
                ?? MoneyRounding.Round2(group.BaseAmount * rate / Hundred);
            group.VatAmountForeign = MoneyRounding.Round2(group.BaseAmountForeign * rate / Hundred);
        }

        var lineVat = new decimal[lines.Count];
        var lineVatForeign = new decimal[lines.Count];
        foreach (var group in groups)
        {
            if (group.RatePercent is not { } rate || group.VatCodeId is null)
            {
                continue;
            }

            Distribute(group.LineIndexes, rate, group.VatAmount, index => prices.Lines[index].Home.Total, lineVat);
            Distribute(group.LineIndexes, rate, group.VatAmountForeign, index => prices.Lines[index].Foreign.Total, lineVatForeign);
        }

        var resultLines = new InvoiceLineAmounts[lines.Count];
        for (var index = 0; index < lines.Count; index++)
        {
            var price = prices.Lines[index];
            resultLines[index] = new InvoiceLineAmounts(
                price.Key,
                price.EffectiveDiscountPercent,
                price.Home,
                price.Foreign,
                lineVat[index],
                lineVatForeign[index],
                price.Home.Total + lineVat[index],
                price.Foreign.Total + lineVatForeign[index]);
        }

        var totalBeforeRounding = prices.LineTotals.TotalBeforeFiveCentimes;
        var vatAmount = vat.VatAmount;
        var gross = vat.TotalInclVat ?? Round(header, totalBeforeRounding + vatAmount);
        var vatAmountForeign = groups.Sum(group => group.VatAmountForeign);
        var grossForeign = prices.LineTotals.Foreign.Total + vatAmountForeign;

        return new InvoiceAmountsResult(
            Array.AsReadOnly(resultLines),
            OrderGroups(groups),
            prices.LineTotals.Home.Net,
            prices.LineTotals.Home.Discount,
            vatAmount,
            gross,
            gross - (totalBeforeRounding + vatAmount),
            Math.Max(0m, gross - input.AdvanceAmount),
            prices.LineTotals.Foreign.Net,
            prices.LineTotals.Foreign.Discount,
            vatAmountForeign,
            grossForeign,
            Math.Max(0m, grossForeign - input.AdvanceAmountForeign),
            vat.LinesWithoutVatCode,
            groups.Count(group => group.VatCodeId is not null && group.RatePercent is null));
    }

    /// <summary>
    /// Rechnet eine Rechnung, in der einzelne Positionen ihre gespeicherten Beträge behalten (R-76:
    /// unveränderte Abschrift einer Gutschrift). Festgehaltene Positionen tragen Netto, Rabatte, Total,
    /// MwSt. und Gesamtbetrag in beiden Währungen unverändert; die übrigen rechnet
    /// <see cref="Calculate(InvoiceAmountsInput, PricingOptions)"/> unter sich.
    /// <list type="bullet">
    /// <item>Je Gruppe (Code, Satz): <c>Basis = Σ T</c> aller Positionen, <c>MwSt = Σ V</c> der festgehaltenen plus die MwSt. der neu gerechneten (R-33; R-35 nur unter diesen).</item>
    /// <item><c>Gross = R5(Σ T + Σ MwSt)</c> wie R-34, Rundung und Zahlbetrag wie R-36, R-37.</item>
    /// </list>
    /// Ohne festgehaltene Position ist das Ergebnis dasselbe wie <see cref="Calculate(InvoiceAmountsInput, PricingOptions)"/>.
    /// </summary>
    /// <param name="input">Kopfwerte und Positionen; <see cref="InvoiceAmountsLine.VatRatePercent"/> einer festgehaltenen Position ist ihr gespeicherter Satz.</param>
    /// <param name="options">Die Schalter des Rechenkerns.</param>
    /// <param name="heldLines">Gespeicherte Beträge je Schlüssel der Position; Schlüssel ohne Position werden nicht beachtet.</param>
    public static InvoiceAmountsResult Calculate(InvoiceAmountsInput input, PricingOptions options, IReadOnlyDictionary<Guid, InvoiceLineAmounts> heldLines)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(heldLines);

        var lines = input.Lines ?? [];
        if (heldLines.Count == 0 || !lines.Any(line => line is not null && heldLines.ContainsKey(line.Key)))
        {
            return Calculate(input, options);
        }

        var free = Calculate(input with { Lines = [.. lines.Where(line => line is null || !heldLines.ContainsKey(line.Key))] }, options);
        var groups = free.VatGroups
            .Select(group => new Group(Guid.Empty, group.VatCodeId, group.RatePercent)
            {
                BaseAmount = group.BaseAmount,
                VatAmount = group.VatAmount,
                BaseAmountForeign = group.BaseAmountForeign,
                VatAmountForeign = group.VatAmountForeign,
            })
            .ToList();

        var resultLines = new InvoiceLineAmounts[lines.Count];
        var freeIndex = 0;
        var heldWithoutCode = 0;
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            if (!heldLines.TryGetValue(line.Key, out var held))
            {
                resultLines[index] = free.Lines[freeIndex++];
                continue;
            }

            var amounts = held with { Key = line.Key };
            resultLines[index] = amounts;
            var group = FindGroup(groups, line);
            group.BaseAmount += amounts.Home.Total;
            group.VatAmount += amounts.VatAmount;
            group.BaseAmountForeign += amounts.Foreign.Total;
            group.VatAmountForeign += amounts.VatAmountForeign;
            if (group.VatCodeId is null)
            {
                heldWithoutCode++;
            }
        }

        var total = resultLines.Sum(line => line.Home.Total);
        var vatAmount = groups.Sum(group => group.VatAmount);
        var gross = input.RoundTotalsToFiveCentimes ? MoneyRounding.RoundToFiveCentimes(total + vatAmount) : total + vatAmount;
        var vatAmountForeign = groups.Sum(group => group.VatAmountForeign);
        var grossForeign = resultLines.Sum(line => line.Foreign.Total) + vatAmountForeign;

        return new InvoiceAmountsResult(
            Array.AsReadOnly(resultLines),
            OrderGroups(groups),
            resultLines.Sum(line => line.Home.Net),
            resultLines.Sum(line => line.Home.Discount),
            vatAmount,
            gross,
            gross - (total + vatAmount),
            Math.Max(0m, gross - input.AdvanceAmount),
            resultLines.Sum(line => line.Foreign.Net),
            resultLines.Sum(line => line.Foreign.Discount),
            vatAmountForeign,
            grossForeign,
            Math.Max(0m, grossForeign - input.AdvanceAmountForeign),
            free.LinesWithoutVatCode + heldWithoutCode,
            groups.Count(group => group.VatCodeId is not null && group.RatePercent is null));
    }

    /// <summary>
    /// R-76: Eine vollständige, unveränderte Abschrift übernimmt Kopfsummen, MwSt.-Gruppen und Rundung
    /// ihrer Quelle unverändert; nur der Zahlbetrag folgt dem eigenen Akonto (R-37). Trägt die Quelle
    /// keine MwSt.-Gruppen (übernommene Rechnung ohne Summen), bleiben die aus den Zeilen gebildeten.
    /// </summary>
    /// <param name="calculated">Ergebnis mit den festgehaltenen Zeilen.</param>
    /// <param name="stored">Gespeicherte Beträge der Quelle.</param>
    /// <param name="advanceAmount">Akonto der Abschrift in Hauswährung.</param>
    /// <param name="advanceAmountForeign">Akonto der Abschrift in Fremdwährung.</param>
    public static InvoiceAmountsResult WithStoredTotals(
        InvoiceAmountsResult calculated,
        InvoiceAmountsResult stored,
        decimal advanceAmount,
        decimal advanceAmountForeign)
    {
        ArgumentNullException.ThrowIfNull(calculated);
        ArgumentNullException.ThrowIfNull(stored);

        var groups = stored.VatGroups is { Count: > 0 } storedGroups ? storedGroups : calculated.VatGroups;
        return calculated with
        {
            VatGroups = groups,
            NetAmount = stored.NetAmount,
            DiscountAmount = stored.DiscountAmount,
            VatAmount = stored.VatAmount,
            GrossAmount = stored.GrossAmount,
            RoundingDifference = stored.RoundingDifference,
            PayableAmount = Math.Max(0m, stored.GrossAmount - advanceAmount),
            NetAmountForeign = stored.NetAmountForeign,
            DiscountAmountForeign = stored.DiscountAmountForeign,
            VatAmountForeign = stored.VatAmountForeign,
            GrossAmountForeign = stored.GrossAmountForeign,
            PayableAmountForeign = Math.Max(0m, stored.GrossAmountForeign - advanceAmountForeign),
            GroupsWithoutRate = groups.Count(group => group.VatCodeId is not null && group.RatePercent is null),
        };
    }

    /// <summary>
    /// R-51: Akonto in Fremdwährung aus dem Akonto in Hauswährung. Formel: <c>R2(advance / k)</c>.
    /// </summary>
    /// <param name="advanceAmount">Akonto in Hauswährung.</param>
    /// <param name="exchangeRate">Voller Kurs; 0 oder kleiner gilt als 1.</param>
    public static decimal AdvanceToForeign(decimal advanceAmount, decimal exchangeRate) =>
        CurrencyConversion.ToForeign(advanceAmount, exchangeRate);

    /// <summary>
    /// R-51: Akonto in Hauswährung aus einer Eingabe in Fremdwährung. Formel:
    /// <c>PriceCalculator.FlatTotalFromForeign(F, k, CHF)</c>, also <c>R2(F × k)</c> und bei Hauswährung
    /// CHF auf 5 Rappen.
    /// </summary>
    /// <param name="advanceAmountForeign">Akonto in Fremdwährung.</param>
    /// <param name="exchangeRate">Voller Kurs; 0 oder kleiner gilt als 1.</param>
    /// <param name="roundToFiveCentimes">Die Hauswährung ist CHF.</param>
    public static decimal AdvanceFromForeign(decimal advanceAmountForeign, decimal exchangeRate, bool roundToFiveCentimes) =>
        PriceCalculator.FlatTotalFromForeign(advanceAmountForeign, exchangeRate, roundToFiveCentimes);

    /// <summary>
    /// R-46, R-47: Preis in Fremdwährung aus dem Preis in Hauswährung. Formel: <c>pf = R2(p / k)</c>.
    /// </summary>
    public static decimal PriceToForeign(decimal unitPrice, decimal exchangeRate) =>
        CurrencyConversion.ToForeign(unitPrice, exchangeRate);

    /// <summary>
    /// R-47: Preis in Hauswährung aus dem Preis in Fremdwährung. Formel: <c>p = R2(pf × k)</c>.
    /// </summary>
    public static decimal PriceFromForeign(decimal unitPriceForeign, decimal exchangeRate) =>
        CurrencyConversion.ToHome(unitPriceForeign, exchangeRate);

    /// <summary>Gruppen: höchster Satz zuerst, Gruppen ohne Satz und ohne Code zuletzt.</summary>
    private static IReadOnlyList<InvoiceVatGroup> OrderGroups(List<Group> groups) =>
        Array.AsReadOnly(groups
            .OrderBy(group => group.VatCodeId is null ? 2 : group.RatePercent is null ? 1 : 0)
            .ThenByDescending(group => group.RatePercent ?? 0m)
            .ThenBy(group => group.VatCodeId ?? Guid.Empty)
            .Select(group => new InvoiceVatGroup(
                group.VatCodeId,
                group.VatCodeId is null ? null : group.RatePercent,
                group.BaseAmount,
                group.VatAmount,
                group.BaseAmountForeign,
                group.VatAmountForeign))
            .ToArray());

    private static Group FindGroup(List<Group> groups, InvoiceAmountsLine line)
    {
        var vatCodeId = line.VatCodeId is { } id && id != Guid.Empty ? id : (Guid?)null;
        var rate = vatCodeId is null ? null : line.VatRatePercent;

        var group = groups.Find(existing => existing.VatCodeId == vatCodeId && existing.RatePercent == rate);
        if (group is null)
        {
            // Schlüssel der Gruppe für den Kern: fortlaufend, nur innerhalb dieser Rechnung gültig.
            group = new Group(new Guid(groups.Count + 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0), vatCodeId, rate);
            groups.Add(group);
        }

        return group;
    }

    /// <summary>R-35: MwSt. je Zeile, Rest der Gruppe an die Zeile mit dem grössten Betrag (bei Gleichstand die erste).</summary>
    private static void Distribute(List<int> lineIndexes, decimal rate, decimal groupVat, Func<int, decimal> total, decimal[] target)
    {
        if (lineIndexes.Count == 0)
        {
            return;
        }

        var sum = 0m;
        var largest = lineIndexes[0];
        foreach (var index in lineIndexes)
        {
            var value = MoneyRounding.Round2(total(index) * rate / Hundred);
            target[index] = value;
            sum += value;
            if (Math.Abs(total(index)) > Math.Abs(total(largest)))
            {
                largest = index;
            }
        }

        target[largest] += groupVat - sum;
    }

    private static decimal Round(PriceHeader header, decimal total) =>
        header.RoundTotalsToFiveCentimes ? MoneyRounding.RoundToFiveCentimes(total) : total;

    private sealed class Group(Guid key, Guid? vatCodeId, decimal? ratePercent)
    {
        public Guid Key { get; } = key;

        public Guid? VatCodeId { get; } = vatCodeId;

        public decimal? RatePercent { get; } = ratePercent;

        public List<int> LineIndexes { get; } = [];

        public decimal BaseAmount { get; set; }

        public decimal VatAmount { get; set; }

        public decimal BaseAmountForeign { get; set; }

        public decimal VatAmountForeign { get; set; }
    }
}
