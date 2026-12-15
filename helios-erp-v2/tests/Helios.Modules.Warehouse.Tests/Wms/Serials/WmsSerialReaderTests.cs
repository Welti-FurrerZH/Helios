#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Wms.Serials;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Modules.Warehouse.Tests.Rental.Integration;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Modules.Warehouse.Tests.Wms.Locations;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Serials;

/// <summary>
/// Leser und Ports von WL ohne Datenbank (Nachbesserung W5): nur Herkunft WMS in Einzelansicht, Etiketten und
/// «gedruckt»; Fachhinweise jüngster Bestand zuerst; Inhalt eines Fachs mit Karte; «verkauft» des Mietkontos; Ordnung
/// der Abweichungen vor dem Kürzen; begrenzte Abfragen als SQL-Text.
/// </summary>
public sealed class WmsSerialReaderTests
{
    private static readonly Guid ClientK = Guid.Parse("0f000000-0000-4000-8000-0000000000d1");

    private readonly StructureFixture _structure = new();

    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    // ---- Nur Herkunft WMS -----------------------------------------------------------------------

    [Fact]
    public void Einzelansicht_Etiketten_und_Codes_lesen_nur_Seriennummern_des_WMS()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var byIds = WmsSerialReader.ByIds(context, [Guid.NewGuid(), Guid.NewGuid()]).ToQueryString();
        var byId = WmsSerialQueries.ById(context, SerialNumberId.New()).ToQueryString();
        var byLines = WmsSerialReader.ByLines(context, [Guid.NewGuid()]).Take(WmsSerialReader.MaxPerLineChunk).ToQueryString();

        byIds.Should().Contain("FROM warehouse.serial_numbers");
        Where(byIds).Should().Contain("origin = 2").And.Contain("= ANY (@").And.Contain("tenant_id = @");
        Where(byId).Should().Contain("origin = 2").And.Contain("tenant_id = @");
        Where(byLines).Should().Contain("origin = 2").And.Contain("order_line_id = ANY (@");
        byLines.Should().Contain("LIMIT @");
    }

    [Fact]
    public async Task Gedruckt_aendert_nur_ungedruckte_Seriennummern_des_WMS()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var wms = Serial(DataOrigin.Wms, SerialState.InStock);
        var erp = Serial(DataOrigin.Erp, SerialState.Issued);
        var done = Serial(DataOrigin.Wms, SerialState.InStock, printed: true);
        var repository = Substitute.For<ISerialNumberRepository>();
        repository.GetManyAsync(Arg.Any<IReadOnlyCollection<SerialNumberId>>(), Arg.Any<CancellationToken>()).Returns([wms, erp, done]);
        var reader = new WmsSerialReader(context, new FakeLocationCodes(_structure.Store), repository);

        var changed = await reader.MarkPrintedAsync([wms.Id.Value, erp.Id.Value, done.Id.Value], CancellationToken.None);

        changed.Should().Be(1);
        wms.IsPrinted.Should().BeTrue();
        erp.IsPrinted.Should().BeFalse("Seriennummern des ERP (Mietmaterial) haben kein Etikett des WMS");
        repository.Received(1).Update(wms);
        repository.DidNotReceive().Update(erp);
        repository.DidNotReceive().Update(done);
    }

    // ---- Fachhinweise und Inhalt eines Fachs ----------------------------------------------------

    [Fact]
    public async Task Fachhinweise_juengster_Bestand_zuerst_hoechstens_200()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var chain = WmsChains.Coded(_structure);
        var item = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 1, 1, 8, 0, 0, TimeSpan.Zero);
        for (var index = 0; index < 205; index++)
        {
            _structure.Stock.Put(WmsChains.Bin(_structure, chain.Rack, $"{index:D3}-00"), item, 1m, start.AddDays(index));
        }

        // Ausgelagert bis 0 (Saldo bleibt stehen): kein Fachhinweis, auch wenn er der jüngste ist.
        _structure.Stock.Put(WmsChains.Bin(_structure, chain.Rack, "999-00"), item, 1m, start.AddDays(400)).Remove(1m);
        _structure.Stock.Put(chain.Bin, Guid.NewGuid(), 7m, start.AddDays(500));
        var lookup = new WmsScanLookup(
            context,
            new FakeLocationCodes(_structure.Store),
            Substitute.For<IWmsLocationReader>(),
            Substitute.For<IWmsOrderRepository>(),
            _structure.Stock);

        var hints = await lookup.GetItemLocationsAsync(item, CancellationToken.None);

        hints.Should().HaveCount(WmsScanLookup.MaxItemLocations);
        hints[0].StockSince.Should().Be(start.AddDays(204));
        hints[0].LocationCode.Should().Be("H1-00-R01-204-00");
        hints.Select(hint => hint.StockSince).Should().BeInDescendingOrder();
        hints.Should().OnlyContain(hint => hint.Quantity != 0m);
        hints.Select(hint => hint.StockSince).Should().NotContain(start.AddDays(4), "die ältesten fünf fallen über die Grenze");
    }

    [Fact]
    public void Inhalt_eines_Fachs_nach_Artikelnummer_mit_Karte_Summe_und_Nummern()
    {
        var chair = Guid.NewGuid();
        var box = Guid.NewGuid();
        var items = new Dictionary<Guid, WmsItemFacts>
        {
            [chair] = new(chair, ClientK, "B-1", "Stuhl", null, true, null, "rot", "Holz", 0m, 45m, 90m),
            [box] = new(box, ClientK, "a-2", "Kiste", null, false, null, string.Empty, string.Empty, 60m, 40m, 30m),
        };

        var lines = WmsScanLookup.BinItems(
            [(box, 2m), (box, 3m)],
            [(chair, "SN-2"), (chair, "SN-1")],
            items,
            new Dictionary<Guid, string> { [ClientK] = "Kunde K" },
            new HashSet<Guid> { chair },
            WmsValues.DefaultLanguage);

        lines.Select(line => line.ItemNumber).Should().Equal("a-2", "B-1");
        lines[0].Quantity.Should().Be(5m);
        lines[0].SerialCount.Should().Be(0);
        lines[0].Card.Should().Be(new WmsItemCard(box, "a-2", "Kiste", "Kunde K", 40m, 60m, 30m, string.Empty, string.Empty, false));
        lines[1].SerialNumbers.Should().Equal("SN-1", "SN-2");
        lines[1].SerialCount.Should().Be(2);
        lines[1].Quantity.Should().Be(0m);
        lines[1].Card.Length.Should().BeNull("0 = nicht erfasst");
        lines[1].Card.Width.Should().Be(45m);
        lines[1].Card.Color.Should().Be("rot");
        lines[1].Card.HasPicture.Should().BeTrue();
    }

    // ---- Mietkonto: «verkauft» ------------------------------------------------------------------

    [Fact]
    public async Task Verkauf_setzt_nur_Seriennummern_des_ERP_beim_Kunden_mit_Kunde_der_letzten_Ausgabe_und_ist_wiederholbar()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var line = Guid.NewGuid();
        var sale = Guid.NewGuid();
        var customer = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
        var reissued = Serial(DataOrigin.Erp, SerialState.Issued);
        var wmsIssued = Serial(DataOrigin.Wms, SerialState.Issued);
        var nowInStock = Serial(DataOrigin.Erp, SerialState.InStockReturned);
        var journal = new List<SerialJournalEntry>
        {
            Entry(reissued, line, SerialState.Issued, start, Guid.NewGuid()),
            Entry(reissued, line, SerialState.InStockReturned, start.AddDays(1), null),
            Entry(reissued, line, SerialState.Issued, start.AddDays(2), customer),
            Entry(wmsIssued, line, SerialState.Issued, start, customer),
            Entry(nowInStock, line, SerialState.Issued, start, customer),
        };
        var all = new[] { reissued, wmsIssued, nowInStock };
        var repository = Substitute.For<ISerialNumberRepository>();
        repository.ListByRentLinesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(journal);
        repository.GetManyAsync(Arg.Any<IReadOnlyCollection<SerialNumberId>>(), Arg.Any<CancellationToken>())
            .Returns(call => all.Where(serial => call.Arg<IReadOnlyCollection<SerialNumberId>>().Contains(serial.Id)).ToList());
        var user = Substitute.For<ICurrentUser>();
        user.UserName.Returns("Test Benutzer");
        var clock = new RentTestClock();
        var port = new WmsRentSerialNumbers(context, repository, user, clock);

        var first = await port.MarkSoldAsync(line, sale, CancellationToken.None);
        var again = await port.MarkSoldAsync(line, sale, CancellationToken.None);
        var empty = await port.MarkSoldAsync(Guid.Empty, sale, CancellationToken.None);

        first.IsSuccess.Should().BeTrue();
        again.IsSuccess.Should().BeTrue();
        empty.IsSuccess.Should().BeTrue();
        reissued.State.Should().Be(SerialState.Sold, "zuletzt auf dieser Zeile ausgegeben, danach nicht zurückgenommen (berichtigt gegenüber sql:203-206)");
        var entry = reissued.JournalEntries.Should().ContainSingle("die Wiederholung schreibt keine zweite Zeile").Subject;
        entry.State.Should().Be(SerialState.Sold);
        entry.Move.Should().Be(SerialMove.Outbound);
        entry.RentAccountLineId.Should().Be(line);
        entry.OrderPositionId.Should().Be(sale);
        entry.CustomerId.Should().Be(customer, "Kunde der letzten Ausgabe auf der Mietzeile (Original: Kunde des Auftrags)");
        entry.Remarks.Should().Be(WmsRentSerialNumbers.SoldRemarks);
        entry.CreatedAt.Should().Be(clock.UtcNow);
        entry.CreatedByName.Should().Be("Test Benutzer");
        wmsIssued.State.Should().Be(SerialState.Issued);
        wmsIssued.JournalEntries.Should().BeEmpty();
        nowInStock.State.Should().Be(SerialState.InStockReturned);
        nowInStock.JournalEntries.Should().BeEmpty();
        repository.Received(1).Update(reissued);
        await repository.Received(2).ListByRentLinesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Verkauf_mit_zu_grossem_Journal_scheitert_mit_Regel_statt_Ausnahme()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var repository = Substitute.For<ISerialNumberRepository>();
        repository.ListByRentLinesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<SerialJournalEntry>>(_ => throw new BusinessRuleViolationException(WmsRuleNames.SerialJournalTooLarge, "zu gross"));
        var port = new WmsRentSerialNumbers(context, repository, Substitute.For<ICurrentUser>(), new RentTestClock());

        var result = await port.MarkSoldAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        result.ShouldFailWithRule(WmsRuleNames.SerialJournalTooLarge);
        repository.DidNotReceive().Update(Arg.Any<SerialNumber>());
    }

    [Fact]
    public void Seriennummern_der_Mietzeilen_sind_je_Block_begrenzt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsRentSerialNumbers.Entries(context, [Guid.NewGuid(), Guid.NewGuid()])
            .Take(WmsRentSerialNumbers.MaxEntriesPerChunk + 1)
            .ToQueryString();

        Where(sql).Should().Contain("rent_account_line_id = ANY (@");
        sql.Should().Contain("ORDER BY").And.Contain("LIMIT @");
        WmsRentSerialNumbers.MaxEntriesPerChunk.Should().BeGreaterThan(5_000, "mehr Zeilen hat eine Tabelle des Drucks nie");
    }

    // ---- Abweichungen: erst ordnen, dann kürzen -------------------------------------------------

    [Fact]
    public async Task Abweichungen_ueber_der_Grenze_werden_erst_geordnet_dann_gekuerzt()
    {
        var itemA = Guid.NewGuid();
        var itemZ = Guid.NewGuid();
        var rows = new List<SerialStockDeviationRow>();
        rows.AddRange(Enumerable.Range(0, WmsAlignLimits.MaxRows).Select(_ => new SerialStockDeviationRow(itemZ, "Z-1", "Zelt", ClientK, Guid.NewGuid(), 0m, 1)));
        rows.AddRange(Enumerable.Range(0, 3).Select(_ => new SerialStockDeviationRow(itemA, "a-1", "Anker", ClientK, Guid.NewGuid(), 2m, 1)));
        var reader = Substitute.For<IWmsSerialDeviationReader>();
        reader.ListAsync(null, WmsAlignLimits.MaxRows, Arg.Any<CancellationToken>()).Returns(rows);

        var (result, truncated) = await SerialDeviationSupport.LoadAsync(reader, new FakeLocationCodes(_structure.Store), null, CancellationToken.None);

        truncated.Should().BeTrue();
        result.Should().HaveCount(WmsAlignLimits.MaxRows);
        result.Take(3).Should().OnlyContain(row => row.ItemId == itemA, "«a-1» kommt vor «Z-1», auch wenn der Leser es zuletzt liefert");
        result.Skip(3).Should().OnlyContain(row => row.ItemId == itemZ);
    }

    [Fact]
    public void Kuerzen_behaelt_den_letzten_Kundenartikel_vollstaendig_und_der_Leser_geht_nach_Artikelnummer()
    {
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var rows = new[] { Row(c, "C"), Row(b, "b"), Row(a, "A"), Row(b, "b"), Row(a, "A"), Row(b, "b") };

        SerialDeviationSupport.FirstItems(rows, 3).Select(row => row.ItemId).Should().Equal(a, a, b, b, b);
        SerialDeviationSupport.FirstItems(rows, 2).Select(row => row.ItemId).Should().Equal(a, a);
        SerialDeviationSupport.FirstItems(rows, 10).Should().HaveCount(6);

        var low = new Guid("00000000-0000-7000-8000-000000000001");
        var high = new Guid("00000000-0000-7000-8000-000000000002");
        var ordered = WmsSerialDeviationReader.ScanOrder(
        [
            new WmsSerialItemRow(WmsItemId.From(Guid.NewGuid()), WmsClientId.From(ClientK), "b", "Bank"),
            new WmsSerialItemRow(WmsItemId.From(high), WmsClientId.From(ClientK), "A", "Anker"),
            new WmsSerialItemRow(WmsItemId.From(low), WmsClientId.From(ClientK), "a", "Anker klein"),
        ]);
        ordered.Select(item => item.Number).Should().Equal("a", "A", "b");
    }

    // ---- Hilfen ---------------------------------------------------------------------------------

    private static SerialStockDeviationRow Row(Guid itemId, string number) =>
        new(itemId, number, "Artikel " + number, ClientK, Guid.NewGuid(), 0m, 1);

    private static SerialNumber Serial(DataOrigin origin, SerialState state, bool printed = false) =>
        SerialNumber.Import(
            SerialNumberId.New(),
            new SerialImportData(
                origin,
                SerialKind.Serial,
                "SN-" + Guid.NewGuid().ToString("N")[..8],
                Guid.NewGuid(),
                origin == DataOrigin.Wms ? WmsClientId.From(ClientK) : null,
                state,
                null,
                null,
                null,
                printed,
                null));

    private static SerialJournalEntry Entry(SerialNumber serial, Guid rentLine, SerialState state, DateTimeOffset at, Guid? customerId) =>
        SerialJournalEntry.Import(
            Guid.NewGuid(),
            serial.Id,
            new SerialJournalData(
                serial.Origin,
                serial.ItemId,
                state == SerialState.Issued ? SerialMove.Outbound : SerialMove.Inbound,
                state,
                1m,
                state == SerialState.Issued ? null : StorageLocationId.New(),
                rentLine,
                null,
                null,
                customerId,
                null,
                string.Empty,
                string.Empty,
                0,
                at,
                "Test",
                null,
                null));
}
#endif
