using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Orders;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Tests.Wms.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Xunit;
using static Helios.Modules.Warehouse.Tests.Wms.Devices.Orders.ScannerOrderTestKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Orders;

/// <summary>Auftragsliste, Ansicht, Annehmen, Abbrechen, Zwischenspeichern und Haken (WR-S30, WR-S31, WR-S36 bis WR-S38).</summary>
public sealed class ScannerOrderHandlerTests
{
    private static string? RuleOf(IResultBase result) =>
        result.Errors.Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault();

    private static AcceptScannerOrderHandler Accept(ScannerOrderTestKit kit, ICurrentUser? user = null) =>
        new(kit.Orders.DeviceOrders, kit.Orders.Directory, kit.Drafts, kit.Views, kit.Session, kit.Orders.Clock, user ?? User());

    private static ReleaseScannerOrderHandler Release(ScannerOrderTestKit kit, ICurrentUser? user = null) =>
        new(kit.Orders.DeviceOrders, kit.Drafts, kit.Session, user ?? User());

    private static CommitReceiptBatchHandler Batch(ScannerOrderTestKit kit, ICurrentUser? user = null) =>
        new(kit.Orders.DeviceOrders, kit.Drafts, kit.Views, kit.Orders.Clock, user ?? User());

    [Fact]
    public async Task List_is_sorted_by_date_then_order_number_and_marks_the_own_task_WR_S30_B_S10()
    {
        var orders = Substitute.For<IWmsDeviceOrders>();
        var names = Substitute.For<IWarehouseNames>();
        var clock = Substitute.For<IDateTimeProvider>();
        clock.Today.Returns(new DateOnly(2026, 12, 16));
        names.IsAvailable.Returns(true);
        names.GetUsersAsync(default!, default).ReturnsForAnyArgs(new List<WarehouseUserName> { new(UserId, "Muster Max", "MM", null, 4711) });
        var late = Guid.NewGuid();
        var second = Guid.NewGuid();
        var first = Guid.NewGuid();
        orders.ListAsync(WmsDirection.Issue, UserId, new DateOnly(2026, 12, 16), Arg.Any<CancellationToken>()).Returns(new List<WmsDeviceOrderRow>
        {
            new WmsDeviceOrderRow(late, Guid.NewGuid(), 2_600_001, 1, "Museum Muster", new DateOnly(2026, 12, 17), "Ausstellung", false, null),
            new WmsDeviceOrderRow(second, Guid.NewGuid(), 2_612_345, 2, "Museum Muster", new DateOnly(2026, 12, 16), string.Empty, true, UserId),
            new WmsDeviceOrderRow(first, Guid.NewGuid(), 2_612_345, 1, "Museum Muster", new DateOnly(2026, 12, 16), string.Empty, false, null),
        });
        var handler = new ListScannerOrdersHandler(orders, names, clock, User());

        var result = await handler.Handle(new ListScannerOrders(WmsDirection.Issue), CancellationToken.None);

        result.Value.Select(row => row.TaskId).Should().Equal(first, second, late);
        result.Value[1].Should().Match<ScannerOrderDto>(row => row.OrderNumber == "26-12345-M2" && row.IsMine && row.InProgress && row.LockedByName == "Muster Max");
        result.Value[0].LockedByName.Should().BeNull();
    }

    [Fact]
    public async Task List_needs_the_view_permission()
    {
        var handler = new ListScannerOrdersHandler(Substitute.For<IWmsDeviceOrders>(), Substitute.For<IWarehouseNames>(), Substitute.For<IDateTimeProvider>(), User(UserId, "warehouse.wms.tracking.view"));

        var result = await handler.Handle(new ListScannerOrders(WmsDirection.Issue), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Accept_locks_and_opens_the_list_in_one_command_WR_S31()
    {
        var kit = new ScannerOrderTestKit();
        var order = kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue));

        var result = await Accept(kit).Handle(new AcceptScannerOrder(TaskId, WmsDirection.Issue), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.GetTask(TaskId).LockedByUserId.Should().Be(UserId);
        kit.Drafts.Drafts.Should().ContainSingle().Which.Should().Match<ScanDraft>(draft =>
            draft.Function == ScanFunction.OrderIssue && draft.TaskId == TaskId && draft.OrderId == WmsOrderTestKit.OrderId && draft.UserId == UserId);
        result.Value.Id.Should().Be(kit.Drafts.Drafts[0].Id.Value);
        kit.Session.DidNotReceive().DiscardUnsavedChanges();
    }

    [Fact]
    public async Task Accept_receipt_also_needs_acceptance_B_S08()
    {
        var kit = new ScannerOrderTestKit();
        var order = kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Receipt));

        var result = await Accept(kit).Handle(new AcceptScannerOrder(TaskId, WmsDirection.Receipt), CancellationToken.None);

        result.Value.Function.Should().Be(ScanFunction.OrderReceipt);
        order.GetTask(TaskId).LockedDirection.Should().Be(WmsDirection.Receipt);
    }

    [Fact]
    public async Task Accept_of_the_own_task_reopens_the_existing_list()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue)), WmsDirection.Issue);
        var draft = kit.Draft(WmsDirection.Issue);
        Scanned(draft, "S-1", SerialItemId);
        var updates = kit.Orders.Orders.Updates;

        var result = await Accept(kit).Handle(new AcceptScannerOrder(TaskId, WmsDirection.Issue), CancellationToken.None);

        result.Value.Id.Should().Be(draft.Id.Value);
        kit.Drafts.Drafts.Should().ContainSingle();
        kit.Orders.Orders.Updates.Should().Be(updates, "die eigene Sperre bleibt unverändert");
    }

    [Fact]
    public async Task Accept_of_a_task_of_someone_else_names_the_holder_and_creates_nothing()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue)), WmsDirection.Issue, OtherUserId);

        var result = await Accept(kit).Handle(new AcceptScannerOrder(TaskId, WmsDirection.Issue), CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.TaskLocked);
        result.Errors[0].Message.Should().Be("Dieser Auftrag ist in Bearbeitung von Beispiel Bea.");
        kit.Drafts.Drafts.Should().BeEmpty();
    }

    [Fact]
    public async Task Accept_of_a_completed_direction_says_closed()
    {
        var kit = new ScannerOrderTestKit();
        var order = kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue));
        order.CompleteDirection(TaskId, WmsDirection.Issue);

        var result = await Accept(kit).Handle(new AcceptScannerOrder(TaskId, WmsDirection.Issue), CancellationToken.None);

        result.Errors[0].Message.Should().Be("Dieser Auftrag ist abgeschlossen.");
        kit.Session.Received(1).DiscardUnsavedChanges();
        kit.Drafts.Drafts.Should().BeEmpty();
    }

    [Fact]
    public async Task Accept_while_working_on_the_other_direction_is_refused()
    {
        var kit = new ScannerOrderTestKit();
        var order = kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue), (SerialItemId, 2m, WmsLineTypes.Receipt));
        Lock(order, WmsDirection.Issue);

        var result = await Accept(kit).Handle(new AcceptScannerOrder(TaskId, WmsDirection.Receipt), CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.TaskLocked);
        result.Errors[0].Message.Should().Contain("Auslagern");
        order.GetTask(TaskId).LockedDirection.Should().Be(WmsDirection.Issue);
    }

    [Fact]
    public async Task Accept_replaces_a_stale_list_of_a_former_holder()
    {
        var kit = new ScannerOrderTestKit();
        kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue));
        var stale = kit.Draft(WmsDirection.Issue, OtherUserId);

        var result = await Accept(kit).Handle(new AcceptScannerOrder(TaskId, WmsDirection.Issue), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        kit.Drafts.Removed.Should().ContainSingle().Which.Should().BeSameAs(stale);
        kit.Drafts.Drafts.Should().ContainSingle().Which.UserId.Should().Be(UserId);
    }

    [Fact]
    public async Task Accept_needs_the_edit_permission()
    {
        var kit = new ScannerOrderTestKit();
        kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue));

        var result = await Accept(kit, User(UserId, WmsScannerPermissions.View)).Handle(new AcceptScannerOrder(TaskId, WmsDirection.Issue), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Release_discards_the_list_through_the_hook_and_frees_the_task_WR_S38()
    {
        var kit = new ScannerOrderTestKit();
        var order = kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue));
        Lock(order, WmsDirection.Issue);
        var draft = kit.Draft(WmsDirection.Issue);

        var result = await Release(kit).Handle(new ReleaseScannerOrder(TaskId, WmsDirection.Issue), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.GetTask(TaskId).LockedByUserId.Should().BeNull();
        order.Lines.Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Open);
        kit.Drafts.Removed.Should().ContainSingle().Which.Should().BeSameAs(draft);
    }

    [Fact]
    public async Task Release_by_someone_else_names_the_holder_instead_of_failing_VF_S12()
    {
        var kit = new ScannerOrderTestKit();
        var order = kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue));
        Lock(order, WmsDirection.Issue, OtherUserId);
        kit.Draft(WmsDirection.Issue, OtherUserId);

        var result = await Release(kit).Handle(new ReleaseScannerOrder(TaskId, WmsDirection.Issue), CancellationToken.None);

        result.Errors[0].Message.Should().Be("Dieser Auftrag ist in Bearbeitung von Beispiel Bea.");
        order.GetTask(TaskId).LockedByUserId.Should().Be(OtherUserId);
        kit.Drafts.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Release_without_lock_still_discards_the_own_list()
    {
        var kit = new ScannerOrderTestKit();
        kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue));
        var draft = kit.Draft(WmsDirection.Issue);

        var result = await Release(kit).Handle(new ReleaseScannerOrder(TaskId, WmsDirection.Issue), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        kit.Drafts.Removed.Should().ContainSingle().Which.Should().BeSameAs(draft);
    }

    [Fact]
    public async Task Batch_gives_the_open_lines_the_scanned_target_WR_S37()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Receipt)), WmsDirection.Receipt);
        var draft = kit.Draft(WmsDirection.Receipt);
        Scanned(draft, "S-1", SerialItemId);
        Scanned(draft, "S-2", SerialItemId);
        draft.SetTarget(BinId, "L1-1-A-01");

        var result = await Batch(kit).Handle(new CommitReceiptBatch(draft.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        draft.Lines.Should().OnlyContain(line => line.IsCommitted && line.TargetLocationId == BinId && line.BatchNumber == 1);
        result.Value.UncommittedCount.Should().Be(0);
    }

    [Fact]
    public async Task Batch_without_target_or_open_lines_is_refused()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Receipt)), WmsDirection.Receipt);
        var draft = kit.Draft(WmsDirection.Receipt);
        Scanned(draft, "S-1", SerialItemId);

        var withoutTarget = await Batch(kit).Handle(new CommitReceiptBatch(draft.Id.Value), CancellationToken.None);
        draft.SetTarget(BinId, "L1-1-A-01");
        draft.CommitBatch();
        var withoutOpen = await Batch(kit).Handle(new CommitReceiptBatch(draft.Id.Value), CancellationToken.None);

        RuleOf(withoutTarget).Should().Be(ScanRuleNames.TargetRequired);
        RuleOf(withoutOpen).Should().Be(ScanRuleNames.NoOpenLines);
    }

    [Fact]
    public async Task Batch_only_on_the_own_receipt_list_with_the_own_lock_WR_S36()
    {
        var kit = new ScannerOrderTestKit();
        var order = kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Receipt), (SerialItemId, 2m, WmsLineTypes.Issue));
        var foreignList = kit.Draft(WmsDirection.Receipt, OtherUserId);
        var issueList = ScanDraft.OpenForTask(ScanDraftId.New(), UserId, ScanFunction.OrderIssue, WmsOrderTestKit.OrderId, TaskId);
        kit.Drafts.Add(issueList);

        var notMine = await Batch(kit).Handle(new CommitReceiptBatch(foreignList.Id.Value), CancellationToken.None);
        var wrongFunction = await Batch(kit).Handle(new CommitReceiptBatch(issueList.Id.Value), CancellationToken.None);
        kit.Drafts.Remove(foreignList);
        var ownList = kit.Draft(WmsDirection.Receipt);
        Lock(order, WmsDirection.Receipt, OtherUserId);
        var lockedByOther = await Batch(kit).Handle(new CommitReceiptBatch(ownList.Id.Value), CancellationToken.None);

        notMine.Errors[0].Should().BeOfType<NotFoundError>();
        RuleOf(wrongFunction).Should().Be(ScanRuleNames.FunctionInvalid);
        RuleOf(lockedByOther).Should().Be(WmsRuleNames.TaskLocked);
    }

    [Fact]
    public async Task Lines_without_acceptance_show_the_positions_read_only()
    {
        var kit = new ScannerOrderTestKit();
        kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue));
        var handler = new GetScannerOrderLinesHandler(kit.Orders.Directory, kit.Drafts, kit.Views, User());

        var result = await handler.Handle(new GetScannerOrderLines(TaskId, WmsDirection.Issue), CancellationToken.None);

        result.Value.IsMine.Should().BeFalse();
        result.Value.TaskId.Should().Be(TaskId);
        await kit.Views.Received(1).BuildAsync(
            Arg.Is<ScanDraft>(draft => draft.TaskId == TaskId && draft.Function == ScanFunction.OrderIssue && draft.Lines.Count == 0),
            Arg.Is<DateTimeOffset?>(changedAt => changedAt == null),
            Arg.Any<CancellationToken>());
        kit.Drafts.Drafts.Should().BeEmpty("die Ansicht legt keine Liste an");
    }

    [Fact]
    public async Task Lines_of_a_task_in_progress_show_the_list_of_the_holder()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue)), WmsDirection.Issue);
        var draft = kit.Draft(WmsDirection.Issue);
        Scanned(draft, "S-1", SerialItemId);
        var handler = new GetScannerOrderLinesHandler(kit.Orders.Directory, kit.Drafts, kit.Views, User());

        var result = await handler.Handle(new GetScannerOrderLines(TaskId, WmsDirection.Issue), CancellationToken.None);

        result.Value.IsMine.Should().BeTrue();
        result.Value.Items.Should().ContainSingle().Which.Scanned.Should().Be(1m);
        await kit.Views.Received(1).BuildAsync(Arg.Is<ScanDraft>(shown => ReferenceEquals(shown, draft)), Arg.Is<DateTimeOffset?>(changedAt => changedAt == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Hook_discards_only_the_list_of_the_task_and_direction()
    {
        var kit = new ScannerOrderTestKit();
        var issue = kit.Draft(WmsDirection.Issue);
        var receipt = kit.Draft(WmsDirection.Receipt);

        await kit.Hook.OnReleasedAsync(TaskId, (int)WmsDirection.Receipt, CancellationToken.None);
        await kit.Hook.OnReleasedAsync(TaskId, 9, CancellationToken.None);
        await kit.Hook.OnReleasedAsync(Guid.NewGuid(), (int)WmsDirection.Issue, CancellationToken.None);

        kit.Drafts.Removed.Should().ContainSingle().Which.Should().BeSameAs(receipt);
        kit.Drafts.Drafts.Should().ContainSingle().Which.Should().BeSameAs(issue);
    }

    [Fact]
    public void Registration_replaces_the_placeholder_hook_in_any_order_and_adds_both_policies()
    {
        var before = new ServiceCollection();
        before.AddScoped<IWmsTaskReleaseHook, NoWmsTaskReleaseHook>();
        before.AddWmsScannerOrders().AddWmsScannerOrders();
        var after = new ServiceCollection();
        after.AddWmsScannerOrders();
        after.TryAddScoped<IWmsTaskReleaseHook, NoWmsTaskReleaseHook>();

        foreach (var services in new[] { before, after })
        {
            services.Where(descriptor => descriptor.ServiceType == typeof(IWmsTaskReleaseHook))
                .Should().ContainSingle().Which.ImplementationType.Should().Be(typeof(ScanDraftReleaseHook));
            services.Where(descriptor => descriptor.ServiceType == typeof(IScanFunctionPolicy))
                .Select(descriptor => descriptor.ImplementationType)
                .Should().Equal(typeof(OrderIssuePolicy), typeof(OrderReceiptPolicy));
        }
    }
}

