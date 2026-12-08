using FluentAssertions;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Integration.Warehouse;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Integration.Warehouse;

/// <summary>
/// Angebote des Auftrags an das Lager (Entwurf Lager 6.4, VL-2): Listen R-L27 und R-L31, Etappe zur
/// Nummer, Positionen nach Ids, Nachmeldung R-L28/R-L30/R-L33 mit den Berichtigungen F-L04 und F-L11 und
/// der Bedarf R-L53.
/// </summary>
public sealed class OrderWarehouseOffersTests : OrderHandlerTestBase
{
    private const int OrderA = 15_000_100;
    private const int OrderB = 15_000_200;

    private readonly IReferenceOrderSync _sync = Substitute.For<IReferenceOrderSync>();

    public OrderWarehouseOffersTests()
    {
        Store = new MemoryWarehouseStore(Orders, Tasks, Positions);
    }

    private MemoryWarehouseStore Store { get; }

    private WarehouseItemCatalog Catalog { get; } = new();

    private WarehousePriceSource PriceSource { get; } = new();

    private static OrderTestUser User => OrderTestUser.SignedInOnly();

    private RecordWarehouseDeliveriesHandler DeliveriesHandler(OrderTestUser? user = null) =>
        new(
            Orders,
            Tasks,
            Positions,
            Store,
            Catalog,
            PriceSource,
            Customers,
            new OrderRecalculator(Orders, Tasks, Positions, Totals, Rates, Pricing, Clock),
            _sync,
            user ?? User,
            Clock);

    private async Task<OrderTask> TaskAsync(
        OrderEntry order,
        int number,
        bool isReturn = false,
        Guid? schedulingDepartmentId = null,
        DateOnly? dateFrom = null,
        int status = 20)
    {
        var task = OrderTask.Create(
            OrderTaskId.New(),
            order.Id,
            number,
            new OrderTaskData
            {
                Name = "Etappe " + number,
                DateFrom = dateFrom ?? new DateOnly(2026, 12, 1),
                InsuranceNumber = 2,
                IsReturn = isReturn,
                SchedulingDepartmentId = schedulingDepartmentId,
            },
            new OrderTaskState(status));
        await Tasks.AddAsync(task);
        return task;
    }

    private async Task<OrderPosition> PositionAsync(
        OrderEntry order,
        OrderTask task,
        int groupType = 1,
        bool isWarehouseRent = false,
        int status = 20,
        decimal quantity = 4m,
        decimal delivered = 0m,
        int sequence = 1,
        decimal unitPrice = 10m,
        decimal factor = 0m,
        string number = "V-100")
    {
        var position = OrderPosition.Create(
            OrderPositionId.New(),
            order.Id,
            task.Id,
            sequence,
            new OrderPositionItem(Guid.NewGuid(), number, "Artikel " + number, 1, groupType, isWarehouseRent, true, false, null),
            new OrderPositionData { Quantity = quantity, Factor = factor, UnitPrice = unitPrice, UnitPriceForeign = unitPrice });
        position.RaiseStatus(status);
        position.SetDeliveredQuantity(delivered);
        await Positions.AddAsync(position);
        return position;
    }

    private static WarehouseDeliveryInput Delivery(OrderPosition position, decimal quantity, Guid? substitute = null, Guid? movementId = null) =>
        new(movementId ?? Guid.NewGuid(), position.Id.Value, quantity, substitute);

    // ---- R-L27 -----------------------------------------------------------------------------------

    [Fact]
    public async Task Liste_R_L27_zeigt_Etappen_mit_bereiten_Positionen_nach_Auftrags_und_Etappennummer()
    {
        var orderB = await SeedOrderAsync(number: OrderB);
        var orderA = await SeedOrderAsync(number: OrderA);
        var deletedOrder = await SeedOrderAsync(number: 15_000_050);

        var b1 = await TaskAsync(orderB, 1);
        await PositionAsync(orderB, b1);
        var a2 = await TaskAsync(orderA, 2);
        await PositionAsync(orderA, a2, groupType: 3);
        await PositionAsync(orderA, a2, sequence: 2);
        var a1 = await TaskAsync(orderA, 1);
        await PositionAsync(orderA, a1);
        await PositionAsync(orderA, await TaskAsync(orderA, 3, isReturn: true));
        await PositionAsync(orderA, await TaskAsync(orderA, 4), groupType: 3, isWarehouseRent: true);
        await PositionAsync(orderA, await TaskAsync(orderA, 5), groupType: 2);
        await PositionAsync(orderA, await TaskAsync(orderA, 6), status: 15);
        await PositionAsync(orderA, await TaskAsync(orderA, 7), status: 21);
        var deletedTask = await TaskAsync(orderA, 8);
        await PositionAsync(orderA, deletedTask);
        Tasks.Remove(deletedTask);
        var deletedPosition = await PositionAsync(orderA, await TaskAsync(orderA, 9));
        Positions.Remove(deletedPosition);
        await PositionAsync(deletedOrder, await TaskAsync(deletedOrder, 1));
        Orders.Remove(deletedOrder);

        var result = await new ListWarehouseIssueTasksHandler(Store, User).Handle(new ListWarehouseIssueTasks(null, null), default);

        result.Value.Items.Select(row => (row.OrderNumber, row.TaskNumber, row.OpenPositionCount))
            .Should().Equal((OrderA, 1, 1), (OrderA, 2, 2), (OrderB, 1, 1));
        result.Value.TotalCount.Should().Be(3);
        result.Value.PageSize.Should().Be(50, "Vorgabe der Liste R-L27");
        var first = result.Value.Items[0];
        first.Should().Be(new WarehouseIssueTaskDto(a1.Id.Value, orderA.Id.Value, OrderA, 1, a1.DateFrom, orderA.DossierId, orderA.CustomerId, 1));
    }

    [Fact]
    public async Task Liste_R_L27_filtert_Dispositionsbereich_und_Auftragsnummer_mit_Etappe()
    {
        var zurich = Guid.NewGuid();
        var basel = Guid.NewGuid();
        var order = await SeedOrderAsync(number: OrderA);
        var other = await SeedOrderAsync(number: OrderB);
        await PositionAsync(order, await TaskAsync(order, 1, schedulingDepartmentId: zurich));
        await PositionAsync(order, await TaskAsync(order, 2, schedulingDepartmentId: basel));
        await PositionAsync(other, await TaskAsync(other, 1, schedulingDepartmentId: zurich));
        var handler = new ListWarehouseIssueTasksHandler(Store, User);

        var inZurich = await handler.Handle(new ListWarehouseIssueTasks(zurich, null), default);
        var stage2 = await handler.Handle(new ListWarehouseIssueTasks(null, "150-00100-M2"), default);
        var plain = await handler.Handle(new ListWarehouseIssueTasks(Guid.Empty, " 15000100 "), default);

        inZurich.Value.Items.Select(row => (row.OrderNumber, row.TaskNumber)).Should().Equal((OrderA, 1), (OrderB, 1));
        stage2.Value.Items.Should().ContainSingle().Which.TaskNumber.Should().Be(2);
        plain.Value.Items.Select(row => row.TaskNumber).Should().Equal(1, 2);
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("  ", null, null)]
    [InlineData("150-00123", 15_000_123, null)]
    [InlineData("15000123", 15_000_123, null)]
    [InlineData("150-123-M2", 15_000_123, 2)]
    [InlineData("150-00123-m12", 15_000_123, 12)]
    public void Suche_liest_Auftragsnummer_und_Etappe(string? text, int? orderNumber, int? taskNumber)
    {
        WarehouseOrderReference.TryParse(text, out var reference).Should().BeTrue();

        reference.Should().Be(new WarehouseOrderReference(orderNumber, taskNumber));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("150-00123-M")]
    [InlineData("150-00123-M0")]
    [InlineData("-M2")]
    [InlineData("150-00123-X2")]
    public void Ungueltige_Suche_wird_abgelehnt(string text)
    {
        WarehouseOrderReference.TryParse(text, out _).Should().BeFalse();
        new ListWarehouseIssueTasksValidator().Validate(new ListWarehouseIssueTasks(null, text)).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Auszulagernde_Positionen_einer_Etappe_nach_Reihenfolge()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var task = await TaskAsync(order, 1);
        var second = await PositionAsync(order, task, sequence: 2, number: "V-2");
        var first = await PositionAsync(order, task, groupType: 3, sequence: 1, number: "M-1");
        await PositionAsync(order, task, groupType: 3, isWarehouseRent: true, sequence: 3);
        await PositionAsync(order, task, status: 21, sequence: 4);

        var result = await new ListWarehouseIssuePositionsHandler(Store, User).Handle(new ListWarehouseIssuePositions(task.Id.Value), default);

        result.Value.Select(row => row.PositionId).Should().Equal(first.Id.Value, second.Id.Value);
        result.Value[0].Should().Be(new WarehousePositionDto(
            first.Id.Value, order.Id.Value, OrderA, task.Id.Value, 1, false, first.ItemId, 3, false, 4m, 0m, 20, order.CustomerId, false));
    }

    // ---- R-L31 -----------------------------------------------------------------------------------

    [Fact]
    public async Task Etappe_zur_Nummer_auch_eines_geloeschten_Auftrags()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var task = await TaskAsync(order, 2, isReturn: true);
        var gone = await SeedOrderAsync(number: OrderB);
        await TaskAsync(gone, 1);
        Orders.Remove(gone);
        var deletedTask = await TaskAsync(order, 3);
        Tasks.Remove(deletedTask);
        var handler = new FindWarehouseTaskHandler(Store, User);

        var found = await handler.Handle(new FindWarehouseTask(OrderA, 2), default);
        var ofDeleted = await handler.Handle(new FindWarehouseTask(OrderB, 1), default);
        var missing = await handler.Handle(new FindWarehouseTask(OrderA, 3), default);

        found.Value.Should().Be(new WarehouseTaskDto(task.Id.Value, order.Id.Value, OrderA, 2, true, order.CustomerId, Zurich, false));
        ofDeleted.Value!.IsDeleted.Should().BeTrue();
        missing.IsSuccess.Should().BeTrue();
        missing.Value.Should().BeNull("gelöschte Etappen werden nicht gefunden");
        new FindWarehouseTaskValidator().Validate(new FindWarehouseTask(0, 1)).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Ruecknahme_auf_eine_gewoehnliche_Etappe_nennt_ihre_gelieferten_Positionen()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var task = await TaskAsync(order, 1);
        var other = await TaskAsync(order, 2);
        var sold = await PositionAsync(order, task, status: 21, delivered: 2m);
        var rented = await PositionAsync(order, task, groupType: 3, status: 30, delivered: 1m, sequence: 2);
        await PositionAsync(order, task, status: 21, delivered: 0m, sequence: 3);
        await PositionAsync(order, task, status: 15, delivered: 1m, sequence: 4);
        await PositionAsync(order, task, groupType: 3, isWarehouseRent: true, status: 21, delivered: 1m, sequence: 5);
        await PositionAsync(order, task, groupType: 2, status: 21, delivered: 1m, sequence: 6);
        await PositionAsync(order, other, status: 21, delivered: 1m);

        var result = await new ListWarehouseReturnPositionsHandler(Store, User).Handle(new ListWarehouseReturnPositions(task.Id.Value), default);

        result.Value.Select(row => row.PositionId).Should().Equal(sold.Id.Value, rented.Id.Value);
    }

    [Fact]
    public async Task Ruecknahme_Etappe_nennt_die_gelieferten_Positionen_des_ganzen_Auftrags()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var first = await TaskAsync(order, 1);
        var second = await TaskAsync(order, 2);
        var back = await TaskAsync(order, 3, isReturn: true);
        var a = await PositionAsync(order, first, groupType: 3, status: 21, delivered: 2m);
        var b = await PositionAsync(order, second, status: 30, delivered: 1m);
        var other = await SeedOrderAsync(number: OrderB);
        await PositionAsync(other, await TaskAsync(other, 1), status: 21, delivered: 1m);

        var result = await new ListWarehouseReturnPositionsHandler(Store, User).Handle(new ListWarehouseReturnPositions(back.Id.Value), default);

        result.Value.Select(row => row.PositionId).Should().Equal(a.Id.Value, b.Id.Value);
        result.Value.Should().OnlyContain(row => !row.TaskIsReturn);
    }

    [Fact]
    public async Task Ruecknahme_auf_eine_unbekannte_Etappe_ist_nicht_gefunden()
    {
        var result = await new ListWarehouseReturnPositionsHandler(Store, User).Handle(new ListWarehouseReturnPositions(Guid.NewGuid()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Positionen_nach_Ids_auch_geloeschte()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var task = await TaskAsync(order, 1);
        var kept = await PositionAsync(order, task);
        var deleted = await PositionAsync(order, task, sequence: 2);
        Positions.Remove(deleted);

        var result = await new GetWarehousePositionsHandler(Store, User)
            .Handle(new GetWarehousePositions([kept.Id.Value, deleted.Id.Value, Guid.NewGuid()]), default);

        result.Value.Should().HaveCount(2);
        result.Value.Single(row => row.PositionId == deleted.Id.Value).IsDeleted.Should().BeTrue();
        result.Value.Single(row => row.PositionId == kept.Id.Value).IsDeleted.Should().BeFalse();
        new GetWarehousePositionsValidator().Validate(new GetWarehousePositions([])).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Ohne_Anmeldung_wird_abgelehnt()
    {
        var anonymous = OrderTestUser.Anonymous();

        (await new ListWarehouseIssueTasksHandler(Store, anonymous).Handle(new ListWarehouseIssueTasks(null, null), default)).IsFailed.Should().BeTrue();
        (await new FindWarehouseTaskHandler(Store, anonymous).Handle(new FindWarehouseTask(OrderA, 1), default)).IsFailed.Should().BeTrue();
        (await DeliveriesHandler(anonymous).Handle(new RecordWarehouseDeliveries([new(Guid.NewGuid(), Guid.NewGuid(), 1m, null)]), default)).IsFailed.Should().BeTrue();
        (await new ListWarehouseDemandHandler(Store, anonymous).Handle(new ListWarehouseDemand(Today, Today, Zurich, 1), default)).IsFailed.Should().BeTrue();
    }

    // ---- R-L28: Lieferung ------------------------------------------------------------------------

    [Fact]
    public async Task Lieferung_erhoeht_die_gelieferte_Menge_und_hebt_Position_und_Etappe_auf_21()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var task = await TaskAsync(order, 1);
        var position = await PositionAsync(order, task, delivered: 1m);
        var movement = Guid.NewGuid();

        var result = await DeliveriesHandler().Handle(new RecordWarehouseDeliveries([Delivery(position, 2.5m, movementId: movement)]), default);

        result.Value.Should().Equal(new WarehouseDeliveryResultDto(movement, position.Id.Value, true, null));
        position.DeliveredQuantity.Should().Be(3.5m);
        position.Status.Should().Be(OrderStatusRules.WarehouseIssued);
        task.Status.Should().Be(OrderStatusRules.WarehouseIssued);
        var row = Store.Deliveries.Should().ContainSingle().Subject;
        row.MovementId.Should().Be(movement);
        row.PositionId.Should().Be(position.Id);
        row.Quantity.Should().Be(2.5m);
        row.RecordedAt.Should().Be(Clock.UtcNow);
        await _sync.Received(1).SyncTaskAsync(task.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Lieferung_senkt_einen_hoeheren_Status_nicht_berichtigt_F_L04()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var task = await TaskAsync(order, 1, status: 30);
        var position = await PositionAsync(order, task, status: 30);

        var result = await DeliveriesHandler().Handle(new RecordWarehouseDeliveries([Delivery(position, 1m)]), default);

        result.Value.Single().Applied.Should().BeTrue();
        position.Status.Should().Be(30, "das Original setzt fest 21 (F-L04)");
        task.Status.Should().Be(30);
    }

    [Fact]
    public async Task Schon_erfasste_Bewegung_wirkt_kein_zweites_Mal()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var position = await PositionAsync(order, await TaskAsync(order, 1));
        var delivery = Delivery(position, 2m);

        await DeliveriesHandler().Handle(new RecordWarehouseDeliveries([delivery]), default);
        var again = await DeliveriesHandler().Handle(new RecordWarehouseDeliveries([delivery, delivery]), default);

        again.Value.Should().Equal(
            new WarehouseDeliveryResultDto(delivery.MovementId, position.Id.Value, false, null),
            new WarehouseDeliveryResultDto(delivery.MovementId, position.Id.Value, false, null));
        position.DeliveredQuantity.Should().Be(2m);
        Store.Deliveries.Should().ContainSingle();
    }

    [Fact]
    public async Task Dieselbe_Bewegung_zweimal_im_selben_Aufruf_wirkt_einmal()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var position = await PositionAsync(order, await TaskAsync(order, 1));
        var delivery = Delivery(position, 2m);

        var result = await DeliveriesHandler().Handle(new RecordWarehouseDeliveries([delivery, delivery]), default);

        result.Value.Select(row => row.Applied).Should().Equal(true, false);
        position.DeliveredQuantity.Should().Be(2m);
    }

    [Fact]
    public async Task Geloeschte_verrechnete_und_unbekannte_Positionen_werden_abgelehnt()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var task = await TaskAsync(order, 1);
        var deleted = await PositionAsync(order, task);
        Positions.Remove(deleted);
        var invoiced = await PositionAsync(order, task, status: 35, sequence: 2);
        var linked = await PositionAsync(order, task, status: 30, sequence: 3);
        linked.SetInvoice(Guid.NewGuid(), 30);
        var deletedTask = await TaskAsync(order, 2);
        var inDeletedTask = await PositionAsync(order, deletedTask);
        Tasks.Remove(deletedTask);
        var unknown = Guid.NewGuid();

        var result = await DeliveriesHandler().Handle(
            new RecordWarehouseDeliveries(
            [
                Delivery(deleted, 1m),
                Delivery(invoiced, 1m),
                Delivery(linked, 1m),
                Delivery(inDeletedTask, -1m),
                new WarehouseDeliveryInput(Guid.NewGuid(), unknown, 1m, null),
            ]),
            default);

        result.Value.Select(row => (row.Applied, row.Rule)).Should().Equal(
            (false, OrderWarehouseRules.PositionClosed),
            (false, OrderWarehouseRules.PositionClosed),
            (false, OrderWarehouseRules.PositionClosed),
            (false, OrderWarehouseRules.PositionClosed),
            (false, OrderWarehouseRules.PositionUnknown));
        result.Value[4].PositionId.Should().Be(unknown);
        invoiced.DeliveredQuantity.Should().Be(0m);
        linked.DeliveredQuantity.Should().Be(0m);
        Store.Deliveries.Should().BeEmpty();
    }

    // ---- R-L33: Rücknahme ------------------------------------------------------------------------

    [Fact]
    public async Task Ruecknahme_mindert_die_gelieferte_Menge_nicht_unter_0_und_laesst_den_Status()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var task = await TaskAsync(order, 1, status: 21);
        var position = await PositionAsync(order, task, status: 21, delivered: 3m);
        var other = await PositionAsync(order, task, status: 21, delivered: 3m, sequence: 2);

        var result = await DeliveriesHandler().Handle(
            new RecordWarehouseDeliveries([Delivery(position, -5m), Delivery(other, -1m)]),
            default);

        result.Value.Should().OnlyContain(row => row.Applied);
        position.DeliveredQuantity.Should().Be(0m);
        other.DeliveredQuantity.Should().Be(2m);
        position.Status.Should().Be(21);
        Store.Deliveries.Select(row => row.Quantity).Should().Equal(-3m, -1m);
    }

    [Fact]
    public async Task Ruecknahme_ohne_gelieferte_Menge_gilt_als_angewendet_und_wirkt_auch_wiederholt_nicht()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var task = await TaskAsync(order, 1, status: 21);
        var position = await PositionAsync(order, task, status: 21, delivered: 0m);
        var back = Delivery(position, -2m);

        var first = await DeliveriesHandler().Handle(new RecordWarehouseDeliveries([back]), default);
        await DeliveriesHandler().Handle(new RecordWarehouseDeliveries([Delivery(position, 3m)]), default);
        var again = await DeliveriesHandler().Handle(new RecordWarehouseDeliveries([back]), default);

        first.Value.Should().Equal(new WarehouseDeliveryResultDto(back.MovementId, position.Id.Value, true, null));
        (Store.Deliveries[0].MovementId, Store.Deliveries[0].Quantity).Should().Be((back.MovementId, 0m));
        again.Value.Should().Equal(new WarehouseDeliveryResultDto(back.MovementId, position.Id.Value, false, null));
        position.DeliveredQuantity.Should().Be(3m, "die schon erfasste Rücknahme zieht nach der neuen Lieferung nichts ab");
    }

    [Theory]
    [InlineData(3, -5, 0)]
    [InlineData(3, -1, 2)]
    [InlineData(0, -1, 0)]
    [InlineData(-1, -1, -1)]
    public void Gelieferte_Menge_nach_der_Ruecknahme(decimal delivered, decimal delta, decimal expected)
    {
        RecordWarehouseDeliveriesHandler.ReturnedQuantity(delivered, delta).Should().Be(expected);
    }

    // ---- R-L30: Ersatzartikel --------------------------------------------------------------------

    [Fact]
    public async Task Ersatz_ohne_bisherige_Lieferung_ersetzt_den_Artikel_und_behaelt_den_Preis()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var task = await TaskAsync(order, 1);
        var position = await PositionAsync(order, task, unitPrice: 7m, quantity: 3m);
        var substitute = Catalog.Add("V-900");

        var result = await DeliveriesHandler().Handle(new RecordWarehouseDeliveries([Delivery(position, 3m, substitute.Id)]), default);

        result.Value.Single().Should().Be(new WarehouseDeliveryResultDto(result.Value[0].MovementId, position.Id.Value, true, null));
        position.ItemId.Should().Be(substitute.Id);
        position.ItemNumber.Should().Be("V-900");
        position.UnitPrice.Should().Be(7m, "der Preis bleibt");
        position.DeliveredQuantity.Should().Be(3m);
        position.Status.Should().Be(21);
        position.TotalAmount.Should().Be(21m, "der Auftrag rechnet neu");
        Positions.All.Should().HaveCount(1);
        PriceSource.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Ersatz_nach_einer_Lieferung_legt_eine_Kopie_mit_Preis_nach_AE_R27_an_berichtigt_F_L11()
    {
        var customerList = Guid.NewGuid();
        var customer = Customers.Add(priceListId: customerList);
        var order = await SeedOrderAsync(customerId: customer.Id, number: OrderA);
        var task = await TaskAsync(order, 1);
        var position = await PositionAsync(order, task, groupType: 3, quantity: 5m, delivered: 1m, factor: 3m, number: "M-1");
        var substitute = Catalog.Add("M-2", groupType: 3);
        PriceSource.ByList[customerList] = 5m;
        var movement = Guid.NewGuid();

        var result = await DeliveriesHandler().Handle(new RecordWarehouseDeliveries([Delivery(position, 2m, substitute.Id, movement)]), default);

        var copy = Positions.All.Single(row => row.Id != position.Id);
        result.Value.Single().Should().Be(new WarehouseDeliveryResultDto(movement, copy.Id.Value, true, null));
        copy.TaskId.Should().Be(task.Id);
        copy.ItemId.Should().Be(substitute.Id);
        copy.Quantity.Should().Be(2m);
        copy.DeliveredQuantity.Should().Be(2m);
        copy.Factor.Should().Be(3m, "Faktor der Quelle (das Original setzt keinen, F-L11)");
        copy.UnitPrice.Should().Be(5m, "Preisliste des Kunden, weil der Auftrag keine hat");
        copy.Status.Should().Be(OrderStatusRules.WarehouseIssued);
        copy.Sequence.Should().Be(2);
        copy.TotalAmount.Should().Be(30m, "2 × Faktor 3 × 5.00");
        position.DeliveredQuantity.Should().Be(1m, "die Quelle bleibt");
        position.ItemId.Should().NotBe(substitute.Id);
        PriceSource.Requests.Should().ContainSingle().Which.Should().Be(new OrderPriceRequest(substitute.Id, order.OrderDate, customerList, Zurich));
        Store.Deliveries.Single().PositionId.Should().Be(copy.Id);
    }

    [Fact]
    public async Task Zwei_Kopien_im_selben_Aufruf_erhalten_je_eine_eigene_Reihenfolge()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var task = await TaskAsync(order, 1);
        var position = await PositionAsync(order, task, delivered: 1m);
        var substitute = Catalog.Add("V-901");
        PriceSource.Standard = 2m;

        await DeliveriesHandler().Handle(
            new RecordWarehouseDeliveries([Delivery(position, 1m, substitute.Id), Delivery(position, 1m, substitute.Id)]),
            default);

        Positions.All.Where(row => row.Id != position.Id).Select(row => row.Sequence).Should().Equal(2, 3);
    }

    [Fact]
    public async Task Ersatz_einer_anderen_Art_oder_unbekannt_wird_abgelehnt()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var task = await TaskAsync(order, 1);
        var position = await PositionAsync(order, task);
        var rent = Catalog.Add("M-1", groupType: 3);

        var result = await DeliveriesHandler().Handle(
            new RecordWarehouseDeliveries([Delivery(position, 1m, rent.Id), Delivery(position, 1m, Guid.NewGuid())]),
            default);

        result.Value.Select(row => (row.Applied, row.Rule)).Should().Equal(
            (false, OrderWarehouseRules.SubstituteKindMismatch),
            (false, OrderWarehouseRules.SubstituteUnknown));
        position.DeliveredQuantity.Should().Be(0m);
        position.Status.Should().Be(20);
        task.Status.Should().Be(20);
    }

    [Fact]
    public async Task Ersatz_ohne_Artikelkatalog_wird_ganz_abgelehnt()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var position = await PositionAsync(order, await TaskAsync(order, 1));
        var plain = await PositionAsync(order, await TaskAsync(order, 2));
        Catalog.IsAvailable = false;

        var result = await DeliveriesHandler().Handle(
            new RecordWarehouseDeliveries([Delivery(plain, 1m), Delivery(position, 1m, Guid.NewGuid())]),
            default);

        result.IsFailed.Should().BeTrue();
        RuleOf(result).Should().Be("integration.item_catalog.unavailable");
        plain.DeliveredQuantity.Should().Be(0m);
    }

    [Fact]
    public async Task Ersatz_mit_demselben_Artikel_ist_eine_gewoehnliche_Lieferung()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var position = await PositionAsync(order, await TaskAsync(order, 1), delivered: 1m);
        Catalog.IsAvailable = false;

        var result = await DeliveriesHandler().Handle(new RecordWarehouseDeliveries([Delivery(position, 1m, position.ItemId)]), default);

        result.Value.Single().Applied.Should().BeTrue();
        position.DeliveredQuantity.Should().Be(2m);
        Positions.All.Should().HaveCount(1);
    }

    [Fact]
    public async Task Lieferung_und_Ersatz_derselben_Position_im_selben_Aufruf_ergeben_eine_Kopie()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var task = await TaskAsync(order, 1);
        var position = await PositionAsync(order, task, quantity: 5m);
        var substitute = Catalog.Add("V-903");
        PriceSource.Standard = 4m;

        var result = await DeliveriesHandler().Handle(
            new RecordWarehouseDeliveries([Delivery(position, 1m), Delivery(position, 2m, substitute.Id)]),
            default);

        var copy = Positions.All.Single(row => row.Id != position.Id);
        result.Value.Select(row => row.PositionId).Should().Equal(position.Id.Value, copy.Id.Value);
        position.ItemId.Should().NotBe(substitute.Id, "die Position hat zuerst eine Lieferung erhalten");
        position.DeliveredQuantity.Should().Be(1m);
        copy.ItemId.Should().Be(substitute.Id);
        copy.DeliveredQuantity.Should().Be(2m);
        Store.Deliveries.Select(row => row.PositionId).Should().Equal(position.Id, copy.Id);
    }

    [Fact]
    public async Task Ersatz_ohne_Lieferung_und_danach_derselbe_Ersatz_liefern_an_die_Position()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var position = await PositionAsync(order, await TaskAsync(order, 1), quantity: 5m);
        var substitute = Catalog.Add("V-904");

        var result = await DeliveriesHandler().Handle(
            new RecordWarehouseDeliveries([Delivery(position, 1m, substitute.Id), Delivery(position, 2m, substitute.Id)]),
            default);

        result.Value.Should().OnlyContain(row => row.Applied && row.PositionId == position.Id.Value);
        position.ItemId.Should().Be(substitute.Id);
        position.DeliveredQuantity.Should().Be(3m);
        Positions.All.Should().ContainSingle();
        PriceSource.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Preisfehler_bei_der_zweiten_Lieferung_laesst_nichts_zurueck()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var task = await TaskAsync(order, 1);
        var plain = await PositionAsync(order, task);
        var delivered = await PositionAsync(order, task, delivered: 1m, sequence: 2);
        var substitute = Catalog.Add("V-902");
        PriceSource.Failure = new FluentResults.Error("Die Preisfindung ist nicht erreichbar.");

        var result = await DeliveriesHandler().Handle(
            new RecordWarehouseDeliveries([Delivery(plain, 2m), Delivery(delivered, 1m, substitute.Id)]),
            default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Message.Should().Be("Die Preisfindung ist nicht erreichbar.");
        plain.DeliveredQuantity.Should().Be(0m, "angewendet wird erst, wenn alle Bewegungen geprüft und alle Preise gelesen sind");
        plain.Status.Should().Be(20);
        task.Status.Should().Be(20);
        delivered.DeliveredQuantity.Should().Be(1m);
        Positions.All.Should().HaveCount(2, "keine Kopie");
        Store.Deliveries.Should().BeEmpty();
        Store.DiscardCount.Should().Be(0, "es gab noch nichts zu verwerfen");
        await _sync.DidNotReceiveWithAnyArgs().SyncTaskAsync(default, default);
    }

    [Fact]
    public async Task Regelverstoss_nach_den_ersten_Aenderungen_verwirft_die_nicht_gespeicherten_Aenderungen()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var task = await TaskAsync(order, 1);
        var plain = await PositionAsync(order, task);
        var target = await PositionAsync(order, task, sequence: 2);
        var broken = new ItemSnapshot(Guid.NewGuid(), new string('X', 60), "Ersatz mit zu langer Nummer", 1, false, true, false, true, 1);
        Catalog.Items[broken.Id] = broken;

        var result = await DeliveriesHandler().Handle(
            new RecordWarehouseDeliveries([Delivery(plain, 1m), Delivery(target, 1m, broken.Id)]),
            default);

        result.IsFailed.Should().BeTrue();
        RuleOf(result).Should().Be("order.position.item_number_too_long");
        Store.DiscardCount.Should().Be(1, "die erste Lieferung ist schon angewendet; der Datenzugriff verwirft sie vor der Antwort");
        await _sync.DidNotReceiveWithAnyArgs().SyncTaskAsync(default, default);
    }

    [Fact]
    public async Task Gelungene_Nachmeldung_verwirft_nichts()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var position = await PositionAsync(order, await TaskAsync(order, 1));

        var result = await DeliveriesHandler().Handle(new RecordWarehouseDeliveries([Delivery(position, 1m)]), default);

        result.IsSuccess.Should().BeTrue();
        Store.DiscardCount.Should().Be(0);
    }

    [Fact]
    public void Menge_0_hat_eine_eigene_deutsche_Meldung()
    {
        var id = Guid.NewGuid();

        var errors = new RecordWarehouseDeliveriesValidator().Validate(new RecordWarehouseDeliveries([new(id, id, 0m, null)])).Errors;

        errors.Select(error => error.ErrorMessage).Should().Equal(OrderWarehouseRules.ZeroQuantityMessage);
    }

    [Fact]
    public void Nachmeldung_verlangt_Ids_eine_Menge_und_Ersatz_nur_bei_Lieferung()
    {
        var validator = new RecordWarehouseDeliveriesValidator();
        var id = Guid.NewGuid();

        validator.Validate(new RecordWarehouseDeliveries([new(id, id, 1m, null)])).IsValid.Should().BeTrue();
        validator.Validate(new RecordWarehouseDeliveries([])).IsValid.Should().BeFalse();
        validator.Validate(new RecordWarehouseDeliveries([new(id, id, 0m, null)])).IsValid.Should().BeFalse();
        validator.Validate(new RecordWarehouseDeliveries([new(id, id, 1.005m, null)])).IsValid.Should().BeFalse();
        validator.Validate(new RecordWarehouseDeliveries([new(Guid.Empty, id, 1m, null)])).IsValid.Should().BeFalse();
        validator.Validate(new RecordWarehouseDeliveries([new(id, id, -1m, Guid.NewGuid())])).IsValid.Should().BeFalse();
        validator.Validate(new RecordWarehouseDeliveries([new(id, id, 1m, Guid.Empty)])).IsValid.Should().BeFalse();
        validator.Validate(new RecordWarehouseDeliveries(Enumerable.Range(0, 201).Select(_ => new WarehouseDeliveryInput(id, id, 1m, null)).ToList()))
            .IsValid.Should().BeFalse();
    }

    // ---- R-L53: Bedarf ---------------------------------------------------------------------------

    [Fact]
    public async Task Bedarf_nennt_die_Positionen_der_Gruppenart_im_Zeitraum_und_Bereich()
    {
        var order = await SeedOrderAsync(number: OrderA);
        var inRange = await TaskAsync(order, 1, dateFrom: new DateOnly(2026, 12, 3));
        var late = await TaskAsync(order, 2, dateFrom: new DateOnly(2027, 1, 5));
        var rent = await PositionAsync(order, inRange, groupType: 3, quantity: 6m, number: "M-1");
        await PositionAsync(order, inRange, groupType: 3, isWarehouseRent: true, sequence: 2);
        await PositionAsync(order, inRange, groupType: 1, sequence: 3);
        await PositionAsync(order, late, groupType: 3);
        var deleted = await PositionAsync(order, inRange, groupType: 3, sequence: 4);
        Positions.Remove(deleted);

        var result = await new ListWarehouseDemandHandler(Store, User)
            .Handle(new ListWarehouseDemand(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), Zurich, 3), default);

        result.Value.Should().Equal(new WarehouseDemandRowDto(order.Id.Value, OrderA, inRange.Id.Value, 1, new DateOnly(2026, 12, 3), order.CustomerId, rent.ItemId, 6m));
        Store.LastDemandLimit.Should().Be(OrderWarehouseRules.MaxDemandRows + 1);
    }

    [Fact]
    public async Task Bedarf_mit_zu_vielen_Zeilen_wird_abgelehnt()
    {
        var store = Substitute.For<IOrderWarehouseStore>();
        var row = new WarehouseDemandRowDto(Guid.NewGuid(), OrderA, Guid.NewGuid(), 1, Today, null, Guid.NewGuid(), 1m);
        store.ListDemandAsync(Arg.Any<WarehouseDemandFilter>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Enumerable.Repeat(row, OrderWarehouseRules.MaxDemandRows + 1).ToList());

        var result = await new ListWarehouseDemandHandler(store, User).Handle(new ListWarehouseDemand(Today, Today, Zurich, 1), default);

        result.IsFailed.Should().BeTrue();
        RuleOf(result).Should().Be(OrderWarehouseRules.DemandTooManyRows);
    }

    [Fact]
    public void Bedarf_umfasst_hoechstens_366_Tage_und_Gruppenart_1_oder_3()
    {
        var validator = new ListWarehouseDemandValidator();
        var from = new DateOnly(2026, 1, 1);

        validator.Validate(new ListWarehouseDemand(from, from.AddDays(365), Zurich, 1)).IsValid.Should().BeTrue("366 Tage");
        validator.Validate(new ListWarehouseDemand(from, from.AddDays(366), Zurich, 1)).IsValid.Should().BeFalse("367 Tage");
        validator.Validate(new ListWarehouseDemand(from, from.AddDays(-1), Zurich, 1)).IsValid.Should().BeFalse();
        validator.Validate(new ListWarehouseDemand(from, from, Zurich, 2)).IsValid.Should().BeFalse();
        validator.Validate(new ListWarehouseDemand(from, from, Guid.Empty, 3)).IsValid.Should().BeFalse();
    }
}
