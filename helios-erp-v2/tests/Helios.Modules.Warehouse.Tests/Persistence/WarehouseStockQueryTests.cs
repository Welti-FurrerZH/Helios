#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Occupancy;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Modules.Warehouse.Tests.Domain;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Tests.Persistence;

/// <summary>
/// Abfragen des Lagerkerns als SQL-Text ohne Datenbank: Sie lassen sich übersetzen, sind begrenzt,
/// schränken den Mandanten ein und setzen Eingaben als Parameter (F-L21).
/// </summary>
public sealed class WarehouseStockQueryTests
{
    private static readonly DateOnly Day = new(2026, 11, 30);

    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    [Fact]
    public void Der_Baum_ist_eine_begrenzte_Abfrage_mit_Freigaben_ohne_geloeschte()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WarehouseTreeReader.Query(context).ToQueryString();

        sql.Should().Contain("FROM warehouse.storage_locations");
        sql.Should().Contain("warehouse.storage_location_shares");
        sql.Should().Contain("LIMIT @");
        sql.Should().Contain("xmin");
        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("is_deleted");
    }

    [Fact]
    public void Journal_mit_allen_Filtern_ueber_Parameter_und_eine_Seite()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var filter = new StockMovementFilter(
            Day,
            Day.AddDays(30),
            StockMovementKind.Transfer,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            [StorageLocationId.New(), StorageLocationId.New()]);

        var query = StockJournalReader.ApplyFilter(context.Set<StockMovement>().AsNoTracking(), filter);
        var where = Where(query.ToQueryString());
        var page = StockJournalReader.Page(query, 100, 50).ToQueryString();

        where.Should().Contain("value_date >= @");
        where.Should().Contain("value_date <= @");
        where.Should().Contain("kind = @");
        where.Should().Contain("item_id = @");
        where.Should().Contain("customer_id = @");
        where.Should().Contain("order_id = @");
        where.Should().Contain("task_id = @");
        where.Should().Contain("from_location_id");
        where.Should().Contain("to_location_id");
        where.Should().Contain("tenant_id = @");
        page.Should().Contain("ORDER BY");
        page.Should().Contain("LIMIT @");
        page.Should().Contain("OFFSET @");
    }

    public static TheoryData<string, StockMovementFilter> UnboundedFilters => new()
    {
        { "ohne Filter", Filter() },
        { "nur Valuta ab", Filter(from: Day) },
        { "nur Valuta bis", Filter(to: Day) },
        { "Ende vor Beginn", Filter(from: Day, to: Day.AddDays(-1)) },
        { "367 Tage", Filter(from: new DateOnly(2024, 1, 1), to: new DateOnly(2025, 1, 1)) },
        { "nur Kunde", Filter(customerId: Guid.NewGuid()) },
        { "nur Etappe ohne Auftrag", Filter(taskId: Guid.NewGuid()) },
        { "nur Orte", Filter(locationIds: [StorageLocationId.New()]) },
    };

    [Theory]
    [MemberData(nameof(UnboundedFilters))]
    public void Journal_ohne_Artikel_und_Auftrag_braucht_einen_Zeitraum_von_hoechstens_MaxListRangeDays(string fall, StockMovementFilter filter)
    {
        var ensure = () => StockJournalReader.EnsureBounded(filter, WarehouseSettings.Default.MaxListRangeDays);

        ensure.Should().Throw<BusinessRuleViolationException>(fall).Which.Rule.Should().Be(WarehouseRuleNames.ListRangeInvalid);
    }

    [Fact]
    public void Journal_mit_Artikel_Auftrag_oder_Zeitraum_bis_zur_Grenze_ist_eingegrenzt()
    {
        var limit = WarehouseSettings.Default.MaxListRangeDays;

        foreach (var filter in new[]
        {
            Filter(itemId: Guid.NewGuid()),
            Filter(orderId: Guid.NewGuid()),
            Filter(orderId: Guid.NewGuid(), taskId: Guid.NewGuid()),
            Filter(from: new DateOnly(2024, 1, 1), to: new DateOnly(2024, 12, 31)),
            Filter(from: Day, to: Day, customerId: Guid.NewGuid()),
        })
        {
            var ensure = () => StockJournalReader.EnsureBounded(filter, limit);
            ensure.Should().NotThrow(filter.ToString());
        }
    }

    [Fact]
    public async Task Die_Suche_im_Journal_prueft_den_Zeitraum_vor_der_Abfrage_mit_der_Einstellung()
    {
        await using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var reader = new StockJournalReader(context, WarehouseSettings.Default with { MaxListRangeDays = 31 });

        var whole = () => reader.SearchAsync(Filter(), 0, 100);
        var month = () => reader.SearchAsync(Filter(from: Day, to: Day.AddDays(31)), 0, 100);

        (await whole.Should().ThrowAsync<BusinessRuleViolationException>()).Which.Rule.Should().Be(WarehouseRuleNames.ListRangeInvalid);
        (await month.Should().ThrowAsync<BusinessRuleViolationException>()).Which.Message.Should().Contain("31 Tagen");
    }

    [Fact]
    public void Journal_lehnt_mehr_als_500_Orte_je_Abfrage_ab()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var filter = new StockMovementFilter(null, null, null, null, null, null, null, [.. Enumerable.Range(0, 501).Select(_ => StorageLocationId.New())]);

        var apply = () => StockJournalReader.ApplyFilter(context.Set<StockMovement>(), filter);

        apply.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Bewegungen_nach_dem_Stichtag_sind_begrenzt_und_ueber_den_Artikelindex()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var movements = context.Set<StockMovement>().AsNoTracking();

        var withItems = StockJournalReader.DeltaQuery(movements, Day, [Guid.NewGuid(), Guid.NewGuid()]).ToQueryString();
        var all = StockJournalReader.DeltaQuery(movements, Day, null).ToQueryString();

        Where(withItems).Should().Contain("item_id = ANY (@");
        Where(withItems).Should().Contain("value_date > @");
        withItems.Should().Contain("LIMIT @");
        all.Should().NotContain("ANY (");
        all.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Summe_des_Journals_je_Artikel_ohne_Umlagerungen_F_L34()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = StockJournalReader.TotalsQuery(context.Set<StockMovement>().AsNoTracking(), [Guid.NewGuid()]).ToQueryString();

        sql.Should().Contain("GROUP BY");
        sql.ToLowerInvariant().Should().Contain("sum(");
        sql.Should().Contain("CASE");
        Where(sql).Should().Contain("item_id = ANY (@");
        Where(sql).Should().MatchRegex(@"kind IN \(1, 2\)|kind = 1 OR .*kind = 2");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Summe_des_ganzen_Journals_ist_begrenzt_und_liest_nur_Spalten_des_Artikelindex()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = StockJournalReader.TotalsQuery(context.Set<StockMovement>().AsNoTracking(), null).ToQueryString();

        sql.Should().NotContain("ANY (");
        sql.Should().Contain("GROUP BY");
        sql.Should().Contain("ORDER BY");
        sql.Should().Contain("LIMIT @");
        Where(sql).Should().Contain("tenant_id = @");
        foreach (var column in new[] { "value_date", "location_id", "order_id", "booking_id", "text" })
        {
            sql.Should().NotContain(column, "Mandant, Artikel, Art und Menge stehen im Index (tenant_id, item_id, value_date) mit kind, quantity");
        }

        StockJournalReader.MaxTotalsItems.Should().Be(50_000);
    }

    [Fact]
    public void Kinder_eines_Orts_ohne_Verfolgung_begrenzt_ueber_den_Elternindex()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var query = StorageLocationRepository.ChildrenQuery(context.Set<StorageLocation>(), StorageLocationId.New());
        var sql = query.ToQueryString();

        query.Expression.ToString().Should().Contain("AsNoTracking", "der Vertrag liefert die Kinder nicht verfolgt");
        Where(sql).Should().Contain("parent_id = @");
        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("is_deleted");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Kinder_eines_Orts_nach_Bezeichnung_wie_im_Baum_R_L09()
    {
        var (_, _, rack, bin) = WarehouseSamples.Chain();
        var binB = WarehouseSamples.Child(rack, StorageLocationKind.Bin, "Fach B");
        var binA = WarehouseSamples.Child(rack, StorageLocationKind.Bin, "fach a");
        var bonded = WarehouseSamples.Child(rack, StorageLocationKind.Bin, "Fach A", isBonded: true);
        var later = WarehouseSamples.Child(bin, StorageLocationKind.Container, "Aaa", number: "C-200");
        var earlier = WarehouseSamples.Child(bin, StorageLocationKind.Container, "Zzz", number: "C-100");
        var liftvan = WarehouseSamples.Child(bin, StorageLocationKind.Liftvan, "Bbb", number: "L-1");

        StorageLocationRepository.SortByLabel([binB, bonded, binA]).Should().Equal(
            [binA, bonded, binB],
            "ohne Gross/Klein; «Fach A (OZL)» nach «fach a»");
        StorageLocationRepository.SortByLabel([liftvan, later, earlier]).Should().Equal(
            [earlier, later, liftvan],
            "Container und Liftvan stehen mit ihrer Nummer im Baum, nicht mit dem Text");
    }

    [Fact]
    public void Belegungen_eines_Orts_ueber_den_Ortsindex_mit_einer_Zeile_mehr_als_erlaubt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = LocationOccupancyRepository.AtLocationQuery(context.Set<LocationOccupancy>(), StorageLocationId.New()).ToQueryString();

        Where(sql).Should().Contain("location_id = @");
        Where(sql).Should().Contain("tenant_id = @");
        sql.Should().Contain("LIMIT @");
    }

    private static StockMovementFilter Filter(
        DateOnly? from = null,
        DateOnly? to = null,
        Guid? itemId = null,
        Guid? customerId = null,
        Guid? orderId = null,
        Guid? taskId = null,
        IReadOnlyCollection<StorageLocationId>? locationIds = null) =>
        new(from, to, null, itemId, customerId, orderId, taskId, locationIds);

    [Fact]
    public void Suche_der_Inventur_setzt_den_Namen_als_Parameter_F_L21()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = InventoryRunRepository.SearchQuery(
            context.Set<InventoryRun>().AsNoTracking(),
            new InventorySearch(Guid.NewGuid(), " O'Brien 50% ", Day, InventoryStatus.Compressed)).ToQueryString();
        var where = Where(sql);

        where.Should().Contain("ILIKE @");
        where.Should().Contain("ESCAPE");
        where.Should().NotContain("Brien", "im Original brach ein Hochkomma die Suche, weil der Text eingesetzt wurde");
        where.Should().Contain("department_id = @");
        where.Should().Contain("inventory_date = @");
        where.Should().Contain("status = @");
        where.Should().Contain("is_deleted");

        var all = InventoryRunRepository.SearchQuery(context.Set<InventoryRun>().AsNoTracking(), new InventorySearch(null, null, null, null)).ToQueryString();
        Where(all).Should().NotContain("department_id", "ohne Bereich (Administrator) alle; im Original fand «alle» nichts");
    }

    [Fact]
    public void Container_Suche_in_Nummer_und_Bezeichnung_mit_maskierten_Platzhaltern()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var locations = context.Set<StorageLocation>().AsNoTracking();

        var sql = StorageLocationRepository.ContainersQuery(locations, StorageLocationKind.Container, "C_1").ToQueryString();
        var plain = StorageLocationRepository.ContainersQuery(locations, StorageLocationKind.Liftvan, "  ").ToQueryString();

        Where(sql).Should().Contain("number ILIKE @");
        Where(sql).Should().Contain("name ILIKE @");
        Where(sql).Should().Contain("kind = @");
        plain.Should().NotContain("ILIKE");
        StorageLocationRepository.EscapeLike(@"50%_a\b").Should().Be(@"50\%\_a\\b");
    }

    [Fact]
    public void Abfragen_mit_vielen_Ids_uebersetzen_sich_zu_ANY()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var locations = StockModelBuilding.InChunks(Enumerable.Range(0, 1001).Select(_ => StorageLocationId.New())).ToList();
        var chunk = locations[0];

        locations.Select(part => part.Length).Should().Equal(500, 500, 1);
        Where(context.Set<StockBalance>().Where(balance => chunk.Contains(balance.LocationId)).ToQueryString()).Should().Contain("location_id = ANY (@");
        Where(context.Set<StorageLocation>().Where(location => chunk.Contains(location.Id)).ToQueryString()).Should().Contain("id = ANY (@");
        Where(context.Set<LocationOccupancy>().Where(occupancy => chunk.Contains(occupancy.LocationId)).ToQueryString()).Should().Contain("location_id = ANY (@");
        StockModelBuilding.InChunks(new[] { chunk[0], chunk[0] }).Single().Should().ContainSingle("ohne Doppel");
    }
}
#endif
