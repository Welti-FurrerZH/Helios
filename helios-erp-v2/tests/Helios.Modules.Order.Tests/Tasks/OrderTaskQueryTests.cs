using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Tasks;

/// <summary>Abfragen des Pakets: Etappen, Vorgaben, Positionen, Adressen, Bedarf und Summen.</summary>
public sealed class OrderTaskQueryTests
{
    private static readonly Guid VatCodeA = Guid.Parse("0193a5c0-0000-7000-8000-00000000aa01");
    private static readonly Guid VatCodeB = Guid.Parse("0193a5c0-0000-7000-8000-00000000aa02");

    private readonly TaskWorld _world = new();

    [Fact]
    public async Task Etappen_mit_Zaehlern_nach_Datum_und_Nummer()
    {
        var order = _world.AddOrder();
        var later = _world.AddTask(order, 1, new OrderTaskData { Name = "später", DateFrom = TaskWorld.TaskDate.AddDays(5) });
        var earlier = _world.AddTask(order, 2, new OrderTaskData { Name = "früher", DateFrom = TaskWorld.TaskDate });
        _world.AddPosition(order, earlier, TaskWorld.Item(1), new OrderPositionData());
        _world.AddPosition(order, earlier, TaskWorld.Item(2), new OrderPositionData());
        _world.AddRequirement(later);

        var handler = new ListOrderTasksHandler(_world.Orders, _world.Tasks, _world.Positions, _world.Requirements, TaskTestUser.Reader());
        var result = await handler.Handle(new ListOrderTasks(order.Id.Value), CancellationToken.None);

        result.Value.Select(task => (task.Number, task.PositionCount, task.RequirementCount)).Should().Equal((2, 2, 0), (1, 0, 1));
        result.Value[0].Data.Name.Should().Be("früher");
        result.Value[0].IsEditable.Should().BeTrue();
    }

    [Fact]
    public async Task Ohne_Leserecht_gibt_es_keine_Etappen()
    {
        var order = _world.AddOrder();
        var handler = new ListOrderTasksHandler(_world.Orders, _world.Tasks, _world.Positions, _world.Requirements, new TaskTestUser());

        var result = await handler.Handle(new ListOrderTasks(order.Id.Value), CancellationToken.None);

        result.HasError<ForbiddenError>().Should().BeTrue();
    }

    [Fact]
    public async Task Eine_Etappe_eines_anderen_Auftrags_ist_nicht_gefunden()
    {
        var order = _world.AddOrder();
        var other = _world.AddOrder();
        var task = _world.AddTask(other);
        var handler = new GetOrderTaskHandler(_world.Orders, _world.Tasks, _world.Positions, _world.Requirements, TaskTestUser.Reader());

        var result = await handler.Handle(new GetOrderTask(order.Id.Value, task.Id.Value), CancellationToken.None);

        result.HasError<NotFoundError>().Should().BeTrue();
    }

    [Fact]
    public async Task Vorgaben_einer_neuen_Etappe_mit_eingestellten_Depot_Zeiten_und_Abschlussdatum()
    {
        var order = _world.AddOrder(dossierId: TaskWorld.Dossier);
        _world.AddTask(order, 4);
        var dossiers = Substitute.For<IDossierDirectory>();
        dossiers.IsAvailable.Returns(true);
        dossiers.GetAsync(TaskWorld.Dossier, Arg.Any<CancellationToken>()).Returns(new DossierReference(
            TaskWorld.Dossier, null, null, TaskWorld.Department, null, new BusinessResponsibles(null, null, null),
            null, null, true, true, new DateOnly(2027, 3, 31), false));
        var defaults = OrderTaskTimeDefaults.Create(new TimeOnly(7, 0), new TimeOnly(17, 30));
        var handler = new GetOrderTaskDefaultsHandler(_world.Orders, _world.Tasks, dossiers, defaults, _world.Clock, TaskTestUser.Reader());

        var result = await handler.Handle(new GetOrderTaskDefaults(order.Id.Value), CancellationToken.None);

        result.Value.Should().Be(new OrderTaskDefaultsDto(5, new DateOnly(2026, 11, 25), true, new TimeOnly(7, 0), new TimeOnly(17, 30), new DateOnly(2027, 3, 31)));
    }

    [Fact]
    public async Task Positionen_Adressen_und_Bedarf_einer_Etappe()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = _world.AddPosition(order, task, TaskWorld.Item(3, isWarehouseRent: true), new OrderPositionData { Quantity = 2m, UnitPrice = 5m, UnitPriceForeign = 5m });
        _world.Addresses.Seed(OrderTaskAddress.Create(OrderTaskAddressId.New(), task.Id, 1, new OrderTaskAddressData { City = "Bern" }));
        _world.AddRequirement(task);

        var positions = await new ListOrderPositionsHandler(_world.Orders, _world.Tasks, _world.Positions, TaskTestUser.Reader())
            .Handle(new ListOrderPositions(order.Id.Value, task.Id.Value), CancellationToken.None);
        var addresses = await new ListOrderTaskAddressesHandler(_world.Orders, _world.Tasks, _world.Addresses, TaskTestUser.Reader())
            .Handle(new ListOrderTaskAddresses(order.Id.Value, task.Id.Value), CancellationToken.None);
        var requirements = await new ListOrderTaskRequirementsHandler(_world.Orders, _world.Tasks, _world.Requirements, TaskTestUser.Reader())
            .Handle(new ListOrderTaskRequirements(order.Id.Value, task.Id.Value), CancellationToken.None);

        var dto = positions.Value.Should().ContainSingle().Subject;
        dto.Id.Should().Be(position.Id.Value);
        dto.Kind.Should().Be(Helios.Shared.Domain.Pricing.PriceLineKind.WarehouseRent);
        dto.GroupTypeNumber.Should().Be(3);
        addresses.Value.Should().ContainSingle().Which.Data.City.Should().Be("Bern");
        requirements.Value.Should().ContainSingle().Which.FunctionId.Should().Be(TaskWorld.Function);
    }

    // ---- Summen --------------------------------------------------------------------------------

    private void VatRatesAre(params (Guid Code, decimal? Rate)[] rates)
    {
        var vat = Substitute.For<IOrderVatRates>();
        vat.IsAvailable.Returns(true);
        vat.GetRatesOnAsync(TaskWorld.OrderDate, Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyDictionary<Guid, decimal?>>(rates.ToDictionary(rate => rate.Code, rate => rate.Rate)));
        _world.VatRates = vat;
    }

    [Fact]
    public async Task T23_Summen_mit_MwSt_am_Auftragsdatum_aus_den_gespeicherten_Zeilen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.AddPosition(order, task, TaskWorld.Item(2, vatCodeId: VatCodeA), new OrderPositionData { Quantity = 2m, Factor = 3.5m, UnitPrice = 95m, UnitPriceForeign = 95m, DiscountPercent = 10m });
        _world.AddPosition(order, task, TaskWorld.Item(3, vatCodeId: VatCodeA), new OrderPositionData { Quantity = 1.5m, Factor = 2.25m, UnitPrice = 33.33m, UnitPriceForeign = 33.33m, DiscountPercent = 10m });
        _world.AddPosition(order, task, TaskWorld.Item(1, vatCodeId: VatCodeB), new OrderPositionData { Quantity = 3m, Factor = 7m, UnitPrice = 12.35m, UnitPriceForeign = 12.35m });
        await _world.Recalculator().RecalculateAsync(order.Id, CancellationToken.None);
        VatRatesAre((VatCodeA, 8.1m), (VatCodeB, 2.6m));

        var result = await _world.TotalsHandler().Handle(new GetOrderTotals(order.Id.Value), CancellationToken.None);

        var totals = result.Value;
        totals.NetAmount.Should().Be(814.54m);
        totals.TotalAmount.Should().Be(736.80m);
        totals.EffectiveTotalAmount.Should().Be(736.80m);
        totals.VatLines.Should().BeEquivalentTo(new[]
        {
            new OrderVatLineDto(VatCodeA, 8.1m, 699.74m, 56.68m),
            new OrderVatLineDto(VatCodeB, 2.6m, 37.05m, 0.96m),
        });
        totals.VatAmount.Should().Be(57.64m);
        totals.TotalInclVat.Should().Be(794.45m);
        totals.PositionCount.Should().Be(3);
        totals.Warnings.Should().BeEmpty();
        totals.IsVatRatesAvailable.Should().BeTrue();
    }

    [Fact]
    public async Task Pauschal_gilt_der_Pauschalbetrag_und_ohne_Kursperiode_meldet_die_Abfrage_Kurs_fehlt()
    {
        var order = _world.AddOrder(
            new OrderHeaderData { OrderDate = TaskWorld.OrderDate, CurrencyId = TaskWorld.Currency, IsFlatRate = true, FlatTotal = 1_000m, FlatTotalForeign = 1_070.09m },
            exchangeRate: 1m);
        var task = _world.AddTask(order);
        _world.AddPosition(order, task, TaskWorld.Item(1), new OrderPositionData { Quantity = 1m, UnitPrice = 400m, UnitPriceForeign = 400m });
        await _world.Recalculator().RecalculateAsync(order.Id, CancellationToken.None);
        var rates = Substitute.For<ICurrencyRates>();
        rates.IsAvailable.Returns(true);
        rates.GetBaseCurrencyAsync(Arg.Any<CancellationToken>()).Returns(new BaseCurrency(Guid.NewGuid(), "CHF"));
        rates.GetRateAsync(TaskWorld.Currency, TaskWorld.OrderDate, Arg.Any<CancellationToken>()).Returns(new CurrencyRate(TaskWorld.Currency, "EUR", 1m, false));
        _world.Rates = rates;

        var result = await _world.TotalsHandler().Handle(new GetOrderTotals(order.Id.Value), CancellationToken.None);

        var totals = result.Value;
        totals.TotalAmount.Should().Be(400m);
        totals.EffectiveTotalAmount.Should().Be(1_000m);
        totals.EffectiveTotalAmountForeign.Should().Be(1_070.09m);
        totals.IsExchangeRateMissing.Should().BeTrue();
        totals.Warnings.Should().Contain(warning => warning.Contains("kein Kurs"));
        totals.Warnings.Should().Contain(warning => warning.Contains("nicht angeschlossen"));
    }

    [Fact]
    public async Task Ohne_Summenzeile_bildet_die_Abfrage_die_Summen_aus_den_Zeilen_und_meldet_Codes_ohne_Satz()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = _world.AddPosition(order, task, TaskWorld.Item(1, vatCodeId: VatCodeB), new OrderPositionData { Quantity = 1m, UnitPrice = 20m, UnitPriceForeign = 20m });
        position.ApplyCalculation(new Helios.Shared.Domain.Pricing.PriceLineResult(
            position.Id.Value, 0m, new Helios.Shared.Domain.Pricing.PriceAmounts(20m, 0m, 0m, 0m, 0m, 20m), new Helios.Shared.Domain.Pricing.PriceAmounts(20m, 0m, 0m, 0m, 0m, 20m)));
        VatRatesAre((VatCodeB, null));

        var result = await _world.TotalsHandler().Handle(new GetOrderTotals(order.Id.Value), CancellationToken.None);

        result.Value.TotalAmount.Should().Be(20m);
        result.Value.CalculatedAt.Should().BeNull();
        result.Value.VatCodesWithoutRate.Should().Equal(VatCodeB);
        result.Value.Warnings.Should().ContainSingle().Which.Should().Contain("kein Satz");
    }
}
