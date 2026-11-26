using Helios.Shared.Domain.Pricing;

namespace Helios.Shared.Tests.Domain.Pricing;

/// <summary>
/// Bausteine für die Tests des Rechenkerns. Vorgaben nach <c>docs/geschaeft/geschaeftskern-vertrag.md</c>
/// 4.5: Schalter mit den Vorgaben, Kurs 1, Hauswährung CHF, Zeile rabattberechtigt, kein
/// «Pauschalpreis», <c>P1</c> bis <c>P4</c> = 0. Beispielsätze der MwSt.: A 8.1 %, B 2.6 %, C 3.8 %.
/// </summary>
internal static class PricingTestData
{
    public static readonly Guid VatA = new("00000000-0000-0000-0000-00000000000a");
    public static readonly Guid VatB = new("00000000-0000-0000-0000-00000000000b");
    public static readonly Guid VatC = new("00000000-0000-0000-0000-00000000000c");

    /// <summary>MwSt.-Code, für den am Stichtag kein Satz gilt (Schlüssel vorhanden, Wert leer).</summary>
    public static readonly Guid VatWithoutRate = new("00000000-0000-0000-0000-0000000000f0");

    /// <summary>MwSt.-Code, der im Verzeichnis der Sätze gar nicht vorkommt.</summary>
    public static readonly Guid VatUnknown = new("00000000-0000-0000-0000-0000000000f1");

    public static PricingOptions Defaults { get; } = new();

    /// <summary>Alle vier Stellungen der beiden Schalter.</summary>
    public static IReadOnlyList<PricingOptions> AllOptions { get; } =
    [
        new(OptionStagesCountInTotal: true, HeaderDiscountAppliesToFees: true),
        new(OptionStagesCountInTotal: true, HeaderDiscountAppliesToFees: false),
        new(OptionStagesCountInTotal: false, HeaderDiscountAppliesToFees: true),
        new(OptionStagesCountInTotal: false, HeaderDiscountAppliesToFees: false),
    ];

    public static IReadOnlyDictionary<Guid, decimal?> Rates { get; } = new Dictionary<Guid, decimal?>
    {
        [VatA] = 8.1m,
        [VatB] = 2.6m,
        [VatC] = 3.8m,
        [VatWithoutRate] = null,
    };

    public static PriceHeader Header(
        decimal discountPercent = 0m,
        decimal discount2Percent = 0m,
        decimal discount3Percent = 0m,
        decimal discount4Percent = 0m,
        decimal exchangeRate = 1m,
        bool roundTotalsToFiveCentimes = true,
        bool isFlatRate = false,
        decimal flatTotal = 0m,
        decimal flatTotalForeign = 0m) =>
        new(
            discountPercent,
            discount2Percent,
            discount3Percent,
            discount4Percent,
            exchangeRate,
            roundTotalsToFiveCentimes,
            isFlatRate,
            flatTotal,
            flatTotalForeign);

    /// <summary>Eine Position; ohne Angabe ist der Preis in Fremdwährung gleich dem Preis (Kurs 1).</summary>
    public static PriceLine Line(
        PriceLineKind kind,
        decimal quantity,
        decimal unitPrice,
        decimal factor = 1m,
        decimal discountPercent = 0m,
        bool isDiscountAllowed = true,
        bool isFlatPrice = false,
        bool isOptionStage = false,
        decimal? unitPriceForeign = null,
        Guid? vatCodeId = null) =>
        new(
            Guid.NewGuid(),
            kind,
            isOptionStage,
            quantity,
            factor,
            unitPrice,
            unitPriceForeign ?? unitPrice,
            discountPercent,
            isDiscountAllowed,
            isFlatPrice,
            vatCodeId);

    /// <summary>Verkauf, Menge 1, ohne Rabatt: das Zeilentotal ist der Preis.</summary>
    public static PriceLine LineWithTotal(decimal total, Guid? vatCodeId = null, bool isOptionStage = false) =>
        Line(PriceLineKind.Sales, 1m, total, vatCodeId: vatCodeId, isOptionStage: isOptionStage);

    /// <summary>T-05: Dienstleistung q 2, h 3.5, p 95, r 10 (T 598.50).</summary>
    public static PriceLine T05Service(Guid? vatCodeId = null, decimal exchangeRate = 1m) =>
        Line(PriceLineKind.Service, 2m, 95m, factor: 3.5m, discountPercent: 10m,
            unitPriceForeign: CurrencyConversion.ToForeign(95m, exchangeRate), vatCodeId: vatCodeId);

    /// <summary>T-07: Verkauf q 3, h 7, p 12.35, r 0 (T 37.05).</summary>
    public static PriceLine T07Sales(Guid? vatCodeId = null, decimal exchangeRate = 1m) =>
        Line(PriceLineKind.Sales, 3m, 12.35m, factor: 7m,
            unitPriceForeign: CurrencyConversion.ToForeign(12.35m, exchangeRate), vatCodeId: vatCodeId);

    /// <summary>T-08: Miete q 1.5, h 2.25, p 33.33, r 10 (T 101.24).</summary>
    public static PriceLine T08Rent(Guid? vatCodeId = null, decimal exchangeRate = 1m) =>
        Line(PriceLineKind.Rent, 1.5m, 33.33m, factor: 2.25m, discountPercent: 10m,
            unitPriceForeign: CurrencyConversion.ToForeign(33.33m, exchangeRate), vatCodeId: vatCodeId);

    public static PriceCalculation Calculate(PriceHeader header, params PriceLine[] lines) =>
        PriceCalculator.Calculate(header, lines, Defaults);

    public static VatCalculation Vat(PriceHeader header, params PriceLine[] lines) =>
        VatCalculator.Calculate(header, PriceCalculator.Calculate(header, lines, Defaults), lines, Rates, Defaults);

    /// <summary>Summe von Beträgen, Feld für Feld.</summary>
    public static PriceAmounts Sum(IEnumerable<PriceAmounts> amounts) => amounts.Aggregate(
        PriceAmounts.Zero,
        (sum, line) => new PriceAmounts(
            sum.Net + line.Net,
            sum.Discount1 + line.Discount1,
            sum.Discount2 + line.Discount2,
            sum.Discount3 + line.Discount3,
            sum.Discount4 + line.Discount4,
            sum.Total + line.Total));

    /// <summary>Zufälliger, aber wiederholbarer Kopf; ganze Zahlen geteilt durch Zehnerpotenzen, keine Gleitkommazahlen.</summary>
    public static PriceHeader RandomHeader(int seed, bool isFlatRate = false)
    {
        var random = new Random(seed);
        decimal[] headerDiscounts = [0m, 0m, 5m, 12.5m];

        return Header(
            discountPercent: headerDiscounts[random.Next(headerDiscounts.Length)],
            discount2Percent: random.Next(0, 3) == 0 ? 0m : random.Next(0, 1_001) / 100m,
            discount3Percent: random.Next(0, 3) == 0 ? 0m : random.Next(0, 1_001) / 100m,
            discount4Percent: random.Next(0, 3) == 0 ? 0m : random.Next(0, 1_001) / 100m,
            exchangeRate: random.Next(1, 30_000) / 10_000m,
            roundTotalsToFiveCentimes: random.Next(0, 4) != 0,
            isFlatRate: isFlatRate,
            flatTotal: isFlatRate ? random.Next(0, 10_000_000) / 100m : 0m);
    }

    /// <summary>
    /// Zufällige, aber wiederholbare Positionen aller Arten mit Preisen auf drei Stellen, damit die
    /// Zeilenrundung greift. Mit <paramref name="withVatGaps"/> auch Zeilen ohne Code und Codes ohne Satz.
    /// </summary>
    public static PriceLine[] RandomLines(int seed, int count, decimal exchangeRate, bool withVatGaps = true)
    {
        var random = new Random(seed);
        var kinds = PriceLineKinds.DisplayOrder;
        var codes = withVatGaps
            ? new Guid?[] { VatA, VatB, VatC, VatWithoutRate, VatUnknown, null }
            : new Guid?[] { VatA, VatB, VatC };

        var lines = new PriceLine[count];
        for (var index = 0; index < count; index++)
        {
            var unitPrice = random.Next(-50_000, 500_000) / 1_000m;
            lines[index] = new PriceLine(
                Guid.NewGuid(),
                kinds[random.Next(kinds.Count)],
                IsOptionStage: random.Next(0, 4) == 0,
                Quantity: random.Next(-300, 3_000) / 100m,
                Factor: random.Next(0, 1_200) / 100m,
                UnitPrice: unitPrice,
                UnitPriceForeign: CurrencyConversion.ToForeign(unitPrice, exchangeRate),
                DiscountPercent: random.Next(0, 10_001) / 100m,
                IsDiscountAllowed: random.Next(0, 3) != 0,
                IsFlatPrice: random.Next(0, 5) == 0,
                VatCodeId: codes[random.Next(codes.Length)]);
        }

        return lines;
    }

    /// <summary>Gemischte Reihenfolge (Fisher-Yates mit festem Startwert).</summary>
    public static PriceLine[] Shuffle(IReadOnlyList<PriceLine> lines, int seed)
    {
        var random = new Random(seed);
        var shuffled = lines.ToArray();
        for (var index = shuffled.Length - 1; index > 0; index--)
        {
            var other = random.Next(index + 1);
            (shuffled[index], shuffled[other]) = (shuffled[other], shuffled[index]);
        }

        return shuffled;
    }
}
