using FluentResults;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Feedback.Common;
using Helios.Modules.Order.Application.Feedback.Positions;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Extras;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Order.Tests.Feedback.Positions;

// Attrappen und Testdaten des Pakets «Auftragsdetail (Server)» der Rückmeldung (R2): Repositories
// und Lesesicht im Arbeitsspeicher, Preisfindung, Artikelkatalog und die Namen der anderen Module.

/// <summary>Aufträge im Arbeitsspeicher, mit der Liste nach Ids.</summary>
internal sealed class PositionReportOrders : MemoryRows<OrderEntry, OrderEntryId>, IOrderEntryRepository
{
    public Task<OrderSearchResult> SearchAsync(OrderSearch criteria, int skip, int take, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<OrderEntry>> ListByDossierAsync(Guid dossierId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<OrderEntry>> ListByQuotationAsync(Guid quotationId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<OrderEntry>> ListByIdsAsync(IReadOnlyCollection<OrderEntryId> ids, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderEntry>>(Visible().Where(order => ids.Contains(order.Id)).ToList());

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

/// <summary>Etappen im Arbeitsspeicher, mit der Liste über mehrere Aufträge.</summary>
internal sealed class PositionReportTasks : MemoryRows<OrderTask, OrderTaskId>, IOrderTaskRepository
{
    public Task<IReadOnlyList<OrderTask>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        ListByOrdersAsync([orderId], cancellationToken);

    public Task<IReadOnlyList<OrderTask>> ListByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTask>>(Visible()
            .Where(task => orderIds.Contains(task.OrderId))
            .OrderBy(task => task.OrderId.Value)
            .ThenBy(task => task.DateFrom)
            .ThenBy(task => task.Number)
            .ToList());

    public Task<int> NextNumberAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<OrderTask>> ListByDateAsync(DateOnly from, DateOnly to, Guid? schedulingDepartmentId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyDictionary<OrderEntryId, int>> CountByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

/// <summary>Positionen im Arbeitsspeicher, mit der Liste je Art über mehrere Etappen; zählt die Änderungen.</summary>
internal sealed class PositionReportPositions : MemoryRows<OrderPosition, OrderPositionId>, IOrderPositionRepository
{
    public int ListCalls { get; private set; }

    public List<OrderPositionId> Updated { get; } = [];

    public new void Update(OrderPosition entity) => Updated.Add(entity.Id);

    void Helios.Shared.Domain.Abstractions.IRepository<OrderPosition, OrderPositionId>.Update(OrderPosition entity) => Update(entity);

    public Task<IReadOnlyList<OrderPosition>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<OrderPosition>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<OrderPosition>> ListByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<int> NextSequenceAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<OrderPosition>> ListByTasksAsync(IReadOnlyCollection<OrderTaskId> taskIds, int groupTypeNumber, CancellationToken cancellationToken = default)
    {
        ListCalls++;
        return Task.FromResult<IReadOnlyList<OrderPosition>>(Visible()
            .Where(position => taskIds.Contains(position.TaskId) && position.GroupTypeNumber == groupTypeNumber)
            .OrderBy(position => position.Sequence)
            .ToList());
    }
}

/// <summary>Amortisationszeilen im Arbeitsspeicher; die Auswahl folgt <see cref="FeedbackPositionCriteria"/>.</summary>
internal sealed class PositionReportRows(PositionReportOrders orders, PositionReportTasks tasks)
    : MemoryRows<OrderPositionReport, OrderPositionReportId>, IOrderPositionReportRepository
{
    public List<OrderPositionReportId> Updated { get; } = [];

    public new void Update(OrderPositionReport entity) => Updated.Add(entity.Id);

    void Helios.Shared.Domain.Abstractions.IRepository<OrderPositionReport, OrderPositionReportId>.Update(OrderPositionReport entity) => Update(entity);

    public Task<OrderPositionReport?> FindByPositionAsync(OrderPositionId positionId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Visible().FirstOrDefault(report => report.PositionId == positionId));

    public Task<IReadOnlyList<OrderPositionReport>> ListAsync(FeedbackPositionCriteria criteria, int take, CancellationToken cancellationToken = default)
    {
        if (criteria.DossierId is null && criteria.OrderId is null)
        {
            return Task.FromResult<IReadOnlyList<OrderPositionReport>>([]);
        }

        var result = Visible()
            .Where(report => PositionReportWorld.Matches(criteria, orders, tasks, report.OrderId, report.TaskId))
            .Take(take)
            .ToList();
        return Task.FromResult<IReadOnlyList<OrderPositionReport>>(result);
    }
}

/// <summary>Lesesicht im Arbeitsspeicher über die Attrappen; merkt sich die Filter des Drucks.</summary>
internal sealed class PositionReportReader(
    PositionReportOrders orders,
    PositionReportTasks tasks,
    PositionReportPositions positions,
    PositionReportRows reports) : IOrderFeedbackReader
{
    public List<AmortizationFilter> Filters { get; } = [];

    public List<int> Takes { get; } = [];

    public Task<OrderEntry?> FindOrderByNumberAsync(int orderNumber, CancellationToken cancellationToken = default) =>
        Task.FromResult(orders.Alive.FirstOrDefault(order => order.Number == orderNumber));

    public Task<FeedbackTaskPage> SearchTasksAsync(FeedbackTaskCriteria criteria, int skip, int take, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<FeedbackPositionRow>> ListMaterialPositionsAsync(FeedbackPositionCriteria criteria, int take, CancellationToken cancellationToken = default)
    {
        if (criteria.DossierId is null && criteria.OrderId is null)
        {
            return Task.FromResult<IReadOnlyList<FeedbackPositionRow>>([]);
        }

        var reported = reports.Alive.Where(report => report.PositionId is not null).Select(report => report.PositionId!.Value).ToHashSet();
        var result = positions.Alive
            .Where(position => AmortizationRules.IsMaterial(position.GroupTypeNumber, position.IsWarehouseRent)
                && !reported.Contains(position.Id)
                && PositionReportWorld.Matches(criteria, orders, tasks, position.OrderId, position.TaskId))
            .Select(position =>
            {
                var task = tasks.Alive.First(entry => entry.Id == position.TaskId);
                var order = orders.Alive.First(entry => entry.Id == position.OrderId);
                return new FeedbackPositionRow(position, order.Number, task.Number, task.DateFrom);
            })
            .Take(take)
            .ToList();
        return Task.FromResult<IReadOnlyList<FeedbackPositionRow>>(result);
    }

    public Task<IReadOnlyList<AmortizationLine>> ListAmortizationLinesAsync(AmortizationFilter filter, int take, CancellationToken cancellationToken = default)
    {
        Filters.Add(filter);
        Takes.Add(take);
        var result = reports.Alive
            .Where(report => AmortizationRules.IsSelectableItem(report.GroupTypeNumber))
            .Select(report => (Report: report, Task: tasks.Alive.FirstOrDefault(entry => entry.Id == report.TaskId), Order: orders.Alive.FirstOrDefault(entry => entry.Id == report.OrderId)))
            .Where(entry => entry.Task is not null && entry.Order is not null)
            .Where(entry => entry.Task!.DateFrom >= filter.DateFrom && entry.Task.DateFrom <= filter.DateTo)
            .Where(entry => filter.DepartmentId is null || entry.Order!.DepartmentId == filter.DepartmentId)
            .Where(entry => filter.DossierId is null || entry.Order!.DossierId == filter.DossierId)
            .Where(entry => filter.OrderId is null || entry.Order!.Id.Value == filter.OrderId)
            .Where(entry => filter.TaskId is null || entry.Task!.Id.Value == filter.TaskId)
            .Select(entry => new AmortizationLine(
                entry.Order!.DossierId,
                entry.Order.Id.Value,
                entry.Order.Number,
                entry.Task!.Id.Value,
                entry.Task.Number,
                entry.Task.SchedulingDepartmentId,
                entry.Report.GroupTypeNumber,
                entry.Report.ItemNumber,
                entry.Report.ItemName,
                entry.Report.AmortizedQuantity,
                entry.Report.UnitPrice))
            .Take(take)
            .ToList();
        return Task.FromResult<IReadOnlyList<AmortizationLine>>(result);
    }
}

/// <summary>Preisfindung im Arbeitsspeicher; merkt sich die Aufrufe.</summary>
internal sealed class PositionReportPrices : IAmortizationPriceSource
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, decimal> Prices { get; } = [];

    public List<(IReadOnlyCollection<Guid> ItemIds, DateOnly Date)> Calls { get; } = [];

    public Task<IReadOnlyDictionary<Guid, decimal>> FindAsync(IReadOnlyCollection<Guid> itemIds, DateOnly date, CancellationToken cancellationToken)
    {
        Calls.Add((itemIds, date));
        return Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(Prices.Where(entry => itemIds.Contains(entry.Key)).ToDictionary());
    }
}

/// <summary>Artikelkatalog im Arbeitsspeicher.</summary>
internal sealed class PositionReportCatalog : IItemCatalog
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, ItemSnapshot> Items { get; } = [];

    public List<string> Languages { get; } = [];

    public Task<ItemSnapshot?> GetAsync(Guid itemId, string language, CancellationToken cancellationToken)
    {
        Languages.Add(language);
        return Task.FromResult(Items.GetValueOrDefault(itemId));
    }

    public Task<decimal> FindUnitPriceAsync(Guid itemId, DateOnly date, Guid? priceListId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Die Amortisation fragt den internen Preis über IAmortizationPriceSource.");
}

/// <summary>Dossiers im Arbeitsspeicher; zählt die Aufrufe.</summary>
internal sealed class PositionReportDossiers : IDossierDirectory
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, DossierReference> Dossiers { get; } = [];

    public int ManyCalls { get; private set; }

    public Task<DossierReference?> GetAsync(Guid dossierId, CancellationToken cancellationToken) =>
        Task.FromResult(Dossiers.GetValueOrDefault(dossierId));

    public Task<IReadOnlyList<DossierReference>> GetManyAsync(IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken)
    {
        ManyCalls++;
        return Task.FromResult<IReadOnlyList<DossierReference>>(Dossiers.Values.Where(dossier => dossierIds.Contains(dossier.Id)).ToList());
    }
}

/// <summary>Kunden im Arbeitsspeicher; zählt die Aufrufe.</summary>
internal sealed class PositionReportCustomers : ICustomerDirectory
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, string> Names { get; } = [];

    public int Calls { get; private set; }

    public Task<CustomerReference?> GetAsync(Guid customerId, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(Names.TryGetValue(customerId, out var name)
            ? new CustomerReference(customerId, 1000, name, null, null, null, 0, IsBlocked: false, IsActive: true)
            : null);
    }
}

/// <summary>Bereiche im Arbeitsspeicher.</summary>
internal sealed class PositionReportDepartments : IDepartmentDirectory
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, DepartmentReference> Departments { get; } = [];

    public Task<DepartmentReference?> GetAsync(Guid departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Departments.GetValueOrDefault(departmentId));
}

/// <summary>Testdaten und Handler des Pakets R2.</summary>
internal sealed class PositionReportWorld
{
    public static readonly Guid Department = Guid.Parse("0193b6c0-0000-7000-8000-0000000000d1");
    public static readonly Guid OtherDepartment = Guid.Parse("0193b6c0-0000-7000-8000-0000000000d3");
    public static readonly Guid SchedulingDepartment = Guid.Parse("0193b6c0-0000-7000-8000-0000000000d2");
    public static readonly Guid Customer = Guid.Parse("0193b6c0-0000-7000-8000-0000000000c1");
    public static readonly Guid Dossier = Guid.Parse("0193b6c0-0000-7000-8000-0000000000a1");
    public static readonly Guid OtherDossier = Guid.Parse("0193b6c0-0000-7000-8000-0000000000a2");
    public static readonly DateOnly TaskDate = new(2026, 12, 1);

    public PositionReportWorld()
    {
        Reports = new PositionReportRows(Orders, Tasks);
        Reader = new PositionReportReader(Orders, Tasks, Positions, Reports);
        Dossiers.Dossiers[Dossier] = DossierOf(Dossier, 300261101234, Customer);
        Customers.Names[Customer] = "Muster AG";
        Departments.Departments[Department] = new DepartmentReference(Department, 300, "UMZ", false);
        Departments.Departments[SchedulingDepartment] = new DepartmentReference(SchedulingDepartment, 310, "DISPO", true);
    }

    public TaskTestUser User { get; set; } = Editor();

    public TaskTestClock Clock { get; } = new();

    public PositionReportOrders Orders { get; } = new();

    public PositionReportTasks Tasks { get; } = new();

    public PositionReportPositions Positions { get; } = new();

    public PositionReportRows Reports { get; }

    public PositionReportReader Reader { get; }

    public PositionReportPrices Prices { get; } = new();

    public PositionReportCatalog Catalog { get; } = new();

    public PositionReportDossiers Dossiers { get; } = new();

    public PositionReportCustomers Customers { get; } = new();

    public PositionReportDepartments Departments { get; } = new();

    public TestPrintLayoutSource Layouts { get; } = new();

    public RecordingPdfRenderer Renderer { get; } = new();

    public AmortizationSettings Settings { get; set; } = AmortizationSettings.Original;

    public static TaskTestUser Editor() => new(FeedbackPermissions.View, FeedbackPermissions.Edit, FeedbackPermissions.Delete);

    public static TaskTestUser Reader_() => new(FeedbackPermissions.View);

    /// <summary>Wer nur die Rechte der Maske «Auftrag» hat, darf in der Rückmeldung nichts (RF-48).</summary>
    public static TaskTestUser OrderOnly() => TaskTestUser.Editor();

    public static DossierReference DossierOf(Guid id, long number, Guid? customerId) =>
        new(id, number, customerId, Department, null, new BusinessResponsibles(null, null, null), null, null, IsActive: true, IsOpen: true, null, IsDeleted: false);

    /// <summary>Trifft die Auswahl diese Zeile? Nur nicht gelöschte Aufträge und Etappen (RF-01, RF-02).</summary>
    public static bool Matches(FeedbackPositionCriteria criteria, PositionReportOrders orders, PositionReportTasks tasks, OrderEntryId orderId, OrderTaskId taskId)
    {
        var order = orders.Alive.FirstOrDefault(entry => entry.Id == orderId);
        var task = tasks.Alive.FirstOrDefault(entry => entry.Id == taskId);
        if (order is null || task is null)
        {
            return false;
        }

        return (criteria.DossierId is null || order.DossierId == criteria.DossierId)
            && (criteria.OrderId is null || order.Id.Value == criteria.OrderId)
            && (criteria.TaskId is null || task.Id.Value == criteria.TaskId);
    }

    // ---- Daten ---------------------------------------------------------------------------------

    public OrderEntry AddOrder(int number = 30_000_001, Guid? dossierId = null, Guid? departmentId = null)
    {
        var order = OrderEntry.Create(
            OrderEntryId.New(),
            number,
            new OrderOrigin { DepartmentId = departmentId ?? Department, DossierId = dossierId, ExchangeRate = 1m, Language = "fr" },
            new OrderHeaderData { OrderDate = new DateOnly(2026, 11, 25), Title = "Umzug Muster", CustomerId = Customer });
        return Orders.Seed(order);
    }

    public OrderTask AddTask(OrderEntry order, int number = 1, DateOnly? dateFrom = null, Guid? schedulingDepartmentId = null) =>
        Tasks.Seed(OrderTask.Create(
            OrderTaskId.New(),
            order.Id,
            number,
            new OrderTaskData { Name = "Umzug", DateFrom = dateFrom ?? TaskDate, SchedulingDepartmentId = schedulingDepartmentId }));

    public static OrderPositionItem Item(string name, int groupType = 1, bool isWarehouseRent = false, string number = "A-1") =>
        new(Guid.NewGuid(), number, name, 3, groupType, isWarehouseRent, true, false, null);

    public OrderPosition AddPosition(OrderTask task, OrderPositionItem item, decimal quantity = 1m, decimal delivered = 0m, int? status = null)
    {
        var sequence = Positions.All.Count(position => position.TaskId == task.Id) + 1;
        var position = OrderPosition.Create(OrderPositionId.New(), task.OrderId, task.Id, sequence, item, new OrderPositionData { Quantity = quantity, UnitPrice = 9.9m });
        if (delivered != 0m)
        {
            position.SetDeliveredQuantity(delivered);
        }

        if (status is { } value)
        {
            position.RaiseStatus(value);
        }

        return Positions.Seed(position);
    }

    public OrderPositionReport AddReport(OrderTask task, OrderPosition? position, OrderPositionItem item, decimal quantity, decimal price) =>
        Reports.Seed(OrderPositionReport.Create(OrderPositionReportId.New(), task.OrderId, task.Id, position?.Id, item, quantity, price));

    public OrderPositionReport AddReport(OrderTask task, OrderPosition position, decimal quantity, decimal price) =>
        AddReport(task, position, position.ToItem(), quantity, price);

    // ---- Handler -------------------------------------------------------------------------------

    public ListPositionReportsHandler ListHandler() => new(Reader, Reports, Orders, Tasks, Positions, Prices, Clock, User);

    public GetAmortizationPriceHandler PriceHandler() => new(Prices, Clock, User);

    public GetAmortizationSettingsHandler SettingsHandler() => new(Settings, Prices, User);

    public SavePositionReportsHandler SaveHandler() => new(Reports, Orders, Tasks, Positions, Catalog, User);

    public DeletePositionReportHandler DeleteHandler() => new(Reports, User);

    public BuildAmortizationReportHandler PrintHandler() =>
        new(Reader, Tasks, Dossiers, Customers, Departments, Layouts, Renderer, Clock, User);

    public async Task<PositionReportSheetDto> ListAsync(Guid? dossierId, int? orderNumber, int? taskNumber = null)
    {
        var result = await ListHandler().Handle(new ListPositionReports(dossierId, orderNumber, taskNumber), default);
        if (result.IsFailed)
        {
            throw new InvalidOperationException("Anzeigen ist gescheitert: " + string.Join("; ", result.Errors.Select(error => error.Message)));
        }

        return result.Value;
    }

    public Task<Result<IReadOnlyList<Guid>>> SaveAsync(params PositionReportInput[] rows) =>
        SaveHandler().Handle(new SavePositionReports(rows), default);
}
