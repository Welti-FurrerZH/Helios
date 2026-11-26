using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferPositions;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Business;

/// <summary>
/// Eine Position, wie sie in Offerte und Auftrag gleich erfasst wird. Der Schlüssel ist in beiden
/// Modulen die Id der Position, damit die Ergebnisse des Rechenkerns Zeile für Zeile vergleichbar sind.
/// </summary>
internal sealed record LineSpec(
    string ItemNumber,
    PriceLineKind Kind,
    decimal Quantity,
    decimal Factor,
    decimal UnitPrice,
    decimal DiscountPercent,
    Guid? VatCodeId,
    bool IsDiscountAllowed = true,
    bool IsFlatPrice = false,
    bool InOptionStage = false,
    int SortOrder = 1)
{
    public Guid Key { get; } = Guid.CreateVersion7();

    public Guid ItemId { get; } = Guid.CreateVersion7();

    public string ItemName => "Artikel " + ItemNumber;
}

/// <summary>Angaben des Kopfs, die in die Rechnung eingehen, gleich für Offerte und Auftrag.</summary>
internal sealed record PricingScenario(
    string Name,
    decimal DiscountPercent,
    bool IsForeign,
    bool IsFlatRate,
    decimal FlatTotal,
    bool HomeCurrencyIsChf,
    PricingOptions Options)
{
    public Guid? CurrencyId => IsForeign ? BusinessSamples.Euro : null;

    public decimal ExchangeRate => IsForeign ? BusinessSamples.EuroRate : 1m;

    /// <summary>Pauschalbetrag in Fremdwährung, wie ihn beide Masken aus dem Betrag in Hauswährung bilden (RK-10).</summary>
    public decimal FlatTotalForeign => IsForeign ? PriceCalculator.FlatTotalToForeign(FlatTotal, BusinessSamples.EuroRate) : FlatTotal;

    public override string ToString() => Name;
}

/// <summary>Feste Angaben der Tests des Verbunds (Paket V3-R).</summary>
internal static class BusinessSamples
{
    public static readonly DateOnly Today = new(2026, 11, 25);
    public static readonly DateTimeOffset Now = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    public static readonly Guid Department = Guid.Parse("b3000000-0000-4000-8000-0000000000d1");
    public static readonly Guid Branch = Guid.Parse("b3000000-0000-4000-8000-0000000000b1");
    public static readonly Guid OtherBranch = Guid.Parse("b3000000-0000-4000-8000-0000000000b2");

    /// <summary>Kunde des Dossiers: Debitor des Auftrags (Vertrag 2.7).</summary>
    public static readonly Guid DossierCustomer = Guid.Parse("b3000000-0000-4000-8000-0000000000c1");

    /// <summary>Kunde der Offerte; gilt im Auftrag nur ohne Dossier.</summary>
    public static readonly Guid OfferCustomer = Guid.Parse("b3000000-0000-4000-8000-0000000000c2");

    public static readonly Guid OfferAddress = Guid.Parse("b3000000-0000-4000-8000-0000000000a1");
    public static readonly Guid InvoiceAddress = Guid.Parse("b3000000-0000-4000-8000-0000000000a2");

    public static readonly Guid Anna = Guid.Parse("b3000000-0000-4000-8000-00000000000a");
    public static readonly Guid Beat = Guid.Parse("b3000000-0000-4000-8000-00000000000b");
    public static readonly Guid Vera = Guid.Parse("b3000000-0000-4000-8000-00000000000c");

    public static readonly Guid HomeCurrency = Guid.Parse("b3000000-0000-4000-8000-0000000000e0");
    public static readonly Guid Euro = Guid.Parse("b3000000-0000-4000-8000-0000000000e1");

    /// <summary>Kurs aus den Beispielen des Vertrags (T-04, T-16).</summary>
    public const decimal EuroRate = 0.9345m;

    /// <summary>MwSt.-Codes der Beispielsätze des Vertrags 4.5: A 8.1 %, B 2.6 %, C 3.8 %; dazu ein Code ohne Satz.</summary>
    public static readonly Guid VatA = Guid.Parse("b3000000-0000-4000-8000-00000000f0a1");
    public static readonly Guid VatB = Guid.Parse("b3000000-0000-4000-8000-00000000f0b2");
    public static readonly Guid VatC = Guid.Parse("b3000000-0000-4000-8000-00000000f0c3");
    public static readonly Guid VatWithoutRate = Guid.Parse("b3000000-0000-4000-8000-00000000f0ff");

    public static IReadOnlyDictionary<Guid, decimal?> VatRates { get; } = new Dictionary<Guid, decimal?>
    {
        [VatA] = 8.1m,
        [VatB] = 2.6m,
        [VatC] = 3.8m,
        [VatWithoutRate] = null,
    };

    /// <summary>
    /// Alle Arten und Sonderfälle in einer Offerte: Dienstleistung, Verkauf, Miete, Lagermiete, Gebühr,
    /// Pauschal national und international, «Pauschalpreis», nicht rabattberechtigt, Gutschrift,
    /// Option, ohne MwSt.-Code und mit einem Code ohne Satz. Die Sortierung weicht absichtlich von der
    /// Reihenfolge der Arten ab: Die Anzeige ordnet nach Art (Vertrag 4.2, <c>DisplayOrder</c>).
    /// </summary>
    public static IReadOnlyList<LineSpec> AllKinds() =>
    [
        new("V-100", PriceLineKind.Sales, 3m, 7m, 12.35m, 0m, VatB, SortOrder: 1),
        new("D-100", PriceLineKind.Service, 2m, 3.5m, 95m, 10m, VatA, SortOrder: 2),
        new("M-100", PriceLineKind.Rent, 1.5m, 2.25m, 33.33m, 10m, VatA, SortOrder: 3),
        new("L-100", PriceLineKind.WarehouseRent, 2m, 3m, 45.55m, 5m, VatA, SortOrder: 4),
        new("G-100", PriceLineKind.Fee, 1m, 0m, 200m, 10m, VatC, SortOrder: 5),
        new("P-600", PriceLineKind.FlatNational, 1m, 0m, 1500m, 0m, VatA, SortOrder: 6),
        new("P-700", PriceLineKind.FlatInternational, 1m, 0m, 2450.40m, 2.5m, VatA, SortOrder: 7),
        new("D-200", PriceLineKind.Service, 2m, 3.5m, 95m, 10m, VatA, IsFlatPrice: true, SortOrder: 8),
        new("V-200", PriceLineKind.Sales, 1m, 0m, 100m, 10m, VatB, IsDiscountAllowed: false, SortOrder: 9),
        new("V-300", PriceLineKind.Sales, -0.5m, 0m, 20.01m, 0m, VatB, SortOrder: 10),
        new("X-100", PriceLineKind.Other, 1m, 0m, 10m, 0m, null, SortOrder: 11),
        new("V-400", PriceLineKind.Sales, 1m, 0m, 19.95m, 0m, VatWithoutRate, SortOrder: 12),
        new("D-300", PriceLineKind.Service, 1m, 4m, 88m, 0m, VatA, InOptionStage: true, SortOrder: 1),
    ];

    /// <summary>Die Köpfe des Tests T-30; Vorgabe sind die Schalter des Originals.</summary>
    public static IReadOnlyDictionary<string, PricingScenario> Scenarios { get; } = new[]
    {
        new PricingScenario("CHF ohne Gesamtrabatt", 0m, IsForeign: false, IsFlatRate: false, 0m, HomeCurrencyIsChf: true, new PricingOptions()),
        new PricingScenario("Gesamtrabatt 5 %", 5m, IsForeign: false, IsFlatRate: false, 0m, HomeCurrencyIsChf: true, new PricingOptions()),
        new PricingScenario("Fremdwährung mit Gesamtrabatt 7.5 %", 7.5m, IsForeign: true, IsFlatRate: false, 0m, HomeCurrencyIsChf: true, new PricingOptions()),
        new PricingScenario("Pauschal in Fremdwährung", 3m, IsForeign: true, IsFlatRate: true, 5000m, HomeCurrencyIsChf: true, new PricingOptions()),
        new PricingScenario("Hauswährung nicht CHF", 2m, IsForeign: false, IsFlatRate: false, 0m, HomeCurrencyIsChf: false, new PricingOptions()),
        new PricingScenario(
            "Schalter umgestellt",
            5m,
            IsForeign: true,
            IsFlatRate: false,
            0m,
            HomeCurrencyIsChf: true,
            new PricingOptions(OptionStagesCountInTotal: false, HeaderDiscountAppliesToFees: false)),
    }.ToDictionary(scenario => scenario.Name, StringComparer.Ordinal);

    /// <summary>Die Bedingungen des Auftragskopfs zu einem Kopf; die Rabattstufen 2–4 führt die Offerte nicht (W-10).</summary>
    public static OrderPricingTerms OrderTerms(PricingScenario scenario) =>
        new(
            scenario.DiscountPercent,
            0m,
            0m,
            0m,
            scenario.CurrencyId,
            scenario.ExchangeRate,
            scenario.IsFlatRate,
            scenario.FlatTotal,
            scenario.FlatTotalForeign);

    /// <summary>
    /// Dieselben Positionen im Auftrag, wie sie die Maske anlegt: Art als Gruppe mit Kennzeichen
    /// Lagermiete, Preis in Fremdwährung <c>R2(p / k)</c> (R-16).
    /// </summary>
    public static IReadOnlyList<OrderPosition> OrderPositions(
        IReadOnlyList<LineSpec> lines,
        PricingScenario scenario,
        OrderEntryId orderId,
        OrderTaskId fixedTask,
        OrderTaskId optionTask)
    {
        var terms = OrderTerms(scenario);
        var sequence = 0;
        return lines
            .Select(line => OrderPosition.Create(
                OrderPositionId.From(line.Key),
                orderId,
                line.InOptionStage ? optionTask : fixedTask,
                ++sequence,
                new OrderPositionItem(
                    line.ItemId,
                    line.ItemNumber,
                    line.ItemName,
                    1,
                    PriceLineKinds.ToGroupTypeNumber(line.Kind),
                    line.Kind == PriceLineKind.WarehouseRent,
                    line.IsDiscountAllowed,
                    line.IsFlatPrice,
                    line.VatCodeId),
                new OrderPositionData
                {
                    Quantity = line.Quantity,
                    Factor = line.Factor,
                    UnitPrice = line.UnitPrice,
                    UnitPriceForeign = OrderPricingMapping.ForeignUnitPrice(line.UnitPrice, terms),
                    DiscountPercent = line.DiscountPercent,
                }))
            .ToList();
    }
}

/// <summary>Uhr mit festem Zeitpunkt: 25.11.2026, 09:00 UTC.</summary>
internal sealed class FixedClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = BusinessSamples.Now;

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => UtcNow;
}

/// <summary>
/// Eine gerechnete Offerte mit fester und optionaler Etappe, Adressen und Positionen. Gerechnet wird
/// wie in der Anwendung mit <see cref="OfferRecalculator"/> (über <see cref="OfferPricingMapping"/>);
/// Hauswährung und MwSt.-Sätze liefern Attrappen der Ports.
/// </summary>
internal sealed class OfferSample
{
    private OfferSample(Offer offer, OfferStage fixedStage, OfferStage optionStage, IReadOnlyList<OfferPosition> positions)
    {
        Offer = offer;
        FixedStage = fixedStage;
        OptionStage = optionStage;
        Positions = positions;
    }

    public Offer Offer { get; }

    public OfferStage FixedStage { get; }

    public OfferStage OptionStage { get; }

    public IReadOnlyList<OfferPosition> Positions { get; }

    /// <summary>Die Summenzeile der Offerte, wie sie die letzte Rechnung hinterlassen hat.</summary>
    public OfferTotals? Totals { get; private set; }

    /// <summary>Das Ergebnis der letzten Rechnung.</summary>
    public OfferRecalculationResult Result { get; private set; } = null!;

    /// <summary>Legt die Offerte an und rechnet sie einmal.</summary>
    /// <param name="scenario">Kopf der Rechnung.</param>
    /// <param name="lines">Die Positionen.</param>
    /// <param name="number">Offertnummer.</param>
    public static async Task<OfferSample> CreateAsync(PricingScenario scenario, IReadOnlyList<LineSpec> lines, string number = "ZH2026-1001")
    {
        var offer = Offer.Create(
            new OfferData
            {
                Title = "Umzug Zürich–Bern",
                OfferDate = new DateOnly(2026, 11, 2),
                DepartmentId = BusinessSamples.Department,
                BranchId = BusinessSamples.Branch,
                ClerkUserId = BusinessSamples.Anna,
                ConsultantUserId = BusinessSamples.Vera,
                SalesUserId = BusinessSamples.Beat,
                CustomerId = BusinessSamples.OfferCustomer,
                AddressId = BusinessSamples.OfferAddress,
                InvoiceAddressId = BusinessSamples.InvoiceAddress,
                ContactPerson1 = "Anna Muster",
                ContactPhone1 = "044 000 00 00",
                ContactFax = "KST 4711",
                ContactEmail = "anna@example.invalid",
                Reference = "Ref. 2026/17",
                IsSurveyRequired = true,
                SurveyDate = new DateOnly(2026, 11, 10),
                VolumeText = "45 m3",
                ObjectText = "4.5-Zimmer-Wohnung",
                Language = "fr",
                IntroText = "<p>Sehr geehrte Frau Muster</p>",
                OurServicesText = "<p>Wir zügeln für Sie.</p>",
                ClosingText = "<p>Freundliche Grüsse</p>",
            },
            number,
            OfferId.New());
        offer.ChangePricing(new OfferPricingData(
            null,
            scenario.CurrencyId,
            scenario.ExchangeRate,
            scenario.IsFlatRate,
            scenario.FlatTotal,
            scenario.FlatTotalForeign,
            scenario.DiscountPercent));

        var fixedStage = offer.AddStage(new OfferStageData(
            "Umzug",
            "<p>Zügeln mit Möbellift</p>",
            new DateOnly(2026, 12, 3),
            new DateOnly(2026, 12, 4),
            new TimeOnly(7, 0),
            new TimeOnly(17, 30),
            "ab 7 Uhr",
            IsOption: false));
        offer.AddStageAddress(fixedStage.Id, new OfferStageAddressData
        {
            TypeNumber = 1,
            Name = "Muster",
            FirstName = "Anna",
            Street1 = "Bahnhofstrasse 1",
            Zip = "8001",
            City = "Zürich",
            Floor = "3. OG",
        });
        offer.AddStageAddress(fixedStage.Id, new OfferStageAddressData
        {
            TypeNumber = 2,
            CompanyName = "Muster AG",
            Street1 = "Bundesplatz 3",
            Street2 = "Hintereingang",
            Zip = "3003",
            City = "Bern",
        });
        var optionStage = offer.AddStage(new OfferStageData("Option Endreinigung", null, null, null, null, null, "nach Absprache", IsOption: true));

        var positions = lines
            .Select(line => OfferPosition.Create(
                OfferPositionId.From(line.Key),
                offer.Id.Value,
                (line.InOptionStage ? optionStage : fixedStage).Id.Value,
                line.Kind,
                line.SortOrder,
                new OfferPositionItem(line.ItemId, line.ItemNumber, line.ItemName, 1, line.IsDiscountAllowed, line.IsFlatPrice, line.VatCodeId),
                new OfferPositionValues(line.Quantity, line.Factor, line.UnitPrice, line.UnitPrice, line.DiscountPercent)))
            .ToList();

        var sample = new OfferSample(offer, fixedStage, optionStage, positions);
        await sample.RecalculateAsync(scenario);
        return sample;
    }

    /// <summary>Rechnet die Offerte wie <c>IOfferRecalculator</c> nach einer Änderung.</summary>
    public async Task RecalculateAsync(PricingScenario scenario)
    {
        ArgumentNullException.ThrowIfNull(scenario);

        var totals = Substitute.For<IOfferTotalsRepository>();
        totals.GetByIdAsync(Arg.Any<OfferTotalsId>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(Totals));
        totals.AddAsync(Arg.Do<OfferTotals>(row => Totals = row), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        var vatRates = Substitute.For<IOfferVatRates>();
        vatRates.GetRatesOnAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(FluentResults.Result.Ok(BusinessSamples.VatRates)));

        var currencyRates = Substitute.For<IOfferCurrencyRates>();
        currencyRates.GetHomeCurrencyAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(FluentResults.Result.Ok<OfferHomeCurrency?>(
                new OfferHomeCurrency(BusinessSamples.HomeCurrency, scenario.HomeCurrencyIsChf ? "CHF" : "EUR"))));

        var recalculator = new OfferRecalculator(
            Substitute.For<IOfferRepository>(),
            Substitute.For<IOfferPositionRepository>(),
            totals,
            vatRates,
            currencyRates,
            scenario.Options,
            new FixedClock());

        Result = await recalculator.RecalculateAsync(Offer, Positions, CancellationToken.None);
    }
}
