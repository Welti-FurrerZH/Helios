using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>
/// Gewähltes Dossier beim Anlegen (Maske «Auftrag Schnellerfassung», WR-M31; Befund P4 der Prüfung OA): es muss zum Kunden
/// des Lagerkunden gehören, sonst Regelfehler <c>wms.order.dossier_not_of_customer</c>, bevor ein Auftrag entsteht.
/// </summary>
public sealed class WmsOrderServiceDossierTests
{
    private static readonly DateOnly December = new(2026, 12, 15);

    private static readonly Guid OtherCustomerId = Guid.Parse("7a1f0000-0000-4000-8000-0000000000f1");

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault();

    private static WmsOrderCreation Creation() =>
        new(Guid.NewGuid(), WmsOrderTestKit.ClientId, null, WmsOrderTestKit.DossierId, null, WmsOrderTestKit.Input(December), [], WmsOrderSource.QuickEntry);

    private static WmsOrderService Service(WmsOrderTestKit kit) =>
        new(kit.Orders, kit.Clients, kit.Items, kit.OrderGateway, kit.DossierGateway, WmsSettings.Default, kit.Names);

    private static void DossierIs(WmsOrderTestKit kit, Guid? customerId, bool isDeleted = false) =>
        kit.Names.GetDossiersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<WarehouseDossier>)
            [
                new WarehouseDossier(WmsOrderTestKit.DossierId, 2_261_104_005, "Ausstellung", WmsOrderTestKit.DepartmentId, WmsOrderTestKit.BranchId,
                    customerId, WmsOrderTestKit.ResponsibleId, true, true, false, isDeleted),
            ]);

    [Fact]
    public async Task Dossier_of_another_customer_is_refused_before_the_order_port()
    {
        var kit = new WmsOrderTestKit();
        DossierIs(kit, OtherCustomerId);
        kit.OrderCreatedIs();

        var result = await Service(kit).CreateAsync(Creation(), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        RuleOf(result).Should().Be(WmsOrderRuleNames.DossierNotOfCustomer).And.Be("wms.order.dossier_not_of_customer");
        result.Errors.Should().ContainSingle(error => error.Message == "Das Dossier gehört nicht zum Kunden des Lagerkunden.");
        await kit.OrderGateway.DidNotReceiveWithAnyArgs().CreateOrderAsync(default!, default);
        kit.Orders.Orders.Should().BeEmpty();
    }

    [Fact]
    public async Task Dossier_without_customer_is_refused()
    {
        var kit = new WmsOrderTestKit();
        DossierIs(kit, null);

        var result = await Service(kit).CreateAsync(Creation(), CancellationToken.None);

        RuleOf(result).Should().Be(WmsOrderRuleNames.DossierNotOfCustomer);
    }

    [Fact]
    public async Task Dossier_of_the_customer_of_the_client_creates_the_order()
    {
        var kit = new WmsOrderTestKit();
        DossierIs(kit, WmsOrderTestKit.CustomerId);
        kit.DossierGateway.EnsureOrderLinkAsync(default, default, default, default).ReturnsForAnyArgs(Result.Ok(Guid.NewGuid()));
        kit.OrderCreatedIs();

        var result = await Service(kit).CreateAsync(Creation(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await kit.Names.Received(1).GetDossiersAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1 && ids.Contains(WmsOrderTestKit.DossierId)),
            Arg.Any<CancellationToken>());
        await kit.OrderGateway.Received(1).CreateOrderAsync(Arg.Is<WmsOrderDraft>(draft => draft.DossierId == WmsOrderTestKit.DossierId), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Unknown_or_deleted_dossier_is_not_found()
    {
        var kit = new WmsOrderTestKit();
        DossierIs(kit, WmsOrderTestKit.CustomerId, isDeleted: true);

        var result = await Service(kit).CreateAsync(Creation(), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        await kit.OrderGateway.DidNotReceiveWithAnyArgs().CreateOrderAsync(default!, default);
    }

    [Fact]
    public async Task Without_the_names_port_the_check_fails_closed()
    {
        var kit = new WmsOrderTestKit();
        kit.Names.IsAvailable.Returns(false);

        var result = await Service(kit).CreateAsync(Creation(), CancellationToken.None);

        RuleOf(result).Should().Be("integration.warehouse_names.unavailable");
        await kit.OrderGateway.DidNotReceiveWithAnyArgs().CreateOrderAsync(default!, default);
    }

    [Fact]
    public async Task Month_dossier_needs_no_check()
    {
        var kit = new WmsOrderTestKit();
        kit.DossierGateway.EnsureMonthDossierAsync(Arg.Any<WmsMonthDossierRequest>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(WmsOrderTestKit.DossierId));
        kit.DossierGateway.EnsureOrderLinkAsync(default, default, default, default).ReturnsForAnyArgs(Result.Ok(Guid.NewGuid()));
        kit.OrderCreatedIs();

        var result = await Service(kit).CreateAsync(
            new WmsOrderCreation(Guid.NewGuid(), WmsOrderTestKit.ClientId, null, null, null, WmsOrderTestKit.Input(December), [], WmsOrderSource.QuickEntry),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await kit.Names.DidNotReceiveWithAnyArgs().GetDossiersAsync(default!, default);
    }
}
