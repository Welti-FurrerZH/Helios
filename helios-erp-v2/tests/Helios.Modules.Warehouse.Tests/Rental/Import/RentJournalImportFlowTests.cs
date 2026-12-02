#if HELIOS_LEGACY_IMPORT
using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.Modules.Warehouse.Tests.Rental.Import;

/// <summary>
/// Der Ablauf des Befehls «rent-journal» ohne Datenbank (Paket MU; Entwurf Mietkonto 7.4): Der Export liegt
/// als Datei vor, die Positionen kommen aus dem Test (wie geladen, mit ihrem Journal). Geprüft werden die
/// Art jeder Zeile, Valuta und Zeitpunkt, der Grund «geschlossen», die Zählung und die Wiederholbarkeit.
/// Alle Nummern sind frei erfunden.
/// </summary>
public sealed class RentJournalImportFlowTests : IDisposable
{
    private static readonly Guid _tenant = Id(1);
    private static readonly Guid _item50 = Id(50);
    private static readonly Guid _item51 = Id(51);
    private static readonly Guid _position7000 = Id(7000);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "helios-rent-mu-" + Guid.NewGuid().ToString("N"));
    private readonly RentAccountLine _open = Line(9001, _item50, closed: false);
    private readonly RentAccountLine _closed = Line(9002, _item51, closed: true);
    private int _saves;
    private int _clears;

    public RentJournalImportFlowTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task Jede_Zeile_wird_an_ihre_Position_angefuegt_und_gezaehlt()
    {
        var report = await RunAsync(Journal(), dryRun: false);

        report.SourceRows.Should().Be(6);
        report.Imported.Should().Be(4);
        report.SkippedDeleted.Should().Be(1);
        report.NotImported.Should().Be(1, "die Position 9003 ist nicht übernommen");
        report.Batches.Should().Be(1);
        _saves.Should().Be(1);
        _clears.Should().Be(1);
        report.Counts["Journalzeilen Art " + RentEntryKind.Delivery].Should().Be(1);
        report.Counts["Journalzeilen Art " + RentEntryKind.Return].Should().Be(1);
        report.Counts["Journalzeilen Art " + RentEntryKind.Sale].Should().Be(1);
        report.Counts["Journalzeilen Art " + RentEntryKind.Correction].Should().Be(1);
        report.Counts["Bewegungsart 5 als Rücknahme übernommen"].Should().Be(1);
        report.Counts["Valuta leer; Datum der Bewegung übernommen"].Should().Be(1);
        report.Counts["Artikel der Journalzeile unbekannt; Artikel der Position übernommen"].Should().Be(1);
        report.Counts["Verkauf noch nicht im Mietverlauf (erfasst der nächste Lauf)"].Should().Be(1);
        report.Issues.Should().Contain(issue => issue.Contains("intRentAccountDID", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Lieferung_und_Ruecknahme_tragen_Valuta_Zeitpunkt_Text_und_Auftragsposition()
    {
        await RunAsync(Journal(), dryRun: false);

        _open.Entries.Should().HaveCount(2);
        _open.EntryCount.Should().Be(2);
        var delivery = _open.Entries.Single(entry => entry.LegacyId == 1);
        delivery.Kind.Should().Be(RentEntryKind.Delivery);
        delivery.MoveType.Should().Be(RentMoveType.Delivery);
        delivery.Quantity.Should().Be(10m);
        delivery.ValueDate.Should().Be(new DateOnly(2025, 1, 10));
        delivery.MovedAt.Should().Be(new DateTimeOffset(2025, 1, 10, 9, 15, 0, TimeSpan.FromHours(1)));
        delivery.PositionId.Should().Be(_position7000);
        delivery.ItemId.Should().Be(_item50);
        delivery.Source.Should().Be(RentEntrySource.Legacy);
        delivery.TenantId.Should().Be(_tenant);
        delivery.SignedQuantity.Should().Be(10m);

        var giveBack = _open.Entries.Single(entry => entry.LegacyId == 2);
        giveBack.Kind.Should().Be(RentEntryKind.Return);
        giveBack.IsReturn.Should().BeTrue();
        giveBack.SignedQuantity.Should().Be(-4m);
        giveBack.ValueDate.Should().Be(new DateOnly(2025, 2, 3), "die Valuta ist leer: Tag der Bewegung");
        giveBack.Text.Should().Be("Rücknahme");
        giveBack.PositionId.Should().BeNull("die Auftragsposition ist im neuen System gelöscht");
        _open.Quantity.Should().Be(10m, "die Mengen der Position bleiben wie übernommen");
    }

    [Fact]
    public async Task Ein_Verkauf_setzt_den_Grund_geschlossen_der_Altdaten()
    {
        var report = await RunAsync(Journal(), dryRun: false);

        _closed.ClosedReason.Should().Be(RentCloseReason.Sale);
        var sale = _closed.Entries.Single(entry => entry.Kind == RentEntryKind.Sale);
        sale.IsRecordedInHistory.Should().BeFalse("intInvoiceItemPeriodID = 0 und «Verkauf» im Text");
        var correction = _closed.Entries.Single(entry => entry.Kind == RentEntryKind.Correction);
        correction.MoveType.Should().Be(RentMoveType.Return);
        correction.ItemId.Should().Be(_item51, "der Artikel der Zeile fehlt: der der Position");
        correction.IsRecordedInHistory.Should().BeTrue();
        _closed.SaleCount.Should().Be(1);
        report.Counts[string.Create(CultureInfo.InvariantCulture, $"Grund «geschlossen» aus dem Journal: {RentCloseReason.Sale}")].Should().Be(1);
    }

    [Fact]
    public async Task Ein_zweiter_Lauf_fuegt_nichts_hinzu_und_speichert_nicht()
    {
        var path = Journal();
        await RunAsync(path, dryRun: false);

        var report = await RunAsync(path, dryRun: false);

        report.Imported.Should().Be(0);
        report.Unchanged.Should().Be(4);
        report.Batches.Should().Be(0);
        _saves.Should().Be(1, "nur der erste Lauf speichert");
        _open.Entries.Should().HaveCount(2);
        _closed.Entries.Should().HaveCount(2);
    }

    [Fact]
    public async Task Im_Probelauf_wird_nichts_gespeichert()
    {
        var report = await RunAsync(Journal(), dryRun: true);

        report.Imported.Should().Be(4);
        report.Batches.Should().Be(0);
        _saves.Should().Be(0);
        _clears.Should().Be(1, "die Verfolgung wird auch im Probelauf geleert");
    }

    [Fact]
    public async Task Ein_nicht_nach_Position_sortierter_Export_bricht_vor_dem_Speichern_ab()
    {
        var path = Write(
            "journal.json",
            [
                Row(1, 9001, moveType: 1, quantity: 1m),
                Row(2, 9002, moveType: 1, quantity: 1m),
                Row(3, 9001, moveType: 2, quantity: 1m),
            ]);

        var act = () => RunAsync(path, dryRun: false);

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*nicht nach Gruppen sortiert*");
        _saves.Should().Be(0);
        _open.Entries.Should().BeEmpty();
    }

    // ----- Hilfen -----

    private string Journal() => Write(
        "journal.json",
        [
            Row(1, 9001, moveType: 1, quantity: 10m, valueDate: "2025-01-10T00:00:00", moveDate: "2025-01-10T00:00:00",
                moveTime: "1900-01-01T09:15:00", item: 50, position: 7000, periodId: 999_999_999),
            Row(2, 9001, moveType: 2, quantity: 4m, text: "Rücknahme", moveDate: "2025-02-03T00:00:00", item: 50, position: 7001),
            Row(3, 9001, moveType: 2, quantity: 1m, deleted: true),
            Row(4, 9002, moveType: 2, quantity: 5m, text: "Verkauf ausstehender Saldo", valueDate: "2025-03-01T00:00:00", item: 51),
            Row(6, 9002, moveType: 5, quantity: 1m, text: "Korrekturbuchung Zählfehler", valueDate: "2025-03-02T00:00:00", item: 77),
            Row(5, 9003, moveType: 1, quantity: 2m, valueDate: "2025-03-03T00:00:00"),
        ]);

    private async Task<OrderImportReport> RunAsync(string path, bool dryRun)
    {
        var report = new OrderImportReport { Command = RentJournalImport.Command, DryRun = dryRun, LegacyCompanyId = 1 };
        var flow = new RentJournalImportFlow
        {
            Run = new OrderImportRun(_tenant, dryRun, legacyCompanyId: 1, report),
            Items = new Dictionary<int, RentImportItem>
            {
                [50] = new RentImportItem(_item50, 1, false, false),
                [51] = new RentImportItem(_item51, 1, false, false),
            },
            LoadLines = (ids, _) => Task.FromResult(new[] { _open, _closed }
                .Where(line => line.LegacyId is { } legacyId && ids.Contains(legacyId))
                .ToDictionary(line => line.LegacyId!.Value)),
            LoadPositions = (_, _) => Task.FromResult(new Dictionary<int, OrderTarget>
            {
                [7000] = new OrderTarget(_position7000, false),
                [7001] = new OrderTarget(Id(7001), true),
            }),
            Save = _ =>
            {
                _saves++;
                return Task.CompletedTask;
            },
            Clear = () => _clears++,
        };

        await flow.RunAsync(path, CancellationToken.None);
        return report;
    }

    private static RentAccountLine Line(int legacyId, Guid item, bool closed) => RentAccountLine.ImportLegacy(new RentAccountLineLegacyData
    {
        LegacyId = legacyId,
        AccountId = RentAccountId.New(),
        Reference = new RentLineReference(
            Id(700), Id(800), null, 1_000_700, new DateOnly(2025, 1, 5), 1, null, null, Id(15), null, null, IsOrderDeleted: false),
        Item = new RentItemSnapshot(item, 1, false, false),
        Quantity = 10m,
        ReturnedQuantity = closed ? 10m : 4m,
        EnteredAt = new DateTimeOffset(2025, 1, 10, 8, 0, 0, TimeSpan.Zero),
        IsClosed = closed,
    });

    private static Dictionary<string, object?> Row(
        int id,
        int line,
        int moveType,
        decimal quantity,
        string? text = null,
        string? valueDate = null,
        string? moveDate = null,
        string? moveTime = null,
        int item = 0,
        int position = 0,
        int periodId = 0,
        bool deleted = false) => new()
    {
        ["intRAJournalID"] = id,
        ["intCompanyID"] = 1,
        ["intRentAccountDID"] = line,
        ["intOrderID"] = 700,
        ["intOrderDID"] = position,
        ["intItemID"] = item,
        ["intMoveType"] = moveType,
        ["decQty"] = quantity,
        ["strText"] = text,
        ["dtmValDate"] = valueDate,
        ["dtmMoveDate"] = moveDate,
        ["dtmMoveTime"] = moveTime,
        ["intInvoiceItemPeriodID"] = periodId,
        ["dbStatus"] = deleted ? "D" : "A",
        ["dtmCreatedDate"] = "2025-01-10T09:20:00",
        ["strCreatedByName"] = "Muster",
    };

    private string Write(string fileName, List<Dictionary<string, object?>> rows)
    {
        var path = Path.Combine(_directory, fileName);
        File.WriteAllText(path, JsonSerializer.Serialize(rows));
        return path;
    }

    private static Guid Id(int value) => new(string.Create(CultureInfo.InvariantCulture, $"00000000-0000-7000-8000-{value:D12}"));
}
#endif
