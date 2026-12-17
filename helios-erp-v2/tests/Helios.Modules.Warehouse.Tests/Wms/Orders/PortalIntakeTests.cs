using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Application.Wms.Portal.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>
/// Port <see cref="IWmsPortalOrderIntake"/> (Teil 4 B-4, Paket WAP): Anlegen über den Ablauf WR-56 mit Vorgangsschlüssel,
/// Ändern nach WR-57 (Status 99 behält), Löschen nach WR-58, 409 über die Regeln des Kerns; Lagerkunde nur aus dem Aufruf.
/// </summary>
public sealed class PortalIntakeTests
{
    private static string? RuleOf(IResultBase result) =>
        result.Errors.Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault();

    private static async Task<(PortalIntakeTestKit Kit, WmsOrderRef Created, WmsOrderOrigin Origin)> CreatedAsync(int status = 15)
    {
        var kit = new PortalIntakeTestKit();
        var origin = PortalIntakeTestKit.Origin();
        var created = await kit.Intake.CreateAsync(WmsOrderTestKit.ClientId, PortalIntakeTestKit.Input(status), origin, CancellationToken.None);
        created.IsSuccess.Should().BeTrue();
        return (kit, created.Value, origin);
    }

    [Fact]
    public async Task Create_maps_the_portal_order_onto_order_month_dossier_lines_attachments_and_portal_data()
    {
        var kit = new PortalIntakeTestKit();
        var origin = PortalIntakeTestKit.Origin();

        var result = await kit.Intake.CreateAsync(WmsOrderTestKit.ClientId, PortalIntakeTestKit.Input(), origin, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var order = kit.Base.Orders.Orders.Should().ContainSingle().Subject;
        result.Value.Should().BeEquivalentTo(new WmsOrderRef(
            WmsOrderTestKit.OrderId, WmsOrderTestKit.TaskId, (uint)order.Revision, "2612345", 1, 2_261_104_005, WmsOrderTestKit.DossierId,
            WmsOrderTestKit.ResponsibleId, "Leihgabe Kunsthaus", "max@example.test", new DateOnly(2026, 12, 21), 15));
        order.Source.Should().Be(WmsOrderSource.Portal);
        order.RequestId.Should().Be(origin.OperationId);
        order.PortalAccountId.Should().Be(PortalIntakeTestKit.AccountId);
        order.ClientId.Value.Should().Be(WmsOrderTestKit.ClientId);
        var line = order.Lines.Should().ContainSingle().Subject;
        line.UnitPrice.Should().Be(12.5m, "der Preis kommt vom Server (WR-P37)");
        line.Duration.Should().Be(1.5m);
        line.Room.Should().Be("Saal 1");

        await kit.Base.OrderGateway.Received(1).CreateOrderAsync(
            Arg.Is<WmsOrderDraft>(draft => draft.RequestId == origin.OperationId
                && draft.DossierId == WmsOrderTestKit.DossierId
                && draft.Title == "Leihgabe Kunsthaus"
                && draft.OrderDate == PortalIntakeTestKit.Today
                && draft.CustomerReference == "PO-77"
                && draft.Notes == "Bitte klingeln\nHintereingang"
                && draft.Task.Name == string.Empty
                && draft.Task.DateFrom == new DateOnly(2026, 12, 21)
                && draft.Task.CustomerTimeFrom == new TimeOnly(7, 30)
                && draft.Task.Instructions == "Zeile 1\nZeile 2"
                && draft.Task.Volume == "Leihgabe Kunsthaus\nBitte klingeln\nHintereingang"
                && !draft.Task.ShowInScheduling
                && draft.ServicePositions.Count == 0
                && draft.Addresses.Count == 2
                && draft.Addresses[0].Kind == 1 && draft.Addresses[0].Company == "12" && draft.Addresses[0].Street == "Hauptstrasse 1"
                && draft.Addresses[0].Floor == "3. OG" && draft.Addresses[0].Distance == "B7" && draft.Addresses[0].Phone1 == "044 111 11 11"
                && draft.Addresses[1].Kind == 2 && draft.Addresses[1].Company == string.Empty && draft.Addresses[1].Mobile == "079 222 22 22"),
            Arg.Any<CancellationToken>());
        await kit.Documents.Received(1).StoreAsync(
            WmsOrderTestKit.OrderId, WmsOrderTestKit.TaskId, WmsTaskDocumentKind.PortalAttachment, "plan.pdf", "application/pdf",
            Arg.Any<byte[]>(), Arg.Any<CancellationToken>());

        var data = kit.PortalData.Rows.Should().ContainSingle().Subject;
        data.OrderId.Should().Be(WmsOrderTestKit.OrderId);
        data.ClientId.Value.Should().Be(WmsOrderTestKit.ClientId);
        data.OrderNumber.Should().Be(2_612_345);
        data.CostCenter.Should().Be("KST 4711");
        data.ContactPerson.Should().Be("Muster Max");
        data.ContactPhone.Should().Be("044 000 00 00");
        data.ContactMobile.Should().Be("079 000 00 00");
        data.ContactEmail.Should().Be("max@example.test");
        data.Remarks.Should().Be("Bitte klingeln\nHintereingang", "Zeilenumbrüche bleiben (WR-P47)");
        data.RequestedStatus.Should().Be(15);
        data.Names1.Should().Be("Museum Muster");
        data.Names2.Should().Be("Kunsthaus Beispiel");
        data.Addresses().Should().HaveCount(2).And.Contain(address => address.BuildingNumber == 12 && address.AddressLine3 == "3. OG");
    }

    [Fact]
    public async Task Reservation_keeps_status_14_for_the_portal_and_names_the_task_for_the_disposition()
    {
        var (kit, created, _) = await CreatedAsync(status: 14);

        created.TaskStatus.Should().Be(14);
        kit.PortalData.Rows.Should().ContainSingle(row => row.RequestedStatus == 14);
        await kit.Base.OrderGateway.Received(1).CreateOrderAsync(
            Arg.Is<WmsOrderDraft>(draft => draft.Task.Name == WmsPortalOrderLimits.ReservationTaskName),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(99)]
    [InlineData(21)]
    [InlineData(0)]
    public async Task Create_accepts_only_status_14_or_15(int status)
    {
        var kit = new PortalIntakeTestKit();

        var result = await kit.Intake.CreateAsync(WmsOrderTestKit.ClientId, PortalIntakeTestKit.Input(status), PortalIntakeTestKit.Origin(), CancellationToken.None);

        RuleOf(result).Should().Be(WmsPortalOrderRuleNames.StatusInvalid);
        await kit.Base.OrderGateway.DidNotReceiveWithAnyArgs().CreateOrderAsync(default!, default);
        kit.PortalData.Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task Repeating_the_operation_returns_the_same_order_and_creates_nothing_twice()
    {
        var (kit, created, origin) = await CreatedAsync();

        var repeated = await kit.Intake.CreateAsync(WmsOrderTestKit.ClientId, PortalIntakeTestKit.Input(), origin, CancellationToken.None);

        repeated.IsSuccess.Should().BeTrue();
        repeated.Value.Should().BeEquivalentTo(created);
        await kit.Base.OrderGateway.Received(1).CreateOrderAsync(Arg.Any<WmsOrderDraft>(), Arg.Any<CancellationToken>());
        await kit.Documents.ReceivedWithAnyArgs(1).StoreAsync(default, default, default, default!, default!, default!, default);
        kit.Base.Orders.Orders.Should().ContainSingle();
        kit.PortalData.Rows.Should().ContainSingle();
    }

    [Fact]
    public async Task Operation_key_of_another_account_or_client_is_a_conflict()
    {
        var (kit, _, origin) = await CreatedAsync();

        var otherAccount = await kit.Intake.CreateAsync(
            WmsOrderTestKit.ClientId, PortalIntakeTestKit.Input(), PortalIntakeTestKit.Origin(origin.OperationId, PortalIntakeTestKit.OtherAccountId), CancellationToken.None);
        var otherClient = await kit.Intake.CreateAsync(WmsOrderTestKit.OtherClientId, PortalIntakeTestKit.Input(), origin, CancellationToken.None);

        otherAccount.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        otherClient.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        kit.Base.Orders.Orders.Should().ContainSingle();
    }

    [Fact]
    public async Task Items_of_another_client_are_refused_before_the_order_port()
    {
        var kit = new PortalIntakeTestKit();
        var input = PortalIntakeTestKit.Input(lines: [new WmsPortalOrderLine(WmsOrderTestKit.ForeignItemId, null, 1m, 0m, WmsLineTypes.Issue, string.Empty)]);

        var result = await kit.Intake.CreateAsync(WmsOrderTestKit.ClientId, input, PortalIntakeTestKit.Origin(), CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.LineWrongClient);
        await kit.Base.OrderGateway.DidNotReceiveWithAnyArgs().CreateOrderAsync(default!, default);
    }

    [Fact]
    public async Task Item_number_is_looked_up_only_within_the_client_of_the_call()
    {
        var kit = new PortalIntakeTestKit();
        var item = WmsItem.Create(WmsItemId.From(WmsOrderTestKit.SecondItemId), new WmsItemData(
            WmsClientId.From(WmsOrderTestKit.ClientId), "A-200", string.Empty, string.Empty, string.Empty, string.Empty, "Sockel", string.Empty, null,
            null, null, null, 1, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, string.Empty, string.Empty, string.Empty,
            false, false, false, true, false, true));
        kit.ItemRepository.FindByNumberAsync(WmsClientId.From(WmsOrderTestKit.ClientId), "A-200", Arg.Any<CancellationToken>()).Returns(item);
        var input = PortalIntakeTestKit.Input(lines: [new WmsPortalOrderLine(null, " A-200 ", 3m, 0m, WmsLineTypes.Receipt, "Lager")]);

        var result = await kit.Intake.CreateAsync(WmsOrderTestKit.ClientId, input, PortalIntakeTestKit.Origin(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        kit.Base.Orders.Orders.Single().Lines.Should().ContainSingle(line => line.ItemId.Value == WmsOrderTestKit.SecondItemId && line.Quantity == 3m);
        await kit.ItemRepository.DidNotReceive().FindByNumberAsync(WmsClientId.From(WmsOrderTestKit.OtherClientId), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Unknown_item_number_is_a_rule_error()
    {
        var kit = new PortalIntakeTestKit();
        var input = PortalIntakeTestKit.Input(lines: [new WmsPortalOrderLine(null, "X-1", 1m, 0m, WmsLineTypes.Issue, string.Empty)]);

        var result = await kit.Intake.CreateAsync(WmsOrderTestKit.ClientId, input, PortalIntakeTestKit.Origin(), CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.ItemNotFound);
        await kit.Base.OrderGateway.DidNotReceiveWithAnyArgs().CreateOrderAsync(default!, default);
    }

    [Fact]
    public async Task Update_with_status_99_keeps_the_status_and_never_stores_99()
    {
        var (kit, created, _) = await CreatedAsync(status: 14);

        var kept = await kit.Intake.UpdateAsync(
            WmsOrderTestKit.ClientId, created.OrderId, created.Version, PortalIntakeTestKit.Input(status: 99), PortalIntakeTestKit.Origin(), CancellationToken.None);

        kept.IsSuccess.Should().BeTrue();
        kept.Value.TaskStatus.Should().Be(14);
        kit.PortalData.Rows.Single().RequestedStatus.Should().Be(14);
        await kit.Base.OrderGateway.Received(1).UpdateOrderAsync(
            WmsOrderTestKit.OrderId,
            Arg.Is<WmsOrderDraft>(draft => draft.Task.Name == WmsPortalOrderLimits.ReservationTaskName),
            Arg.Any<CancellationToken>());

        var confirmed = await kit.Intake.UpdateAsync(
            WmsOrderTestKit.ClientId, created.OrderId, kept.Value.Version, PortalIntakeTestKit.Input(status: 15), PortalIntakeTestKit.Origin(), CancellationToken.None);

        confirmed.IsSuccess.Should().BeTrue();
        confirmed.Value.TaskStatus.Should().Be(15);
        kit.PortalData.Rows.Single().RequestedStatus.Should().Be(15);
    }

    [Fact]
    public async Task Update_with_the_shown_status_that_WP4_puts_in_for_99_keeps_the_status()
    {
        var (kit, created, _) = await CreatedAsync();
        kit.TaskIs(16);

        var kept = await kit.Intake.UpdateAsync(
            WmsOrderTestKit.ClientId, created.OrderId, created.Version, PortalIntakeTestKit.Input(status: 16), PortalIntakeTestKit.Origin(), CancellationToken.None);
        var other = await kit.Intake.UpdateAsync(
            WmsOrderTestKit.ClientId, created.OrderId, kept.Value.Version, PortalIntakeTestKit.Input(status: 21), PortalIntakeTestKit.Origin(), CancellationToken.None);

        kept.IsSuccess.Should().BeTrue();
        kept.Value.TaskStatus.Should().Be(16);
        kit.PortalData.Rows.Single().RequestedStatus.Should().Be(15);
        RuleOf(other).Should().Be(WmsPortalOrderRuleNames.StatusInvalid);
    }

    [Theory]
    [InlineData(15, 99, true, 15)]
    [InlineData(14, 99, true, 14)]
    [InlineData(14, 15, true, 15)]
    [InlineData(15, 15, true, 15)]
    [InlineData(15, 14, false, 0)]
    [InlineData(15, 21, false, 0)]
    public void Next_status_follows_WR_P40(int current, int requested, bool ok, int expected)
    {
        var result = WmsPortalOrderIntake.NextStatus(current, requested);

        result.IsSuccess.Should().Be(ok);
        if (ok)
        {
            result.Value.Should().Be(expected).And.NotBe(99);
        }
    }

    [Fact]
    public async Task Update_after_the_task_went_to_the_disposition_is_not_changeable_409()
    {
        var (kit, created, _) = await CreatedAsync();
        kit.TaskIs(15, showInScheduling: true);

        var result = await kit.Intake.UpdateAsync(
            WmsOrderTestKit.ClientId, created.OrderId, created.Version, PortalIntakeTestKit.Input(), PortalIntakeTestKit.Origin(), CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.OrderNotChangeable).And.Be("warehouse.wms.order.not_changeable");
        PortalOrderErrors.FromIntake(result).Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        await kit.Base.OrderGateway.DidNotReceiveWithAnyArgs().UpdateOrderAsync(default, default!, default);
    }

    [Fact]
    public async Task Update_refused_by_the_order_is_not_changeable_but_a_missing_port_stays_unavailable()
    {
        var (kit, created, _) = await CreatedAsync();
        var refusal = new BusinessRuleError("Die Etappe ist schon disponiert.");
        refusal.WithMetadata(BusinessRuleError.RuleMetadataKey, "order.task.not_editable");
        kit.Base.OrderGateway.UpdateOrderAsync(default, default!, default).ReturnsForAnyArgs(Result.Fail(refusal));

        var refused = await kit.Intake.UpdateAsync(
            WmsOrderTestKit.ClientId, created.OrderId, created.Version, PortalIntakeTestKit.Input(), PortalIntakeTestKit.Origin(), CancellationToken.None);

        RuleOf(refused).Should().Be(WmsRuleNames.OrderNotChangeable);
        WmsPortalOrderIntake.Refused(Result.Fail(IntegrationErrors.Unavailable("wms_order_gateway")), WmsRuleNames.OrderNotChangeable)
            .Errors.Select(error => error.Metadata[BusinessRuleError.RuleMetadataKey]).Should().ContainSingle().Which.Should().Be("integration.wms_order_gateway.unavailable");
    }

    [Fact]
    public async Task Update_with_an_old_version_is_a_conflict()
    {
        var (kit, created, _) = await CreatedAsync();

        var result = await kit.Intake.UpdateAsync(
            WmsOrderTestKit.ClientId, created.OrderId, created.Version + 7, PortalIntakeTestKit.Input(), PortalIntakeTestKit.Origin(), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        await kit.Base.OrderGateway.DidNotReceiveWithAnyArgs().UpdateOrderAsync(default, default!, default);
    }

    [Fact]
    public async Task Order_of_another_client_is_unknown_for_update_and_delete()
    {
        var (kit, created, _) = await CreatedAsync();

        var update = await kit.Intake.UpdateAsync(
            WmsOrderTestKit.OtherClientId, created.OrderId, created.Version, PortalIntakeTestKit.Input(), PortalIntakeTestKit.Origin(), CancellationToken.None);
        var delete = await kit.Intake.DeleteAsync(WmsOrderTestKit.OtherClientId, created.OrderId, PortalIntakeTestKit.Origin(), CancellationToken.None);

        update.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        delete.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        await kit.Base.OrderGateway.DidNotReceiveWithAnyArgs().UpdateOrderAsync(default, default!, default);
        await kit.Base.OrderGateway.DidNotReceiveWithAnyArgs().DeleteOrderAsync(default, default);
        kit.Base.Orders.Orders.Should().ContainSingle();
    }

    [Fact]
    public async Task Update_replaces_changed_lines_keeps_unchanged_ones_and_changes_the_version()
    {
        var (kit, created, _) = await CreatedAsync();
        var lineId = kit.Base.Orders.Orders.Single().Lines.Single().Id;

        var same = await kit.Intake.UpdateAsync(
            WmsOrderTestKit.ClientId, created.OrderId, created.Version, PortalIntakeTestKit.Input(costCenter: "KST 9"), PortalIntakeTestKit.Origin(), CancellationToken.None);

        same.IsSuccess.Should().BeTrue();
        same.Value.Version.Should().NotBe(created.Version);
        kit.Base.Orders.Orders.Single().Lines.Single().Id.Should().Be(lineId);
        kit.PortalData.Rows.Single().CostCenter.Should().Be("KST 9");

        var changed = await kit.Intake.UpdateAsync(
            WmsOrderTestKit.ClientId,
            created.OrderId,
            same.Value.Version,
            PortalIntakeTestKit.Input(lines: [new WmsPortalOrderLine(WmsOrderTestKit.ItemId, null, 5m, 0m, WmsLineTypes.Issue, "Saal 2")]),
            PortalIntakeTestKit.Origin(),
            CancellationToken.None);

        changed.IsSuccess.Should().BeTrue();
        var line = kit.Base.Orders.Orders.Single().Lines.Should().ContainSingle().Subject;
        line.Id.Should().NotBe(lineId);
        line.Quantity.Should().Be(5m);
        line.Room.Should().Be("Saal 2");
    }

    [Fact]
    public async Task Delete_removes_order_and_portal_data_and_returns_the_snapshot()
    {
        var (kit, created, _) = await CreatedAsync();

        var result = await kit.Intake.DeleteAsync(WmsOrderTestKit.ClientId, created.OrderId, PortalIntakeTestKit.Origin(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.OrderNumber.Should().Be("2612345");
        result.Value.ContactEmail.Should().Be("max@example.test");
        result.Value.ResponsibleUserId.Should().Be(WmsOrderTestKit.ResponsibleId);
        await kit.Base.OrderGateway.Received(1).DeleteOrderAsync(WmsOrderTestKit.OrderId, Arg.Any<CancellationToken>());
        kit.Base.Orders.Removed.Should().ContainSingle();
        kit.PortalData.Rows.Should().BeEmpty();
        kit.PortalData.Removed.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_of_a_delivered_order_is_not_deletable_409()
    {
        var (kit, created, _) = await CreatedAsync();
        var order = kit.Base.Orders.Orders.Single();
        order.RecordDelivery(order.Lines.Single().Id, 1m);

        var result = await kit.Intake.DeleteAsync(WmsOrderTestKit.ClientId, created.OrderId, PortalIntakeTestKit.Origin(), CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.OrderNotDeletable).And.Be("warehouse.wms.order.not_deletable");
        PortalOrderErrors.FromIntake(result).Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        await kit.Base.OrderGateway.DidNotReceiveWithAnyArgs().DeleteOrderAsync(default, default);
        kit.PortalData.Rows.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_refused_by_the_order_is_not_deletable()
    {
        var (kit, created, _) = await CreatedAsync();
        var refusal = new BusinessRuleError("Der Auftrag hat verrechnete Positionen.");
        refusal.WithMetadata(BusinessRuleError.RuleMetadataKey, "order.position.invoiced");
        kit.Base.OrderGateway.DeleteOrderAsync(default, default).ReturnsForAnyArgs(Result.Fail(refusal));

        var result = await kit.Intake.DeleteAsync(WmsOrderTestKit.ClientId, created.OrderId, PortalIntakeTestKit.Origin(), CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.OrderNotDeletable);
        kit.Base.Orders.Removed.Should().BeEmpty();
        kit.PortalData.Rows.Should().ContainSingle();
    }
}
