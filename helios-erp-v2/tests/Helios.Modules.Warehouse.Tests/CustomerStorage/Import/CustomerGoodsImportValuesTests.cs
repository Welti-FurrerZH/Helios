#if HELIOS_LEGACY_IMPORT
using System.Text.Json;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Tests.Import;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using static Helios.Modules.Warehouse.Tests.Import.WarehouseImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Import;

/// <summary>
/// Reine Teile der Übernahme «customer-goods» (Paket KV): Umsetzungen der Altwerte, leere Werte von
/// FineArtDetails, Plan der Belegung, Zähler aus <c>xst_AutoId.json</c> und die Nachschlage-Abfragen als SQL-Text
/// ohne Datenbank. Alle Werte frei erfunden.
/// </summary>
public sealed class CustomerGoodsImportValuesTests : IDisposable
{
    private readonly WarehouseImportTestFiles _files = new();

    public void Dispose() => _files.Dispose();

    private static StorageLocationId Location(int id) => new(Id(id));

    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    [Theory]
    [InlineData(12, null, true)]
    [InlineData(0, 600_000, true)]
    [InlineData(0, 599_999, false)]
    [InlineData(3, null, false)]
    public void Kiste_bei_Objektart_12_oder_Etiketten_Nr_ab_600000(int objectType, int? label, bool expected) =>
        CustomerGoodsLegacyValues.IsCrate(objectType, label).Should().Be(expected);

    [Theory]
    [InlineData(1, 0, true)]
    [InlineData(3, 0, true)]
    [InlineData(1, 130, false)]
    [InlineData(2, 0, false)]
    public void F_KL_04_nur_Status_1_oder_3_ohne_Lagerort(int status, int mapping, bool expected) =>
        CustomerGoodsLegacyValues.IsReturnedWithoutLocation(status, mapping).Should().Be(expected);

    [Fact]
    public void Zaehlerstand_ist_das_Groesste_und_nie_negativ()
    {
        CustomerGoodsLegacyValues.CounterValue(5000, 6000, 10).Should().Be(6000);
        CustomerGoodsLegacyValues.CounterValue(5000, 10, 7000).Should().Be(7000);
        CustomerGoodsLegacyValues.CounterValue(null, 0, null).Should().Be(0);
        CustomerGoodsLegacyValues.CounterValue(-5, -1, null).Should().Be(0);
    }

    [Theory]
    [InlineData("dtmCustomsNoIN", "\"1900-01-01T00:00:00\"", true)]
    [InlineData("dtmCustomsNoIN", "\"2021-05-06T00:00:00\"", false)]
    [InlineData("strCreationYear", "\"1900\"", false)]
    [InlineData("strOldLabelNo", "\"0\"", false)]
    [InlineData("strReserve1", "\" \"", true)]
    [InlineData("decValue", "\"0.00\"", true)]
    [InlineData("decValue", "0", true)]
    [InlineData("decValue", "12.5", false)]
    [InlineData("IsInsuranceInternal", "false", true)]
    [InlineData("IsInsuranceInternal", "1", false)]
    [InlineData("intCurrencyID", "null", true)]
    public void Leere_Werte_kommen_nicht_in_FineArtDetails(string column, string json, bool expected)
    {
        using var document = JsonDocument.Parse(json);

        CustomerGoodsFineArt.IsEmpty(column, document.RootElement).Should().Be(expected);
    }

    [Fact]
    public void FineArtDetails_ohne_Nullzeichen_und_getrimmt()
    {
        using var document = JsonDocument.Parse("""{"strArtist":" Mus\u0000ter ","decValue":3}""");

        var (json, fields) = CustomerGoodsFineArt.Build(document.RootElement, ["strArtist", "strObjectTitle", "decValue"]);

        json.Should().Be("""{"strArtist":"Muster","decValue":3}""");
        fields.Should().Equal("strArtist", "decValue");
    }

    [Fact]
    public void Belegung_ohne_Gueter_und_Belegungen_ohne_Gruppe() =>
        CustomerGoodsOccupancyPlanner.Batches(new CustomerGoodsOccupancySource([], [])).Should().BeEmpty();

    [Fact]
    public void Belegung_in_Gruppen_bis_zur_Grenze_in_der_Reihenfolge_der_Orte()
    {
        var source = new CustomerGoodsOccupancySource(
            [new(1, Location(1)), new(2, Location(1)), new(3, Location(2)), new(4, Location(3)), new(5, Location(3))],
            [new(Location(2), 3)]);

        var batches = CustomerGoodsOccupancyPlanner.Batches(source, maxRowsPerBatch: 4);

        batches.Should().HaveCount(2);
        batches[0].Should().Equal(new[] { Location(1), Location(2) }, "Ort 2 zählt Gut und Belegung: mit Ort 1 genau an der Grenze");
        batches[1].Should().Equal(Location(3));
    }

    [Fact]
    public void Alter_und_neuer_Ort_eines_Guts_bleiben_in_derselben_Gruppe_auch_ueber_der_Grenze()
    {
        var source = new CustomerGoodsOccupancySource(
            [new(1, Location(1)), new(2, Location(2)), new(3, Location(3))],
            [new(Location(3), 1), new(Location(4), 2), new(Location(5), null)]);

        var batches = CustomerGoodsOccupancyPlanner.Batches(source, maxRowsPerBatch: 1);

        batches.Should().ContainSingle(batch => batch.Contains(Location(1)))
            .Which.Should().Equal(new[] { Location(1), Location(3) }, "Gut 1 steht an Ort 1, seine Belegung noch an Ort 3");
        batches.Should().ContainSingle(batch => batch.Contains(Location(2)))
            .Which.Should().Equal(Location(2), Location(4));
        batches.Should().ContainSingle(batch => batch.Contains(Location(5)), "eine Belegung ohne Gut leert ihren Ort");
        batches.SelectMany(batch => batch).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task GOODS_UNo_aus_xst_AutoId_gross_oder_klein_geschrieben()
    {
        var path = _files.Write(
            CustomerGoodsImport.CounterFile,
            [
                new Dictionary<string, object?> { ["strTableName"] = "ORDER_NO_1", ["intTableId"] = 99 },
                new Dictionary<string, object?> { ["strTableName"] = "goods_uno ", ["intTableId"] = 130_456 },
            ]);

        (await CustomerGoodsImport.ReadLegacyCounterAsync(path, CancellationToken.None)).Should().Be(130_456);

        var without = _files.Write("ohne.json", [new Dictionary<string, object?> { ["strTableName"] = "ORDER_NO_1", ["intTableId"] = 99 }]);
        (await CustomerGoodsImport.ReadLegacyCounterAsync(without, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public void Zeilen_mit_Art_des_Kontos_ueber_Mandant_und_alten_Schluessel()
    {
        using var context = WarehouseStockModelTests.CreateContext(Tenant);

        var sql = CustomerGoodsImport.LinesQuery(context, Tenant).ToQueryString();

        sql.Should().Contain("FROM warehouse.rent_account_lines").And.Contain("JOIN warehouse.rent_accounts");
        Where(sql).Should().Contain("tenant_id = @").And.Contain("legacy_id IS NOT NULL");
        sql.Should().Contain("kind").And.Contain("position_id").And.Contain("order_id");
    }

    [Fact]
    public void Journalzeilen_eines_Blocks_als_ein_Listen_Parameter()
    {
        using var context = WarehouseStockModelTests.CreateContext(Tenant);

        var sql = CustomerGoodsImport.JournalIdsQuery(context, Tenant, [1, 2, 3]).ToQueryString();

        sql.Should().Contain("FROM warehouse.customer_goods_journal");
        Where(sql).Should().Contain("tenant_id = @").And.Contain("legacy_id = ANY (@");
        sql.Should().NotContain("IN (1, 2, 3)");
    }

    [Fact]
    public void Gueter_Belegung_Positionen_und_Zaehler_ueber_den_Mandanten()
    {
        using var context = WarehouseStockModelTests.CreateContext(Tenant);

        var goods = CustomerGoodsImport.GoodsQuery(context, Tenant).Take(10).ToQueryString();
        var stored = CustomerGoodsImport.StoredQuery(context, Tenant).Take(10).ToQueryString();
        var occupied = CustomerGoodsImport.OccupiedQuery(context, Tenant).Take(10).ToQueryString();
        var linked = CustomerGoodsImport.LinkedPositionsQuery(context, Tenant).Take(10).ToQueryString();
        var counter = CustomerGoodsImport.CounterQuery(context, Tenant).ToQueryString();

        goods.Should().Contain("FROM warehouse.customer_goods").And.Contain("LIMIT @");
        Where(goods).Should().Contain("tenant_id = @");
        Where(stored).Should().Contain("location_id IS NOT NULL").And.Contain("NOT (");
        occupied.Should().Contain("FROM warehouse.location_occupancies").And.Contain("legacy_goods_id");
        Where(linked).Should().Contain("tenant_id = @").And.Contain("NOT (");
        counter.Should().Contain("FROM warehouse.warehouse_counters");
        Where(counter).Should().Contain("key = ");
    }
}
#endif
