#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Infrastructure.Wms.Orders;
using Helios.Modules.Warehouse.Infrastructure.Wms.Portal.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>
/// Registrierung der Portalaufträge (Paket WAP): <c>AddWmsOrders()</c> ersetzt den Platzhalter von
/// <c>AddWmsPortalOrders()</c> (TryAdd) in beiden Reihenfolgen, je genau ein Eintrag.
/// </summary>
public sealed class PortalIntakeRegistrationTests
{
    public static TheoryData<bool> Orders => new() { true, false };

    [Theory]
    [MemberData(nameof(Orders))]
    public void Core_ports_win_over_the_portal_placeholder_in_both_orders(bool ordersFirst)
    {
        var services = new ServiceCollection();
        if (ordersFirst)
        {
            services.AddWmsOrders();
            services.AddWmsPortalOrders();
        }
        else
        {
            services.AddWmsPortalOrders();
            services.AddWmsOrders();
        }

        var intake = services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IWmsPortalOrderIntake)).Subject;
        var directory = services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IWmsPortalOrderDirectory)).Subject;
        intake.ImplementationType.Should().Be<WmsPortalOrderIntake>();
        intake.Lifetime.Should().Be(ServiceLifetime.Scoped);
        directory.ImplementationType.Should().Be<WmsPortalOrderDirectory>();
        directory.Lifetime.Should().Be(ServiceLifetime.Scoped);
        services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IWmsOrderPortalDataStore));
    }
}
#endif
