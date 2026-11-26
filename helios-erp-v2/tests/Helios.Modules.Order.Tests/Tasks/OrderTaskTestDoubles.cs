using FluentResults;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Tasks;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen.</summary>
internal sealed class TaskTestUser(params string[] permissions) : ICurrentUser
{
    private readonly HashSet<string> _permissions = new(permissions, StringComparer.Ordinal);

    public UserId? Id => null;

    public string? UserName => "anna";

    public TenantId? TenantId => null;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    public static TaskTestUser Editor() => new(OrderPermissions.View, OrderPermissions.Edit, OrderPermissions.Delete);

    public static TaskTestUser Reader() => new(OrderPermissions.View);
}

/// <summary>Uhr mit festem Zeitpunkt.</summary>
internal sealed class TaskTestClock : IDateTimeProvider
{
    public static readonly DateTimeOffset Now = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    public DateTimeOffset UtcNow => Now;

    public DateOnly Today => new(2026, 11, 25);

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => Now;
}

/// <summary>Sperrprüfung des Kopfs (Paket 3) mit einstellbarem Ergebnis.</summary>
internal sealed class TaskTestGuard : IOrderAccessGuard
{
    public Result Outcome { get; set; } = Result.Ok();

    public int Calls { get; private set; }

    public Task<Result> EnsureEditableAsync(OrderEntry order, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(Outcome);
    }
}

/// <summary>
/// Zeilen im Arbeitsspeicher. Löschen setzt wie der echte Speicher die Löschmarke; Abfragen liefern
/// gelöschte Zeilen nur, wenn <see cref="ShowDeleted"/> gesetzt ist (Stand vor dem Speichern).
/// </summary>
internal abstract class MemoryRows<T, TId>
    where T : AuditableEntity<TId>
    where TId : notnull
{
    protected List<T> Items { get; } = [];

    public IReadOnlyList<T> All => Items;

    public IReadOnlyList<T> Alive => Items.Where(item => !item.IsDeleted).ToList();

    /// <summary>Abfragen liefern auch Zeilen mit Löschmarke (wie EF vor dem Speichern bei verfolgten Zeilen).</summary>
    public bool ShowDeleted { get; set; }

    public int Adds { get; private set; }

    public T Seed(T item)
    {
        Items.Add(item);
        return item;
    }

    public Task<T?> GetByIdAsync(TId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Visible().FirstOrDefault(item => item.Id.Equals(id)));

    public Task AddAsync(T entity, CancellationToken cancellationToken = default)
    {
        Items.Add(entity);
        Adds++;
        return Task.CompletedTask;
    }

    public void Update(T entity)
    {
    }

    public void Remove(T entity) => entity.MarkDeleted(TaskTestClock.Now, "anna");

    public Task<bool> ExistsAsync(TId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Visible().Any(item => item.Id.Equals(id)));

    protected IEnumerable<T> Visible() => ShowDeleted ? Items : Items.Where(item => !item.IsDeleted);
}

internal sealed class MemoryOrders : MemoryRows<OrderEntry, OrderEntryId>, IOrderEntryRepository
{
    public Task<OrderSearchResult> SearchAsync(OrderSearch criteria, int skip, int take, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<OrderEntry>> ListByDossierAsync(Guid dossierId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<OrderEntry>> ListByQuotationAsync(Guid quotationId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<OrderEntry>> ListByIdsAsync(IReadOnlyCollection<OrderEntryId> ids, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<bool> ExistsNumberAsync(int number, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<OrderEntry>> ListSubOrdersAsync(OrderEntryId parentId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<OrderEntry?> FindIncludingDeletedAsync(OrderEntryId id, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<OrderQuotationLink>> ListQuotationLinksAsync(DateTimeOffset deletedSince, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Guid>> FindDossierIdsAsync(OrderDossierSearch criteria, int limit, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<OrderDossierFacts> GetDossierFactsAsync(Guid dossierId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<bool> IsCurrencyUsedAsync(Guid currencyId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}

internal sealed class MemoryTasks : MemoryRows<OrderTask, OrderTaskId>, IOrderTaskRepository
{
    public Task<IReadOnlyList<OrderTask>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTask>>(Visible()
            .Where(task => task.OrderId == orderId)
            .OrderBy(task => task.DateFrom)
            .ThenBy(task => task.Number)
            .ToList());

    public Task<IReadOnlyList<OrderTask>> ListByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<int> NextNumberAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Where(task => task.OrderId == orderId && !task.IsDeleted).Select(task => task.Number).DefaultIfEmpty(0).Max() + 1);

    public Task<IReadOnlyList<OrderTask>> ListByDateAsync(DateOnly from, DateOnly to, Guid? schedulingDepartmentId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyDictionary<OrderEntryId, int>> CountByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public IReadOnlyList<OrderTask> Of(OrderEntry order) => Alive.Where(task => task.OrderId == order.Id).OrderBy(task => task.Number).ToList();
}

internal sealed class MemoryPositions : MemoryRows<OrderPosition, OrderPositionId>, IOrderPositionRepository
{
    public Task<IReadOnlyList<OrderPosition>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderPosition>>(Visible()
            .Where(position => position.OrderId == orderId)
            .OrderBy(position => position.TaskId.Value)
            .ThenBy(position => position.Sequence)
            .ToList());

    public Task<IReadOnlyList<OrderPosition>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderPosition>>(Visible()
            .Where(position => position.TaskId == taskId)
            .OrderBy(position => position.Sequence)
            .ToList());

    public Task<IReadOnlyList<OrderPosition>> ListByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<int> NextSequenceAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Where(position => position.TaskId == taskId).Select(position => position.Sequence).DefaultIfEmpty(0).Max() + 1);

    public IReadOnlyList<OrderPosition> Of(OrderTask task) => Alive.Where(position => position.TaskId == task.Id).OrderBy(position => position.Sequence).ToList();
}

internal sealed class MemoryAddresses : MemoryRows<OrderTaskAddress, OrderTaskAddressId>, IOrderTaskAddressRepository
{
    public Task<IReadOnlyList<OrderTaskAddress>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskAddress>>(Visible().Where(address => address.TaskId == taskId).OrderBy(address => address.SortOrder).ToList());

    public Task<IReadOnlyList<OrderTaskAddress>> ListByTasksAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskAddress>>(Visible().Where(address => taskIds.Contains(address.TaskId)).ToList());

    public Task<int> NextSortOrderAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Where(address => address.TaskId == taskId && !address.IsDeleted).Select(address => address.SortOrder).DefaultIfEmpty(0).Max() + 1);

    public IReadOnlyList<OrderTaskAddress> Of(OrderTask task) => Alive.Where(address => address.TaskId == task.Id).OrderBy(address => address.SortOrder).ToList();
}

internal sealed class MemoryRequirements : MemoryRows<OrderTaskRequirement, OrderTaskRequirementId>, IOrderTaskRequirementRepository
{
    public Task<IReadOnlyList<OrderTaskRequirement>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskRequirement>>(Visible().Where(requirement => requirement.TaskId == taskId).ToList());

    public Task<IReadOnlyList<OrderTaskRequirement>> ListByTasksAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskRequirement>>(Visible().Where(requirement => taskIds.Contains(requirement.TaskId)).ToList());

    public Task<int> CountByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Count(requirement => requirement.TaskId == taskId && !requirement.IsDeleted));

    public IReadOnlyList<OrderTaskRequirement> Of(OrderTask task) => Alive.Where(requirement => requirement.TaskId == task.Id).ToList();
}

internal sealed class MemoryAssignments : MemoryRows<OrderTaskAssignment, OrderTaskAssignmentId>, IOrderTaskAssignmentRepository
{
    public Task<IReadOnlyList<OrderTaskAssignment>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskAssignment>>(Visible().Where(assignment => assignment.TaskId == taskId).ToList());

    public Task<IReadOnlyList<OrderTaskAssignment>> ListByTasksAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<OrderTaskAssignment>> ListBusyAsync(DateOnly from, DateOnly to, int? resourceKind, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public IReadOnlyList<OrderTaskAssignment> Of(OrderTask task) => Alive.Where(assignment => assignment.TaskId == task.Id).ToList();
}

internal sealed class MemoryTotals : MemoryRows<OrderTotals, OrderEntryId>, IOrderTotalsRepository
{
    public Task<IReadOnlyList<OrderTotals>> ListByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public OrderTotals? Of(OrderEntry order) => Alive.FirstOrDefault(totals => totals.Id == order.Id);
}

/// <summary>
/// Ein Auftrag mit allen Speichern im Arbeitsspeicher und den Ports als Ersatz-Umsetzungen oder
/// Attrappen; baut die Handler des Pakets wie der Container.
/// </summary>
internal sealed class TaskWorld
{
    public static readonly Guid Department = Guid.Parse("0193a5c0-0000-7000-8000-0000000000d1");
    public static readonly Guid SchedulingDepartment = Guid.Parse("0193a5c0-0000-7000-8000-0000000000d2");
    public static readonly Guid Customer = Guid.Parse("0193a5c0-0000-7000-8000-0000000000c1");
    public static readonly Guid Currency = Guid.Parse("0193a5c0-0000-7000-8000-0000000000e1");
    public static readonly Guid Dossier = Guid.Parse("0193a5c0-0000-7000-8000-0000000000a1");
    public static readonly Guid Function = Guid.Parse("0193a5c0-0000-7000-8000-0000000000f1");
    public static readonly DateOnly OrderDate = new(2026, 11, 25);
    public static readonly DateOnly TaskDate = new(2026, 12, 1);

    public TaskTestUser User { get; set; } = TaskTestUser.Editor();

    public TaskTestClock Clock { get; } = new();

    public TaskTestGuard Guard { get; } = new();

    public MemoryOrders Orders { get; } = new();

    public MemoryTasks Tasks { get; } = new();

    public MemoryPositions Positions { get; } = new();

    public MemoryAddresses Addresses { get; } = new();

    public MemoryRequirements Requirements { get; } = new();

    public MemoryAssignments Assignments { get; } = new();

    public MemoryTotals Totals { get; } = new();

    public IItemCatalog Catalog { get; set; } = new UnavailableItemCatalog();

    public IOrderPriceSource Prices { get; set; } = new CatalogOrderPriceSource(new UnavailableItemCatalog());

    public ICurrencyRates Rates { get; set; } = new UnavailableCurrencyRates();

    public IOrderVatRates VatRates { get; set; } = new UnavailableOrderVatRates();

    public IDossierDirectory Dossiers { get; set; } = new UnavailableDossierDirectory();

    public IDepartmentDirectory Departments { get; set; } = new UnavailableDepartmentDirectory();

    public ICustomerDirectory Customers { get; set; } = new UnavailableCustomerDirectory();

    public IReferenceOrderSync Sync { get; } = Substitute.For<IReferenceOrderSync>();

    public PricingOptions Options { get; set; } = new();

    public OrderTaskTimeDefaults TimeDefaults { get; set; } = OrderTaskTimeDefaults.Original;

    // ---- Daten ---------------------------------------------------------------------------------

    public OrderEntry AddOrder(OrderHeaderData? data = null, decimal exchangeRate = 1m, Guid? dossierId = null)
    {
        var header = data ?? new OrderHeaderData { OrderDate = OrderDate, Title = "Umzug Muster", CustomerId = Customer };
        var order = OrderEntry.Create(
            OrderEntryId.New(),
            300_001,
            new OrderOrigin { DepartmentId = Department, DossierId = dossierId, ExchangeRate = exchangeRate, Language = "fr" },
            header);
        return Orders.Seed(order);
    }

    public OrderTask AddTask(OrderEntry order, int number = 1, OrderTaskData? data = null, OrderTaskState? state = null) =>
        Tasks.Seed(OrderTask.Create(OrderTaskId.New(), order.Id, number, data ?? new OrderTaskData { Name = "Umzug", DateFrom = TaskDate }, state));

    public OrderPosition AddPosition(OrderEntry order, OrderTask task, OrderPositionItem item, OrderPositionData data, int? sequence = null)
    {
        var next = sequence ?? Positions.All.Where(position => position.TaskId == task.Id).Select(position => position.Sequence).DefaultIfEmpty(0).Max() + 1;
        return Positions.Seed(OrderPosition.Create(OrderPositionId.New(), order.Id, task.Id, next, item, data));
    }

    public OrderTaskRequirement AddRequirement(OrderTask task) =>
        Requirements.Seed(OrderTaskRequirement.Create(OrderTaskRequirementId.New(), task.Id, new OrderTaskRequirementData { FunctionId = Function, Quantity = 2m }));

    public static OrderPositionItem Item(int groupType, bool isDiscountAllowed = true, bool isFlatPrice = false, bool isWarehouseRent = false, Guid? vatCodeId = null, string number = "A-1") =>
        new(Guid.NewGuid(), number, "Artikel " + number, 3, groupType, isWarehouseRent, isDiscountAllowed, isFlatPrice, vatCodeId);

    // ---- Dienste -------------------------------------------------------------------------------

    public OrderRecalculator Recalculator() => new(Orders, Tasks, Positions, Totals, Rates, Options, Clock);

    public AddOrderTaskHandler AddTaskHandler() => new(Orders, Tasks, Guard, Dossiers, Departments, Sync, Clock, User);

    public UpdateOrderTaskHandler UpdateTaskHandler() =>
        new(Orders, Tasks, Requirements, Assignments, Guard, Dossiers, Departments, Recalculator(), Sync, User);

    public DeleteOrderTaskHandler DeleteTaskHandler() =>
        new(Orders, Tasks, Positions, Addresses, Requirements, Assignments, Guard, Recalculator(), Sync, User);

    public CopyOrderTaskHandler CopyTaskHandler() =>
        new(Orders, Tasks, Positions, Addresses, Requirements, Assignments, Guard, Dossiers, Recalculator(), Sync, User);

    public AddOrderPositionsHandler AddPositionsHandler() =>
        new(Orders, Tasks, Positions, Guard, Catalog, Prices, Customers, Recalculator(), Sync, User);

    public UpdateOrderPositionHandler UpdatePositionHandler() => new(Orders, Tasks, Positions, Guard, Recalculator(), Sync, User);

    public DeleteOrderPositionHandler DeletePositionHandler() => new(Orders, Tasks, Positions, Guard, Recalculator(), Sync, User);

    public ApplyGroupDiscountHandler GroupDiscountHandler() => new(Orders, Tasks, Positions, Guard, Recalculator(), Sync, User);

    public GetOrderTotalsHandler TotalsHandler() => new(Orders, Tasks, Positions, Totals, Rates, VatRates, Catalog, Options, User);
}
