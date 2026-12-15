using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>Gerät und Handbuchung: Liste, Sperre, Abschluss, Nachmeldung (WR-51 bis WR-54, WR-61).</summary>
public sealed class WmsDeviceOrdersTests
{
    private static readonly DateOnly Friday = new(2026, 12, 18);

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault();

    private static WmsBookingInput Input(Guid clientId) =>
        new(Guid.NewGuid(), clientId, [], 2, false);

    private static WmsBookingResult Applied() => new(Guid.NewGuid(), true, false, 1, 1m, [], [Guid.NewGuid()]);

    [Fact]
    public async Task Accept_locks_the_direction_and_sets_lines_in_progress()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue), (WmsOrderTestKit.SecondItemId, 1m, WmsLineTypes.Receipt));

        var result = await kit.DeviceOrders.AcceptAsync(WmsOrderTestKit.TaskId, WmsDirection.Issue, WmsOrderTestKit.UserId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.UserName.Should().Be("Muster Max");
        order.GetTask(WmsOrderTestKit.TaskId).LockedByUserId.Should().Be(WmsOrderTestKit.UserId);
        order.LinesOf(WmsOrderTestKit.TaskId, WmsDirection.Issue).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.InProgress);
        order.LinesOf(WmsOrderTestKit.TaskId, WmsDirection.Receipt).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Open);
    }

    [Fact]
    public async Task Accept_of_a_task_locked_by_someone_else_names_the_holder()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        order.Lock(WmsOrderTestKit.TaskId, WmsOrderTestKit.OtherUserId, WmsDirection.Issue, DateTimeOffset.UnixEpoch, false);

        var result = await kit.DeviceOrders.AcceptAsync(WmsOrderTestKit.TaskId, WmsDirection.Issue, WmsOrderTestKit.UserId, CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.TaskLocked);
        result.Errors[0].Message.Should().Be("in Bearbeitung von Beispiel Bea");
    }

    [Fact]
    public async Task Accept_without_open_lines_reports_completed()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        order.CompleteDirection(WmsOrderTestKit.TaskId, WmsDirection.Issue);

        var result = await kit.DeviceOrders.AcceptAsync(WmsOrderTestKit.TaskId, WmsDirection.Issue, WmsOrderTestKit.UserId, CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.TaskCompleted);
    }

    [Fact]
    public async Task Release_by_another_user_is_refused_administrator_may_and_hook_runs()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        order.Lock(WmsOrderTestKit.TaskId, WmsOrderTestKit.OtherUserId, WmsDirection.Issue, DateTimeOffset.UnixEpoch, false);

        var refused = await kit.DeviceOrders.ReleaseAsync(WmsOrderTestKit.TaskId, WmsDirection.Issue, WmsOrderTestKit.UserId, false, CancellationToken.None);
        refused.IsFailed.Should().BeTrue();
        await kit.ReleaseHook.DidNotReceiveWithAnyArgs().OnReleasedAsync(default, default, default);

        var released = await kit.DeviceOrders.ReleaseAsync(WmsOrderTestKit.TaskId, WmsDirection.Issue, WmsOrderTestKit.UserId, true, CancellationToken.None);

        released.IsSuccess.Should().BeTrue();
        order.GetTask(WmsOrderTestKit.TaskId).LockedByUserId.Should().BeNull();
        order.Lines.Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Open);
        await kit.ReleaseHook.Received(1).OnReleasedAsync(WmsOrderTestKit.TaskId, (int)WmsDirection.Issue, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Complete_needs_the_own_lock_F_WK_14()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        order.Lock(WmsOrderTestKit.TaskId, WmsOrderTestKit.OtherUserId, WmsDirection.Issue, DateTimeOffset.UnixEpoch, false);

        var result = await kit.DeviceOrders.CompleteAsync(
            WmsOrderTestKit.TaskId, WmsDirection.Issue, Input(WmsOrderTestKit.ClientId), false, false, WmsOrderTestKit.UserId, CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.TaskNotLocked);
        await kit.Engine.DidNotReceiveWithAnyArgs().BookAsync(default, default!, default, default, default);
    }

    [Fact]
    public async Task Complete_issue_books_on_the_order_and_marks_the_notification_pending()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        order.Lock(WmsOrderTestKit.TaskId, WmsOrderTestKit.UserId, WmsDirection.Issue, DateTimeOffset.UnixEpoch, false);
        kit.TaskInfoIs(WmsOrderTestKit.TaskId, Friday);
        kit.Engine.BookAsync(default, default!, default, default, default).ReturnsForAnyArgs(Result.Ok(Applied()));

        var result = await kit.DeviceOrders.CompleteAsync(
            WmsOrderTestKit.TaskId, WmsDirection.Issue, Input(WmsOrderTestKit.ClientId), true, true, WmsOrderTestKit.UserId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await kit.Engine.Received(1).BookAsync(
            WmsBookingKind.IssueForOrder,
            Arg.Any<WmsBookingInput>(),
            Arg.Is<WmsOrderBookingContext>(context => context.OrderId == WmsOrderTestKit.OrderId
                && context.TaskId == WmsOrderTestKit.TaskId
                && context.OrderNumber == 2_612_345
                && context.Direction == WmsDirection.Issue
                && context.AllowOverbooking
                && context.AllowAdditionalItems),
            WmsOrderTestKit.UserId,
            Arg.Any<CancellationToken>());
        order.GetTask(WmsOrderTestKit.TaskId).TaskStatusSync.Should().Be(SyncState.Pending);
    }

    [Fact]
    public async Task Complete_repeated_after_success_returns_the_stored_result_WR_40()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        var input = Input(WmsOrderTestKit.ClientId);
        var earlier = Applied() with { BookingId = input.BookingId, WasRepeated = true };
        kit.Engine.FindAsync(input.BookingId, Arg.Any<CancellationToken>()).Returns(earlier);

        // Nach dem ersten Abschluss ist die Etappe nicht mehr gesperrt.
        var result = await kit.DeviceOrders.CompleteAsync(
            WmsOrderTestKit.TaskId, WmsDirection.Issue, input, false, false, WmsOrderTestKit.UserId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeSameAs(earlier);
        await kit.Engine.DidNotReceiveWithAnyArgs().BookAsync(default, default!, default, default, default);
    }

    [Fact]
    public async Task Complete_refuses_a_booking_of_another_client()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Receipt));
        order.Lock(WmsOrderTestKit.TaskId, WmsOrderTestKit.UserId, WmsDirection.Receipt, DateTimeOffset.UnixEpoch, false);

        var result = await kit.DeviceOrders.CompleteAsync(
            WmsOrderTestKit.TaskId, WmsDirection.Receipt, Input(WmsOrderTestKit.OtherClientId), false, false, WmsOrderTestKit.UserId, CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.LineWrongClient);
    }

    [Fact]
    public async Task Notify_raises_the_task_to_21_and_marks_done()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        order.MarkTaskStatusSync(WmsOrderTestKit.TaskId, SyncState.Pending);
        kit.OrderGateway.RaiseTaskStatusAsync(WmsOrderTestKit.TaskId, 21, Arg.Any<CancellationToken>()).Returns(Result.Ok());

        var result = await kit.DeviceOrders.NotifyTaskStatusAsync(WmsOrderTestKit.TaskId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.GetTask(WmsOrderTestKit.TaskId).TaskStatusSync.Should().Be(SyncState.Done);
    }

    [Fact]
    public async Task Notify_failure_keeps_pending_for_the_sync_WR_61()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        kit.OrderGateway.RaiseTaskStatusAsync(default, default, default).ReturnsForAnyArgs(Task.FromException<Result>(new InvalidOperationException("weg")));

        var result = await kit.DeviceOrders.NotifyTaskStatusAsync(WmsOrderTestKit.TaskId, CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        order.GetTask(WmsOrderTestKit.TaskId).TaskStatusSync.Should().Be(SyncState.Pending);
        order.GetTask(WmsOrderTestKit.TaskId).SyncNote.Should().NotBeEmpty();
    }

    [Fact]
    public async Task List_shows_free_tasks_of_the_users_order_group_until_monday_and_own_locks_F_WK_29()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        kit.Reader.OrderGroups[WmsOrderTestKit.ClientId] = "ZH";
        kit.UserSettings.GetAsync(WmsOrderTestKit.UserId, Arg.Any<CancellationToken>()).Returns(new WmsUserSettingInfo(WmsOrderTestKit.UserId, "ZH"));

        kit.TaskInfoIs(WmsOrderTestKit.TaskId, new DateOnly(2026, 12, 21));
        var monday = await kit.DeviceOrders.ListAsync(WmsDirection.Issue, WmsOrderTestKit.UserId, Friday, CancellationToken.None);
        monday.Should().ContainSingle(row => row.TaskId == WmsOrderTestKit.TaskId && row.Remarks == "Ausstellung, Etappe 1, 3 m3, Vorsicht" && !row.InProgress);

        kit.TaskInfoIs(WmsOrderTestKit.TaskId, new DateOnly(2026, 12, 22));
        var tuesday = await kit.DeviceOrders.ListAsync(WmsDirection.Issue, WmsOrderTestKit.UserId, Friday, CancellationToken.None);
        tuesday.Should().BeEmpty();

        kit.Orders.Orders[0].Lock(WmsOrderTestKit.TaskId, WmsOrderTestKit.UserId, WmsDirection.Issue, DateTimeOffset.UnixEpoch, false);
        var locked = await kit.DeviceOrders.ListAsync(WmsDirection.Issue, WmsOrderTestKit.UserId, Friday, CancellationToken.None);
        locked.Should().ContainSingle(row => row.InProgress && row.LockedByUserId == WmsOrderTestKit.UserId);
    }

    [Fact]
    public async Task List_hides_tasks_not_shown_in_scheduling_and_other_order_groups()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        kit.Reader.OrderGroups[WmsOrderTestKit.ClientId] = "BE";
        kit.UserSettings.GetAsync(WmsOrderTestKit.UserId, Arg.Any<CancellationToken>()).Returns(new WmsUserSettingInfo(WmsOrderTestKit.UserId, "ZH"));
        kit.TaskInfoIs(WmsOrderTestKit.TaskId, Friday);

        (await kit.DeviceOrders.ListAsync(WmsDirection.Issue, WmsOrderTestKit.UserId, Friday, CancellationToken.None)).Should().BeEmpty();

        kit.Reader.OrderGroups[WmsOrderTestKit.ClientId] = "ZH";
        kit.TaskInfoIs(WmsOrderTestKit.TaskId, Friday, showInScheduling: false);
        (await kit.DeviceOrders.ListAsync(WmsDirection.Issue, WmsOrderTestKit.UserId, Friday, CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public async Task List_checks_date_and_scheduling_before_cutting_with_many_old_open_tasks()
    {
        // Eine früh erfasste Etappe für heute, danach 520 neuere offene Etappen ausserhalb des Fensters (Altdaten).
        var kit = new WmsOrderTestKit();
        kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        kit.TaskInfoIs(WmsOrderTestKit.TaskId, Friday);
        for (var index = 0; index < 520; index++)
        {
            var (orderId, taskId) = kit.AddOpenIssueOrder();
            kit.TaskInfoIs(taskId, Friday.AddYears(-3), orderId: orderId, orderNumber: 1_000 + index);
        }

        var hidden = kit.AddOpenIssueOrder();
        kit.TaskInfoIs(hidden.TaskId, Friday, showInScheduling: false, orderId: hidden.OrderId, orderNumber: 9_999);
        kit.Reader.OrderGroups[WmsOrderTestKit.ClientId] = "ZH";
        kit.UserSettings.GetAsync(WmsOrderTestKit.UserId, Arg.Any<CancellationToken>()).Returns(new WmsUserSettingInfo(WmsOrderTestKit.UserId, "ZH"));

        var rows = await kit.DeviceOrders.ListAsync(WmsDirection.Issue, WmsOrderTestKit.UserId, Friday, CancellationToken.None);

        rows.Should().ContainSingle().Which.TaskId.Should().Be(WmsOrderTestKit.TaskId);
        kit.Reader.OpenLimit.Should().Be(WmsOrderLimits.MaxOpenTasks);
        kit.WindowCalls.Should().HaveCount(3, "522 Aufträge in Teilen von 200");
        kit.WindowCalls.Should().OnlyContain(call => call.Orders <= WmsOrderLimits.MaxPortIds && call.ShownOnly
            && call.From == Friday && call.To == new DateOnly(2026, 12, 21));
    }

    [Fact]
    public async Task List_for_IET_has_no_end_but_starts_today_like_the_original()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        kit.TaskInfoIs(WmsOrderTestKit.TaskId, Friday.AddYears(2));
        var overdue = kit.AddOpenIssueOrder();
        kit.TaskInfoIs(overdue.TaskId, Friday.AddDays(-1), orderId: overdue.OrderId, orderNumber: 1_234);
        kit.Reader.OrderGroups[WmsOrderTestKit.ClientId] = "IET";
        kit.UserSettings.GetAsync(WmsOrderTestKit.UserId, Arg.Any<CancellationToken>()).Returns(new WmsUserSettingInfo(WmsOrderTestKit.UserId, "iet"));

        var rows = await kit.DeviceOrders.ListAsync(WmsDirection.Issue, WmsOrderTestKit.UserId, Friday, CancellationToken.None);

        rows.Should().ContainSingle().Which.TaskId.Should().Be(WmsOrderTestKit.TaskId);
        kit.WindowCalls.Should().ContainSingle().Which.Should().Be((2, Friday, DateOnly.MaxValue, true));
        WmsDeviceOrders.WindowFor(Friday, "IET", WmsSettings.Default.UnboundedOrderGroupSet()).Should().Be(new DeviceListWindow(Friday, null));
        WmsDeviceOrders.WindowFor(Friday, "ZH", WmsSettings.Default.UnboundedOrderGroupSet()).Should().Be(new DeviceListWindow(Friday, new DateOnly(2026, 12, 21)));
    }

    [Fact]
    public async Task List_matches_the_order_group_without_case()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        kit.TaskInfoIs(WmsOrderTestKit.TaskId, Friday);
        kit.Reader.OrderGroups[WmsOrderTestKit.ClientId] = "Zh";
        kit.UserSettings.GetAsync(WmsOrderTestKit.UserId, Arg.Any<CancellationToken>()).Returns(new WmsUserSettingInfo(WmsOrderTestKit.UserId, "ZH"));

        var rows = await kit.DeviceOrders.ListAsync(WmsDirection.Issue, WmsOrderTestKit.UserId, Friday, CancellationToken.None);

        rows.Should().ContainSingle();
    }

    [Fact]
    public async Task Receipt_lines_only_with_inbound_tracking()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Receipt));
        kit.TaskInfoIs(WmsOrderTestKit.TaskId, Friday);

        kit.Tracking.HasInboundTrackingAsync(WmsOrderTestKit.TaskId, Arg.Any<CancellationToken>()).Returns(false);
        (await kit.DeviceOrders.GetLinesAsync(WmsOrderTestKit.TaskId, WmsDirection.Receipt, "de", CancellationToken.None))!.Lines.Should().BeEmpty();

        kit.Tracking.HasInboundTrackingAsync(WmsOrderTestKit.TaskId, Arg.Any<CancellationToken>()).Returns(true);
        var lines = await kit.DeviceOrders.GetLinesAsync(WmsOrderTestKit.TaskId, WmsDirection.Receipt, "de", CancellationToken.None);
        lines!.Lines.Should().ContainSingle(line => line.ItemNumber == "A-100" && line.HasSerialNumbers);
        lines.Title.Should().Be("Ausstellung");
    }

    [Fact]
    public async Task Issue_lines_carry_location_hints()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        kit.TaskInfoIs(WmsOrderTestKit.TaskId, Friday);
        var bin = Guid.NewGuid();
        kit.Reader.Stock.Add(new WmsItemStockRow(WmsOrderTestKit.ItemId, bin, 3m));
        kit.LocationCodes.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, Application.Wms.Locations.WmsLocationCodeInfo>
        {
            [bin] = new(bin, StorageLocationKind.Bin, "Fach", "F1", "ZH-1-A-01", "Zürich/1/A/01", null, true, false),
        });

        var lines = await kit.DeviceOrders.GetLinesAsync(WmsOrderTestKit.TaskId, WmsDirection.Issue, "de", CancellationToken.None);

        lines!.Lines.Single().Hints.Should().ContainSingle(hint => hint.LocationCode == "ZH-1-A-01" && hint.Quantity == 3m);
    }

    [Fact]
    public async Task Tracked_line_is_added_as_additional_or_updated()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));

        var existing = await kit.Directory.UpsertTrackedLineAsync(WmsOrderTestKit.TaskId, WmsDirection.Issue, WmsOrderTestKit.ItemId, 1m, CancellationToken.None);
        var added = await kit.Directory.UpsertTrackedLineAsync(WmsOrderTestKit.TaskId, WmsDirection.Issue, WmsOrderTestKit.SecondItemId, 4m, CancellationToken.None);
        var foreign = await kit.Directory.UpsertTrackedLineAsync(WmsOrderTestKit.TaskId, WmsDirection.Issue, WmsOrderTestKit.ForeignItemId, 1m, CancellationToken.None);

        existing.Value.Should().Be(order.Lines[0].Id.Value);
        order.Lines[0].DeliveredQuantity.Should().Be(1m);
        order.Lines.Should().ContainSingle(line => line.Id.Value == added.Value && line.IsAdditional && line.Quantity == 0m && line.DeliveredQuantity == 4m);
        RuleOf(foreign).Should().Be(WmsRuleNames.LineWrongClient);
    }

    [Fact]
    public async Task Find_task_goes_through_order_and_task_number()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        kit.TaskInfoIs(WmsOrderTestKit.TaskId, Friday);
        kit.WarehouseOrders.FindTaskAsync(2_612_345, 1, Arg.Any<CancellationToken>())
            .Returns(new Application.Common.Ports.WarehouseTaskRef(WmsOrderTestKit.TaskId, WmsOrderTestKit.OrderId, 2_612_345, 1, false, WmsOrderTestKit.CustomerId, WmsOrderTestKit.DepartmentId, false));

        var task = await kit.Directory.FindTaskAsync(2_612_345, 1, CancellationToken.None);

        task!.ClientName.Should().Be("Museum Muster");
        task.DossierNumber.Should().Be(2_261_104_005);
    }

    [Fact]
    public async Task Line_types_are_translated()
    {
        var kit = new WmsOrderTestKit();

        var types = await kit.Directory.ListLineTypesAsync("fr", CancellationToken.None);

        types.Should().ContainSingle(type => type.Number == WmsLineTypes.Receipt && type.Name == "Entrée");
        types.Should().ContainSingle(type => type.Number == WmsLineTypes.Issue && type.Name == "Auslagern");
    }

    [Fact]
    public async Task Tasks_without_order_port_are_left_out()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        kit.OrderGateway.IsAvailable.Returns(false);

        (await kit.Directory.GetTaskAsync(WmsOrderTestKit.TaskId, CancellationToken.None)).Should().BeNull();
        await kit.OrderGateway.DidNotReceiveWithAnyArgs().GetTasksAsync(default!, default);
    }

    [Fact]
    public void Unavailable_order_port_name_is_stable()
    {
        UnavailableWmsOrderGateway.PortName.Should().Be("wms_order_gateway");
        new WmsDeviceOrderRow(Guid.Empty, Guid.Empty, 1, 1, string.Empty, Friday, string.Empty, false, null).InProgress.Should().BeFalse();
    }
}
