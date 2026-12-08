#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using static Helios.Modules.Warehouse.Tests.Import.WarehouseImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Import;

/// <summary>
/// Die Nachschlage-Abfragen der Übernahme des Lagers (Paket LU) als SQL-Text ohne Datenbank: Mandant, alte
/// Schlüssel als ein Listen-Parameter, Obergrenzen und die Abfrage für die Abnahme von VL-3.
/// </summary>
public sealed class WarehouseImportLookupsSqlTests
{
    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    [Fact]
    public void Bewegungen_eines_Blocks_ueber_Mandant_und_einen_Listen_Parameter()
    {
        using var context = WarehouseStockModelTests.CreateContext(Tenant);

        var sql = WarehouseImportLookups.ExistingMovementsQuery(context, Tenant, [1, 2, 3]).ToQueryString();

        sql.Should().Contain("FROM warehouse.stock_movements");
        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("legacy_id = ANY (@", "die Schlüssel des Blocks gehen als ein Parameter, nicht als Text");
        sql.Should().NotContain("IN (1, 2, 3)");
    }

    [Fact]
    public void Eigene_Bewegungen_sind_alle_ausser_der_Uebernahme()
    {
        using var context = WarehouseStockModelTests.CreateContext(Tenant);

        var sql = WarehouseImportLookups.OwnMovementsQuery(context, Tenant).Take(1).ToQueryString();

        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("origin <> 9");
        sql.Should().Contain("LIMIT @", "höchstens eine Zeile (Take(1); AnyAsync liest ebenso nur eine)");
    }

    [Fact]
    public void Positionen_eines_Blocks_ueber_Mandant_und_alten_Schluessel()
    {
        using var context = CreateOrderContext();

        var sql = WarehouseImportLookups.PositionsQuery(context, Tenant, [700, 701]).ToQueryString();

        sql.Should().Contain("FROM orders.order_positions");
        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("legacy_id = ANY (@");
        sql.Should().Contain("task_id").And.Contain("order_id").And.Contain("is_deleted");
    }

    [Fact]
    public void Inventurlaeufe_begrenzt_mit_geteilten_Abfragen()
    {
        using var context = WarehouseStockModelTests.CreateContext(Tenant);

        var sql = WarehouseImportLookups.TrackedInventoryRunsQuery(context, Tenant).ToQueryString();

        sql.Should().Contain("FROM warehouse.inventory_runs");
        Where(sql).Should().Contain("tenant_id = @");
        sql.Should().Contain("ORDER BY").And.Contain("LIMIT @");
        sql.Should().NotContain("JOIN warehouse.inventory_counts", "Zählungen und Zeilen kommen in eigenen Abfragen");
    }

    [Fact]
    public void Artikel_begrenzt_ueber_Mandant_und_alten_Schluessel()
    {
        using var context = CreateItemContext();

        var sql = WarehouseImportLookups.ItemsQuery(context, Tenant).ToQueryString();

        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("legacy_id IS NOT NULL");
        sql.Should().Contain("ORDER BY").And.Contain("LIMIT @");
    }

    [Fact]
    public void VL_3_zaehlt_Positionen_je_Art_und_Status_an_Etappen_im_Zeitraum()
    {
        using var context = CreateOrderContext();

        var sql = WarehouseImportLookups.BillingCheckQuery(context, Tenant, new DateOnly(2026, 9, 9), new DateOnly(2026, 12, 8)).ToQueryString();

        sql.Should().Contain("orders.order_tasks").And.Contain("orders.order_positions");
        var where = Where(sql);
        where.Should().Contain("tenant_id = @");
        where.Should().Contain("date_from >= @").And.Contain("date_from <= @");
        where.Should().Contain("status").And.Contain("group_type_number").And.Contain("is_warehouse_rent");
        sql.Should().Contain("GROUP BY").And.Contain("count(*)");
    }

    // ----- Aufbau -----

    private static ITenantContext TenantContext()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(Tenant));
        return tenantContext;
    }

    private static OrderDbContext CreateOrderContext() =>
        new(new DbContextOptionsBuilder<OrderDbContext>().UseNpgsql("Host=localhost;Database=helios_model_only").Options, TenantContext());

    private static ItemDbContext CreateItemContext() =>
        new(new DbContextOptionsBuilder<ItemDbContext>().UseNpgsql("Host=localhost;Database=helios_model_only").Options, TenantContext());
}
#endif
