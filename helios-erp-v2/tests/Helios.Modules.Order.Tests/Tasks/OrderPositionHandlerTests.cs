using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Tasks;

/// <summary>Positionen hinzufügen, ändern, löschen, «berechnen» (Entwurf Auftrag 4.1, 4.3, 4.5, 8.3).</summary>
public sealed class OrderPositionHandlerTests
{
    private static readonly Guid OrderPriceList = Guid.Parse("0193a5c0-0000-7000-8000-0000000000b1");
    private static readonly Guid CustomerPriceList = Guid.Parse("0193a5c0-0000-7000-8000-0000000000b2");

    private readonly TaskWorld _world = new();
    private readonly IItemCatalog _catalog = Substitute.For<IItemCatalog>();
    private readonly IOrderPriceSource _prices = Substitute.For<IOrderPriceSource>();

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault(rule => rule is not null);

    private static ItemSnapshot Snapshot(Guid id, int groupType, bool isActive = true) =>
        new(id, "N-" + groupType, "Artikel " + groupType, groupType, false, true, false, isActive, 4, null);

    private void CatalogKnows(params ItemSnapshot[] items)
    {
        _catalog.IsAvailable.Returns(true);
        foreach (var item in items)
        {
            _catalog.GetAsync(item.Id, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(item);
        }

        _world.Catalog = _catalog;
    }

    private void PriceIs(Guid itemId, decimal? price)
    {
        _prices.IsAvailable.Returns(true);
        _prices.FindPriceAsync(Arg.Is<OrderPriceRequest>(request => request.ItemId == itemId), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(price is { } value ? new OrderPriceQuote(true, value) : OrderPriceQuote.None));
        _world.Prices = _prices;
    }

    private (OrderEntry Order, OrderTask Task) OrderWithTask(OrderHeaderData? header = null, decimal rate = 1m)
    {
        var order = _world.AddOrder(header, rate);
        var task = _world.AddTask(order, 1, new OrderTaskData
        {
            DateFrom = TaskWorld.TaskDate,
            DepotTimeFrom = new TimeOnly(6, 30),
            DepotTimeTo = new TimeOnly(15, 15),
        });
        return (order, task);
    }

    // ---- Hinzufügen ----------------------------------------------------------------------------

    [Fact]
    public async Task Artikel_aus_dem_Katalog_mit_Preisfindung_und_Vorgaben_je_Art()
    {
        var (order, task) = OrderWithTask(new OrderHeaderData { OrderDate = TaskWorld.OrderDate, CustomerId = TaskWorld.Customer, PriceListId = OrderPriceList });
        var service = Snapshot(Guid.NewGuid(), 2);
        var rent = Snapshot(Guid.NewGuid(), 3);
        var sales = Snapshot(Guid.NewGuid(), 1);
        CatalogKnows(service, rent, sales);
        PriceIs(service.Id, 95.004m);
        PriceIs(rent.Id, 12m);
        PriceIs(sales.Id, null);

        var result = await _world.AddPositionsHandler().Handle(
            new AddOrderPositions(order.Id.Value, task.Id.Value, [new NewPosition(service.Id), new NewPosition(rent.Id, Quantity: 3m), new NewPosition(sales.Id)]),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.PositionIds.Should().HaveCount(3);
        result.Value.ItemIdsWithoutPrice.Should().Equal(sales.Id);
        await _catalog.Received().GetAsync(service.Id, "fr", Arg.Any<CancellationToken>());
        await _prices.Received().FindPriceAsync(
            new OrderPriceRequest(service.Id, TaskWorld.OrderDate, OrderPriceList, TaskWorld.Department),
            Arg.Any<CancellationToken>());

        var positions = _world.Positions.Of(task);
        var servicePosition = positions.Single(position => position.ItemId == service.Id);
        servicePosition.Factor.Should().Be(8.75m);
        servicePosition.UnitPrice.Should().Be(95m);
        servicePosition.TotalAmount.Should().Be(831.25m);
        servicePosition.ItemNumber.Should().Be("N-2");
        var rentPosition = positions.Single(position => position.ItemId == rent.Id);
        rentPosition.Factor.Should().Be(1m);
        rentPosition.TotalAmount.Should().Be(36m);
        positions.Single(position => position.ItemId == sales.Id).UnitPrice.Should().Be(0m);
        positions.Select(position => position.Sequence).Should().Equal(1, 2, 3);
        _world.Totals.Of(order)!.TotalAmount.Should().Be(867.25m);
    }

    [Fact]
    public async Task Ohne_Preisliste_des_Auftrags_gilt_die_des_Kunden()
    {
        var (order, task) = OrderWithTask(new OrderHeaderData { OrderDate = TaskWorld.OrderDate, CustomerId = TaskWorld.Customer });
        var item = Snapshot(Guid.NewGuid(), 1);
        CatalogKnows(item);
        PriceIs(item.Id, 10m);
        var customers = Substitute.For<ICustomerDirectory>();
        customers.IsAvailable.Returns(true);
        customers.GetAsync(TaskWorld.Customer, Arg.Any<CancellationToken>())
            .Returns(new CustomerReference(TaskWorld.Customer, 10_001, "Muster AG", null, null, CustomerPriceList, 0, false, true));
        _world.Customers = customers;

        await _world.AddPositionsHandler().Handle(new AddOrderPositions(order.Id.Value, task.Id.Value, [new NewPosition(item.Id)]), CancellationToken.None);

        await _prices.Received().FindPriceAsync(
            Arg.Is<OrderPriceRequest>(request => request.PriceListId == CustomerPriceList),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ein_Artikel_der_schon_in_der_Etappe_steht_wird_uebergangen()
    {
        var (order, task) = OrderWithTask();
        var item = Snapshot(Guid.NewGuid(), 1);
        CatalogKnows(item);
        PriceIs(item.Id, 10m);

        var first = await _world.AddPositionsHandler().Handle(new AddOrderPositions(order.Id.Value, task.Id.Value, [new NewPosition(item.Id), new NewPosition(item.Id)]), CancellationToken.None);
        var second = await _world.AddPositionsHandler().Handle(new AddOrderPositions(order.Id.Value, task.Id.Value, [new NewPosition(item.Id)]), CancellationToken.None);

        first.Value.PositionIds.Should().ContainSingle();
        first.Value.SkippedItemIds.Should().Equal(item.Id);
        second.Value.PositionIds.Should().BeEmpty();
        _world.Positions.Of(task).Should().ContainSingle();
    }

    [Fact]
    public async Task Ohne_Artikelkatalog_kommen_Angaben_und_Preis_aus_der_Anfrage()
    {
        var (order, task) = OrderWithTask();
        var item = Snapshot(Guid.NewGuid(), 1);

        var missing = await _world.AddPositionsHandler().Handle(new AddOrderPositions(order.Id.Value, task.Id.Value, [new NewPosition(item.Id)]), CancellationToken.None);
        var given = await _world.AddPositionsHandler().Handle(
            new AddOrderPositions(order.Id.Value, task.Id.Value, [new NewPosition(item.Id, 2m, 12.5m, item)]),
            CancellationToken.None);

        RuleOf(missing).Should().Be(OrderTaskRules.ItemSnapshotRequired);
        given.IsSuccess.Should().BeTrue();
        var position = _world.Positions.Of(task).Should().ContainSingle().Subject;
        position.UnitPrice.Should().Be(12.5m);
        position.TotalAmount.Should().Be(25m);
        given.Value.ItemIdsWithoutPrice.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_inaktiver_Artikel_wird_abgelehnt()
    {
        var (order, task) = OrderWithTask();
        var item = Snapshot(Guid.NewGuid(), 1, isActive: false);
        CatalogKnows(item);

        var result = await _world.AddPositionsHandler().Handle(new AddOrderPositions(order.Id.Value, task.Id.Value, [new NewPosition(item.Id)]), CancellationToken.None);

        RuleOf(result).Should().Be(OrderTaskRules.ItemInactive);
        _world.Positions.All.Should().BeEmpty();
    }

    [Fact]
    public async Task R36_An_einer_gesperrten_Etappe_entsteht_keine_Position()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, state: new OrderTaskState(30));
        var item = Snapshot(Guid.NewGuid(), 1);

        var result = await _world.AddPositionsHandler().Handle(new AddOrderPositions(order.Id.Value, task.Id.Value, [new NewPosition(item.Id, Item: item)]), CancellationToken.None);

        RuleOf(result).Should().Be(OrderTaskRules.TaskNotEditable);
    }

    [Fact]
    public async Task R16_Neue_Position_in_Fremdwaehrung_erhaelt_den_Preis_geteilt_durch_den_Kurs()
    {
        var (order, task) = OrderWithTask(new OrderHeaderData { OrderDate = TaskWorld.OrderDate, CurrencyId = TaskWorld.Currency }, rate: 0.9345m);
        var item = Snapshot(Guid.NewGuid(), 1);

        await _world.AddPositionsHandler().Handle(new AddOrderPositions(order.Id.Value, task.Id.Value, [new NewPosition(item.Id, 7m, 100m, item)]), CancellationToken.None);

        var position = _world.Positions.Of(task).Single();
        position.UnitPriceForeign.Should().Be(107.01m);
        position.TotalAmountForeign.Should().Be(749.07m);
    }

    // ---- Ändern, Löschen -----------------------------------------------------------------------

    private OrderPosition Seeded(OrderEntry order, OrderTask task, decimal price, decimal priceForeign) =>
        _world.AddPosition(order, task, TaskWorld.Item(1), new OrderPositionData { Quantity = 1m, UnitPrice = price, UnitPriceForeign = priceForeign });

    [Fact]
    public async Task R17_Ein_eingegebener_Preis_in_Fremdwaehrung_bestimmt_den_Preis()
    {
        var (order, task) = OrderWithTask(new OrderHeaderData { OrderDate = TaskWorld.OrderDate, CurrencyId = TaskWorld.Currency }, rate: 0.9345m);
        var position = Seeded(order, task, 100m, 107.01m);

        var result = await _world.UpdatePositionHandler().Handle(
            new UpdateOrderPosition(order.Id.Value, position.Id.Value, 0, 2m, 0m, 100m, 50m, 0m),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        position.UnitPrice.Should().Be(46.73m);
        position.UnitPriceForeign.Should().Be(50m);
        position.TotalAmount.Should().Be(93.46m);
        position.TotalAmountForeign.Should().Be(100m);
    }

    [Fact]
    public async Task Ein_geaenderter_Preis_bestimmt_den_Preis_in_Fremdwaehrung_ein_gleicher_laesst_ihn_stehen()
    {
        var (order, task) = OrderWithTask(new OrderHeaderData { OrderDate = TaskWorld.OrderDate, CurrencyId = TaskWorld.Currency }, rate: 0.9345m);
        var position = Seeded(order, task, 46.73m, 50m);

        await _world.UpdatePositionHandler().Handle(new UpdateOrderPosition(order.Id.Value, position.Id.Value, 0, 3m, 0m, 46.73m, null, 0m), CancellationToken.None);
        position.UnitPriceForeign.Should().Be(50m);

        await _world.UpdatePositionHandler().Handle(new UpdateOrderPosition(order.Id.Value, position.Id.Value, 0, 3m, 0m, 100m, null, 0m), CancellationToken.None);
        position.UnitPriceForeign.Should().Be(107.01m);
    }

    [Fact]
    public async Task Aendern_mit_altem_Stand_ist_ein_Konflikt_und_Loeschen_rechnet_neu()
    {
        var (order, task) = OrderWithTask();
        var stays = Seeded(order, task, 30m, 30m);
        var position = Seeded(order, task, 70m, 70m);

        var conflict = await _world.UpdatePositionHandler().Handle(new UpdateOrderPosition(order.Id.Value, position.Id.Value, 3, 1m, 0m, 1m, null, 0m), CancellationToken.None);
        var deleted = await _world.DeletePositionHandler().Handle(new DeleteOrderPosition(order.Id.Value, position.Id.Value, 0), CancellationToken.None);

        conflict.HasError<ConflictError>().Should().BeTrue();
        deleted.IsSuccess.Should().BeTrue();
        position.IsDeleted.Should().BeTrue();
        stays.TotalAmount.Should().Be(30m);
        _world.Totals.Of(order)!.TotalAmount.Should().Be(30m);
    }

    [Fact]
    public async Task Eine_Position_eines_anderen_Auftrags_ist_nicht_gefunden()
    {
        var (order, _) = OrderWithTask();
        var (other, otherTask) = OrderWithTask();
        var position = Seeded(other, otherTask, 10m, 10m);

        var result = await _world.DeletePositionHandler().Handle(new DeleteOrderPosition(order.Id.Value, position.Id.Value, 0), CancellationToken.None);

        result.HasError<NotFoundError>().Should().BeTrue();
    }

    // ---- «berechnen» ---------------------------------------------------------------------------

    [Fact]
    public async Task R08_Rabatt_fuer_alle_Zeilen_einer_Art_ausser_Gebuehren()
    {
        var (order, task) = OrderWithTask();
        var service = _world.AddPosition(order, task, TaskWorld.Item(2), new OrderPositionData { Quantity = 1m, Factor = 1m, UnitPrice = 100m, UnitPriceForeign = 100m });
        var sales = _world.AddPosition(order, task, TaskWorld.Item(1), new OrderPositionData { Quantity = 1m, UnitPrice = 100m, UnitPriceForeign = 100m });

        var applied = await _world.GroupDiscountHandler().Handle(new ApplyGroupDiscount(order.Id.Value, task.Id.Value, 2, 15m), CancellationToken.None);
        var fees = await _world.GroupDiscountHandler().Handle(new ApplyGroupDiscount(order.Id.Value, task.Id.Value, 4, 15m), CancellationToken.None);

        applied.Value.Should().Be(1);
        service.DiscountPercent.Should().Be(15m);
        service.TotalAmount.Should().Be(85m);
        sales.DiscountPercent.Should().Be(0m);
        RuleOf(fees).Should().Be(OrderTaskRules.FeeWithoutDiscount);
    }

    [Fact]
    public async Task R08_Ein_Gesamtrabatt_gewinnt()
    {
        var (order, task) = OrderWithTask(new OrderHeaderData { OrderDate = TaskWorld.OrderDate, DiscountPercent = 5m });
        var service = _world.AddPosition(order, task, TaskWorld.Item(2), new OrderPositionData { Quantity = 1m, Factor = 1m, UnitPrice = 100m, UnitPriceForeign = 100m });

        await _world.GroupDiscountHandler().Handle(new ApplyGroupDiscount(order.Id.Value, task.Id.Value, 2, 15m), CancellationToken.None);

        service.DiscountPercent.Should().Be(5m);
        service.TotalAmount.Should().Be(95m);
    }

    [Fact]
    public void R09_Faktor_einer_neuen_Position_je_Art()
    {
        var order = _world.AddOrder();
        var withTime = _world.AddTask(order, 1, new OrderTaskData { DateFrom = TaskWorld.TaskDate, DepotTimeFrom = new TimeOnly(7, 0), DepotTimeTo = new TimeOnly(16, 30) });
        var withoutTime = _world.AddTask(order, 2);

        AddOrderPositionsHandler.DefaultFactor(Helios.Shared.Domain.Pricing.PriceLineKind.Service, withTime).Should().Be(9.5m);
        AddOrderPositionsHandler.DefaultFactor(Helios.Shared.Domain.Pricing.PriceLineKind.Service, withoutTime).Should().Be(0m);
        AddOrderPositionsHandler.DefaultFactor(Helios.Shared.Domain.Pricing.PriceLineKind.WarehouseRent, withoutTime).Should().Be(1m);
        AddOrderPositionsHandler.DefaultFactor(Helios.Shared.Domain.Pricing.PriceLineKind.Fee, withTime).Should().Be(0m);
    }
}
