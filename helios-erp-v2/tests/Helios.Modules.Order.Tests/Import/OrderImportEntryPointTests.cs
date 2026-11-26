using FluentAssertions;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence.Orders;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Tests.Import;

/// <summary>
/// Die Einstiege der Domäne, auf denen die Übernahme der Altdaten aufbaut (Paket A8; Entwurf
/// Auftrag, Abschnitt 7). Das Testprojekt kennt das Werkzeug <c>tools/Helios.LegacyImport</c> nicht;
/// geprüft wird deshalb, was die Befehle von der Domäne verlangen: Stand des Altsystems mitgeben,
/// Beträge unverändert übernehmen, Journal und Zähler wiederherstellen.
/// </summary>
public sealed class OrderImportEntryPointTests
{
    private static readonly Guid Department = Guid.Parse("0193a5c0-0000-7000-8000-0000000000a1");
    private static readonly Guid Currency = Guid.Parse("0193a5c0-0000-7000-8000-0000000000a2");
    private static readonly DateOnly OrderDate = new(2019, 5, 14);

    [Fact]
    public void Order_TakesTheLegacyStatusAndKey()
    {
        var order = OrderEntry.Create(
            OrderEntryId.New(),
            15_000_123,
            new OrderOrigin { DepartmentId = Department, Status = 45 },
            new OrderHeaderData { OrderDate = OrderDate },
            legacyId: 4711);

        order.Status.Should().Be(45);
        order.LegacyId.Should().Be(4711);
        order.Number.Should().Be(15_000_123);
    }

    [Fact]
    public void Order_WithoutVisit_DropsTheSurveyDate_TheImportReportsSuchRows()
    {
        var survey = new DateOnly(2019, 5, 2);
        var withoutVisit = Order(new OrderHeaderData { OrderDate = OrderDate, SurveyDate = survey, IsVisitRequired = false });
        var withVisit = Order(new OrderHeaderData { OrderDate = OrderDate, SurveyDate = survey, IsVisitRequired = true });

        withoutVisit.SurveyDate.Should().BeNull();
        withVisit.SurveyDate.Should().Be(survey);
    }

    [Fact]
    public void Order_RateOtherThanOne_NeedsACurrency()
    {
        var withoutCurrency = () => OrderEntry.Create(
            OrderEntryId.New(),
            15_000_124,
            new OrderOrigin { DepartmentId = Department, ExchangeRate = 1.08m },
            new OrderHeaderData { OrderDate = OrderDate });
        var withCurrency = OrderEntry.Create(
            OrderEntryId.New(),
            15_000_125,
            new OrderOrigin { DepartmentId = Department, ExchangeRate = 1.0812345m },
            new OrderHeaderData { OrderDate = OrderDate, CurrencyId = Currency });

        withoutCurrency.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.order.exchange_rate_without_currency");
        withCurrency.ExchangeRate.Should().Be(1.081235m);
    }

    [Fact]
    public void Order_FlatRate_KeepsTheFlatTotals_OtherwiseThereAreNone()
    {
        var flat = Order(new OrderHeaderData { OrderDate = OrderDate, IsFlatRate = true, FlatTotal = 4800m, FlatTotalForeign = 5000m, CurrencyId = Currency });
        var lines = Order(new OrderHeaderData { OrderDate = OrderDate, IsFlatRate = false, FlatTotal = 4800m });

        flat.FlatTotal.Should().Be(4800m);
        flat.FlatTotalForeign.Should().Be(5000m);
        lines.FlatTotal.Should().Be(0m);
    }

    [Fact]
    public void Task_WithTheLegacySchedulingState_IsLockedForEditing_ButKeepsItsState()
    {
        var task = OrderTask.Create(
            OrderTaskId.New(),
            OrderEntryId.New(),
            1,
            new OrderTaskData { DateFrom = new DateOnly(2019, 6, 3) },
            new OrderTaskState(30, IsLocked: true, IsTemporarilyScheduled: false, TransferStatus: 1, IsOpportunitySlip: true),
            legacyId: 812);

        task.Status.Should().Be(30);
        task.IsLocked.Should().BeTrue();
        task.TransferStatus.Should().Be(1);
        task.IsOpportunitySlip.Should().BeTrue();
        task.IsEditable.Should().BeFalse();
        task.Invoking(t => t.Update(new OrderTaskData { DateFrom = new DateOnly(2019, 6, 4) }))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.task.not_editable");

        task.RaiseStatus(25);
        task.Status.Should().Be(30);
    }

    [Fact]
    public void Task_TimesOutOfOrder_AreRejected_TheImportDropsThemBefore()
    {
        var create = () => OrderTask.Create(
            OrderTaskId.New(),
            OrderEntryId.New(),
            1,
            new OrderTaskData
            {
                DateFrom = new DateOnly(2019, 6, 3),
                DepotTimeFrom = new TimeOnly(8, 0),
                CustomerTimeFrom = new TimeOnly(7, 0),
                DepotTimeTo = new TimeOnly(17, 0),
            });

        create.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.task.times_out_of_order");
    }

    [Fact]
    public void Position_TakesTheLegacyAmountsUnchanged()
    {
        var id = OrderPositionId.New();
        var position = OrderPosition.Create(
            id,
            OrderEntryId.New(),
            OrderTaskId.New(),
            3,
            new OrderPositionItem(Guid.NewGuid(), "D-100", "Mitarbeiter", 3, 2, false, true, false, null),
            new OrderPositionData { Quantity = 3m, Factor = 4.5m, UnitPrice = 65m, UnitPriceForeign = 70m, DiscountPercent = 10m },
            legacyId: 99_001);

        // Bewusst Beträge, die eine Neuberechnung nicht ergäbe: Sie werden nicht nachgerechnet.
        position.ApplyCalculation(new PriceLineResult(
            id.Value,
            10m,
            new PriceAmounts(877.55m, 87.76m, 0m, 0m, 0m, 789.79m),
            new PriceAmounts(945m, 94.5m, 0m, 0m, 0m, 850.5m)));
        position.SetInvoice(null, 35);
        position.SetDeliveredQuantity(2m);

        position.NetAmount.Should().Be(877.55m);
        position.Discount1Amount.Should().Be(87.76m);
        position.TotalAmount.Should().Be(789.79m);
        position.TotalAmountForeign.Should().Be(850.5m);
        position.DiscountPercent.Should().Be(10m);
        position.Status.Should().Be(35);
        position.InvoiceId.Should().BeNull();
        position.DeliveredQuantity.Should().Be(2m);
        position.Sequence.Should().Be(3);
        position.LegacyId.Should().Be(99_001);
    }

    [Fact]
    public void Totals_FromTheLegacyHeader_CarryStageOneOnly()
    {
        var totals = OrderTotals.Create(OrderEntryId.New());

        totals.Apply(
            new PriceTotals(new PriceAmounts(1000m, 100m, 0m, 0m, 0m, 900m), new PriceAmounts(1080m, 108m, 0m, 0m, 0m, 972m), 900m),
            new DateTimeOffset(2019, 5, 20, 10, 0, 0, TimeSpan.Zero));

        totals.NetAmount.Should().Be(1000m);
        totals.DiscountAmount.Should().Be(100m);
        totals.TotalAmount.Should().Be(900m);
        totals.TotalAmountForeign.Should().Be(972m);
    }

    [Fact]
    public void FlatRateTotals_AreTheSumsOfTheExistingLines()
    {
        var header = new PriceHeader(0m, 0m, 0m, 0m, 1m, RoundTotalsToFiveCentimes: true, IsFlatRate: true, FlatTotal: 5000m, FlatTotalForeign: 5000m);
        var first = Line(Guid.NewGuid(), isOption: false);
        var second = Line(Guid.NewGuid(), isOption: true);
        var lines = new List<(PriceLine, PriceLineResult)>
        {
            (first, new PriceLineResult(first.Key, 0m, new PriceAmounts(1200m, 0m, 0m, 0m, 0m, 1200m), new PriceAmounts(1200m, 0m, 0m, 0m, 0m, 1200m))),
            (second, new PriceLineResult(second.Key, 0m, new PriceAmounts(300.02m, 0m, 0m, 0m, 0m, 300.02m), new PriceAmounts(300.02m, 0m, 0m, 0m, 0m, 300.02m))),
        };

        var calculation = PriceCalculator.Summarize(header, lines, new PricingOptions());

        calculation.Totals.Home.Total.Should().Be(5000m);
        calculation.LineTotals.Home.Net.Should().Be(1500.02m);
        calculation.LineTotals.TotalBeforeFiveCentimes.Should().Be(1500.02m);
        calculation.Lines.Select(line => line.Home.Total).Should().Equal(1200m, 300.02m);
    }

    [Fact]
    public void Claim_Restore_KeepsTheLegacyJournal_WithoutAnEntryOfItsOwn()
    {
        var data = new OrderClaimData { StatusDate = new DateOnly(2020, 2, 1), StatusNumber = 3, ClaimPayment = 250m };
        var journal = new[]
        {
            new OrderClaimJournalData(new DateOnly(2020, 1, 10), 1, null, 0m, 501),
            new OrderClaimJournalData(new DateOnly(2020, 2, 1), 3, new DateOnly(2020, 2, 5), 250m, 502),
        };

        var restored = OrderClaim.Restore(OrderClaimId.New(), OrderEntryId.New(), data, journal, legacyId: 77);
        var created = OrderClaim.Create(OrderClaimId.New(), OrderEntryId.New(), data);

        restored.OrderedJournal.Select(entry => entry.LegacyId).Should().Equal(501, 502);
        restored.OrderedJournal.Select(entry => entry.Sequence).Should().Equal(1, 2);
        created.Journal.Should().HaveCount(1);
    }

    [Fact]
    public void Carrier_KeepsTheLegacyKeyOfItsCalculationLines()
    {
        var carrier = OrderCarrier.Create(OrderCarrierId.New(), OrderEntryId.New(), new OrderCarrierData { CarrierTypeNumber = 2 }, legacyId: 300);
        var line = carrier.AddCalculationLine(
            OrderCarrierCalculationLineId.New(),
            new OrderCarrierCalculationLineData { Kind = 0, SortOrder = 1, Description = "Seefracht", Amount = 1250m, IsIncluded = true },
            legacyId: 9001);

        line.LegacyId.Should().Be(9001);
        carrier.LegacyId.Should().Be(300);
        carrier.CalculationLines.Should().ContainSingle();
    }

    [Fact]
    public void Assignment_DateToBeforeDateFrom_BecomesDateFrom()
    {
        var assignment = OrderTaskAssignment.Create(
            OrderTaskAssignmentId.New(),
            OrderTaskId.New(),
            new OrderTaskAssignmentData
            {
                ResourceKind = OrderResourceKinds.AgencyEmployee,
                ResourceId = Guid.NewGuid(),
                DateFrom = new DateOnly(2019, 6, 3),
                DateTo = new DateOnly(2019, 6, 1),
                ScheduleState = 2,
            },
            legacyId: 4242);

        assignment.DateTo.Should().Be(new DateOnly(2019, 6, 3));
        assignment.IsProtected.Should().BeTrue();
    }

    [Fact]
    public void Requirement_WithoutFunctionAndLicense_IsRejected_TheImportReportsSuchRows()
    {
        var create = () => OrderTaskRequirement.Create(OrderTaskRequirementId.New(), OrderTaskId.New(), new OrderTaskRequirementData { Quantity = 2m });

        create.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.requirement.function_or_license_required");
    }

    [Theory]
    [InlineData(1, 100_000)]
    [InlineData(2, 100_000)]
    [InlineData(1, 0)]
    public void ResourceKey_WithoutAClearCase_IsNotImported(int resourceType, int resourceId)
    {
        LegacyResourceKey.Map(resourceType, resourceId).Should().BeNull();
    }

    [Fact]
    public void Counter_IsComposedFromTheLegacyCounter_AndNeverLowered()
    {
        var lastNumber = OrderNumbering.Compose(150, 123);
        var counter = OrderNumberCounter.Create(Guid.NewGuid(), 150, lastNumber);

        counter.RaiseTo(15_000_100);
        var afterLower = counter.LastNumber;
        counter.RaiseTo(15_000_200);

        lastNumber.Should().Be(15_000_123);
        afterLower.Should().Be(15_000_123);
        counter.LastNumber.Should().Be(15_000_200);
    }

    [Fact]
    public void Counter_BeyondTheBlock_IsTheOverflowOfF11()
    {
        var compose = () => OrderNumbering.Compose(150, 100_000);

        compose.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(OrderNumbering.BlockExhaustedRule);
        OrderNumbering.IsInBlock(150, 15_100_000).Should().BeFalse();
    }

    private static OrderEntry Order(OrderHeaderData data) =>
        OrderEntry.Create(OrderEntryId.New(), 15_000_200, new OrderOrigin { DepartmentId = Department }, data);

    private static PriceLine Line(Guid key, bool isOption) =>
        new(key, PriceLineKind.Service, isOption, 1m, 1m, 0m, 0m, 0m, IsDiscountAllowed: true, IsFlatPrice: false, VatCodeId: null);
}
