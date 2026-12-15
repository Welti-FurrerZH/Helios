#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Wms.Clients;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Clients;

/// <summary>
/// <c>AddWmsMasterData()</c> meldet alle Dienste des Stammdaten-Servers an; mit dem, was <c>AddWmsFoundation()</c> (WK) und
/// der Host bereitstellen (hier Ersatz), lassen sie sich je Anfrage auflösen (Paket WS, Nachbesserung).
/// </summary>
public sealed class WmsMasterDataRegistrationTests
{
    private static ServiceProvider Provider()
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant));
        services.AddScoped(_ => Substitute.For<IWmsClientRepository>());
        services.AddScoped(_ => Substitute.For<IWmsItemRepository>());
        services.AddScoped(_ => Substitute.For<IWmsPriceModelRepository>());
        services.AddScoped(_ => Substitute.For<IWmsUserSettingRepository>());
        services.AddScoped(_ => Substitute.For<IWmsFileStore>());
        services.AddScoped(_ => Substitute.For<IWmsOrderGateway>());
        services.AddScoped(_ => Substitute.For<IWarehouseNames>());
        services.AddScoped(_ => Substitute.For<ICurrentUser>());
        services.AddSingleton(WmsSettings.Default);

        services.AddWmsMasterData();

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    [Fact]
    public void All_ports_of_the_master_data_server_resolve_per_request()
    {
        using var provider = Provider();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        services.GetRequiredService<IWmsClientReadStore>().Should().NotBeNull();
        services.GetRequiredService<IWmsItemReadStore>().Should().NotBeNull();
        services.GetRequiredService<IWmsPricingStore>().Should().NotBeNull();
        services.GetRequiredService<IWmsClientDirectory>().Should().BeOfType<WmsClientDirectory>();
        services.GetRequiredService<IWmsUserSettings>().Should().BeOfType<WmsUserSettings>();
        services.GetRequiredService<IWmsPriceCalculator>().Should().BeOfType<WmsPriceCalculator>();
        services.GetRequiredService<IWmsItemCatalog>().Should().BeSameAs(services.GetRequiredService<WmsItemCatalog>(), "Katalog und Port teilen eine Instanz je Anfrage");
    }

    [Fact]
    public void Registration_is_scoped_and_leaves_earlier_registrations_alone()
    {
        var services = new ServiceCollection();
        var own = Substitute.For<IWmsPriceCalculator>();
        services.AddSingleton(own);

        services.AddWmsMasterData();
        services.AddWmsMasterData();

        services.Where(descriptor => descriptor.ServiceType == typeof(IWmsPriceCalculator)).Should().ContainSingle()
            .Which.ImplementationInstance.Should().BeSameAs(own);
        services.Where(descriptor => descriptor.ServiceType == typeof(IWmsItemCatalog)).Should().ContainSingle()
            .Which.Lifetime.Should().Be(ServiceLifetime.Scoped);
        services.Where(descriptor => descriptor.ServiceType == typeof(IWmsClientReadStore)).Should().ContainSingle()
            .Which.Lifetime.Should().Be(ServiceLifetime.Scoped);
    }
}
#endif
