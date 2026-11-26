using System.Reflection;
using FluentResults;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Feedback.Common;
using Helios.Modules.Order.Application.Feedback.Tasks;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Assignments;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Feedback.Tasks;

/// <summary>Rückmeldungen im Arbeitsspeicher.</summary>
internal sealed class MemoryTaskReports : MemoryRows<OrderTaskReport, OrderTaskReportId>, IOrderTaskReportRepository
{
    public int Updates { get; private set; }

    public Task<OrderTaskReport?> FindByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Visible().FirstOrDefault(report => report.TaskId == taskId));

    public Task<IReadOnlyList<OrderTaskReport>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskReport>>(Visible().Where(report => report.OrderId == orderId).ToList());

    public new void Update(OrderTaskReport entity) => Updates++;

    public OrderTaskReport? Of(OrderTask task) => Alive.FirstOrDefault(report => report.TaskId == task.Id);
}

/// <summary>Etappen des Pakets 4 mit Abfrage über mehrere Aufträge; hält fest, welche Versionsmarken wechseln sollen.</summary>
internal sealed class FeedbackTaskRows(MemoryTasks inner) : IOrderTaskRepository
{
    /// <summary>Etappen, deren Versionsmarke über <see cref="IOrderTaskRepository.Touch"/> gewechselt wurde.</summary>
    public List<OrderTaskId> Touched { get; } = [];

    public Task<OrderTask?> GetByIdAsync(OrderTaskId id, CancellationToken cancellationToken = default) => inner.GetByIdAsync(id, cancellationToken);

    public Task AddAsync(OrderTask entity, CancellationToken cancellationToken = default) => inner.AddAsync(entity, cancellationToken);

    public void Update(OrderTask entity) => inner.Update(entity);

    public void Remove(OrderTask entity) => inner.Remove(entity);

    public Task<bool> ExistsAsync(OrderTaskId id, CancellationToken cancellationToken = default) => inner.ExistsAsync(id, cancellationToken);

    public Task<IReadOnlyList<OrderTask>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        inner.ListByOrderAsync(orderId, cancellationToken);

    public Task<IReadOnlyList<OrderTask>> ListByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTask>>(inner.Alive
            .Where(task => orderIds.Contains(task.OrderId))
            .OrderBy(task => task.DateFrom)
            .ThenBy(task => task.Number)
            .ToList());

    public Task<int> NextNumberAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) => inner.NextNumberAsync(orderId, cancellationToken);

    public Task<IReadOnlyList<OrderTask>> ListByDateAsync(DateOnly from, DateOnly to, Guid? schedulingDepartmentId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyDictionary<OrderEntryId, int>> CountByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public void Touch(OrderTask entity) => Touched.Add(entity.Id);
}

/// <summary>Lesesicht der Rückmeldung: liefert eine vorbereitete Seite und hält die Anfrage fest.</summary>
internal sealed class RecordingFeedbackReader : IOrderFeedbackReader
{
    public List<FeedbackTaskRow> Rows { get; } = [];

    public int TotalCount { get; set; }

    public FeedbackTaskCriteria? Criteria { get; private set; }

    public int Skip { get; private set; }

    public int Take { get; private set; }

    public int Calls { get; private set; }

    public Task<FeedbackTaskPage> SearchTasksAsync(FeedbackTaskCriteria criteria, int skip, int take, CancellationToken cancellationToken = default)
    {
        Calls++;
        Criteria = criteria;
        Skip = skip;
        Take = take;
        return Task.FromResult(new FeedbackTaskPage(Rows, TotalCount));
    }

    public Task<OrderEntry?> FindOrderByNumberAsync(int orderNumber, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<FeedbackPositionRow>> ListMaterialPositionsAsync(FeedbackPositionCriteria criteria, int take, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<AmortizationLine>> ListAmortizationLinesAsync(AmortizationFilter filter, int take, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

/// <summary>
/// Ein Auftrag mit Etappen, Positionen, Zuteilungen und Rückmeldungen im Arbeitsspeicher; baut die
/// Dienste des Pakets «Arbeitszeiten» wie der Container. Alle Namen und Ids sind erfunden.
/// </summary>
internal sealed class TaskReportWorld
{
    public static readonly Guid Employee1 = Guid.Parse("0193a5c0-0000-7000-8000-00000000e101");
    public static readonly Guid Employee2 = Guid.Parse("0193a5c0-0000-7000-8000-00000000e102");
    public static readonly Guid Vehicle1 = Guid.Parse("0193a5c0-0000-7000-8000-00000000f101");
    public static readonly Guid Driver = Guid.Parse("0193a5c0-0000-7000-8000-0000000000f7");
    public static readonly Guid Location = Guid.Parse("0193a5c0-0000-7000-8000-0000000000b1");
    public static readonly Guid Invoice = Guid.Parse("0193a5c0-0000-7000-8000-0000000000a9");
    public static readonly DateOnly Day = TaskWorld.TaskDate;

    public TaskReportWorld()
    {
        Tasks = new FeedbackTaskRows(Base.Tasks);
    }

    public TaskWorld Base { get; } = new();

    public FeedbackTaskRows Tasks { get; }

    public AssignmentRows Assignments { get; } = new();

    public MemoryTaskReports Reports { get; } = new();

    public RecordingFeedbackReader Reader { get; } = new();

    public IDossierDirectory Dossiers { get; set; } = new UnavailableDossierDirectory();

    public IOrderResourceDirectory Resources { get; set; } = new UnavailableOrderResourceDirectory();

    /// <summary>Nur die Rechte der Rückmeldung, keines der Maske «Auftrag» (RF-48).</summary>
    public TaskTestUser User { get; set; } = new(FeedbackPermissions.View, FeedbackPermissions.Edit);

    // ---- Daten ---------------------------------------------------------------------------------

    public OrderEntry AddOrder(int number = 300_001, Guid? dossierId = null, OrderEntryId? sourceOrderId = null) =>
        Base.Orders.Seed(OrderEntry.Create(
            OrderEntryId.New(),
            number,
            new OrderOrigin { DepartmentId = TaskWorld.Department, DossierId = dossierId, SourceOrderId = sourceOrderId },
            new OrderHeaderData { OrderDate = TaskWorld.OrderDate, Title = "Umzug Muster", CustomerId = TaskWorld.Customer }));

    /// <summary>Etappe mit Depot-Zeit 07:00–17:00 und Kunden-Zeit 08:00–16:00 im gewünschten Status.</summary>
    public OrderTask AddTask(OrderEntry order, int number = 1, int status = 25, DateOnly? date = null, string name = "Umzug") =>
        Base.Tasks.Seed(OrderTask.Create(
            OrderTaskId.New(),
            order.Id,
            number,
            new OrderTaskData
            {
                Name = name,
                DateFrom = date ?? Day,
                ShowInScheduling = true,
                SchedulingDepartmentId = TaskWorld.SchedulingDepartment,
                DepotTimeFrom = new TimeOnly(7, 0),
                DepotTimeTo = new TimeOnly(17, 0),
                CustomerTimeFrom = new TimeOnly(8, 0),
                CustomerTimeTo = new TimeOnly(16, 0),
            },
            new OrderTaskState(status)));

    /// <summary>Position der Etappe; Art 2 = Dienstleistung.</summary>
    public OrderPosition AddPosition(OrderEntry order, OrderTask task, int groupType = 2, int? status = null)
    {
        var position = Base.AddPosition(order, task, TaskWorld.Item(groupType), new OrderPositionData { Quantity = 1m });
        if (status is { } value)
        {
            position.RaiseStatus(value);
        }

        return position;
    }

    /// <summary>Zuteilung der Disposition (disponiert) mit Datum und Depot-Zeit der Etappe.</summary>
    public OrderTaskAssignment Assign(OrderTask task, int kind, Guid resourceId, Guid? functionId = null, OrderTaskAssignmentData? data = null) =>
        Assignments.Seed(OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), task.Id, data ?? new OrderTaskAssignmentData
        {
            ResourceKind = kind,
            ResourceId = resourceId,
            FunctionId = functionId,
            DateFrom = task.DateFrom,
            DateTo = task.DateTo ?? task.DateFrom,
            DepotTimeFrom = task.DepotTimeFrom,
            DepotTimeTo = task.DepotTimeTo,
            CustomerTimeFrom = task.CustomerTimeFrom,
            CustomerTimeTo = task.CustomerTimeTo,
            IsWish = false,
            ScheduleState = OrderTaskAssignment.ScheduledState,
        }));

    /// <summary>Gespeicherte Rückmeldung mit Ist-Zeilen aus der Maske.</summary>
    public OrderTaskReport AddReport(OrderTask task, params TaskReportResourceData[] rows)
    {
        var report = OrderTaskReport.Create(OrderTaskReportId.New(), task, null, isAutomatic: false);
        if (rows.Length > 0)
        {
            report.ApplyResources(rows, FeedbackOrigins.Screen);
        }

        return Reports.Seed(report);
    }

    /// <summary>
    /// Hängt eine Zeile an, wie sie Übernahme oder Schnittstelle hinterlassen (Pause, Rechnung,
    /// Übertragung an den Lohn). Die Maske kann solche Zeilen nicht anlegen; die Liste der Rückmeldung
    /// ist sonst nur über <c>ApplyResources</c> erreichbar.
    /// </summary>
    public static OrderTaskReportResource Attach(
        OrderTaskReport report,
        TaskReportResourceData data,
        decimal breakHours = 0m,
        Guid? invoiceId = null,
        bool isPayrollTransferred = false,
        DateTime? payrollTransferredAt = null,
        int origin = FeedbackOrigins.Interface)
    {
        var row = OrderTaskReportResource.CreateImported(
            OrderTaskReportResourceId.New(),
            report.Id,
            report.TaskId,
            data,
            breakHours,
            invoiceId,
            isPayrollTransferred,
            payrollTransferredAt,
            legacyId: null,
            origin);
        var field = typeof(OrderTaskReport).GetField("_resources", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Die Liste der Ist-Zeilen wurde nicht gefunden.");
        ((List<OrderTaskReportResource>)field.GetValue(report)!).Add(row);
        return row;
    }

    public static TaskReportResourceData Data(
        int kind,
        Guid resourceId,
        decimal hours = 0m,
        decimal kilometres = 0m,
        DateOnly? date = null,
        Guid? functionId = null,
        OrderTaskAssignmentId? assignmentId = null) => new()
    {
        ResourceKind = kind,
        ResourceId = resourceId,
        FunctionId = functionId,
        AssignmentId = assignmentId,
        DateFrom = date ?? Day,
        DateTo = date ?? Day,
        TimeFrom = new TimeOnly(7, 30),
        TimeTo = new TimeOnly(16, 30),
        HoursWorked = hours,
        Kilometres = kilometres,
    };

    /// <summary>Eine Zeile, wie die Maske sie schickt.</summary>
    public static TaskReportResourceInput Row(
        int kind,
        Guid resourceId,
        decimal hours = 0m,
        decimal kilometres = 0m,
        Guid? id = null,
        Guid? assignmentId = null,
        DateOnly? date = null,
        DateOnly? dateTo = null,
        Guid? functionId = null,
        TimeOnly? timeFrom = null,
        TimeOnly? timeTo = null) =>
        new(id, assignmentId, kind, resourceId, functionId, date ?? Day, dateTo, timeFrom ?? new TimeOnly(7, 30), timeTo ?? new TimeOnly(16, 30), hours, kilometres);

    /// <summary>Eine gespeicherte Zeile unverändert, wie die Maske sie zurückschickt.</summary>
    public static TaskReportResourceInput Unchanged(OrderTaskReportResource row) =>
        new(row.Id.Value, row.AssignmentId?.Value, row.ResourceKind, row.ResourceId, row.FunctionId, row.DateFrom, row.DateTo, row.TimeFrom, row.TimeTo, row.HoursWorked, row.Kilometres);

    public void DossierIs(Guid dossierId, long number)
    {
        var reference = new DossierReference(
            dossierId, number, TaskWorld.Customer, TaskWorld.Department, null, new BusinessResponsibles(null, null, null),
            null, null, IsActive: true, IsOpen: true, ClosingDate: null, IsDeleted: false);
        var dossiers = Substitute.For<IDossierDirectory>();
        dossiers.IsAvailable.Returns(true);
        dossiers.GetAsync(dossierId, Arg.Any<CancellationToken>()).Returns(reference);
        dossiers.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyCollection<Guid>>().Contains(dossierId) ? [reference] : (IReadOnlyList<DossierReference>)[]);
        Dossiers = dossiers;
    }

    /// <summary>Modul Mitarbeiter angeschlossen mit genau diesen Ressourcen.</summary>
    public IOrderResourceDirectory ResourcesAre(params OrderResourceReference[] known)
    {
        var directory = Substitute.For<IOrderResourceDirectory>();
        directory.IsAvailable.Returns(true);
        directory.FindAsync(Arg.Any<int>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Ok<OrderResourceReference?>(known.FirstOrDefault(entry =>
                entry.ResourceKind == call.ArgAt<int>(0) && entry.ResourceId == call.ArgAt<Guid>(1))));
        Resources = directory;
        return directory;
    }

    public static string? RuleOf(IResultBase result) =>
        result.Errors
            .Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null)
            .FirstOrDefault(rule => rule is not null);

    // ---- Dienste -------------------------------------------------------------------------------

    public TaskReportWriter Writer() => new(Base.Orders, Tasks, Base.Positions, Assignments, Reports, Resources);

    public SaveTaskReportHandler SaveHandler() => new(Writer(), User);

    public GetOrderFeedbackHandler LoadHandler() => new(Base.Orders, Tasks, Assignments, Reports, Dossiers, User);

    public SearchFeedbackTasksHandler SearchHandler() => new(Reader, Dossiers, User);

    public Task<Result<Guid>> Save(OrderTask task, uint? expectedVersion, params TaskReportResourceInput[] rows) =>
        SaveHandler().Handle(new SaveTaskReport(task.Id.Value, expectedVersion, null, rows), CancellationToken.None);
}
