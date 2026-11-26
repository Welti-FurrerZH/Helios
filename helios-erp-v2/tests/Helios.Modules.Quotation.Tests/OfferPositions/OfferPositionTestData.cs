using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Tests.OfferPositions;

/// <summary>Kurzformen für Positionen, Köpfe und MwSt.-Sätze in den Tests des Pakets 2.</summary>
internal static class PositionData
{
    public static readonly Guid OfferId = Guid.Parse("6a1f0c00-0000-4000-8000-000000000001");
    public static readonly Guid FixedStage = Guid.Parse("6a1f0c00-0000-4000-8000-0000000000a1");
    public static readonly Guid OptionStage = Guid.Parse("6a1f0c00-0000-4000-8000-0000000000a2");
    public static readonly Guid Euro = Guid.Parse("6a1f0c00-0000-4000-8000-0000000000e1");
    public static readonly Guid Dollar = Guid.Parse("6a1f0c00-0000-4000-8000-0000000000e2");

    /// <summary>MwSt.-Codes der Beispielsätze des Vertrags 4.5: A 8.1 %, B 2.6 %, C 3.8 %.</summary>
    public static readonly Guid VatA = Guid.Parse("6a1f0c00-0000-4000-8000-00000000c0a1");
    public static readonly Guid VatB = Guid.Parse("6a1f0c00-0000-4000-8000-00000000c0b2");
    public static readonly Guid VatC = Guid.Parse("6a1f0c00-0000-4000-8000-00000000c0c3");
    public static readonly Guid VatWithoutRate = Guid.Parse("6a1f0c00-0000-4000-8000-00000000c0ff");

    public static readonly DateTimeOffset Now = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    public static IReadOnlyDictionary<Guid, decimal?> Rates { get; } = new Dictionary<Guid, decimal?>
    {
        [VatA] = 8.1m,
        [VatB] = 2.6m,
        [VatC] = 3.8m,
        [VatWithoutRate] = null,
    };

    public static IReadOnlyDictionary<Guid, decimal?> NoRates { get; } = new Dictionary<Guid, decimal?>();

    /// <summary>Kopf ohne Fremdwährung, ohne Pauschal und ohne Gesamtrabatt.</summary>
    public static OfferPricingTerms Terms(
        decimal discountPercent = 0m,
        Guid? currencyId = null,
        decimal exchangeRate = 1m,
        bool isFlatRate = false,
        decimal flatTotal = 0m,
        decimal flatTotalForeign = 0m) =>
        new(discountPercent, currencyId, exchangeRate, isFlatRate, flatTotal, flatTotalForeign);

    public static OfferPositionItem Item(bool isDiscountAllowed = true, bool isFlatPrice = false, Guid? vatCodeId = null, string number = "A-100", string name = "Umzugsmitarbeiter") =>
        new(Guid.NewGuid(), number, name, UnitNumber: 1, isDiscountAllowed, isFlatPrice, vatCodeId);

    /// <summary>
    /// Eine Position wie nach dem Einfügen. Ohne Angabe ist der Preis in Fremdwährung gleich dem
    /// Preis (keine Fremdwährung).
    /// </summary>
    public static OfferPosition Position(
        PriceLineKind kind,
        decimal quantity,
        decimal period,
        decimal unitPrice,
        decimal discountPercent = 0m,
        bool isDiscountAllowed = true,
        bool isFlatPrice = false,
        Guid? vatCodeId = null,
        Guid? stageId = null,
        decimal? unitPriceForeign = null,
        int sortOrder = 1) =>
        OfferPosition.Create(
            OfferPositionId.New(),
            OfferId,
            stageId ?? FixedStage,
            kind,
            sortOrder,
            Item(isDiscountAllowed, isFlatPrice, vatCodeId),
            new OfferPositionValues(quantity, period, unitPrice, unitPriceForeign ?? unitPrice, discountPercent));

    /// <summary>Dienstleistung aus T-05: q 2, h 3.5, p 95, r 10.</summary>
    public static OfferPosition ServiceT05(Guid? vatCodeId = null, Guid? stageId = null) =>
        Position(PriceLineKind.Service, 2m, 3.5m, 95m, 10m, vatCodeId: vatCodeId, stageId: stageId);

    /// <summary>Verkauf aus T-07: q 3, h 7, p 12.35, r 0.</summary>
    public static OfferPosition SalesT07(Guid? vatCodeId = null) =>
        Position(PriceLineKind.Sales, 3m, 7m, 12.35m, vatCodeId: vatCodeId);

    /// <summary>Miete aus T-08: q 1.5, h 2.25, p 33.33, r 10.</summary>
    public static OfferPosition RentT08(Guid? vatCodeId = null) =>
        Position(PriceLineKind.Rent, 1.5m, 2.25m, 33.33m, 10m, vatCodeId: vatCodeId);

    public static bool IsOption(Guid stageId) => stageId == OptionStage;

    /// <summary>Rechnet wie die Anwendung, mit den Vorgaben des Rechenkerns.</summary>
    public static OfferRecalculationResult Recalculate(
        OfferPricingTerms terms,
        OfferTotals totals,
        IReadOnlyList<OfferPosition> positions,
        bool homeCurrencyIsChf = true,
        IReadOnlyDictionary<Guid, decimal?>? rates = null,
        PricingOptions? options = null) =>
        OfferRecalculation.Recalculate(
            terms,
            homeCurrencyIsChf,
            positions,
            IsOption,
            totals,
            rates ?? Rates,
            options ?? new PricingOptions(),
            Now);
}
