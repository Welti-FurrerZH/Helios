using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Integration.Board;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Assignments;
using Helios.Modules.Order.Tests.Tasks;

namespace Helios.Modules.Order.Tests.Integration.Board;

/// <summary>
/// Etappen im Arbeitsspeicher mit den Abfragen für die Tafel der Disposition (Entwurf Disposition
/// 6.2): nach Ids, ohne Zeit, und <see cref="Touch"/> mit Zählung (G-6).
/// </summary>
internal sealed class BoardTasks(MemoryTasks inner) : IOrderTaskRepository
{
    /// <summary>Die Etappen, deren Versionsmarke gewechselt wurde, in der Reihenfolge der Aufrufe.</summary>
    public List<OrderTaskId> Touched { get; } = [];

    /// <summary>Grösste verlangte Zeilenzahl der Liste ohne Zeit.</summary>
    public int? LastUntimedTake { get; private set; }

    public Task<OrderTask?> GetByIdAsync(OrderTaskId id, CancellationToken cancellationToken = default) => inner.GetByIdAsync(id, cancellationToken);

    public Task AddAsync(OrderTask entity, CancellationToken cancellationToken = default) => inner.AddAsync(entity, cancellationToken);

    public void Update(OrderTask entity) => inner.Update(entity);

    public void Remove(OrderTask entity) => inner.Remove(entity);

    public Task<bool> ExistsAsync(OrderTaskId id, CancellationToken cancellationToken = default) => inner.ExistsAsync(id, cancellationToken);

    public Task<IReadOnlyList<OrderTask>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        inner.ListByOrderAsync(orderId, cancellationToken);

    public Task<IReadOnlyList<OrderTask>> ListByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default) =>
        inner.ListByOrdersAsync(orderIds, cancellationToken);

    public Task<int> NextNumberAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) => inner.NextNumberAsync(orderId, cancellationToken);

    public Task<IReadOnlyList<OrderTask>> ListByDateAsync(DateOnly from, DateOnly to, Guid? schedulingDepartmentId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTask>>(inner.Alive
            .Where(task => task.DateFrom <= to && (task.DateTo ?? task.DateFrom) >= from)
            .Where(task => schedulingDepartmentId is null || task.SchedulingDepartmentId == schedulingDepartmentId)
            .OrderBy(task => task.DateFrom)
            .ThenBy(task => task.Number)
            .ToList());

    public Task<IReadOnlyDictionary<OrderEntryId, int>> CountByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default) =>
        inner.CountByOrdersAsync(orderIds, cancellationToken);

    public Task<IReadOnlyList<OrderTask>> ListByIdsAsync(IReadOnlyCollection<OrderTaskId> ids, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTask>>(inner.Alive.Where(task => ids.Contains(task.Id)).ToList());

    /// <summary>Dieselben Bedingungen wie <c>OrderTaskRepository.UntimedQuery</c>.</summary>
    public Task<IReadOnlyList<OrderTask>> ListUntimedAsync(DateOnly upTo, Guid? schedulingDepartmentId, int take, CancellationToken cancellationToken = default)
    {
        LastUntimedTake = take;
        return Task.FromResult<IReadOnlyList<OrderTask>>(inner.Alive
            .Where(task => task.ShowInScheduling
                && task.DateFrom <= upTo
                && task.Status < OrderStatusRules.Dispatched
                && task.DepotTimeFrom is null
                && task.CustomerTimeFrom is null)
            .Where(task => schedulingDepartmentId is null || task.SchedulingDepartmentId == schedulingDepartmentId)
            .OrderBy(task => task.DateFrom)
            .ThenBy(task => task.OrderId.Value)
            .ThenBy(task => task.Number)
            .Take(take)
            .ToList());
    }

    public void Touch(OrderTask entity) => Touched.Add(entity.Id);
}

/// <summary>Positionen im Arbeitsspeicher mit der gebündelten Abfrage nach Etappen und Art der Artikelgruppe.</summary>
internal sealed class BoardPositions(MemoryPositions inner) : IOrderPositionRepository
{
    public Task<OrderPosition?> GetByIdAsync(OrderPositionId id, CancellationToken cancellationToken = default) => inner.GetByIdAsync(id, cancellationToken);

    public Task AddAsync(OrderPosition entity, CancellationToken cancellationToken = default) => inner.AddAsync(entity, cancellationToken);

    public void Update(OrderPosition entity) => inner.Update(entity);

    public void Remove(OrderPosition entity) => inner.Remove(entity);

    public Task<bool> ExistsAsync(OrderPositionId id, CancellationToken cancellationToken = default) => inner.ExistsAsync(id, cancellationToken);

    public Task<IReadOnlyList<OrderPosition>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        inner.ListByOrderAsync(orderId, cancellationToken);

    public Task<IReadOnlyList<OrderPosition>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        inner.ListByTaskAsync(taskId, cancellationToken);

    public Task<IReadOnlyList<OrderPosition>> ListByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default) =>
        inner.ListByInvoiceAsync(invoiceId, cancellationToken);

    public Task<int> NextSequenceAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) => inner.NextSequenceAsync(taskId, cancellationToken);

    public Task<IReadOnlyList<OrderPosition>> ListByTasksAsync(IReadOnlyCollection<OrderTaskId> taskIds, int groupTypeNumber, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderPosition>>(inner.Alive
            .Where(position => taskIds.Contains(position.TaskId) && position.GroupTypeNumber == groupTypeNumber)
            .OrderBy(position => position.Sequence)
            .ToList());
}

/// <summary>
/// Ein Auftrag im Arbeitsspeicher (aus <see cref="AssignmentWorld"/>) mit den Speichern für die Tafel;
/// baut die Handler der Angebote an die Disposition wie der Container.
/// </summary>
internal sealed class BoardWorld
{
    public BoardWorld()
    {
        Tasks = new BoardTasks(Inner.Base.Tasks);
        Positions = new BoardPositions(Inner.Base.Positions);
    }

    public AssignmentWorld Inner { get; } = new();

    public BoardTasks Tasks { get; }

    public BoardPositions Positions { get; }

    public TaskTestUser User
    {
        get => Inner.User;
        set => Inner.User = value;
    }

    /// <summary>Etappe ohne Zeit im Dispositionsbereich der Testwelt.</summary>
    public static OrderTaskData UntimedData(DateOnly date, Guid? department = null) => new()
    {
        Name = "Ohne Zeit",
        DateFrom = date,
        ShowInScheduling = true,
        SchedulingDepartmentId = department ?? TaskWorld.SchedulingDepartment,
    };

    public OrderEntry AddOrder(int number, OrderHeaderData? header = null, OrderEntryId? sourceOrderId = null, Guid? dossierId = null) =>
        Inner.Base.Orders.Seed(OrderEntry.Create(
            OrderEntryId.New(),
            number,
            new OrderOrigin { DepartmentId = TaskWorld.Department, DossierId = dossierId, SourceOrderId = sourceOrderId },
            header ?? new OrderHeaderData { OrderDate = TaskWorld.OrderDate, Title = "Umzug Muster", CustomerId = TaskWorld.Customer }));

    public OrderTaskAddress AddAddress(OrderTask task, int sortOrder, int kind, string city) =>
        Inner.Base.Addresses.Seed(OrderTaskAddress.Create(
            OrderTaskAddressId.New(),
            task.Id,
            sortOrder,
            new OrderTaskAddressData { Kind = kind, Company = "Muster AG", Name = "Muster", FirstName = "Anna", Street = "Hauptstrasse 1", Zip = "8000", City = city, Floor = "3. OG" }));

    public ListUntimedSchedulableTasksHandler UntimedHandler() =>
        new(Inner.OrderRows, Tasks, Inner.Base.Requirements, Inner.Assignments, User);

    public GetSchedulingTaskDetailsHandler DetailsHandler() =>
        new(Inner.OrderRows, Tasks, Inner.Base.Addresses, Positions, User);

    public ListSchedulableTasksByIdsHandler ByIdsHandler() =>
        new(Inner.OrderRows, Tasks, Inner.Base.Requirements, Inner.Assignments, User);

    public ListSchedulableTasksHandler SchedulableHandler() =>
        new(Inner.OrderRows, Tasks, Inner.Base.Requirements, Inner.Assignments, User);

    public ApplySchedulingHandler ApplyHandler() =>
        new(Inner.Base.Orders, Tasks, Inner.Base.Positions, Inner.Assignments, Inner.Base.Dossiers, User, Inner.Base.Sync);

    public AddTaskAssignmentHandler AddHandler() =>
        new(Inner.Base.Orders, Tasks, Inner.Assignments, Inner.Base.Guard, Inner.Resources, User);

    public UpdateTaskAssignmentFunctionHandler FunctionHandler() =>
        new(Inner.Base.Orders, Tasks, Inner.Assignments, Inner.Base.Guard, User);

    public DeleteTaskAssignmentHandler DeleteHandler() =>
        new(Inner.Base.Orders, Tasks, Inner.Assignments, Inner.Base.Guard, User);

    public ListAgencyAssignmentsHandler AgencyListHandler() =>
        new(Inner.OrderRows, Tasks, Inner.Base.Addresses, Inner.Assignments, User);
}
