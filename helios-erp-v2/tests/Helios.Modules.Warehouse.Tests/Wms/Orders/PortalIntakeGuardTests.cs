using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Application.Wms.Portal.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>
/// Nachbesserung WAP (Nachprüfung W6-Nachzug): alle Prüfungen vor dem Port des Auftrags (abgeschlossene oder bearbeitete
/// Etappe, Anhänge), 409 nur für Sperren, Anhänge ohne Doppel und mit Grenze, Bezeichnung der Etappe bleibt, Portaldaten
/// folgen den Masken, Anhänge des Portals nie ins Archiv, Suche mit Status-Filter über schmale Zeilen.
/// </summary>
public sealed class PortalIntakeGuardTests
{
    private static readonly WmsPortalOrderFilter NoFilter = new(null, null, null, null, null, null, null, null, null, null, null, null);

    private static readonly byte[] Plan = [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31];

    private static readonly byte[] Photo = [0xFF, 0xD8, 0xFF, 0xE0, 0x01];

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault();

    private static BusinessRuleError Rule(string name, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, name);
        return error;
    }

    private static async Task<(PortalIntakeTestKit Kit, WmsOrderRef Created)> CreatedAsync(
        int status = 15,
        IReadOnlyList<WmsPortalOrderDocument>? documents = null,
        bool storeLikeTheStore = false)
    {
        var kit = new PortalIntakeTestKit();
        if (storeLikeTheStore)
        {
            kit.StoreDocumentsLikeTheStore();
        }

        var created = await kit.Intake.CreateAsync(
            WmsOrderTestKit.ClientId, PortalIntakeTestKit.Input(status, documents: documents ?? []), PortalIntakeTestKit.Origin(), CancellationToken.None);
        created.IsSuccess.Should().BeTrue();
        return (kit, created.Value);
    }

    private static Task<Result<WmsOrderRef>> UpdateAsync(PortalIntakeTestKit kit, WmsOrderRef created, WmsPortalOrderInput input) =>
        kit.Intake.UpdateAsync(WmsOrderTestKit.ClientId, created.OrderId, (uint)kit.Base.Orders.Orders.Single().Revision, input, PortalIntakeTestKit.Origin(), CancellationToken.None);

    [Fact]
    public async Task Update_of_a_closed_warehouse_task_is_not_changeable_before_the_order_port()
    {
        var (kit, created) = await CreatedAsync();
        kit.Base.Orders.Orders.Single().CloseTask(WmsOrderTestKit.TaskId, DateTimeOffset.UnixEpoch);

        var headerOnly = await UpdateAsync(kit, created, PortalIntakeTestKit.Input(status: 99, documents: []));
        var withLines = await UpdateAsync(
            kit, created, PortalIntakeTestKit.Input(lines: [new WmsPortalOrderLine(WmsOrderTestKit.ItemId, null, 9m, 0m, WmsLineTypes.Issue, "Saal 9")], documents: []));

        RuleOf(headerOnly).Should().Be(WmsRuleNames.OrderNotChangeable);
        RuleOf(withLines).Should().Be(WmsRuleNames.OrderNotChangeable);
        PortalOrderErrors.FromIntake(withLines).Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        await kit.Base.OrderGateway.DidNotReceiveWithAnyArgs().UpdateOrderAsync(default, default!, default);
    }

    [Fact]
    public async Task Changed_lines_while_a_line_is_delivered_are_409_without_the_order_port_unchanged_lines_pass()
    {
        var (kit, created) = await CreatedAsync();
        var order = kit.Base.Orders.Orders.Single();
        order.RecordDelivery(order.Lines.Single().Id, 1m);

        var changed = await UpdateAsync(
            kit, created, PortalIntakeTestKit.Input(lines: [new WmsPortalOrderLine(WmsOrderTestKit.ItemId, null, 5m, 0m, WmsLineTypes.Issue, "Saal 2")], documents: []));

        RuleOf(changed).Should().Be(WmsRuleNames.OrderNotChangeable);
        PortalOrderErrors.FromIntake(changed).Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        await kit.Base.OrderGateway.DidNotReceiveWithAnyArgs().UpdateOrderAsync(default, default!, default);

        var same = await UpdateAsync(kit, created, PortalIntakeTestKit.Input(title: "Leihgabe Kunsthaus, neu", documents: []));

        same.IsSuccess.Should().BeTrue();
        await kit.Base.OrderGateway.Received(1).UpdateOrderAsync(WmsOrderTestKit.OrderId, Arg.Any<WmsOrderDraft>(), Arg.Any<CancellationToken>());
        order.Lines.Should().ContainSingle(line => line.DeliveredQuantity == 1m);
    }

    [Theory]
    [InlineData("order.order.dossier_locked", true)]
    [InlineData("order.order.customer_blocked", true)]
    [InlineData("order.task.not_editable", true)]
    [InlineData("order.order.not_deletable", true)]
    [InlineData("order.position.invoiced", true)]
    [InlineData(WmsRuleNames.TaskClosed, true)]
    [InlineData("order.wms.date_after_closing", false)]
    [InlineData("order.order.title_required", false)]
    [InlineData("integration.wms_order_gateway.unavailable", false)]
    public void Only_lock_rules_become_409(string rule, bool isLock)
    {
        var refused = WmsPortalOrderIntake.Refused(Result.Fail(Rule(rule, "Grund")), WmsRuleNames.OrderNotChangeable);

        RuleOf(refused).Should().Be(isLock ? WmsRuleNames.OrderNotChangeable : rule);
        refused.Errors.Single().Message.Should().Be("Grund");
    }

    [Fact]
    public async Task Input_error_of_the_order_stays_a_rule_error_not_409()
    {
        var (kit, created) = await CreatedAsync();
        kit.Base.OrderGateway.UpdateOrderAsync(default, default!, default).ReturnsForAnyArgs(Result.Fail(
            Rule("order.wms.date_after_closing", "Das Datum der Etappe liegt nach dem Abschlussdatum des Dossiers (31.12.2026).")));

        var result = await UpdateAsync(kit, created, PortalIntakeTestKit.Input(documents: []));

        RuleOf(result).Should().Be("order.wms.date_after_closing");
        PortalOrderErrors.FromIntake(result).Errors.Should().ContainSingle().Which.Should().NotBeOfType<ConflictError>();
        WmsPortalOrderIntake.Refused(Result.Fail(new BusinessRuleError("ohne Regel")), WmsRuleNames.OrderNotDeletable)
            .Errors.Single().Metadata.Should().NotContainKey(BusinessRuleError.RuleMetadataKey);
    }

    [Fact]
    public async Task Attachments_sent_again_are_not_stored_twice()
    {
        var first = new WmsPortalOrderDocument("Plan", "plan.pdf", "application/pdf", Plan);
        var (kit, created) = await CreatedAsync(documents: [first, first with { Title = "Plan doppelt" }], storeLikeTheStore: true);

        await kit.Documents.Received(1).StoreAsync(
            WmsOrderTestKit.OrderId, WmsOrderTestKit.TaskId, WmsTaskDocumentKind.PortalAttachment, "plan.pdf", "application/pdf", Arg.Any<byte[]>(), Arg.Any<CancellationToken>());

        var updated = await UpdateAsync(kit, created, PortalIntakeTestKit.Input(documents:
        [
            first with { FileName = "PLAN.pdf" },
            new WmsPortalOrderDocument("Foto", "foto.jpg", "image/jpeg", Photo),
            new WmsPortalOrderDocument("Plan neu", "plan.pdf", "application/pdf", [.. Plan, 0x0A]),
        ]));

        updated.IsSuccess.Should().BeTrue();
        kit.Base.Orders.Documents.Select(document => document.FileName).Should().BeEquivalentTo(["plan.pdf", "foto.jpg", "plan.pdf"]);
        await kit.Documents.ReceivedWithAnyArgs(3).StoreAsync(default, default, default, default!, default!, default!, default);
    }

    [Fact]
    public async Task More_attachments_than_the_limit_are_refused_before_the_order_port()
    {
        var (kit, created) = await CreatedAsync(storeLikeTheStore: true);
        for (var index = 0; index < WmsPortalOrderLimits.MaxDocumentsPerOrder - 1; index++)
        {
            kit.AttachmentExists($"scan-{index}.pdf", [.. Plan, (byte)index, (byte)(index >> 8)]);
        }

        var tooMany = await UpdateAsync(kit, created, PortalIntakeTestKit.Input(documents:
        [
            new WmsPortalOrderDocument("A", "a.pdf", "application/pdf", [.. Plan, 0xA1]),
            new WmsPortalOrderDocument("B", "b.pdf", "application/pdf", [.. Plan, 0xB2]),
        ]));
        var lastOne = await UpdateAsync(kit, created, PortalIntakeTestKit.Input(documents:
        [
            new WmsPortalOrderDocument("A", "a.pdf", "application/pdf", [.. Plan, 0xA1]),
            new WmsPortalOrderDocument("Altes", "scan-0.pdf", "application/pdf", [.. Plan, 0x00, 0x00]),
        ]));

        RuleOf(tooMany).Should().Be(WmsPortalOrderRuleNames.TooManyDocuments);
        await kit.Base.OrderGateway.Received(1).UpdateOrderAsync(Arg.Any<Guid>(), Arg.Any<WmsOrderDraft>(), Arg.Any<CancellationToken>());
        lastOne.IsSuccess.Should().BeTrue("der erneut gesandte Anhang zählt nicht doppelt");
        kit.Base.Orders.Documents.Should().HaveCount(WmsPortalOrderLimits.MaxDocumentsPerOrder);
    }

    [Theory]
    [InlineData("", 3)]
    [InlineData("leer.pdf", 0)]
    public async Task Attachment_without_name_or_content_is_refused_before_the_order_is_created(string fileName, int length)
    {
        var kit = new PortalIntakeTestKit();
        var input = PortalIntakeTestKit.Input(documents: [new WmsPortalOrderDocument("X", fileName, "application/pdf", new byte[length])]);

        var result = await kit.Intake.CreateAsync(WmsOrderTestKit.ClientId, input, PortalIntakeTestKit.Origin(), CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.ValueInvalid);
        await kit.Base.OrderGateway.DidNotReceiveWithAnyArgs().CreateOrderAsync(default!, default);
        kit.Base.Orders.Orders.Should().BeEmpty();
    }

    [Fact]
    public async Task Portal_update_keeps_the_task_name_and_clears_only_the_reservation_name()
    {
        var (kit, created) = await CreatedAsync();
        kit.Base.TaskInfos[WmsOrderTestKit.TaskId] = kit.Base.TaskInfos[WmsOrderTestKit.TaskId] with { TaskName = "Aufbau Saal 3" };

        var kept = await UpdateAsync(kit, created, PortalIntakeTestKit.Input(status: 99, documents: []));

        kept.IsSuccess.Should().BeTrue();
        await kit.Base.OrderGateway.Received(1).UpdateOrderAsync(
            WmsOrderTestKit.OrderId, Arg.Is<WmsOrderDraft>(draft => draft.Task.Name == "Aufbau Saal 3"), Arg.Any<CancellationToken>());

        var (reservation, reserved) = await CreatedAsync(status: 14);
        reservation.Base.TaskInfos[WmsOrderTestKit.TaskId] = reservation.Base.TaskInfos[WmsOrderTestKit.TaskId] with { TaskName = "Reservation" };

        var confirmed = await UpdateAsync(reservation, reserved, PortalIntakeTestKit.Input(status: 15, documents: []));

        confirmed.IsSuccess.Should().BeTrue();
        await reservation.Base.OrderGateway.Received(1).UpdateOrderAsync(
            WmsOrderTestKit.OrderId, Arg.Is<WmsOrderDraft>(draft => draft.Task.Name == string.Empty), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(14, null, "Reservation")]
    [InlineData(14, "Aufbau", "Reservation")]
    [InlineData(15, null, "")]
    [InlineData(15, " reservation ", "")]
    [InlineData(15, "Aufbau Saal 3", "Aufbau Saal 3")]
    public void Task_name_follows_the_status(int status, string? current, string expected) =>
        WmsPortalOrderMapping.TaskName(status, current).Should().Be(expected);

    [Fact]
    public async Task Mask_update_follows_up_the_portal_data_and_keeps_contact_cost_center_remarks_and_status()
    {
        var (kit, created) = await CreatedAsync(status: 14);

        var updated = await kit.Service.UpdateAsync(
            created.OrderId, WmsOrderTestKit.Input(new DateOnly(2027, 1, 12), "Leihgabe, verschoben"), WmsOrderSource.QuickEntry, CancellationToken.None);

        updated.IsSuccess.Should().BeTrue();
        var data = kit.PortalData.Rows.Should().ContainSingle().Subject;
        data.Title.Should().Be("Leihgabe, verschoben");
        data.ExecutionDate.Should().Be(new DateOnly(2027, 1, 12));
        data.ContactPerson.Should().Be("Muster Max");
        data.CostCenter.Should().Be("KST 4711");
        data.Remarks.Should().Be("Bitte klingeln\nHintereingang");
        data.RequestedStatus.Should().Be(WmsPortalOrderStatuses.Reservation);
    }

    [Fact]
    public async Task Portal_attachments_stay_in_the_local_store_even_with_an_archive()
    {
        var kit = new PortalIntakeTestKit();
        var archive = Substitute.For<IWmsDocumentArchive>();
        archive.IsAvailable.Returns(true);
        archive.StoreTaskDocumentAsync(default, default, default!, default!, default!, default).ReturnsForAnyArgs(Result.Ok(Guid.NewGuid()));
        var files = Substitute.For<IWmsFileStore>();
        files.PutAsync(default!, default!, default).ReturnsForAnyArgs(WmsFileId.New());
        var store = new WmsTaskDocumentStore(archive, files, kit.Base.Orders, Substitute.For<IWmsOrderReader>());

        var portal = await store.StoreAsync(
            WmsOrderTestKit.OrderId, WmsOrderTestKit.TaskId, WmsTaskDocumentKind.PortalAttachment, "plan.pdf", "application/pdf", Plan, CancellationToken.None);
        var note = await store.StoreAsync(
            WmsOrderTestKit.OrderId, WmsOrderTestKit.TaskId, WmsTaskDocumentKind.DeliveryNote, "lieferschein.pdf", "application/pdf", Plan, CancellationToken.None);

        portal.IsSuccess.Should().BeTrue();
        note.IsSuccess.Should().BeTrue();
        kit.Base.Orders.Documents.Should().ContainSingle(document => document.Id == portal.Value && document.Kind == WmsTaskDocumentKind.PortalAttachment);
        await files.Received(1).PutAsync(Plan, "application/pdf", Arg.Any<CancellationToken>());
        await archive.Received(1).StoreTaskDocumentAsync(
            WmsOrderTestKit.OrderId, WmsOrderTestKit.TaskId, "lieferschein.pdf", "application/pdf", Plan, Arg.Any<CancellationToken>());
        await archive.DidNotReceive().StoreTaskDocumentAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Is("plan.pdf"), Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Status_filter_checks_narrow_rows_and_reads_only_the_page_in_full()
    {
        var kit = new PortalIntakeTestKit();
        var shown = new List<Guid>();
        for (var index = 0; index < 5; index++)
        {
            var orderId = Guid.NewGuid();
            var taskId = Guid.NewGuid();
            var client = WmsClientId.From(WmsOrderTestKit.ClientId);
            var order = WmsOrder.Create(WmsOrderId.New(), orderId, client, null, WmsOrderSource.Portal, Guid.NewGuid(), PortalIntakeTestKit.AccountId);
            order.AddTask(taskId);
            kit.Base.Orders.Orders.Add(order);
            kit.PortalData.Add(WmsOrderPortalData.Create(Guid.NewGuid(), orderId, taskId, client, 2_600_001 + index, 1, WmsPortalOrderMapping.Header(
                PortalIntakeTestKit.Input(title: $"Auftrag {index}"), WmsPortalOrderStatuses.Entered)));
            var inScheduling = index % 2 == 0;
            kit.TaskIs(15, inScheduling, taskId: taskId, orderId: orderId, orderNumber: 2_600_001 + index, title: $"Auftrag {index}");
            if (inScheduling)
            {
                shown.Add(orderId);
            }
        }

        var second = await kit.Directory.SearchAsync(
            WmsOrderTestKit.ClientId, NoFilter with { PortalStatus = 21 }, 2, 2, WmsPortalOrderSort.OrderNumber, false, CancellationToken.None);

        second.TotalCount.Should().Be(3);
        second.Items.Should().ContainSingle().Which.OrderId.Should().Be(shown[2]);
        kit.PortalData.FindManyCalls.Should().ContainSingle().Which.Should().Equal(shown[2]);
    }
}
