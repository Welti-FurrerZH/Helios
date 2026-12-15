#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.DeskBookings;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Bookings;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Tests.Bookings;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Modules.Warehouse.Tests.Wms.Bookings;
using Helios.Modules.Warehouse.Tests.Wms.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.DeskBookings;

/// <summary>
/// Abgelehnte Handbuchung auf eine Etappe mit dem echten Lager-Kontext und der echten <see cref="StockBookingSession"/>
/// (Nachprüfung W5, Pflichtfälle 8.9 «abgelehnte Buchung auf Auftrag»; Muster <c>TW/Bookings/BookingInfrastructureTests</c>,
/// ohne Datenbank). Bestand, Bewegungen und Vorgänge liegen nur in der Verfolgung des Kontexts (<see cref="TrackedStock"/>,
/// <see cref="TrackedWmsBookings"/>); Lagerauftrag und Seriennummern sind angehängt wie nach dem Laden. «Speichern» schreibt
/// genau die Änderungen, die die Verfolgung danach noch hat (<see cref="Save"/>).
/// </summary>
public sealed class WmsDeskTaskSessionTests : IDisposable
{
    private static readonly Guid Client = WmsBookingFixture.ClientId;
    private static readonly Guid TaskId = BookingFixture.TaskId;

    private readonly WarehouseDbContext _context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
    private readonly StockBookingSession _session;
    private readonly TrackedStock _stock;
    private readonly TrackedWmsBookings _bookings;
    private readonly WmsBookingFixture _wb = new();
    private readonly WmsOrderTestKit _kit = new();
    private readonly IWmsTaskReleaseHook _hook = Substitute.For<IWmsTaskReleaseHook>();
    private readonly IWmsClientDirectory _clients = Substitute.For<IWmsClientDirectory>();
    private readonly IWmsLocationAdmin _admin = Substitute.For<IWmsLocationAdmin>();
    private readonly IWmsLocationCodes _codes = Substitute.For<IWmsLocationCodes>();
    private readonly StorageLocation _bin;
    private readonly Guid _item;
    private readonly Guid _bookerId;

    public WmsDeskTaskSessionTests()
    {
        _session = new StockBookingSession(_context);
        _stock = new TrackedStock(_context);
        _bookings = new TrackedWmsBookings(_context);
        _wb.Lb.User = StructureUsers.User(
            _wb.Lb.Structure.Names,
            StructureFixture.DepartmentA,
            WarehousePermissions.StockView,
            WarehousePermissions.StockEdit,
            WmsPermissions.DeskBookingsEdit);
        _bookerId = _wb.Lb.User.Id!.Value.Value;
        var chain = _wb.Lb.Structure.Chain("Zürich", StructureFixture.DepartmentA);
        _bin = chain.Bin;
        _admin.ListWmsWarehouseIdsAsync(Arg.Any<CancellationToken>()).Returns(new List<Guid> { chain.Warehouse.Id.Value });
        _codes.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(call =>
            (IReadOnlyDictionary<Guid, WmsLocationCodeInfo>)call.Arg<IReadOnlyCollection<Guid>>().ToDictionary(
                id => id,
                id => new WmsLocationCodeInfo(id, StorageLocationKind.Bin, "F1", "F1", "ZH-EG-R1-F1", "Pfad", chain.Warehouse.Id.Value, true, false)));
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlySet<Guid>?)null);
        _clients.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call => DeskFixture.Client(call.Arg<Guid>(), "Museum Muster"));
        _kit.TaskInfoIs(TaskId, new DateOnly(2026, 12, 15), orderNumber: BookingFixture.OrderNumber, taskNumber: 1);
        _kit.OrderGateway.RaiseTaskStatusAsync(default, default, default).ReturnsForAnyArgs(Result.Ok());

        _item = _wb.Item("Vitrine", serials: true);
        _kit.Items.Items.Add(_wb.Items.Items[_item]);
    }

    public void Dispose() => _context.Dispose();

    /// <summary>
    /// Seriennummer im Zustand 3, Etappe vorher frei, Zeilen 15: Nach dem Befehl und seiner Speicherung ist die Etappe
    /// frei, alle Zeilen der Richtung stehen auf 15, die Scanliste besteht, <c>wms_bookings</c> hat keine Zeile, Bestand,
    /// Seriennummern und Journale sind unverändert, keine Nachmeldung. Die Wiederholung mit derselben <c>BookingId</c>
    /// und berichtigten Zeilen bucht und schliesst die Richtung.
    /// </summary>
    [Fact]
    public async Task Abgelehnte_Buchung_auf_Etappe_hinterlaesst_nach_der_Speicherung_die_Etappe_wie_vorher_und_die_Wiederholung_bucht()
    {
        var order = Order((_item, 1m, WmsLineTypes.Issue), (_item, 1m, WmsLineTypes.Receipt));
        var issued = Serial("SN-1", SerialState.Issued, null);
        var inStock = Serial("SN-2", SerialState.InStock, _bin);
        _stock.Put(_bin, _item, 1m);
        var request = RemoveForTask("SN-1");

        var refused = await BookAsync(request);

        refused.ShouldRefuse(WmsRuleNames.SerialState);
        Save().Should().BeEmpty("die abgelehnte Buchung hinterlässt nichts zum Speichern");
        order.GetTask(TaskId).LockedByUserId.Should().BeNull();
        order.GetTask(TaskId).LockedDirection.Should().BeNull();
        order.LinesOf(TaskId, WmsDirection.Issue).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Open && line.DeliveredQuantity == 0m);
        order.LinesOf(TaskId, WmsDirection.Receipt).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Open);
        await _hook.DidNotReceiveWithAnyArgs().OnReleasedAsync(default, default, default);
        await _kit.OrderGateway.DidNotReceiveWithAnyArgs().RaiseTaskStatusAsync(default, default, default);
        _bookings.Live.Should().BeEmpty();
        _stock.Movements.Should().BeEmpty();
        _stock.QuantityAt(_bin, _item).Should().Be(1m);
        issued.State.Should().Be(SerialState.Issued);
        issued.JournalEntries.Should().BeEmpty();
        inStock.State.Should().Be(SerialState.InStock);
        inStock.JournalEntries.Should().BeEmpty();
        _wb.Tracking.Stages.Should().BeEmpty();

        var repeated = await BookAsync(request with { Lines = [Line("SN-2")] });

        repeated.ShouldApply().WasRepeated.Should().BeFalse();
        order.LinesOf(TaskId, WmsDirection.Issue).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Completed)
            .And.Subject.Single().DeliveredQuantity.Should().Be(1m);
        order.GetTask(TaskId).LockedByUserId.Should().BeNull();
        inStock.State.Should().Be(SerialState.Issued);
        _stock.QuantityAt(_bin, _item).Should().Be(0m);
        var written = Save();
        written.Should().Contain("WmsBooking Added").And.Contain("StockMovement Added");
        _bookings.Live.Should().ContainSingle().Which.BookingId.Should().Be(request.BookingId);
        await _hook.Received(1).OnReleasedAsync(TaskId, (int)WmsDirection.Issue, Arg.Any<CancellationToken>());
    }

    /// <summary>Mehr als der Bestand (Ablehnung des Buchungswegs nach dem Annehmen): ebenso nichts gespeichert.</summary>
    [Fact]
    public async Task Mehr_als_der_Bestand_auf_Etappe_laesst_Etappe_Bestand_und_Vorgaenge_unveraendert()
    {
        var kartons = _wb.Item("Kartons");
        _kit.Items.Items.Add(_wb.Items.Items[kartons]);
        var order = Order((kartons, 5m, WmsLineTypes.Issue));
        _stock.Put(_bin, kartons, 2m);
        var request = new BookWmsDesk(Guid.NewGuid(), Client, BookingMode.Remove, TaskId, false,
            [new WmsDeskLineInput(1, kartons, 5m, null, _bin.Id.Value, null, "Lieferung")]);

        var refused = await BookAsync(request);

        refused.ShouldRefuse(WmsRuleNames.StockInsufficient);
        Save().Should().BeEmpty();
        order.GetTask(TaskId).LockedByUserId.Should().BeNull();
        order.LinesOf(TaskId, WmsDirection.Issue).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Open);
        _stock.QuantityAt(_bin, kartons).Should().Be(2m);
        _stock.Movements.Should().BeEmpty();
        _bookings.Live.Should().BeEmpty();
        await _hook.DidNotReceiveWithAnyArgs().OnReleasedAsync(default, default, default);

        (await BookAsync(request with { Lines = [request.Lines[0] with { Quantity = 2m }] })).ShouldApply();
        order.LinesOf(TaskId, WmsDirection.Issue).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Completed);
        _stock.QuantityAt(_bin, kartons).Should().Be(0m);
    }

    /// <summary>Hielt der Buchende die Sperre schon vorher (gespeichert), bleibt sie nach der Ablehnung mit den Zeilen auf 21.</summary>
    [Fact]
    public async Task Vorher_gehaltene_Sperre_des_Buchenden_bleibt_nach_der_Ablehnung()
    {
        var since = new DateTimeOffset(2026, 12, 15, 7, 30, 0, TimeSpan.Zero);
        var order = Order([(_item, 1m, WmsLineTypes.Issue)], loaded => loaded.Lock(TaskId, _bookerId, WmsDirection.Issue, since, isAdministrator: false));
        var issued = Serial("SN-1", SerialState.Issued, null);

        var refused = await BookAsync(RemoveForTask("SN-1"));

        refused.ShouldRefuse(WmsRuleNames.SerialState);
        Save().Should().BeEmpty();
        order.GetTask(TaskId).LockedByUserId.Should().Be(_bookerId);
        order.GetTask(TaskId).LockedDirection.Should().Be(WmsDirection.Issue);
        order.GetTask(TaskId).LockedAt.Should().Be(since);
        order.LinesOf(TaskId, WmsDirection.Issue).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.InProgress);
        issued.State.Should().Be(SerialState.Issued);
        await _hook.DidNotReceiveWithAnyArgs().OnReleasedAsync(default, default, default);
    }

    // ---- Aufbau ------------------------------------------------------------------------------------

    /// <summary>Lagerauftrag (dasselbe Objekt für WA und WB), angehängt wie nach dem Laden.</summary>
    private WmsOrder Order(params (Guid ItemId, decimal Quantity, int LineType)[] lines) => Order(lines, null);

    /// <summary>Lagerauftrag; <paramref name="saved"/> ändert ihn vor dem Anhängen (der Stand gilt als gespeichert).</summary>
    private WmsOrder Order((Guid ItemId, decimal Quantity, int LineType)[] lines, Action<WmsOrder>? saved)
    {
        var order = _wb.Order(lines);
        saved?.Invoke(order);
        _kit.Orders.Orders.Add(order);
        _context.Attach(order);
        _context.Entry(order).State.Should().Be(EntityState.Unchanged);
        return order;
    }

    private SerialNumber Serial(string number, SerialState state, StorageLocation? at)
    {
        var serial = _wb.Serial(number, _item, state, at);
        _context.Attach(serial);
        return serial;
    }

    private WmsDeskLineInput Line(params string[] numbers) =>
        new(1, _item, numbers.Length, numbers, _bin.Id.Value, null, "Lieferung");

    private BookWmsDesk RemoveForTask(params string[] numbers) =>
        new(Guid.NewGuid(), Client, BookingMode.Remove, TaskId, false, [Line(numbers)]);

    /// <summary>
    /// Was <c>UnitOfWorkBehavior</c> nach dem Befehl schreiben würde (Art und Zustand je Eintrag); danach gilt alles als
    /// gespeichert.
    /// </summary>
    private List<string> Save()
    {
        _context.ChangeTracker.DetectChanges();
        var written = _context.ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(entry => $"{entry.Metadata.ClrType.Name} {entry.State}")
            .ToList();
        _context.ChangeTracker.AcceptAllChanges();
        return written;
    }

    private Task<Result<WmsBookingResult>> BookAsync(BookWmsDesk request)
    {
        var service = new StockBookingService(
            _stock,
            _wb.Lb.Structure.Store,
            _wb.Lb.Structure.Items,
            _wb.Lb.Structure.Names,
            _wb.Lb.Orders,
            _wb.Lb.Rent,
            _session,
            _wb.Lb.User,
            _wb.Lb.Clock);
        var engine = new WmsBookingEngine(
            _bookings,
            _wb.Serials,
            _wb.Relocations,
            _wb.Orders,
            _wb.Items,
            _wb.Codes,
            _wb.Lb.Structure.Store,
            _stock,
            service,
            _session,
            _wb.Tracking,
            _wb.Lb.User,
            _wb.Lb.Clock);
        var deviceOrders = new WmsDeviceOrders(
            _kit.Reader,
            _kit.Orders,
            _kit.Directory,
            _kit.OrderGateway,
            _kit.UserSettings,
            engine,
            _kit.Tracking,
            _hook,
            _kit.Names,
            WmsSettings.Default,
            _kit.Clock,
            NullLogger<WmsDeviceOrders>.Instance);
        var locations = new WmsDeskLocations(_wb.Lb.Structure.Store, _wb.Lb.Structure.Names, _wb.Lb.User, _admin, _codes);
        var handler = new BookWmsDeskHandler(
            engine,
            deviceOrders,
            _kit.Directory,
            _hook,
            _clients,
            _wb.Items,
            locations,
            _wb.Orders,
            _bookings,
            _session,
            _wb.Lb.User,
            NullLogger<BookWmsDeskHandler>.Instance);
        return handler.Handle(request, CancellationToken.None);
    }
}

/// <summary>
/// Bestand und Bewegungen nur in der Verfolgung des Kontexts: Abfragen liefern die verfolgten, nicht gelöschten Objekte
/// (wie EF im selben Scope); was das Verwerfen löst, ist danach auch für die Abfragen weg.
/// </summary>
internal sealed class TrackedStock(WarehouseDbContext context) : IStockRepository
{
    public IReadOnlyList<StockMovement> Movements => Live<StockMovement>().ToList();

    /// <summary>Gespeicherter Bestand (angehängt).</summary>
    public StockBalance Put(StorageLocation location, Guid itemId, decimal quantity)
    {
        var balance = StockBalance.Open(StockBalanceId.New(), location.Id, itemId, quantity, new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero));
        context.Attach(balance);
        return balance;
    }

    public decimal QuantityAt(StorageLocation location, Guid itemId) =>
        Live<StockBalance>().Where(balance => balance.LocationId == location.Id && balance.ItemId == itemId).Sum(balance => balance.Quantity);

    public Task<IReadOnlyList<StockBalance>> ListAtAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StockBalance>>(Live<StockBalance>().Where(balance => locationIds.Contains(balance.LocationId)).ToList());

    public Task<IReadOnlyList<StockBalance>> ListOfItemAsync(Guid itemId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StockBalance>>(Live<StockBalance>().Where(balance => balance.ItemId == itemId).ToList());

    public Task<IReadOnlyList<StockBalance>> ListOfItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StockBalance>>(Live<StockBalance>().Where(balance => itemIds.Contains(balance.ItemId)).ToList());

    public Task<StockBalance?> FindAsync(StorageLocationId locationId, Guid itemId, CancellationToken ct = default) =>
        Task.FromResult(Live<StockBalance>().FirstOrDefault(balance => balance.LocationId == locationId && balance.ItemId == itemId));

    public Task<bool> BookingExistsAsync(Guid bookingId, CancellationToken ct = default) =>
        Task.FromResult(Live<StockMovement>().Any(movement => movement.BookingId == bookingId));

    public Task<IReadOnlyList<StockMovement>> ListBookingAsync(Guid bookingId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StockMovement>>(Live<StockMovement>().Where(movement => movement.BookingId == bookingId).OrderBy(movement => movement.LineNumber).ToList());

    public Task<IReadOnlyList<StockMovement>> ListPendingSyncAsync(int take, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StockMovement>>(Live<StockMovement>().Where(movement => movement.OrderSync == SyncState.Pending).Take(take).ToList());

    public void Add(StockBalance balance) => context.Add(balance);

    public void Remove(StockBalance balance) => context.Remove(balance);

    public void Add(StockMovement movement) => context.Add(movement);

    private IEnumerable<T> Live<T>()
        where T : class =>
        context.ChangeTracker.Entries<T>()
            .Where(entry => entry.State is not (EntityState.Deleted or EntityState.Detached))
            .Select(entry => entry.Entity);
}

/// <summary>Vorgänge (<c>wms_bookings</c>) nur in der Verfolgung des Kontexts.</summary>
internal sealed class TrackedWmsBookings(WarehouseDbContext context) : IWmsBookingRepository
{
    public IReadOnlyList<WmsBooking> Live =>
        context.ChangeTracker.Entries<WmsBooking>()
            .Where(entry => entry.State is not (EntityState.Deleted or EntityState.Detached))
            .Select(entry => entry.Entity)
            .ToList();

    public Task<WmsBooking?> FindAsync(Guid bookingId, CancellationToken cancellationToken) =>
        Task.FromResult(Live.FirstOrDefault(booking => booking.BookingId == bookingId));

    public void Add(WmsBooking booking) => context.Add(booking);
}
#endif
