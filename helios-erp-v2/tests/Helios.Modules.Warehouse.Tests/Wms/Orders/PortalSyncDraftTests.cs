using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Domain.Wms;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>
/// Nachzug K2 (Paket WAK): Kontakt und Kostenstelle des Portals gehen über den Entwurf in den Kopf des Auftrags
/// (<c>usp_WMS_ORDE_SaveOrder.sql:405-410, :745-749</c>). Beim Ändern aus dem Portal bleibt die Kontaktperson der
/// Kundenadresse (intAddrDID); die interne Notiz wird nur bei Aufträgen aus dem Portal zu den Bemerkungen (berichtigt: das
/// Original überschrieb auch die Notiz eines Auftrags aus den Masken). Die Masken lassen Kontakt und Kostenstelle stehen.
/// </summary>
public sealed class PortalSyncDraftTests
{
    private static readonly DateOnly December = new(2026, 12, 21);

    private static WmsPortalOrderInput Input(string remarks = "Bitte klingeln") =>
        PortalIntakeTestKit.Input(documents: [], lines: []) with { Remarks = remarks };

    private static Task<FluentResults.Result<WmsOrderRef>> UpdateAsync(PortalIntakeTestKit kit, WmsPortalOrderInput input) =>
        kit.Intake.UpdateAsync(
            WmsOrderTestKit.ClientId, WmsOrderTestKit.OrderId, (uint)kit.Base.Orders.Orders.Single().Revision, input, PortalIntakeTestKit.Origin(), CancellationToken.None);

    [Fact]
    public async Task Anlegen_aus_dem_Portal_schickt_Kontakt_und_Kostenstelle_mit()
    {
        var kit = new PortalIntakeTestKit();

        var created = await kit.Intake.CreateAsync(WmsOrderTestKit.ClientId, Input(), PortalIntakeTestKit.Origin(), CancellationToken.None);

        created.IsSuccess.Should().BeTrue();
        await kit.Base.OrderGateway.Received(1).CreateOrderAsync(
            Arg.Is<WmsOrderDraft>(draft => draft.ContactPerson == "Muster Max"
                && draft.ContactPhone == "044 000 00 00"
                && draft.ContactMobile == "079 000 00 00"
                && draft.ContactEmail == "max@example.test"
                && draft.CostCenter == "KST 4711"
                && draft.Notes == "Bitte klingeln"
                && !draft.KeepCustomerContact),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Aendern_eines_Portalauftrags_ersetzt_Kontakt_Kostenstelle_und_Notiz_und_laesst_die_Kontaktperson()
    {
        var kit = new PortalIntakeTestKit();
        (await kit.Intake.CreateAsync(WmsOrderTestKit.ClientId, Input(), PortalIntakeTestKit.Origin(), CancellationToken.None)).IsSuccess.Should().BeTrue();
        var changed = Input("Hintereingang") with { CostCenter = "KST 0815", ContactPerson = "Beispiel Bea" };

        var updated = await UpdateAsync(kit, changed);

        updated.IsSuccess.Should().BeTrue(string.Join("; ", updated.Errors.Select(error => error.Message)));
        await kit.Base.OrderGateway.Received(1).UpdateOrderAsync(
            WmsOrderTestKit.OrderId,
            Arg.Is<WmsOrderDraft>(draft => draft.CostCenter == "KST 0815"
                && draft.ContactPerson == "Beispiel Bea"
                && draft.Notes == "Hintereingang"
                && draft.KeepCustomerContact),
            Arg.Any<CancellationToken>());
        var data = kit.PortalData.Rows.Single();
        (data.CostCenter, data.ContactPerson, data.Remarks).Should().Be(("KST 0815", "Beispiel Bea", "Hintereingang"));
    }

    [Fact]
    public async Task Aendern_eines_Auftrags_aus_den_Masken_im_Portal_laesst_die_interne_Notiz_stehen()
    {
        var kit = new PortalIntakeTestKit();
        var created = await kit.Service.CreateOrderAsync(
            new WmsOrderCreation(Guid.NewGuid(), WmsOrderTestKit.ClientId, null, null, null, WmsOrderTestKit.Input(December) with { Notes = "nur intern" }, [], WmsOrderSource.Mask),
            CancellationToken.None);
        created.IsSuccess.Should().BeTrue(string.Join("; ", created.Errors.Select(error => error.Message)));

        var updated = await UpdateAsync(kit, Input("Hintereingang"));

        updated.IsSuccess.Should().BeTrue(string.Join("; ", updated.Errors.Select(error => error.Message)));
        await kit.Base.OrderGateway.Received(1).UpdateOrderAsync(
            WmsOrderTestKit.OrderId,
            Arg.Is<WmsOrderDraft>(draft => draft.Notes == null && draft.KeepCustomerContact && draft.CostCenter == "KST 4711"),
            Arg.Any<CancellationToken>());
        kit.PortalData.Rows.Single().Remarks.Should().Be("Hintereingang", "die Bemerkungen stehen in den Portaldaten");
    }

    [Fact]
    public async Task Anlegen_und_Aendern_aus_den_Masken_lassen_Kontakt_und_Kostenstelle_im_Auftrag_stehen()
    {
        var kit = new PortalIntakeTestKit();
        var input = WmsOrderTestKit.Input(December) with { Notes = "nur intern" };
        (await kit.Service.CreateOrderAsync(
            new WmsOrderCreation(Guid.NewGuid(), WmsOrderTestKit.ClientId, null, null, null, input, [], WmsOrderSource.Mask),
            CancellationToken.None)).IsSuccess.Should().BeTrue();
        kit.TaskIs(WmsPortalOrderStatuses.Entered);

        var updated = await kit.Service.UpdateAsync(WmsOrderTestKit.OrderId, input with { Notes = "neu" }, WmsOrderSource.Mask, CancellationToken.None);

        updated.IsSuccess.Should().BeTrue();
        await kit.Base.OrderGateway.Received(1).CreateOrderAsync(
            Arg.Is<WmsOrderDraft>(draft => draft.ContactPerson == null && draft.CostCenter == null && draft.Notes == "nur intern" && !draft.KeepCustomerContact),
            Arg.Any<CancellationToken>());
        await kit.Base.OrderGateway.Received(1).UpdateOrderAsync(
            WmsOrderTestKit.OrderId,
            Arg.Is<WmsOrderDraft>(draft => draft.ContactPerson == null && draft.ContactEmail == null && draft.CostCenter == null
                && draft.Notes == "neu" && !draft.KeepCustomerContact),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Entwurf_aus_dem_Portal_beim_Aendern_eines_uebernommenen_Auftrags_laesst_die_Notiz()
    {
        var order = WmsOrder.Create(WmsOrderId.New(), WmsOrderTestKit.OrderId, WmsClientId.From(WmsOrderTestKit.ClientId), null, WmsOrderSource.Migration, null);
        var header = WmsPortalOrderMapping.Header(Input("Bemerkung"), WmsPortalOrderStatuses.Entered);

        var draft = WmsOrderService.PortalUpdateDraft(order, WmsPortalOrderMapping.Order(Input("Bemerkung"), 15, December), header);

        draft.Notes.Should().BeNull("Übernahme und Masken behalten die interne Notiz");
        draft.KeepCustomerContact.Should().BeTrue();
        (draft.ContactPerson, draft.ContactPhone, draft.ContactMobile, draft.ContactEmail, draft.CostCenter)
            .Should().Be(("Muster Max", "044 000 00 00", "079 000 00 00", "max@example.test", "KST 4711"));
    }
}
