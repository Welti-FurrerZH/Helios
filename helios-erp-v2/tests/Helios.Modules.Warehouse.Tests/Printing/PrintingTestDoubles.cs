using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Printing;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Models;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Printing;

/// <summary>Speicher, Ports und Handler der Drucklisten für einen Test (Paket LD).</summary>
internal sealed class PrintingFixture
{
    public static readonly Guid DepartmentA = Guid.Parse("7d000000-0000-4000-8000-0000000000a1");
    public static readonly Guid DepartmentB = Guid.Parse("7d000000-0000-4000-8000-0000000000b2");

    public PrintingFixture()
    {
        Names.Departments.Add(new WarehouseDepartment(DepartmentA, null, 1, "Zürich", false, []));
        Names.Departments.Add(new WarehouseDepartment(DepartmentB, null, 2, "Basel", false, []));
    }

    public PrintTree Tree { get; } = new();

    public PrintJournal Journal { get; } = new();

    public PrintStock Stock { get; } = new();

    public PrintNames Names { get; } = new();

    public PrintCatalog Items { get; } = new();

    public PrintOrders Orders { get; } = new();

    public PrintDemand Demand { get; } = new();

    public PrintLayouts Layouts { get; } = new();

    public CapturingRenderer Renderer { get; } = new();

    public WarehouseSettings Settings { get; set; } = WarehouseSettings.Default;

    public PrintClock Clock { get; } = new(new DateTimeOffset(2026, 12, 8, 13, 30, 0, TimeSpan.Zero));

    public BuildWarehouseListHandler Handler(ICurrentUser user) =>
        new(Tree, Stock, Journal, Names, Items, Orders, Demand, Layouts, Renderer, Settings, Clock, user, NullLogger<BuildWarehouseListHandler>.Instance);

    public BuildBookingReceiptHandler ReceiptHandler(ICurrentUser user) =>
        new(Stock, Tree, Names, Items, Orders, Layouts, Renderer, Clock, user, NullLogger<BuildBookingReceiptHandler>.Instance);

    public GetWarehouseListOptionsHandler OptionsHandler(ICurrentUser user) => new(Names, Demand, Settings, user);

    public Task<Result<WarehouseListPdf>> Build(ICurrentUser user, WarehouseListKind kind, WarehouseListFilter filter) =>
        Handler(user).Handle(new BuildWarehouseList(kind, filter), CancellationToken.None);

    // ---- Benutzer -----------------------------------------------------------------------------

    /// <summary>Nicht-Administrator mit Leserecht im Bereich.</summary>
    public ICurrentUser Viewer(Guid? department) => User(department, WarehousePermissions.StockView);

    /// <summary>Administrator mit Leserecht.</summary>
    public ICurrentUser Administrator(Guid? department = null) =>
        User(department, WarehousePermissions.StockView, WarehousePermissions.Administrator);

    public ICurrentUser User(Guid? department, params string[] permissions)
    {
        var userId = Guid.NewGuid();
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);
        user.Id.Returns(new UserId(userId));
        user.HasPermission(Arg.Any<string>()).Returns(call => permissions.Contains(call.Arg<string>()));
        if (department is { } value)
        {
            Names.UserDepartments[userId] = value;
        }

        return user;
    }

    // ---- Orte ---------------------------------------------------------------------------------

    public LocationNode Warehouse(string name, Guid department) => Tree.Add(StorageLocationKind.Warehouse, null, name, department: department);

    /// <summary>Lagerhaus → Stockwerk «EG» → Gestell «R1» → Fach «F1».</summary>
    public (LocationNode Warehouse, LocationNode Floor, LocationNode Rack, LocationNode Bin) Chain(string warehouseName, Guid department)
    {
        var warehouse = Warehouse(warehouseName, department);
        var floor = Tree.Add(StorageLocationKind.Floor, warehouse, "EG");
        var rack = Tree.Add(StorageLocationKind.Rack, floor, "R1");
        var bin = Tree.Add(StorageLocationKind.Bin, rack, "F1");
        return (warehouse, floor, rack, bin);
    }

    // ---- Artikel und Bewegungen ---------------------------------------------------------------

    public WarehouseItem Item(string number, string name, int groupType = 3, Guid? groupId = null, bool isActive = true, bool isWarehouseRent = false)
    {
        var item = new WarehouseItem(Guid.NewGuid(), number, name, groupType, isWarehouseRent, groupId, null, false, false, false, isActive);
        Items.Items.Add(item);
        return item;
    }

    public StockMovement Inbound(WarehouseItem item, LocationNode to, decimal quantity, DateOnly valueDate, string text = "Einlagern", Guid? customerId = null, Guid? orderId = null, Guid? taskId = null, Guid? positionId = null) =>
        Journal.Record(StockMovementKind.Inbound, item.Id, quantity, null, to, valueDate, text, customerId, orderId, taskId, positionId, Tree);

    public StockMovement Outbound(WarehouseItem item, LocationNode from, decimal quantity, DateOnly valueDate, string text = "Auslagern", Guid? customerId = null, Guid? orderId = null, Guid? taskId = null, Guid? positionId = null) =>
        Journal.Record(StockMovementKind.Outbound, item.Id, quantity, from, null, valueDate, text, customerId, orderId, taskId, positionId, Tree);

    public StockMovement Transfer(WarehouseItem item, LocationNode from, LocationNode to, decimal quantity, DateOnly valueDate, string text = "Umlagern") =>
        Journal.Record(StockMovementKind.Transfer, item.Id, quantity, from, to, valueDate, text, null, null, null, null, Tree);

    public StockBalance Balance(WarehouseItem item, LocationNode at, decimal quantity) => Stock.Put(at.Id, item.Id, quantity);
}

/// <summary>Der Baum aus Knoten (Lagerkern-Leser im Speicher).</summary>
internal sealed class PrintTree : IWarehouseTreeReader
{
    public List<LocationNode> Nodes { get; } = [];

    public int Loads { get; private set; }

    public LocationNode Add(StorageLocationKind kind, LocationNode? parent, string name, string number = "", Guid? department = null)
    {
        var node = new LocationNode(StorageLocationId.New(), parent?.Id, kind, name, number, false, false, true, department, [], 1);
        Nodes.Add(node);
        return node;
    }

    /// <summary>Hängt den Ort um (z. B. Container auschecken: <paramref name="parent"/> leer).</summary>
    public LocationNode Move(LocationNode node, LocationNode? parent)
    {
        var moved = node with { ParentId = parent?.Id, IsCheckedIn = parent is not null };
        Nodes[Nodes.FindIndex(entry => entry.Id == node.Id)] = moved;
        return moved;
    }

    public LocationTree Build() => new(Nodes);

    public Task<LocationTree> LoadAsync(CancellationToken ct = default)
    {
        Loads++;
        return Task.FromResult(Build());
    }
}

/// <summary>Journal im Speicher mit den Grenzen des Lesers (Seite ≤ 5'000, Orte ≤ 500, Zeitraum).</summary>
internal sealed class PrintJournal : IStockJournalReader
{
    private int _line;

    public List<StockMovement> Movements { get; } = [];

    public List<StockMovementFilter> Searches { get; } = [];

    public int MaxSettingsRange { get; set; } = 366;

    public StockMovement Record(
        StockMovementKind kind,
        Guid itemId,
        decimal quantity,
        LocationNode? from,
        LocationNode? to,
        DateOnly valueDate,
        string text,
        Guid? customerId,
        Guid? orderId,
        Guid? taskId,
        Guid? positionId,
        PrintTree tree)
    {
        _line++;
        var built = tree.Build();
        var draft = new StockMovementDraft(
            Guid.NewGuid(),
            1,
            kind,
            itemId,
            quantity,
            from?.Id,
            from is null ? string.Empty : built.PathOf(from.Id),
            to?.Id,
            to is null ? string.Empty : built.PathOf(to.Id),
            valueDate,
            null,
            customerId,
            orderId,
            taskId,
            positionId,
            false,
            StockMovementOrigin.Mask,
            null,
            text,
            false);
        var bookedAt = new DateTimeOffset(valueDate.ToDateTime(new TimeOnly(8, 0)), TimeSpan.Zero).AddMinutes(_line);
        var movement = StockMovement.Record(StockMovementId.New(), draft, bookedAt);
        Movements.Add(movement);
        return movement;
    }

    /// <summary>Übernommene Bewegung ohne Ort (Fach nicht übernommen), nur mit dem Pfad soweit bekannt.</summary>
    public StockMovement RecordImported(StockMovementKind kind, Guid itemId, decimal quantity, string fromPath, string toPath, DateOnly valueDate, string text)
    {
        _line++;
        var draft = new StockMovementDraft(
            Guid.NewGuid(),
            1,
            kind,
            itemId,
            quantity,
            null,
            fromPath,
            null,
            toPath,
            valueDate,
            null,
            null,
            null,
            null,
            null,
            false,
            StockMovementOrigin.Migration,
            null,
            text,
            false);
        var bookedAt = new DateTimeOffset(valueDate.ToDateTime(new TimeOnly(8, 0)), TimeSpan.Zero).AddMinutes(_line);
        var movement = StockMovement.Record(StockMovementId.New(), draft, bookedAt, legacyId: 900_000 + _line);
        Movements.Add(movement);
        return movement;
    }

    public Task<(IReadOnlyList<StockMovement> Items, int Total)> SearchAsync(StockMovementFilter filter, int skip, int take, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(take, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(take, 5000);
        Searches.Add(filter);
        if (filter.LocationIds is { Count: > 500 })
        {
            throw new ArgumentException("Höchstens 500 Orte je Abfrage.", nameof(filter));
        }

        if (filter.ItemId is null && filter.OrderId is null
            && (filter.ValueFrom is not { } from || filter.ValueTo is not { } to || !ListRange.IsValid(from, to, MaxSettingsRange)))
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.ListRangeInvalid, "Ohne Artikel oder Auftrag braucht das Journal einen Zeitraum.");
        }

        // Wie StockJournalReader.PlaceCondition: Orte ODER Namen der Lagerhäuser im gespeicherten Pfad.
        var names = (filter.WarehouseNames ?? []).Where(name => !string.IsNullOrEmpty(name)).Distinct(StringComparer.Ordinal).ToList();
        if (names.Count > StockMovementFilter.MaxWarehouseNames)
        {
            throw new ArgumentException($"Höchstens {StockMovementFilter.MaxWarehouseNames} Namen von Lagerhäusern je Abfrage.", nameof(filter));
        }

        var hasLocations = filter.LocationIds is { Count: > 0 };
        var matches = Movements
            .Where(movement => filter.ValueFrom is not { } valueFrom || movement.ValueDate >= valueFrom)
            .Where(movement => filter.ValueTo is not { } valueTo || movement.ValueDate <= valueTo)
            .Where(movement => filter.Kind is not { } kind || movement.Kind == kind)
            .Where(movement => filter.ItemId is not { } item || movement.ItemId == item)
            .Where(movement => filter.CustomerId is not { } customer || movement.CustomerId == customer)
            .Where(movement => filter.OrderId is not { } order || movement.OrderId == order)
            .Where(movement => filter.TaskId is not { } task || movement.TaskId == task)
            .Where(movement => (!hasLocations && names.Count == 0)
                || (hasLocations
                    && ((movement.FromLocationId is { } source && filter.LocationIds!.Contains(source))
                        || (movement.ToLocationId is { } target && filter.LocationIds!.Contains(target))))
                || names.Exists(name => StockMovementFilter.IsUnder(movement.FromPath, name) || StockMovementFilter.IsUnder(movement.ToPath, name)))
            .OrderBy(movement => movement.ValueDate)
            .ThenBy(movement => movement.BookedAt)
            .ThenBy(movement => movement.LineNumber)
            .ToList();
        IReadOnlyList<StockMovement> page = matches.Skip(skip).Take(take).ToList();
        return Task.FromResult((page, matches.Count));
    }

    public Task<IReadOnlyList<MovementDelta>> ListAfterAsync(DateOnly valueDate, IReadOnlyCollection<Guid>? itemIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<MovementDelta>>(Movements
            .Where(movement => movement.ValueDate > valueDate && (itemIds is null || itemIds.Contains(movement.ItemId)))
            .Select(movement => new MovementDelta(movement.ItemId, movement.Kind, movement.Quantity, movement.ValueDate, movement.FromLocationId, movement.ToLocationId))
            .ToList());

    public Task<IReadOnlyDictionary<Guid, decimal>> JournalTotalsAsync(IReadOnlyCollection<Guid>? itemIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(Movements
            .Where(movement => movement.Kind is StockMovementKind.Inbound or StockMovementKind.Outbound)
            .Where(movement => itemIds is null || itemIds.Contains(movement.ItemId))
            .GroupBy(movement => movement.ItemId)
            .ToDictionary(group => group.Key, group => group.Sum(movement => movement.Kind == StockMovementKind.Inbound ? movement.Quantity : -movement.Quantity)));
}

/// <summary>Bestände und Vorgänge im Speicher (nur lesen).</summary>
internal sealed class PrintStock : IStockRepository
{
    public List<StockBalance> Balances { get; } = [];

    public List<StockMovement> Bookings { get; } = [];

    public StockBalance Put(StorageLocationId locationId, Guid itemId, decimal quantity)
    {
        var balance = StockBalance.Open(StockBalanceId.New(), locationId, itemId, quantity, DateTimeOffset.UnixEpoch);
        Balances.Add(balance);
        return balance;
    }

    public Task<IReadOnlyList<StockBalance>> ListAtAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default)
    {
        if (locationIds.Count > 500)
        {
            throw new ArgumentOutOfRangeException(nameof(locationIds), "Höchstens 500 Orte je Aufruf.");
        }

        return Task.FromResult<IReadOnlyList<StockBalance>>(Balances.Where(balance => locationIds.Contains(balance.LocationId)).ToList());
    }

    public Task<IReadOnlyList<StockBalance>> ListOfItemAsync(Guid itemId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StockBalance>>(Balances.Where(balance => balance.ItemId == itemId).ToList());

    public Task<IReadOnlyList<StockBalance>> ListOfItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StockBalance>>(Balances.Where(balance => itemIds.Contains(balance.ItemId)).ToList());

    public Task<StockBalance?> FindAsync(StorageLocationId locationId, Guid itemId, CancellationToken ct = default) =>
        Task.FromResult(Balances.FirstOrDefault(balance => balance.LocationId == locationId && balance.ItemId == itemId));

    public Task<bool> BookingExistsAsync(Guid bookingId, CancellationToken ct = default) =>
        Task.FromResult(Bookings.Any(movement => movement.BookingId == bookingId));

    public Task<IReadOnlyList<StockMovement>> ListBookingAsync(Guid bookingId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StockMovement>>(Bookings.Where(movement => movement.BookingId == bookingId).OrderBy(movement => movement.LineNumber).ToList());

    public Task<IReadOnlyList<StockMovement>> ListPendingSyncAsync(int take, CancellationToken ct = default) => throw new NotSupportedException("Der Druck liest keine Nachmeldungen.");

    public void Add(StockBalance balance) => throw new NotSupportedException("Der Druck bucht nicht.");

    public void Remove(StockBalance balance) => throw new NotSupportedException("Der Druck bucht nicht.");

    public void Add(StockMovement movement) => throw new NotSupportedException("Der Druck bucht nicht.");
}

/// <summary>Namen im Speicher.</summary>
internal sealed class PrintNames : IWarehouseNames
{
    public bool IsAvailable { get; set; } = true;

    public List<WarehouseCustomer> Customers { get; } = [];

    public List<WarehouseUserName> Users { get; } = [];

    public List<WarehouseDepartment> Departments { get; } = [];

    public Dictionary<Guid, Guid> UserDepartments { get; } = [];

    public Task<IReadOnlyList<WarehouseCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseCustomer>>(Customers.Where(customer => customerIds.Contains(customer.Id)).ToList());

    public Task<IReadOnlyList<WarehouseAddress>> GetAddressesAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseAddress>>([]);

    public Task<IReadOnlyList<WarehouseDossier>> GetDossiersAsync(IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseDossier>>([]);

    public Task<Guid?> GetUserDepartmentIdAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<Guid?>(UserDepartments.TryGetValue(userId, out var department) ? department : null);

    public Task<IReadOnlyList<WarehouseUserName>> GetUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseUserName>>(Users.Where(user => userIds.Contains(user.Id)).ToList());

    public Task<IReadOnlyList<WarehouseDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseDepartment>>(Departments);
}

/// <summary>Artikelstamm im Speicher; zählt die Grösse der Aufrufe.</summary>
internal sealed class PrintCatalog : IWarehouseItemCatalog
{
    public bool IsAvailable { get; set; } = true;

    public List<WarehouseItem> Items { get; } = [];

    public int MaxIdsPerCall { get; private set; }

    public Task<IReadOnlyList<WarehouseItem>> GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language, CancellationToken cancellationToken)
    {
        MaxIdsPerCall = Math.Max(MaxIdsPerCall, itemIds.Count);
        return Task.FromResult<IReadOnlyList<WarehouseItem>>(IsAvailable ? Items.Where(item => itemIds.Contains(item.Id)).ToList() : []);
    }
}

/// <summary>Auftrag (P-L1) im Speicher: Etappen und Positionen; prüft die Grenze von 200 Positionen.</summary>
internal sealed class PrintOrders : IWarehouseOrderGateway
{
    public bool IsAvailable { get; set; } = true;

    public List<WarehouseTaskRef> Tasks { get; } = [];

    public List<WarehousePosition> Positions { get; } = [];

    public int MaxPositionsPerCall { get; private set; }

    /// <summary>Eine Etappe; Etappen mit derselben Auftragsnummer gehören zum selben Auftrag.</summary>
    public WarehouseTaskRef AddTask(int orderNumber, int taskNumber)
    {
        var orderId = Tasks.FirstOrDefault(known => known.OrderNumber == orderNumber)?.OrderId ?? Guid.NewGuid();
        var task = new WarehouseTaskRef(Guid.NewGuid(), orderId, orderNumber, taskNumber, false, null, PrintingFixture.DepartmentA, false);
        Tasks.Add(task);
        return task;
    }

    public WarehousePosition Position(WarehouseTaskRef task, Guid itemId)
    {
        var position = new WarehousePosition(Guid.NewGuid(), task.OrderId, task.OrderNumber, task.TaskId, task.TaskNumber, false, itemId, 3, false, 1m, 0m, 20, null, false);
        Positions.Add(position);
        return position;
    }

    public Task<Result<PagedResult<WarehouseIssueTask>>> ListIssueTasksAsync(Guid? schedulingDepartmentId, string? search, int page, int pageSize, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<Result<IReadOnlyList<WarehousePosition>>> ListIssuePositionsAsync(Guid taskId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<WarehouseTaskRef?> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken) =>
        Task.FromResult(Tasks.FirstOrDefault(task => task.OrderNumber == orderNumber && task.TaskNumber == taskNumber));

    public Task<Guid?> FindOrderAsync(int orderNumber, CancellationToken cancellationToken) =>
        Task.FromResult(Tasks.Where(task => task.OrderNumber == orderNumber).Select(task => (Guid?)task.OrderId).FirstOrDefault());

    public Task<WarehouseTaskRef?> GetTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Der Druck liest keine Etappe über ihre Id.");

    public Task<Result<IReadOnlyList<WarehousePosition>>> ListReturnPositionsAsync(Guid taskId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<WarehousePosition>> GetPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken)
    {
        if (positionIds.Count > 200)
        {
            throw new ArgumentOutOfRangeException(nameof(positionIds), "Höchstens 200 Positionen je Aufruf.");
        }

        MaxPositionsPerCall = Math.Max(MaxPositionsPerCall, positionIds.Count);
        return Task.FromResult<IReadOnlyList<WarehousePosition>>(Positions.Where(position => positionIds.Contains(position.PositionId)).ToList());
    }

    public Task<Result<IReadOnlyList<WarehouseDeliveryResult>>> RecordDeliveriesAsync(IReadOnlyList<WarehouseDelivery> deliveries, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Der Druck meldet nichts nach.");
}

/// <summary>Bestellte Mengen (P-L5) im Speicher.</summary>
internal sealed class PrintDemand : IWarehouseDemandSource
{
    public bool IsAvailable { get; set; } = true;

    public List<(int GroupType, Guid Department, WarehouseDemandRow Row)> Rows { get; } = [];

    public List<(DateOnly From, DateOnly To, Guid Department, int GroupType)> Calls { get; } = [];

    public Task<Result<IReadOnlyList<WarehouseDemandRow>>> ListDemandAsync(DateOnly from, DateOnly to, Guid departmentId, int groupTypeNumber, CancellationToken cancellationToken)
    {
        Calls.Add((from, to, departmentId, groupTypeNumber));
        if (!IsAvailable)
        {
            return Task.FromResult(Result.Fail<IReadOnlyList<WarehouseDemandRow>>(IntegrationErrors.Unavailable(UnavailableWarehouseDemandSource.PortName)));
        }

        IReadOnlyList<WarehouseDemandRow> rows = Rows
            .Where(entry => entry.GroupType == groupTypeNumber && entry.Department == departmentId && entry.Row.DateFrom >= from && entry.Row.DateFrom <= to)
            .Select(entry => entry.Row)
            .ToList();
        return Task.FromResult(Result.Ok(rows));
    }
}

/// <summary>Drucklayout: ohne Angabe keines; zählt die Bereiche der Abfragen.</summary>
internal sealed class PrintLayouts : IWarehousePrintLayoutSource
{
    public bool IsAvailable => Layout is not null;

    public WarehousePrintLayout? Layout { get; set; }

    public bool Fails { get; set; }

    public List<Guid?> Requests { get; } = [];

    public Task<Result<WarehousePrintLayout?>> GetAsync(Guid? departmentId, CancellationToken cancellationToken)
    {
        Requests.Add(departmentId);
        return Task.FromResult(Fails
            ? Result.Fail<WarehousePrintLayout?>("Layout nicht lesbar")
            : Result.Ok(Layout));
    }
}

/// <summary>Hält das letzte Dokument fest; wirft auf Wunsch wie bei ungültigen Massen.</summary>
internal sealed class CapturingRenderer : IPdfRenderer
{
    public PrintDocument? Last { get; private set; }

    public string? Throws { get; set; }

    public Task<RenderedPdf> RenderAsync(PrintDocument document, CancellationToken cancellationToken = default)
    {
        Last = document;
        if (Throws is { } message)
        {
            throw new PrintDocumentException(message);
        }

        return Task.FromResult(new RenderedPdf([0x25, 0x50, 0x44, 0x46], 2));
    }

    /// <summary>Alle Tabellenzeilen des letzten Dokuments.</summary>
    public IReadOnlyList<PrintTableRow> Rows() => Last?.Blocks.OfType<PrintTable>().SelectMany(table => table.Rows).ToList() ?? [];

    /// <summary>Die Zeilen mit gewöhnlichem Inhalt.</summary>
    public IReadOnlyList<PrintTableRow> NormalRows() => Rows().Where(row => row.Style == PrintRowStyle.Normal).ToList();

    /// <summary>Der Text der Kopfzeile (zweiter Baustein).</summary>
    public string Head() => Last?.Blocks.OfType<PrintRichText>().FirstOrDefault()?.RichText ?? string.Empty;
}

/// <summary>Feste Uhr; Zeitzone UTC (die Tests prüfen keine Sommerzeit).</summary>
internal sealed class PrintClock(DateTimeOffset utcNow) : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; } = utcNow;

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => UtcNow;
}
