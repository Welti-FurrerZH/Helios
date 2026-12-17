using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Domain.Wms;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>
/// Port <see cref="IWmsPortalOrderDirectory"/> (Teil 4 B-5, Paket WAP): nur Aufträge des übergebenen Lagerkunden; Status,
/// Nummern und Ausführungsdatum aus dem Auftrag, Kontakt, Kostenstelle und Bemerkungen aus den Portaldaten.
/// </summary>
public sealed class PortalIntakeDirectoryTests
{
    private static readonly WmsPortalOrderFilter NoFilter = new(null, null, null, null, null, null, null, null, null, null, null, null);

    /// <summary>Ein weiterer Portalauftrag mit eigener Etappe (direkt in WMS-Teil und Portaldaten).</summary>
    private static (Guid OrderId, Guid TaskId) AddOrder(PortalIntakeTestKit kit, string title, string costCenter, int orderNumber, int status, bool shown, Guid? clientId = null)
    {
        var orderId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        var client = WmsClientId.From(clientId ?? WmsOrderTestKit.ClientId);
        var order = WmsOrder.Create(WmsOrderId.New(), orderId, client, null, WmsOrderSource.Portal, Guid.NewGuid(), PortalIntakeTestKit.AccountId);
        order.AddTask(taskId);
        kit.Base.Orders.Orders.Add(order);
        kit.PortalData.Add(WmsOrderPortalData.Create(Guid.NewGuid(), orderId, taskId, client, orderNumber, 1, WmsPortalOrderMapping.Header(
            PortalIntakeTestKit.Input(title: title, costCenter: costCenter), WmsPortalOrderStatuses.Entered)));
        kit.TaskIs(status, shown, taskId: taskId, orderId: orderId, orderNumber: orderNumber, title: title);
        return (orderId, taskId);
    }

    [Fact]
    public async Task Get_returns_portal_fields_live_order_values_lines_and_attachments()
    {
        var kit = new PortalIntakeTestKit();
        var created = await kit.Intake.CreateAsync(WmsOrderTestKit.ClientId, PortalIntakeTestKit.Input(), PortalIntakeTestKit.Origin(), CancellationToken.None);
        kit.Base.Orders.AddDocument(WmsTaskDocument.Create(Guid.NewGuid(), WmsOrderTestKit.OrderId, WmsOrderTestKit.TaskId, WmsTaskDocumentKind.PortalAttachment, WmsFileId.New(), "plan.pdf"));
        kit.Base.Orders.AddDocument(WmsTaskDocument.Create(Guid.NewGuid(), WmsOrderTestKit.OrderId, WmsOrderTestKit.TaskId, WmsTaskDocumentKind.DeliveryNote, WmsFileId.New(), "lieferschein.pdf"));

        var view = await kit.Directory.GetAsync(WmsOrderTestKit.ClientId, WmsOrderTestKit.OrderId, CancellationToken.None);

        view.Should().NotBeNull();
        view!.Version.Should().Be(created.Value.Version);
        view.OrderNumber.Should().Be("2612345");
        view.TaskStatus.Should().Be(15);
        view.IsShownInScheduling.Should().BeFalse();
        view.DossierNumber.Should().Be(2_261_104_005);
        view.Title.Should().Be("Leihgabe Kunsthaus");
        view.ExecutionDate.Should().Be(new DateOnly(2026, 12, 21));
        view.ExecutionTime.Should().Be(new TimeOnly(7, 30));
        view.Description.Should().Be("Zeile 1\nZeile 2");
        view.Remarks.Should().Be("Bitte klingeln\nHintereingang");
        view.CostCenter.Should().Be("KST 4711");
        view.ContactPerson.Should().Be("Muster Max");
        view.CreatedByPortalAccountId.Should().Be(PortalIntakeTestKit.AccountId);
        view.Addresses.Should().HaveCount(2);
        var line = view.Lines.Should().ContainSingle().Subject;
        line.ItemNumber.Should().Be("A-100");
        line.Price.Should().Be(12.5m);
        line.Amount.Should().Be(25m);
        line.Duration.Should().Be(1.5m);
        view.Documents.Should().ContainSingle(document => document.FileName == "plan.pdf");
    }

    [Fact]
    public async Task Orders_of_another_client_stay_invisible()
    {
        var kit = new PortalIntakeTestKit();
        var (foreignOrder, _) = AddOrder(kit, "Fremd", "KST X", 2_600_001, 15, false, WmsOrderTestKit.OtherClientId);
        AddOrder(kit, "Eigen", "KST A", 2_600_002, 15, false);

        var view = await kit.Directory.GetAsync(WmsOrderTestKit.ClientId, foreignOrder, CancellationToken.None);
        var page = await kit.Directory.SearchAsync(WmsOrderTestKit.ClientId, NoFilter, 1, 50, WmsPortalOrderSort.Title, false, CancellationToken.None);
        var costCenters = await kit.Directory.ListCostCentersAsync(WmsOrderTestKit.ClientId, CancellationToken.None);

        view.Should().BeNull();
        page.Items.Should().ContainSingle(item => item.Title == "Eigen");
        page.TotalCount.Should().Be(1);
        costCenters.Should().Equal("KST A");
    }

    [Fact]
    public async Task Search_pages_and_sorts_within_the_client()
    {
        var kit = new PortalIntakeTestKit();
        AddOrder(kit, "Beta", "KST B", 2_600_002, 15, false);
        AddOrder(kit, "Alpha", "KST A", 2_600_003, 15, false);
        AddOrder(kit, "Gamma", "KST A", 2_600_001, 15, false);

        var first = await kit.Directory.SearchAsync(WmsOrderTestKit.ClientId, NoFilter, 1, 2, WmsPortalOrderSort.Title, false, CancellationToken.None);
        var second = await kit.Directory.SearchAsync(WmsOrderTestKit.ClientId, NoFilter, 2, 2, WmsPortalOrderSort.Title, false, CancellationToken.None);

        first.TotalCount.Should().Be(3);
        first.Items.Select(item => item.Title).Should().Equal("Alpha", "Beta");
        second.Items.Should().ContainSingle(item => item.Title == "Gamma" && item.OrderNumber == "2600001");
    }

    [Fact]
    public async Task Status_filter_reads_the_status_from_the_order()
    {
        var kit = new PortalIntakeTestKit();
        var (open, _) = AddOrder(kit, "Offen", string.Empty, 2_600_001, 15, false);
        var (shown, _) = AddOrder(kit, "Disponiert", string.Empty, 2_600_002, 15, true);

        var confirmed = await kit.Directory.SearchAsync(
            WmsOrderTestKit.ClientId, NoFilter with { PortalStatus = 21 }, 1, 50, WmsPortalOrderSort.OrderNumber, false, CancellationToken.None);
        var entered = await kit.Directory.SearchAsync(
            WmsOrderTestKit.ClientId, NoFilter with { PortalStatus = 15 }, 1, 50, WmsPortalOrderSort.OrderNumber, false, CancellationToken.None);

        confirmed.Items.Should().ContainSingle(item => item.OrderId == shown);
        confirmed.TotalCount.Should().Be(1);
        entered.Items.Should().ContainSingle(item => item.OrderId == open);
    }

    [Fact]
    public async Task Reservation_stays_14_while_the_order_task_is_15_then_follows_the_order()
    {
        var kit = new PortalIntakeTestKit();
        await kit.Intake.CreateAsync(WmsOrderTestKit.ClientId, PortalIntakeTestKit.Input(status: 14), PortalIntakeTestKit.Origin(), CancellationToken.None);

        var reservation = await kit.Directory.GetAsync(WmsOrderTestKit.ClientId, WmsOrderTestKit.OrderId, CancellationToken.None);
        kit.TaskIs(16);
        var moved = await kit.Directory.GetAsync(WmsOrderTestKit.ClientId, WmsOrderTestKit.OrderId, CancellationToken.None);

        reservation!.TaskStatus.Should().Be(14);
        moved!.TaskStatus.Should().Be(16);
    }

    [Fact]
    public async Task Task_deleted_in_the_order_is_not_shown()
    {
        var kit = new PortalIntakeTestKit();
        var (orderId, taskId) = AddOrder(kit, "Weg", string.Empty, 2_600_001, 15, false);
        kit.TaskIs(15, isDeleted: true, taskId: taskId, orderId: orderId, title: "Weg");

        var view = await kit.Directory.GetAsync(WmsOrderTestKit.ClientId, orderId, CancellationToken.None);

        view.Should().BeNull();
    }

    [Fact]
    public async Task Document_opens_only_as_attachment_of_this_order_of_this_client()
    {
        var kit = new PortalIntakeTestKit();
        var (orderId, taskId) = AddOrder(kit, "Mit Plan", string.Empty, 2_600_001, 15, false);
        var (otherOrder, otherTask) = AddOrder(kit, "Anderer", string.Empty, 2_600_002, 15, false);
        var own = WmsTaskDocument.Create(Guid.NewGuid(), orderId, taskId, WmsTaskDocumentKind.PortalAttachment, WmsFileId.New(), "plan.pdf");
        var other = WmsTaskDocument.Create(Guid.NewGuid(), otherOrder, otherTask, WmsTaskDocumentKind.PortalAttachment, WmsFileId.New(), "fremd.pdf");
        kit.Base.Orders.AddDocument(own);
        kit.Base.Orders.AddDocument(other);
        kit.Documents.OpenAsync(own.Id, Arg.Any<CancellationToken>()).Returns(new WmsTaskDocumentContent("plan.pdf", "application/pdf", [0x25, 0x50]));

        var opened = await kit.Directory.OpenDocumentAsync(WmsOrderTestKit.ClientId, orderId, own.Id, CancellationToken.None);
        var crossed = await kit.Directory.OpenDocumentAsync(WmsOrderTestKit.ClientId, orderId, other.Id, CancellationToken.None);
        var foreign = await kit.Directory.OpenDocumentAsync(WmsOrderTestKit.OtherClientId, orderId, own.Id, CancellationToken.None);

        opened.Should().NotBeNull();
        opened!.FileName.Should().Be("plan.pdf");
        crossed.Should().BeNull();
        foreign.Should().BeNull();
        await kit.Documents.DidNotReceive().OpenAsync(other.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Orders_from_the_masks_get_portal_data_without_internal_notes()
    {
        var kit = new PortalIntakeTestKit();
        var input = WmsOrderTestKit.Input(PortalIntakeTestKit.Today) with { Notes = "intern: Kunde zahlt schlecht" };

        var created = await kit.Service.CreateAsync(
            new WmsOrderCreation(Guid.NewGuid(), WmsOrderTestKit.ClientId, null, null, null, input, [], WmsOrderSource.QuickEntry),
            CancellationToken.None);

        created.IsSuccess.Should().BeTrue();
        var data = kit.PortalData.Rows.Should().ContainSingle().Subject;
        data.Title.Should().Be("Ausstellung");
        data.Description.Should().Be("Vorsicht");
        data.Remarks.Should().BeEmpty();
        data.RequestedStatus.Should().Be(WmsPortalOrderStatuses.Entered);
        var view = await kit.Directory.GetAsync(WmsOrderTestKit.ClientId, WmsOrderTestKit.OrderId, CancellationToken.None);
        view!.Remarks.Should().BeEmpty();
    }
}
