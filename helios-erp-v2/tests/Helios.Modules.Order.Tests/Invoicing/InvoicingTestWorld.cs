using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Integration.Invoicing;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Feedback.Domain;
using Helios.Modules.Order.Tests.Tasks;

namespace Helios.Modules.Order.Tests.Invoicing;

/// <summary>
/// Datenzugriff der Angebote an die Rechnung im Arbeitsspeicher. Die Regeln (R-11, «auf dieser
/// Rechnung») stammen aus <see cref="InvoicingRules"/>; die echte Umsetzung wendet dieselben Grenzen
/// in der Datenbank an (<c>OrderInvoicingStoreSqlTests</c>).
/// </summary>
internal sealed class MemoryInvoicingStore(TaskWorld world, List<OrderTaskReport> reports) : IOrderInvoicingStore
{
    /// <summary>Anzahl der Aufrufe, die Positionen oder Aufträge laden (ein Aufruf je Befehl und Tabelle).</summary>
    public int Loads { get; private set; }

    private IEnumerable<OrderEntry> Orders => world.Orders.Alive;

    private IEnumerable<OrderTask> Tasks => world.Tasks.Alive;

    private IEnumerable<OrderPosition> Positions => world.Positions.Alive;

    public Task<IReadOnlyList<BillableTaskRow>> ListBillableTaskRowsAsync(
        Guid dossierId,
        Guid? orderId,
        Guid? forInvoiceId,
        BillingThresholds thresholds,
        CancellationToken cancellationToken = default)
    {
        var orders = Orders
            .Where(order => order.DossierId == dossierId)
            .Where(order => orderId is null || order.Id.Value == orderId || order.ParentOrderId?.Value == orderId)
            .ToDictionary(order => order.Id);
        var tasks = Tasks.ToDictionary(task => task.Id);
        IReadOnlyList<BillableTaskRow> rows = Positions
            .Where(position => orders.ContainsKey(position.OrderId) && tasks.ContainsKey(position.TaskId))
            .Where(position => InvoicingRules.IsBillable(position, thresholds) || InvoicingRules.IsOnInvoice(position, forInvoiceId))
            .Select(position => new BillableTaskRow(
                position.TaskId.Value,
                position.OrderId.Value,
                orders[position.OrderId].Number,
                tasks[position.TaskId].Number,
                tasks[position.TaskId].DateFrom,
                position.GroupTypeNumber,
                position.IsWarehouseRent,
                InvoicingRules.IsOnInvoice(position, forInvoiceId)))
            .Distinct()
            .ToList();
        return Task.FromResult(rows);
    }

    public Task<IReadOnlyList<BillablePositionRow>> ListBillablePositionsAsync(
        IReadOnlyCollection<Guid> taskIds,
        Guid? forInvoiceId,
        BillingThresholds thresholds,
        CancellationToken cancellationToken = default)
    {
        var orders = Orders.ToDictionary(order => order.Id);
        var tasks = Tasks.ToDictionary(task => task.Id);
        IReadOnlyList<BillablePositionRow> rows = Positions
            .Where(position => taskIds.Contains(position.TaskId.Value) && orders.ContainsKey(position.OrderId) && tasks.ContainsKey(position.TaskId))
            .Where(position => InvoicingRules.IsBillable(position, thresholds) || InvoicingRules.IsOnInvoice(position, forInvoiceId))
            .Select(position => new BillablePositionRow(position, orders[position.OrderId].Number, tasks[position.TaskId].Number, tasks[position.TaskId].DateFrom))
            .ToList();
        return Task.FromResult(rows);
    }

    public Task<IReadOnlyList<OrderEntry>> ListOrdersIncludingDeletedAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderEntry>>(world.Orders.All.Where(order => orderIds.Contains(order.Id.Value)).ToList());

    public Task<IReadOnlyList<Guid>> ListDraftInvoiceIdsAsync(DateTimeOffset? modifiedBefore = null, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Guid>>(Positions
            .Where(position => position.Status == OrderStatusRules.InvoiceCaptured && position.InvoiceId is not null)
            .Where(position => modifiedBefore is null || position.ModifiedAt is null || position.ModifiedAt < modifiedBefore)
            .Select(position => position.InvoiceId!.Value)
            .Distinct()
            .ToList());

    public Task<IReadOnlyDictionary<Guid, Guid?>> ListTaskDossiersAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default)
    {
        var orders = Orders.ToDictionary(order => order.Id);
        IReadOnlyDictionary<Guid, Guid?> result = Tasks
            .Where(task => taskIds.Contains(task.Id.Value) && orders.ContainsKey(task.OrderId))
            .ToDictionary(task => task.Id.Value, task => orders[task.OrderId].DossierId);
        return Task.FromResult(result);
    }

    public Task<IReadOnlyDictionary<Guid, Guid?>> ListPositionDossiersAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken = default)
    {
        var orders = Orders.ToDictionary(order => order.Id);
        IReadOnlyDictionary<Guid, Guid?> result = Positions
            .Where(position => positionIds.Contains(position.Id.Value) && orders.ContainsKey(position.OrderId))
            .ToDictionary(position => position.Id.Value, position => orders[position.OrderId].DossierId);
        return Task.FromResult(result);
    }

    public Task<IReadOnlyDictionary<OrderEntryId, int>> MaxInvoiceStatusByOrderAsync(
        IReadOnlyCollection<OrderEntryId> orderIds,
        Guid? exceptInvoiceId,
        IReadOnlyCollection<OrderPositionId> exceptPositionIds,
        CancellationToken cancellationToken = default)
    {
        // Wie die Datenbank: der gespeicherte Stand. Die geladenen Positionen nimmt der Aufrufer aus.
        IReadOnlyDictionary<OrderEntryId, int> result = Positions
            .Where(position => orderIds.Contains(position.OrderId))
            .Where(position => OrderStatusRules.CanResetToReported(position.Status))
            .Where(position => exceptInvoiceId is null || position.InvoiceId != exceptInvoiceId)
            .Where(position => !exceptPositionIds.Contains(position.Id))
            .GroupBy(position => position.OrderId)
            .ToDictionary(group => group.Key, group => group.Max(position => position.Status));
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<ReportedHoursRow>> ListReportedHoursAsync(
        IReadOnlyCollection<Guid> taskIds,
        Guid? forInvoiceId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ReportedHoursRow>>(reports
            .Where(report => !report.IsDeleted)
            .SelectMany(report => report.Resources)
            .Where(row => !row.IsDeleted && taskIds.Contains(row.TaskId.Value))
            .Where(row => row.InvoiceId is null || (forInvoiceId is not null && row.InvoiceId == forInvoiceId))
            .GroupBy(row => (row.TaskId, row.FunctionId, row.ResourceKind))
            .Select(group => new ReportedHoursRow(
                group.Key.TaskId.Value,
                group.Key.FunctionId,
                group.Key.ResourceKind,
                group.Count(),
                group.Sum(row => row.HoursWorked),
                group.Sum(row => row.Kilometres)))
            .ToList());

    public Task<IReadOnlyList<OrderPosition>> LoadPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken = default)
    {
        Loads++;
        return Task.FromResult<IReadOnlyList<OrderPosition>>(Positions.Where(position => positionIds.Contains(position.Id.Value)).ToList());
    }

    public Task<IReadOnlyList<OrderPosition>> LoadPositionsByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default)
    {
        Loads++;
        return Task.FromResult<IReadOnlyList<OrderPosition>>(Positions.Where(position => position.InvoiceId == invoiceId).ToList());
    }

    public Task<IReadOnlyList<InvoicePositionLinkDto>> ListPositionLinksByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<InvoicePositionLinkDto>>(Positions
            .Where(position => position.InvoiceId == invoiceId)
            .Select(position => new InvoicePositionLinkDto(position.Id.Value, position.TaskId.Value, position.Status))
            .ToList());

    public Task<IReadOnlyList<ReportedFunctionRef>> ListInvoicedFunctionsAsync(Guid invoiceId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ReportedFunctionRef>>(reports
            .Where(report => !report.IsDeleted)
            .SelectMany(report => report.Resources)
            .Where(row => !row.IsDeleted && row.InvoiceId == invoiceId)
            .Select(row => new ReportedFunctionRef(row.TaskId.Value, row.FunctionId))
            .Distinct()
            .ToList());

    /// <summary>Ist-Zeilen, deren letzte Änderung der Test vorgibt (im Arbeitsspeicher setzt sie kein Interceptor).</summary>
    public Dictionary<Guid, DateTimeOffset> RowModifiedAt { get; } = [];

    public Task<IReadOnlyList<ReportedFunctionRef>> ListInvoicedFunctionsAsync(Guid invoiceId, DateTimeOffset modifiedBefore, CancellationToken cancellationToken = default)
    {
        var rows = reports
            .Where(report => !report.IsDeleted)
            .SelectMany(report => report.Resources)
            .Where(row => !row.IsDeleted && row.InvoiceId == invoiceId)
            .ToList();
        var fresh = rows
            .Where(row => RowModifiedAt.TryGetValue(row.Id.Value, out var modifiedAt) && modifiedAt >= modifiedBefore)
            .Select(row => new ReportedFunctionRef(row.TaskId.Value, row.FunctionId))
            .ToHashSet();
        return Task.FromResult<IReadOnlyList<ReportedFunctionRef>>(rows
            .Select(row => new ReportedFunctionRef(row.TaskId.Value, row.FunctionId))
            .Where(entry => !fresh.Contains(entry))
            .Distinct()
            .ToList());
    }

    public Task<IReadOnlyList<ReportedFunctionRef>> ListTakenFunctionsAsync(
        IReadOnlyCollection<Guid> taskIds,
        Guid? exceptInvoiceId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ReportedFunctionRef>>(reports
            .Where(report => !report.IsDeleted)
            .SelectMany(report => report.Resources)
            .Where(row => !row.IsDeleted && taskIds.Contains(row.TaskId.Value) && row.InvoiceId is { } invoiceId && invoiceId != exceptInvoiceId)
            .Select(row => new ReportedFunctionRef(row.TaskId.Value, row.FunctionId))
            .Distinct()
            .ToList());

    public Task<IReadOnlyList<OrderPosition>> LoadOpenPositionsByTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default)
    {
        Loads++;
        return Task.FromResult<IReadOnlyList<OrderPosition>>(Positions
            .Where(position => taskIds.Contains(position.TaskId.Value) && position.Status <= InvoicingRules.LastBillableStatus)
            .ToList());
    }

    public Task<IReadOnlyList<OrderEntry>> LoadOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default)
    {
        Loads++;
        return Task.FromResult<IReadOnlyList<OrderEntry>>(Orders.Where(order => orderIds.Contains(order.Id)).ToList());
    }

    public Task<IReadOnlyList<OrderTaskReport>> LoadReportsByTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskReport>>(reports.Where(report => !report.IsDeleted && taskIds.Contains(report.TaskId.Value)).ToList());

    public Task<IReadOnlyList<OrderTaskReport>> LoadReportsByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskReport>>(reports
            .Where(report => !report.IsDeleted && report.Resources.Any(row => !row.IsDeleted && row.InvoiceId == invoiceId))
            .ToList());
}

/// <summary>
/// Aufträge, Etappen, Positionen und Rückmeldungen im Arbeitsspeicher (aus <see cref="TaskWorld"/>)
/// und die Handler der Angebote an die Rechnung, gebaut wie im Container.
/// </summary>
internal sealed class InvoicingWorld
{
    public static readonly Guid Invoice = Guid.Parse("0193a5c0-0000-7000-8000-0000000007a1");
    public static readonly Guid OtherInvoice = Guid.Parse("0193a5c0-0000-7000-8000-0000000007a2");
    public static readonly Guid Dossier = TaskWorld.Dossier;
    public static readonly Guid Packer = Guid.Parse("0193a5c0-0000-7000-8000-0000000007f1");
    public static readonly Guid Driver = Guid.Parse("0193a5c0-0000-7000-8000-0000000007f2");

    /// <summary>Grenzen der Zeit ohne Lager (Entwurf Rechnung 8.6): alles ab 15.</summary>
    public static readonly BillingThresholds FromCaptured = new(15, 15);

    private readonly List<OrderTaskReport> _reports = [];
    private int _nextOrderNumber = 300_001;

    public InvoicingWorld() => Store = new MemoryInvoicingStore(Base, _reports);

    public TaskWorld Base { get; } = new();

    public MemoryInvoicingStore Store { get; }

    public TaskTestUser User
    {
        get => Base.User;
        set => Base.User = value;
    }

    // ---- Daten ---------------------------------------------------------------------------------

    public OrderEntry AddOrder(Guid? dossierId = null, OrderEntry? parent = null)
    {
        var order = OrderEntry.Create(
            OrderEntryId.New(),
            _nextOrderNumber++,
            new OrderOrigin { DepartmentId = TaskWorld.Department, DossierId = dossierId ?? Dossier, ParentOrderId = parent?.Id },
            new OrderHeaderData { OrderDate = TaskWorld.OrderDate, Title = "Umzug Muster", CustomerId = TaskWorld.Customer });
        return Base.Orders.Seed(order);
    }

    public OrderTask AddTask(OrderEntry order, int number = 1) => Base.AddTask(order, number);

    /// <summary>Position mit Art der Artikelgruppe, Status und – wenn genannt – Rechnungsbezug.</summary>
    public OrderPosition AddPosition(
        OrderEntry order,
        OrderTask task,
        int groupType = 2,
        int status = OrderStatusRules.Captured,
        Guid? invoiceId = null,
        bool isWarehouseRent = false)
    {
        var position = Base.AddPosition(order, task, TaskWorld.Item(groupType, isWarehouseRent: isWarehouseRent), new OrderPositionData { Quantity = 2m, Factor = 4m, UnitPrice = 95m });
        position.SetInvoice(invoiceId, status);
        return position;
    }

    /// <summary>Rückmeldung der Etappe mit Ist-Zeilen (Art, Ressource, Funktion, Stunden).</summary>
    public OrderTaskReport AddReport(OrderTask task, params (int Kind, Guid Resource, Guid? Function, decimal Hours)[] rows)
    {
        var report = FeedbackTestData.Report(task);
        report.ApplyResources(
            rows.Select(row => FeedbackTestData.Row(row.Kind, row.Resource, row.Hours, date: task.DateFrom) with { FunctionId = row.Function }).ToList(),
            FeedbackOrigins.Screen);
        _reports.Add(report);
        return report;
    }

    // ---- Dienste -------------------------------------------------------------------------------

    public ListBillableTasksHandler TasksHandler() => new(Store, User);

    public ListBillablePositionsHandler PositionsHandler() => new(Store, User);

    public GetOrderInvoicingHeadersHandler HeadersHandler() => new(Store, User);

    public SyncInvoicePositionsHandler SyncHandler() => new(Store, User);

    public ReleaseInvoicePositionsHandler ReleaseHandler() => new(Store, User);

    public MarkTasksAsInvoicedHandler CloseTasksHandler() => new(Store, User);

    public ListDraftInvoiceReferencesHandler DraftsHandler() => new(Store, User);

    public MarkInvoicedHandler MarkInvoicedHandler() => new(Base.Orders, Base.Positions, User);

    public MarkPositionsAsInvoicedHandler MarkPositionsHandler() => new(Base.Positions, User);

    public ListReportedHoursHandler HoursHandler() => new(Store, User);

    public MarkReportedHoursInvoicedHandler MarkHoursHandler() => new(Store, User);

    public ResetReportedHoursInvoicedHandler ResetHoursHandler() => new(Store, User);

    public ListInvoicedReportedFunctionsHandler InvoicedFunctionsHandler() => new(Store, User);

    public ListInvoicePositionsHandler InvoicePositionsHandler() => new(Store, User);

    public CheckInvoicingScopeHandler ScopeHandler() => new(Store, User);
}

/// <summary>Benutzer ohne Anmeldung.</summary>
internal sealed class AnonymousInvoicingUser : Helios.Shared.Domain.Abstractions.ICurrentUser
{
    public Helios.Shared.Domain.Primitives.UserId? Id => null;

    public string? UserName => null;

    public Helios.Shared.Domain.Primitives.TenantId? TenantId => null;

    public bool IsAuthenticated => false;

    public IReadOnlyCollection<string> Permissions => [];

    public bool HasPermission(string permission) => false;
}
