using FluentAssertions;
using Helios.Api.Integration.Order.Orders;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Quotation.Application.OfferCalculations;
using Helios.Modules.Quotation.Application.OfferHandover;
using Helios.Modules.Quotation.Application.OfferPositions;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Pricing;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Business;

/// <summary>
/// Test T-30 des Geschäftskern-Vertrags (4.5): Offerte und Auftrag rechnen dieselben Zeilen gleich,
/// und die Abschrift nach 2.7 (<see cref="QuotationHandoverMapping"/>) erhält Beträge und Reihenfolge.
/// </summary>
/// <remarks>
/// Die Offerte rechnet über <see cref="OfferRecalculator"/> (Abbildung <see cref="OfferPricingMapping"/>),
/// der Auftrag über <see cref="OrderRecalculation"/> (Abbildung <see cref="OrderPricingMapping"/>), die
/// MwSt. des Auftrags wie <c>GetOrderTotals</c> mit <see cref="OrderRecalculation.Summarize"/> und
/// <see cref="VatCalculator"/>. Verglichen wird das ganze Ergebnis des Rechenkerns: jede Zeile, die
/// Summen, die Summen der Optionen, die Summen je Art und die MwSt.
/// </remarks>
public sealed class OfferOrderPricingParityTests
{
    public static TheoryData<string> Scenarios => new(BusinessSamples.Scenarios.Keys);

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task T30_Offerte_und_Auftrag_rechnen_dieselben_Positionen_gleich(string scenarioName)
    {
        var scenario = BusinessSamples.Scenarios[scenarioName];
        var lines = BusinessSamples.AllKinds();
        var offer = await OfferSample.CreateAsync(scenario, lines);

        var orderId = OrderEntryId.New();
        var fixedTask = OrderTaskId.New();
        var optionTask = OrderTaskId.New();
        var positions = BusinessSamples.OrderPositions(lines, scenario, orderId, fixedTask, optionTask);
        var terms = BusinessSamples.OrderTerms(scenario);
        var totals = OrderTotals.Create(orderId);

        var calculated = OrderRecalculation.Recalculate(
            terms,
            scenario.HomeCurrencyIsChf,
            positions,
            task => task == optionTask,
            totals,
            scenario.Options,
            BusinessSamples.Now);
        var (header, priceLines, summarized) = OrderRecalculation.Summarize(
            terms,
            scenario.HomeCurrencyIsChf,
            positions,
            task => task == optionTask,
            scenario.Options);
        var vat = VatCalculator.Calculate(header, summarized, priceLines, BusinessSamples.VatRates, scenario.Options);

        calculated.Should().BeEquivalentTo(offer.Result.Prices, options => options.ComparingRecordsByMembers().WithStrictOrdering());
        summarized.Should().BeEquivalentTo(calculated, options => options.ComparingRecordsByMembers().WithStrictOrdering());
        vat.Should().BeEquivalentTo(offer.Result.Vat, options => options.ComparingRecordsByMembers().WithStrictOrdering());

        // Gespeichert werden in beiden Modulen dieselben Zeilenbeträge und derselbe wirksame Rabatt.
        foreach (var (offerPosition, orderPosition) in offer.Positions.Zip(positions))
        {
            orderPosition.DiscountPercent.Should().Be(offerPosition.DiscountPercent, offerPosition.ItemNumber);
            orderPosition.UnitPriceForeign.Should().Be(offerPosition.UnitPriceForeign, offerPosition.ItemNumber);
            orderPosition.HomeAmounts.Should().Be(
                new PriceAmounts(offerPosition.NetAmount, offerPosition.DiscountAmount, 0m, 0m, 0m, offerPosition.TotalAmount),
                offerPosition.ItemNumber);
            orderPosition.ForeignAmounts.Should().Be(
                new PriceAmounts(offerPosition.NetAmountForeign, offerPosition.DiscountAmountForeign, 0m, 0m, 0m, offerPosition.TotalAmountForeign),
                offerPosition.ItemNumber);
        }

        totals.HomeAmounts.Should().Be(calculated.LineTotals.Home);
        totals.ForeignAmounts.Should().Be(calculated.LineTotals.Foreign);
    }

    [Fact]
    public async Task T30_Der_Vergleich_deckt_alle_Arten_Rabatte_Optionen_und_MwSt_Faelle_ab()
    {
        // Schutz gegen einen Vergleich, der nur zufällig gleich ist: Die Beispieldaten müssen jeden
        // Fall wirklich erreichen.
        var scenario = BusinessSamples.Scenarios["Fremdwährung mit Gesamtrabatt 7.5 %"];
        var offer = await OfferSample.CreateAsync(scenario, BusinessSamples.AllKinds());
        var prices = offer.Result.Prices;

        prices.KindTotals.Select(total => total.Kind).Should().Equal(
            PriceLineKind.Service,
            PriceLineKind.Sales,
            PriceLineKind.Rent,
            PriceLineKind.WarehouseRent,
            PriceLineKind.Fee,
            PriceLineKind.FlatNational,
            PriceLineKind.FlatInternational,
            PriceLineKind.Other);
        prices.OptionTotals.Home.Total.Should().BeGreaterThan(0m);
        prices.Totals.Home.Discount.Should().BeGreaterThan(0m);
        prices.Totals.Foreign.Total.Should().NotBe(prices.Totals.Home.Total);
        prices.Lines.Select(line => line.EffectiveDiscountPercent).Should().Contain(0m).And.Contain(7.5m);
        offer.Result.Vat.Lines.Select(line => line.VatCodeId).Should().BeEquivalentTo(new[] { BusinessSamples.VatA, BusinessSamples.VatB, BusinessSamples.VatC });
        offer.Result.Vat.VatCodesWithoutRate.Should().Equal(BusinessSamples.VatWithoutRate);
        offer.Result.Vat.LinesWithoutVatCode.Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task Die_Abschrift_nach_Vertrag_2_7_erhaelt_Betraege_und_Reihenfolge(string scenarioName)
    {
        var scenario = BusinessSamples.Scenarios[scenarioName];
        var offer = await OfferSample.CreateAsync(scenario, BusinessSamples.AllKinds());
        var displayed = await DisplayedPositionsAsync(offer);

        var handover = QuotationHandoverMapping.FromSnapshot(await SnapshotAsync(offer));

        // Reihenfolge: Etappen nach Nummer, Positionen je Etappe in der Reihenfolge der Anzeige.
        handover.Tasks.Select(task => (task.Number, task.IsOption))
            .Should().Equal((offer.FixedStage.Number, false), (offer.OptionStage.Number, true));
        handover.Tasks[0].Positions.Select(position => position.ItemNumber).Should().Equal(
            "D-100", "D-200", "V-100", "V-200", "V-300", "V-400", "M-100", "L-100", "G-100", "P-600", "P-700", "X-100");
        handover.Tasks[1].Positions.Select(position => position.ItemNumber).Should().Equal("D-300");
        handover.Tasks.SelectMany(task => task.Positions).Select(position => position.ItemNumber)
            .Should().Equal(displayed.Select(position => position.ItemNumber));

        // Beträge unverändert, Art als Gruppe mit Kennzeichen Lagermiete.
        foreach (var (copy, original) in handover.Tasks.SelectMany(task => task.Positions).Zip(displayed))
        {
            copy.GroupTypeNumber.Should().Be(PriceLineKinds.ToGroupTypeNumber(original.Kind), original.ItemNumber);
            copy.IsWarehouseRent.Should().Be(original.Kind == PriceLineKind.WarehouseRent, original.ItemNumber);
            (copy.Quantity, copy.Factor, copy.UnitPrice, copy.UnitPriceForeign, copy.DiscountPercent)
                .Should().Be((original.Quantity, original.Period, original.UnitPrice, original.UnitPriceForeign, original.DiscountPercent), original.ItemNumber);
            new PriceAmounts(copy.NetAmount, copy.Discount1Amount, copy.Discount2Amount, copy.Discount3Amount, copy.Discount4Amount, copy.TotalAmount)
                .Should().Be(new PriceAmounts(original.NetAmount, original.DiscountAmount, 0m, 0m, 0m, original.TotalAmount), original.ItemNumber);
            new PriceAmounts(
                    copy.NetAmountForeign,
                    copy.Discount1AmountForeign,
                    copy.Discount2AmountForeign,
                    copy.Discount3AmountForeign,
                    copy.Discount4AmountForeign,
                    copy.TotalAmountForeign)
                .Should().Be(new PriceAmounts(original.NetAmountForeign, original.DiscountAmountForeign, 0m, 0m, 0m, original.TotalAmountForeign), original.ItemNumber);
        }

        handover.ExchangeRate.Should().Be(scenario.ExchangeRate);
        (handover.DiscountPercent, handover.Discount2Percent, handover.Discount3Percent, handover.Discount4Percent)
            .Should().Be((scenario.DiscountPercent, 0m, 0m, 0m));
        (handover.IsFlatRate, handover.FlatTotal, handover.FlatTotalForeign)
            .Should().Be((scenario.IsFlatRate, scenario.FlatTotal, scenario.FlatTotalForeign));

        // Im Auftrag: Summen aus den übernommenen Zeilen (Umwandlung) und eine spätere Neuberechnung
        // ergeben dasselbe wie die Offerte.
        var orderId = OrderEntryId.New();
        var (positions, optionTasks) = CopyLikeTheOrder(handover, orderId);
        var terms = new OrderPricingTerms(
            handover.DiscountPercent,
            handover.Discount2Percent,
            handover.Discount3Percent,
            handover.Discount4Percent,
            handover.CurrencyId,
            handover.ExchangeRate,
            handover.IsFlatRate,
            handover.FlatTotal,
            handover.FlatTotalForeign);
        var (_, _, summarized) = OrderRecalculation.Summarize(terms, scenario.HomeCurrencyIsChf, positions, optionTasks.Contains, scenario.Options);
        ShouldMatchOffer(summarized, offer, displayed);

        var recalculated = OrderRecalculation.Recalculate(
            terms,
            scenario.HomeCurrencyIsChf,
            positions,
            optionTasks.Contains,
            OrderTotals.Create(orderId),
            scenario.Options,
            BusinessSamples.Now);
        ShouldMatchOffer(recalculated, offer, displayed);
    }

    /// <summary>Summen, Optionen und Arten wie die Offerte; Zeilen in der Reihenfolge der Anzeige der Offerte.</summary>
    private static void ShouldMatchOffer(PriceCalculation order, OfferSample offer, IReadOnlyList<OfferPositionDto> displayed)
    {
        var expected = offer.Result.Prices;
        order.Totals.Should().Be(expected.Totals);
        order.LineTotals.Should().Be(expected.LineTotals);
        order.OptionTotals.Should().Be(expected.OptionTotals);
        order.KindTotals.Should().Equal(expected.KindTotals);

        var expectedLines = displayed
            .Select(position => expected.Lines.Single(line => line.Key == position.Id))
            .Select(line => (line.EffectiveDiscountPercent, line.Home, line.Foreign));
        order.Lines.Select(line => (line.EffectiveDiscountPercent, line.Home, line.Foreign)).Should().Equal(expectedLines);
    }

    /// <summary>Wie <c>OrderHandoverWriter</c> des Auftrags: Positionen je Etappe in der Folge der Übergabe, Beträge unverändert.</summary>
    private static (IReadOnlyList<OrderPosition> Positions, IReadOnlySet<OrderTaskId> OptionTasks) CopyLikeTheOrder(QuotationHandover handover, OrderEntryId orderId)
    {
        var positions = new List<OrderPosition>();
        var optionTasks = new HashSet<OrderTaskId>();
        foreach (var task in handover.Tasks.OrderBy(task => task.Number))
        {
            var taskId = OrderTaskId.New();
            if (task.IsOption)
            {
                optionTasks.Add(taskId);
            }

            var sequence = 0;
            foreach (var line in task.Positions)
            {
                var position = OrderPosition.Create(
                    OrderPositionId.New(),
                    orderId,
                    taskId,
                    ++sequence,
                    line.ToPositionItem(),
                    new OrderPositionData
                    {
                        Quantity = line.Quantity,
                        Factor = line.Factor,
                        UnitPrice = line.UnitPrice,
                        UnitPriceForeign = line.UnitPriceForeign,
                        DiscountPercent = line.DiscountPercent,
                    });
                position.ApplyCalculation(new PriceLineResult(
                    position.Id.Value,
                    line.DiscountPercent,
                    new PriceAmounts(line.NetAmount, line.Discount1Amount, line.Discount2Amount, line.Discount3Amount, line.Discount4Amount, line.TotalAmount),
                    new PriceAmounts(
                        line.NetAmountForeign,
                        line.Discount1AmountForeign,
                        line.Discount2AmountForeign,
                        line.Discount3AmountForeign,
                        line.Discount4AmountForeign,
                        line.TotalAmountForeign)));
                positions.Add(position);
            }
        }

        return (positions, optionTasks);
    }

    /// <summary>Die Positionen, wie die Maske der Offerte sie zeigt (<see cref="OfferPositionReader"/>).</summary>
    private static async Task<IReadOnlyList<OfferPositionDto>> DisplayedPositionsAsync(OfferSample offer)
    {
        var reader = new OfferPositionReader(PositionsOf(offer), TotalsOf(offer));
        var displayed = await reader.ListAsync(offer.Offer.Id, CancellationToken.None);

        // Je Etappe in der Reihenfolge der Etappen, wie der Snapshot sie bildet.
        return offer.Offer.Stages
            .SelectMany(stage => displayed.Where(position => position.StageId == stage.Id.Value))
            .ToList();
    }

    /// <summary>Der Snapshot über die Abfrage der Offerte, wie ihn der Adapter von P-1 liest.</summary>
    private static async Task<OfferSnapshotDto> SnapshotAsync(OfferSample offer)
    {
        var offers = Substitute.For<IOfferRepository>();
        offers.GetWithStagesAsync(offer.Offer.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Offer?>(offer.Offer));
        var carriers = Substitute.For<IOfferCarrierReader>();
        carriers.ListAsync(Arg.Any<OfferId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<OfferCarrierDto>>([]));

        var handler = new GetOfferSnapshotHandler(
            offers,
            new OfferPositionReader(PositionsOf(offer), TotalsOf(offer)),
            carriers,
            new OfferAmountReader(TotalsOf(offer)),
            new FlowUser(OfferPermissions.View));

        var snapshot = await handler.Handle(new GetOfferSnapshot(offer.Offer.Id.Value), CancellationToken.None);
        snapshot.IsSuccess.Should().BeTrue();
        snapshot.Value.IsLegacySnapshot.Should().BeFalse();
        return snapshot.Value;
    }

    private static IOfferPositionRepository PositionsOf(OfferSample offer)
    {
        var positions = Substitute.For<IOfferPositionRepository>();
        positions.ListByOfferAsync(offer.Offer.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(offer.Positions));
        return positions;
    }

    private static IOfferTotalsRepository TotalsOf(OfferSample offer)
    {
        var totals = Substitute.For<IOfferTotalsRepository>();
        totals.ListAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<OfferTotals>>(offer.Totals is { } row ? [row] : []));
        totals.GetByIdAsync(Arg.Any<OfferTotalsId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(offer.Totals));
        return totals;
    }
}
