#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Wms.Items;
using Helios.Modules.Warehouse.Infrastructure.Wms.Serials;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Modules.Warehouse.Tests.Wms.Locations;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices;

/// <summary>
/// Berichtigungen an Teil 1 für die Fachwahl am Gerät (Abgleich T3): Fachhinweise nur aus Fächern wie der Buchungsweg
/// (<c>WmsBookingPlanner.IsBin</c>), Filter «nur mit Seriennummern» in der Suche der Kundenartikel. Ohne Datenbank.
/// </summary>
public sealed class SourceChoiceLookupTests
{
    private readonly StructureFixture _structure = new();

    private static string Sql(IQueryable query) => query.ToQueryString().ToLowerInvariant();

    private static string Where(string sql) => sql[sql.IndexOf("where", StringComparison.Ordinal)..];

    [Fact]
    public async Task Item_locations_name_only_bins_of_a_warehouse_not_other_places_or_deleted_bins()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var chain = WmsChains.Coded(_structure);
        var deleted = WmsChains.Bin(_structure, chain.Rack, "02-00");
        var item = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 1, 1, 8, 0, 0, TimeSpan.Zero);
        _structure.Stock.Put(chain.Bin, item, 3m, start);
        _structure.Stock.Put(chain.Rack, item, 5m, start.AddDays(1));
        _structure.Stock.Put(chain.Warehouse, item, 2m, start.AddDays(2));
        _structure.Stock.Put(deleted, item, 4m, start.AddDays(3));
        _structure.Store.Remove(deleted);
        var lookup = new WmsScanLookup(
            context,
            new FakeLocationCodes(_structure.Store),
            Substitute.For<IWmsLocationReader>(),
            Substitute.For<IWmsOrderRepository>(),
            _structure.Stock);

        var bins = await lookup.GetItemLocationsAsync(item, CancellationToken.None);

        bins.Should().ContainSingle("vorher zählten Regal und Lagerhaus mit, und das Gerät wies den Artikel als «in mehreren Fächern» ab")
            .Which.Should().Match<WmsItemLocationDto>(bin => bin.LocationId == chain.Bin.Id.Value && bin.Quantity == 3m && bin.LocationCode == "H1-00-R01-01-00");
    }

    [Fact]
    public void Item_search_with_only_serial_items_filters_in_the_query()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var all = new WmsItemQuery(Guid.NewGuid(), null, null, null, Guid.NewGuid(), null, null, null, true, WmsAvailabilityFilter.None, WmsItemSort.Number, false);
        var serials = all with { OnlySerialItems = true };

        var withoutFilter = Where(Sql(WmsItemReadStore.FilterQuery(context.Set<WmsItem>(), all, null)));
        var withFilter = Where(Sql(WmsItemReadStore.FilterQuery(context.Set<WmsItem>(), serials, null)));

        withoutFilter.Should().NotContain("has_serial_numbers");
        withFilter.Should().Contain("has_serial_numbers").And.Contain("client_id").And.Contain("group_id");
    }
}
#endif
