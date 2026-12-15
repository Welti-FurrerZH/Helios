using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Tests.Bookings;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Modules.Warehouse.Tests.Wms.Locations;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Tests.Wms.Serials;

/// <summary>
/// Pflichttests der Angleichung (Entwurf «WMS-Kern» 8.5, WR-97; Nachbesserung 08.12.2026) mit dem echten
/// <see cref="StockBookingService"/>: Herkunft 1, zwei Durchgänge, Teile zu 200 Zeilen, alles oder nichts.
/// </summary>
public sealed class AlignSerialStockTests
{
    private readonly AlignFixture _fixture = new();

    [Fact]
    public async Task Bewegungen_tragen_Herkunft_Maske_nie_Uebernahme_und_den_Text()
    {
        var bin = _fixture.Bin;
        var item = _fixture.SerialItem("Stuhl");
        _fixture.Serials(item, bin, 2);

        var result = await _fixture.Align();

        result.IsSuccess.Should().BeTrue(Messages(result));
        _fixture.Booking.Stock.Movements.Should().NotBeEmpty()
            .And.OnlyContain(movement => movement.Origin == StockMovementOrigin.Mask && movement.Text == "Angleichung an Seriennummern");
        _fixture.Booking.Stock.Movements.Should().NotContain(movement => movement.Origin == StockMovementOrigin.Migration);
    }

    [Fact]
    public async Task Bestand_5_mit_3_Seriennummern_und_Bestand_1_mit_4_ergibt_Abgang_2_und_Zugang_3()
    {
        var bin = _fixture.Bin;
        var second = WmsChains.Bin(_fixture.Booking.Structure, _fixture.Chain.Rack, "02-00");
        var chair = _fixture.SerialItem("Stuhl");
        var table = _fixture.SerialItem("Tisch");
        _fixture.Booking.Stock.Put(bin, chair, 5m);
        _fixture.Serials(chair, bin, 3);
        _fixture.Booking.Stock.Put(second, table, 1m);
        _fixture.Serials(table, second, 4);

        var result = await _fixture.Align();

        result.IsSuccess.Should().BeTrue(Messages(result));
        _fixture.Service.Requests.Select(request => request.Mode).Should().Equal(BookingMode.Remove, BookingMode.Store);
        _fixture.Service.Requests[0].Lines.Should().ContainSingle()
            .Which.Should().Match<StockBookingLineInput>(line => line.ItemId == chair && line.Quantity == 2m && line.SourceLocationId == bin.Id.Value);
        _fixture.Service.Requests[1].Lines.Should().ContainSingle()
            .Which.Should().Match<StockBookingLineInput>(line => line.ItemId == table && line.Quantity == 3m && line.TargetLocationId == second.Id.Value);
        _fixture.Booking.Stock.QuantityAt(bin, chair).Should().Be(3m);
        _fixture.Booking.Stock.QuantityAt(second, table).Should().Be(4m);
        (await _fixture.Deviations()).Should().BeEmpty();
        result.Value.Quantity.Should().Be(5m);
        result.Value.MovementIds.Should().HaveCount(2);
    }

    [Fact]
    public async Task Vierhundertfuenfzig_Abweichungen_in_drei_Teilen_mit_eigenen_Ids()
    {
        for (var index = 0; index < 450; index++)
        {
            _fixture.Serials(_fixture.SerialItem($"Kiste {index}"), _fixture.Bin, 1);
        }

        var result = await _fixture.Align();

        result.IsSuccess.Should().BeTrue(Messages(result));
        _fixture.Service.Requests.Select(request => request.Lines.Count).Should().Equal(200, 200, 50);
        _fixture.Service.Requests.Select(request => request.BookingId).Distinct().Should().HaveCount(3);
        _fixture.Service.Requests.Should().OnlyContain(request => request.BookingId != _fixture.BookingId && request.SkipScopeCheck && !request.IsReturn);
        _fixture.Service.Requests.Should().OnlyContain(request => request.Lines.All(line => line.OrderId == null && line.TaskId == null && line.PositionId == null));
        _fixture.Service.Requests.Should().OnlyContain(request => request.ValueDate == _fixture.Booking.Clock.Today);
        (await _fixture.Deviations()).Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_abgelehnter_Teil_bucht_nichts_und_nennt_Artikel_und_Fach()
    {
        for (var index = 0; index < 249; index++)
        {
            _fixture.Serials(_fixture.SerialItem($"Kiste {index}"), _fixture.Bin, 1);
        }

        // Der Katalog kennt diesen Artikel nicht: der Buchungsweg lehnt seine Zeile im zweiten Teil ab.
        var unknown = _fixture.UnknownSerialItem("ZZ-999", "Unbekannt");
        _fixture.Serials(unknown, _fixture.Bin, 1);

        var result = await _fixture.Align();

        result.IsFailed.Should().BeTrue();
        _fixture.Service.Requests.Should().HaveCount(2, "der erste Teil war angewendet");
        _fixture.Booking.Session.Discards.Should().Be(1);
        _fixture.Bookings.Added.Should().BeEmpty();
        var error = result.Errors.OfType<BusinessRuleError>().Should().ContainSingle().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(WmsAlignRuleNames.Refused);
        error.Message.Should().StartWith("Angleichung nicht gebucht: ZZ-999 Unbekannt in H1-00-R01-01-00 – ");
    }

    [Fact]
    public async Task Wiederholung_mit_derselben_Id_liefert_das_gespeicherte_Ergebnis()
    {
        _fixture.Serials(_fixture.SerialItem("Stuhl"), _fixture.Bin, 3);
        var first = await _fixture.Align();
        _fixture.Serials(_fixture.SerialItem("Tisch"), _fixture.Bin, 1);

        var again = await _fixture.Align();

        first.IsSuccess.Should().BeTrue(Messages(first));
        again.IsSuccess.Should().BeTrue(Messages(again));
        again.Value.WasRepeated.Should().BeTrue();
        again.Value.Quantity.Should().Be(first.Value.Quantity);
        again.Value.MovementIds.Should().Equal(first.Value.MovementIds);
        _fixture.Service.Requests.Should().HaveCount(1, "die Wiederholung bucht nichts");
        _fixture.Bookings.Added.Should().ContainSingle();
    }

    [Fact]
    public async Task Mehr_als_2000_Abweichungen_gleicht_2000_an_und_warnt_mit_dem_Rest()
    {
        for (var index = 0; index < 2_001; index++)
        {
            _fixture.Serials(_fixture.SerialItem($"Kiste {index:D4}"), _fixture.Bin, 1);
        }

        var result = await _fixture.Align();

        result.IsSuccess.Should().BeTrue(Messages(result));
        _fixture.Service.Requests.Sum(request => request.Lines.Count).Should().Be(2_000);
        _fixture.Service.Requests.Should().HaveCount(10);
        var warning = result.Value.Issues.Should().ContainSingle(issue => issue.Rule == WmsRuleNames.AlignMoreRemaining).Subject;
        warning.IsWarning.Should().BeTrue();
        warning.Message.Should().Contain("Es bleiben 1 Abweichungen");
        (await _fixture.Deviations()).Should().ContainSingle();
    }

    [Fact]
    public async Task Aendert_keine_Seriennummer_und_kein_Journal()
    {
        var item = _fixture.SerialItem("Stuhl");
        _fixture.Booking.Stock.Put(_fixture.Bin, item, 7m);
        _fixture.Serials(item, _fixture.Bin, 2);
        var before = _fixture.SerialList.Select(serial => (serial.State, serial.LocationId, serial.JournalEntries.Count, serial.IsPrinted)).ToList();

        var result = await _fixture.Align();

        result.IsSuccess.Should().BeTrue(Messages(result));
        _fixture.SerialList.Select(serial => (serial.State, serial.LocationId, serial.JournalEntries.Count, serial.IsPrinted)).Should().Equal(before);
        _fixture.SerialList.Should().OnlyContain(serial => serial.JournalEntries.Count == 0);
    }

    [Fact]
    public async Task Schreibt_einen_Vorgang_der_Art_9_mit_Herkunft_1()
    {
        _fixture.Serials(_fixture.SerialItem("Stuhl"), _fixture.Bin, 3);

        var result = await _fixture.Align(clientId: AlignFixture.ClientId);

        result.IsSuccess.Should().BeTrue(Messages(result));
        var booking = _fixture.Bookings.Added.Should().ContainSingle().Subject;
        booking.Kind.Should().Be(WmsBookingKind.AlignStock);
        booking.Origin.Should().Be(1);
        booking.BookingId.Should().Be(_fixture.BookingId);
        booking.StockBookingId.Should().BeNull("die Angleichung bucht in mehreren Teilen");
        booking.ClientId.Should().Be(WmsClientId.From(AlignFixture.ClientId));
        booking.LineCount.Should().Be(1);
        var record = WmsBookingRecord.TryParse(booking.ResultJson);
        record.Should().NotBeNull();
        record!.Lines.Should().ContainSingle().Which.Text.Should().Be(WmsAlignLimits.Text);
        record.SerialCount.Should().Be(0);
    }

    [Fact]
    public async Task Ohne_Administrator_abgelehnt_und_nichts_gebucht()
    {
        _fixture.Serials(_fixture.SerialItem("Stuhl"), _fixture.Bin, 3);
        var editor = _fixture.Booking.Structure.Editor(StructureFixture.DepartmentA);

        var result = await _fixture.Align(user: editor);
        var list = await new ListSerialStockDeviationsHandler(_fixture.Reader, _fixture.Codes, editor)
            .Handle(new ListSerialStockDeviations(null), CancellationToken.None);

        result.ShouldFailWith<ForbiddenError>();
        list.ShouldFailWith<ForbiddenError>();
        _fixture.Service.Requests.Should().BeEmpty();
        _fixture.Bookings.Added.Should().BeEmpty();
    }

    [Fact]
    public async Task Mengenartikel_erscheinen_nie()
    {
        var quantityItem = _fixture.QuantityItem("Schrauben");
        _fixture.Booking.Stock.Put(_fixture.Bin, quantityItem, 250m);
        var serialItem = _fixture.SerialItem("Stuhl");
        _fixture.Serials(serialItem, _fixture.Bin, 1);

        var deviations = await new ListSerialStockDeviationsHandler(_fixture.Reader, _fixture.Codes, _fixture.Admin)
            .Handle(new ListSerialStockDeviations(null), CancellationToken.None);
        var result = await _fixture.Align();

        deviations.Value.Should().ContainSingle().Which.ItemId.Should().Be(serialItem);
        deviations.Value[0].LocationCode.Should().Be("H1-00-R01-01-00");
        deviations.Value[0].Difference.Should().Be(1m);
        result.IsSuccess.Should().BeTrue(Messages(result));
        _fixture.Service.Requests.SelectMany(request => request.Lines).Should().NotContain(line => line.ItemId == quantityItem);
        _fixture.Booking.Stock.QuantityAt(_fixture.Bin, quantityItem).Should().Be(250m);
        SerialStockDeviationRules.Compute(
                [new SerialItemFact(quantityItem, AlignFixture.ClientId, "M1", "Schrauben", false)],
                [new StockFact(quantityItem, _fixture.Bin.Id.Value, 250m)],
                [])
            .Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Abweichung_wird_nichts_gebucht_und_nichts_festgehalten()
    {
        var item = _fixture.SerialItem("Stuhl");
        _fixture.Booking.Stock.Put(_fixture.Bin, item, 2m);
        _fixture.Serials(item, _fixture.Bin, 2);

        var result = await _fixture.Align();

        result.Value.Applied.Should().BeFalse();
        _fixture.Service.Requests.Should().BeEmpty();
        _fixture.Bookings.Added.Should().BeEmpty();
    }

    private static string Messages(ResultBase result) => string.Join("; ", result.Errors.Select(error => error.Message));
}

/// <summary>Aufbau der Angleichung: Buchungsweg von LB, Seriennummern im Speicher, Vorgänge im Speicher.</summary>
internal sealed class AlignFixture
{
    public static readonly Guid ClientId = Guid.Parse("0c000000-0000-4000-8000-0000000000c1");

    private readonly Dictionary<Guid, SerialItemFact> _items = [];
    private int _serials;

    public AlignFixture()
    {
        Chain = WmsChains.Coded(Booking.Structure);
        Codes = new FakeLocationCodes(Booking.Structure.Store);
        Reader = new FakeDeviationReader(this);
        Service = new RecordingBookingService(Booking.Service(Booking.Structure.Administrator(StructureFixture.DepartmentA)));
    }

    public BookingFixture Booking { get; } = new();

    public (StorageLocation Warehouse, StorageLocation Floor, StorageLocation Rack, StorageLocation Bin) Chain { get; }

    public StorageLocation Bin => Chain.Bin;

    public FakeLocationCodes Codes { get; }

    public FakeDeviationReader Reader { get; }

    public RecordingBookingService Service { get; }

    public FakeWmsBookings Bookings { get; } = new();

    public List<SerialNumber> SerialList { get; } = [];

    public IReadOnlyCollection<SerialItemFact> ItemFacts => _items.Values;

    public Guid BookingId { get; } = Guid.Parse("0c000000-0000-4000-8000-0000000000b1");

    public ICurrentUser Admin => Booking.Structure.Administrator(StructureFixture.DepartmentA);

    public Guid SerialItem(string name)
    {
        var id = Booking.Item(name, serialNumbers: true);
        var number = Booking.Structure.Items.Items.Single(item => item.Id == id).Number;
        _items[id] = new SerialItemFact(id, ClientId, number, name, true);
        return id;
    }

    public Guid UnknownSerialItem(string number, string name)
    {
        var id = Guid.NewGuid();
        _items[id] = new SerialItemFact(id, ClientId, number, name, true);
        return id;
    }

    public Guid QuantityItem(string name)
    {
        var id = Booking.Item(name);
        _items[id] = new SerialItemFact(id, ClientId, Booking.Structure.Items.Items.Single(item => item.Id == id).Number, name, false);
        return id;
    }

    public void Serials(Guid itemId, StorageLocation bin, int count)
    {
        for (var index = 0; index < count; index++)
        {
            _serials++;
            SerialList.Add(SerialNumber.Import(
                SerialNumberId.New(),
                new SerialImportData(
                    DataOrigin.Wms,
                    SerialKind.Serial,
                    $"SN{_serials:D6}",
                    itemId,
                    WmsClientId.From(ClientId),
                    SerialState.InStock,
                    bin.Id,
                    null,
                    null,
                    false,
                    null)));
        }
    }

    public Task<Result<WmsBookingResult>> Align(Guid? clientId = null, ICurrentUser? user = null) =>
        new AlignSerialStockHandler(Reader, Codes, Bookings, Service, Booking.Session, user ?? Admin, Booking.Clock)
            .Handle(new AlignSerialStock(clientId, BookingId), CancellationToken.None);

    public Task<IReadOnlyList<SerialStockDeviationRow>> Deviations() => Reader.ListAsync(null, 10_000, CancellationToken.None);
}

/// <summary>Abweichungen nach <see cref="SerialStockDeviationRules"/> aus dem Bestand von LB und den Seriennummern im Speicher.</summary>
internal sealed class FakeDeviationReader(AlignFixture fixture) : IWmsSerialDeviationReader
{
    public Task<IReadOnlyList<SerialStockDeviationRow>> ListAsync(Guid? clientId, int maxRows, CancellationToken cancellationToken)
    {
        var items = fixture.ItemFacts.Where(item => clientId is null || item.ClientId == clientId).ToList();
        var counts = fixture.SerialList
            .Where(serial => serial.Origin == DataOrigin.Wms && serial.Kind == SerialKind.Serial && serial.IsInStock && serial.LocationId is not null)
            .GroupBy(serial => (serial.ItemId, serial.LocationId!.Value.Value))
            .Select(group => new SerialCountFact(group.Key.ItemId, group.Key.Value, group.Count()));
        var stock = fixture.Booking.Stock.Balances.Select(balance => new StockFact(balance.ItemId, balance.LocationId.Value, balance.Quantity));
        var rows = SerialStockDeviationRules.Compute(items, stock, counts);
        return Task.FromResult<IReadOnlyList<SerialStockDeviationRow>>(rows.Take(maxRows + 1).ToList());
    }
}

/// <summary>Der echte Buchungsweg, mit Mitschrift der Anfragen.</summary>
internal sealed class RecordingBookingService(IStockBookingService inner) : IStockBookingService
{
    public List<StockBookingRequest> Requests { get; } = [];

    public Task<Result<StockBookingResult>> BookAsync(StockBookingRequest request, StockMovementOrigin origin, Guid? userId, CancellationToken ct)
    {
        Requests.Add(request);
        origin.Should().Be(StockMovementOrigin.Mask);
        return inner.BookAsync(request, origin, userId, ct);
    }
}

/// <summary>Vorgänge im Speicher.</summary>
internal sealed class FakeWmsBookings : IWmsBookingRepository
{
    public List<WmsBooking> Added { get; } = [];

    public Task<WmsBooking?> FindAsync(Guid bookingId, CancellationToken cancellationToken) =>
        Task.FromResult(Added.FirstOrDefault(booking => booking.BookingId == bookingId));

    public void Add(WmsBooking booking) => Added.Add(booking);
}
