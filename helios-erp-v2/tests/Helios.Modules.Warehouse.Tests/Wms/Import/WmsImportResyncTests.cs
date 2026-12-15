#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Domain.Primitives;
using static Helios.Modules.Warehouse.Tests.Wms.Import.WmsImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Wms.Import;

/// <summary>
/// Nachbesserung der WMS-Übernahme (Paket WU): Wiederholung am Stichtag, Doppel, Regeln, die nur eine Zeile ablehnen,
/// und Fach über die Bestandszeile (Art 7). Ohne Datenbank; alle Nummern frei erfunden.
/// </summary>
public sealed class WmsImportResyncTests : IDisposable
{
    private static readonly WmsClientId ClientId = WmsClientId.From(Id(4));

    private readonly WmsImportTestFiles _files = new();

    public void Dispose() => _files.Dispose();

    [Fact]
    public async Task Kundenartikel_Doppel_WR11_uebernommen_Gruppenart_entscheidet_nicht_Gruppe_geloescht()
    {
        var group = WmsItemGroup.Create(WmsItemGroupId.New(), ClientId, new WmsItemGroupData("G1", "Gruppe", null, 1, false, true, 0), legacyId: 50);
        var groups = _files.Write(WmsItemImport.GroupFile, [With(Row("intItemGrpID", 50, deleted: true), ("intCompDepID", 4), ("strNo", "G1"))]);
        var categories = _files.Write(WmsItemImport.CategoryFile, []);
        var manufacturers = _files.Write(WmsItemImport.ManufacturerFile, []);
        var items = _files.Write(WmsItemImport.ItemFile,
        [
            Item(1, "A-1", groupType: 1),
            Item(2, "a-1 ", groupType: 2),
            With(Item(3, "B-1", groupType: 1), ("intGroupCompDepID", 0)),
        ]);
        var (run, report) = NewRun(WmsItemImport.Command);
        var flow = new WmsItemImportFlow
        {
            Run = run,
            Clients = new Dictionary<int, WmsClientId> { [4] = ClientId },
            Countries = new Dictionary<int, Guid>(),
            ErpItems = new Dictionary<int, WmsErpItem>(),
            ErpKeys = new WmsKeyBook(WmsLegacyEntities.ErpItem, new Dictionary<int, Guid>()),
            Groups = new Dictionary<int, WmsItemGroup> { [50] = group },
            Categories = [],
            Manufacturers = [],
            Items = [],
            Persist = (_, _) => Task.CompletedTask,
        };

        await flow.RunAsync(groups, categories, manufacturers, items, CancellationToken.None);

        flow.Items.Keys.Should().BeEquivalentTo([1, 2], "WR-11 prüft der Befehl; das Doppel bleibt mit Befund, Art 2 ist auch ein Kundenartikel");
        run.Findings.CountOf(WmsItemImportFlow.DuplicateNumber).Should().Be(1);
        report.Counts[WmsItemImportFlow.OtherGroupType].Should().Be(1);
        group.IsDeleted.Should().BeTrue("im Altsystem nach dem ersten Lauf gelöscht");
        report.Counts.Should().ContainKey("Artikelgruppen im Altsystem gelöscht; als gelöscht markiert");
    }

    [Fact]
    public async Task Bestand_einmal_je_Bestandszeile_und_am_Stichtag_angeglichen()
    {
        var details = _files.Write(WmsStockImport.DetailFile,
        [
            Detail(1, item: 7, quantity: 2, mapping: 70, deletedMapping: true),
            Detail(1, item: 7, quantity: 2, mapping: 71),
            Detail(2, item: 8, quantity: 5, mapping: 72),
        ]);
        var journal = _files.Write(WmsStockImport.JournalFile, []);
        var mapping = _files.Write("WMS_tblWarehouseMapping.json", [With(Row("intMappingID", 40), ("intParentID", 30), ("intElementID", 9), ("intType", 4))]);
        var bin = new StorageLocationId(Id(400));
        var untouched = StockBalance.Open(StockBalanceId.New(), bin, Id(70), 9m, DateTimeOffset.UtcNow);
        var changed = StockBalance.Open(StockBalanceId.New(), bin, Id(80), 1m, DateTimeOffset.UtcNow);
        ((IAuditStamp)changed).SetModified(DateTimeOffset.UtcNow, "anna");
        var vanished = StockBalance.Open(StockBalanceId.New(), bin, Id(90), 3m, DateTimeOffset.UtcNow);
        var (run, report) = NewRun(WmsStockImport.Command);
        var flow = new WmsStockImportFlow
        {
            Run = run,
            Items = new Dictionary<int, Guid> { [7] = Id(70), [8] = Id(80) },
            LocationKeys = new Dictionary<int, Guid> { [40] = Id(400) },
            UserKeys = new Dictionary<int, Guid>(),
            Locations = new WarehouseLocationIndex([new WarehouseLocationEntry(bin, null, StorageLocationKind.Bin, "F1", "", false, false, true, false, null, null)]),
            Balances = new Dictionary<(StorageLocationId, Guid), StockBalance> { [(bin, Id(70))] = untouched, [(bin, Id(80))] = changed, [(bin, Id(90))] = vanished },
            StockKeys = new WmsKeyBook(WmsLegacyEntities.Stock, new Dictionary<int, Guid>()),
            MovementKeys = new WmsKeyBook(WmsLegacyEntities.Movement, new Dictionary<int, Guid>()),
            Persist = (_, _) => Task.CompletedTask,
        };

        await flow.RunAsync(details, journal, mapping, CancellationToken.None);

        untouched.Quantity.Should().Be(2m, "Zeile 1 zählt einmal (zwei Zuordnungen der Art 7, die nicht gelöschte gilt)");
        changed.Quantity.Should().Be(1m, "in Helios geändert: bleibt");
        vanished.Quantity.Should().Be(0m, "das Altsystem kennt den Bestand nicht mehr");
        flow.Created.Should().BeEmpty();
        run.Findings.CountOf(WmsStockImportFlow.MultipleMappings).Should().Be(1);
        run.Findings.CountOf(WmsStockImportFlow.BalanceChanged).Should().Be(1);
        flow.StockKeys.Current.Should().ContainKey(1).WhoseValue.Should().Be(untouched.Id.Value);
    }

    [Fact]
    public async Task Lagerauftrag_Zeile_abgelehnt_Sperre_nachgefuehrt_und_Verweise_gesetzt()
    {
        var orders = _files.Write(WmsOrderImport.OrderFile, [With(Row("intOrderID", 10), ("intReferenceOrderID", 100), ("intCompDepID", 4))]);
        var tasks = _files.Write(WmsOrderImport.TaskFile,
        [
            With(Row("intOrderTaskID", 20), ("intOrderID", 10), ("intReferenceOrderTaskID", 200), ("intStatusTransfer", 555)),
            With(Row("intOrderTaskID", 21), ("intOrderID", 10), ("intReferenceOrderTaskID", 201)),
        ]);
        var serials = _files.Write(WmsSerialImport.SerialFile,
        [
            With(Row("intSerialID", 1), ("intItemID", 7), ("intOrderDID", 30)),
            With(Row("intSerialID", 2), ("intItemID", 7), ("intOrderDID", 33)),
            With(Row("intSerialID", 3), ("intItemID", 7), ("intOrderDID", 99)),
        ]);
        var serialJournal = _files.Write(WmsSerialImport.JournalFile, [With(Row("intSerialJournalID", 11), ("intSerialID", 1), ("intItemID", 7), ("intOrderDID", 31))]);
        var firstDetails = _files.Write("first-" + WmsOrderImport.DetailFile,
        [
            Line(30, task: 20, lineType: 1, status: 25),
            Line(31, task: 20, lineType: 2, status: 21),
            Line(32, task: 20, lineType: 0, status: 15),
            With(Line(33, task: 20, lineType: 1, status: 15), ("intReferenceOrderDID", 900)),
            Line(34, task: 21, lineType: 1, status: 15),
        ]);
        var links = new List<(WmsOrderLink Link, Guid Target, int[] Ids)>();
        var client = WmsClient.Create(ClientId, new WmsClientData(4711, "KD", "Kunde AG", Id(5), Id(6), Id(7), null, null, null, null, "lager@example.test", WmsClientTexts.Empty, "ZH", null, string.Empty), legacyId: 4);
        var (run, report) = NewRun(WmsOrderImport.Command);
        var flow = OrderFlow(run, client, new Dictionary<int, WmsOrder>(), links, withSecondTask: false);

        await flow.RunAsync(orders, tasks, firstDetails, serials, serialJournal, CancellationToken.None);

        var order = flow.Created.Single();
        var task = order.GetTask(Id(2000));
        order.Lines.Select(line => line.LegacyId).Should().BeEquivalentTo([30, 31], "Zeile 32 lehnt die Regel ab; der Auftrag bleibt");
        order.Lines.Single(line => line.LegacyId == 30).ProcessingState.Should().Be(WmsProcessingState.Completed);
        order.Lines.Single(line => line.LegacyId == 31).ProcessingState.Should().Be(WmsProcessingState.InProgress);
        (task.LockedByUserId, task.LockedDirection).Should().Be(((Guid?)Id(30), (WmsDirection?)WmsDirection.Receipt), "Personal-Nr. 555 in intStatusTransfer");
        report.Counts["Kundenartikel-Zeilen abgelehnt"].Should().Be(1);
        run.Findings.CountOf(WmsOrderImportFlow.TaskMissing).Should().Be(1);
        flow.Keys[WmsLegacyEntities.Position].Current.Should().Contain(33, Id(9000));
        var line30 = order.Lines.Single(line => line.LegacyId == 30).Id.Value;
        var line31 = order.Lines.Single(line => line.LegacyId == 31).Id.Value;
        links.Should().BeEquivalentTo(new[]
        {
            (WmsOrderLink.SerialLine, line30, new[] { 1 }),
            (WmsOrderLink.SerialPosition, Id(9000), new[] { 2 }),
            (WmsOrderLink.JournalLine, line31, new[] { 11 }),
        });

        // Zweiter Lauf am Stichtag: Etappe 21 ist jetzt übernommen, Zeile 31 im Altsystem abgeschlossen und geliefert.
        var secondDetails = _files.Write("second-" + WmsOrderImport.DetailFile,
        [
            Line(30, task: 20, lineType: 1, status: 25),
            With(Line(31, task: 20, lineType: 2, status: 25), ("decQtyDelivered", 1)),
            Line(34, task: 21, lineType: 1, status: 15),
        ]);
        var (second, secondReport) = NewRun(WmsOrderImport.Command);
        links.Clear();
        var again = OrderFlow(second, client, new Dictionary<int, WmsOrder> { [10] = order }, links, withSecondTask: true);

        await again.RunAsync(orders, tasks, secondDetails, null, null, CancellationToken.None);

        again.Created.Should().BeEmpty();
        secondReport.Updated.Should().Be(1);
        order.Tasks.Select(entry => entry.TaskId).Should().BeEquivalentTo([Id(2000), Id(2001)]);
        order.Lines.Single(line => line.LegacyId == 34).TaskId.Should().Be(Id(2001));
        var receipt = order.Lines.Single(line => line.LegacyId == 31);
        (receipt.ProcessingState, receipt.DeliveredQuantity).Should().Be((WmsProcessingState.Completed, 1m));
        order.GetTask(Id(2000)).LockedByUserId.Should().BeNull("im Altsystem nicht mehr in Bearbeitung");
    }

    [Fact]
    public async Task Preismodell_wiederholt_nachgefuehrt_negativer_Preis_mit_Befund()
    {
        var category = WmsItemCategoryId.From(Id(41));
        var model = WmsPriceModel.Create(WmsPriceModelId.New(), ClientId, "Alt", 1);
        var step = model.AddStep(WmsPriceStepId.New(), 1, "Stufe A", 1, 11);
        var distance = WmsPriceDistance.Create(WmsPriceDistanceId.New(), ClientId, "0-10", 0m, 10m, false, 21);
        model.SetPrice(category, distance.Id, step.Id, 5m, 31);
        var changed = WmsPriceModel.Create(WmsPriceModelId.New(), ClientId, "Alt 2", 2);
        ((IAuditStamp)changed).SetModified(DateTimeOffset.UtcNow, "anna");
        var paths = new[]
        {
            _files.Write("WMS_tblItemPriceModel.json",
            [
                With(Row("intItemPriceModelID", 1), ("intCompDepID", 4), ("strDescription", "Neu")),
                With(Row("intItemPriceModelID", 2), ("intCompDepID", 4), ("strDescription", "Auch neu")),
            ]),
            _files.Write("WMS_tblItemPriceModelSteps.json",
            [
                With(Row("intItemPriceModelStepsID", 11), ("intItemPriceModelID", 1), ("intOrderTyp", 1), ("strDescription", "Stufe A2")),
                With(Row("intItemPriceModelStepsID", 12), ("intItemPriceModelID", 1), ("intOrderTyp", 2), ("strDescription", "Stufe B")),
            ]),
            _files.Write("WMS_tblItemPriceModelStepsGroup.json", []),
            _files.Write("WMS_tblItemPriceModelDistance.json",
                [With(Row("intItemPriceModelDistanceID", 21), ("intCompDepID", 4), ("strDescription", "0-10"), ("decKmFrom", 0), ("decKmTo", 20), ("IsShowWeb", 0))]),
            _files.Write("WMS_tblItemPriceModelDetail.json",
            [
                Price(31, step: 11, price: 7),
                Price(32, step: 12, price: -3),
            ]),
        };
        var (run, report) = NewRun(WmsPricingImport.Command);
        var flow = new WmsPricingImportFlow
        {
            Run = run,
            Clients = new Dictionary<int, WmsClientId> { [4] = ClientId },
            Categories = new Dictionary<int, WmsItemCategoryId> { [41] = category },
            ExistingModels = new Dictionary<int, WmsPriceModel> { [1] = model, [2] = changed },
            ExistingDistances = new Dictionary<int, WmsPriceDistance> { [21] = distance },
            Persist = (_, _) => Task.CompletedTask,
        };

        await flow.RunAsync(paths[0], paths[1], paths[2], paths[3], paths[4], CancellationToken.None);

        model.Description.Should().Be("Neu");
        model.Steps.Select(entry => (entry.LegacyId, entry.Description)).Should().BeEquivalentTo([((int?)11, "Stufe A2"), ((int?)12, "Stufe B")]);
        var added = model.Steps.Single(entry => entry.LegacyId == 12).Id;
        model.Prices.Select(entry => (entry.StepId, entry.Price)).Should().BeEquivalentTo([(step.Id, 7m), (added, 0m)]);
        distance.KmTo.Should().Be(20m);
        changed.Description.Should().Be("Alt 2", "in Helios geändert");
        run.Findings.CountOf(WmsPricingImportFlow.PriceNegative).Should().Be(1);
        run.Findings.CountOf(WmsPricingImportFlow.ChangedInHelios).Should().Be(1);
        (report.Updated, report.NotUpdatedChanged).Should().Be((1, 1));
        flow.Created.Should().BeEmpty();
    }

    [Fact]
    public async Task Zweites_Preismodell_desselben_Lagerkunden_wird_nicht_uebernommen()
    {
        var paths = new[]
        {
            _files.Write("WMS_tblItemPriceModel.json",
            [
                With(Row("intItemPriceModelID", 1), ("intCompDepID", 4), ("strDescription", "Erstes")),
                With(Row("intItemPriceModelID", 2), ("intCompDepID", 4), ("strDescription", "Zweites")),
            ]),
            _files.Write("WMS_tblItemPriceModelSteps.json", []),
            _files.Write("WMS_tblItemPriceModelStepsGroup.json", []),
            _files.Write("WMS_tblItemPriceModelDistance.json", []),
            _files.Write("WMS_tblItemPriceModelDetail.json", []),
        };
        var (run, report) = NewRun(WmsPricingImport.Command);
        var flow = new WmsPricingImportFlow
        {
            Run = run,
            Clients = new Dictionary<int, WmsClientId> { [4] = ClientId },
            Categories = new Dictionary<int, WmsItemCategoryId>(),
            ExistingModels = new Dictionary<int, WmsPriceModel>(),
            ExistingDistances = new Dictionary<int, WmsPriceDistance>(),
            Persist = (_, _) => Task.CompletedTask,
        };

        await flow.RunAsync(paths[0], paths[1], paths[2], paths[3], paths[4], CancellationToken.None);

        flow.Created.Should().ContainSingle().Which.Description.Should().Be("Erstes");
        run.Findings.CountOf(WmsPricingImportFlow.ClientHasModel).Should().Be(1);
        (report.Imported, report.NotImported).Should().Be((1, 1));
    }

    [Fact]
    public async Task Historie_Fach_ueber_die_Bestandszeile_und_Lauf_ohne_Zeilen_nachgefuellt()
    {
        var day = new DateOnly(2024, 3, 1);
        var present = WmsStockHistoryRun.Create(WmsStockHistoryRunId.New(), ClientId, day, 3m, 10m, 2, [], legacyId: 1);
        var runs = _files.Write(WmsHistoryImport.RunFile,
        [
            With(Row("intWMSStockHistoryQueueID", 1), ("dtmDate", "2024-03-01T23:00:00"), ("intCompDepID", 4), ("decTotalPalette", 3), ("decTotalQty", 10), ("intLocationCount", 2)),
            With(Row("intWMSStockHistoryQueueID", 2), ("dtmDate", "2024-03-02T23:00:00"), ("intCompDepID", 4), ("decTotalPalette", 3), ("decTotalQty", 10), ("intLocationCount", 1)),
        ]);
        var lines = _files.Write(WmsHistoryImport.LineFile,
        [
            HistoryLine(1, run: 1, mapping: 70, type: 7, parent: 40, quantity: 2),
            HistoryLine(2, run: 1, mapping: 71, type: null, parent: null, quantity: 3),
            HistoryLine(3, run: 2, mapping: 40, type: 4, parent: 30, quantity: 4),
        ]);
        var (run, report) = NewRun(WmsHistoryImport.Command);
        var flow = new WmsHistoryImportFlow
        {
            Run = run,
            Clients = new Dictionary<int, WmsClientId> { [4] = ClientId },
            Items = new Dictionary<int, Guid> { [7] = Id(70) },
            LocationKeys = new Dictionary<int, Guid> { [40] = Id(400), [30] = Id(300) },
            ExistingRuns = [(ClientId, day)],
            RunsWithoutLines = new Dictionary<(WmsClientId, DateOnly), WmsStockHistoryRun> { [(ClientId, day)] = present },
            Persist = (_, _) => Task.CompletedTask,
        };

        await flow.RunAsync(runs, lines, CancellationToken.None);

        present.Lines.Should().HaveCount(2, "der ohne Zeilen übernommene Lauf wird mit --with-lines nachgefüllt");
        present.Lines.Single(line => line.Quantity == 2m).LocationId.Should().Be(new StorageLocationId(Id(400)), "Fach = übergeordnete Zuordnung der Bestandszeile");
        present.Lines.Single(line => line.Quantity == 3m).LocationId.Should().BeNull();
        flow.Created.Single().Lines.Single().LocationId.Should().BeNull("intMappingID ist keine Bestandszeile (Art 4), also nicht das Fach selbst");
        report.Updated.Should().Be(1);
        report.Imported.Should().Be(1);
    }

    [Fact]
    public async Task Orte_Kuerzel_Masse_und_Paletten_brechen_den_Befehl_nie_ab()
    {
        var mapping = _files.Write(WmsLocationImport.MappingFile,
        [
            With(Row("intMappingID", 1), ("intParentID", 0), ("intElementID", 5), ("intType", 1)),
            With(Row("intMappingID", 2), ("intParentID", 1), ("intElementID", 6), ("intType", 2)),
            With(Row("intMappingID", 3), ("intParentID", 2), ("intElementID", 7), ("intType", 3)),
            With(Row("intMappingID", 4), ("intParentID", 3), ("intElementID", 8), ("intType", 4)),
        ]);
        var masters = new Dictionary<StorageLocationKind, string>
        {
            [StorageLocationKind.Warehouse] = _files.Write("WMS_tblWarehouse.json", [With(Row("intWarehouseID", 5), ("strName", "Lager"), ("strAbbr", "A-B"))]),
            [StorageLocationKind.Floor] = _files.Write("WMS_tblWarehouseFloor.json", [With(Row("intWFloorID", 6), ("strFloorName", "EG"), ("strAbbr", "E"))]),
            [StorageLocationKind.Rack] = _files.Write("WMS_tblWarehouseRack.json", [With(Row("intWRackID", 7), ("strRackName", "Gestell"), ("strAbbr", "R1"), ("intQtyPalette", -1))]),
            [StorageLocationKind.Bin] = _files.Write("WMS_tblWarehouseBin.json",
                [With(Row("intWBinID", 8), ("strBinName", "Fach"), ("strAbbr", "F1"), ("decLength", 123456789.5m), ("decWidth", 50), ("decHeight", 40))]),
        };
        var (run, _) = NewRun(WmsLocationImport.Command);
        var flow = new WmsLocationImportFlow
        {
            Run = run,
            DepartmentId = Id(9),
            Keys = new WmsKeyBook(WmsLegacyEntities.Location, new Dictionary<int, Guid>()),
            Locations = [],
            Customers = new Dictionary<int, Guid>(),
            Countries = new Dictionary<int, Guid>(),
            Persist = (_, _) => Task.CompletedTask,
        };

        await flow.RunAsync(mapping, masters, CancellationToken.None);

        flow.Keys.Current.Keys.Should().BeEquivalentTo([1, 2, 3, 4]);
        var byKind = flow.Locations.Values.ToDictionary(location => location.Kind);
        byKind[StorageLocationKind.Warehouse].Abbreviation.Should().BeEmpty("WR-31: kein Bindestrich am Lagerhaus");
        (byKind[StorageLocationKind.Rack].Abbreviation, byKind[StorageLocationKind.Rack].PalletCapacity).Should().Be(("R1", (int?)null));
        var bin = byKind[StorageLocationKind.Bin];
        (bin.Abbreviation, bin.BinLengthCm, bin.BinWidthCm, bin.BinHeightCm).Should().Be(("F1", (decimal?)null, (decimal?)50m, (decimal?)40m));
        run.Findings.CountOf(WmsLocationImportFlow.AbbreviationRejected).Should().Be(1);
        run.Findings.CountOf(WmsLocationImportFlow.MeasuresRejected).Should().Be(2);
        WmsLocationImportFlow.ValidMeasure(1.005m).Should().BeNull("höchstens 2 Nachkommastellen");
    }

    [Fact]
    public async Task Sparten_und_Auftragsarten_im_Altsystem_geloescht_oder_wiederhergestellt()
    {
        var client = WmsClient.Create(ClientId, new WmsClientData(4711, "KD", "Kunde AG", Id(5), Id(6), Id(7), null, null, null, null, "lager@example.test", WmsClientTexts.Empty, "ZH", null, string.Empty), legacyId: 4);
        client.AddBranch(1, "B1", "Haupt", string.Empty, legacyId: 60);
        var outgoing = WmsLineType.Create(Guid.CreateVersion7(), 3, "A", "Auslagern", null, true, false);
        var restored = WmsLineType.Create(Guid.CreateVersion7(), 5, "E", "Einlagern", null, false, true);
        restored.MarkDeleted(DateTimeOffset.UtcNow, "Beispiel");
        var (run, report) = NewRun(WmsClientImport.Command);
        var flow = new WmsClientImportFlow
        {
            Run = run,
            Options = WmsImportOptions.Default,
            Customers = new Dictionary<int, Guid>(),
            Dossiers = new Dictionary<Guid, WmsDossierChoice>(),
            Departments = [],
            Users = new WmsUserMatcher([]),
            UserKeys = new WmsKeyBook(WmsLegacyEntities.User, new Dictionary<int, Guid>()),
            Clients = new Dictionary<int, WmsClient> { [4] = client },
            Settings = [],
            LineTypes = new Dictionary<int, WmsLineType> { [3] = outgoing, [5] = restored },
            Persist = (_, _) => Task.CompletedTask,
        };

        await flow.RunAsync(
            _files.Write(WmsClientImport.ClientFile, [Row("intCompDepID", 99, deleted: true)]),
            null,
            _files.Write(WmsClientImport.BranchFile, [With(Row("intCompDepBraID", 60, deleted: true), ("intCompDepID", 4), ("intDepBraNumber", 1))]),
            _files.Write(WmsClientImport.UserFile, []),
            _files.Write(WmsClientImport.LineTypeFile,
            [
                With(Row("intTypeID", 70, deleted: true), ("intValue", 3), ("strAbbr", "A")),
                With(Row("intTypeID", 71), ("intValue", 5), ("strAbbr", "E"), ("strNameDe", "Einlagern")),
            ]),
            CancellationToken.None);

        client.Branches.Single().IsDeleted.Should().BeTrue();
        outgoing.IsDeleted.Should().BeTrue();
        restored.IsDeleted.Should().BeFalse();
        report.Counts.Should().ContainKey("Sparten im Altsystem gelöscht; als gelöscht markiert");
    }

    [Fact]
    public async Task Pruefung_Doppel_ohne_Gruppenart_und_Bestandszeile_einmal()
    {
        _files.Write(WmsItemImport.ItemFile,
        [
            With(Item(7, "A-1", groupType: 1), ("IsSerialNo", 1)),
            Item(8, "a-1", groupType: 2),
        ]);
        _files.Write(WmsSerialImport.SerialFile,
        [
            With(Row("intSerialID", 1), ("intItemID", 7), ("intStatus", 1), ("intMappingID", 71), ("intMappingType", 7), ("intMappingParentID", 40)),
            With(Row("intSerialID", 2), ("intItemID", 7), ("intStatus", 1), ("intMappingID", 71), ("intMappingType", 7), ("intMappingParentID", 40)),
        ]);
        _files.Write(WmsStockImport.DetailFile,
        [
            Detail(1, item: 7, quantity: 2, mapping: 70),
            Detail(1, item: 7, quantity: 2, mapping: 71),
        ]);
        var (run, report) = NewRun(WmsCheck.Command);
        var flow = new WmsCheckFlow
        {
            Run = run,
            Directory = _files.Folder,
            LocationKeys = new Dictionary<int, Guid> { [40] = Id(400) },
            UserKeys = new Dictionary<int, Guid>(),
            Targets = new Dictionary<string, int>(),
        };

        await flow.RunAsync(CancellationToken.None);

        run.Findings.CountOf("Kundenartikel mit doppelter Nummer je Lagerkunde (WR-11)").Should().Be(1, "die Gruppenart entscheidet nicht");
        report.Counts.GetValueOrDefault("Bestand ≠ Zahl der Seriennummern je Artikel und Fach (WR-23; nur Artikel mit Seriennummern)")
            .Should().Be(0, "die doppelt exportierte Bestandszeile zählt einmal (2 Stück, 2 Seriennummern)");
    }

    [Fact]
    public void Eine_Zuordnung_je_Bestandszeile()
    {
        var rows = new (int Detail, int? Mapping, bool Deleted)[] { (1, 72, true), (1, 71, false), (1, 73, false), (2, null, false) };
        var multiple = new List<int>();

        var chosen = WmsLegacyValues.OneMappingPerDetail(rows, row => row.Detail, row => row.Mapping, row => row.Deleted, (row, count) => multiple.Add(count));

        chosen.Should().Equal((1, 71, false), (2, null, false));
        multiple.Should().Equal(3);
    }

    private static Dictionary<string, object?> Item(int id, string number, int groupType) =>
        With(Row("intItemID", id), ("intCompDepID", 4), ("intGroupCompDepID", 4), ("intGroupType", groupType), ("strItemNo", number), ("strNameDe", "Stuhl"), ("IsActive", 1));

    private static Dictionary<string, object?> Detail(int id, int item, decimal quantity, int mapping, bool deletedMapping = false) =>
        With(Row("intDetailID", id), ("intItemID", item), ("decQty", quantity), ("intMappingID", mapping), ("intParentID", 40), ("strMappingStatus", deletedMapping ? "D" : "A"));

    private static Dictionary<string, object?> Line(int id, int task, int lineType, int status) =>
        With(Row("intOrderDID", id), ("intOrderID", 10), ("intOrderTaskID", task), ("intItemID", 7), ("decQty", 1), ("intOrderTyp", lineType), ("intStatus", status), ("intGroupType", 1));

    private static Dictionary<string, object?> Price(int id, int step, decimal price) =>
        With(Row("intItemPriceModelDID", id), ("intItemPriceModelID", 1), ("intItemCatID", 41), ("intItemPriceModelDistanceID", 21), ("intItemPriceModelStepsID", step), ("decPrice", price));

    private static Dictionary<string, object?> HistoryLine(int id, int run, int mapping, int? type, int? parent, decimal quantity) =>
        With(Row("intWMSStockHistoryDetailID", id), ("intWMSStockHistoryQueueID", run), ("intItemID", 7), ("intMappingID", mapping), ("intMappingType", type), ("intMappingParentID", parent),
            ("strWarehouseLocation", "H1-01"), ("decQty", quantity), ("strItemNo", "A-1"), ("strItemDesc", "Stuhl"));

    private static WmsOrderImportFlow OrderFlow(OrderImportRun run, WmsClient client, Dictionary<int, WmsOrder> existing, List<(WmsOrderLink, Guid, int[])> links, bool withSecondTask)
    {
        var tasks = new Dictionary<int, OrderTaskTarget> { [200] = new(Id(2000), Id(1000), false, false) };
        if (withSecondTask)
        {
            tasks[201] = new(Id(2001), Id(1000), false, false);
        }

        return new WmsOrderImportFlow
        {
            Run = run,
            Options = WmsImportOptions.Default,
            Clients = new Dictionary<int, WmsClient> { [4] = client },
            OrdersAsync = (_, _) => Task.FromResult<IReadOnlyDictionary<int, OrderTarget>>(new Dictionary<int, OrderTarget> { [100] = new(Id(1000), false) }),
            TasksAsync = (_, _) => Task.FromResult<IReadOnlyDictionary<int, OrderTaskTarget>>(tasks),
            PositionsAsync = (_, _) => Task.FromResult<IReadOnlyDictionary<int, Guid>>(new Dictionary<int, Guid> { [900] = Id(9000) }),
            Items = new Dictionary<int, WmsItemId> { [7] = WmsItemId.From(Id(70)) },
            Users = new WmsUserMatcher([(Id(30), 555, "anna")]),
            Existing = existing,
            UsedOrders = [.. existing.Values.Select(order => order.OrderId)],
            UsedTasks = [.. existing.Values.SelectMany(order => order.Tasks).Select(task => task.TaskId)],
            Keys = new[] { WmsLegacyEntities.Order, WmsLegacyEntities.Task, WmsLegacyEntities.Position }
                .ToDictionary(entity => entity, entity => new WmsKeyBook(entity, new Dictionary<int, Guid>())),
            Persist = (_, _) => Task.CompletedTask,
            LinkAsync = (link, target, ids, _) =>
            {
                links.Add((link, target, [.. ids]));
                return Task.FromResult(ids.Count);
            },
        };
    }
}
#endif
