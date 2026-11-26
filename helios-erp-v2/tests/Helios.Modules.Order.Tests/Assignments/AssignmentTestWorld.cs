using FluentResults;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Scheduling;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Assignments;

/// <summary>Zuteilungen im Arbeitsspeicher, mit Belegung (die Attrappe des Pakets 4 kennt sie nicht).</summary>
internal sealed class AssignmentRows : MemoryRows<OrderTaskAssignment, OrderTaskAssignmentId>, IOrderTaskAssignmentRepository
{
    public Task<IReadOnlyList<OrderTaskAssignment>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskAssignment>>(Visible().Where(assignment => assignment.TaskId == taskId).ToList());

    public Task<IReadOnlyList<OrderTaskAssignment>> ListByTasksAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskAssignment>>(Visible().Where(assignment => taskIds.Contains(assignment.TaskId)).ToList());

    public Task<IReadOnlyList<OrderTaskAssignment>> ListBusyAsync(DateOnly from, DateOnly to, int? resourceKind, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskAssignment>>(Items
            .Where(assignment => !assignment.IsDeleted && assignment.DateFrom <= to && assignment.DateTo >= from)
            .Where(assignment => resourceKind is null || assignment.ResourceKind == resourceKind)
            .ToList());

    public IReadOnlyList<OrderTaskAssignment> Of(OrderTask task) => Alive.Where(assignment => assignment.TaskId == task.Id).ToList();
}

/// <summary>Etappen des Pakets 4 mit Abfrage nach Datum (Disposition).</summary>
internal sealed class SchedulingTasks(MemoryTasks inner) : IOrderTaskRepository
{
    public MemoryTasks Inner => inner;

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
}

/// <summary>Positionen des Pakets 4 mit Abfrage nach Rechnung.</summary>
internal sealed class InvoicePositions(MemoryPositions inner) : IOrderPositionRepository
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
        Task.FromResult<IReadOnlyList<OrderPosition>>(inner.Alive.Where(position => position.InvoiceId == invoiceId).ToList());

    public Task<int> NextSequenceAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) => inner.NextSequenceAsync(taskId, cancellationToken);
}

/// <summary>Aufträge des Pakets 4 mit Abfrage nach Ids.</summary>
internal sealed class SchedulingOrders(MemoryOrders inner) : IOrderEntryRepository
{
    public Task<OrderEntry?> GetByIdAsync(OrderEntryId id, CancellationToken cancellationToken = default) => inner.GetByIdAsync(id, cancellationToken);

    public Task AddAsync(OrderEntry entity, CancellationToken cancellationToken = default) => inner.AddAsync(entity, cancellationToken);

    public void Update(OrderEntry entity) => inner.Update(entity);

    public void Remove(OrderEntry entity) => inner.Remove(entity);

    public Task<bool> ExistsAsync(OrderEntryId id, CancellationToken cancellationToken = default) => inner.ExistsAsync(id, cancellationToken);

    public Task<IReadOnlyList<OrderEntry>> ListByIdsAsync(IReadOnlyCollection<OrderEntryId> ids, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderEntry>>(inner.Alive.Where(order => ids.Contains(order.Id)).ToList());

    public Task<OrderSearchResult> SearchAsync(OrderSearch criteria, int skip, int take, CancellationToken cancellationToken = default) =>
        inner.SearchAsync(criteria, skip, take, cancellationToken);

    public Task<IReadOnlyList<OrderEntry>> ListByDossierAsync(Guid dossierId, CancellationToken cancellationToken = default) =>
        inner.ListByDossierAsync(dossierId, cancellationToken);

    public Task<IReadOnlyList<OrderEntry>> ListByQuotationAsync(Guid quotationId, CancellationToken cancellationToken = default) =>
        inner.ListByQuotationAsync(quotationId, cancellationToken);

    public Task<bool> ExistsNumberAsync(int number, CancellationToken cancellationToken = default) => inner.ExistsNumberAsync(number, cancellationToken);

    public Task<IReadOnlyList<OrderEntry>> ListSubOrdersAsync(OrderEntryId parentId, CancellationToken cancellationToken = default) =>
        inner.ListSubOrdersAsync(parentId, cancellationToken);

    public Task<OrderEntry?> FindIncludingDeletedAsync(OrderEntryId id, CancellationToken cancellationToken = default) =>
        inner.FindIncludingDeletedAsync(id, cancellationToken);

    public Task<IReadOnlyList<OrderQuotationLink>> ListQuotationLinksAsync(DateTimeOffset deletedSince, CancellationToken cancellationToken = default) =>
        inner.ListQuotationLinksAsync(deletedSince, cancellationToken);

    public Task<IReadOnlyList<Guid>> FindDossierIdsAsync(OrderDossierSearch criteria, int limit, CancellationToken cancellationToken = default) =>
        inner.FindDossierIdsAsync(criteria, limit, cancellationToken);

    public Task<OrderDossierFacts> GetDossierFactsAsync(Guid dossierId, CancellationToken cancellationToken = default) =>
        inner.GetDossierFactsAsync(dossierId, cancellationToken);

    public Task<bool> IsCurrencyUsedAsync(Guid currencyId, CancellationToken cancellationToken = default) => inner.IsCurrencyUsedAsync(currencyId, cancellationToken);
}

/// <summary>
/// Ein Auftrag mit allen Speichern im Arbeitsspeicher (aus <see cref="TaskWorld"/> des Pakets 4) und
/// den Zuteilungen mit Belegung; baut die Handler des Pakets 6 wie der Container.
/// </summary>
internal sealed class AssignmentWorld
{
    public static readonly Guid Employee1 = Guid.Parse("0193a5c0-0000-7000-8000-00000000e001");
    public static readonly Guid Employee2 = Guid.Parse("0193a5c0-0000-7000-8000-00000000e002");
    public static readonly Guid Vehicle1 = Guid.Parse("0193a5c0-0000-7000-8000-00000000f001");
    public static readonly Guid VehicleType = Guid.Parse("0193a5c0-0000-7000-8000-00000000f0f0");
    public static readonly TimeOnly DepotFrom = new(7, 0);
    public static readonly TimeOnly DepotTo = new(17, 0);

    public AssignmentWorld()
    {
        TaskRows = new SchedulingTasks(Base.Tasks);
        OrderRows = new SchedulingOrders(Base.Orders);
    }

    public TaskWorld Base { get; } = new();

    public AssignmentRows Assignments { get; } = new();

    public SchedulingTasks TaskRows { get; }

    public SchedulingOrders OrderRows { get; }

    public IOrderResourceDirectory Resources { get; set; } = new UnavailableOrderResourceDirectory();

    public TaskTestUser User
    {
        get => Base.User;
        set => Base.User = value;
    }

    // ---- Daten ---------------------------------------------------------------------------------

    public OrderEntry AddOrder(Guid? dossierId = null) => Base.AddOrder(dossierId: dossierId);

    /// <summary>Etappe, die sich disponieren lässt: in der Disposition, mit Bereich und Depot-Zeit.</summary>
    public static OrderTaskData ReadyData(DateOnly? date = null) => new()
    {
        Name = "Umzug",
        DateFrom = date ?? TaskWorld.TaskDate,
        ShowInScheduling = true,
        SchedulingDepartmentId = TaskWorld.SchedulingDepartment,
        DepotTimeFrom = DepotFrom,
        DepotTimeTo = DepotTo,
        CustomerTimeFrom = new TimeOnly(8, 0),
        CustomerTimeTo = new TimeOnly(16, 0),
    };

    public OrderTask AddTask(OrderEntry order, int number = 1, OrderTaskData? data = null, OrderTaskState? state = null) =>
        Base.AddTask(order, number, data ?? ReadyData(), state);

    public OrderTaskAssignment Assign(
        OrderTask task,
        int kind,
        Guid resourceId,
        DateOnly? from = null,
        DateOnly? to = null,
        TimeOnly? depotFrom = null,
        TimeOnly? depotTo = null,
        bool isWish = true,
        int scheduleState = 0) =>
        Assignments.Seed(OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), task.Id, new OrderTaskAssignmentData
        {
            ResourceKind = kind,
            ResourceId = resourceId,
            DateFrom = from ?? task.DateFrom,
            DateTo = to ?? task.DateTo ?? task.DateFrom,
            DepotTimeFrom = depotFrom ?? task.DepotTimeFrom,
            DepotTimeTo = depotTo ?? task.DepotTimeTo,
            IsWish = isWish,
            ScheduleState = scheduleState,
        }));

    /// <summary>Etappe mit Bedarf, einem Mitarbeiter und einem Fahrzeug: «Disponieren» gelingt.</summary>
    public OrderTask AddReadyTask(OrderEntry order, int number = 1, DateOnly? date = null)
    {
        var task = AddTask(order, number, ReadyData(date));
        Base.AddRequirement(task);
        Assign(task, OrderResourceKinds.Employee, Employee1);
        Assign(task, OrderResourceKinds.Vehicle, Vehicle1);
        return task;
    }

    public void DossierClosesOn(DateOnly closingDate)
    {
        var dossiers = Substitute.For<IDossierDirectory>();
        dossiers.IsAvailable.Returns(true);
        dossiers.GetAsync(TaskWorld.Dossier, Arg.Any<CancellationToken>()).Returns(new DossierReference(
            TaskWorld.Dossier, 2026_0001, TaskWorld.Customer, TaskWorld.Department, null, new BusinessResponsibles(null, null, null),
            null, null, IsActive: true, IsOpen: true, ClosingDate: closingDate, IsDeleted: false));
        Base.Dossiers = dossiers;
    }

    /// <summary>Modul Mitarbeiter angeschlossen mit genau diesen Ressourcen.</summary>
    public void ResourcesAre(params OrderResourceReference[] known)
    {
        var directory = Substitute.For<IOrderResourceDirectory>();
        directory.IsAvailable.Returns(true);
        directory.FindAsync(Arg.Any<int>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Ok<OrderResourceReference?>(known.FirstOrDefault(entry => entry.ResourceKind == call.ArgAt<int>(0) && entry.ResourceId == call.ArgAt<Guid>(1))));
        Resources = directory;
    }

    public static string? RuleOf(IResultBase result) =>
        result.Errors
            .Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null)
            .FirstOrDefault(rule => rule is not null);

    public static IReadOnlyList<string> RulesOf(IResultBase result) =>
        result.Errors
            .Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null)
            .OfType<string>()
            .ToList();

    // ---- Dienste -------------------------------------------------------------------------------

    public ListTaskAssignmentsHandler ListHandler() => new(Base.Orders, Base.Tasks, Assignments, User);

    public AddTaskAssignmentHandler AddHandler() => new(Base.Orders, Base.Tasks, Assignments, Base.Guard, Resources, User);

    public UpdateTaskAssignmentFunctionHandler FunctionHandler() => new(Base.Orders, Base.Tasks, Assignments, Base.Guard, User);

    public DeleteTaskAssignmentHandler DeleteHandler() => new(Base.Orders, Base.Tasks, Assignments, Base.Guard, User);

    public ListBusyResourcesHandler BusyHandler() => new(Assignments, User);

    public ScheduleTaskHandler ScheduleHandler() =>
        new(Base.Orders, Base.Tasks, Base.Requirements, Assignments, Base.Guard, Base.Sync, User);

    public CreateTaskSeriesHandler SeriesHandler() =>
        new(Base.Orders, TaskRows, Base.Positions, Base.Addresses, Base.Requirements, Assignments, Base.Guard, Base.Dossiers, Base.Recalculator(), Base.Sync, User);

    public ApplySchedulingHandler ApplyHandler() =>
        new(Base.Orders, TaskRows, Base.Positions, Assignments, Base.Dossiers, User);

    public ListSchedulableTasksHandler SchedulableHandler() =>
        new(OrderRows, TaskRows, Base.Requirements, Assignments, User);

    public ListAgencyAssignmentsHandler AgencyListHandler() => new(OrderRows, TaskRows, Base.Addresses, Assignments, User);

    public LinkAssignmentsToAgencyOrderHandler AgencyLinkHandler() => new(Assignments, User);

    public MarkTaskReportedHandler TaskReportedHandler() => new(Base.Orders, Base.Tasks, User);

    public MarkPositionReportedHandler PositionReportedHandler() => new(Base.Positions, User);

    public MarkInvoicedHandler InvoicedHandler() => new(Base.Orders, Base.Positions, User);

    public ResetInvoicedHandler ResetInvoicedHandler() => new(Base.Orders, new InvoicePositions(Base.Positions), User);

    public MarkPositionsAsInvoicedHandler MarkedInvoicedHandler() => new(Base.Positions, User);

    public SetDeliveredQuantityHandler DeliveredHandler() => new(Base.Positions, User);
}
