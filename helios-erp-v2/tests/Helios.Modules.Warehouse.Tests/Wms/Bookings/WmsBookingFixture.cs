using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Tests.Bookings;

namespace Helios.Modules.Warehouse.Tests.Wms.Bookings;

/// <summary>
/// Buchungsdienst mit dem echten Buchungsweg von LB (<see cref="BookingFixture"/>) und Kern-Repositories im Speicher.
/// Alle Nummern und Namen sind erfunden.
/// </summary>
internal sealed class WmsBookingFixture
{
    public static readonly Guid ClientId = Guid.Parse("0c000000-0000-4000-8000-0000000000c1");
    public static readonly Guid OtherClientId = Guid.Parse("0c000000-0000-4000-8000-0000000000c2");
    public static readonly Guid UserId = Guid.Parse("0c000000-0000-4000-8000-0000000000d1");

    private int _items;

    public BookingFixture Lb { get; } = new();

    public FakeSerialNumbers Serials { get; } = new();

    public FakeWmsBookings Bookings { get; } = new();

    public FakeWmsRelocations Relocations { get; } = new();

    public FakeWmsOrders Orders { get; } = new();

    public FakeWmsItemReader Items { get; } = new();

    public FakeWmsLocationReader Codes { get; } = new();

    public FakeTrackingJournal Tracking { get; } = new();

    public BookingStock Stock => Lb.Stock;

    public WmsBookingEngine Engine() =>
        new(Bookings, Serials, Relocations, Orders, Items, Codes, Lb.Structure.Store, Lb.Stock, Lb.Service(), Lb.Session, Tracking, Lb.User, Lb.Clock);

    /// <summary>Fach im Lagerhaus des Bereichs A.</summary>
    public StorageLocation Bin(string warehouse = "Zürich") => Lb.BinA(warehouse);

    /// <summary>Kundenartikel im Stamm von Artikel (für den Buchungsweg) und im Leser des WMS.</summary>
    public Guid Item(string name, bool serials = false, bool asset = false, Guid? client = null)
    {
        var id = Lb.Item(name, serialNumbers: serials);
        _items++;
        Items.Items[id] = Summary(id, client ?? ClientId, $"K{_items:000}", name, serials, asset);
        return id;
    }

    /// <summary>Kurzfassung eines Kundenartikels (eine Stelle für die Felder von WK).</summary>
    public static WmsItemSummary Summary(Guid id, Guid client, string number, string name, bool serials, bool asset) =>
        new(id, client, number, name, serials, HasAssetNumber: asset);

    /// <summary>Seriennummer im gewünschten Zustand (über die Übernahme, ohne Journal).</summary>
    public SerialNumber Serial(string number, Guid itemId, SerialState state = SerialState.Captured, StorageLocation? at = null, Guid? client = null)
    {
        var serial = SerialNumber.Import(
            SerialNumberId.New(),
            new SerialImportData(DataOrigin.Wms, SerialKind.Serial, number, itemId, WmsClientId.From(client ?? ClientId), state, at?.Id, null, null, false, null));
        Serials.All.Add(serial);
        return serial;
    }

    /// <summary>Artikelcode eines Mengenartikels.</summary>
    public SerialNumber ItemCode(string code, Guid itemId)
    {
        var serial = SerialNumber.Import(
            SerialNumberId.New(),
            new SerialImportData(DataOrigin.Wms, SerialKind.ItemCode, code, itemId, WmsClientId.From(ClientId), SerialState.Captured, null, null, null, false, null));
        Serials.All.Add(serial);
        return serial;
    }

    /// <summary>Bestand von Hand (wie aus der Übernahme).</summary>
    public void Put(StorageLocation bin, Guid itemId, decimal quantity) => Lb.Stock.Put(bin, itemId, quantity);

    public decimal QuantityAt(StorageLocation bin, Guid itemId) => Lb.Stock.QuantityAt(bin, itemId);

    /// <summary>Lagerauftrag mit einer Etappe und Zeilen (Auftragsart 1 Auslagern, 2 Einlagern).</summary>
    public WmsOrder Order(params (Guid ItemId, decimal Quantity, int LineType)[] lines)
    {
        var order = WmsOrder.Create(WmsOrderId.New(), BookingFixture.OrderId, WmsClientId.From(ClientId), null, WmsOrderSource.Mask, null);
        order.AddTask(BookingFixture.TaskId);
        foreach (var (itemId, quantity, lineType) in lines)
        {
            order.AddLine(BookingFixture.TaskId, new WmsLineInput(WmsItemId.From(itemId), quantity, lineType, string.Empty, 0m, null));
        }

        Orders.All.Add(order);
        return order;
    }

    public static WmsOrderBookingContext Context(WmsDirection direction, bool overbooking = false, bool additional = false) =>
        new(BookingFixture.OrderId, BookingFixture.TaskId, BookingFixture.OrderNumber, 1, direction, overbooking, additional);

    public static WmsBookingLineInput SerialLine(int number, string serial, StorageLocation? source = null, StorageLocation? target = null, Guid? itemId = null) =>
        new(number, serial, itemId, null, 1m, null, source?.Id.Value, null, target?.Id.Value, null);

    public static WmsBookingLineInput QuantityLine(int number, Guid itemId, decimal quantity, StorageLocation? source = null, StorageLocation? target = null) =>
        new(number, null, itemId, null, quantity, null, source?.Id.Value, null, target?.Id.Value, null);

    public static WmsBookingInput Input(params WmsBookingLineInput[] lines) => new(Guid.NewGuid(), ClientId, lines, WmsBookingEngine.OriginDevice);

    public Task<Result<WmsBookingResult>> Book(WmsBookingKind kind, WmsBookingInput input, WmsOrderBookingContext? order = null) =>
        Engine().BookAsync(kind, input, order, UserId, CancellationToken.None);

    public Task<Result<WmsBookingResult>> Book(WmsBookingKind kind, params WmsBookingLineInput[] lines) => Book(kind, Input(lines));
}

/// <summary>Erwartungen an Buchungen des Dienstes.</summary>
internal static class WmsBookingExpectations
{
    public static WmsBookingResult ShouldApply(this Result<WmsBookingResult> result)
    {
        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        result.Value.Applied.Should().BeTrue(string.Join("; ", result.Value.Issues.Select(issue => $"{issue.Rule}: {issue.Message}")));
        result.Value.Issues.Should().OnlyContain(issue => issue.IsWarning);
        return result.Value;
    }

    public static IReadOnlyList<WmsBookingIssue> ShouldRefuse(this Result<WmsBookingResult> result, string rule)
    {
        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        result.Value.Applied.Should().BeFalse();
        result.Value.MovementIds.Should().BeEmpty();
        result.Value.Issues.Should().Contain(issue => issue.Rule == rule && !issue.IsWarning);
        return result.Value.Issues;
    }
}
