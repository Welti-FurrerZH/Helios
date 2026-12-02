#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Locations;
using static Helios.Modules.Warehouse.Tests.Import.WarehouseImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Import;

/// <summary>
/// Der Ablauf des Befehls «warehouse-stock» ohne Datenbank (Paket LU; Entwurf Lager 7): Auswahl der Zeilen,
/// Summe je Ort und Artikel mit «Bestand seit», Vergleich mit <c>tblItem.decQtyTotal</c> und Wiederholbarkeit.
/// Alle Nummern sind frei erfunden.
/// </summary>
public sealed class WarehouseStockImportFlowTests : IDisposable
{
    private static readonly Guid _item50 = Id(50);
    private static readonly Guid _item51 = Id(51);
    private static readonly Guid _item52 = Id(52);

    private readonly WarehouseImportTestFiles _files = new();
    private readonly WarehouseLocationIndex _locations = new(
    [
        Entry(910, null, StorageLocationKind.Floor, "EG", 110, 10),
        Entry(930, 910, StorageLocationKind.Bin, "F1", 130, 30),
        Entry(935, 910, StorageLocationKind.Bin, "F9", 135, 35, deleted: true),
        Entry(940, 930, StorageLocationKind.Container, "C-40", 140, 40),
    ]);

    private int _saves;

    public void Dispose() => _files.Dispose();

    [Fact]
    public async Task Zeilen_je_Ort_und_Artikel_werden_summiert_mit_dem_fruehesten_Datum()
    {
        var (flow, report) = await RunAsync([]);

        flow.Created.Should().HaveCount(2);
        var bin = flow.Created.Single(balance => balance.ItemId == _item50);
        bin.LocationId.Should().Be(new StorageLocationId(Id(930)));
        bin.Quantity.Should().Be(5.5m, "5 und 0.5 (auch unter 1, F-L05)");
        bin.StoredSince.Should().Be(new DateTimeOffset(2020, 3, 1, 7, 0, 0, TimeSpan.Zero), "frühestes dtmCreatedDate in Schweizer Zeit");
        bin.LegacyDetailId.Should().Be(1);
        bin.TenantId.Should().Be(Tenant);
        bin.CreatedBy.Should().Be("Muster");

        var container = flow.Created.Single(balance => balance.ItemId == _item51);
        container.LocationId.Should().Be(new StorageLocationId(Id(940)));
        container.Quantity.Should().Be(2m);
        report.Counts["Bestandszeilen summiert (mehrere je Ort und Artikel)"].Should().Be(2);
        report.Issues.Should().Contain(issue => issue.Contains("es gilt die Zuordnung 703", StringComparison.Ordinal), "die nicht gelöschte Zuordnung gilt");
    }

    [Fact]
    public async Task Nur_gueltige_Zeilen_an_einem_Ort_mit_Bestand_werden_uebernommen()
    {
        var (_, report) = await RunAsync([]);

        report.SourceRows.Should().Be(12);
        report.Imported.Should().Be(3);
        report.NotImported.Should().Be(5, "negativ, 0, am Stockwerk, an gelöschtem Ort, ohne Zuordnung");
        report.SkippedDeleted.Should().Be(2);
        report.Failed.Should().Be(1, "Artikel 77 fehlt");
        report.OtherCompany.Should().Be(1);
        report.Issues.Should().Contain(issue => issue.Contains(WarehouseStockImportFlow.NegativeQuantity, StringComparison.Ordinal) && issue.Contains("intDetailID: 4", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(WarehouseStockImportFlow.LocationNotStock, StringComparison.Ordinal) && issue.Contains("intDetailID: 6", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(WarehouseStockImportFlow.LocationDeleted, StringComparison.Ordinal) && issue.Contains("intDetailID: 7", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(WarehouseStockImportFlow.WithoutMapping, StringComparison.Ordinal) && issue.Contains("intDetailID: 8", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("intItemID: 1 Schlüssel ohne Artikel", StringComparison.Ordinal));
        report.Batches.Should().Be(1);
        _saves.Should().Be(1);
    }

    [Fact]
    public async Task Der_Vergleich_zaehlt_Abweichungen_von_decQtyTotal()
    {
        var (_, report) = await RunAsync([]);

        report.Counts["Vergleich: Artikel mit Summe = decQtyTotal"].Should().Be(2, "Artikel 50 (9.5) und 52 (0)");
        report.Counts["Vergleich: Artikel mit Summe ≠ decQtyTotal"].Should().Be(1, "Artikel 51: 2 statt 5");
        report.Issues.Should().Contain(issue => issue.Contains(WarehouseStockImportFlow.ItemDeviation, StringComparison.Ordinal) && issue.Contains("intItemID: 51", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains("fehlt in tblItem.json", StringComparison.Ordinal) && issue.Contains("intItemID: 77", StringComparison.Ordinal));
        report.Issues.Should().Contain("Menge gesamt: gültige Zeilen im Export 12.50, übernommen 7.50.");
    }

    [Fact]
    public async Task Ohne_tblItem_entfaellt_nur_der_Vergleich()
    {
        var (flow, report) = await RunAsync([], withItems: false);

        flow.Created.Should().HaveCount(2);
        report.Issues.Should().Contain(issue => issue.Contains("Vergleich mit decQtyTotal entfällt", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ein_bestehender_Bestand_bleibt_unberuehrt()
    {
        var (_, report) = await RunAsync(
        [
            (new StorageLocationId(Id(930)), _item50),
            (new StorageLocationId(Id(940)), _item51),
        ]);

        report.Imported.Should().Be(0);
        report.Unchanged.Should().Be(3);
        report.Batches.Should().Be(0);
        _saves.Should().Be(0);
    }

    // ----- Hilfen -----

    private async Task<(WarehouseStockImportFlow Flow, OrderImportReport Report)> RunAsync(
        IEnumerable<(StorageLocationId, Guid)> existing,
        bool withItems = true)
    {
        var details = _files.Write(
            "tblWarehouseDetail.json",
            [
                Detail(1, 50, 5m, parent: 130, created: "2021-01-05T08:00:00"),
                Detail(2, 50, 0.5m, parent: 130, created: "2020-03-01T08:00:00"),
                Detail(3, 51, 2m, parent: 140, mapping: 703),
                Detail(3, 51, 2m, parent: 130, mapping: 702, mappingDeleted: true),
                Detail(4, 51, -1m, parent: 130),
                Detail(5, 51, 0m, parent: 130),
                Detail(6, 50, 3m, parent: 110),
                Detail(7, 50, 1m, parent: 135),
                Detail(8, 52, 1m, parent: 0, mapping: null),
                Detail(9, 52, 1m, parent: 130, mappingDeleted: true),
                Detail(10, 52, 1m, parent: 130, deleted: true),
                Detail(11, 77, 1m, parent: 130),
                Detail(12, 50, 1m, parent: 130, company: 2),
            ]);
        var items = withItems
            ? _files.Write("tblItem.json", [Item(50, 9.5m), Item(51, 5m), Item(52, 0m), Item(53, 1m, company: 2)])
            : null;
        var (run, report) = NewRun(WarehouseStockImport.Command);
        var flow = new WarehouseStockImportFlow
        {
            Run = run,
            Items = new Dictionary<int, Guid> { [50] = _item50, [51] = _item51, [52] = _item52 },
            Locations = _locations,
            ExistingBalances = existing.ToHashSet(),
            Persist = (_, _) =>
            {
                _saves++;
                return Task.CompletedTask;
            },
        };

        await flow.RunAsync(details, items, CancellationToken.None);
        return (flow, report);
    }

    private static Dictionary<string, object?> Detail(
        int id,
        int item,
        decimal quantity,
        int parent,
        int? mapping = 700,
        bool mappingDeleted = false,
        bool deleted = false,
        int company = 1,
        string created = "2021-03-04T10:00:00")
    {
        var row = Row("intDetailID", id, deleted, company, created);
        row["intItemID"] = item;
        row["decQty"] = quantity;
        row["decQtyReserved"] = 0m;
        row["intRentAcountID"] = 0;
        row["intMappingID"] = mapping;
        row["intParentID"] = mapping is null ? null : parent;
        row["strMappingStatus"] = mapping is null ? null : mappingDeleted ? "D" : "A";
        return row;
    }

    private static Dictionary<string, object?> Item(int id, decimal total, int company = 1) => new()
    {
        ["intItemID"] = id,
        ["intCompanyID"] = company,
        ["dbStatus"] = "A",
        ["decQtyTotal"] = total,
    };
}
#endif
