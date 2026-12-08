using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Tests.Rental.Integration;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Tests.Bookings;

/// <summary>Speicher, Ports und Buchungsweg der Lagerbuchungen für einen Test.</summary>
internal sealed class BookingFixture
{
    public static readonly Guid OrderId = Guid.Parse("0b000000-0000-4000-8000-0000000000a1");
    public static readonly Guid TaskId = Guid.Parse("0b000000-0000-4000-8000-0000000000a2");
    public static readonly Guid SecondTaskId = Guid.Parse("0b000000-0000-4000-8000-0000000000a3");
    public static readonly Guid ReturnTaskId = Guid.Parse("0b000000-0000-4000-8000-0000000000a4");
    public static readonly Guid CustomerId = Guid.Parse("0b000000-0000-4000-8000-0000000000a5");

    /// <summary>Auftrag «150-00123».</summary>
    public const int OrderNumber = 15_000_123;

    private int _items;

    public BookingFixture()
    {
        Orders.Tasks.Add(new WarehouseTaskRef(TaskId, OrderId, OrderNumber, 1, false, CustomerId, StructureFixture.DepartmentA, false));
        Orders.Tasks.Add(new WarehouseTaskRef(SecondTaskId, OrderId, OrderNumber, 2, false, CustomerId, StructureFixture.DepartmentA, false));
        Orders.Tasks.Add(new WarehouseTaskRef(ReturnTaskId, OrderId, OrderNumber, 3, true, CustomerId, StructureFixture.DepartmentA, false));
        User = Structure.Editor(StructureFixture.DepartmentA);
    }

    public StructureFixture Structure { get; } = new();

    public BookingStock Stock { get; } = new();

    public FakeOrderGateway Orders { get; } = new();

    private FakeSyncQueue? _queue;

    /// <summary>Warteschlange des Abgleichs über die Bewegungen in <see cref="Stock"/>.</summary>
    public FakeSyncQueue Queue => _queue ??= new FakeSyncQueue(Stock);

    public FakeRentLedger Rent { get; } = new();

    public FakeBookingSession Session { get; } = new();

    public RentTestClock Clock { get; } = new();

    public ICurrentUser User { get; set; }

    public DateOnly ValueDate { get; } = new(2026, 11, 18);

    /// <summary>Fach «F1» im Lagerhaus des Bereichs A (Freigabe für A).</summary>
    public StorageLocation BinA(string name = "Zürich") => Structure.Chain(name, StructureFixture.DepartmentA).Bin;

    /// <summary>Artikel im Stamm; Gruppenart 1 Verkauf, 3 Miete, 9 Hilfsmaterial.</summary>
    public Guid Item(string name, int group = 1, bool warehouseRent = false, bool serialNumbers = false)
    {
        var id = Guid.NewGuid();
        _items++;
        Structure.Items.Items.Add(new WarehouseItem(id, $"A{_items}", name, group, warehouseRent, null, null, serialNumbers, false, false, true));
        return id;
    }

    /// <summary>Position des Auftrags 150-00123 (Etappe 1, falls nicht anders angegeben).</summary>
    public WarehousePosition Position(
        Guid itemId,
        int group = 1,
        int status = 20,
        decimal quantity = 5m,
        decimal delivered = 0m,
        Guid? taskId = null,
        int taskNumber = 1,
        bool deleted = false,
        bool warehouseRent = false)
    {
        var position = new WarehousePosition(
            Guid.NewGuid(),
            OrderId,
            OrderNumber,
            taskId ?? TaskId,
            taskNumber,
            taskId == ReturnTaskId,
            itemId,
            group,
            warehouseRent,
            quantity,
            delivered,
            status,
            CustomerId,
            deleted);
        Orders.Positions[position.PositionId] = position;
        return position;
    }

    public StockBookingService Service(ICurrentUser? user = null) =>
        new(Stock, Structure.Store, Structure.Items, Structure.Names, Orders, Rent, Session, user ?? User, Clock);

    public Task<Result<StockBookingResult>> Book(BookingMode mode, params StockBookingLineInput[] lines) =>
        BookWith(Guid.NewGuid(), mode, isReturn: false, skipScope: false, lines);

    public Task<Result<StockBookingResult>> BookWith(Guid bookingId, BookingMode mode, bool isReturn, bool skipScope, params StockBookingLineInput[] lines) =>
        Service().BookAsync(
            new StockBookingRequest(bookingId, mode, ValueDate, isReturn, lines, null, skipScope),
            StockMovementOrigin.Mask,
            User.Id?.Value,
            CancellationToken.None);

    public static StockBookingLineInput Line(
        int number,
        Guid itemId,
        decimal quantity,
        StorageLocation? source = null,
        StorageLocation? target = null,
        WarehousePosition? position = null,
        string description = "Artikel buchen: Test",
        Guid? orderId = null,
        Guid? taskId = null) =>
        new(
            number,
            itemId,
            quantity,
            source?.Id.Value,
            target?.Id.Value,
            description,
            orderId ?? position?.OrderId,
            taskId ?? position?.TaskId,
            position?.PositionId);
}

/// <summary>Erwartungen an Buchungen.</summary>
internal static class BookingExpectations
{
    public static StockBookingResult ShouldBook(this Result<StockBookingResult> result)
    {
        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        result.Value.Issues.Should().BeEmpty();
        return result.Value;
    }

    public static IReadOnlyList<BookingIssue> ShouldRefuse(this Result<StockBookingResult> result)
    {
        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        result.Value.MovementCount.Should().Be(0);
        result.Value.MovementIds.Should().BeEmpty();
        result.Value.Issues.Should().NotBeEmpty();
        return result.Value.Issues;
    }
}
