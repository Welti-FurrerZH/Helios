#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Tests.Import;
using Microsoft.EntityFrameworkCore;
using static Helios.Modules.Warehouse.Tests.Import.WarehouseImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Import;

/// <summary>
/// Der Ablauf des Befehls «customer-goods» ohne Datenbank (Paket KV; Entwurf Kundenlager 7): Güter vor dem
/// Journal, Zuordnung der alten Schlüssel, Sonderregeln aus 7.3 mit Zählung, Kundenlager-Positionen, Belegung,
/// Zähler und Wiederholbarkeit. Alle Nummern, Namen und Werte sind frei erfunden.
/// </summary>
public sealed class CustomerGoodsImportFlowTests : IDisposable
{
    private static readonly Guid _customer8 = Id(8);
    private static readonly Guid _user3 = Id(3);
    private static readonly StorageLocationId _bin = new(Id(930));
    private static readonly StorageLocationId _deletedBin = new(Id(940));

    private readonly WarehouseImportTestFiles _files = new();
    private readonly WarehouseLocationIndex _locations = new(
    [
        Entry(900, null, StorageLocationKind.Warehouse, "Lager A", 100, 1),
        Entry(910, 900, StorageLocationKind.Floor, "EG", 110, 10),
        Entry(920, 910, StorageLocationKind.Rack, "R1", 120, 20),
        Entry(930, 920, StorageLocationKind.Bin, "F1", 130, 30),
        Entry(940, 920, StorageLocationKind.Bin, "F2", 140, 40, deleted: true),
    ]);

    private readonly Dictionary<int, CustomerGoodsLine> _lines = new()
    {
        [500] = Line(500, RentAccountKind.CustomerStorage, position: 600),
        [501] = Line(501, RentAccountKind.CustomerStorage, position: 600),
        [502] = Line(502, RentAccountKind.Rent, position: 602),
        [503] = Line(503, RentAccountKind.CustomerStorage, position: 603, deleted: true),
        [504] = Line(504, RentAccountKind.CustomerStorage, position: 601),
        [505] = Line(505, RentAccountKind.CustomerStorage, position: null),
    };

    private readonly List<CustomerGood> _goods = [];
    private readonly List<GoodsJournalEntry> _entries = [];
    private readonly List<CustomerStoragePosition> _positions = [];
    private readonly List<IReadOnlyCollection<StorageLocationId>> _replaced = [];
    private readonly List<long> _raised = [];
    private int _saves;

    public void Dispose() => _files.Dispose();

    private static CustomerGoodsLine Line(int legacyId, RentAccountKind kind, int? position, bool deleted = false) =>
        new(new RentAccountLineId(Id(legacyId)), legacyId, kind, false, position is { } positionId ? Id(positionId) : null, Id(700), deleted);

    private static Dictionary<string, object?> Good(int id, params (string Column, object? Value)[] values)
    {
        var row = Row(LegacyGoodRow.IdColumn, id);
        foreach (var column in LegacyGoodRow.Columns)
        {
            row.TryAdd(column, null);
        }

        row["intCustomerID"] = 8;
        row["intUniqueNo"] = 1000 + id;
        row["intRentAccountDID"] = 0;
        row["intMappingID"] = 0;
        row["intStatus"] = 0;
        row["intCustomsID"] = 0;
        row["intObjectType"] = 0;
        row["decQty"] = 1m;
        row["decQtyReturned"] = 0m;
        row["decWeightNet"] = 0m;
        row["dtmDateEntered"] = "2020-02-03T00:00:00";
        foreach (var (column, value) in values)
        {
            row[column] = value;
        }

        return row;
    }

    private static Dictionary<string, object?> Journal(int id, int good, params (string Column, object? Value)[] values)
    {
        var row = Row(LegacyGoodsJournalRow.IdColumn, id);
        foreach (var column in LegacyGoodsJournalRow.Columns)
        {
            row.TryAdd(column, null);
        }

        row["intCustGoodsID"] = good;
        row["intOrderID"] = 0;
        row["intMoveType"] = 1;
        row["decQty"] = 2m;
        row["strText"] = "Einlagerung";
        row["dtmValDate"] = "2020-01-02T00:00:00";
        row["dtmMoveDate"] = "2020-01-02T00:00:00";
        row["dtmMoveTime"] = "1900-01-01T09:30:00";
        row["intMappingIDFrom"] = 0;
        row["intMappingIDTo"] = 130;
        row["intUserID"] = 3;
        row["intCustomerID"] = 8;
        foreach (var (column, value) in values)
        {
            row[column] = value;
        }

        return row;
    }

    private async Task<OrderImportReport> RunAsync(
        IEnumerable<Dictionary<string, object?>> goods,
        IEnumerable<Dictionary<string, object?>>? journal = null,
        bool dryRun = false,
        long? legacyCounter = 5000,
        long? currentCounter = null,
        IReadOnlyList<CustomerGoodsExistingGood>? existingGoods = null,
        IReadOnlySet<int>? existingJournal = null,
        IReadOnlySet<Guid>? linkedPositions = null,
        CustomerGoodsOccupancySource? occupancy = null,
        Func<IReadOnlyCollection<StorageLocationId>, Task>? replace = null,
        Func<Task>? save = null,
        int occupancyRowsPerBatch = CustomerGoodsOccupancyPlanner.MaxRowsPerBatch)
    {
        var goodsPath = _files.Write(LegacyGoodRow.FileName, goods);
        var journalPath = _files.Write(LegacyGoodsJournalRow.FileName, journal ?? []);
        var (run, report) = NewRun(CustomerGoodsImport.Command, dryRun);
        var flow = new CustomerGoodsImportFlow
        {
            Run = run,
            Customers = new Dictionary<int, Guid> { [8] = _customer8, [9] = Id(9) },
            Users = new Dictionary<int, Guid> { [3] = _user3 },
            Locations = _locations,
            Lines = _lines,
            LegacyCounter = legacyCounter,
            LoadGoods = _ => Task.FromResult(existingGoods ?? []),
            LoadJournalIds = (_, _) => Task.FromResult(existingJournal ?? new HashSet<int>()),
            LoadOrders = (_, _) => Task.FromResult<IReadOnlyDictionary<int, OrderTarget>>(new Dictionary<int, OrderTarget>
            {
                [70] = new(Id(70), false),
                [71] = new(Id(71), true),
            }),
            LoadLinkedPositions = _ => Task.FromResult(linkedPositions ?? new HashSet<Guid>()),
            LoadOccupancy = _ => Task.FromResult(occupancy ?? new CustomerGoodsOccupancySource([], [])),
            LoadCounter = _ => Task.FromResult(currentCounter),
            AddGood = _goods.Add,
            AddJournalEntry = _entries.Add,
            AddPosition = _positions.Add,
            ReplaceOccupancy = (ids, _) =>
            {
                _replaced.Add(ids);
                return replace?.Invoke(ids) ?? Task.CompletedTask;
            },
            RaiseCounter = (target, _) =>
            {
                _raised.Add(target);
                return Task.CompletedTask;
            },
            Save = _ =>
            {
                _saves++;
                return save?.Invoke() ?? Task.CompletedTask;
            },
            Clear = () => { },
            OccupancyRowsPerBatch = occupancyRowsPerBatch,
        };

        await flow.RunAsync(goodsPath, journalPath, CancellationToken.None);
        return report;
    }

    private CustomerGood GoodOf(int legacyId) => _goods.Should().ContainSingle(good => good.LegacyId == legacyId).Subject;

    private GoodsJournalEntry EntryOf(int legacyId) => _entries.Should().ContainSingle(entry => entry.LegacyId == legacyId).Subject;

    [Fact]
    public async Task Gut_mit_Kunde_Ort_Zeile_Kiste_und_Pruefspalten()
    {
        await RunAsync(
        [
            Good(
                1,
                ("intMappingID", 130),
                ("intRentAccountDID", 501),
                ("intUniqueNo", 1001),
                ("intLabelNo", 600_123),
                ("decQty", 3m),
                ("decQtyReturned", 1m),
                ("decWeightNet", 12.5m),
                ("strDescription", " Kiste Bücher "),
                ("strOwner", "Beispiel AG")),
            Good(2, ("intObjectType", 12), ("intLabelNo", 5), ("dtmDateEntered", "1900-01-01T00:00:00")),
        ]);

        var good = GoodOf(1);
        good.CustomerId.Should().Be(_customer8);
        good.UniqueNumber.Should().Be(1001);
        good.LabelNumber.Should().Be(600_123);
        good.IsCrate.Should().BeTrue("Etiketten-Nr. ab 600'000");
        good.LocationId.Should().Be(_bin);
        good.RentAccountLineId.Should().Be(new RentAccountLineId(Id(501)));
        good.Quantity.Should().Be(3m);
        good.ReturnedQuantity.Should().Be(1m);
        good.Balance.Should().Be(2m);
        good.NetWeight.Should().Be(12.5m);
        good.Description.Should().Be("Kiste Bücher");
        good.Owner.Should().Be("Beispiel AG");
        good.StoredSince.Should().Be(new DateOnly(2020, 2, 3));
        good.TenantId.Should().Be(Tenant);
        good.CreatedBy.Should().Be("Muster");
        good.IsDeleted.Should().BeFalse();

        var crate = GoodOf(2);
        crate.IsCrate.Should().BeTrue("Objektart 12");
        crate.StoredSince.Should().BeNull("01.01.1900 heisst leer");
        crate.LocationId.Should().BeNull();
        _saves.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Ohne_Kunde_weder_Gut_noch_Journal()
    {
        var report = await RunAsync(
            [Good(3, ("intCustomerID", 77)), Good(4)],
            [Journal(30, 3), Journal(40, 4)]);

        _goods.Select(good => good.LegacyId).Should().Equal(4);
        _entries.Select(entry => entry.LegacyId).Should().Equal(40);
        report.NotImported.Should().Be(2);
        report.Issues.Should().Contain(issue => issue.StartsWith("intCustomerID: 1 Schlüssel ohne Kunde", StringComparison.Ordinal) && issue.Contains("77", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("intCustGoodsID: 1 Schlüssel ohne Gut", StringComparison.Ordinal) && issue.Contains("intGoodsJournalID: 30", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Doppelte_oder_ungueltige_Nr_erhaelt_eine_neue_ueber_GOODS_UNo()
    {
        var report = await RunAsync(
            [Good(4, ("intUniqueNo", 2000)), Good(5, ("intUniqueNo", 2000)), Good(6, ("intUniqueNo", 0))],
            legacyCounter: 5000);

        GoodOf(4).UniqueNumber.Should().Be(2000, "die erste Zeile behält die Nr.");
        GoodOf(5).UniqueNumber.Should().Be(5001);
        GoodOf(6).UniqueNumber.Should().Be(5002);
        report.Issues.Should().Contain(issue => issue.Contains("2 × intUniqueNo doppelt oder ungültig", StringComparison.Ordinal)
            && issue.Contains("5: 2000 → 5001", StringComparison.Ordinal)
            && issue.Contains("6: 0 → 5002", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Neue_Nr_liegt_auch_ueber_den_Nummern_des_neuen_Systems()
    {
        await RunAsync(
            [Good(7, ("intUniqueNo", 300))],
            legacyCounter: 100,
            existingGoods: [new CustomerGoodsExistingGood(new CustomerGoodId(Id(77)), null, 300), new CustomerGoodsExistingGood(new CustomerGoodId(Id(78)), null, 8000)]);

        GoodOf(7).UniqueNumber.Should().Be(8001, "300 ist im neuen System schon vergeben (auch ohne alten Schlüssel)");
    }

    [Fact]
    public async Task Zeile_nur_der_Art_2_sonst_ohne_Zeile_mit_Bericht()
    {
        var report = await RunAsync(
        [
            Good(10, ("intRentAccountDID", 502)),
            Good(11, ("intRentAccountDID", 999)),
            Good(12, ("intRentAccountDID", 503)),
            Good(13, ("intRentAccountDID", null), ("intCustomsID", null)),
            Good(14, ("intCustomsID", 4)),
        ]);

        _goods.Where(good => good.LegacyId != 12).Should().OnlyContain(good => good.RentAccountLineId == null);
        GoodOf(12).RentAccountLineId.Should().Be(new RentAccountLineId(Id(503)), "eine gelöschte Zeile ist bekannt und bleibt verknüpft (7.3)");
        report.Issues.Should().Contain(issue => issue.Contains(CustomerGoodsImportFlow.LineOfRentAccount, StringComparison.Ordinal) && issue.Contains("intCustGoodsID: 10", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("intRentAccountDID: 1 Schlüssel ohne Mietkonto-Zeile", StringComparison.Ordinal) && issue.Contains("999", StringComparison.Ordinal));
        report.Issues.Should().Contain($"1 × {CustomerGoodsImportFlow.LineDeleted} (intCustGoodsID: 12).");
        report.Counts["intRentAccountDID NULL (F-KL-22), übernommen ohne Zeile"].Should().Be(1);
        report.Counts["intCustomsID NULL (F-KL-22), übernommen"].Should().Be(1);
        report.Counts[CustomerGoodsImportFlow.CustomsDropped].Should().Be(1);
        GoodOf(14).FineArtDetails.Should().Be("""{"intCustomsID":4}""", "der Wert bleibt aufbewahrt");
    }

    [Fact]
    public async Task Status_1_oder_3_ohne_Lagerort_heisst_nicht_an_Lager_mit_Ruecknahme_0()
    {
        var report = await RunAsync(
        [
            Good(20, ("intStatus", 1), ("decQty", 4m), ("decQtyReturned", 4m)),
            Good(21, ("intStatus", 3), ("intMappingID", 130), ("decQty", 4m), ("decQtyReturned", 1m)),
        ]);

        GoodOf(20).ReturnedQuantity.Should().Be(0m);
        GoodOf(20).IsStored.Should().BeFalse();
        GoodOf(21).ReturnedQuantity.Should().Be(1m, "mit Lagerort gilt F-KL-04 nicht");
        report.Counts[CustomerGoodsImportFlow.ReturnedReset].Should().Be(1);
    }

    [Fact]
    public async Task Unbekannter_Ort_mit_Saldo_und_geloeschter_Ort_im_Bericht()
    {
        var report = await RunAsync(
        [
            Good(22, ("intMappingID", 135), ("decQty", 2m)),
            Good(23, ("intMappingID", 136), ("decQty", 2m), ("decQtyReturned", 2m)),
            Good(24, ("intMappingID", 140)),
        ]);

        GoodOf(22).LocationId.Should().BeNull();
        GoodOf(24).LocationId.Should().Be(_deletedBin, "der Ort bleibt, der Bericht nennt ihn");
        report.Issues.Should().Contain(issue => issue.Contains(CustomerGoodsImportFlow.StoredWithoutLocation, StringComparison.Ordinal)
            && issue.Contains("intCustGoodsID: 22)", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("intMappingID: 2 Schlüssel ohne Lagerort", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(CustomerGoodsImportFlow.LocationDeleted, StringComparison.Ordinal) && issue.Contains("intCustGoodsID: 24", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FineArtDetails_nur_mit_nicht_leeren_Werten_und_Zaehlung_je_Feld()
    {
        var report = await RunAsync(
        [
            Good(
                25,
                ("strArtist", "Muster"),
                ("decValue", 0m),
                ("intObjectType", 12),
                ("dtmCustomsNoIN", "1900-01-01T00:00:00"),
                ("strReserve1", "  "),
                ("strCreationYear", "1900"),
                ("IsSwissExportGoods", 0)),
            Good(26),
        ]);

        GoodOf(25).FineArtDetails.Should().Be("""{"strArtist":"Muster","intObjectType":12,"strCreationYear":"1900"}""");
        GoodOf(26).FineArtDetails.Should().BeNull();
        report.Counts["FineArtDetails Gut: strArtist"].Should().Be(1);
        report.Counts["FineArtDetails Gut: intObjectType"].Should().Be(1);
        report.Counts.Should().NotContainKey("FineArtDetails Gut: decValue");
    }

    [Fact]
    public async Task Etiketten_Nr_je_Kunde_doppelt_bleibt_und_steht_im_Bericht()
    {
        var report = await RunAsync([Good(27, ("intLabelNo", 15)), Good(28, ("intLabelNo", 15)), Good(29, ("intLabelNo", 15), ("intCustomerID", 9))]);

        _goods.Should().OnlyContain(good => good.LabelNumber == 15);
        report.Issues.Should().Contain($"1 × {CustomerGoodsImportFlow.LabelTwice} (intCustGoodsID: 28).");
    }

    [Fact]
    public async Task Geloeschte_Gueter_zaehlen_bei_doppelten_Etiketten_nicht()
    {
        // Entwurf 3.7: eindeutig nur unter den nicht gelöschten Gütern des Kunden.
        var report = await RunAsync(
        [
            Good(30, ("intLabelNo", 16), ("dbStatus", "D")),
            Good(31, ("intLabelNo", 16)),
            Good(32, ("intLabelNo", 16), ("dbStatus", "D")),
        ]);

        _goods.Should().HaveCount(3).And.OnlyContain(good => good.LabelNumber == 16);
        report.Issues.Should().NotContain(issue => issue.Contains(CustomerGoodsImportFlow.LabelTwice, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Gut_an_Lager_mit_Bestand_ohne_gueltige_Zeile_steht_mit_Schluessel_im_Bericht()
    {
        var report = await RunAsync(
        [
            Good(40, ("intMappingID", 130), ("intRentAccountDID", 0), ("decQty", 2m)),
            Good(41, ("intMappingID", 130), ("intRentAccountDID", null), ("decQty", 2m)),
            Good(42, ("intMappingID", 130), ("intRentAccountDID", 502), ("decQty", 2m)),
            Good(43, ("intMappingID", 130), ("intRentAccountDID", 999), ("decQty", 2m)),
            Good(44, ("intMappingID", 130), ("intRentAccountDID", 503), ("decQty", 2m)),
            Good(45, ("intMappingID", 130), ("intRentAccountDID", 504), ("decQty", 2m)),
            Good(46, ("intRentAccountDID", 0), ("decQty", 2m)),
            Good(47, ("intMappingID", 130), ("intRentAccountDID", 0), ("decQty", 2m), ("dbStatus", "D")),
            Good(48, ("intMappingID", 135), ("intRentAccountDID", 0), ("decQty", 2m)),
        ]);

        report.Issues.Should().Contain($"5 × {CustomerGoodsImportFlow.StoredWithoutLine} (intCustGoodsID: 40, 41, 42, 43, 44).");
        GoodOf(45).RentAccountLineId.Should().Be(new RentAccountLineId(Id(504)), "gültige Zeile der Art 2");
        GoodOf(46).IsStored.Should().BeFalse("ohne Ort nicht an Lager, Menge änderbar");
        GoodOf(48).IsStored.Should().BeFalse("unbekannter Ort: eigener Befund «an Lager ohne Lagerort»");
    }

    [Fact]
    public async Task Gut_an_Lager_ohne_Bestand_steht_mit_Schluessel_im_Bericht()
    {
        var report = await RunAsync(
        [
            Good(50, ("intMappingID", 130), ("intRentAccountDID", 504), ("decQty", 3m), ("decQtyReturned", 3m)),
            Good(51, ("intMappingID", 130), ("decQty", 0m)),
            Good(52, ("intMappingID", 130), ("intRentAccountDID", 504), ("decQty", 1m), ("decQtyReturned", 2m)),
            Good(53, ("intMappingID", 130), ("intRentAccountDID", 504), ("decQty", 1m)),
            Good(54, ("intMappingID", 130), ("decQty", 0m), ("dbStatus", "D")),
        ]);

        GoodOf(50).IsStored.Should().BeTrue("übernommen wie gespeichert");
        GoodOf(50).Balance.Should().Be(0m);
        report.Issues.Should().Contain($"3 × {CustomerGoodsImportFlow.StoredWithoutBalance} (intCustGoodsID: 50, 51, 52).");
        report.Issues.Should().NotContain(issue => issue.Contains(CustomerGoodsImportFlow.StoredWithoutLine, StringComparison.Ordinal),
            "ohne Bestand lassen sich die Güter löschen, übertragen oder mit Menge 0 auslagern");
    }

    [Fact]
    public async Task Nr_aus_einer_frueheren_Uebernahme_die_das_Altsystem_inzwischen_selbst_vergab_wird_gemeldet()
    {
        // Erster Lauf: Gut 5 (Nr. 2000 doppelt) erhielt 5001. Danach vergab das Altsystem 5001 an das neue Gut 9.
        var report = await RunAsync(
            [Good(4, ("intUniqueNo", 2000)), Good(5, ("intUniqueNo", 2000)), Good(9, ("intUniqueNo", 5001)), Good(10, ("intUniqueNo", 4000))],
            legacyCounter: 6000,
            existingGoods:
            [
                new CustomerGoodsExistingGood(new CustomerGoodId(Id(4004)), 4, 2000),
                new CustomerGoodsExistingGood(new CustomerGoodId(Id(4005)), 5, 5001),
                new CustomerGoodsExistingGood(new CustomerGoodId(Id(4010)), null, 4000),
            ]);

        GoodOf(9).UniqueNumber.Should().Be(6001);
        GoodOf(10).UniqueNumber.Should().Be(6002);
        report.Issues.Should().Contain($"2 × {CustomerGoodsImportFlow.NumberTakenInHelios} (intCustGoodsID: 9, 10).");
        report.Issues.Should().Contain(issue => issue.Contains("2 × intUniqueNo doppelt oder ungültig", StringComparison.Ordinal)
            && issue.Contains("9: 5001 → 6001", StringComparison.Ordinal)
            && issue.EndsWith("gehört deshalb in eine leere Datenbank.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Echte_Doppel_im_Altsystem_sind_keine_Kollision_mit_dem_neuen_System()
    {
        var report = await RunAsync(
            [Good(4, ("intUniqueNo", 2000)), Good(5, ("intUniqueNo", 2000))],
            existingGoods: [new CustomerGoodsExistingGood(new CustomerGoodId(Id(4004)), 4, 2000)]);

        GoodOf(5).UniqueNumber.Should().Be(5001);
        report.Issues.Should().NotContain(issue => issue.Contains(CustomerGoodsImportFlow.NumberTakenInHelios, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Journal_mit_Auftrag_Orten_Benutzer_Kunde_Zeit_und_Valuta()
    {
        var report = await RunAsync(
            [Good(1, ("intMappingID", 130))],
            [
                Journal(10, 1, ("intOrderID", 70), ("dtmValDate", "1900-01-01T00:00:00"), ("strCustomsNo", "Z-1")),
                Journal(11, 1, ("intOrderID", 71), ("intMoveType", 3), ("intMappingIDFrom", 130), ("intMappingIDTo", 999)),
                Journal(12, 1, ("intMoveType", 6), ("intUserID", 44), ("dtmMoveDate", null), ("dtmCreatedDate", "2021-03-04T10:00:00")),
                Journal(13, 1, ("intMappingIDFrom", 130)),
            ]);

        var stored = EntryOf(10);
        stored.GoodId.Should().Be(GoodOf(1).Id);
        stored.OrderId.Should().Be(Id(70));
        stored.CustomerId.Should().Be(_customer8);
        stored.UserId.Should().Be(_user3);
        stored.Movement.Should().Be(1);
        stored.Quantity.Should().Be(2m);
        stored.Text.Should().Be("Einlagerung");
        stored.FromLocationId.Should().BeNull();
        stored.ToLocationId.Should().Be(_bin);
        stored.MovedAt.Should().Be(new DateTimeOffset(2020, 1, 2, 8, 30, 0, TimeSpan.Zero), "09:30 Schweizer Zeit");
        stored.ValueDate.Should().Be(new DateOnly(2020, 1, 2), "Valuta leer: Tag der Bewegung");
        stored.FineArtDetails.Should().Be("""{"strCustomsNo":"Z-1"}""");
        stored.TenantId.Should().Be(Tenant);

        var relocated = EntryOf(11);
        relocated.OrderId.Should().BeNull("der Auftrag ist gelöscht");
        relocated.Movement.Should().Be(3);
        relocated.FromLocationId.Should().Be(_bin);
        relocated.ToLocationId.Should().BeNull("Zuordnung 999 unbekannt");

        var unknown = EntryOf(12);
        unknown.Movement.Should().Be(6, "5 bis 7 bleiben wie gespeichert");
        unknown.UserId.Should().BeNull();
        unknown.MovedAt.Should().Be(new DateTimeOffset(2021, 3, 4, 9, 0, 0, TimeSpan.Zero), "ohne Datum der Bewegung das Erstelldatum");

        report.Counts["Valuta leer; Datum der Bewegung übernommen"].Should().Be(1);
        report.Counts["Auftrag fehlt oder gelöscht, übernommen ohne Auftrag"].Should().Be(1);
        report.Counts["Bewegungsart 6 übernommen wie gespeichert"].Should().Be(1);
        report.Counts["Einlagerung mit «von» (Doppel-Einlagerung, F-KL-08) übernommen wie gespeichert"].Should().Be(1);
        report.Counts["FineArtDetails Journal: strCustomsNo"].Should().Be(1);
        report.Issues.Should().Contain(issue => issue.StartsWith("intUserID: 1 Schlüssel ohne Benutzer", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("intMappingIDTo: 1 Schlüssel ohne Lagerort", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Geloeschte_Zeilen_als_geloescht_andere_Firmen_gezaehlt()
    {
        var report = await RunAsync(
            [Good(1, ("dbStatus", "D")), Good(2, ("intCompanyID", 2))],
            [Journal(10, 1, ("dbStatus", "D")), Journal(20, 2, ("intCompanyID", 2))]);

        GoodOf(1).IsDeleted.Should().BeTrue();
        GoodOf(1).DeletedBy.Should().Be("altsystem:Beispiel");
        EntryOf(10).IsDeleted.Should().BeTrue();
        _goods.Should().ContainSingle();
        _entries.Should().ContainSingle();
        report.OtherCompany.Should().Be(2);
        report.Counts["tblCustRentGoods: gelöscht übernommen"].Should().Be(1);
        report.Counts["tblCustRentGoodsJournal: gelöscht übernommen"].Should().Be(1);
    }

    [Fact]
    public async Task Ein_zweiter_Lauf_aendert_keine_uebernommene_Zeile()
    {
        var report = await RunAsync(
            [Good(1), Good(2)],
            [Journal(10, 1), Journal(11, 2)],
            existingGoods: [new CustomerGoodsExistingGood(new CustomerGoodId(Id(4001)), 1, 1001)],
            existingJournal: new HashSet<int> { 10 });

        _goods.Select(good => good.LegacyId).Should().Equal(2);
        _entries.Select(entry => entry.LegacyId).Should().Equal(11);
        report.Unchanged.Should().Be(2);
        report.Imported.Should().Be(2);
    }

    [Fact]
    public async Task Journal_eines_schon_uebernommenen_Guts_haengt_an_dessen_Id()
    {
        await RunAsync(
            [Good(1)],
            [Journal(10, 1)],
            existingGoods: [new CustomerGoodsExistingGood(new CustomerGoodId(Id(4001)), 1, 1001)]);

        EntryOf(10).GoodId.Should().Be(new CustomerGoodId(Id(4001)));
    }

    [Fact]
    public async Task Positionen_je_Auftragsposition_die_Zeile_mit_dem_hoechsten_Schluessel()
    {
        var report = await RunAsync([Good(1)], linkedPositions: new HashSet<Guid> { Id(601) });

        var position = _positions.Should().ContainSingle().Subject;
        position.PositionId.Should().Be(Id(600));
        position.LineId.Should().Be(new RentAccountLineId(Id(501)));
        position.OrderId.Should().Be(Id(700));
        position.TenantId.Should().Be(Tenant);
        position.CreatedBy.Should().Be(ImportUser.Name);
        report.Counts["Kundenlager-Positionen verknüpft"].Should().Be(1);
        report.Counts["Kundenlager-Positionen schon verknüpft"].Should().Be(1);
        report.Counts[CustomerGoodsImportFlow.LineWithoutPosition].Should().Be(1, "Zeile 505; die gelöschte 503 zählt nicht");
        report.Issues.Should().Contain($"1 × {CustomerGoodsImportFlow.SeveralLines} (intRentAccountDID: 500).");
    }

    [Fact]
    public async Task Positionen_werden_je_5000_gespeichert()
    {
        for (var index = 0; index < CustomerGoodsImportFlow.BlockSize + 1; index++)
        {
            _lines[100_000 + index] = Line(100_000 + index, RentAccountKind.CustomerStorage, position: 200_000 + index);
        }

        var report = await RunAsync([Good(1)]);

        _positions.Should().HaveCount(CustomerGoodsImportFlow.BlockSize + 3);
        report.Counts["Kundenlager-Positionen verknüpft"].Should().Be(CustomerGoodsImportFlow.BlockSize + 3);
        _saves.Should().Be(3, "ein Block Güter, zwei Blöcke Positionen");
        report.Batches.Should().Be(3);
    }

    [Fact]
    public async Task Belegung_je_Gruppe_ersetzt_und_gespeichert()
    {
        var other = new StorageLocationId(Id(931));
        var report = await RunAsync(
            [Good(1)],
            occupancy: new CustomerGoodsOccupancySource(
                [new CustomerGoodsStored(1, _bin), new CustomerGoodsStored(2, _bin)],
                [new CustomerGoodsOccupied(other, 1)]));

        _replaced.Should().ContainSingle().Which.Should().Equal(_bin, other);
        report.Counts["Belegung: Güter an Lager"].Should().Be(2);
        report.Counts["Belegung: Orte ersetzt"].Should().Be(2);
    }

    [Fact]
    public async Task Scheitert_die_Belegung_eines_Orts_ist_der_Lauf_fehlgeschlagen()
    {
        var report = await RunAsync(
            [Good(1)],
            occupancy: new CustomerGoodsOccupancySource([new CustomerGoodsStored(1, _bin)], []),
            replace: _ => throw new InvalidOperationException("Der Ort hätte mehr als 10000 Belegungen."));

        report.Failed.Should().Be(1);
        report.Issues.Should().Contain(issue => issue.StartsWith("Belegung von 1 Orten nicht ersetzt", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Scheitert_das_Speichern_einer_Gruppe_geht_der_Lauf_mit_der_naechsten_weiter()
    {
        var other = new StorageLocationId(Id(931));
        var report = await RunAsync(
            [Good(1)],
            occupancy: new CustomerGoodsOccupancySource([new CustomerGoodsStored(1, _bin), new CustomerGoodsStored(2, other)], []),
            save: () => _replaced.Count == 1
                ? throw new DbUpdateException("Fehler beim Speichern.", new InvalidOperationException("23505: doppelter Schlüssel"))
                : Task.CompletedTask,
            occupancyRowsPerBatch: 1);

        _replaced.Should().HaveCount(2, "zwei Gruppen");
        report.Failed.Should().Be(1);
        report.Issues.Should().Contain("Belegung von 1 Orten nicht gespeichert: 23505: doppelter Schlüssel");
        report.Counts["Belegung: Orte ersetzt"].Should().Be(1, "nur die zweite Gruppe");
        _raised.Should().ContainSingle("der Lauf geht bis zum Zähler weiter");
    }

    [Fact]
    public async Task Zaehler_auf_das_Groesste_aus_GOODS_UNo_hoechster_Nr_und_Stand()
    {
        await RunAsync([Good(1, ("intUniqueNo", 6000))], legacyCounter: 5000, currentCounter: 10);

        _raised.Should().Equal(6000L);
    }

    [Fact]
    public async Task Zaehler_wird_nie_gesenkt()
    {
        var report = await RunAsync([Good(1)], legacyCounter: 5000, currentCounter: 7000);

        _raised.Should().BeEmpty();
        report.Issues.Should().Contain(issue => issue.StartsWith("Zähler goods-unique: GOODS_UNo 5000, höchste Nr. 1001, bisher 7000, neu 7000", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ohne_GOODS_UNo_folgt_der_Zaehler_der_hoechsten_Nr()
    {
        var report = await RunAsync([Good(1)], legacyCounter: null);

        _raised.Should().Equal(1001L);
        report.Issues.Should().Contain("GOODS_UNo fehlt in xst_AutoId.json; der Zähler folgt der höchsten Nr.");
    }

    [Fact]
    public async Task Der_Probelauf_prueft_alles_und_speichert_nichts()
    {
        var report = await RunAsync(
            [Good(1, ("intMappingID", 130))],
            [Journal(10, 1)],
            dryRun: true,
            occupancy: new CustomerGoodsOccupancySource([new CustomerGoodsStored(1, _bin)], []));

        _saves.Should().Be(0);
        _raised.Should().BeEmpty();
        report.Imported.Should().Be(2);
        report.Batches.Should().Be(0);
        _replaced.Should().ContainSingle();
        report.Issues.Should().Contain(issue => issue.EndsWith("(Probelauf, nicht gesetzt).", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Fremder_Export_bricht_vor_dem_Speichern_ab()
    {
        var foreign = Good(1);
        foreign.Remove("strArtist");

        var act = () => RunAsync([foreign]);

        await act.Should().ThrowAsync<InvalidDataException>()
            .WithMessage("tblCustRentGoods.json stammt nicht aus dem Export customer-goods*strArtist*");
        _saves.Should().Be(0);
    }

    [Fact]
    public async Task Ein_nicht_nach_Gut_sortiertes_Journal_bricht_ab()
    {
        var act = () => RunAsync([Good(1), Good(2)], [Journal(10, 1), Journal(20, 2), Journal(11, 1)]);

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*nicht nach Gruppen sortiert*");
        _goods.Should().BeEmpty();
    }
}
#endif
