using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>Ablauf «Lagerauftrag anlegen, ändern, löschen» und Zeilen (WR-50, WR-55 bis WR-58).</summary>
public sealed class WmsOrderServiceTests
{
    private static readonly DateOnly December = new(2026, 12, 15);

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault();

    private static WmsOrderCreation Creation(Guid? requestId = null, Guid? dossierId = null, Guid? checklistId = null, params WmsLineInputDto[] lines) =>
        new(requestId ?? Guid.NewGuid(), WmsOrderTestKit.ClientId, null, dossierId, checklistId, WmsOrderTestKit.Input(December), lines, WmsOrderSource.QuickEntry);

    [Fact]
    public async Task Create_without_dossier_uses_month_dossier_of_month_and_year_and_creates_own_rows()
    {
        var kit = new WmsOrderTestKit();
        kit.DossierGateway.EnsureMonthDossierAsync(Arg.Any<WmsMonthDossierRequest>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(WmsOrderTestKit.DossierId));
        kit.DossierGateway.GetDefaultOrderChecklistAsync(WmsOrderTestKit.BranchId, Arg.Any<CancellationToken>()).Returns(WmsOrderTestKit.ChecklistId);
        kit.DossierGateway.EnsureOrderLinkAsync(default, default, default, default).ReturnsForAnyArgs(Result.Ok(Guid.NewGuid()));
        kit.OrderCreatedIs();

        var result = await kit.Service.CreateAsync(
            Creation(lines: new WmsLineInputDto(WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue, "Saal 1", 12.5m, null)),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.WasCreated.Should().BeTrue();
        result.Value.DossierId.Should().Be(WmsOrderTestKit.DossierId);
        await kit.DossierGateway.Received(1).EnsureMonthDossierAsync(
            Arg.Is<WmsMonthDossierRequest>(request => request.Year == 2026 && request.Month == 12
                && request.CustomerId == WmsOrderTestKit.CustomerId
                && request.Name1 == "Lager Monatsdossier Dezember 2026"
                && request.ResponsibleUserId == WmsOrderTestKit.ResponsibleId),
            Arg.Any<CancellationToken>());
        await kit.OrderGateway.Received(1).CreateOrderAsync(
            Arg.Is<WmsOrderDraft>(draft => draft.DossierId == WmsOrderTestKit.DossierId && draft.Task.DateFrom == December),
            Arg.Any<CancellationToken>());
        await kit.DossierGateway.Received(1).EnsureOrderLinkAsync(WmsOrderTestKit.DossierId, WmsOrderTestKit.OrderId, WmsOrderTestKit.ChecklistId, Arg.Any<CancellationToken>());
        var order = kit.Orders.Orders.Should().ContainSingle().Subject;
        order.Tasks.Should().ContainSingle(task => task.TaskId == WmsOrderTestKit.TaskId);
        order.Lines.Should().ContainSingle(line => line.Quantity == 2m && line.UnitPrice == 12.5m && line.ProcessingState == WmsProcessingState.Open);
    }

    [Fact]
    public async Task Create_with_dossier_skips_month_dossier_and_takes_checklist_of_client()
    {
        var kit = new WmsOrderTestKit(clientChecklistId: WmsOrderTestKit.ChecklistId);
        kit.DossierGateway.EnsureOrderLinkAsync(default, default, default, default).ReturnsForAnyArgs(Result.Ok(Guid.NewGuid()));
        kit.OrderCreatedIs();

        var result = await kit.Service.CreateAsync(Creation(dossierId: WmsOrderTestKit.DossierId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await kit.DossierGateway.DidNotReceiveWithAnyArgs().EnsureMonthDossierAsync(default!, default);
        await kit.DossierGateway.DidNotReceiveWithAnyArgs().GetDefaultOrderChecklistAsync(default, default);
        await kit.DossierGateway.Received(1).EnsureOrderLinkAsync(WmsOrderTestKit.DossierId, WmsOrderTestKit.OrderId, WmsOrderTestKit.ChecklistId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_is_repeatable_over_request_id_F_WK_21()
    {
        var kit = new WmsOrderTestKit();
        var existing = kit.AddOrder();
        kit.TaskInfoIs(WmsOrderTestKit.TaskId, December);

        var result = await kit.Service.CreateAsync(Creation(requestId: existing.RequestId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.WasCreated.Should().BeFalse();
        result.Value.OrderId.Should().Be(WmsOrderTestKit.OrderId);
        result.Value.TaskNumber.Should().Be(1);
        await kit.OrderGateway.DidNotReceiveWithAnyArgs().CreateOrderAsync(default!, default);
        kit.Orders.Orders.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_completes_an_earlier_call_whose_own_rows_failed_F_WK_21()
    {
        var kit = new WmsOrderTestKit();
        kit.DossierGateway.EnsureOrderLinkAsync(default, default, default, default).ReturnsForAnyArgs(Result.Ok(Guid.NewGuid()));
        kit.OrderCreatedIs(wasCreated: false);

        var result = await kit.Service.CreateAsync(Creation(dossierId: WmsOrderTestKit.DossierId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        kit.Orders.Orders.Should().ContainSingle(order => order.OrderId == WmsOrderTestKit.OrderId);
    }

    [Fact]
    public async Task Create_rejects_item_of_another_client_before_any_port_call()
    {
        var kit = new WmsOrderTestKit();

        var result = await kit.Service.CreateAsync(
            Creation(dossierId: WmsOrderTestKit.DossierId, lines: new WmsLineInputDto(WmsOrderTestKit.ForeignItemId, 1m, WmsLineTypes.Issue, string.Empty, 0m, null)),
            CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.LineWrongClient);
        await kit.OrderGateway.DidNotReceiveWithAnyArgs().CreateOrderAsync(default!, default);
        kit.Orders.Orders.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_rejects_unknown_line_type()
    {
        var kit = new WmsOrderTestKit();

        var result = await kit.Service.CreateAsync(
            Creation(dossierId: WmsOrderTestKit.DossierId, lines: new WmsLineInputDto(WmsOrderTestKit.ItemId, 1m, 7, string.Empty, 0m, null)),
            CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.LineTypeUnknown);
    }

    [Fact]
    public async Task Create_without_responsibles_needs_a_chosen_dossier()
    {
        var kit = new WmsOrderTestKit(withResponsibles: false);

        var result = await kit.Service.CreateAsync(Creation(), CancellationToken.None);

        RuleOf(result).Should().Be(WmsOrderRuleNames.ResponsiblesMissing);
        await kit.DossierGateway.DidNotReceiveWithAnyArgs().EnsureMonthDossierAsync(default!, default);
    }

    [Fact]
    public async Task Create_reports_unavailable_order_port()
    {
        var kit = new WmsOrderTestKit();
        kit.OrderGateway.IsAvailable.Returns(false);

        var result = await kit.Service.CreateAsync(Creation(dossierId: WmsOrderTestKit.DossierId), CancellationToken.None);

        RuleOf(result).Should().Be("integration.wms_order_gateway.unavailable");
    }

    [Fact]
    public async Task Update_from_portal_is_refused_once_task_is_shown_in_scheduling()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder();
        kit.TaskInfoIs(WmsOrderTestKit.TaskId, December, showInScheduling: true);

        var result = await kit.Service.UpdateAsync(WmsOrderTestKit.OrderId, WmsOrderTestKit.Input(December), WmsOrderSource.Portal, CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.OrderNotChangeable);
        await kit.OrderGateway.DidNotReceiveWithAnyArgs().UpdateOrderAsync(default, default!, default);
    }

    [Fact]
    public async Task Update_from_mask_goes_through_the_port()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder();
        kit.OrderGateway.UpdateOrderAsync(default, default!, default).ReturnsForAnyArgs(Result.Ok());

        var result = await kit.Service.UpdateAsync(WmsOrderTestKit.OrderId, WmsOrderTestKit.Input(December, "Neu"), WmsOrderSource.Mask, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await kit.OrderGateway.Received(1).UpdateOrderAsync(WmsOrderTestKit.OrderId, Arg.Is<WmsOrderDraft>(draft => draft.Title == "Neu"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Delete_is_refused_with_delivered_quantity_and_does_not_call_the_port()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        order.RecordDelivery(order.Lines[0].Id, 1m);

        var result = await kit.Service.DeleteAsync(WmsOrderTestKit.OrderId, CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.OrderNotDeletable);
        await kit.OrderGateway.DidNotReceiveWithAnyArgs().DeleteOrderAsync(default, default);
    }

    [Fact]
    public async Task Delete_is_refused_while_locked()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        order.Lock(WmsOrderTestKit.TaskId, WmsOrderTestKit.UserId, WmsDirection.Issue, DateTimeOffset.UnixEpoch, false);

        var result = await kit.Service.DeleteAsync(WmsOrderTestKit.OrderId, CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.OrderNotDeletable);
    }

    [Fact]
    public async Task Delete_calls_the_port_first_then_removes_own_rows()
    {
        var kit = new WmsOrderTestKit();
        kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        kit.OrderGateway.DeleteOrderAsync(WmsOrderTestKit.OrderId, Arg.Any<CancellationToken>()).Returns(Result.Fail("Auftrag gesperrt"));

        var failed = await kit.Service.DeleteAsync(WmsOrderTestKit.OrderId, CancellationToken.None);

        failed.IsFailed.Should().BeTrue();
        kit.Orders.Removed.Should().BeEmpty();

        kit.OrderGateway.DeleteOrderAsync(WmsOrderTestKit.OrderId, Arg.Any<CancellationToken>()).Returns(Result.Ok());
        var deleted = await kit.Service.DeleteAsync(WmsOrderTestKit.OrderId, CancellationToken.None);

        deleted.IsSuccess.Should().BeTrue();
        kit.Orders.Removed.Should().ContainSingle();
    }

    [Fact]
    public async Task SaveLines_adds_updates_and_removes_open_lines()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue), (WmsOrderTestKit.SecondItemId, 1m, WmsLineTypes.Issue));
        var first = order.Lines[0].Id.Value;
        var second = order.Lines[1].Id.Value;

        var result = await kit.Service.SaveLinesAsync(
            WmsOrderTestKit.TaskId,
            [
                new WmsLineChangeDto(first, new WmsLineInputDto(WmsOrderTestKit.ItemId, 5m, WmsLineTypes.Issue, "Saal 2", 9m, null), false),
                new WmsLineChangeDto(second, null, true),
                new WmsLineChangeDto(null, new WmsLineInputDto(WmsOrderTestKit.SecondItemId, 3m, WmsLineTypes.Receipt, string.Empty, 0m, 2m), false),
            ],
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.Lines.Should().HaveCount(2);
        order.Lines.Should().ContainSingle(line => line.Id.Value == first && line.Quantity == 5m && line.Room == "Saal 2");
        order.Lines.Should().ContainSingle(line => line.LineTypeNumber == WmsLineTypes.Receipt && line.Duration == 2m);
    }

    [Fact]
    public async Task SaveLines_counts_only_new_lines_against_the_limit()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder();
        for (var index = 0; index < WmsOrderLimits.MaxLinesPerTask; index++)
        {
            order.AddLine(WmsOrderTestKit.TaskId, new WmsLineInput(WmsItemId.From(WmsOrderTestKit.ItemId), 1m, WmsLineTypes.Issue, string.Empty, 0m, null));
        }

        var first = order.Lines[0].Id.Value;
        var last = order.Lines[^1].Id.Value;
        WmsLineInputDto Line(decimal quantity) => new(WmsOrderTestKit.SecondItemId, quantity, WmsLineTypes.Issue, string.Empty, 0m, null);

        var changed = await kit.Service.SaveLinesAsync(WmsOrderTestKit.TaskId, [new WmsLineChangeDto(first, Line(4m), false)], CancellationToken.None);
        var tooMany = await kit.Service.SaveLinesAsync(WmsOrderTestKit.TaskId, [new WmsLineChangeDto(null, Line(1m), false)], CancellationToken.None);
        var swapped = await kit.Service.SaveLinesAsync(
            WmsOrderTestKit.TaskId,
            [new WmsLineChangeDto(last, null, true), new WmsLineChangeDto(null, Line(2m), false)],
            CancellationToken.None);

        changed.IsSuccess.Should().BeTrue("eine geänderte Zeile ist keine neue");
        RuleOf(tooMany).Should().Be(WmsOrderRuleNames.TooManyLines);
        swapped.IsSuccess.Should().BeTrue("eine entfernte Zeile macht Platz");
        order.Lines.Count(line => line.TaskId == WmsOrderTestKit.TaskId).Should().Be(WmsOrderLimits.MaxLinesPerTask);
    }

    [Fact]
    public async Task SaveLines_refuses_to_change_a_delivered_line()
    {
        var kit = new WmsOrderTestKit();
        var order = kit.AddOrder((WmsOrderTestKit.ItemId, 2m, WmsLineTypes.Issue));
        order.RecordDelivery(order.Lines[0].Id, 1m);

        var result = await kit.Service.SaveLinesAsync(WmsOrderTestKit.TaskId, [new WmsLineChangeDto(order.Lines[0].Id.Value, null, true)], CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.LineNotChangeable);
    }
}
