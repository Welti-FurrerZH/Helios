using FluentAssertions;
using Helios.Api.Integration.Warehouse.Wms.Orders;
using Helios.Api.Tests.Integration.Business;
using Helios.Modules.Order.Infrastructure.Persistence.Wms;
using Helios.Modules.Warehouse.Api.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;
using Helios.Modules.Warehouse.Infrastructure.Wms.Clients;
using Helios.Modules.Warehouse.Infrastructure.Wms.Orders;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Orders;

/// <summary>
/// Paket WA, Nachbesserung Rechte: Über die Routen <c>POST orders</c> und <c>PUT orders/{id}</c> mit der Pipeline des
/// Hosts (Prüfer, Handler) lehnt Helios die Herkunft «Portal» mit 400 ab, und Ändern verlangt immer
/// <c>order.orders.edit</c> – auch mit Herkunft Schnellerfassung (403 mit nur <c>quickorders.edit</c>). Ohne
/// Datenbank: Beide Ablehnungen fallen vor dem ersten Zugriff. Werte erfunden.
/// </summary>
public sealed class WmsOrderRouteTests
{
    private static readonly Guid UserId = Guid.Parse("0193a5c0-0000-7000-8000-00000000e001");
    private static readonly Guid OrderId = Guid.Parse("0193a5c0-0000-7000-8000-00000000e002");
    private static readonly Guid ClientId = Guid.Parse("0193a5c0-0000-7000-8000-00000000e003");
    private static readonly DateOnly Day = new(2026, 12, 15);

    [Fact]
    public async Task Aendern_und_Anlegen_mit_Herkunft_Portal_antworten_400()
    {
        using var host = Host(WmsPermissions.OrdersEdit, WmsPermissions.QuickOrdersEdit);
        var controller = host.Controller();

        var updated = await controller.Update(OrderId, new UpdateWmsOrderRequest(Input(), WmsOrderSource.Portal), CancellationToken.None);
        var created = await controller.Create(
            new CreateWmsOrderRequest(Guid.NewGuid(), ClientId, null, null, null, Input(), [], WmsOrderSource.Portal),
            CancellationToken.None);

        StatusOf(updated).Should().Be(StatusCodes.Status400BadRequest);
        StatusOf(created).Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task Aendern_mit_nur_quickorders_edit_antwortet_403_auch_aus_der_Schnellerfassung()
    {
        using var host = Host(WmsPermissions.QuickOrdersEdit);

        var response = await host.Controller().Update(OrderId, new UpdateWmsOrderRequest(Input(), WmsOrderSource.QuickEntry), CancellationToken.None);

        StatusOf(response).Should().Be(StatusCodes.Status403Forbidden);
    }

    private static int? StatusOf(IActionResult response) => response.Should().BeOfType<ObjectResult>().Which.StatusCode;

    private static WmsOrderInput Input() =>
        new(
            "Ausstellung",
            Day,
            "REF-1",
            null,
            null,
            string.Empty,
            new WmsTaskDraft("Etappe 1", Day, null, null, null, string.Empty, "3 m3", "Vorsicht", string.Empty, string.Empty, true),
            [],
            []);

    private static RouteHost Host(params string[] permissions)
    {
        var services = HostServices.Create();
        // Bis der Koordinator die Zeilen des WMS im Host einträgt: Kern (WK), Stammdaten (WS), Lageraufträge (WA).
        services.AddWmsFoundation();
        services.AddWmsMasterData();
        services.AddWmsOrders();
        services.AddWmsOrderAdapters();
        services.AddOrderWms();
        services.RemoveAll<ICurrentUser>();
        services.AddScoped<ICurrentUser>(_ => new RouteUser(permissions));
        return new RouteHost(HostServices.Build(services));
    }

    private sealed class RouteHost(ServiceProvider provider) : IDisposable
    {
        private readonly IServiceScope _scope = provider.CreateScope();

        public WmsOrdersController Controller() =>
            new(_scope.ServiceProvider.GetRequiredService<ISender>()) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };

        public void Dispose()
        {
            _scope.Dispose();
            provider.Dispose();
        }
    }

    private sealed class RouteUser(IReadOnlyCollection<string> permissions) : ICurrentUser
    {
        public UserId? Id { get; } = new UserId(UserId);

        public string? UserName => "muster";

        public TenantId? TenantId => null;

        public bool IsAuthenticated => true;

        public IReadOnlyCollection<string> Permissions { get; } = permissions;

        public bool HasPermission(string permission) => Permissions.Contains(permission);
    }
}
