#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Wms.Bookings;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Bookings;

/// <summary>
/// Lesesicht des Buchungsdienstes als SQL-Text ohne Datenbank: Mandant, Index-Spalten, begrenzt (Entwurf 3.13).
/// </summary>
public sealed class WmsBookingReadStoreQueryTests
{
    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    [Fact]
    public void Booking_by_its_key()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsBookingReadStore.BookingQuery(context.Set<WmsBooking>(), Guid.NewGuid()).ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_bookings");
        Where(sql).Should().Contain("booking_id = @");
        Where(sql).Should().Contain("tenant_id = @");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Open_relocations_by_state_items_age_and_user_paged()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var query = WmsBookingReadStore.OpenRelocationsQuery(context.Set<WmsRelocation>(), [Guid.NewGuid()], DateTimeOffset.UnixEpoch, Guid.NewGuid());

        var sql = WmsBookingReadStore.OpenRelocationsPage(query, 50, 50).ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_relocations");
        Where(sql).Should().Contain("state = 1");
        Where(sql).Should().Contain("item_id = ANY (@");
        Where(sql).Should().Contain("started_at <= @");
        Where(sql).Should().Contain("started_by_user_id = @");
        Where(sql).Should().Contain("tenant_id = @");
        sql.Should().Contain("ORDER BY");
        sql.Should().Contain("LIMIT @");
        sql.Should().Contain("OFFSET @");
    }

    [Fact]
    public void Items_of_clients_are_bounded()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsBookingReadStore.ItemsOfClientsQuery(context.Set<WmsItem>(), [WmsClientId.New()]).ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_items");
        Where(sql).Should().Contain("client_id = ANY (@");
        Where(sql).Should().Contain("is_deleted");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Stock_of_a_client_reads_items_then_balances_by_item()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var items = WmsBookingReadStore.ClientItemsQuery(context.Set<WmsItem>(), WmsClientId.New(), null, 100).ToQueryString();
        var balances = WmsBookingReadStore.BalancesOfItemsQuery(context.Set<StockBalance>(), [Guid.NewGuid()], StorageLocationId.New(), 100).ToQueryString();
        var atBin = WmsBookingReadStore.BalancesAtQuery(context.Set<StockBalance>(), StorageLocationId.New(), 100).ToQueryString();

        Where(items).Should().Contain("client_id = @");
        items.Should().Contain("LIMIT @");
        balances.Should().Contain("FROM warehouse.stock_balances");
        Where(balances).Should().Contain("item_id = ANY (@");
        Where(balances).Should().Contain("location_id = @");
        balances.Should().Contain("LIMIT @", "auch die Bestandszeilen der Artikel sind begrenzt (Nachprüfung W5)");
        Where(atBin).Should().Contain("location_id = @");
        atBin.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Serial_counts_and_reservation_are_grouped()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var serials = WmsBookingReadStore.SerialCountQuery(context.Set<SerialNumber>(), [Guid.NewGuid()], [StorageLocationId.New()]).ToQueryString();
        var reserved = WmsBookingReadStore.ReservedQuery(context.Set<WmsOrderLine>(), context.Set<WmsOrder>(), [WmsItemId.New()]).ToQueryString();

        serials.Should().Contain("FROM warehouse.serial_numbers");
        Where(serials).Should().Contain("item_id = ANY (@");
        serials.Should().Contain("GROUP BY");
        reserved.Should().Contain("FROM warehouse.wms_order_lines");
        reserved.Should().Contain("EXISTS");
        Where(reserved).Should().Contain("item_id = ANY (@");
        reserved.Should().Contain("processing_state < 25");
        reserved.Should().Contain("GROUP BY");
    }

    [Fact]
    public void Registration_adds_engine_and_read_store()
    {
        var services = new ServiceCollection();

        services.AddWmsBookings();

        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(IWmsBookingEngine) && descriptor.Lifetime == ServiceLifetime.Scoped);
        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(IWmsBookingReadStore) && descriptor.ImplementationType == typeof(WmsBookingReadStore));
    }
}
#endif
