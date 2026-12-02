#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Locations;
using static Helios.Modules.Warehouse.Tests.Import.WarehouseImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Import;

/// <summary>
/// Der Ablauf des Befehls «warehouse-locations» ohne Datenbank (Paket LU; Entwurf Lager 7): Baum aus den
/// Zuordnungen, Sonderwerte −1 und −9, Löschstand, verwaiste und doppelte Zuordnungen, Container ohne
/// Zuordnung, Freigaben und Wiederholbarkeit. Alle Nummern und Namen sind frei erfunden.
/// </summary>
public sealed class WarehouseLocationImportFlowTests : IDisposable
{
    private static readonly Guid _department15 = Id(15);
    private static readonly Guid _country41 = Id(41);

    private readonly WarehouseImportTestFiles _files = new();
    private int _saves;

    public void Dispose() => _files.Dispose();

    [Fact]
    public async Task Der_Baum_entsteht_aus_den_Zuordnungen_mit_Stammdaten()
    {
        var (flow, report) = await RunAsync([]);

        var warehouse = Location(flow, 100);
        warehouse.Kind.Should().Be(StorageLocationKind.Warehouse);
        warehouse.ParentId.Should().BeNull();
        warehouse.Name.Should().Be("Lager A");
        warehouse.DepartmentId.Should().Be(_department15);
        warehouse.CountryId.Should().Be(_country41);
        warehouse.City.Should().Be("Musterstadt");
        warehouse.LegacyElementId.Should().Be(1);
        warehouse.TenantId.Should().Be(Tenant);
        warehouse.Shares.Should().BeEmpty("die Übernahme legt keine Freigabe für den Bereich des Anlegenden an");

        var floor = Location(flow, 110);
        floor.ParentId.Should().Be(warehouse.Id);
        floor.Name.Should().HaveLength(200, "der Name des Altsystems ist länger als das Feld");
        var rack = Location(flow, 120);
        rack.ParentId.Should().Be(floor.Id);
        var bin = Location(flow, 130);
        bin.ParentId.Should().Be(rack.Id);
        bin.IsBonded.Should().BeTrue();
        bin.VolumeM3.Should().Be(2.5m);

        var container = Location(flow, 140);
        container.Kind.Should().Be(StorageLocationKind.Container);
        container.ParentId.Should().Be(bin.Id);
        container.IsCheckedIn.Should().BeTrue();
        container.Number.Should().Be("C-40");
        container.IsRented.Should().BeTrue();
        container.LengthM.Should().Be(0m, "eine negative Länge wird 0");

        var outside = Location(flow, 142);
        outside.ParentId.Should().BeNull();
        outside.IsCheckedIn.Should().BeFalse("intParentID −9: «nicht im Lager»");

        report.Counts["Orte Art 1 (Lagerhaus) angelegt"].Should().Be(2);
        report.Counts["nur gezählt: tblWarehouse.strState gesetzt"].Should().Be(1);
        report.Counts["nur gezählt: tblContainerLiftvan.IsCraneTransfer gesetzt"].Should().Be(1);
        report.Issues.Should().Contain(issue => issue.Contains("Name: länger als 200 Zeichen; gekürzt", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Geloeschte_Orte_und_ihre_Kinder_werden_als_geloescht_uebernommen()
    {
        var (flow, report) = await RunAsync([]);

        var deletedWarehouse = Location(flow, 101);
        deletedWarehouse.IsDeleted.Should().BeTrue("die Stammzeile ist gelöscht");
        deletedWarehouse.DeletedBy.Should().Be("altsystem:Beispiel");
        var child = Location(flow, 111);
        child.IsDeleted.Should().BeTrue("im Original ist ein Ort unter einem gelöschten unsichtbar");
        child.ParentId.Should().Be(deletedWarehouse.Id);
        deletedWarehouse.DeletedAt.Should().NotBeNull("die Löschung des übergeordneten Orts bleibt nach der Anlage stehen");

        report.Counts["Orte als gelöscht übernommen (Zuordnung oder Stammzeile gelöscht)"].Should().Be(1);
        report.Counts["Orte als gelöscht übernommen (übergeordneter Ort gelöscht)"].Should().Be(1);
    }

    [Fact]
    public async Task Verwaiste_doppelte_und_unzulaessige_Zuordnungen_werden_nicht_uebernommen()
    {
        var (flow, report) = await RunAsync([]);

        flow.Created.Select(location => location.LegacyMappingId).Should().NotContain(new int?[] { 131, 132, 133, 150, 160, 170 });
        report.Issues.Should().Contain(issue => issue.Contains("es gilt die Zuordnung 130", StringComparison.Ordinal) && issue.Contains("160", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(WarehouseLocationImportFlow.ParentMissing, StringComparison.Ordinal) && issue.Contains("131", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains("intParentID −9; nicht übernommen", StringComparison.Ordinal) && issue.Contains("132", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains("es gilt die Zuordnung 130", StringComparison.Ordinal) && issue.Contains("133", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(WarehouseLocationImportFlow.MasterMissing, StringComparison.Ordinal) && issue.Contains("150", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ein_Container_ohne_Zuordnung_steht_nicht_im_Lager()
    {
        var (flow, report) = await RunAsync([]);

        var liftvan = flow.Created.Single(location => location.LegacyMappingId is null);
        liftvan.Kind.Should().Be(StorageLocationKind.Liftvan);
        liftvan.LegacyElementId.Should().Be(41);
        liftvan.IsCheckedIn.Should().BeFalse();
        liftvan.Number.Should().Be("L-41");
        report.Counts["Container und Liftvans ohne Zuordnung («nicht im Lager»)"].Should().Be(1);
    }

    [Fact]
    public async Task Freigaben_nur_nicht_geloeschte_an_Fach_Container_Liftvan_und_ohne_Doppel()
    {
        var (flow, report) = await RunAsync([]);

        var bin = Location(flow, 130);
        bin.Shares.Should().ContainSingle().Which.DepartmentId.Should().Be(_department15);
        bin.Shares[0].TenantId.Should().Be(Tenant);
        bin.Shares[0].CreatedBy.Should().Be("Muster");
        Location(flow, 110).Shares.Should().BeEmpty();
        Location(flow, 140).Shares.Should().BeEmpty("die einzige Freigabe ist gelöscht");
        report.Counts["Freigaben übernommen"].Should().Be(1);
        report.Counts["Freigaben doppelt (Ort und Bereich); eine übernommen"].Should().Be(1);
        report.Counts["Freigaben gelöscht; nicht übernommen"].Should().Be(1);
        report.Issues.Should().Contain(issue => issue.Contains(WarehouseLocationImportFlow.ShareOnOtherKind, StringComparison.Ordinal) && issue.Contains("503", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(WarehouseLocationImportFlow.ShareWithoutLocation, StringComparison.Ordinal) && issue.Contains("505", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("intCompDepID: 1 Schlüssel ohne Bereich", StringComparison.Ordinal) && issue.Contains("16", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Zaehlung_und_Speichern()
    {
        var (flow, report) = await RunAsync([]);

        flow.Created.Should().HaveCount(9);
        report.SourceRows.Should().Be(14 + 6 + 1, "14 Zuordnungen, 6 Freigaben, 1 Container ohne Zuordnung");
        report.Imported.Should().Be(9 + 1, "9 Orte und 1 Freigabe");
        report.NotImported.Should().Be(5 + 4, "5 Zuordnungen (131, 132, 133, 150, 160) und 4 Freigaben");
        report.OtherCompany.Should().Be(1);
        report.SkippedDeleted.Should().Be(1);
        report.Failed.Should().Be(0);
        report.Batches.Should().Be(1);
        _saves.Should().Be(1);
    }

    [Fact]
    public async Task Ein_zweiter_Lauf_legt_nichts_an()
    {
        var (first, _) = await RunAsync([]);

        var (second, report) = await RunAsync(first.Created);

        second.Created.Should().BeEmpty();
        report.Imported.Should().Be(0);
        report.Unchanged.Should().Be(8 + 1 + 4, "8 Orte mit Zuordnung, 1 Container ohne, 4 Freigaben an bestehenden Orten");
        report.Batches.Should().Be(0);
        _saves.Should().Be(1, "nur der erste Lauf speichert");
        Location(first, 101).IsDeleted.Should().BeTrue("der gelöschte Ort bleibt gelöscht, auch wenn er wieder als übergeordneter Ort dient");
    }

    [Fact]
    public async Task Im_Probelauf_wird_nichts_gespeichert()
    {
        var (flow, report) = await RunAsync([], dryRun: true);

        flow.Created.Should().HaveCount(9);
        report.Batches.Should().Be(0);
        _saves.Should().Be(0);
    }

    [Fact]
    public async Task Doppelte_Schluessel_im_Export_brechen_vor_dem_Speichern_ab()
    {
        var files = Files();
        _files.Write("tblWarehouseMapping.json", [Mapping(100, 1, -1, 1), Mapping(100, 1, -1, 2)]);

        var act = () => Flow([], dryRun: false).Flow.RunAsync(files, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*intMappingID mehrfach*");
        _saves.Should().Be(0);
    }

    // ----- Hilfen -----

    private static StorageLocation Location(WarehouseLocationImportFlow flow, int mappingId) =>
        flow.Created.Single(location => location.LegacyMappingId == mappingId);

    private async Task<(WarehouseLocationImportFlow Flow, OrderImportReport Report)> RunAsync(IReadOnlyList<StorageLocation> existing, bool dryRun = false)
    {
        var files = Files();
        var (flow, report) = Flow(existing, dryRun);
        await flow.RunAsync(files, CancellationToken.None);
        return (flow, report);
    }

    private (WarehouseLocationImportFlow Flow, OrderImportReport Report) Flow(IReadOnlyList<StorageLocation> existing, bool dryRun)
    {
        var (run, report) = NewRun(WarehouseLocationImport.Command, dryRun);
        var flow = new WarehouseLocationImportFlow
        {
            Run = run,
            Departments = new Dictionary<int, Guid> { [15] = _department15 },
            Customers = new Dictionary<int, Guid>(),
            Countries = new Dictionary<int, Guid> { [41] = _country41 },
            Existing = existing,
            Persist = (_, _) =>
            {
                _saves++;
                return Task.CompletedTask;
            },
        };
        return (flow, report);
    }

    private WarehouseLocationFiles Files()
    {
        var warehouseA = Row("intWarehouseID", 1);
        warehouseA["strName"] = "Lager A";
        warehouseA["strCity"] = "Musterstadt";
        warehouseA["strState"] = "ZH";
        warehouseA["intCountryID"] = 41;
        warehouseA["intCompDepID"] = 15;
        var warehouseB = Row("intWarehouseID", 2, deleted: true);
        warehouseB["strName"] = "Lager B";

        var floor = Row("intWFloorID", 10);
        floor["strFloorName"] = new string('E', 250);
        var floorB = Row("intWFloorID", 11);
        floorB["strFloorName"] = "OG";
        var rack = Row("intWRackID", 20);
        rack["strRackName"] = "R1";
        var bins = new[] { 30, 31, 32 }.Select(id =>
        {
            var bin = Row("intWBinID", id);
            bin["strBinName"] = "F" + id;
            bin["decVolume"] = 2.5m;
            bin["IsOZL"] = id == 30 ? 1 : 0;
            return bin;
        }).ToList();

        var container40 = Container(40, 1, "C-40");
        container40["IsRented"] = 1;
        container40["IsCraneTransfer"] = 1;
        container40["decLength"] = -1.5m;
        var liftvan41 = Container(41, 2, "L-41");
        var container42 = Container(42, 1, "C-42");

        return new WarehouseLocationFiles(
            _files.Write("tblWarehouse.json", [warehouseA, warehouseB]),
            _files.Write("tblWarehouseFloor.json", [floor, floorB]),
            _files.Write("tblWarehouseRack.json", [rack]),
            _files.Write("tblWarehouseBin.json", bins),
            _files.Write("tblContainerLiftvan.json", [container40, liftvan41, container42]),
            _files.Write(
                "tblWarehouseMapping.json",
                [
                    Mapping(100, 1, -1, 1),
                    Mapping(101, 1, -1, 2),
                    Mapping(110, 2, 100, 10),
                    Mapping(111, 2, 101, 11),
                    Mapping(120, 3, 110, 20),
                    Mapping(130, 4, 120, 30),
                    Mapping(131, 4, 999, 31),
                    Mapping(132, 4, -9, 32),
                    Mapping(133, 4, 120, 30),
                    Mapping(140, 5, 130, 40),
                    Mapping(142, 5, -9, 42),
                    Mapping(150, 4, 120, 99),
                    Mapping(160, 4, 120, 30, deleted: true),
                    Mapping(170, 1, -1, 3, company: 2),
                ]),
            _files.Write(
                "tblWarehouseShare.json",
                [
                    Share(500, 130, 15),
                    Share(501, 130, 15),
                    Share(502, 130, 16),
                    Share(503, 110, 15),
                    Share(504, 140, 15, deleted: true),
                    Share(505, 131, 15),
                ]));
    }

    private static Dictionary<string, object?> Mapping(int id, int type, int parent, int element, bool deleted = false, int company = 1)
    {
        var row = Row("intMappingID", id, deleted, company);
        row["intType"] = type;
        row["intParentID"] = parent;
        row["intElementID"] = element;
        return row;
    }

    private static Dictionary<string, object?> Container(int id, int type, string number)
    {
        var row = Row("intContainerID", id);
        row["intType"] = type;
        row["strNumber"] = number;
        row["strText"] = "Kiste " + number;
        return row;
    }

    private static Dictionary<string, object?> Share(int id, int mapping, int department, bool deleted = false)
    {
        var row = Row("intWShareID", id, deleted);
        row["intMappingID"] = mapping;
        row["intCompDepID"] = department;
        return row;
    }
}
#endif
