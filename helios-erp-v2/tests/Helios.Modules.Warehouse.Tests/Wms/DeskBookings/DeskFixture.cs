using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.DeskBookings;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Tests.Bookings;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.DeskBookings;

/// <summary>Test-Doppel der Handbuchung: Buchungsdienst, Lagerauftrag, Lagerkunden, Kundenartikel und Fächer.</summary>
internal sealed class DeskFixture
{
    private ICurrentUser _user = null!;
    private Guid _userId;

    public static readonly Guid ClientId = Guid.Parse("0193f1a0-0000-7000-8000-00000000c001");
    public static readonly Guid OtherClientId = Guid.Parse("0193f1a0-0000-7000-8000-00000000c002");
    public static readonly Guid SerialItem = Guid.Parse("0193f1a0-0000-7000-8000-0000000000a1");
    public static readonly Guid QuantityItem = Guid.Parse("0193f1a0-0000-7000-8000-0000000000a2");
    public static readonly Guid BinA = Guid.Parse("0193f1a0-0000-7000-8000-0000000000b1");
    public static readonly Guid BinB = Guid.Parse("0193f1a0-0000-7000-8000-0000000000b2");
    public static readonly Guid TaskId = Guid.Parse("0193f1a0-0000-7000-8000-0000000000e1");
    public static readonly Guid OrderId = Guid.Parse("0193f1a0-0000-7000-8000-0000000000d1");

    /// <summary>Beide Rechte zum Buchen.</summary>
    public static readonly string[] Booker = [WarehousePermissions.StockEdit, WmsPermissions.DeskBookingsEdit];

    /// <summary>Beide Rechte zum Ansehen.</summary>
    public static readonly string[] Viewer = [WarehousePermissions.StockView, WmsPermissions.DeskBookingsView];

    public DeskFixture()
    {
        User = StructureUsers.User(null, null, Booker);
        Engine.FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((WmsBookingResult?)null);
        Engine.BookAsync(Arg.Any<WmsBookingKind>(), Arg.Any<WmsBookingInput>(), Arg.Any<WmsOrderBookingContext?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Ok(Applied(call.ArgAt<WmsBookingInput?>(1))));
        Clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlySet<Guid>?)null);
        Clients.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Guid>() == ClientId ? Client(ClientId, "Museum Muster")
                : call.Arg<Guid>() == OtherClientId ? Client(OtherClientId, "Galerie Beispiel") : null);
        Items.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<WmsItemSummary>)ItemList.Where(item => call.Arg<IReadOnlyCollection<Guid>>().Contains(item.ItemId)).ToList());
        Locations.LoadAsync(Arg.Any<CancellationToken>()).Returns(new WmsDeskLocationContext(
            new LocationTree([]),
            new WarehouseScope(true, null),
            new HashSet<Guid>()));
        Locations.GetFactsAsync(Arg.Any<WmsDeskLocationContext>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyDictionary<Guid, WmsDeskLocationFacts>)call.Arg<IReadOnlyCollection<Guid>>()
                .Where(Facts.ContainsKey)
                .Distinct()
                .ToDictionary(id => id, id => Facts[id]));
        Orders.CompleteAsync(Arg.Any<Guid>(), Arg.Any<WmsDirection>(), Arg.Any<WmsBookingInput>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Ok(Applied(call.ArgAt<WmsBookingInput?>(2))));
        Orders.AcceptAsync(Arg.Any<Guid>(), Arg.Any<WmsDirection>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Ok(new WmsTaskLock(call.ArgAt<Guid>(0), call.ArgAt<WmsDirection>(1), call.ArgAt<Guid>(2), "Muster Max", DateTimeOffset.UnixEpoch)));
        Orders.GetLockAsync(Arg.Any<Guid>(), Arg.Any<WmsDirection>(), Arg.Any<CancellationToken>()).Returns((WmsTaskLock?)null);
        Orders.NotifyTaskStatusAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Result.Ok());
        Tasks.GetTaskAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call => call.Arg<Guid>() == TaskId ? Task : null);
        Tasks.ListLinesAsync(Arg.Any<Guid>(), Arg.Any<WmsDirection?>(), Arg.Any<CancellationToken>())
            .Returns(_ => (IReadOnlyList<WmsTaskLineView>)TaskLines);
        OrderRepository.GetByTaskAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((WmsOrder?)null);
        Bookings.FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((WmsBooking?)null);
    }

    public IWmsBookingEngine Engine { get; } = Substitute.For<IWmsBookingEngine>();

    public IWmsDeviceOrders Orders { get; } = Substitute.For<IWmsDeviceOrders>();

    public IWmsTaskDirectory Tasks { get; } = Substitute.For<IWmsTaskDirectory>();

    public IWmsTaskReleaseHook ReleaseHook { get; } = Substitute.For<IWmsTaskReleaseHook>();

    public IWmsClientDirectory Clients { get; } = Substitute.For<IWmsClientDirectory>();

    public IWmsItemReader Items { get; } = Substitute.For<IWmsItemReader>();

    public IWmsDeskLocations Locations { get; } = Substitute.For<IWmsDeskLocations>();

    /// <summary>Verfolgter Lagerauftrag der Etappe (Zählung der Zeilen ohne Lieferung nach dem Abschluss).</summary>
    public IWmsOrderRepository OrderRepository { get; } = Substitute.For<IWmsOrderRepository>();

    /// <summary>Gespeicherte Vorgänge (Lagerkunde einer Wiederholung).</summary>
    public IWmsBookingRepository Bookings { get; } = Substitute.For<IWmsBookingRepository>();

    public FakeBookingSession Session { get; } = new();

    /// <summary>Buchender; die Id wird beim Setzen gemerkt, damit Erwartungen den Ersatz nicht mitten in einer Einrichtung abfragen.</summary>
    public ICurrentUser User
    {
        get => _user;
        set
        {
            _user = value;
            _userId = value.Id?.Value ?? Guid.Empty;
        }
    }

    public List<WmsItemSummary> ItemList { get; } =
    [
        DeskItems.Summary(SerialItem, ClientId, "A-100", "Vitrine", hasSerialNumbers: true),
        DeskItems.Summary(QuantityItem, ClientId, "K-200", "Kartons", hasSerialNumbers: false),
    ];

    public Dictionary<Guid, WmsDeskLocationFacts> Facts { get; } = new()
    {
        [BinA] = new WmsDeskLocationFacts(BinA, "ZH-1-A-01", true, true, false, true, true),
        [BinB] = new WmsDeskLocationFacts(BinB, "ZH-1-A-02", true, true, false, true, true),
    };

    public WmsTaskView Task { get; set; } = DeskTasks.View(TaskId, OrderId, ClientId, 15000123, 2);

    public List<WmsTaskLineView> TaskLines { get; } = [];

    public Guid UserId => _userId;

    public BookWmsDeskHandler Handler() =>
        new(Engine, Orders, Tasks, ReleaseHook, Clients, Items, Locations, OrderRepository, Bookings, Session, User, NullLogger<BookWmsDeskHandler>.Instance);

    /// <summary>Gespeicherter Vorgang des Lagerkunden <paramref name="clientId"/> mit diesem Vorgangsschlüssel.</summary>
    public void StoredBooking(Guid bookingId, Guid clientId) =>
        Bookings.FindAsync(bookingId, Arg.Any<CancellationToken>()).Returns(WmsBooking.Record(
            Guid.NewGuid(), bookingId, WmsBookingKind.Store, WmsClientId.From(clientId), null, UserId, WmsBookingEngine.OriginMask, DateTimeOffset.UnixEpoch, 1, "{}"));

    /// <summary>
    /// Lagerauftrag der Etappe mit diesen Zeilen (verfolgt über <see cref="OrderRepository"/>); die Sichten in
    /// <see cref="TaskLines"/> tragen dieselben Ids.
    /// </summary>
    public WmsOrder AddOrder(params (Guid ItemId, decimal Quantity, WmsDirection Direction)[] lines)
    {
        var order = WmsOrder.Create(WmsOrderId.New(), OrderId, WmsClientId.From(ClientId), null, WmsOrderSource.Mask, null);
        order.AddTask(TaskId);
        foreach (var (itemId, quantity, direction) in lines)
        {
            var type = direction == WmsDirection.Issue ? WmsLineTypes.Issue : WmsLineTypes.Receipt;
            var line = order.AddLine(TaskId, new WmsLineInput(WmsItemId.From(itemId), quantity, type, string.Empty, 0m, null));
            TaskLines.Add(DeskTasks.Line(TaskId, itemId, quantity, direction) with { LineId = line.Id.Value });
        }

        OrderRepository.GetByTaskAsync(TaskId, Arg.Any<CancellationToken>()).Returns(order);
        return order;
    }

    public static WmsClientInfo Client(Guid id, string name, bool isDeleted = false) =>
        new(id, 7, "MUS", name, string.Empty, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), string.Empty, true, isDeleted, null);

    /// <summary>Gebucht; ohne Eingabe (Einrichtung mit Platzhaltern) ein leeres Ergebnis.</summary>
    public static WmsBookingResult Applied(WmsBookingInput? input) =>
        input is null
            ? new(Guid.Empty, true, false, 0, 0m, [], [])
            : new(input.BookingId, true, false, input.Lines.Count(line => line.SerialNumber is not null), input.Lines.Sum(line => line.Quantity), [], [Guid.NewGuid()]);

    public static WmsBookingResult Refused(Guid bookingId, params WmsBookingIssue[] issues) =>
        new(bookingId, false, false, 0, 0m, issues, []);

    /// <summary>Einlagern von Seriennummern ins Fach A.</summary>
    public static BookWmsDesk StoreSerials(params string[] numbers) =>
        new(Guid.NewGuid(), ClientId, BookingMode.Store, null, false,
            [new WmsDeskLineInput(1, SerialItem, numbers.Length, numbers, null, BinA, "Eingang Ausstellung")]);

    /// <summary>Offene Zeile der Etappe.</summary>
    public WmsTaskLineView AddTaskLine(Guid itemId, decimal quantity, WmsDirection direction, decimal delivered = 0m, WmsProcessingState state = WmsProcessingState.Open)
    {
        var line = DeskTasks.Line(TaskId, itemId, quantity, direction, delivered, state);
        TaskLines.Add(line);
        return line;
    }
}
