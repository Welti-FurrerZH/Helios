#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Wms.History;
using Helios.Modules.Warehouse.Infrastructure.Wms.Orders;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>Leser der Lageraufträge als SQL-Text ohne Datenbank: Mandant, gelöschte Aufträge, Index-Spalten, begrenzt.</summary>
public sealed class WmsOrderReaderQueryTests
{
    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    [Fact]
    public void Task_parts_by_task_ids_with_order_and_client()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsOrderReader.TaskPartsQuery(context.Set<WmsTask>(), context.Set<WmsOrder>(), context.Set<WmsClient>(), [Guid.NewGuid()]).ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_tasks");
        sql.Should().Contain("warehouse.wms_orders");
        sql.Should().Contain("warehouse.wms_clients");
        Where(sql).Should().Contain("task_id = ANY (@");
        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("is_deleted");
    }

    [Fact]
    public void Lines_of_a_task_and_direction_in_sequence()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsOrderReader.LinesQuery(context.Set<WmsOrderLine>(), context.Set<WmsOrder>(), context.Set<WmsItem>(), Guid.NewGuid(), WmsDirection.Receipt)
            .Take(WmsOrderLimits.MaxLinesPerTask)
            .ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_order_lines");
        sql.Should().Contain("LEFT JOIN");
        Where(sql).Should().Contain("task_id = @");
        Where(sql).Should().Contain("line_type_number = @");
        sql.Should().Contain("ORDER BY");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Open_tasks_of_clients_are_free_open_and_bounded()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsOrderReader.OpenTasksQuery(context.Set<WmsTask>(), context.Set<WmsOrder>(), context.Set<WmsOrderLine>(), [WmsClientId.New()], WmsDirection.Issue)
            .Take(WmsOrderLimits.MaxOpenTasks)
            .ToQueryString();

        sql.Should().Contain(".order_id");
        Where(sql).Should().Contain("client_id = ANY (@");
        Where(sql).Should().Contain("locked_by_user_id IS NULL");
        Where(sql).Should().Contain("closed_at IS NULL");
        Where(sql).Should().Contain("EXISTS");
        Where(sql).Should().Contain("processing_state < 25");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Clients_of_an_order_group_match_without_case_and_without_wildcards()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsOrderReader.ClientsByOrderGroupQuery(context.Set<WmsClient>(), " ZH ").Take(WmsOrderLimits.MaxClientsPerGroup).ToQueryString();

        Where(sql).Should().Contain("order_group ILIKE @");
        Where(sql).Should().Contain("is_active");
        Where(sql).Should().Contain("tenant_id = @");
        sql.Should().Contain("LIMIT @");
        WmsOrderReader.EscapeLike("I_T%\\").Should().Be("I\\_T\\%\\\\");
    }

    [Fact]
    public void Documents_of_an_order_read_type_and_size_but_never_the_content()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsOrderReader.DocumentsQuery(context.Set<WmsTaskDocument>(), context.Set<WmsFile>(), Guid.NewGuid())
            .Take(WmsTaskDocumentStore.MaxListed)
            .ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_task_documents");
        sql.Should().Contain("warehouse.wms_files");
        sql.Should().Contain("content_type").And.Contain("size_bytes");
        sql.Should().NotMatchRegex(@"\w+\.content(?!_)", "der Inhalt (bis 20 MB je Datei) wird nicht gelesen");
        Where(sql).Should().Contain("order_id = @");
        Where(sql).Should().Contain("tenant_id = @");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Locked_tasks_by_user_and_orders_of_client()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var locked = WmsOrderReader.LockedTaskIdsQuery(context.Set<WmsTask>(), context.Set<WmsOrder>(), Guid.NewGuid()).Take(10).ToQueryString();
        var orders = WmsOrderReader.OrderIdsQuery(context.Set<WmsOrder>(), Guid.NewGuid()).Take(10).ToQueryString();

        Where(locked).Should().Contain("locked_by_user_id = @");
        Where(orders).Should().Contain("client_id = @");
        Where(orders).Should().Contain("tenant_id = @");
        orders.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Stock_for_hints_by_items_with_quantity()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsOrderReader.StockQuery(context.Set<StockBalance>(), [Guid.NewGuid()]).Take(WmsOrderLimits.MaxStockRows).ToQueryString();

        Where(sql).Should().Contain("item_id = ANY (@");
        Where(sql).Should().Contain("quantity > 0");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Registration_adds_the_order_services_once()
    {
        var services = new ServiceCollection();
        services.AddWmsOrders();
        services.AddWmsOrders();

        services.Count(descriptor => descriptor.ServiceType == typeof(IWmsDeviceOrders)).Should().Be(1);
        services.Count(descriptor => descriptor.ServiceType == typeof(IWmsTaskDirectory)).Should().Be(1);
        services.Count(descriptor => descriptor.ServiceType == typeof(IWmsOrderReader)).Should().Be(1);
        services.Count(descriptor => descriptor.ServiceType == typeof(IWmsIntervalJob)).Should().Be(1);
    }
}
#endif
