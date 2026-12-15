#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Tracking;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Tests.Wms.Tracking.Persistence;

/// <summary>
/// Abfragen des Trackings als SQL-Text ohne Datenbank: übersetzbar, begrenzt, auf den Mandanten eingeschränkt, Eingaben als
/// Parameter, zurückgenommene Einträge ausgeschlossen.
/// </summary>
public sealed class WmsTrackingQueryTests
{
    private static readonly Guid SomeTask = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a00000000a1");
    private static readonly Guid[] Ids = [Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a00000000e1"), Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a00000000e2")];

    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    private static IQueryable<WmsTrackingEntry> Entries(DbContext context) => context.Set<WmsTrackingEntry>();

    [Fact]
    public void Eintraege_einer_Etappe_begrenzt_und_sortiert()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var active = WmsTrackingRepository.ByTask(Entries(context), SomeTask, includeCancelled: false).ToQueryString();
        var all = WmsTrackingRepository.ByTask(Entries(context), SomeTask, includeCancelled: true).ToQueryString();

        active.Should().Contain("FROM warehouse.wms_tracking_entries");
        Where(active).Should().Contain("task_id = @");
        Where(active).Should().Contain("tenant_id = @");
        Where(active).Should().Contain("is_cancelled");
        active.Should().Contain("ORDER BY");
        active.Should().Contain("LIMIT @");
        Where(all).Should().NotContain("is_cancelled");
    }

    [Fact]
    public void Eintraege_einer_Erfassung_begrenzt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsTrackingRepository.ByOperation(Entries(context), SomeTask).ToQueryString();

        Where(sql).Should().Contain("operation_id = @");
        Where(sql).Should().Contain("tenant_id = @");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Vorhandene_Grundstufen_ueber_Seriennummern_und_Artikel()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var serials = WmsTrackingJournal.ExistingSerials(Entries(context), SomeTask, 30, Ids).ToQueryString();
        var items = WmsTrackingJournal.ExistingQuantities(Entries(context), SomeTask, 30, Ids).ToQueryString();
        var bookedSerials = WmsTrackingJournal.BookedSerials(Entries(context), SomeTask, 20, Ids).ToQueryString();
        var bookedItems = WmsTrackingJournal.BookedQuantities(Entries(context), SomeTask, 20, Ids).ToQueryString();

        foreach (var sql in new[] { serials, items, bookedSerials, bookedItems })
        {
            Where(sql).Should().Contain("task_id = @");
            Where(sql).Should().Contain("stage = @");
            Where(sql).Should().Contain("is_cancelled");
            Where(sql).Should().Contain("tenant_id = @");
            sql.Should().Contain("LIMIT @");
        }

        Where(serials).Should().Contain("serial_number_id = ANY (@");
        Where(items).Should().Contain("item_id = ANY (@");
        Where(items).Should().Contain("serial_number_id IS NULL");
        Where(bookedSerials).Should().Contain("source = 1");
        Where(bookedItems).Should().Contain("source = 1");
    }

    [Fact]
    public void Einlagerung_mit_Stufen_21_bis_29()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsTrackingReader.InboundTracking(Entries(context), SomeTask).ToQueryString();

        Where(sql).Should().Contain("direction = 1");
        Where(sql).Should().Contain("stage > 20");
        Where(sql).Should().Contain("stage <= 29");
        Where(sql).Should().Contain("is_cancelled");
        Where(sql).Should().Contain("tenant_id = @");
    }

    [Fact]
    public void Letzte_Stufe_je_Seriennummer_eine_Zeile_je_Seriennummer()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsTrackingReader.LastStages(Entries(context), Ids).ToQueryString();

        sql.Should().Contain("serial_number_id = ANY (@");
        sql.Should().Contain("is_cancelled");
        sql.Should().Contain("tenant_id = @");
        sql.Should().Contain("ORDER BY");
        sql.Should().Contain("recorded_at DESC");
    }

    [Fact]
    public void Summen_je_Etappe_Richtung_und_Stufe()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsTrackingReader.StageTotals(Entries(context), Ids).ToQueryString();

        sql.Should().Contain("GROUP BY");
        sql.Should().Contain("sum(");
        Where(sql).Should().Contain("task_id = ANY (@");
        Where(sql).Should().Contain("is_cancelled");
        Where(sql).Should().Contain("tenant_id = @");
    }
}
#endif
