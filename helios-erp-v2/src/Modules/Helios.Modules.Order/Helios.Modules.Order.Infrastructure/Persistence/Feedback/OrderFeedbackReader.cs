using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Infrastructure.Persistence.Feedback;

/// <summary>
/// Lesesicht der Rückmeldung über Auftrag, Etappe, Position und Amortisationszeile. Liest ohne
/// Verfolgung und ändert nichts; Mandanten- und Löschfilter sind im Modell hinterlegt und gelten für
/// jede der verbundenen Tabellen (nicht gelöschte Positionen nicht gelöschter Etappen nicht
/// gelöschter Aufträge).
/// </summary>
/// <remarks>
/// Es gibt keine Zwischentabelle und keinen Zähler: Zwei Benutzer, die gleichzeitig anzeigen, stören
/// sich nicht (berichtigt F-Rm-10), und Lesen reserviert keine Schlüssel (berichtigt F-Rm-08).
/// </remarks>
internal sealed class OrderFeedbackReader(OrderDbContext context) : IOrderFeedbackReader
{
    private IQueryable<OrderEntry> Orders => context.Set<OrderEntry>().AsNoTracking();

    private IQueryable<OrderTask> Tasks => context.Set<OrderTask>().AsNoTracking();

    private IQueryable<OrderPosition> Positions => context.Set<OrderPosition>().AsNoTracking();

    private IQueryable<OrderTaskReport> TaskReports => context.Set<OrderTaskReport>().AsNoTracking();

    private IQueryable<OrderPositionReport> PositionReports => context.Set<OrderPositionReport>().AsNoTracking();

    public Task<OrderEntry?> FindOrderByNumberAsync(int orderNumber, CancellationToken cancellationToken = default) =>
        Orders.FirstOrDefaultAsync(order => order.Number == orderNumber, cancellationToken);

    public async Task<FeedbackTaskPage> SearchTasksAsync(
        FeedbackTaskCriteria criteria,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var matches = TaskMatches(criteria);
        var total = await matches.CountAsync(cancellationToken).ConfigureAwait(false);
        if (total == 0 || take <= 0)
        {
            return new FeedbackTaskPage([], total);
        }

        var page = await TaskPage(matches, Math.Max(skip, 0), take).ToListAsync(cancellationToken).ConfigureAwait(false);
        var items = page
            .Select(row => new FeedbackTaskRow(
                row.TaskId.Value,
                row.TaskNumber,
                row.TaskStatus,
                row.DateFrom,
                row.DateTo,
                row.TimeFrom,
                row.TimeTo,
                row.OrderId.Value,
                row.OrderNumber,
                row.SourceOrderNumber,
                row.CustomerId,
                row.DossierId,
                row.HasReport))
            .ToList();
        return new FeedbackTaskPage(items, total);
    }

    public async Task<IReadOnlyList<FeedbackPositionRow>> ListMaterialPositionsAsync(
        FeedbackPositionCriteria criteria,
        int take,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        if (!FeedbackQueries.HasScope(criteria) || take <= 0)
        {
            return [];
        }

        var rows = await MaterialPositions(criteria).Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows
            .Select(row => new FeedbackPositionRow(row.Position, row.OrderNumber, row.TaskNumber, row.TaskDateFrom))
            .ToList();
    }

    public async Task<IReadOnlyList<AmortizationLine>> ListAmortizationLinesAsync(
        AmortizationFilter filter,
        int take,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (take <= 0 || filter.DateTo < filter.DateFrom)
        {
            return [];
        }

        var rows = await AmortizationRows(filter).Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows
            .Select(row => new AmortizationLine(
                row.DossierId,
                row.OrderId.Value,
                row.OrderNumber,
                row.TaskId.Value,
                row.TaskNumber,
                row.SchedulingDepartmentId,
                row.GroupTypeNumber,
                row.ItemNumber,
                row.ItemName,
                row.AmortizedQuantity,
                row.UnitPrice))
            .ToList();
    }

    /// <summary>RF-20 bis RF-22: die Etappen im Statusfenster mit den weiteren Filtern, über alle Bereiche.</summary>
    internal IQueryable<TaskMatch> TaskMatches(FeedbackTaskCriteria criteria)
    {
        var statusFrom = criteria.StatusFrom;
        var statusTo = criteria.StatusTo;
        var query =
            from task in Tasks
            join order in Orders on task.OrderId equals order.Id
            where task.Status >= statusFrom && task.Status <= statusTo
            select new TaskMatch { Task = task, Order = order };

        if (criteria.OrderNumber is { } orderNumber)
        {
            query = query.Where(match => match.Order.Number == orderNumber);
        }

        if (FeedbackQueries.Id(criteria.DossierId) is { } dossierId)
        {
            query = query.Where(match => match.Order.DossierId == dossierId);
        }

        // RF-21. Nur «bis»: berichtigt F-Rm-09 (im Original scheitert die Anweisung an einer Klammer).
        switch (criteria.DateFrom, criteria.DateTo)
        {
            case ({ } from, { } to):
                query = query.Where(match => match.Task.DateFrom >= from && (match.Task.DateTo == null || match.Task.DateTo <= to));
                break;
            case ({ } day, null):
                query = query.Where(match => match.Task.DateFrom == day);
                break;
            case (null, { } upTo):
                query = query.Where(match => match.Task.DateFrom <= upTo);
                break;
        }

        return query;
    }

    /// <summary>RF-23: eine Seite, sortiert nach Auftragsnummer und Etappennummer.</summary>
    internal IQueryable<TaskPageRow> TaskPage(IQueryable<TaskMatch> matches, int skip, int take) =>
        matches
            .OrderBy(match => match.Order.Number)
            .ThenBy(match => match.Task.Number)
            .ThenBy(match => match.Task.Id)
            .Skip(skip)
            .Take(take)
            .Select(match => new TaskPageRow
            {
                TaskId = match.Task.Id,
                TaskNumber = match.Task.Number,
                TaskStatus = match.Task.Status,
                DateFrom = match.Task.DateFrom,
                DateTo = match.Task.DateTo,
                TimeFrom = match.Task.CustomerTimeFrom,
                TimeTo = match.Task.CustomerTimeTo,
                OrderId = match.Order.Id,
                OrderNumber = match.Order.Number,
                SourceOrderNumber = Orders
                    .Where(source => source.Id == match.Order.SourceOrderId)
                    .Select(source => (int?)source.Number)
                    .FirstOrDefault(),
                CustomerId = match.Order.CustomerId,
                DossierId = match.Order.DossierId,
                HasReport = TaskReports.Any(report => report.TaskId == match.Task.Id),
            });

    /// <summary>RF-02, RF-06: Positionen der Arten 1 und 3 ohne Lagermiete und ohne Amortisationszeile.</summary>
    internal IQueryable<MaterialPositionRow> MaterialPositions(FeedbackPositionCriteria criteria)
    {
        var query =
            from position in Positions
            join task in Tasks on position.TaskId equals task.Id
            join order in Orders on position.OrderId equals order.Id
            where (position.GroupTypeNumber == AmortizationRules.SaleGroupType || position.GroupTypeNumber == AmortizationRules.RentGroupType)
                && !position.IsWarehouseRent
                && !PositionReports.Any(report => report.PositionId == position.Id)
            select new MaterialPositionRow
            {
                Position = position,
                OrderId = order.Id,
                OrderNumber = order.Number,
                DossierId = order.DossierId,
                TaskId = task.Id,
                TaskNumber = task.Number,
                TaskDateFrom = task.DateFrom,
            };

        if (FeedbackQueries.Id(criteria.DossierId) is { } dossierId)
        {
            query = query.Where(row => row.DossierId == dossierId);
        }

        if (FeedbackQueries.OrderId(criteria) is { } orderId)
        {
            query = query.Where(row => row.OrderId == orderId);
        }

        if (FeedbackQueries.TaskId(criteria) is { } taskId)
        {
            query = query.Where(row => row.TaskId == taskId);
        }

        return query
            .OrderBy(row => row.OrderNumber)
            .ThenBy(row => row.TaskNumber)
            .ThenBy(row => row.Position.ItemName)
            .ThenBy(row => row.Position.Id);
    }

    /// <summary>
    /// RF-12: gespeicherte Amortisationszeilen der Arten 1 und 3, deren Position nicht Lagermiete ist
    /// (Zusatzpositionen haben keine Position und zählen mit). Der Bereich wirkt (berichtigt F-Rm-15:
    /// Das Original verwirft den im Dialog gewählten Bereich).
    /// </summary>
    internal IQueryable<AmortizationRow> AmortizationRows(AmortizationFilter filter)
    {
        var dateFrom = filter.DateFrom;
        var dateTo = filter.DateTo;
        var query =
            from report in PositionReports
            join task in Tasks on report.TaskId equals task.Id
            join order in Orders on report.OrderId equals order.Id
            where task.DateFrom >= dateFrom && task.DateFrom <= dateTo
                && (report.GroupTypeNumber == AmortizationRules.SaleGroupType || report.GroupTypeNumber == AmortizationRules.RentGroupType)
                && !Positions.Any(position => report.PositionId == position.Id && position.IsWarehouseRent)
            select new AmortizationRow
            {
                DossierId = order.DossierId,
                DepartmentId = order.DepartmentId,
                OrderId = order.Id,
                OrderNumber = order.Number,
                TaskId = task.Id,
                TaskNumber = task.Number,
                SchedulingDepartmentId = task.SchedulingDepartmentId,
                GroupTypeNumber = report.GroupTypeNumber,
                ItemNumber = report.ItemNumber,
                ItemName = report.ItemName,
                AmortizedQuantity = report.AmortizedQuantity,
                UnitPrice = report.UnitPrice,
                ReportId = report.Id,
            };

        if (FeedbackQueries.Id(filter.DepartmentId) is { } departmentId)
        {
            query = query.Where(row => row.DepartmentId == departmentId);
        }

        if (FeedbackQueries.Id(filter.DossierId) is { } dossierId)
        {
            query = query.Where(row => row.DossierId == dossierId);
        }

        if (FeedbackQueries.Id(filter.OrderId) is { } orderGuid)
        {
            var orderId = new OrderEntryId(orderGuid);
            query = query.Where(row => row.OrderId == orderId);
        }

        if (FeedbackQueries.Id(filter.TaskId) is { } taskGuid)
        {
            var taskId = new OrderTaskId(taskGuid);
            query = query.Where(row => row.TaskId == taskId);
        }

        return query
            .OrderBy(row => row.OrderNumber)
            .ThenBy(row => row.TaskNumber)
            .ThenBy(row => row.ItemName)
            .ThenBy(row => row.ReportId);
    }

    /// <summary>Etappe mit ihrem Auftrag, Zwischenstand der Suche.</summary>
    internal sealed class TaskMatch
    {
        public required OrderTask Task { get; init; }

        public required OrderEntry Order { get; init; }
    }

    /// <summary>Zeile einer Seite der Suche, wie die Datenbank sie liefert.</summary>
    internal sealed class TaskPageRow
    {
        public OrderTaskId TaskId { get; init; }

        public int TaskNumber { get; init; }

        public int TaskStatus { get; init; }

        public DateOnly DateFrom { get; init; }

        public DateOnly? DateTo { get; init; }

        public TimeOnly? TimeFrom { get; init; }

        public TimeOnly? TimeTo { get; init; }

        public OrderEntryId OrderId { get; init; }

        public int OrderNumber { get; init; }

        public int? SourceOrderNumber { get; init; }

        public Guid? CustomerId { get; init; }

        public Guid? DossierId { get; init; }

        public bool HasReport { get; init; }
    }

    /// <summary>Vorschlagszeile der Amortisation, wie die Datenbank sie liefert.</summary>
    internal sealed class MaterialPositionRow
    {
        public required OrderPosition Position { get; init; }

        public OrderEntryId OrderId { get; init; }

        public int OrderNumber { get; init; }

        public Guid? DossierId { get; init; }

        public OrderTaskId TaskId { get; init; }

        public int TaskNumber { get; init; }

        public DateOnly TaskDateFrom { get; init; }
    }

    /// <summary>Zeile des Drucks, wie die Datenbank sie liefert.</summary>
    internal sealed class AmortizationRow
    {
        public Guid? DossierId { get; init; }

        public Guid DepartmentId { get; init; }

        public OrderEntryId OrderId { get; init; }

        public int OrderNumber { get; init; }

        public OrderTaskId TaskId { get; init; }

        public int TaskNumber { get; init; }

        public Guid? SchedulingDepartmentId { get; init; }

        public int GroupTypeNumber { get; init; }

        public required string ItemNumber { get; init; }

        public required string ItemName { get; init; }

        public decimal AmortizedQuantity { get; init; }

        public decimal UnitPrice { get; init; }

        public OrderPositionReportId ReportId { get; init; }
    }
}
