#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Wms.Clients;
using Helios.Modules.Warehouse.Infrastructure.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Catalog;

/// <summary>
/// Lesesicht des Adressbuchs ohne Datenbank (WR-P23, WR-P27, S8) und Registrierung der Stammdaten-Schnittstelle (Paket WP3).
/// </summary>
public sealed class PortalCatalogInfrastructureTests
{
    private static readonly Guid ClientId = Guid.Parse("0190b000-0000-7000-8000-0000000000c1");

    private static string Sql(IQueryable query) => query.ToQueryString().ToLowerInvariant();

    private static PortalAddressData Data(string name) =>
        new(null, string.Empty, name, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, "8001", "Zürich", null,
            string.Empty, string.Empty, string.Empty, string.Empty);

    [Fact]
    public void Address_search_is_bounded_to_the_client_and_passes_the_texts_as_parameters()
    {
        // S8: das Original setzt die Suchtexte in dynamisches SQL ein (usp_WEBAPI_ADDR_GetAddress).
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var filtered = PortalAddressReadStore.FilterQuery(
            context.Set<PortalAddress>(), ClientId, new PortalAddressFilter("50%", "Bahnhof_", "80'; --", "Zürich"));
        var sql = Sql(PortalAddressReadStore.PageQuery(filtered, 100, 5000));

        sql.Should().Contain("wms_portal_addresses").And.Contain("wms_client_id").And.Contain("tenant_id")
            .And.Contain("ilike").And.Contain("escape").And.Contain("order by").And.Contain("limit").And.Contain("offset");
        // ToQueryString() nennt die Werte der Parameter in Kommentarzeilen; die Abfrage selbst darf sie nicht enthalten.
        var statement = string.Join('\n', sql.Split('\n').Where(line => !line.TrimStart().StartsWith("--", StringComparison.Ordinal)));
        statement.Should().Contain("@__name").And.NotContain("50%").And.NotContain("bahnhof").And.NotContain("80'");
    }

    [Fact]
    public void Address_search_without_texts_filters_only_the_client()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var sql = Sql(PortalAddressReadStore.FilterQuery(context.Set<PortalAddress>(), ClientId, new PortalAddressFilter(null, " ", null, null)));

        sql.Should().Contain("wms_client_id").And.NotContain("ilike");
    }

    [Fact]
    public void Address_lookup_needs_id_and_client()
    {
        // WR-P23: eine fremde Id findet nichts.
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var sql = Sql(PortalAddressReadStore.FindQuery(context.Set<PortalAddress>(), ClientId, Guid.Parse("0190b000-0000-7000-8000-0000000000f1")));

        sql.Should().Contain("wms_portal_addresses").And.Contain("wms_client_id").And.Contain("tenant_id");
    }

    [Fact]
    public void Address_search_and_lookup_leave_out_inactive_addresses()
    {
        // Inaktiv sind die im Altsystem gelöschten Adressen (Übernahme WP6); das Original zeigt nur dbStatus <> 'D'
        // (usp_WEBAPI_ADDR_GetAddress.sql:71).
        var active = PortalAddress.Create(ClientId, 1, Data("Aktiv AG"));
        var inactive = PortalAddress.Create(ClientId, 2, Data("Gelöscht AG"));
        inactive.Deactivate();
        var foreign = PortalAddress.Create(Guid.Parse("0190b000-0000-7000-8000-0000000000c2"), 1, Data("Fremd AG"));
        var addresses = new[] { active, inactive, foreign }.AsQueryable();

        var found = PortalAddressReadStore.FilterQuery(addresses, ClientId, new PortalAddressFilter(null, null, null, null)).ToList();

        found.Should().ContainSingle().Which.Should().BeSameAs(active);
        PortalAddressReadStore.FindQuery(addresses, ClientId, active.Id.Value).Should().ContainSingle();
        PortalAddressReadStore.FindQuery(addresses, ClientId, inactive.Id.Value).Should().BeEmpty();
        PortalAddressReadStore.FindQuery(addresses, ClientId, foreign.Id.Value).Should().BeEmpty();

        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        Sql(PortalAddressReadStore.FilterQuery(context.Set<PortalAddress>(), ClientId, new PortalAddressFilter("Muster", null, null, null)))
            .Should().Contain("is_active");
        Sql(PortalAddressReadStore.FindQuery(context.Set<PortalAddress>(), ClientId, active.Id.Value)).Should().Contain("is_active");
    }

    [Fact]
    public void Read_store_and_all_handlers_resolve_per_request()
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
        services.AddScoped(_ => Substitute.For<ITenantContext>());
        services.AddSingleton(Substitute.For<IDateTimeProvider>());
        services.AddSingleton(WmsSettings.Default);
        services.AddWmsMasterData();
        services.AddWmsPortalFoundation();
        services.AddWmsPortalCatalog();
        Type[] handlers =
        [
            typeof(SearchPortalAddressesHandler), typeof(GetPortalAddressHandler), typeof(CreatePortalAddressHandler),
            typeof(UpdatePortalAddressHandler), typeof(ListPortalCountriesHandler), typeof(ListPortalTypesHandler),
            typeof(SearchPortalItemsHandler), typeof(GetPortalItemHandler), typeof(SavePortalItemHandler),
            typeof(AddPortalItemPictureHandler), typeof(RemovePortalItemPictureHandler), typeof(OpenPortalItemPictureHandler),
            typeof(ListPortalItemGroupsHandler), typeof(SavePortalItemGroupHandler), typeof(ListPortalItemCategoriesHandler),
            typeof(SavePortalItemCategoryHandler), typeof(ListPortalManufacturersHandler), typeof(SavePortalManufacturerHandler),
            typeof(CalculatePortalPricesHandler),
        ];
        foreach (var handler in handlers)
        {
            services.AddScoped(handler);
        }

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IPortalAddressReadStore>().Should().BeOfType<PortalAddressReadStore>();
        handlers.Select(handler => scope.ServiceProvider.GetRequiredService(handler)).Should().OnlyContain(instance => instance != null);
    }
}
#endif
