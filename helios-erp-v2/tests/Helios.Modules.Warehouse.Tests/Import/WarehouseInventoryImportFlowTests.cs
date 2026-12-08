#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using static Helios.Modules.Warehouse.Tests.Import.WarehouseImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Import;

/// <summary>
/// Der Ablauf des Befehls «warehouse-inventories» ohne Datenbank (Paket LU; Entwurf Lager 7): Nummer = alter
/// Schlüssel, Status 0 → 1, Datum 1.1.1900 → Datum der Anlage, Zählungen mit und ohne Ort, Seriennummer je
/// Lauf einmal, Zähler <c>inventory-number</c> und Wiederholbarkeit. Alle Nummern sind frei erfunden.
/// </summary>
public sealed class WarehouseInventoryImportFlowTests : IDisposable
{
    private static readonly Guid _item50 = Id(50);
    private static readonly Guid _user3 = Id(3);
    private static readonly Guid _department15 = Id(15);
    private static readonly StorageLocationId _bin = new(Id(930));

    private readonly WarehouseImportTestFiles _files = new();
    private readonly WarehouseLocationIndex _locations = new([Entry(930, null, StorageLocationKind.Bin, "F1", 130, 30)]);
    private readonly List<long> _raised = [];
    private int _saves;

    public void Dispose() => _files.Dispose();

    [Fact]
    public async Task Laeufe_mit_Nummer_Status_und_Datum_des_Altsystems()
    {
        var (flow, report) = await RunAsync([]);

        flow.Created.Should().HaveCount(2);
        var first = Run(flow, 1);
        first.Number.Should().Be(1, "Nummer = alter Schlüssel");
        first.Status.Should().Be(InventoryStatus.Captured, "Status 0 wird 1");
        first.InventoryDate.Should().Be(new DateOnly(2023, 5, 4), "Datum 1.1.1900: Datum der Anlage");
        first.Name.Should().Be("Inventur Frühling");
        first.DepartmentId.Should().Be(_department15);
        first.CreatedByUserId.Should().Be(_user3);
        first.LegacyId.Should().Be(1);
        first.TenantId.Should().Be(Tenant);

        var second = Run(flow, 2);
        second.Status.Should().Be(InventoryStatus.Compressed);
        second.InventoryDate.Should().Be(new DateOnly(2023, 6, 1));
        report.Counts["Status 0 als 1 (erfasst) übernommen"].Should().Be(1);
        report.Counts["Datum leer (1.1.1900); Datum der Anlage übernommen"].Should().Be(1);
    }

    [Fact]
    public async Task Zaehlungen_mit_Ort_ohne_Ort_und_Seriennummer_je_Lauf_einmal()
    {
        var (flow, report) = await RunAsync([]);

        var counts = Run(flow, 1).Counts;
        counts.Should().HaveCount(3);
        var located = counts.Single(count => count.LegacyId == 10);
        located.LocationId.Should().Be(_bin);
        located.ItemId.Should().Be(_item50);
        located.SerialNumber.Should().Be("S1");
        located.Quantity.Should().Be(1m);
        located.Origin.Should().Be(InventoryCountOrigin.Migration);
        located.CountedByUserId.Should().Be(_user3);
        located.CountedByName.Should().Be("Muster");
        located.CountedAt.Should().Be(new DateTimeOffset(2023, 5, 4, 7, 0, 0, TimeSpan.Zero), "09:00 Schweizer Sommerzeit");
        located.TenantId.Should().Be(Tenant);

        var loose = counts.Single(count => count.LegacyId == 12);
        loose.LocationId.Should().BeNull("intMappingID 0");
        loose.ItemId.Should().BeNull();
        loose.Status.Should().Be(1, "Status 0 wird 1");
        counts.Single(count => count.LegacyId == 15).LocationId.Should().BeNull("der Ort ist nicht übernommen");

        report.Issues.Should().Contain(issue => issue.Contains(WarehouseInventoryImportFlow.SerialDuplicate, StringComparison.Ordinal) && issue.Contains("intInventoryJournalID: 11", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(WarehouseInventoryImportFlow.RunMissing, StringComparison.Ordinal) && issue.Contains("intInventoryJournalID: 14", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("intMappingID: 1 Schlüssel ohne Ort", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Inventurzeilen_werden_mit_Ort_Artikel_und_Art_uebernommen()
    {
        var (flow, _) = await RunAsync([]);

        var line = Run(flow, 2).Lines.Should().ContainSingle().Subject;
        line.LocationId.Should().Be(_bin);
        line.ItemId.Should().Be(_item50);
        line.CountedQuantity.Should().Be(3m);
        line.Status.Should().Be(2);
        line.MoveKind.Should().Be(StockMovementKind.Inbound);
        line.CorrectedQuantity.Should().Be(4m);
        line.LegacyId.Should().Be(20);
    }

    [Fact]
    public async Task Eine_doppelte_Inventurzeile_fuer_Ort_und_Artikel_wird_nicht_uebernommen()
    {
        var (flow, report) = await RunAsync([], duplicateLine: true);

        var line = Run(flow, 2).Lines.Should().ContainSingle("je Inventur, Ort und Artikel eine Zeile (R-L42)").Subject;
        line.LegacyId.Should().Be(20, "die Zeile mit dem kleinsten Schlüssel gilt");
        line.CountedQuantity.Should().Be(3m);
        report.NotImported.Should().Be(2 + 1, "Seriennummer doppelt, Lauf fehlt, Inventurzeile doppelt");
        report.Issues.Should().Contain(issue =>
            issue.Contains(WarehouseInventoryImportFlow.LineDuplicate, StringComparison.Ordinal) && issue.EndsWith("(intWarehouseInventoryDID: 21).", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Zaehlung_Speichern_und_Zaehler()
    {
        var (_, report) = await RunAsync([]);

        report.SourceRows.Should().Be(4 + 1 + 6);
        report.Imported.Should().Be(2 + 1 + 3);
        report.NotImported.Should().Be(2, "Seriennummer doppelt, Lauf fehlt");
        report.SkippedDeleted.Should().Be(2, "Lauf 3 und seine Zählung");
        report.OtherCompany.Should().Be(1);
        report.Batches.Should().Be(1);
        _saves.Should().Be(1);
        _raised.Should().Equal(2L);
        report.Issues.Should().Contain("Zähler inventory-number: höchste Nummer 2, bisheriger Stand keiner; neuer Stand 2 (nächste Inventur 3).");
    }

    [Fact]
    public async Task Der_Zaehler_wird_nie_gesenkt()
    {
        var (_, report) = await RunAsync([], current: 5);

        _raised.Should().BeEmpty();
        report.Issues.Should().Contain("Zähler inventory-number: höchste Nummer 2, bisheriger Stand 5; unverändert (nächste Inventur 6).");
    }

    [Fact]
    public async Task Ein_zweiter_Lauf_legt_nichts_an()
    {
        var (first, _) = await RunAsync([]);

        var (second, report) = await RunAsync(first.Created);

        second.Created.Should().BeEmpty();
        report.Imported.Should().Be(0);
        report.Unchanged.Should().Be(2 + 1 + 3);
        report.Batches.Should().Be(0);
        _saves.Should().Be(1);
        Run(first, 1).Counts.Should().HaveCount(3);
    }

    [Fact]
    public async Task Im_Probelauf_wird_nichts_gespeichert_und_der_Zaehler_nicht_gehoben()
    {
        var (flow, report) = await RunAsync([], dryRun: true);

        flow.Created.Should().HaveCount(2);
        report.Batches.Should().Be(0);
        _saves.Should().Be(0);
        _raised.Should().BeEmpty();
    }

    [Fact]
    public async Task Eine_im_neuen_System_vergebene_Nummer_wird_nicht_doppelt_vergeben()
    {
        var own = InventoryRun.Create(InventoryRunId.New(), 2, "Neu", new DateOnly(2026, 1, 5), null, null);

        var (flow, report) = await RunAsync([own]);

        flow.Created.Select(run => run.Number).Should().Equal(1);
        report.Failed.Should().Be(1);
        report.Issues.Should().Contain(issue => issue.Contains("Nummer (= alter Schlüssel) im neuen System schon vergeben", StringComparison.Ordinal));
    }

    // ----- Hilfen -----

    private static InventoryRun Run(WarehouseInventoryImportFlow flow, int legacyId) =>
        flow.Created.Single(run => run.LegacyId == legacyId);

    private async Task<(WarehouseInventoryImportFlow Flow, OrderImportReport Report)> RunAsync(
        IReadOnlyList<InventoryRun> existing,
        bool dryRun = false,
        long? current = null,
        bool duplicateLine = false)
    {
        var runs = _files.Write(
            "tblWarehouseInventory.json",
            [
                Inventory(1, status: 0, date: "1900-01-01T00:00:00", name: "Inventur Frühling", created: "2023-05-04T09:00:00"),
                Inventory(2, status: 2, date: "2023-06-01T00:00:00"),
                Inventory(3, status: 1, date: "2023-07-01T00:00:00", deleted: true),
                Inventory(4, status: 1, date: "2023-08-01T00:00:00", company: 2),
            ]);
        var lineRow = Row("intWarehouseInventoryDID", 20);
        lineRow["intWarehouseInventoryID"] = 2;
        lineRow["intMappingID"] = 130;
        lineRow["intItemID"] = 50;
        lineRow["decQty"] = 3m;
        lineRow["decUpdatedQty"] = 4m;
        lineRow["intMoveType"] = 1;
        lineRow["intStatus"] = 2;
        var duplicate = new Dictionary<string, object?>(lineRow)
        {
            ["intWarehouseInventoryDID"] = 21,
            ["decQty"] = 7m,
        };
        var lines = _files.Write("tblWarehouseInventoryDetail.json", duplicateLine ? [lineRow, duplicate] : [lineRow]);
        var counts = _files.Write(
            "tblWarehouseInventoryJournal.json",
            [
                Count(10, run: 1, mapping: 130, item: 50, serial: "S1", status: 1),
                Count(11, run: 1, mapping: 130, item: 50, serial: "s1", status: 1),
                Count(12, run: 1, mapping: 0, item: 0, serial: null, status: 0, quantity: 2m),
                Count(13, run: 3, mapping: 130, item: 50, serial: null, status: 1),
                Count(14, run: 99, mapping: 130, item: 50, serial: null, status: 1),
                Count(15, run: 1, mapping: 999, item: 50, serial: null, status: 1),
            ]);

        var (run, report) = NewRun(WarehouseInventoryImport.Command, dryRun);
        var flow = new WarehouseInventoryImportFlow
        {
            Run = run,
            Items = new Dictionary<int, Guid> { [50] = _item50 },
            Users = new Dictionary<int, Guid> { [3] = _user3 },
            Departments = new Dictionary<int, Guid> { [15] = _department15 },
            Locations = _locations,
            Existing = existing,
            Persist = (_, _) =>
            {
                _saves++;
                return Task.CompletedTask;
            },
            LoadHighest = _ => Task.FromResult(existing.Count == 0 ? 0L : existing.Max(item => (long)item.Number)),
            LoadCurrent = _ => Task.FromResult(current),
            Raise = (target, _) =>
            {
                _raised.Add(target);
                return Task.FromResult(1);
            },
        };

        await flow.RunAsync(runs, lines, counts, CancellationToken.None);
        return (flow, report);
    }

    private static Dictionary<string, object?> Inventory(
        int id,
        int status,
        string date,
        string name = "Inventur",
        string created = "2023-05-04T09:00:00",
        bool deleted = false,
        int company = 1)
    {
        var row = Row("intWarehouseInventoryID", id, deleted, company, created);
        row["strInventoryName"] = name;
        row["dtmInventoryDate"] = date;
        row["intStatus"] = status;
        row["intUserID"] = 3;
        row["intCompDepID"] = 15;
        return row;
    }

    private static Dictionary<string, object?> Count(int id, int run, int mapping, int item, string? serial, int status, decimal quantity = 1m)
    {
        var row = Row("intInventoryJournalID", id, created: "2023-05-04T09:00:00");
        row["intWarehouseInventoryID"] = run;
        row["intWarehouseInventoryDID"] = 0;
        row["intMappingID"] = mapping;
        row["intItemID"] = item;
        row["strSerialNo"] = serial;
        row["decQty"] = quantity;
        row["intStatus"] = status;
        row["intUserID"] = 3;
        row["strUserName"] = "Muster";
        return row;
    }
}
#endif
