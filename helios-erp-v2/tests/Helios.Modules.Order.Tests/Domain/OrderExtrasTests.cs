using FluentAssertions;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Tests.Domain;

public sealed class OrderExtrasTests
{
    private static readonly OrderEntryId Order = OrderEntryId.New();
    private static readonly DateOnly StatusDay = new(2026, 11, 20);

    [Fact]
    public void Verkehrstraeger_behaelt_die_Werte_der_Offerte_beim_Aendern()
    {
        var carrier = OrderCarrier.Create(
            OrderCarrierId.New(),
            Order,
            new OrderCarrierData { CarrierTypeNumber = 2, VolumeM3 = 40.25m, ChargeableWeightText = "1200" },
            new OrderCarrierQuotationValues { Amount = 1500m, SellAmount = 1800m, ProfitPercent = 20m, IsActive = true });

        carrier.Update(carrier.ToData() with { VolumeM3 = 45m, MotorVehicleText = "VW Golf" });

        carrier.VolumeM3.Should().Be(45m);
        carrier.MotorVehicleText.Should().Be("VW Golf");
        carrier.ChargeableWeightText.Should().Be("1200");
        carrier.Amount.Should().Be(1500m, "die Werte aus der Offerte sind im Auftrag gesperrt");
        carrier.SellAmount.Should().Be(1800m);
        carrier.IsActive.Should().BeTrue();
    }

    [Fact]
    public void Verkehrstraeger_fuehrt_seine_Kalkulationszeilen_in_der_Reihenfolge_der_Kalkulation()
    {
        var carrier = OrderCarrier.Create(OrderCarrierId.New(), Order, new OrderCarrierData());
        var template = Guid.NewGuid();

        carrier.AddCalculationLine(OrderCarrierCalculationLineId.New(), new OrderCarrierCalculationLineData { SortOrder = 999, Kind = 2, Description = "Total" });
        var first = carrier.AddCalculationLine(
            OrderCarrierCalculationLineId.New(),
            new OrderCarrierCalculationLineData { SortOrder = 1, Description = "Seefracht", Price = 12.34567m, TemplateLineId = template, IsIncluded = true },
            legacyId: 5);

        carrier.CalculationLines.Should().HaveCount(2);
        carrier.OrderedCalculationLines[0].Should().BeSameAs(first);
        first.CarrierId.Should().Be(carrier.Id);
        first.Price.Should().Be(12.3457m, "Preise der Kalkulation haben vier Nachkommastellen");
        first.TemplateLineId.Should().Be(template);
        first.LegacyId.Should().Be(5);
        carrier.Invoking(c => c.AddCalculationLine(first.Id, new OrderCarrierCalculationLineData()))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.carrier.calculation_line_duplicate");
    }

    [Fact]
    public void Schadenfall_schreibt_das_Journal_nur_mit_Statusdatum()
    {
        var withoutDate = OrderClaim.Create(OrderClaimId.New(), Order, new OrderClaimData { StatusNumber = 1, ClaimPayment = 100m });
        var withDate = OrderClaim.Create(OrderClaimId.New(), Order, new OrderClaimData { StatusNumber = 1, StatusDate = StatusDay });

        withoutDate.Journal.Should().BeEmpty("ohne Statusdatum entsteht kein Eintrag (R-40)");
        withDate.Journal.Should().ContainSingle();
        withDate.Journal.Single().StatusNumber.Should().Be(1);
        withDate.Journal.Single().StatusDate.Should().Be(StatusDay);
    }

    [Fact]
    public void Schadenfall_schreibt_nur_bei_Aenderung_gegenueber_dem_letzten_Eintrag()
    {
        var claim = OrderClaim.Create(OrderClaimId.New(), Order, new OrderClaimData { StatusNumber = 1, StatusDate = StatusDay, Description = "Kratzer" });

        claim.Update(claim.ToData() with { Description = "Kratzer am Schrank" });
        claim.Journal.Should().HaveCount(1, "die Beschreibung zählt nicht zu den Feldern des Journals");

        claim.Update(claim.ToData() with { ClaimPayment = 250m, PaymentDate = new DateOnly(2026, 11, 24) });
        claim.Update(claim.ToData() with { StatusNumber = 3 });

        claim.OrderedJournal.Select(entry => entry.Sequence).Should().Equal(1, 2, 3);
        claim.OrderedJournal[^1].StatusNumber.Should().Be(3);
        claim.OrderedJournal[^1].ClaimPayment.Should().Be(250m);
    }

    [Fact]
    public void Datenuebernahme_des_Schadenfalls_uebernimmt_das_Journal_unveraendert()
    {
        var claim = OrderClaim.Restore(
            OrderClaimId.New(),
            Order,
            new OrderClaimData { StatusNumber = 2, StatusDate = StatusDay },
            [new OrderClaimJournalData(StatusDay, 2, null, 0m, LegacyId: 17)],
            legacyId: 8);

        claim.Journal.Should().ContainSingle().Which.LegacyId.Should().Be(17);
        claim.LegacyId.Should().Be(8);
    }

    [Fact]
    public void Summen_uebernehmen_das_Ergebnis_des_Rechenkerns()
    {
        var totals = OrderTotals.Create(Order);
        totals.TotalAmount.Should().Be(0m);
        totals.CalculatedAt.Should().BeNull();

        var header = new PriceHeader(10m, 5m, 2m, 1m, 1m, true, false, 0m, 0m);
        var line = new PriceLine(Guid.NewGuid(), PriceLineKind.Sales, false, 1m, 0m, 1000m, 1000m, 0m, true, false, null);
        var calculation = PriceCalculator.Calculate(header, [line], new PricingOptions());
        var at = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

        totals.Apply(calculation.LineTotals, at);

        // Testfall T-15 des Vertrags: D1 100, D2 45, D3 17.10, D4 8.38, T 829.52 → 829.50 auf 5 Rappen.
        totals.NetAmount.Should().Be(1000m);
        totals.Discount1Amount.Should().Be(100m);
        totals.Discount4Amount.Should().Be(8.38m);
        totals.DiscountAmount.Should().Be(170.48m, "der Rabattbetrag ist die Summe der vier Stufen (R-13)");
        totals.TotalAmount.Should().Be(829.50m);
        totals.TotalAmountForeign.Should().Be(829.52m, "Fremdwährung wird nie auf 5 Rappen gerundet");
        totals.CalculatedAt.Should().Be(at);
        totals.OrderId.Should().Be(Order);
    }
}
