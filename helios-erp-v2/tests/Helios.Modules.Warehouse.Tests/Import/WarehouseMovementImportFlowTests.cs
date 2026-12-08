#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using static Helios.Modules.Warehouse.Tests.Import.WarehouseImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Import;

/// <summary>
/// Der Ablauf des Befehls «warehouse-movements» ohne Datenbank (Paket LU; Entwurf Lager 7): Stichjahr,
/// Menge wie gespeichert (auch 0, R-L50), Vorgänge je <c>intQueueID</c>, Rücknahme, Orte und Pfade,
/// Auftragsposition, Zählung und Wiederholbarkeit. Alle Nummern und Namen sind frei erfunden.
/// </summary>
public sealed class WarehouseMovementImportFlowTests : IDisposable
{
    private static readonly Guid _item50 = Id(50);
    private static readonly Guid _user3 = Id(3);
    private static readonly Guid _customer8 = Id(8);
    private static readonly StorageLocationId _bin = new(Id(930));

    private readonly WarehouseImportTestFiles _files = new();
    private readonly WarehouseLocationIndex _locations = new(
    [
        Entry(900, null, StorageLocationKind.Warehouse, "Lager A", 100, 1),
        Entry(910, 900, StorageLocationKind.Floor, "EG", 110, 10),
        Entry(920, 910, StorageLocationKind.Rack, "R1", 120, 20),
        Entry(930, 920, StorageLocationKind.Bin, "F1", 130, 30),
    ]);

    private readonly HashSet<int> _stored = [];
    private int _saves;

    public void Dispose() => _files.Dispose();

    [Fact]
    public async Task Vorgang_je_intQueueID_mit_Zeilen_nach_intJournalID()
    {
        var (flow, _) = await RunAsync(Journal());

        var first = Movement(flow, 2);
        var second = Movement(flow, 3);
        var fifth = Movement(flow, 13);
        first.BookingId.Should().Be(WarehouseLegacyValues.BookingId(Tenant, 7, 2));
        second.BookingId.Should().Be(first.BookingId);
        fifth.BookingId.Should().Be(first.BookingId);
        first.LineNumber.Should().Be(2, "Zeile 1 des Vorgangs liegt vor dem Stichjahr und zählt trotzdem");
        second.LineNumber.Should().Be(3);
        fifth.LineNumber.Should().Be(5, "die gelöschte Zeile 12 zählt mit");
        Movement(flow, 4).LineNumber.Should().Be(1);
        Movement(flow, 4).BookingId.Should().Be(WarehouseLegacyValues.BookingId(Tenant, 0, 4));
        Movement(flow, 4).BookingId.Should().NotBe(Movement(flow, 5).BookingId);
    }

    [Fact]
    public async Task Menge_wie_gespeichert_auch_0_und_negativ()
    {
        var (flow, report) = await RunAsync(Journal());

        Movement(flow, 3).Quantity.Should().Be(0m);
        Movement(flow, 13).Quantity.Should().Be(-1m);
        report.Counts["Menge 0 (unverändert übernommen)"].Should().Be(1);
        report.Counts["Menge negativ (unverändert übernommen)"].Should().Be(1);
    }

    [Fact]
    public async Task Orte_Pfade_Zeit_Benutzer_und_Herkunft()
    {
        var (flow, _) = await RunAsync(Journal());

        var inbound = Movement(flow, 2);
        inbound.Kind.Should().Be(StockMovementKind.Inbound);
        inbound.ItemId.Should().Be(_item50);
        inbound.ToLocationId.Should().Be(_bin);
        inbound.ToPath.Should().Be("Lager A/EG/R1/F1");
        inbound.FromLocationId.Should().BeNull();
        inbound.FromPath.Should().BeEmpty();
        inbound.ValueDate.Should().Be(new DateOnly(2020, 1, 2));
        inbound.BookedAt.Should().Be(new DateTimeOffset(2020, 1, 2, 8, 30, 0, TimeSpan.Zero), "09:30 Schweizer Zeit");
        inbound.BookedByUserId.Should().Be(_user3);
        inbound.BookedByName.Should().Be("Muster");
        inbound.CustomerId.Should().Be(_customer8);
        inbound.Origin.Should().Be(StockMovementOrigin.Migration);
        inbound.OrderSync.Should().Be(SyncState.None);
        inbound.LegacyId.Should().Be(2);
        inbound.TenantId.Should().Be(Tenant);
        inbound.Text.Should().Be("Einlagerung");

        var transfer = Movement(flow, 7);
        transfer.FromLocationId.Should().Be(_bin);
        transfer.ToLocationId.Should().BeNull("das Fach 31 ist nicht übernommen");
        transfer.ToPath.Should().Be("Lager A/EG/R1", "Pfad aus Lager, Stockwerk und Gestell");
    }

    [Fact]
    public async Task Gebucht_am_ist_Datum_und_Zeit_der_Bewegung_das_Erstelldatum_bleibt_in_den_Pruefspalten()
    {
        var (flow, _) = await RunAsync(Journal());

        var inbound = Movement(flow, 2);
        inbound.BookedAt.Should().Be(new DateTimeOffset(2020, 1, 2, 8, 30, 0, TimeSpan.Zero), "dtmMoveDate + dtmMoveTime wie die Sortierung des Original-Journals");
        inbound.CreatedAt.Should().Be(new DateTimeOffset(2021, 3, 4, 9, 0, 0, TimeSpan.Zero), "dtmCreatedDate 10:00 Schweizer Winterzeit");
        Movement(flow, 3).BookedAt.Should().Be(new DateTimeOffset(2020, 1, 1, 23, 0, 0, TimeSpan.Zero), "ohne Zeit gilt der Tag der Bewegung");
    }

    [Fact]
    public async Task VL_3_steht_mit_Zeitraum_und_Anzahl_je_Art_und_Status_im_Bericht()
    {
        (DateOnly From, DateOnly To)? window = null;

        var (_, report) = await RunAsync(
            Journal(),
            billingCheck: (from, to, _) =>
            {
                window = (from, to);
                return Task.FromResult<IReadOnlyList<WarehouseBillingCount>>([new(3, 20, 4), new(1, 15, 7)]);
            });

        window.Should().NotBeNull();
        (window!.Value.To.DayNumber - window.Value.From.DayNumber).Should().Be(90, "Etappen der letzten 90 Tage");
        report.Issues.Should().Contain(issue =>
            issue.StartsWith(WarehouseMovementImportFlow.BillingCheckTitle, StringComparison.Ordinal)
            && issue.EndsWith(": 11 (Verkauf 15: 7, Miete 20: 4).", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ruecknahme_und_Auftragsposition()
    {
        var (flow, report) = await RunAsync(Journal());

        var giveBack = Movement(flow, 4);
        giveBack.IsReturn.Should().BeTrue("Einlagern mit Auftragsposition");
        giveBack.PositionId.Should().Be(Id(7000));
        giveBack.OrderId.Should().Be(Id(700));
        giveBack.TaskId.Should().Be(Id(800));
        giveBack.ToLocationId.Should().BeNull();
        giveBack.ToPath.Should().Be("Lager A/EG/R1");
        Movement(flow, 5).IsReturn.Should().BeTrue("«Rücknahme auf Auftrag» im Text");
        Movement(flow, 2).IsReturn.Should().BeFalse();

        var missing = Movement(flow, 6);
        missing.PositionId.Should().BeNull();
        missing.IsReturn.Should().BeFalse("Auslagern ist nie eine Rücknahme");
        report.Counts[WarehouseMovementImportFlow.PositionMissing].Should().Be(1);
        report.Issues.Should().Contain(issue => issue.StartsWith("intOrderDID: 1 Schlüssel ohne Auftragsposition", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Stichjahr_Zaehlung_und_Speichern()
    {
        var (_, report) = await RunAsync(Journal());

        report.SourceRows.Should().Be(13);
        report.Imported.Should().Be(7);
        report.SkippedDeleted.Should().Be(2);
        report.Failed.Should().Be(1, "Artikel 77 fehlt");
        report.NotImported.Should().Be(1, "Bewegungsart 9");
        report.OtherCompany.Should().Be(1);
        report.Counts["vor dem Stichjahr --from-year (bleibt im Altsystem)"].Should().Be(1);
        report.Counts["Stichjahr (--from-year)"].Should().Be(2020);
        report.Counts["Bewegungen 2020, Art 1 (Einlagern)"].Should().Be(4);
        report.Counts["Bewegungen 2020, Art 2 (Auslagern)"].Should().Be(2);
        report.Counts["Bewegungen 2021, Art 3 (Umlagern)"].Should().Be(1);
        report.Counts["nicht übernommen: Bewegungsart 9"].Should().Be(1);
        report.Batches.Should().Be(1);
        _saves.Should().Be(1);
    }

    [Fact]
    public async Task Ein_frueheres_Stichjahr_nimmt_die_Zeile_mit_derselben_Nummer_dazu()
    {
        var (flow, report) = await RunAsync(Journal(), fromYear: 2019);

        Movement(flow, 1).LineNumber.Should().Be(1);
        Movement(flow, 1).BookingId.Should().Be(Movement(flow, 2).BookingId);
        report.Imported.Should().Be(8);
    }

    [Fact]
    public async Task Ein_zweiter_Lauf_uebernimmt_nichts_doppelt()
    {
        var path = Journal();
        await RunAsync(path);

        var (flow, report) = await RunAsync(path);

        flow.Created.Should().BeEmpty();
        report.Imported.Should().Be(0);
        report.Unchanged.Should().Be(7);
        report.Batches.Should().Be(0);
        _saves.Should().Be(1);
    }

    [Fact]
    public async Task Im_Probelauf_wird_nichts_gespeichert()
    {
        var (flow, report) = await RunAsync(Journal(), dryRun: true);

        flow.Created.Should().HaveCount(7);
        report.Batches.Should().Be(0);
        _saves.Should().Be(0);
    }

    [Fact]
    public async Task Ein_nicht_nach_Schluessel_sortierter_Export_bricht_vor_dem_Speichern_ab()
    {
        var path = _files.Write("tblWarehouseJournal.json", [Journal(2, moveDate: "2020-01-02T00:00:00"), Journal(1, moveDate: "2020-01-02T00:00:00")]);

        var act = () => RunAsync(path);

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*nicht nach intJournalID sortiert*");
        _saves.Should().Be(0);
    }

    [Fact]
    public void Das_Stichjahr_kommt_aus_der_Befehlszeile()
    {
        WarehouseMovementOptions.Parse(["warehouse-movements", "--dir", "x"]).FromYear.Should().Be(2020);
        WarehouseMovementOptions.Parse(["warehouse-movements", "--from-year", "2018"]).FromYear.Should().Be(2018);
        var act = () => WarehouseMovementOptions.Parse(["warehouse-movements", "--from-year", "zwanzig"]);
        act.Should().Throw<ArgumentException>().WithMessage("*--from-year*");
        var missing = () => WarehouseMovementOptions.Parse(["warehouse-movements", "--from-year"]);
        missing.Should().Throw<ArgumentException>();
    }

    // ----- Hilfen -----

    private static StockMovement Movement(WarehouseMovementImportFlow flow, int legacyId) =>
        flow.Created.Single(movement => movement.LegacyId == legacyId);

    private string Journal() => _files.Write(
        "tblWarehouseJournal.json",
        [
            Journal(1, moveDate: "2019-12-31T00:00:00", queue: 7, binTo: 30),
            Journal(2, moveDate: "2020-01-02T00:00:00", moveTime: "1900-01-01T09:30:00", queue: 7, binTo: 30, text: "Einlagerung", customer: 8),
            Journal(3, moveType: 2, quantity: 0m, moveDate: "2020-01-02T00:00:00", queue: 7, binFrom: 30),
            Journal(4, moveDate: "2020-02-03T00:00:00", position: 7000, rackTo: 20),
            Journal(5, moveDate: "2020-02-04T00:00:00", text: "Lager; Rücknahme auf Auftrag: Etappe 1", binTo: 30),
            Journal(6, moveType: 2, moveDate: "2020-02-05T00:00:00", position: 7001, binFrom: 30),
            Journal(7, moveType: 3, moveDate: "2021-06-01T00:00:00", binFrom: 30, binTo: 31, rackTo: 20),
            Journal(8, moveDate: "2021-06-02T00:00:00", deleted: true),
            Journal(9, moveDate: "2021-06-03T00:00:00", item: 77),
            Journal(10, moveType: 9, moveDate: "2021-06-04T00:00:00"),
            Journal(11, moveDate: "2021-06-05T00:00:00", company: 2),
            Journal(12, moveDate: "2020-01-02T00:00:00", queue: 7, deleted: true),
            Journal(13, quantity: -1m, moveDate: "2020-01-02T00:00:00", queue: 7, binTo: 30),
        ]);

    private async Task<(WarehouseMovementImportFlow Flow, OrderImportReport Report)> RunAsync(
        string path,
        bool dryRun = false,
        int fromYear = 2020,
        Func<DateOnly, DateOnly, CancellationToken, Task<IReadOnlyList<WarehouseBillingCount>>>? billingCheck = null)
    {
        var (run, report) = NewRun(WarehouseMovementImport.Command, dryRun);
        var flow = new WarehouseMovementImportFlow
        {
            Run = run,
            Options = new WarehouseMovementOptions(fromYear),
            Items = new Dictionary<int, Guid> { [50] = _item50 },
            Users = new Dictionary<int, Guid> { [3] = _user3 },
            Customers = new Dictionary<int, Guid> { [8] = _customer8 },
            Locations = _locations,
            KeepCreated = true,
            LoadExisting = (ids, _) => Task.FromResult<IReadOnlySet<int>>(ids.Where(_stored.Contains).ToHashSet()),
            LoadPositions = (ids, _) => Task.FromResult<IReadOnlyDictionary<int, WarehousePositionTarget>>(
                new Dictionary<int, WarehousePositionTarget> { [7000] = new(Id(7000), Id(700), Id(800), false) }
                    .Where(entry => ids.Contains(entry.Key))
                    .ToDictionary(entry => entry.Key, entry => entry.Value)),
            LoadBillingCheck = billingCheck,
            Persist = (movements, _) =>
            {
                _saves++;
                foreach (var movement in movements)
                {
                    _stored.Add(movement.LegacyId!.Value);
                }

                return Task.CompletedTask;
            },
        };

        await flow.RunAsync(path, CancellationToken.None);
        return (flow, report);
    }

    private static Dictionary<string, object?> Journal(
        int id,
        int moveType = 1,
        decimal quantity = 4m,
        string? moveDate = null,
        string? moveTime = null,
        int queue = 0,
        int item = 50,
        int position = 0,
        int binFrom = 0,
        int binTo = 0,
        int rackTo = 0,
        string? text = null,
        int customer = 0,
        bool deleted = false,
        int company = 1)
    {
        var row = Row("intJournalID", id, deleted, company);
        row["intItemID"] = item;
        row["intOrderDID"] = position;
        row["intMoveType"] = moveType;
        row["decQty"] = quantity;
        row["intWarehouseIDFrom"] = binFrom > 0 ? 1 : 0;
        row["intWFloorIDFrom"] = binFrom > 0 ? 10 : 0;
        row["intWRackIDFrom"] = binFrom > 0 ? 20 : 0;
        row["intWBinIDFrom"] = binFrom;
        row["intWarehouseIDTo"] = binTo > 0 || rackTo > 0 ? 1 : 0;
        row["intWFloorIDTo"] = binTo > 0 || rackTo > 0 ? 10 : 0;
        row["intWRackIDTo"] = rackTo > 0 ? rackTo : binTo > 0 ? 20 : 0;
        row["intWBinIDTo"] = binTo;
        row["strText"] = text;
        row["dtmMoveDate"] = moveDate;
        row["dtmMoveTime"] = moveTime ?? "1900-01-01T00:00:00";
        row["intUserID"] = 3;
        row["strUserName"] = "Muster";
        row["intCustomerID"] = customer;
        row["intQueueID"] = queue;
        return row;
    }
}
#endif
