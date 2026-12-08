#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using static Helios.Modules.Warehouse.Tests.Import.WarehouseImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Import;

/// <summary>
/// «warehouse-locations» an den Rändern (Paket LU, Nachprüfung): Container und Liftvan unter einem gelöschten
/// oder unbekannten Ort, abweichende Art zu <c>tblContainerLiftvan.intType</c> und ein wiederholter Lauf mit einem
/// neuen Ort unter einem schon übernommenen, gelöschten Ort. Alle Nummern und Namen sind frei erfunden.
/// </summary>
public sealed class WarehouseLocationImportCascadeTests : IDisposable
{
    private readonly WarehouseImportTestFiles _files = new();
    private int _saves;

    public void Dispose() => _files.Dispose();

    [Fact]
    public async Task Ein_Container_unter_einem_mitgeloeschten_Fach_bleibt_lebendig_nicht_im_Lager()
    {
        var (flow, report) = await RunAsync(Files(), []);

        var rack = Location(flow, 120);
        rack.IsDeleted.Should().BeTrue("die Stammzeile des Gestells ist gelöscht");
        var bin = Location(flow, 130);
        bin.IsDeleted.Should().BeTrue("das Fach steht unter dem gelöschten Gestell (im Original im Baum unsichtbar)");
        bin.ParentId.Should().Be(rack.Id);

        var container = Location(flow, 140);
        container.IsDeleted.Should().BeFalse("im Original lebt der Container in der Container-Liste weiter");
        container.ParentId.Should().BeNull();
        container.IsCheckedIn.Should().BeFalse("unter einem gelöschten Ort kann er nicht stehen: «nicht im Lager»");

        var liftvan = Location(flow, 150);
        liftvan.IsDeleted.Should().BeFalse();
        liftvan.ParentId.Should().Be(container.Id, "der Liftvan bleibt im lebendigen Container");

        var deletedContainer = Location(flow, 141);
        deletedContainer.IsDeleted.Should().BeTrue("seine eigene Stammzeile ist gelöscht");
        deletedContainer.ParentId.Should().Be(bin.Id);

        report.Counts[WarehouseLocationImportFlow.MovableUnderDeletedCount].Should().Be(1);
        report.Issues.Should().Contain(issue =>
            issue.Contains(WarehouseLocationImportFlow.ParentDeletedNotInWarehouse, StringComparison.Ordinal) && issue.EndsWith("(intMappingID: 140).", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue =>
            issue.Contains(WarehouseLocationImportFlow.DeletedWithParent, StringComparison.Ordinal) && issue.EndsWith("(intMappingID: 130).", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ein_Container_mit_unbekanntem_Ort_steht_nicht_im_Lager()
    {
        var (flow, report) = await RunAsync(Files(), []);

        var container = Location(flow, 142);
        container.IsDeleted.Should().BeFalse();
        container.ParentId.Should().BeNull();
        container.IsCheckedIn.Should().BeFalse();
        report.Issues.Should().Contain(issue =>
            issue.Contains(WarehouseLocationImportFlow.ParentMissingNotInWarehouse, StringComparison.Ordinal) && issue.Contains("intMappingID: 142", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Eine_von_intType_abweichende_Art_folgt_der_Zuordnung()
    {
        var (flow, report) = await RunAsync(Files(), []);

        var location = Location(flow, 143);
        location.Kind.Should().Be(StorageLocationKind.Container, "die Zuordnung sagt Typ 5, tblContainerLiftvan.intType sagt Liftvan");
        location.ParentId.Should().Be(Location(flow, 131).Id);
        report.Issues.Should().Contain(issue =>
            issue.Contains("Art der Zuordnung weicht von tblContainerLiftvan.intType ab", StringComparison.Ordinal) && issue.Contains("intMappingID: 143", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ein_neuer_Ort_unter_einem_schon_uebernommenen_geloeschten_Ort_aendert_diesen_nicht()
    {
        var (first, _) = await RunAsync(Files(), []);
        var rack = Location(first, 120);
        var deletedAt = rack.DeletedAt;
        var deletedBy = rack.DeletedBy;
        using var context = WarehouseStockModelTests.CreateContext(Tenant);
        context.AttachRange(first.Created);

        var (second, report) = await RunAsync(Files(withNewBin: true), first.Created);

        var added = second.Created.Should().ContainSingle().Subject;
        added.LegacyMappingId.Should().Be(132);
        added.ParentId.Should().Be(rack.Id);
        added.IsDeleted.Should().BeTrue("unter dem gelöschten Gestell");
        report.Imported.Should().Be(1);
        rack.IsDeleted.Should().BeTrue();
        rack.DeletedAt.Should().Be(deletedAt);
        rack.DeletedBy.Should().Be(deletedBy);
        context.ChangeTracker.DetectChanges();
        context.Entry(rack).State.Should().Be(EntityState.Unchanged, "die Löschung wird nur für die Anlage aufgehoben und mit denselben Werten gesetzt");
        _saves.Should().Be(2);
    }

    // ----- Hilfen -----

    private static StorageLocation Location(WarehouseLocationImportFlow flow, int mappingId) =>
        flow.Created.Single(location => location.LegacyMappingId == mappingId);

    private async Task<(WarehouseLocationImportFlow Flow, OrderImportReport Report)> RunAsync(WarehouseLocationFiles files, IReadOnlyList<StorageLocation> existing)
    {
        var (run, report) = NewRun(WarehouseLocationImport.Command);
        var flow = new WarehouseLocationImportFlow
        {
            Run = run,
            Departments = new Dictionary<int, Guid> { [15] = Id(15) },
            Customers = new Dictionary<int, Guid>(),
            Countries = new Dictionary<int, Guid>(),
            Existing = existing,
            Persist = (_, _) =>
            {
                _saves++;
                return Task.CompletedTask;
            },
        };
        await flow.RunAsync(files, CancellationToken.None);
        return (flow, report);
    }

    /// <summary>
    /// Lagerhaus 1 / Stockwerk 10 / Gestell 20 (Stammzeile gelöscht) mit Fach 30, Gestell 21 mit Fach 31; im Fach 30
    /// Container 40 mit Liftvan 50 und der gelöschte Container 41; Container 42 mit unbekanntem Ort; im Fach 31 die
    /// Zuordnung 143 (Typ 5) auf den Liftvan 43. Mit <paramref name="withNewBin"/> zusätzlich Fach 32 unter Gestell 20.
    /// </summary>
    private WarehouseLocationFiles Files(bool withNewBin = false)
    {
        var warehouse = Row("intWarehouseID", 1);
        warehouse["strName"] = "Lager A";
        warehouse["intCompDepID"] = 15;
        var floor = Row("intWFloorID", 10);
        floor["strFloorName"] = "EG";
        var rack = Row("intWRackID", 20, deleted: true);
        rack["strRackName"] = "R1";
        var liveRack = Row("intWRackID", 21);
        liveRack["strRackName"] = "R2";
        var bins = new[] { 30, 31, 32 }.Select(id =>
        {
            var bin = Row("intWBinID", id);
            bin["strBinName"] = "F" + id;
            return bin;
        }).ToList();

        List<Dictionary<string, object?>> mappings =
        [
            Mapping(100, 1, -1, 1),
            Mapping(110, 2, 100, 10),
            Mapping(120, 3, 110, 20),
            Mapping(121, 3, 110, 21),
            Mapping(130, 4, 120, 30),
            Mapping(131, 4, 121, 31),
            Mapping(140, 5, 130, 40),
            Mapping(141, 5, 130, 41),
            Mapping(142, 5, 999, 42),
            Mapping(143, 5, 131, 43),
            Mapping(150, 6, 140, 50),
        ];
        if (withNewBin)
        {
            mappings.Add(Mapping(132, 4, 120, 32));
        }

        return new WarehouseLocationFiles(
            _files.Write("tblWarehouse.json", [warehouse]),
            _files.Write("tblWarehouseFloor.json", [floor]),
            _files.Write("tblWarehouseRack.json", [rack, liveRack]),
            _files.Write("tblWarehouseBin.json", bins),
            _files.Write(
                "tblContainerLiftvan.json",
                [Container(40, 1, "C-40"), Container(41, 1, "C-41", deleted: true), Container(42, 1, "C-42"), Container(43, 2, "L-43"), Container(50, 2, "L-50")]),
            _files.Write("tblWarehouseMapping.json", mappings),
            _files.Write("tblWarehouseShare.json", []));
    }

    private static Dictionary<string, object?> Mapping(int id, int type, int parent, int element)
    {
        var row = Row("intMappingID", id);
        row["intType"] = type;
        row["intParentID"] = parent;
        row["intElementID"] = element;
        return row;
    }

    private static Dictionary<string, object?> Container(int id, int type, string number, bool deleted = false)
    {
        var row = Row("intContainerID", id, deleted);
        row["intType"] = type;
        row["strNumber"] = number;
        row["strText"] = "Kiste " + number;
        return row;
    }
}
#endif
