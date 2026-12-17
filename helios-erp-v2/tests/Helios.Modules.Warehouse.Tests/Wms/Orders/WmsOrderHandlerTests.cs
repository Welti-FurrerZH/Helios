using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>Befehle und Abfragen der Lageraufträge: Rechte, Abschliessen, Abgleich, Lieferschein, Schrittkosten.</summary>
public sealed class WmsOrderHandlerTests
{
    private static readonly DateOnly Day = new(2026, 12, 15);

    private static WmsOrderTestUser User(params string[] permissions) => new(WmsOrderTestKit.UserId, permissions);

    [Fact]
    public async Task Create_from_quick_entry_needs_the_quick_order_right()
    {
        var kit = new WmsOrderTestKit();
        var handler = new CreateWmsOrderHandler(kit.Service, kit.ClientDirectory, User(WmsPermissions.OrdersEdit));

        var result = await handler.Handle(
            new CreateWmsOrder(Guid.NewGuid(), WmsOrderTestKit.ClientId, null, WmsOrderTestKit.DossierId, null, WmsOrderTestKit.Input(Day), [], WmsOrderSource.QuickEntry),
            CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is ForbiddenError);
    }

    [Fact]
    public async Task Create_for_an_invisible_client_is_not_found()
    {
        var kit = new WmsOrderTestKit();
        kit.ClientDirectory.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns(new HashSet<Guid> { WmsOrderTestKit.OtherClientId });
        var handler = new CreateWmsOrderHandler(kit.Service, kit.ClientDirectory, User(WmsPermissions.OrdersEdit));

        var result = await handler.Handle(
            new CreateWmsOrder(Guid.NewGuid(), WmsOrderTestKit.ClientId, null, WmsOrderTestKit.DossierId, null, WmsOrderTestKit.Input(Day), [], WmsOrderSource.Mask),
            CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is NotFoundError);
        await kit.OrderGateway.DidNotReceiveWithAnyArgs().CreateOrderAsync(default!, default);
    }

    [Fact]
    public async Task Update_needs_the_order_right_even_from_quick_entry()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder();
        var quickOnly = new UpdateWmsOrderHandler(kit.Service, kit.Reader, kit.ClientDirectory, User(WmsPermissions.QuickOrdersEdit));

        var refused = await quickOnly.Handle(new UpdateWmsOrder(WmsOrderTestKit.OrderId, WmsOrderTestKit.Input(Day), WmsOrderSource.QuickEntry), CancellationToken.None);

        refused.Errors.Should().ContainSingle(error => error is ForbiddenError);
        await kit.OrderGateway.DidNotReceiveWithAnyArgs().UpdateOrderAsync(default, default!, default);

        kit.OrderGateway.UpdateOrderAsync(default, default!, default).ReturnsForAnyArgs(Result.Ok());
        var allowed = new UpdateWmsOrderHandler(kit.Service, kit.Reader, kit.ClientDirectory, User(WmsPermissions.OrdersEdit));
        (await allowed.Handle(new UpdateWmsOrder(WmsOrderTestKit.OrderId, WmsOrderTestKit.Input(Day), WmsOrderSource.QuickEntry), CancellationToken.None))
            .IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Desktop_commands_refuse_the_portal_source()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder();
        var user = User(WmsPermissions.OrdersEdit, WmsPermissions.QuickOrdersEdit);

        var created = await new CreateWmsOrderHandler(kit.Service, kit.ClientDirectory, user).Handle(
            new CreateWmsOrder(Guid.NewGuid(), WmsOrderTestKit.ClientId, null, WmsOrderTestKit.DossierId, null, WmsOrderTestKit.Input(Day), [], WmsOrderSource.Portal),
            CancellationToken.None);
        var updated = await new UpdateWmsOrderHandler(kit.Service, kit.Reader, kit.ClientDirectory, user).Handle(
            new UpdateWmsOrder(WmsOrderTestKit.OrderId, WmsOrderTestKit.Input(Day), WmsOrderSource.Portal),
            CancellationToken.None);

        created.IsFailed.Should().BeTrue();
        updated.IsFailed.Should().BeTrue();
        await kit.OrderGateway.DidNotReceiveWithAnyArgs().CreateOrderAsync(default!, default);
        await kit.OrderGateway.DidNotReceiveWithAnyArgs().UpdateOrderAsync(default, default!, default);
        new CreateWmsOrderValidator().Validate(new CreateWmsOrder(
            Guid.NewGuid(), WmsOrderTestKit.ClientId, null, null, null, WmsOrderTestKit.Input(Day), [], WmsOrderSource.Portal)).IsValid.Should().BeFalse();
        new UpdateWmsOrderValidator().Validate(new UpdateWmsOrder(WmsOrderTestKit.OrderId, WmsOrderTestKit.Input(Day), WmsOrderSource.Portal))
            .IsValid.Should().BeFalse();
        new UpdateWmsOrderValidator().Validate(new UpdateWmsOrder(WmsOrderTestKit.OrderId, WmsOrderTestKit.Input(Day), WmsOrderSource.Mask))
            .IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Delete_needs_the_delete_right()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder();
        var handler = new DeleteWmsOrderHandler(kit.Service, kit.Reader, kit.ClientDirectory, User(WmsPermissions.OrdersEdit));

        var result = await handler.Handle(new DeleteWmsOrder(WmsOrderTestKit.OrderId), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is ForbiddenError);
    }

    [Fact]
    public async Task Close_calls_the_port_first_then_completes_lines_and_frees_the_lock_WR_59()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue), (WmsOrderTestKit.SecondItemId, 1m, WmsLineTypes.Receipt));
        order.Lock(WmsOrderTestKit.TaskId, WmsOrderTestKit.OtherUserId, WmsDirection.Issue, DateTimeOffset.UnixEpoch, false);
        kit.OrderGateway.CloseTaskPositionsAsync(WmsOrderTestKit.TaskId, Arg.Any<CancellationToken>()).Returns(Result.Ok(3));
        var handler = new CloseWmsTaskHandler(kit.Orders, kit.OrderGateway, kit.WarehouseOrders, kit.ClientDirectory, kit.ReleaseHook, User(WmsPermissions.CloseTask), kit.Clock);

        var result = await handler.Handle(new CloseWmsTask(WmsOrderTestKit.TaskId, false), CancellationToken.None);

        result.Value.Should().Be(3);
        order.Lines.Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Completed);
        order.GetTask(WmsOrderTestKit.TaskId).LockedByUserId.Should().BeNull();
        order.GetTask(WmsOrderTestKit.TaskId).ClosedAt.Should().NotBeNull();
        await kit.ReleaseHook.Received(1).OnReleasedAsync(WmsOrderTestKit.TaskId, (int)WmsDirection.Issue, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Close_keeps_own_rows_when_the_port_fails()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        kit.OrderGateway.CloseTaskPositionsAsync(WmsOrderTestKit.TaskId, Arg.Any<CancellationToken>()).Returns(Result.Fail<int>("Auftrag gesperrt"));
        var handler = new CloseWmsTaskHandler(kit.Orders, kit.OrderGateway, kit.WarehouseOrders, kit.ClientDirectory, kit.ReleaseHook, User(WmsPermissions.CloseTask), kit.Clock);

        var result = await handler.Handle(new CloseWmsTask(WmsOrderTestKit.TaskId, false), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        order.Lines.Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Open);
    }

    [Fact]
    public async Task Close_dry_run_counts_open_positions_like_the_close_and_changes_nothing()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        var sale = Position("L-1", 1, false);
        var warehouseRent = Position("Miete", 3, true);
        var service = Position("Arbeit", 2, false);
        var reported = Position("L-2", 1, false);
        kit.OrderGateway.ListDeliveryPositionsAsync(WmsOrderTestKit.TaskId, Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<WmsDeliveryPosition>>([sale, warehouseRent, service, reported]));
        kit.WarehouseOrders.GetPositionsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new List<WarehousePosition> { State(sale, 20), State(warehouseRent, 20), State(service, 20), State(reported, 30) });
        var handler = new CloseWmsTaskHandler(kit.Orders, kit.OrderGateway, kit.WarehouseOrders, kit.ClientDirectory, kit.ReleaseHook, User(WmsPermissions.CloseTask), kit.Clock);

        var result = await handler.Handle(new CloseWmsTask(WmsOrderTestKit.TaskId, true), CancellationToken.None);

        result.Value.Should().Be(2, "Verkauf und Lagermiete unter 30; Status 30 und Gruppenart 2 zählen nicht");
        await kit.WarehouseOrders.Received(1).GetPositionsAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 3 && !ids.Contains(service.PositionId)),
            Arg.Any<CancellationToken>());
        order.Lines.Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Open);
        await kit.OrderGateway.DidNotReceiveWithAnyArgs().CloseTaskPositionsAsync(default, default);
    }

    [Fact]
    public async Task Close_dry_run_without_the_warehouse_order_port_reports_unavailable()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        kit.WarehouseOrders.IsAvailable.Returns(false);
        var handler = new CloseWmsTaskHandler(kit.Orders, kit.OrderGateway, kit.WarehouseOrders, kit.ClientDirectory, kit.ReleaseHook, User(WmsPermissions.CloseTask), kit.Clock);

        var result = await handler.Handle(new CloseWmsTask(WmsOrderTestKit.TaskId, true), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        await kit.OrderGateway.DidNotReceiveWithAnyArgs().ListDeliveryPositionsAsync(default, default);
    }

    [Fact]
    public async Task Close_needs_the_close_right()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder();
        var handler = new CloseWmsTaskHandler(kit.Orders, kit.OrderGateway, kit.WarehouseOrders, kit.ClientDirectory, kit.ReleaseHook, User(WmsPermissions.OrdersEdit), kit.Clock);

        var result = await handler.Handle(new CloseWmsTask(WmsOrderTestKit.TaskId, false), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is ForbiddenError);
    }

    [Fact]
    public async Task Sync_raises_pending_tasks_and_counts_successes()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        order.MarkTaskStatusSync(WmsOrderTestKit.TaskId, SyncState.Pending);
        kit.OrderGateway.RaiseTaskStatusAsync(WmsOrderTestKit.TaskId, WmsTaskStatus.IssueBooked, Arg.Any<CancellationToken>()).Returns(Result.Ok());
        var handler = new SyncWmsTaskStatusesHandler(kit.Orders, kit.DeviceOrders, User(WmsPermissions.Administrator));

        var result = await handler.Handle(new SyncWmsTaskStatuses(), CancellationToken.None);

        result.Value.Should().Be(1);
        order.GetTask(WmsOrderTestKit.TaskId).TaskStatusSync.Should().Be(SyncState.Done);
        (await handler.Handle(new SyncWmsTaskStatuses(), CancellationToken.None)).Value.Should().Be(0);
    }

    [Fact]
    public async Task Sync_is_for_administrators()
    {
        var kit = new WmsOrderTestKit();
        var handler = new SyncWmsTaskStatusesHandler(kit.Orders, kit.DeviceOrders, User(WmsPermissions.OrdersEdit));

        var result = await handler.Handle(new SyncWmsTaskStatuses(), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is ForbiddenError);
    }

    [Fact]
    public async Task Delivery_note_combines_client_lines_and_positions_without_rent_WR_60()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        order.RecordDelivery(order.Lines[0].Id, 2m);
        kit.TaskInfoIs(WmsOrderTestKit.TaskId, Day);
        kit.OrderGateway.GetOrderHeadsAsync(default!, default).ReturnsForAnyArgs(new List<WmsOrderHead>
        {
            new(WmsOrderTestKit.OrderId, 2_612_345, WmsOrderTestKit.DossierId, 2_261_104_005, WmsOrderTestKit.DepartmentId, null, WmsOrderTestKit.CustomerId,
                null, "Ausstellung", "REF-9", Day, null, null, false),
        });
        kit.OrderGateway.ListDeliveryPositionsAsync(WmsOrderTestKit.TaskId, Arg.Any<CancellationToken>()).Returns(Result.Ok<IReadOnlyList<WmsDeliveryPosition>>(
        [
            Position("L-1", 1, false),
            Position("Miete", 3, true),
            Position("Arbeit", 2, false),
        ]));
        kit.Serials.ListByLinesAsync(default!, default).ReturnsForAnyArgs(new List<WmsSerialRowDto>
        {
            Serial("S-2", order.Lines[0].Id.Value),
            Serial("S-1", order.Lines[0].Id.Value),
        });
        var source = new WmsDeliveryNoteSource(kit.Directory, kit.OrderGateway, kit.ClientDirectory, kit.Serials);

        var result = await source.GetAsync(WmsOrderTestKit.TaskId, "de", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.CustomerReference.Should().Be("REF-9");
        result.Value.Lines.Should().HaveCount(2);
        result.Value.Lines[0].Should().Match<WmsDeliveryNoteLine>(line => line.IsClientItem && line.OrderTypeText == "A" && line.DeliveredQuantity == 2m
            && line.SerialNumbers!.SequenceEqual(new[] { "S-1", "S-2" }));
        result.Value.Lines[1].Should().Match<WmsDeliveryNoteLine>(line => !line.IsClientItem && line.ItemNumber == "L-1");
    }

    [Fact]
    public async Task Delivery_note_of_a_deleted_task_is_not_found()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder();
        kit.TaskInfoIs(WmsOrderTestKit.TaskId, Day, isDeleted: true);
        var source = new WmsDeliveryNoteSource(kit.Directory, kit.OrderGateway, kit.ClientDirectory, kit.Serials);

        var result = await source.GetAsync(WmsOrderTestKit.TaskId, "de", CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is NotFoundError);
    }

    [Fact]
    public async Task Archive_without_provider_stores_in_the_fallback()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder();
        var archive = Substitute.For<IWmsDocumentArchive>();
        var files = Substitute.For<IWmsFileStore>();
        var fileId = WmsFileId.New();
        files.PutAsync(default!, default!, default).ReturnsForAnyArgs(fileId);
        files.GetAsync(fileId, Arg.Any<CancellationToken>()).Returns(((byte[] Content, string ContentType)?)(new byte[] { 1, 2, 3 }, "application/pdf"));
        kit.Reader.Files[fileId] = ("application/pdf", 3L);
        var store = new WmsTaskDocumentStore(archive, files, kit.Orders, kit.Reader);
        var handler = new ArchiveDeliveryNoteHandler(kit.Reader, store, kit.ClientDirectory, User(WmsPermissions.OrdersEdit));

        var result = await handler.Handle(new ArchiveDeliveryNote(WmsOrderTestKit.TaskId, "Lieferschein.pdf", [1, 2, 3]), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        kit.Orders.Documents.Should().ContainSingle(document => document.Id == result.Value && document.Kind == WmsTaskDocumentKind.DeliveryNote);
        (await store.OpenAsync(result.Value, CancellationToken.None))!.Content.Should().Equal(1, 2, 3);
        files.ClearReceivedCalls();
        (await store.ListAsync(WmsOrderTestKit.OrderId, CancellationToken.None)).Should().ContainSingle(info => info.Size == 3
            && info.ContentType == "application/pdf"
            && info.FileName == "Lieferschein.pdf");
        await files.DidNotReceiveWithAnyArgs().GetAsync(default, default);
    }

    [Fact]
    public async Task Archive_with_provider_uses_the_port()
    {
        var kit = new WmsOrderTestKit();
        var archive = Substitute.For<IWmsDocumentArchive>();
        archive.IsAvailable.Returns(true);
        var archived = Guid.NewGuid();
        archive.StoreTaskDocumentAsync(default, default, default!, default!, default!, default).ReturnsForAnyArgs(Result.Ok(archived));
        var store = new WmsTaskDocumentStore(archive, Substitute.For<IWmsFileStore>(), kit.Orders, kit.Reader);

        var result = await store.StoreAsync(WmsOrderTestKit.OrderId, WmsOrderTestKit.TaskId, WmsTaskDocumentKind.DeliveryNote, "L.pdf", "application/pdf", [1], CancellationToken.None);

        result.Value.Should().Be(archived);
        kit.Orders.Documents.Should().BeEmpty();
    }

    [Fact]
    public async Task Step_costs_come_from_the_calculator_with_task_numbers_WR_72()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder();
        kit.TaskInfoIs(WmsOrderTestKit.TaskId, Day);
        var calculator = Substitute.For<IWmsPriceCalculator>();
        var step = Guid.NewGuid();
        calculator.StepCostsAsync(WmsOrderTestKit.ClientId, Day, Day.AddDays(30), null, Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<WmsStepCost>>([new WmsStepCost(WmsOrderTestKit.TaskId, step, "Verpacken", 1, WmsLineTypes.Issue, 42m)]));
        var handler = new ListStepCostsHandler(calculator, kit.Directory, kit.ClientDirectory, User(WmsPermissions.ReportsView));

        var result = await handler.Handle(new ListStepCosts(WmsOrderTestKit.ClientId, Day, Day.AddDays(30)), CancellationToken.None);

        result.Value.Should().ContainSingle(row => row.OrderNumber == 2_612_345 && row.TaskNumber == 1 && row.Amount == 42m && row.StepDescription == "Verpacken");
    }

    [Fact]
    public void Step_costs_period_is_at_most_366_days()
    {
        var validator = new ListStepCostsValidator();

        validator.Validate(new ListStepCosts(WmsOrderTestKit.ClientId, Day, Day.AddDays(365))).IsValid.Should().BeTrue();
        validator.Validate(new ListStepCosts(WmsOrderTestKit.ClientId, Day, Day.AddDays(366))).IsValid.Should().BeFalse();
        validator.Validate(new ListStepCosts(WmsOrderTestKit.ClientId, Day, Day.AddDays(-1))).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Get_task_returns_lines_with_serial_numbers()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        kit.TaskInfoIs(WmsOrderTestKit.TaskId, Day);
        kit.Serials.ListByLinesAsync(default!, default).ReturnsForAnyArgs(new List<WmsSerialRowDto> { Serial("S-7", order.Lines[0].Id.Value) });
        var stock = Substitute.For<IWmsAvailableStock>();
        stock.GetAsync(default!, default).ReturnsForAnyArgs(new Dictionary<Guid, WmsItemStock>());
        var handler = new GetWmsTaskHandler(kit.Directory, kit.Serials, kit.ClientDirectory, stock, User(WmsPermissions.OrdersView));

        var result = await handler.Handle(new GetWmsTask(WmsOrderTestKit.TaskId), CancellationToken.None);

        result.Value.Task.ClientName.Should().Be("Museum Muster");
        result.Value.Lines.Should().ContainSingle(line => line.SerialNumbers.Single() == "S-7");
    }

    [Fact]
    public void Validators_check_form()
    {
        new SaveWmsOrderLinesValidator().Validate(new SaveWmsOrderLines(WmsOrderTestKit.TaskId, [])).IsValid.Should().BeFalse();
        new SaveWmsOrderLinesValidator().Validate(new SaveWmsOrderLines(WmsOrderTestKit.TaskId, [new WmsLineChangeDto(null, null, true)])).IsValid.Should().BeFalse();
        new CreateWmsOrderValidator().Validate(new CreateWmsOrder(
            Guid.NewGuid(), WmsOrderTestKit.ClientId, null, null, null, WmsOrderTestKit.Input(Day), [], WmsOrderSource.Migration)).IsValid.Should().BeFalse();
        new CreateWmsOrderValidator().Validate(new CreateWmsOrder(
            Guid.NewGuid(), WmsOrderTestKit.ClientId, null, null, null, WmsOrderTestKit.Input(Day),
            [new WmsLineInputDto(WmsOrderTestKit.ItemId, 0m, WmsLineTypes.Issue, string.Empty, 0m, null)], WmsOrderSource.Mask)).IsValid.Should().BeFalse();
        new ArchiveDeliveryNoteValidator().Validate(new ArchiveDeliveryNote(WmsOrderTestKit.TaskId, "L.pdf", [])).IsValid.Should().BeFalse();
        new SyncWmsTaskStatusesValidator().Validate(new SyncWmsTaskStatuses(201)).IsValid.Should().BeFalse();
    }

    private static WmsDeliveryPosition Position(string number, int groupType, bool isRent) =>
        new(Guid.NewGuid(), WmsOrderTestKit.TaskId, Guid.NewGuid(), number, "Leistung", 1m, 0m, WmsLineTypes.Issue, string.Empty, groupType, isRent, false);

    private static WarehousePosition State(WmsDeliveryPosition position, int status) =>
        new(position.PositionId, WmsOrderTestKit.OrderId, 2_612_345, position.TaskId, 1, false, position.ItemId, position.GroupTypeNumber,
            position.IsWarehouseRent, position.Quantity, position.DeliveredQuantity, status, WmsOrderTestKit.CustomerId, false);

    private static WmsSerialRowDto Serial(string number, Guid lineId) =>
        new(Guid.NewGuid(), DataOrigin.Wms, SerialKind.Serial, number, WmsOrderTestKit.ItemId, "A-100", "Vitrine", WmsOrderTestKit.ClientId,
            SerialState.Issued, "ausgelagert", null, string.Empty, lineId, null, false);
}
