using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Integration.Invoicing;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Infrastructure.Persistence.Invoicing;

/// <summary>
/// Datenzugriff der Angebote des Auftrags an die Rechnung (Entwurf Rechnung 6.4). Mandanten- und
/// Löschfilter sind im Modell hinterlegt und gelten für jede der verbundenen Tabellen (nicht gelöschte
/// Positionen nicht gelöschter Etappen nicht gelöschter Aufträge).
/// </summary>
/// <remarks>
/// Jede Abfrage beginnt bei einem Dossier, einer Rechnung oder einer Liste von Ids und läuft über
/// einen vorhandenen Index: <c>orders(dossier_id)</c>, <c>order_positions(order_id | task_id |
/// invoice_id)</c>, <c>order_tasks(order_id, number)</c>, <c>order_task_reports(tenant_id, task_id)</c>,
/// <c>order_task_report_resources(task_id | invoice_id)</c>. Die Grenzen 34, 35 und 45 stehen als feste
/// Zahlen in der Abfrage, damit ein Teilindex mit derselben Bedingung nutzbar bleibt.
/// </remarks>
internal sealed class OrderInvoicingStore(OrderDbContext context) : IOrderInvoicingStore
{
    private IQueryable<OrderEntry> Orders => context.Set<OrderEntry>().AsNoTracking();

    private IQueryable<OrderTask> Tasks => context.Set<OrderTask>().AsNoTracking();

    private IQueryable<OrderPosition> Positions => context.Set<OrderPosition>().AsNoTracking();

    private IQueryable<OrderTaskReportResource> ReportRows => context.Set<OrderTaskReportResource>().AsNoTracking();

    public async Task<IReadOnlyList<BillableTaskRow>> ListBillableTaskRowsAsync(
        Guid dossierId,
        Guid? orderId,
        Guid? forInvoiceId,
        BillingThresholds thresholds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        if (dossierId == Guid.Empty)
        {
            return [];
        }

        var rows = await BillableTaskRows(dossierId, orderId, forInvoiceId, thresholds).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows
            .Select(row => new BillableTaskRow(
                row.TaskId.Value,
                row.OrderId.Value,
                row.OrderNumber,
                row.TaskNumber,
                row.DateFrom,
                row.GroupTypeNumber,
                row.IsWarehouseRent,
                row.IsOnThisInvoice))
            .ToList();
    }

    public async Task<IReadOnlyList<BillablePositionRow>> ListBillablePositionsAsync(
        IReadOnlyCollection<Guid> taskIds,
        Guid? forInvoiceId,
        BillingThresholds thresholds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        ArgumentNullException.ThrowIfNull(thresholds);
        if (taskIds.Count == 0)
        {
            return [];
        }

        var rows = await BillablePositions(taskIds, forInvoiceId, thresholds).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new BillablePositionRow(row.Position, row.OrderNumber, row.TaskNumber, row.TaskDateFrom)).ToList();
    }

    public async Task<IReadOnlyList<OrderEntry>> ListOrdersIncludingDeletedAsync(
        IReadOnlyCollection<Guid> orderIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        if (orderIds.Count == 0)
        {
            return [];
        }

        return await OrdersIncludingDeleted(orderIds).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> ListDraftInvoiceIdsAsync(DateTimeOffset? modifiedBefore = null, CancellationToken cancellationToken = default) =>
        await DraftInvoiceIds(modifiedBefore).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> ListDraftReportInvoiceIdsAsync(DateTimeOffset? modifiedBefore = null, CancellationToken cancellationToken = default) =>
        await DraftReportInvoiceIds(modifiedBefore).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, Guid?>> ListTaskDossiersAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        if (taskIds.Count == 0)
        {
            return new Dictionary<Guid, Guid?>();
        }

        var rows = await TaskDossiers(taskIds).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(row => row.Id.Value, row => row.DossierId);
    }

    public async Task<IReadOnlyDictionary<Guid, Guid?>> ListPositionDossiersAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(positionIds);
        if (positionIds.Count == 0)
        {
            return new Dictionary<Guid, Guid?>();
        }

        var rows = await PositionDossiers(positionIds).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(row => row.Id.Value, row => row.DossierId);
    }

    public async Task<IReadOnlyDictionary<OrderEntryId, int>> MaxInvoiceStatusByOrderAsync(
        IReadOnlyCollection<OrderEntryId> orderIds,
        Guid? exceptInvoiceId,
        IReadOnlyCollection<OrderPositionId> exceptPositionIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        ArgumentNullException.ThrowIfNull(exceptPositionIds);
        if (orderIds.Count == 0)
        {
            return new Dictionary<OrderEntryId, int>();
        }

        var rows = await MaxInvoiceStatus(orderIds, exceptInvoiceId, exceptPositionIds).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(row => row.OrderId, row => row.Status);
    }

    public async Task<IReadOnlyList<ReportedHoursRow>> ListReportedHoursAsync(
        IReadOnlyCollection<Guid> taskIds,
        Guid? forInvoiceId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        if (taskIds.Count == 0)
        {
            return [];
        }

        var rows = await ReportedHours(taskIds, forInvoiceId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows
            .Select(row => new ReportedHoursRow(row.TaskId.Value, row.FunctionId, row.ResourceKind, row.RowCount, row.Hours, row.Kilometres))
            .ToList();
    }

    public async Task<IReadOnlyList<OrderPosition>> LoadPositionsAsync(
        IReadOnlyCollection<Guid> positionIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(positionIds);
        if (positionIds.Count == 0)
        {
            return [];
        }

        var wanted = positionIds.Distinct().Select(OrderPositionId.From).ToList();
        return await context.Set<OrderPosition>()
            .Where(position => wanted.Contains(position.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OrderPosition>> LoadPositionsByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default)
    {
        if (invoiceId == Guid.Empty)
        {
            return [];
        }

        return await context.Set<OrderPosition>()
            .Where(position => position.InvoiceId == invoiceId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<InvoicePositionLinkDto>> ListPositionLinksByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default)
    {
        if (invoiceId == Guid.Empty)
        {
            return [];
        }

        var rows = await PositionLinks(invoiceId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new InvoicePositionLinkDto(row.PositionId.Value, row.TaskId.Value, row.Status, row.ModifiedAt)).ToList();
    }

    public async Task<IReadOnlyList<ReportedFunctionRef>> ListInvoicedFunctionsAsync(Guid invoiceId, CancellationToken cancellationToken = default)
    {
        if (invoiceId == Guid.Empty)
        {
            return [];
        }

        var rows = await InvoicedFunctions(invoiceId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new ReportedFunctionRef(row.TaskId.Value, row.FunctionId)).ToList();
    }

    public async Task<IReadOnlyList<ReportedFunctionRef>> ListInvoicedFunctionsAsync(
        Guid invoiceId,
        DateTimeOffset modifiedBefore,
        CancellationToken cancellationToken = default)
    {
        if (invoiceId == Guid.Empty)
        {
            return [];
        }

        var rows = await InvoicedFunctions(invoiceId, modifiedBefore).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new ReportedFunctionRef(row.TaskId.Value, row.FunctionId)).ToList();
    }

    public async Task<IReadOnlyList<ReportedFunctionRef>> ListTakenFunctionsAsync(
        IReadOnlyCollection<Guid> taskIds,
        Guid? exceptInvoiceId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        if (taskIds.Count == 0)
        {
            return [];
        }

        var rows = await TakenFunctions(taskIds, exceptInvoiceId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new ReportedFunctionRef(row.TaskId.Value, row.FunctionId)).ToList();
    }

    public async Task<IReadOnlyList<OrderPosition>> LoadOpenPositionsByTasksAsync(
        IReadOnlyCollection<Guid> taskIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        if (taskIds.Count == 0)
        {
            return [];
        }

        return await OpenPositionsOfTasks(taskIds).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OrderEntry>> LoadOrdersAsync(
        IReadOnlyCollection<OrderEntryId> orderIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        if (orderIds.Count == 0)
        {
            return [];
        }

        var wanted = orderIds.Distinct().ToList();
        return await context.Set<OrderEntry>()
            .Where(order => wanted.Contains(order.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OrderTaskReport>> LoadReportsByTasksAsync(
        IReadOnlyCollection<Guid> taskIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        if (taskIds.Count == 0)
        {
            return [];
        }

        var wanted = taskIds.Distinct().Select(OrderTaskId.From).ToList();
        return await context.Set<OrderTaskReport>()
            .Where(report => wanted.Contains(report.TaskId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OrderTaskReport>> LoadReportsByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default)
    {
        if (invoiceId == Guid.Empty)
        {
            return [];
        }

        return await ReportsOfInvoice(invoiceId).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    // ---- Abfragen (auch für die Prüfung der erzeugten Anweisung) ---------------------------------

    /// <summary>
    /// R-11 in der Datenbank: Status von der Untergrenze der Art bis 34; dazu die Positionen auf der
    /// Rechnung (Bezug zu ihr und Status 35 bis 45).
    /// </summary>
    internal IQueryable<OrderPosition> BillableOrOnInvoice(Guid? forInvoiceId, BillingThresholds thresholds)
    {
        var salesFrom = thresholds.SalesFrom;
        var rentFrom = thresholds.RentFrom;
        if (forInvoiceId is { } invoiceId && invoiceId != Guid.Empty)
        {
            return Positions.Where(position =>
                (position.Status <= InvoicingRules.LastBillableStatus
                    && position.Status >= (position.GroupTypeNumber == InvoicingRules.SalesGroupTypeNumber
                        ? salesFrom
                        : position.GroupTypeNumber == InvoicingRules.RentGroupTypeNumber && !position.IsWarehouseRent
                            ? rentFrom
                            : InvoicingRules.DefaultBillableFrom))
                || (position.InvoiceId == invoiceId
                    && position.Status >= OrderStatusRules.InvoiceCaptured
                    && position.Status <= OrderStatusRules.InvoiceTransferred));
        }

        return Positions.Where(position =>
            position.Status <= InvoicingRules.LastBillableStatus
            && position.Status >= (position.GroupTypeNumber == InvoicingRules.SalesGroupTypeNumber
                ? salesFrom
                : position.GroupTypeNumber == InvoicingRules.RentGroupTypeNumber && !position.IsWarehouseRent
                    ? rentFrom
                    : InvoicingRules.DefaultBillableFrom));
    }

    /// <summary>R-10: je Etappe, Art und «auf dieser Rechnung» eine Zeile, begrenzt auf das Dossier.</summary>
    internal IQueryable<TaskKindRow> BillableTaskRows(Guid dossierId, Guid? orderId, Guid? forInvoiceId, BillingThresholds thresholds)
    {
        var orders = Orders.Where(order => order.DossierId == dossierId);
        if (orderId is { } only && only != Guid.Empty)
        {
            // W-1: der Auftrag und seine direkten Unteraufträge (eine Ebene).
            var parent = OrderEntryId.From(only);
            orders = orders.Where(order => order.Id == parent || order.ParentOrderId == parent);
        }

        return
            (from position in BillableOrOnInvoice(forInvoiceId, thresholds)
             join task in Tasks on position.TaskId equals task.Id
             join order in orders on position.OrderId equals order.Id
             select new TaskKindRow
             {
                 TaskId = task.Id,
                 OrderId = order.Id,
                 OrderNumber = order.Number,
                 TaskNumber = task.Number,
                 DateFrom = task.DateFrom,
                 GroupTypeNumber = position.GroupTypeNumber,
                 IsWarehouseRent = position.IsWarehouseRent,
                 IsOnThisInvoice = position.Status >= OrderStatusRules.InvoiceCaptured,
             })
            .Distinct()
            .OrderBy(row => row.OrderNumber)
            .ThenBy(row => row.TaskNumber);
    }

    /// <summary>Die fakturierbaren und die bereits aufgenommenen Positionen dieser Etappen.</summary>
    internal IQueryable<PositionMatch> BillablePositions(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId, BillingThresholds thresholds)
    {
        var wanted = taskIds.Distinct().Select(OrderTaskId.From).ToList();
        return
            from position in BillableOrOnInvoice(forInvoiceId, thresholds)
            join task in Tasks on position.TaskId equals task.Id
            join order in Orders on position.OrderId equals order.Id
            where wanted.Contains(position.TaskId)
            orderby order.Number, task.Number, position.Sequence
            select new PositionMatch
            {
                Position = position,
                OrderNumber = order.Number,
                TaskNumber = task.Number,
                TaskDateFrom = task.DateFrom,
            };
    }

    /// <summary>Aufträge des Mandanten mit diesen Ids, auch gelöschte.</summary>
    internal IQueryable<OrderEntry> OrdersIncludingDeleted(IReadOnlyCollection<Guid> orderIds)
    {
        // Ohne die Filter des Modells muss der Mandant ausdrücklich eingeschränkt werden.
        var tenantId = context.CurrentTenantId;
        var wanted = orderIds.Distinct().Select(OrderEntryId.From).ToList();
        return context.Set<OrderEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(order => order.TenantId == tenantId && wanted.Contains(order.Id));
    }

    /// <summary>
    /// Verschiedene Rechnungen der Positionen im Status 35; mit <paramref name="modifiedBefore"/> nur
    /// Positionen, die vorher zuletzt geändert wurden (nie geänderte zählen als alt).
    /// </summary>
    internal IQueryable<Guid> DraftInvoiceIds(DateTimeOffset? modifiedBefore = null)
    {
        var query = Positions.Where(position => position.Status == OrderStatusRules.InvoiceCaptured && position.InvoiceId != null);
        if (modifiedBefore is { } cutoff)
        {
            query = query.Where(position => position.ModifiedAt == null || position.ModifiedAt < cutoff);
        }

        return query
            .Select(position => position.InvoiceId!.Value)
            .Distinct();
    }

    /// <summary>
    /// Verschiedene Rechnungen der Ist-Zeilen von Rückmeldungen im Status 35 (Abgleich 5.10 b, Nachbesserung N1):
    /// So findet der Abgleich auch eine Rechnung nur mit Stunden, die nie gespeichert wurde. Mit
    /// <paramref name="modifiedBefore"/> ohne Rechnungen, von denen eine Ist-Zeile seither geändert wurde.
    /// Über den Index der Ist-Zeilen nach Rechnung und den Schlüssel der Rückmeldung.
    /// </summary>
    internal IQueryable<Guid> DraftReportInvoiceIds(DateTimeOffset? modifiedBefore = null)
    {
        var captured = context.Set<OrderTaskReport>()
            .AsNoTracking()
            .Where(report => report.Status == OrderStatusRules.InvoiceCaptured)
            .Select(report => report.Id);
        var rows = ReportRows.Where(row => row.InvoiceId != null && captured.Contains(row.ReportId));
        if (modifiedBefore is { } cutoff)
        {
            var fresh = ReportRows
                .Where(row => row.InvoiceId != null && row.ModifiedAt != null && row.ModifiedAt >= cutoff)
                .Select(row => row.InvoiceId);
            rows = rows.Where(row => !fresh.Contains(row.InvoiceId));
        }

        return rows
            .Select(row => row.InvoiceId!.Value)
            .Distinct();
    }

    /// <summary>Id, Etappe, Status und letzte Änderung der Positionen einer Rechnung; über den Index der Rechnung.</summary>
    internal IQueryable<PositionLinkRow> PositionLinks(Guid invoiceId) =>
        Positions
            .Where(position => position.InvoiceId == invoiceId)
            .Select(position => new PositionLinkRow { PositionId = position.Id, TaskId = position.TaskId, Status = position.Status, ModifiedAt = position.ModifiedAt });

    /// <summary>
    /// Etappe und Funktion der Ist-Zeilen einer Rechnung; über den Index der Ist-Zeilen nach Rechnung. Mit
    /// <paramref name="modifiedBefore"/> ohne die Paare, von denen eine Ist-Zeile an der Rechnung seither
    /// geändert wurde (nie geänderte zählen als alt).
    /// </summary>
    internal IQueryable<FunctionRow> InvoicedFunctions(Guid invoiceId, DateTimeOffset? modifiedBefore = null)
    {
        var rows = ReportRows.Where(row => row.InvoiceId == invoiceId);
        if (modifiedBefore is { } cutoff)
        {
            var fresh = ReportRows.Where(row => row.InvoiceId == invoiceId && row.ModifiedAt != null && row.ModifiedAt >= cutoff);
            rows = rows.Where(row => !fresh.Any(other => other.TaskId == row.TaskId && other.FunctionId == row.FunctionId));
        }

        return rows
            .Select(row => new FunctionRow { TaskId = row.TaskId, FunctionId = row.FunctionId })
            .Distinct();
    }

    /// <summary>Etappe und Funktion der Ist-Zeilen dieser Etappen an einer anderen Rechnung; über den Index der Ist-Zeilen nach Etappe.</summary>
    internal IQueryable<FunctionRow> TakenFunctions(IReadOnlyCollection<Guid> taskIds, Guid? exceptInvoiceId)
    {
        var wanted = taskIds.Distinct().Select(OrderTaskId.From).ToList();
        var rows = ReportRows.Where(row => wanted.Contains(row.TaskId) && row.InvoiceId != null);
        if (exceptInvoiceId is { } except && except != Guid.Empty)
        {
            rows = rows.Where(row => row.InvoiceId != except);
        }

        return rows
            .Select(row => new FunctionRow { TaskId = row.TaskId, FunctionId = row.FunctionId })
            .Distinct();
    }

    /// <summary>Je Etappe das Dossier ihres Auftrags; über den Schlüssel der Etappe und des Auftrags.</summary>
    internal IQueryable<TaskDossierRow> TaskDossiers(IReadOnlyCollection<Guid> taskIds)
    {
        var wanted = taskIds.Distinct().Select(OrderTaskId.From).ToList();
        return
            from task in Tasks
            join order in Orders on task.OrderId equals order.Id
            where wanted.Contains(task.Id)
            select new TaskDossierRow { Id = task.Id, DossierId = order.DossierId };
    }

    /// <summary>Je Position das Dossier ihres Auftrags; über den Schlüssel der Position und des Auftrags.</summary>
    internal IQueryable<PositionDossierRow> PositionDossiers(IReadOnlyCollection<Guid> positionIds)
    {
        var wanted = positionIds.Distinct().Select(OrderPositionId.From).ToList();
        return
            from position in Positions
            join order in Orders on position.OrderId equals order.Id
            where wanted.Contains(position.Id)
            select new PositionDossierRow { Id = position.Id, DossierId = order.DossierId };
    }

    /// <summary>Höchster Status 35 bis 45 je Auftrag, ohne die genannte Rechnung und die genannten Positionen.</summary>
    internal IQueryable<OrderStatusRow> MaxInvoiceStatus(
        IReadOnlyCollection<OrderEntryId> orderIds,
        Guid? exceptInvoiceId,
        IReadOnlyCollection<OrderPositionId> exceptPositionIds)
    {
        var wanted = orderIds.Distinct().ToList();
        var query = Positions.Where(position =>
            wanted.Contains(position.OrderId)
            && position.Status >= OrderStatusRules.InvoiceCaptured
            && position.Status <= OrderStatusRules.InvoiceTransferred);
        if (exceptInvoiceId is { } invoiceId && invoiceId != Guid.Empty)
        {
            query = query.Where(position => position.InvoiceId == null || position.InvoiceId != invoiceId);
        }

        if (exceptPositionIds.Count > 0)
        {
            var except = exceptPositionIds.Distinct().ToList();
            query = query.Where(position => !except.Contains(position.Id));
        }

        return query
            .GroupBy(position => position.OrderId)
            .Select(group => new OrderStatusRow { OrderId = group.Key, Status = group.Max(position => position.Status) });
    }

    /// <summary>
    /// Summen der Ist-Zeilen je Etappe, Funktion und Art der Ressource; offen oder an dieser Rechnung.
    /// Nicht offen sind Ist-Zeilen ohne Rechnungsbezug einer Rückmeldung, die ohne Bezug verrechnet ist
    /// (<see cref="ReportedHoursRules.IsSettledWithoutInvoice"/>, uebernahme/B1).
    /// </summary>
    internal IQueryable<HoursRow> ReportedHours(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId)
    {
        var wanted = taskIds.Distinct().Select(OrderTaskId.From).ToList();
        var rows = ReportRows.Where(row => wanted.Contains(row.TaskId));
        rows = forInvoiceId is { } invoiceId && invoiceId != Guid.Empty
            ? rows.Where(row => row.InvoiceId == null || row.InvoiceId == invoiceId)
            : rows.Where(row => row.InvoiceId == null);

        // uebernahme/B1: wie POT.intStatus < 35 im Original (usp_INVOv2_GetInvoiceOrderList.sql:150), über
        // den Schlüssel der Rückmeldung und den Index der Ist-Zeilen nach Rückmeldung.
        var invoicedRows = ReportRows.Where(row => row.InvoiceId != null);
        var settledWithoutInvoice = context.Set<OrderTaskReport>()
            .AsNoTracking()
            .Where(report => report.Status >= OrderStatusRules.InvoiceCaptured
                && !invoicedRows.Any(row => row.ReportId == report.Id))
            .Select(report => report.Id);
        rows = rows.Where(row => row.InvoiceId != null || !settledWithoutInvoice.Contains(row.ReportId));

        return rows
            .GroupBy(row => new { row.TaskId, row.FunctionId, row.ResourceKind })
            .Select(group => new HoursRow
            {
                TaskId = group.Key.TaskId,
                FunctionId = group.Key.FunctionId,
                ResourceKind = group.Key.ResourceKind,
                RowCount = group.Count(),
                Hours = group.Sum(row => row.HoursWorked),
                Kilometres = group.Sum(row => row.Kilometres),
            });
    }

    /// <summary>Positionen dieser Etappen mit Status bis 34; verfolgt.</summary>
    internal IQueryable<OrderPosition> OpenPositionsOfTasks(IReadOnlyCollection<Guid> taskIds)
    {
        var wanted = taskIds.Distinct().Select(OrderTaskId.From).ToList();
        return context.Set<OrderPosition>()
            .Where(position => wanted.Contains(position.TaskId) && position.Status <= InvoicingRules.LastBillableStatus);
    }

    /// <summary>Rückmeldungen mit einer Ist-Zeile an dieser Rechnung; verfolgt, samt Ist-Zeilen.</summary>
    internal IQueryable<OrderTaskReport> ReportsOfInvoice(Guid invoiceId)
    {
        var reportIds = context.Set<OrderTaskReportResource>()
            .Where(row => row.InvoiceId == invoiceId)
            .Select(row => row.ReportId);
        return context.Set<OrderTaskReport>().Where(report => reportIds.Contains(report.Id));
    }

    internal sealed class TaskKindRow
    {
        public OrderTaskId TaskId { get; init; }
        public OrderEntryId OrderId { get; init; }
        public int OrderNumber { get; init; }
        public int TaskNumber { get; init; }
        public DateOnly DateFrom { get; init; }
        public int GroupTypeNumber { get; init; }
        public bool IsWarehouseRent { get; init; }
        public bool IsOnThisInvoice { get; init; }
    }

    internal sealed class PositionMatch
    {
        public required OrderPosition Position { get; init; }
        public int OrderNumber { get; init; }
        public int TaskNumber { get; init; }
        public DateOnly TaskDateFrom { get; init; }
    }

    internal sealed class OrderStatusRow
    {
        public OrderEntryId OrderId { get; init; }
        public int Status { get; init; }
    }

    internal sealed class PositionLinkRow
    {
        public OrderPositionId PositionId { get; init; }
        public OrderTaskId TaskId { get; init; }
        public int Status { get; init; }
        public DateTimeOffset? ModifiedAt { get; init; }
    }

    internal sealed class FunctionRow
    {
        public OrderTaskId TaskId { get; init; }
        public Guid? FunctionId { get; init; }
    }

    internal sealed class TaskDossierRow
    {
        public OrderTaskId Id { get; init; }
        public Guid? DossierId { get; init; }
    }

    internal sealed class PositionDossierRow
    {
        public OrderPositionId Id { get; init; }
        public Guid? DossierId { get; init; }
    }

    internal sealed class HoursRow
    {
        public OrderTaskId TaskId { get; init; }
        public Guid? FunctionId { get; init; }
        public int ResourceKind { get; init; }
        public int RowCount { get; init; }
        public decimal Hours { get; init; }
        public decimal Kilometres { get; init; }
    }
}
