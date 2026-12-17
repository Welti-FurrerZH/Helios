#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>
/// Abfragen der Portaldaten (<c>wms_order_portal_data</c>, Paket WAP) als SQL-Text ohne Datenbank: Mandant, Lagerkunde,
/// gelöschte Zeilen, Index-Spalten, Textfilter mit Escape, begrenzt; Modell mit eindeutigem Schlüssel je Auftrag.
/// </summary>
public sealed class PortalIntakeStoreQueryTests
{
    private static readonly WmsPortalOrderFilter NoFilter = new(null, null, null, null, null, null, null, null, null, null, null, null);

    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    [Fact]
    public void Model_has_one_row_per_order_and_client_indexes()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var entity = context.Model.FindEntityType(typeof(WmsOrderPortalData))!;

        entity.GetTableName().Should().Be("wms_order_portal_data");
        entity.GetSchema().Should().Be("warehouse");
        entity.GetIndexes().Should().Contain(index => index.IsUnique
            && index.Properties.Select(property => property.Name).SequenceEqual(new[] { "TenantId", "OrderId" }));
        entity.GetIndexes().Select(index => string.Join(",", index.Properties.Select(property => property.Name)))
            .Should().Contain(["TenantId,ClientId,Title", "TenantId,ClientId,ExecutionDate", "TenantId,ClientId,OrderNumber", "TenantId,ClientId,CostCenter"]);
        entity.FindProperty(nameof(WmsOrderPortalData.AddressesJson))!.GetColumnName().Should().Be("addresses");
        entity.FindProperty(nameof(WmsOrderPortalData.AddressesJson))!.GetColumnType().Should().Be("jsonb");
        entity.FindProperty(nameof(WmsOrderPortalData.CostCenter))!.GetMaxLength().Should().Be(WmsPortalOrderLimits.ShortTextMaxLength);
    }

    [Fact]
    public void Search_runs_within_tenant_and_client_with_escaped_contains_and_bounded_page()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var filter = NoFilter with { Title = "50%_Rabatt", CostCenter = "KST", OrderNumber = "2612345", ExecutionDate = new DateOnly(2026, 12, 21) };

        var query = WmsOrderPortalDataStore.SearchQuery(context.Set<WmsOrderPortalData>(), context.Set<WmsOrder>(), WmsClientId.New(), filter);
        var sql = WmsOrderPortalDataStore.Sorted(query, WmsPortalOrderSort.ExecutionDate, true).Skip(50).Take(WmsPortalOrderLimits.MaxPageSize).ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_order_portal_data");
        sql.Should().Contain("INNER JOIN (").And.Contain("FROM warehouse.wms_orders");
        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("client_id = @");
        Where(sql).Should().Contain("is_deleted");
        Where(sql).Should().Contain("order_number = @");
        Where(sql).Should().Contain("execution_date = @");
        Where(sql).Should().Contain("ILIKE");
        sql.Should().Contain("ORDER BY");
        sql.Should().Contain("execution_date DESC");
        sql.Should().Contain("LIMIT @").And.Contain("OFFSET @");
        WmsOrderPortalDataStore.Pattern("50%_Rabatt").Should().Be("%50\\%\\_Rabatt%");
        WmsOrderPortalDataStore.Pattern("  ").Should().BeNull();
    }

    [Fact]
    public void Non_numeric_order_number_finds_nothing()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsOrderPortalDataStore.SearchQuery(context.Set<WmsOrderPortalData>(), context.Set<WmsOrder>(), WmsClientId.New(), NoFilter with { OrderNumber = "abc" })
            .ToQueryString();

        Where(sql).Should().Contain("order_number < 0");
    }

    [Fact]
    public void One_entry_by_order_and_client()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsOrderPortalDataStore.EntryQuery(context.Set<WmsOrderPortalData>(), context.Set<WmsOrder>(), WmsClientId.New(), Guid.NewGuid()).ToQueryString();

        Where(sql).Should().Contain("order_id = @");
        Where(sql).Should().Contain("client_id = @");
        Where(sql).Should().Contain("tenant_id = @");
    }

    [Fact]
    public void Lines_and_attachments_by_ids_are_bounded()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var lines = WmsOrderPortalDataStore.LinesQuery(context.Set<WmsOrderLine>(), context.Set<WmsItem>(), [Guid.NewGuid()])
            .Take(WmsPortalOrderLimits.MaxListLines)
            .ToQueryString();
        var attachments = WmsOrderPortalDataStore.AttachmentsQuery(context.Set<WmsTaskDocument>(), context.Set<WmsFile>(), [Guid.NewGuid()])
            .Take(WmsPortalOrderLimits.MaxListDocuments)
            .ToQueryString();

        lines.Should().Contain("FROM warehouse.wms_order_lines");
        Where(lines).Should().Contain("task_id = ANY (@");
        lines.Should().Contain("LIMIT @");
        attachments.Should().Contain("FROM warehouse.wms_task_documents");
        Where(attachments).Should().Contain("order_id = ANY (@");
        Where(attachments).Should().Contain("kind = 2");
        attachments.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Status_candidates_are_narrow_sorted_and_bounded()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var query = WmsOrderPortalDataStore.SearchQuery(context.Set<WmsOrderPortalData>(), context.Set<WmsOrder>(), WmsClientId.New(), NoFilter with { Title = "Kunst" });

        var sql = WmsOrderPortalDataStore.CandidatesQuery(query, WmsPortalOrderSort.OrderNumber, true, WmsPortalOrderLimits.MaxStatusScan).ToQueryString();

        Where(sql).Should().Contain("client_id = @");
        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("ILIKE");
        sql.Should().Contain("order_number DESC");
        sql.Should().Contain("LIMIT @");
        sql.Should().NotContain("addresses", "die Kandidaten lesen nur Auftrag, Etappe und Status");
        sql.Should().NotContain("remarks");
    }

    [Fact]
    public void Entries_by_ids_run_within_tenant_and_client()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsOrderPortalDataStore.EntriesQuery(context.Set<WmsOrderPortalData>(), context.Set<WmsOrder>(), WmsClientId.New(), [Guid.NewGuid()]).ToQueryString();

        Where(sql).Should().Contain("order_id = ANY (@");
        Where(sql).Should().Contain("client_id = @");
        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("is_deleted");
    }

    [Fact]
    public void Attachment_keys_read_name_and_hash_of_one_order_without_the_content()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsOrderPortalDataStore.AttachmentKeysQuery(context.Set<WmsTaskDocument>(), context.Set<WmsFile>(), Guid.NewGuid())
            .Take(WmsPortalOrderLimits.MaxDocumentsPerOrder + 1)
            .ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_task_documents");
        sql.Should().Contain("LEFT JOIN").And.Contain("sha256");
        sql.Should().NotContain(".content", "der Inhalt (bis 20 MB) wird nicht gelesen");
        Where(sql).Should().Contain("order_id = @");
        Where(sql).Should().Contain("kind = 2");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Cost_centers_are_distinct_sorted_and_bounded()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsOrderPortalDataStore.CostCentersQuery(context.Set<WmsOrderPortalData>(), context.Set<WmsOrder>(), WmsClientId.New())
            .Take(WmsPortalOrderLimits.MaxCostCenters)
            .ToQueryString();

        sql.Should().Contain("DISTINCT");
        Where(sql).Should().Contain("client_id = @");
        Where(sql).Should().Contain("cost_center <> ''");
        sql.Should().Contain("ORDER BY");
        sql.Should().Contain("LIMIT @");
    }
}
#endif
