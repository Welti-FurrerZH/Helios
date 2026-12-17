using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>
/// Nachzug K3 (Paket WAK): Das Portal zeigt 99 «erledigt», wenn das Abschlussdatum des Dossiers vor heute liegt
/// (<c>usp_WEBAPI_ORDE_GetOrder.sql:310-354</c>, <c>dtmFirstWorkingDate</c>). Das Datum kommt über
/// <see cref="IWarehouseNames"/> (<see cref="WarehouseDossier.ClosingDate"/>); ohne Port bleibt der Status der Etappe.
/// </summary>
public sealed class PortalSyncDirectoryTests
{
    private static readonly WmsPortalOrderFilter NoFilter = new(null, null, null, null, null, null, null, null, null, null, null, null);

    private static async Task<(PortalIntakeTestKit Kit, WmsPortalOrderDirectory Directory)> CreatedAsync(
        DateOnly? closingDate,
        bool namesAvailable = true,
        int status = PortalOrderStatus.Entered)
    {
        var kit = new PortalIntakeTestKit();
        (await kit.Intake.CreateAsync(WmsOrderTestKit.ClientId, PortalIntakeTestKit.Input(status: status, documents: []), PortalIntakeTestKit.Origin(), CancellationToken.None))
            .IsSuccess.Should().BeTrue();
        var names = Substitute.For<IWarehouseNames>();
        names.IsAvailable.Returns(namesAvailable);
        names.GetDossiersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<WarehouseDossier>)call.Arg<IReadOnlyCollection<Guid>>()
                .Select(id => new WarehouseDossier(id, 2_261_104_005, "Lager Dezember", WmsOrderTestKit.DepartmentId, null, WmsOrderTestKit.CustomerId, null,
                    true, closingDate is null, false, false, closingDate))
                .ToList());
        return (kit, new WmsPortalOrderDirectory(kit.PortalData, kit.Base.OrderGateway, kit.Documents, kit.Base.Clock, names));
    }

    [Fact]
    public async Task Abschlussdatum_vor_heute_zeigt_erledigt_in_Ansicht_und_Status_Filter()
    {
        var closing = PortalIntakeTestKit.Today.AddDays(-1);
        var (_, directory) = await CreatedAsync(closing);

        var view = await directory.GetAsync(WmsOrderTestKit.ClientId, WmsOrderTestKit.OrderId, CancellationToken.None);
        var done = await directory.SearchAsync(WmsOrderTestKit.ClientId, NoFilter with { PortalStatus = PortalOrderStatus.Done }, 1, 50, WmsPortalOrderSort.Title, false, CancellationToken.None);
        var entered = await directory.SearchAsync(WmsOrderTestKit.ClientId, NoFilter with { PortalStatus = PortalOrderStatus.Entered }, 1, 50, WmsPortalOrderSort.Title, false, CancellationToken.None);

        view!.DossierClosingDate.Should().Be(closing);
        PortalOrderStatus.From(view.TaskStatus, view.IsShownInScheduling, view.DossierClosingDate, PortalIntakeTestKit.Today).Should().Be(PortalOrderStatus.Done);
        done.Items.Should().ContainSingle().Which.DossierClosingDate.Should().Be(closing);
        done.TotalCount.Should().Be(1);
        entered.Items.Should().BeEmpty("ein erledigter Auftrag ist nicht mehr «erfasst»");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task Abschlussdatum_heute_oder_spaeter_laesst_den_Status_der_Etappe(int days)
    {
        var closing = PortalIntakeTestKit.Today.AddDays(days);
        var (_, directory) = await CreatedAsync(closing);

        var page = await directory.SearchAsync(WmsOrderTestKit.ClientId, NoFilter, 1, 50, WmsPortalOrderSort.Title, false, CancellationToken.None);
        var done = await directory.SearchAsync(WmsOrderTestKit.ClientId, NoFilter with { PortalStatus = PortalOrderStatus.Done }, 1, 50, WmsPortalOrderSort.Title, false, CancellationToken.None);

        var item = page.Items.Should().ContainSingle().Subject;
        item.DossierClosingDate.Should().Be(closing);
        PortalOrderStatus.From(item.TaskStatus, item.IsShownInScheduling, item.DossierClosingDate, PortalIntakeTestKit.Today).Should().Be(PortalOrderStatus.Entered);
        done.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Abschlussdatum_oder_ohne_Port_kein_Datum()
    {
        var (_, open) = await CreatedAsync(null);
        var (kit, unavailable) = await CreatedAsync(PortalIntakeTestKit.Today.AddDays(-30), namesAvailable: false);

        (await open.GetAsync(WmsOrderTestKit.ClientId, WmsOrderTestKit.OrderId, CancellationToken.None))!.DossierClosingDate.Should().BeNull();
        (await unavailable.GetAsync(WmsOrderTestKit.ClientId, WmsOrderTestKit.OrderId, CancellationToken.None))!.DossierClosingDate.Should().BeNull();
        (await kit.Directory.GetAsync(WmsOrderTestKit.ClientId, WmsOrderTestKit.OrderId, CancellationToken.None))!.DossierClosingDate
            .Should().BeNull("ohne Namen-Port (Registrierung ohne IWarehouseNames) wie bisher");
    }

    /// <summary>
    /// WR-P39 «Filter 14: auch Aufträge abgeschlossener Dossiers», wie das Original seit dem 06.01.2025
    /// (<c>usp_WEBAPI_ORDE_GetOrder.sql:324-327</c>): die Reservation erscheint mit Filter 14 und mit Filter 99 (angezeigt als
    /// 99), nicht mit Filter 15.
    /// </summary>
    [Fact]
    public async Task Filter_14_findet_auch_Reservationen_abgeschlossener_Dossiers()
    {
        var closing = PortalIntakeTestKit.Today.AddDays(-1);
        var (_, directory) = await CreatedAsync(closing, status: PortalOrderStatus.Reservation);

        var reservations = await directory.SearchAsync(WmsOrderTestKit.ClientId, NoFilter with { PortalStatus = PortalOrderStatus.Reservation }, 1, 50, WmsPortalOrderSort.Title, false, CancellationToken.None);
        var done = await directory.SearchAsync(WmsOrderTestKit.ClientId, NoFilter with { PortalStatus = PortalOrderStatus.Done }, 1, 50, WmsPortalOrderSort.Title, false, CancellationToken.None);
        var entered = await directory.SearchAsync(WmsOrderTestKit.ClientId, NoFilter with { PortalStatus = PortalOrderStatus.Entered }, 1, 50, WmsPortalOrderSort.Title, false, CancellationToken.None);

        var item = reservations.Items.Should().ContainSingle().Subject;
        reservations.TotalCount.Should().Be(1);
        item.TaskStatus.Should().Be(PortalOrderStatus.Reservation);
        PortalOrderStatus.From(item.TaskStatus, item.IsShownInScheduling, item.DossierClosingDate, PortalIntakeTestKit.Today)
            .Should().Be(PortalOrderStatus.Done, "Helios zeigt 99 immer (A-P24)");
        done.Items.Should().ContainSingle();
        entered.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Filter_14_laesst_bestaetigte_und_erfasste_Auftraege_abgeschlossener_Dossiers_weg()
    {
        var closing = PortalIntakeTestKit.Today.AddDays(-1);
        var (kit, directory) = await CreatedAsync(closing, status: PortalOrderStatus.Reservation);
        var (_, entered) = await CreatedAsync(closing);

        kit.TaskIs(PortalOrderStatus.Entered, showInScheduling: true);
        var confirmed = await directory.SearchAsync(WmsOrderTestKit.ClientId, NoFilter with { PortalStatus = PortalOrderStatus.Reservation }, 1, 50, WmsPortalOrderSort.Title, false, CancellationToken.None);
        var order = await entered.SearchAsync(WmsOrderTestKit.ClientId, NoFilter with { PortalStatus = PortalOrderStatus.Reservation }, 1, 50, WmsPortalOrderSort.Title, false, CancellationToken.None);

        confirmed.Items.Should().BeEmpty("in der Disposition angezeigt gilt auch im Original 21 (:188)");
        confirmed.TotalCount.Should().Be(0);
        order.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Dossiers_werden_je_Dossier_einmal_gelesen()
    {
        var kit = new PortalIntakeTestKit();
        (await kit.Intake.CreateAsync(WmsOrderTestKit.ClientId, PortalIntakeTestKit.Input(documents: []), PortalIntakeTestKit.Origin(), CancellationToken.None))
            .IsSuccess.Should().BeTrue();
        var names = Substitute.For<IWarehouseNames>();
        names.IsAvailable.Returns(true);
        names.GetDossiersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<WarehouseDossier>)Array.Empty<WarehouseDossier>());
        var directory = new WmsPortalOrderDirectory(kit.PortalData, kit.Base.OrderGateway, kit.Documents, kit.Base.Clock, names);

        await directory.SearchAsync(WmsOrderTestKit.ClientId, NoFilter, 1, 50, WmsPortalOrderSort.Title, false, CancellationToken.None);

        await names.Received(1).GetDossiersAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1 && ids.Contains(WmsOrderTestKit.DossierId)), Arg.Any<CancellationToken>());
    }
}
