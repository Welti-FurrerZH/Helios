#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using System.Text.RegularExpressions;
using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Wms.Serials;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Tests.Wms.Serials;

/// <summary>
/// Leser der Angleichung an den Bestand (WR-97, C-097) ohne Datenbank: jede Abfrage als SQL-Text begrenzt, mit
/// Mandant und über die Indizes; mehr als 500 Ids oder Zellen je Aufruf werden abgewiesen. Nachprüfung WN: genau die
/// Zellen statt des Kreuzprodukts (offen 2), Zahl in der Datenbank gezählt (offen 1), Sperre je Mandant (offen 3).
/// </summary>
public sealed class WmsSerialAlignReaderTests
{
    private static readonly Guid ItemA = Guid.Parse("0c000000-0000-4000-8000-0000000000a1");
    private static readonly Guid ItemB = Guid.Parse("0c000000-0000-4000-8000-0000000000a2");
    private static readonly Guid BinOne = Guid.Parse("0c000000-0000-4000-8000-0000000000f1");
    private static readonly Guid BinTwo = Guid.Parse("0c000000-0000-4000-8000-0000000000f2");

    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    private static SerialAlignCell[] Cells(int count) =>
        Enumerable.Range(0, count).Select(_ => new SerialAlignCell(Guid.NewGuid(), Guid.NewGuid())).ToArray();

    [Fact]
    public void Abfragen_sind_mit_Mandant_ueber_die_Indizes_und_begrenzt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var cells = Cells(3);

        var items = WmsSerialAlignReader.Items(context, [WmsItemId.New(), WmsItemId.New()]).ToQueryString();
        var balances = WmsSerialAlignReader.Balances(context, cells).ToQueryString();
        var inStock = WmsSerialAlignReader.InStock(context, cells, 11).ToQueryString();
        var counts = WmsSerialAlignReader.InStockCounts(context, cells).ToQueryString();
        var last = WmsSerialAlignReader.LastMovements(context, [SerialNumberId.New(), SerialNumberId.New()]).ToQueryString();

        items.Should().Contain("FROM warehouse.wms_items");
        Where(items).Should().Contain("= ANY (@").And.Contain("tenant_id = @");

        balances.Should().Contain("FROM warehouse.stock_balances");
        Where(balances).Should().Contain("item_id = ANY (@").And.Contain("location_id = ANY (@").And.Contain("tenant_id = @");

        inStock.Should().Contain("FROM warehouse.serial_numbers").And.Contain("ORDER BY").And.Contain("LIMIT @");
        Where(inStock).Should().Contain("item_id = ANY (@").And.Contain("location_id = ANY (@")
            .And.Contain("origin = 2").And.Contain("tenant_id = @");

        counts.Should().Contain("FROM warehouse.serial_numbers").And.Contain("GROUP BY").And.Contain("count(*)");
        Where(counts).Should().Contain("item_id = ANY (@").And.Contain("location_id = ANY (@")
            .And.Contain("origin = 2").And.Contain("tenant_id = @");

        last.Should().Contain("FROM warehouse.serial_number_journal").And.Contain("GROUP BY").And.Contain("max(");
        Where(last).Should().Contain("serial_number_id = ANY (@");
    }

    /// <summary>
    /// Nachprüfung WN, offen 2: Die Abfragen filtern je Kundenartikel seine Fächer, verknüpft mit OR, vor dem
    /// <c>LIMIT</c>; die Zeilen von (A, Fach 2) zählen nicht, wenn nur (A, Fach 1) und (B, Fach 2) gefragt sind.
    /// </summary>
    [Fact]
    public void Abfragen_filtern_genau_die_Zellen_vor_der_Grenze()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        SerialAlignCell[] cells = [new(ItemA, BinOne), new(ItemB, BinTwo)];

        foreach (var sql in new[]
                 {
                     WmsSerialAlignReader.InStock(context, cells, 11).ToQueryString(),
                     WmsSerialAlignReader.InStockCounts(context, cells).ToQueryString(),
                     WmsSerialAlignReader.Balances(context, cells).ToQueryString(),
                 })
        {
            var where = Where(sql);
            Regex.Matches(where, @"item_id = @").Count.Should().Be(2, "je Kundenartikel eine Bedingung: " + where);
            Regex.Matches(where, @"location_id = ANY \(@").Count.Should().Be(2, "je Kundenartikel seine Fächer: " + where);
            where.Should().Contain(" OR ");
        }

        var limit = WmsSerialAlignReader.InStock(context, cells, 11).ToQueryString();
        limit.IndexOf(" OR ", StringComparison.Ordinal).Should().BeLessThan(limit.IndexOf("LIMIT", StringComparison.Ordinal));
    }

    [Fact]
    public void Bedingung_der_Zellen_nimmt_kein_Kreuzprodukt()
    {
        SerialAlignCell[] cells = [new(ItemA, BinOne), new(ItemB, BinTwo), new(ItemB, BinOne)];
        var predicate = WmsSerialAlignReader.SerialInCells(cells).Compile();

        predicate(Serial(ItemA, BinOne)).Should().BeTrue();
        predicate(Serial(ItemA, BinTwo)).Should().BeFalse("(A, Fach 2) ist keine gefragte Zelle");
        predicate(Serial(ItemB, BinTwo)).Should().BeTrue();
        predicate(Serial(ItemB, BinOne)).Should().BeTrue();
        predicate(Serial(Guid.NewGuid(), BinOne)).Should().BeFalse();
        predicate(Serial(ItemA, null)).Should().BeFalse();
    }

    [Fact]
    public async Task Mehr_als_500_je_Aufruf_wird_abgewiesen()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var reader = new WmsSerialAlignReader(context);

        var tooManyItems = () => reader.GetItemsAsync(Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()).ToList(), CancellationToken.None);
        var tooManyCells = () => reader.ListStockAsync(Cells(501), CancellationToken.None);
        var tooManyForCounts = () => reader.CountInStockAsync(Cells(501), CancellationToken.None);
        var tooManyForSerials = () => reader.ListInStockAsync(Cells(501), 10, CancellationToken.None);

        await tooManyItems.Should().ThrowAsync<ArgumentOutOfRangeException>();
        await tooManyCells.Should().ThrowAsync<ArgumentOutOfRangeException>();
        await tooManyForCounts.Should().ThrowAsync<ArgumentOutOfRangeException>();
        await tooManyForSerials.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Leere_Auswahl_fragt_nicht_ab()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var reader = new WmsSerialAlignReader(context);

        (await reader.GetItemsAsync([Guid.Empty], CancellationToken.None)).Should().BeEmpty();
        (await reader.ListStockAsync([], CancellationToken.None)).Should().BeEmpty();
        (await reader.CountInStockAsync([], CancellationToken.None)).Should().BeEmpty();
        (await reader.ListInStockAsync([], 10, CancellationToken.None)).Should().BeEmpty();
    }

    /// <summary>Nachprüfung WN, offen 3: Sperre je Mandant mit festem Namensraum, gleich in jedem Prozess.</summary>
    [Fact]
    public void Sperre_je_Mandant_mit_festem_Schluessel()
    {
        var other = Guid.Parse("00000000-0000-7000-8000-0000000000c2");

        var sql = WmsSerialAlignGuard.LockSql(WarehouseStockModelTests.Tenant);

        sql.Format.Should().Be("SELECT pg_advisory_xact_lock({0}, {1})");
        sql.GetArguments().Should().Equal(WmsSerialAlignGuard.LockNamespace, WmsSerialAlignGuard.Key(WarehouseStockModelTests.Tenant));
        WmsSerialAlignGuard.Key(WarehouseStockModelTests.Tenant).Should().Be(WmsSerialAlignGuard.Key(Guid.Parse("00000000-0000-7000-8000-0000000000c1")));
        WmsSerialAlignGuard.Key(other).Should().NotBe(WmsSerialAlignGuard.Key(WarehouseStockModelTests.Tenant));
    }

    [Fact]
    public async Task Sperre_ohne_Mandant_wird_abgewiesen_bevor_gearbeitet_wird()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var guard = new WmsSerialAlignGuard(context);
        var worked = false;

        var run = () => guard.ExecuteAsync(_ =>
        {
            worked = true;
            return Task.FromResult(Result.Ok(1));
        }, CancellationToken.None);

        await run.Should().ThrowAsync<InvalidOperationException>();
        worked.Should().BeFalse();
    }

    private static SerialNumber Serial(Guid itemId, Guid? bin) =>
        SerialNumber.Import(
            SerialNumberId.New(),
            new SerialImportData(
                DataOrigin.Wms,
                SerialKind.Serial,
                "SN-" + Guid.NewGuid().ToString("N")[..8],
                itemId,
                WmsClientId.From(Guid.Parse("0c000000-0000-4000-8000-0000000000c1")),
                bin is null ? SerialState.Captured : SerialState.InStock,
                bin is { } at ? StorageLocationId.From(at) : null,
                null,
                null,
                false,
                null));
}
#endif
