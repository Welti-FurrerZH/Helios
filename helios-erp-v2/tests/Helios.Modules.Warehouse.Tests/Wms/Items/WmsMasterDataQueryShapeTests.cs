#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Wms.Clients;
using Helios.Modules.Warehouse.Infrastructure.Wms.Items;
using Helios.Modules.Warehouse.Infrastructure.Wms.Pricing;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Items;

/// <summary>
/// Form der SQL-Abfragen des Stammdaten-Servers (Paket WS) ohne Datenbank: begrenzt, je Mandant und Lagerkunde, über die
/// Indizes aus Kern 3.13, Suchtexte als Parameter.
/// </summary>
public sealed class WmsMasterDataQueryShapeTests
{
    private static readonly WmsClientId ClientId = WmsClientId.From(Guid.Parse("7a000000-0000-4000-8000-0000000000c1"));

    private static string Sql(IQueryable query) => query.ToQueryString().ToLowerInvariant();

    [Fact]
    public void Reserved_quantity_sums_open_issue_lines_below_state_25()
    {
        // WR-62: das Original zählt die volle Menge und kennt keinen Lagerkunden (udf_ITEM_GetItemReserved).
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var sql = Sql(WmsStockFigures.ReservedQuery(context.Set<WmsOrderLine>(), context.Set<WmsOrder>(), [WmsItemId.New()]));

        sql.Should().Contain("wms_order_lines").And.Contain("item_id").And.Contain("processing_state < 25")
            .And.Contain("line_type_number = 1").And.Contain("delivered_quantity").And.Contain("wms_orders")
            .And.Contain("tenant_id").And.Contain("group by");
    }

    [Fact]
    public void Stock_sums_balances_of_the_items()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var sql = Sql(WmsStockFigures.StockQuery(context.Set<StockBalance>(), [Guid.NewGuid()]));

        sql.Should().Contain("stock_balances").And.Contain("item_id").And.Contain("sum(").And.Contain("tenant_id");
    }

    [Fact]
    public void Item_search_is_bounded_to_the_client_and_escapes_the_text()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var query = new WmsItemQuery(ClientId.Value, null, "A_", "50%", null, null, null, null, true,
            WmsAvailabilityFilter.None, WmsItemSort.Name, Descending: false);
        var filtered = WmsItemReadStore.FilterQuery(context.Set<WmsItem>(), query, null);
        var sql = Sql(WmsItemReadStore.SortQuery(filtered, context.Set<WmsItemGroup>(), WmsItemSort.Group, descending: true).Take(50));

        sql.Should().Contain("wms_items").And.Contain("client_id").And.Contain("ilike").And.Contain("escape")
            .And.Contain("is_active").And.Contain("limit").And.Contain("wms_item_groups");
        sql.Should().NotContain("50%", "der Suchtext ist ein Parameter");
    }

    [Fact]
    public void Serial_number_search_uses_the_wms_origin()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var sql = Sql(WmsItemReadStore.SerialItemsQuery(context.Set<SerialNumber>(), "SN-1"));

        sql.Should().Contain("serial_numbers").And.Contain("origin = 2").And.Contain("limit");
    }

    [Fact]
    public void Client_search_and_device_list_are_bounded()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var search = Sql(WmsClientReadStore.PageQuery(WmsClientReadStore.SearchQuery(context.Set<WmsClient>(), "4711"), 0, 50));
        var devices = Sql(WmsClientReadStore.DevicesQuery(context.Set<WmsClient>(), 500));
        var open = Sql(WmsClientReadStore.OpenLinesQuery(context.Set<WmsOrder>(), context.Set<WmsOrderLine>(), [WmsItemId.New()]));

        search.Should().Contain("wms_clients").And.Contain("number =").And.Contain("ilike").And.Contain("limit");
        devices.Should().Contain("is_active").And.Contain("abbreviation").And.Contain("limit");
        open.Should().Contain("wms_order_lines").And.Contain("item_id").And.Contain("processing_state < 25");
    }

    [Fact]
    public void Step_cost_lines_are_read_by_task()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var lines = Sql(WmsPricingStore.StepCostLinesQuery(context.Set<WmsOrderLine>(), context.Set<WmsOrder>(), [Guid.NewGuid()]));
        var orders = Sql(WmsPricingStore.OrderIdsQuery(context.Set<WmsOrder>(), ClientId, 1000));
        var categories = Sql(WmsPricingStore.CategoriesQuery(context.Set<WmsItem>(), WarehouseStockModelTests.Tenant, [WmsItemId.New()]));

        lines.Should().Contain("wms_order_lines").And.Contain("task_id").And.Contain("wms_orders").And.Contain("tenant_id");
        orders.Should().Contain("wms_orders").And.Contain("client_id").And.Contain("limit");
        categories.Should().Contain("wms_items").And.Contain("tenant_id");
    }
}
#endif
