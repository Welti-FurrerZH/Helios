#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using static Helios.Modules.Warehouse.Tests.Wms.Import.WmsImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Wms.Import;

/// <summary>Abläufe der WMS-Übernahme ohne Datenbank (Paket WU). Alle Nummern sind frei erfunden.</summary>
public sealed class WmsImportFlowTests : IDisposable
{
    private readonly WmsImportTestFiles _files = new();

    public void Dispose() => _files.Dispose();

    [Fact]
    public async Task Seriennummern_Doppel_geloescht_Fach_aus_der_Bestandszeile_und_Zaehler_gehoben()
    {
        var serials = _files.Write("WMS_tblItemSerialNo.json",
        [
            With(Row("intSerialID", 1), ("intItemID", 7), ("strSerialNo", "0000045600000005"), ("intStatus", 1), ("intMappingID", 70), ("intMappingType", 7), ("intMappingParentID", 40)),
            With(Row("intSerialID", 2), ("intItemID", 7), ("strSerialNo", "0000045600000005"), ("intStatus", 1), ("intMappingID", 0)),
            With(Row("intSerialID", 3), ("intItemID", 99), ("strSerialNo", "X"), ("intStatus", 1)),
        ]);
        var journal = _files.Write("WMS_tblItemSerialNoJournal.json",
        [
            With(Row("intSerialJournalID", 11), ("intSerialID", 1), ("intItemID", 7), ("intMoveType", 1), ("intStatus", 1), ("intQueueID", 5), ("intMappingID", 70), ("intMappingType", 7), ("intMappingParentID", 40)),
        ]);
        var counters = _files.Write("WMS_xst_AutoId.json", [With(Row("intAutoID", 1), ("strTableName", "ITEMSERIAL_456"), ("intTableId", 3))]);
        var (run, report) = NewRun(WmsSerialImport.Command);
        var saved = new List<object>();
        var raised = new Dictionary<string, long>();
        var flow = new SerialImportFlow
        {
            Run = run,
            Origin = DataOrigin.Wms,
            Items = new Dictionary<int, SerialItem> { [7] = new(Id(70), WmsClientId.From(Id(4)), true, 456) },
            Customers = new Dictionary<int, Guid>(),
            Bin = row => WmsLegacyValues.WmsBin(row.MappingId, row.MappingType, row.MappingParentId, row.IsMappingDeleted, parent => parent == 40 ? new StorageLocationId(Id(400)) : (StorageLocationId?)null),
            ExistingSerialsAsync = (_, _) => Task.FromResult(new Dictionary<int, (SerialNumberId, Guid)>()),
            ExistingJournalAsync = (_, _) => Task.FromResult(new HashSet<int>()),
            Persist = (added, _) => { saved.AddRange(added); return Task.CompletedTask; },
            RaiseCounter = (key, value, _) => { raised[key] = value; return Task.FromResult(1); },
        };

        await flow.RunAsync(serials, journal, counters, CancellationToken.None);

        var stored = saved.OfType<SerialNumber>().ToList();
        stored.Should().HaveCount(2, "Seriennummer 3 hat keinen übernommenen Artikel");
        stored.Single(serial => serial.LegacyId == 1).LocationId.Should().Be(new StorageLocationId(Id(400)));
        stored.Single(serial => serial.LegacyId == 2).IsDeleted.Should().BeTrue("Doppel derselben Herkunft");
        var entry = saved.OfType<SerialJournalEntry>().Single();
        entry.BookingId.Should().Be(WmsImportIds.QueueBooking(Tenant, 5, 11));
        entry.CreatedAt.Should().Be(OrderImportRun.ToOffset(new DateTime(2021, 3, 4, 10, 0, 0, DateTimeKind.Unspecified)), "Zeitpunkt der Bewegung, nicht der Übernahme");
        entry.CreatedBy.Should().Be("Muster", "Benutzer der Bewegung (strCreatedByName)");
        raised.Should().Equal(new Dictionary<string, long> { ["wms-serial-label:456"] = 5 }, "höchste Etikettennummer 5 > xst_AutoId 3");
        report.Counts.Keys.Should().Contain(key => key.StartsWith("an Lager ohne Fach", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Lagerjournal_Umlagerung_mit_nur_einer_Seite_und_Bestand_summiert()
    {
        var details = _files.Write("WMS_tblWarehouseDetail.json",
        [
            With(Row("intDetailID", 1), ("intItemID", 7), ("decQty", 2), ("intMappingID", 70), ("intParentID", 40), ("strMappingStatus", "A")),
            With(Row("intDetailID", 2), ("intItemID", 7), ("decQty", 3), ("intMappingID", 71), ("intParentID", 40), ("strMappingStatus", "A")),
            With(Row("intDetailID", 3), ("intItemID", 7), ("decQty", -1), ("intMappingID", 72), ("intParentID", 40), ("strMappingStatus", "A")),
        ]);
        var journal = _files.Write("WMS_tblWarehouseJournal.json",
        [
            With(Row("intJournalID", 21), ("intItemID", 7), ("intMoveType", 3), ("decQty", 1), ("intWBinIDFrom", 9), ("intQueueID", 0), ("strText", "Kunde")),
        ]);
        var mapping = _files.Write("WMS_tblWarehouseMapping.json", [With(Row("intMappingID", 40), ("intParentID", 30), ("intElementID", 9), ("intType", 4))]);
        var (run, report) = NewRun(WmsStockImport.Command);
        var saved = new List<object>();
        var flow = new WmsStockImportFlow
        {
            Run = run,
            Items = new Dictionary<int, Guid> { [7] = Id(70) },
            LocationKeys = new Dictionary<int, Guid> { [40] = Id(400) },
            UserKeys = new Dictionary<int, Guid>(),
            Locations = new WarehouseLocationIndex([new WarehouseLocationEntry(new StorageLocationId(Id(400)), null, StorageLocationKind.Bin, "F1", "", false, false, true, false, null, null)]),
            Balances = [],
            StockKeys = new WmsKeyBook(WmsLegacyEntities.Stock, new Dictionary<int, Guid>()),
            MovementKeys = new WmsKeyBook(WmsLegacyEntities.Movement, new Dictionary<int, Guid>()),
            Persist = (added, _) => { saved.AddRange(added); return Task.CompletedTask; },
        };

        await flow.RunAsync(details, journal, mapping, CancellationToken.None);

        flow.Created.Single().Quantity.Should().Be(5m);
        var movement = saved.OfType<StockMovement>().Single();
        movement.Kind.Should().Be(StockMovementKind.Outbound, "A-WK-05: Umlagerung nur mit Quelle");
        movement.Text.Should().Be("Umlagerung Ausgang: Kunde");
        movement.Origin.Should().Be(StockMovementOrigin.Migration);
        report.Counts.Should().ContainKey("Lagerjournal: Zeilen ohne Scanner-Vorgang (intQueueID 0 oder leer)");
        flow.StockKeys.Current.Keys.Should().BeEquivalentTo([1, 2]);
    }

    [Fact]
    public async Task Historie_der_spaetere_Lauf_desselben_Tags_gilt()
    {
        var runs = _files.Write("WMS_xst_trtWMSStockHistoryQueue.json",
        [
            With(Row("intWMSStockHistoryQueueID", 1), ("dtmDate", "2024-03-01T23:00:00"), ("intCompDepID", 4), ("decTotalPalette", 3), ("decTotalQty", 10), ("intLocationCount", 2)),
            With(Row("intWMSStockHistoryQueueID", 2), ("dtmDate", "2024-03-01T23:30:00"), ("intCompDepID", 4), ("decTotalPalette", 4), ("decTotalQty", 11), ("intLocationCount", 3)),
        ]);
        var (run, report) = NewRun(WmsHistoryImport.Command);
        var flow = new WmsHistoryImportFlow
        {
            Run = run,
            Clients = new Dictionary<int, WmsClientId> { [4] = WmsClientId.From(Id(4)) },
            Items = new Dictionary<int, Guid>(),
            LocationKeys = new Dictionary<int, Guid>(),
            ExistingRuns = [],
            Persist = (_, _) => Task.CompletedTask,
        };

        await flow.RunAsync(runs, null, CancellationToken.None);

        var created = flow.Created.Single();
        (created.Pallets, created.TotalQuantity, created.LocationCount, created.LegacyId).Should().Be((4m, 11m, (int?)3, (int?)2));
        report.NotImported.Should().Be(1);
    }
}
#endif
